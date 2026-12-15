import unittest,tempfile,shutil,subprocess,sys,time,json,urllib.request,urllib.error
from core import *
BASE=Path(__file__).resolve().parent
a,b,c,bad=[p.read_bytes() for p in sorted((BASE/'samples').glob('0*'))]
def edit(s,t,data=a):return data.replace(s.encode(),t.encode())

class Tests(unittest.TestCase):
 def setUp(self):
    self.tmp=tempfile.TemporaryDirectory();self.root=Path(self.tmp.name)
    self.h=Hub(self.root,demo=True)
 def tearDown(self):
    self.h.db.close();self.tmp.cleanup()
 def test_protocol(self):
    h=self.h
    self.assertEqual([h.accept(x) for x in (a,b)],['新增','新增'])
    def stats(h):
        latest={}
        for r in h.state()['reports']:latest.setdefault(r['k'],r)
        rows=[i for r in latest.values() for i in r['items']]
        return len(latest),len(set(r['category'] for r in latest.values())),len(rows),sum(i['priority']=='P1' for i in rows),sum(i['priority']=='P2' for i in rows),sum(i['action_required'] for i in rows)
    self.assertEqual(stats(h),(2,2,3,1,2,1))
    r=next(x for x in h.state()['reports'] if x['category']=='AI创业')
    self.assertEqual([x['zone'] for x in r['items']],['重点','研究'])
    for key in ['seen','star']:h.flag(r['k'],'reader',key)
    h.db.close();self.h=h=Hub(self.root,demo=True)
    self.assertEqual(h.accept(a.replace(b'\n',b'\r\n')),'重复')
    self.assertEqual(h.accept(c),'修订')
    self.assertEqual(h.accept(a),'重复')
    self.assertEqual(stats(h),(2,2,3,2,1,1))
    r=h.state()['reports'][0]
    self.assertEqual((r['v'],r['items'][1]['star'],r['items'][1]['seen']),(2,1,1))
    self.assertEqual(h.accept(bad),'优先级错误')
    self.assertEqual(stats(h),(2,2,3,2,1,1))
    self.assertEqual(len(h.state()['reports']),3)
 def test_conflict(self):
    h=self.h
    self.assertEqual(h.accept(c),'新增')
    self.assertEqual(h.accept(a),'旧版本')
    self.assertIn('冲突',h.accept(c+b'changed'))
    self.assertEqual(h.db.execute('SELECT raw FROM reports').fetchone()[0],c.decode())
 def test_invalid(self):
    for x in [a[:80],bad,b'\xff',b'x'*(LIMIT+1),edit('id: dashboard','id: reader'),edit('91','101'),edit('P1','P9'),edit('true','1'),edit('2026-12-15','2026-02-30'),edit('revision: 1','revision: 1\nrevision: 2'),edit('score: 91','url: file:///tmp/abc'),edit('## 阅读器','## 错误'),edit('source: ChatGPT','source: &c ChatGPT'),edit('source: ChatGPT','source: !!str ChatGPT')]:
        self.assertNotIn(self.h.accept(x),['新增','修订','重复'])
    self.assertEqual(self.h.state()['reports'],[])
 def test_empty(self):
    d,raw=parse(a);d['items']=[];d.pop('revision')
    self.assertEqual(self.h.add(('---\n'+yaml.safe_dump(d,allow_unicode=True)+'---\n正文').encode()),'新增')
    self.assertEqual(self.h.state()['reports'][0]['items'][0]['summary'],d['summary'])
 def test_separate(self):
    with tempfile.TemporaryDirectory() as path:
        h=Hub(path)
        self.assertIn('演示',h.accept(a));h.db.close()
 def test_scan(self):
    h=self.h
    p=h.inbox/'测试.md';p.write_bytes(a[:100]);h.scan()
    self.assertFalse(h.state()['reports'])
    p.write_bytes(a);h.scan();h.scan()
    self.assertEqual(len(h.state()['reports']),1)
    p.rename(h.inbox/'copy.md');p.write_bytes(bad);h.scan();h.scan()
    self.assertEqual(len(h.errors),1);self.assertEqual(p.read_bytes(),bad)
    offline=self.root/'offline';h.inbox.rename(offline);h.scan()
    self.assertIn('不可用',h.status)
    (offline/p.name).write_bytes(b);offline.rename(h.inbox);h.scan();h.scan()
    self.assertFalse(h.errors);self.assertEqual(len(h.state()['reports']),2)
 def test_process(self):
    args=[sys.executable,'-S',str(BASE/'hub.py'),'--demo','--root',str(self.root),'--no-browser']
    for step in range(2):
        proc=subprocess.Popen(args,stdout=subprocess.PIPE,text=True)
        try:
            url=proc.stdout.readline().strip()
            def api(route,data=b''):
                req=urllib.request.Request(url+route,data,{'Origin':url.split('/')[0]+'//'+url.split('/')[2],'X-Hub':'1'})
                return json.load(urllib.request.urlopen(req,timeout=4))
            self.assertIn(b'Freedom Hub',urllib.request.urlopen(url).read())
            with self.assertRaises(urllib.error.HTTPError):urllib.request.urlopen(url+'state',b'')
            if not step:
                self.assertEqual(api('import',a)['result'],'新增')
                r=api('state')['reports'][0]
                api('flag',json.dumps(dict(k=r['k'],id='dashboard',name='star')).encode())
                inbox=Path(api('state')['inbox'])
                (inbox/'alias.md').write_bytes(a)
                (inbox/'bad.md').write_bytes(bad)
                (inbox/'fund.md').write_bytes(b)
                time.sleep(5)
                self.assertEqual(len(api('state')['errors']),1)
            state=api('state')
            self.assertEqual(len(state['reports']),2)
            r=next(x for x in state['reports'] if x['category']=='AI创业')
            self.assertEqual(r['items'][0]['star'],1)
            self.assertEqual(api('raw',json.dumps(r).encode())['raw'],a.decode())
            api('stop');self.assertEqual(proc.wait(timeout=5),0)
        finally:
            if proc.poll() is None:proc.terminate();proc.wait()
            proc.stdout.close()
if __name__=='__main__':unittest.main(verbosity=2)
