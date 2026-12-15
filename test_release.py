import datetime as dt
import json,sqlite3,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
from desktop_worker import Desktop,BASE
from core import Invalid
import recovery

class Release(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.app=Desktop(Path(self.tmp.name),True)
        self.runop('open')
        self.h=self.app.h
        self.addCleanup(self.h.db.close)
        self.raw=(BASE/'samples'/'01_github.md').read_text(encoding='utf-8-sig')
        self.h.add(self.raw.encode())
        self.key=self.h.state()['reports'][0]['k']
    def runop(self,cmd,**kw):
        return self.app.run(dict(cmd=cmd,**kw))
    def item(self):
        return self.h.state()['reports'][0]['items'][0]
    def test_validation(self):
        for data,reason in [(self.raw+'\n## 阅读器\n补充段落','重复二级标题'),(self.raw+'\n## 无对应标题','没有对应条目'),(self.raw.replace('title: 阅读器','title: 聚合面板'),'共用标题'),(self.raw.replace('## 阅读器','### 阅读器'),'缺少条目'),(self.raw.replace('score: 91','due_date: "2026-02-29"'),'截止日期')]:
            self.assertIn(reason,self.h.accept(data.encode()))
        from core import parse
        parse((self.raw+'\n~~~\n## 阅读器\n~~~').encode())
        for path in (BASE/'报告提示词'/'示例').glob('*.md'):
            parse(path.read_bytes())
    def test_deadline_override(self):
        revised=self.raw.replace('revision: 1','revision: 2').replace('score: 91','due_date: "2028-02-29"')
        self.h.add(revised.encode())
        self.assertEqual(self.item()['due_date'],'2028-02-29')
        for value,expected in [('2027-01-31','2027-01-31'),('',''),(None,'2028-02-29')]:
            self.runop('deadline',k=self.key,id='dashboard',due=value)
            self.assertEqual(self.item()['due_date'],expected)
        with self.assertRaises(Invalid):self.runop('deadline',k=self.key,id='dashboard',due='2027-02-29')
    def test_snapshot_restore(self):
        prefs={'folder':'中文目录','quiet':True}
        name=self.runop('backup',settings=prefs,daily=True)['snapshot']
        self.assertEqual(name,self.runop('backup',daily=True)['snapshot'])
        self.runop('deadline',k=self.key,id='dashboard',due='2027-12-14')
        self.h.set_item(self.key,'dashboard','done',True)
        self.h.set_item(self.key,'dashboard','star',True)
        result=self.runop('restore',name=name,settings={'quiet':False})
        self.assertEqual(json.loads(result['prefs']),prefs)
        self.assertFalse(self.item()['done'] or self.item()['star'] or self.item()['due_date'])
        self.runop('restore',name=result['snapshot'])
        self.assertTrue(self.item()['done'] and self.item()['star'])
        self.assertEqual(self.item()['due_date'],'2027-12-14')
    def test_reject_corrupt(self):
        name=self.runop('backup')['snapshot']
        (recovery.folder(self.h)/name).write_bytes(b'bad')
        for bad in [name,'../hub.sqlite3','unknown']:
            with self.assertRaises(Invalid):self.runop('restore',name=bad)
        self.assertTrue(self.item()['action_required'])
    def test_retention(self):
        days=[dt.date(2026,12,14)-dt.timedelta(days=j) for j in range(500)]
        kept=recovery.keep_days(days)
        self.assertTrue(set(days[:7])<=kept)
        self.assertEqual(len({(d.year,d.month) for d in kept}),12)
        self.assertGreaterEqual(len({d.isocalendar()[:2] for d in kept}),4)
        manual=self.runop('backup')['snapshot']
        for date in reversed(days[:14]):
            with patch('recovery.now',return_value=dt.datetime.combine(date,dt.time(13))):
                self.runop('backup',daily=True)
        self.assertTrue((recovery.folder(self.h)/manual).exists())
        self.assertLess(len(recovery.points(self.h)),15)

if __name__=='__main__':unittest.main()
