"""Private line-based channel for FreedomHub.exe. No web server."""
import datetime as dt
import sys, json, sqlite3
from pathlib import Path
BASE = Path(__file__).resolve().parent
sys.path.insert(0, str(BASE))
import recovery
from core import Hub, LIMIT, Invalid, sections


def search_reports(db, text):
    """Match shared report fields/preamble globally, and item text within its own section."""
    q = text.strip().casefold()
    matches, item_matches = [], []
    for k, version, meta, raw in db.execute('SELECT k, rev, meta, raw FROM reports'):
        key = [k, str(version)]
        content = raw.partition('\n---\n')[2]
        body_hit = q in content.casefold()
        if not body_hit and q not in meta.casefold():
            continue
        report = json.loads(meta)
        if any(q in report[field].casefold() for field in
               ('task_id', 'id', 'title', 'summary', 'category', 'date')):
            matches.append(key)
            continue
        items = report['items']
        hits = {i['id'] for i in items if any(q in i[f].casefold()
                                              for f in ('id', 'title', 'summary'))}
        if body_hit:
            lines = content.splitlines()
            headings = list(sections(lines))
            if not headings or q in '\n'.join(lines[:headings[0][0]]).casefold():
                matches.append(key)
                continue
            by_title = {i['title']: i['id'] for i in items}
            for pos, (start, title) in enumerate(headings):
                end = headings[pos + 1][0] if pos + 1 < len(headings) else len(lines)
                if title in by_title and q in '\n'.join(lines[start:end]).casefold():
                    hits.add(by_title[title])
        if hits and len(hits) == len(items):
            matches.append(key)
        else:
            item_matches.extend(key + [i] for i in sorted(hits))
    return dict(matches=matches, item_matches=item_matches)


class Desktop:
    def __init__(self, root, demo):
        self.root, self.demo = root, demo
        self.h = None
        self.last = None
        self.previous = None
        self.first = True

    def open(self, folder, recursive=True):
        inbox = Path(folder).resolve() if folder else self.root / 'Inbox'
        if inbox == self.root or inbox in self.root.parents:
            raise Invalid('请将收件箱与数据库目录分开')
        if not folder:
            inbox.mkdir(exist_ok=True, parents=True)
        new = Hub(self.root, inbox, self.demo)
        new.recursive = recursive
        if self.h:
            self.h.db.close()
        self.h = new
        self.previous = None
        self.last = None
        self.first = True

    def refresh(self, force=False, scan=True):
        h = self.h
        if scan: h.scan()
        result = dict(status=h.status)
        # Baseline includes the first stable directory scan. A restart never
        # replays old notifications, even if imports happened while offline.
        stamp = (h.db.total_changes, h.db.execute('PRAGMA data_version').fetchone()[0],
                 tuple(h.errors.items()))
        stable = not h.status.startswith('收件箱不可用') and all(
            h.done.get(p) == sig for p, sig in h.pending.items())
        if force or stamp != self.last or self.first:
            state = h.state()
            seen, priorities, alerts = set(), {}, []
            for r in state['reports']:
                r['latest'] = r['k'] not in seen
                seen.add(r['k'])
                if not r['latest']:
                    continue
                for i in r['items']:
                    k = (r['k'], i['id'])
                    priorities[k] = i['priority']
                    if (not self.first and not self.demo and not i['done']
                            and (i['action_required'] or not i['seen'])
                            and i['priority'] in ('P0','P1')
                            and i['priority'] < self.previous.get(k, 'P4')):
                        alerts.append(i['priority'])
            result.update(state=state, alerts=alerts)
            self.previous = priorities
            self.last = stamp
            if stable:
                self.first = False
        return result

    def run(self, obj):
        cmd = obj['cmd']
        if cmd == 'open':
            self.open(obj.get('folder'), obj.get('recursive', True))
        h = self.h
        if not h:
            raise Invalid('请检查数据目录后重新启动')
        if cmd in ('backup','restore'):
            try:
                if cmd=='backup':
                    path=recovery.save(h,obj.get('settings',{}),'daily' if obj.get('daily') else 'manual')
                    return dict(snapshot=path.name)
                prefs,guard=recovery.restore(h,obj['name'],obj.get('settings',{}))
            except (OSError,sqlite3.Error,TypeError,ValueError) as error:
                raise Invalid('备份或恢复失败，请检查空间、文件及权限：'+str(error)[:90])
            self.previous=None
            self.first=True
            h.pending.clear();h.done.clear();h.errors.clear()
            return dict(self.refresh(True,scan=False),snapshot=guard,prefs=prefs)
        if cmd=='deadline':
            h.set_due(obj['k'],obj['id'],obj.get('due'))
            return self.refresh(True,scan=False)
        if cmd == 'read':
            rec = h.db.execute('SELECT raw FROM reports WHERE k=? AND rev=?',
                               (obj['k'], int(obj['v']))).fetchone()
            if not rec:
                raise Invalid('未找到报告')
            return dict(raw=rec[0])
        if cmd == 'set':
            h.set_item(obj['k'],obj['id'],obj['name'],obj['value'])
            return self.refresh(True,scan=False)
        if cmd == 'flag':
            h.flag(obj['k'], obj['id'], obj['name'])
        elif cmd == 'search':
            return search_reports(h.db, obj['text'])
        elif cmd in ('import','samples'):
            if cmd == 'samples':
                if not self.demo:
                    raise Invalid('样本仅限演示模式')
                paths = [BASE/'samples'/name for name in ('01_github.md','02_fund.md')]
                paths.extend(sorted((BASE/'samples'/'reading').glob('*.md')))
                day = dt.datetime.now(dt.timezone(dt.timedelta(hours=8))).date()
            else:
                paths = [Path(p) for p in obj['paths']]
            messages = []
            for p in paths:
                try:
                    if p.suffix.lower() != '.md' or not p.is_file() or p.is_symlink():
                        msg = '只接受 .md 文件'
                    else:
                        with p.open('rb') as f:
                            data = f.read(LIMIT+1)
                        # Only the bundled demo templates follow today's date. Never rewrite user files.
                        if cmd == 'samples' and p.parent.name == 'reading':
                            data = (data.replace(b'20260601', day.strftime('%Y%m%d').encode())
                                    .replace(b'2026-05-31', b'{{yesterday}}')
                                    .replace(b'2026-06-01', day.isoformat().encode())
                                    .replace(b'{{yesterday}}', (day - dt.timedelta(days=1)).isoformat().encode()))
                        msg = h.accept(data)
                except OSError:
                    msg = '文件读取失败'
                messages.append(p.name + '  ·  ' + msg)
            return dict(self.refresh(True), message='\n'.join(messages))
        elif cmd not in ('open','tick','refresh'):
            raise Invalid('未知操作')
        return self.refresh(cmd != 'tick')

def main():
    sys.stdin.reconfigure(encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    app = Desktop(Path(sys.argv[1]).resolve(), '--demo' in sys.argv[2:])
    try:
        for line in sys.stdin:
            try:
                result = app.run(json.loads(line))
            except Invalid as e:
                result = dict(error=str(e))
            except (OSError, sqlite3.Error):
                result = dict(error='数据目录或数据库暂时不可用，请检查路径和写入权限')
            except Exception:
                result = dict(error='操作未完成，请检查文件格式和参数')
            print(json.dumps(result, ensure_ascii=True), flush=True)
    finally:
        if app.h:
            app.h.db.close()

if __name__ == '__main__':
    main()
