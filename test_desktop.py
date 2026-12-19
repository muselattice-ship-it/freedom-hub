import unittest
import tempfile
from pathlib import Path
from desktop_worker import Desktop, BASE

class LocalDesktop(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.app = Desktop(Path(self.tmp.name), False)
        self.app.run(dict(cmd='open'))
        self.addCleanup(lambda: self.app.h.db.close())
        self.inbox = self.app.h.inbox
        self.probe = next((BASE / 'docs').glob('*github-probe*.md')).read_bytes()

    def test_import(self):
        p = self.inbox / '导入.md'
        p.write_bytes(self.probe)
        result = self.app.run(dict(cmd='import', paths=[str(p), str(BASE/'samples'/'01_github.md')]))
        self.assertIn('新增', result['message'])
        self.assertIn('演示模式', result['message'])
        self.assertEqual(result['alerts'], [])
        report, = result['state']['reports']
        self.assertEqual(report['category'], 'AI创业')
        self.assertEqual(self.app.run(dict(cmd='read',k=report['k'],v=1))['raw'], self.probe.decode())
        self.assertTrue(self.app.run(dict(cmd='search',text='样本终点'))['matches'])

    def test_scoped_search(self):
        text = (BASE/'samples'/'01_github.md').read_text(encoding='utf-8')
        text = text.replace('## 阅读器', '~~~md\n## 伪标题\n围栏里的示例\n~~~\n\n## 阅读器')
        text = text.replace('查看未读管理设计。 本段', '仅在单节正文出现。 本段')
        d = Desktop(Path(self.tmp.name)/'demo', True)
        d.open(None)
        self.addCleanup(d.h.db.close)
        d.h.add(text.encode())
        report, = d.h.state()['reports']
        key = [report['k'], '1']
        def search(q):
            return d.run(dict(cmd='search', text=q))
        for term in ('GITHUB-DAILY-20261215', 'github-daily', '商业机会日报', 'AI创业', '不代表实际研究结果'):
            self.assertEqual(search(term), dict(matches=[key], item_matches=[]))
        for term, target in [('围栏里的示例', 'dashboard'), ('仅在单节正文出现', 'reader'),
                             ('未读管理设计', 'reader'), ('阅读器', 'reader'), ('DASHBOARD', 'dashboard')]:
            self.assertEqual(search(term), dict(matches=[], item_matches=[key+[target]]))
        self.assertEqual(search('不存在此片段'), dict(matches=[], item_matches=[]))
        d.h.add(text.replace('revision: 1', 'revision: 2').replace('仅在单节正文出现', '仅限新版').encode())
        self.assertEqual(search('仅在单节正文出现')['item_matches'], [key+['reader']])
        self.assertEqual(search('仅限新版')['item_matches'], [[key[0], '2', 'reader']])

    def test_focus_survives_revision_but_not_new_issue(self):
        d = self.app
        d.h.add(self.probe)
        first, = d.h.state()['reports']
        d.run(dict(cmd='set', k=first['k'], id='pyyaml', name='focus', value=True))
        d.h.add(self.probe.replace(b'revision: 1', b'revision: 2'))
        d.h.add(self.probe.replace(b'github-probe-20261214', b'github-probe-20261215'))
        reports = d.h.state()['reports']
        self.assertEqual(len(reports), 3)
        for report in reports:
            item = report['items'][0]
            self.assertEqual(item['manual_focus'], report['k'] == first['k'])
            self.assertEqual(item['focus'], report['k'] == first['k'])

    def test_only_demo_loads_mixed_examples(self):
        from core import Invalid
        with self.assertRaises(Invalid):
            self.app.run(dict(cmd='samples'))
        self.assertEqual(self.app.h.state()['reports'], [])
        d = Desktop(Path(self.tmp.name)/'demo', True)
        d.open(None)
        self.addCleanup(d.h.db.close)
        for _ in range(2):
            reports = d.run(dict(cmd='samples'))['state']['reports']
            self.assertEqual(len(reports), 5)
            self.assertEqual(len({r['category'] for r in reports}), 5)
            self.assertEqual(sum(len(r['items']) for r in reports), 11)
            for r in reports:
                self.assertTrue(r['title'].startswith('模拟'))
            self.assertEqual(list(d.h.inbox.iterdir()), [])

    def test_alerts(self):
        high = self.probe.replace(b'P2', b'P1')
        p = self.inbox / 'test.md'
        p.write_bytes(high)
        self.app.run(dict(cmd='tick'))
        self.assertEqual(self.app.run(dict(cmd='tick'))['alerts'], ['P1'])
        self.assertEqual(self.app.run(dict(cmd='refresh'))['alerts'], [])
        self.app.run(dict(cmd='open'))
        self.assertEqual(self.app.run(dict(cmd='tick'))['alerts'], [])
        p2 = self.inbox / 'test2.md'
        p2.write_bytes(high.replace(b'revision: 1', b'revision: 2').replace(b'P1', b'P0'))
        self.app.run(dict(cmd='tick'))
        self.assertEqual(self.app.run(dict(cmd='tick'))['alerts'], ['P0'])

    def test_completed_task_is_silent(self):
        task = self.probe.replace(b'action_required: false', b'action_required: true')
        (self.inbox / 'first.md').write_bytes(task)
        self.app.run(dict(cmd='tick'))
        report, = self.app.run(dict(cmd='tick'))['state']['reports']
        self.app.run(dict(cmd='set', k=report['k'], id='pyyaml', name='done', value=True))
        (self.inbox / 'next.md').write_bytes(task.replace(b'revision: 1', b'revision: 2').replace(b'P2', b'P0'))
        self.app.run(dict(cmd='tick'))
        result = self.app.run(dict(cmd='tick'))
        self.assertTrue(result['state']['reports'][0]['items'][0]['done'])
        self.assertEqual(result['alerts'], [])

    def test_initial_silent(self):
        (self.inbox / 'test.md').write_bytes(self.probe.replace(b'P2', b'P0'))
        self.app.run(dict(cmd='open'))
        result = self.app.run(dict(cmd='tick'))
        self.assertEqual(len(result['state']['reports']), 1)
        self.assertEqual(result['alerts'], [])

if __name__ == '__main__':
    unittest.main(verbosity=2)
