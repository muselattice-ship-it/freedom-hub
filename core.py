import json, re, sqlite3, hashlib, datetime, os
from pathlib import Path
from urllib.parse import urlsplit
import yaml

LIMIT=2*1024*1024

class Invalid(ValueError): pass

def require(ok, reason):
    if not ok: raise Invalid(reason)

class Loader(yaml.SafeLoader):
    depth=0
    def compose_node(self,parent,index):
        event=self.peek_event()
        require(not getattr(event,'anchor',None) and not getattr(event,'tag',None),'不支持锚点、别名或显式标签')
        self.depth+=1
        require(self.depth<=10,'嵌套过深')
        result=super().compose_node(parent,index)
        self.depth-=1
        return result
    def construct_mapping(self,node,deep=False):
        result={}
        for k,v in node.value:
            key=self.construct_object(k,deep)
            require(type(key)==str and key not in result,'重复或非法键')
            result[key]=self.construct_object(v,deep)
        return result

def fields(d,names):
    require(type(d)==dict,'应为对象')
    for k in names.split():
        require(isinstance(d.get(k),str) and d[k].strip(),'缺少或格式错误 '+k)
    require(d['priority'] in ('P0','P1','P2','P3'),'优先级错误')

def check_due(value):
    try:
        if isinstance(value,str) and datetime.date.fromisoformat(value).isoformat()==value:return
    except ValueError:pass
    raise Invalid('截止日期请用双引号包围的 YYYY-MM-DD')

def sections(lines):
    """Return real item headings, skipping Markdown examples inside code fences."""
    fence=None
    for index,line in enumerate(lines):
        if fence:
            if line.strip().startswith(fence) and not line.strip().strip(fence[0]):fence=None
            continue
        block=re.match(r'^\s*(`{3,}|~{3,})',line)
        if block:fence=block[1];continue
        match=re.match(r'^##[ \t]+(.+)$',line)
        if match:yield index,match[1].strip()

def parse(data):
    require(len(data)<=LIMIT,'文件超过 2 MiB')
    raw=data.decode('utf-8-sig').replace('\r\n','\n')
    require(raw.startswith('---\n'),'缺少文件头')
    head,sep,body=raw[4:].partition('\n---\n')
    require(sep and body.strip() and len(head)<=131072,'缺少正文或文件头过长')
    d=yaml.load(head,Loader=Loader)
    fields(d,'schema_version id title date time timezone category source task_id priority summary')
    require(d['schema_version']=='1.0' and d['timezone']=='Asia/Shanghai','协议版本或时区错误')
    stamp=d['date']+' '+d['time']
    require(datetime.datetime.strptime(stamp,'%Y-%m-%d %H:%M').strftime('%Y-%m-%d %H:%M')==stamp,'日期或时间错误')
    rev=d.setdefault('revision',1)
    require(type(rev)==int and 0<rev<2**63,'版本错误')
    tags=d.get('tags',[])
    require(type(tags)==list and all(type(t)==str for t in tags),'标签错误')
    require(type(d.get('items'))==list,'缺少条目数组')
    ids=set()
    headings=set()
    for _,title in sections(body.splitlines()):
        require(title not in headings,'重复二级标题：'+title[:60])
        headings.add(title)
    titles=set()
    for it in d['items']:
        fields(it,'id title priority summary')
        require(it['id'] not in ids,'重复条目')
        ids.add(it['id'])
        require(type(it.get('action_required'))==bool,'待办标记错误')
        require(it['title'] in headings,'正文缺少条目二级标题')
        require(it['title'] not in titles,'多个条目共用标题：'+it['title'][:60])
        titles.add(it['title'])
        if 'due_date' in it:
            require(it['action_required'],'仅待办可填写 due_date')
            check_due(it['due_date'])
        if 'score' in it:require(type(it['score'])==int and 0<=it['score']<=100,'分数错误')
        if 'url' in it:
            u=it['url']
            require(type(u)==str and not re.search(r'[\s\\]',u),'链接错误')
            p=urlsplit(u)
            require(p.scheme in ('http','https') and p.hostname and p.username is None,'链接错误')
    for title in headings:
        require(title in titles,'二级标题没有对应条目：'+title[:60]+'，补充章节请用三级标题')
    json.dumps(d,allow_nan=False)
    return d,raw

class Hub:
    def __init__(self,root,inbox=None,demo=False):
        self.root=Path(root)
        self.root.mkdir(exist_ok=True,parents=True)
        self.demo=demo
        self.inbox=Path(inbox) if inbox else self.root/'Inbox'
        if inbox is None:self.inbox.mkdir(exist_ok=True)
        self.db=sqlite3.connect(self.root/'hub.sqlite3')
        self.db.executescript("""
        CREATE TABLE IF NOT EXISTS reports(k TEXT,rev INTEGER,sha TEXT,meta TEXT,raw TEXT,arrived TEXT,PRIMARY KEY(k,rev));
        CREATE TABLE IF NOT EXISTS actions(k TEXT,i TEXT,todo INTEGER,done INTEGER DEFAULT 0,focus INTEGER,PRIMARY KEY(k,i));
        CREATE TABLE IF NOT EXISTS deadlines(k TEXT,i TEXT,due TEXT NOT NULL,PRIMARY KEY(k,i));
        CREATE TABLE IF NOT EXISTS flags(k TEXT,i TEXT,seen INTEGER DEFAULT 0,star INTEGER DEFAULT 0,PRIMARY KEY(k,i));
        """)
        self.pending={};self.done={};self.errors={};self.status='等待扫描'
    def add(self,data):
        d,raw=parse(data)
        require(self.demo or ('模拟' not in d.get('tags',[]) and not d['title'].startswith('模拟')),'请在演示模式中导入模拟报告')
        k=json.dumps([d['task_id'],d['id']],ensure_ascii=False)
        sha=hashlib.sha256(raw.encode()).hexdigest()
        rev=d['revision']
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            old=self.db.execute('SELECT sha FROM reports WHERE k=? AND rev=?',(k,rev)).fetchone()
            if old:
                require(old[0]==sha,'同版本冲突，原记录未变')
                return '重复'
            top=self.db.execute('SELECT max(rev) FROM reports WHERE k=?',(k,)).fetchone()[0]
            if top and top>rev:return '旧版本'
            self.db.execute('INSERT INTO reports VALUES(?,?,?,?,?,?)',(k,rev,sha,json.dumps(d,ensure_ascii=False),raw,datetime.datetime.now().astimezone().isoformat(timespec='seconds')))
        return '修订' if top else '新增'
    def accept(self,data):
        try:return self.add(data)
        except Invalid as e:return str(e)
        except (ValueError,TypeError,yaml.YAMLError,OverflowError,RecursionError,AttributeError):return '编码、日期或 YAML 格式错误'
    def scan(self):
        # Only follow physical directories within the selected tree.
        stack=[self.inbox];found=[];issues={}
        while stack:
            directory=stack.pop()
            try:
                with os.scandir(directory) as entries:
                    for e in entries:
                        p=Path(e.path)
                        try:
                            if e.is_symlink():continue
                            if e.is_dir(follow_symlinks=False):
                                if e.name in ('.git','.svn','node_modules','__pycache__'):continue
                                st=e.stat(follow_symlinks=False)
                                if getattr(st,'st_reparse_tag',0) in (0xA0000003,0xA000000C):continue
                                if getattr(self,'recursive',True):stack.append(p)
                            elif p.suffix.lower()=='.md' and e.is_file(follow_symlinks=False):
                                found.append((e.stat(follow_symlinks=False).st_mtime_ns,p))
                        except OSError:issues[p]='无法访问，稍后重试'
            except OSError:
                if directory==self.inbox:
                    self.status='收件箱不可用，自动重试'
                    self.pending.clear();self.done.clear();self.errors.clear()
                    return
                issues[directory]='子目录不可用，稍后重试'
        paths=[p for _,p in sorted(found)]
        live=set(paths)
        for obj in (self.pending,self.done,self.errors):
            for p in set(obj)-live:obj.pop(p,None)
        self.errors.update(issues)
        for p in paths:
            try:
                s=p.stat();sig=(s.st_size,s.st_mtime_ns,s.st_ino)
                if self.pending.get(p)!=sig:
                    self.pending[p]=sig;self.done.pop(p,None);self.errors.pop(p,None);continue
                if self.done.get(p)==sig:continue
                if p.is_symlink():continue
                with p.open('rb') as f:data=f.read(LIMIT+1)
                t=p.stat()
                if sig!=(t.st_size,t.st_mtime_ns,t.st_ino):continue
                result=self.accept(data)
                self.done[p]=sig
                if result in ('新增','修订','重复','旧版本'):self.errors.pop(p,None)
                else:self.errors[p]=result
            except OSError:self.errors[p]='读取失败，等待重试'
        count=len(paths)
        passed=sum(1 for p in self.done if p not in self.errors)
        self.status='最近扫描 '+datetime.datetime.now().strftime('%H:%M:%S')+'  ·  MD '+str(passed)+'/'+str(count)
    def flag(self,k,i,name):
        require(name in ('star','seen'),'操作错误')
        with self.db:
            self.db.execute('INSERT OR IGNORE INTO flags(k,i) VALUES(?,?)',(k,i))
            self.db.execute('UPDATE flags SET '+name+'=1-'+name+' WHERE k=? AND i=?',(k,i))
    def set_item(self,k,i,name,value):
        require(type(value)==bool,'状态错误')
        require(name in ('star','seen','focus','todo','done'),'操作错误')
        table='flags' if name in ('star','seen') else 'actions'
        with self.db:
            self.db.execute('INSERT OR IGNORE INTO '+table+'(k,i) VALUES(?,?)',(k,i))
            extra=',done=0' if name=='todo' else ''
            self.db.execute('UPDATE '+table+' SET '+name+'=?'+extra+' WHERE k=? AND i=?',(int(value),k,i))
    def set_due(self,k,i,due):
        if due:check_due(due)
        with self.db:
            if due is None:
                self.db.execute('DELETE FROM deadlines WHERE k=? AND i=?',(k,i))
            else:
                self.db.execute('INSERT OR REPLACE INTO deadlines VALUES(?,?,?)',(k,i,due))
    def state(self):
        deadlines={(k,i):v for k,i,v in self.db.execute('SELECT k,i,due FROM deadlines')}
        actions={(k,i):(todo,done,focus) for k,i,todo,done,focus in self.db.execute('SELECT k,i,todo,done,focus FROM actions')}
        flags={(k,i):(seen,star) for k,i,seen,star in self.db.execute('SELECT * FROM flags')}
        reports=[]
        for k,v,m,at in self.db.execute('SELECT k,rev,meta,arrived FROM reports ORDER BY rev DESC'):
            d=json.loads(m)
            rows=d['items'] or [dict(id='',title=d['title'],priority=d['priority'],summary=d['summary'],action_required=False)]
            for item in rows:
                item['seen'],item['star']=flags.get((k,item['id']),(0,0))
                score=item.get('score',-1)
                item['zone']=('重点' if score>=90 else '研究' if score>=80 else '') if d['category'] in ('AI创业','商业机会') else ''
                todo,done,focus=actions.get((k,item['id']),(None,0,None))
                enabled=item['action_required'] if todo is None else bool(todo)
                item['due_date']=deadlines.get((k,item['id']),item.get('due_date','')) if enabled else ''
                item['done']=bool(enabled and done)
                item['action_required']=bool(enabled and not done)
                auto=item['priority'] in ('P0','P1') or item['zone']=='重点'
                item['focus']=auto if focus is None else bool(focus)
                item['manual_focus']=bool(focus)
            reports.append(dict(k=k,v=v,title=d['title'],category=d['category'],date=d['date'],time=d['time'],priority=d['priority'],items=rows,at=at))
        return dict(reports=reports,errors=[str(p.relative_to(self.inbox))+' · '+s for p,s in self.errors.items()],status=self.status,inbox=str(self.inbox),demo=self.demo)
