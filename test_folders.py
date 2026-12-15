import unittest,tempfile
from pathlib import Path
from desktop_worker import Desktop,BASE

class TreeTests(unittest.TestCase):
 def test_subfolders(self):
  with tempfile.TemporaryDirectory() as t:
   base=Path(t)
   folder=base/'挂载'
   nested=folder/'一级'/'二级'
   nested.mkdir(parents=True)
   sample=(BASE/'samples'/'01_github.md').read_bytes()
   p=nested/'报告.MD'
   p.write_bytes(sample)
   (nested/'未完成.md.part').write_bytes(sample)
   worker=Desktop(base,True)
   try:
    worker.run(dict(cmd='open',folder=str(folder),recursive=False))
    self.assertIn('MD 0/0',worker.run(dict(cmd='refresh'))['status'])
    worker.run(dict(cmd='open',folder=str(folder)))
    state=worker.run(dict(cmd='refresh'))
    self.assertIn('MD 1/1',state['status'])
    self.assertEqual(len(state['state']['reports']),1)
    (folder/'同一个.md').write_bytes(sample)
    invalid=nested/'普通.md'
    invalid.write_text('# hello',encoding='utf-8')
    worker.run(dict(cmd='tick'))
    state=worker.run(dict(cmd='refresh'))
    self.assertEqual(len(state['state']['reports']),1)
    self.assertIn(str(invalid.relative_to(folder)),state['state']['errors'][0])
    invalid.unlink()
    self.assertFalse(worker.run(dict(cmd='refresh'))['state']['errors'])
   finally:worker.h.db.close()
