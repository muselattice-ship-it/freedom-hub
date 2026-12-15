import unittest
import tempfile
from pathlib import Path
from desktop_worker import Desktop, BASE

class LocalDesktop(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.app = Desktop(Path(self.tmp.name), False)
        self.app.run(dict(cmd='open'))
        self.inbox = self.app.h.inbox
        self.probe = next((BASE / 'docs').glob('*github-probe*.md')).read_bytes()

    def tearDown(self):
        self.app.h.db.close()
        self.tmp.cleanup()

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
