import argparse, json, secrets, time, webbrowser, sqlite3
from pathlib import Path
from http.server import HTTPServer, BaseHTTPRequestHandler
from core import Hub, LIMIT

BASE=Path(__file__).resolve().parent

class Handler(BaseHTTPRequestHandler):
    timeout=3
    def log_message(self,*args):pass
    def reply(self,data,mime='application/json',status=200):
        if mime=='application/json':data=json.dumps(data,ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header('Content-Type',mime+'; charset=utf-8')
        self.send_header('Content-Length',str(len(data)))
        self.send_header('Cache-Control','no-store')
        self.send_header('Referrer-Policy','no-referrer')
        self.send_header('Content-Security-Policy',"default-src 'none'; connect-src 'self'; script-src 'self'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'")
        self.end_headers();self.wfile.write(data)
    def route(self):
        if self.headers.get('Host')!=self.server.host or not self.path.startswith(self.server.prefix):return ''
        return self.path[len(self.server.prefix):] or 'index.html'
    def do_GET(self):
        page=self.route()
        if page in ('index.html','ui.js'):
            return self.reply((BASE/page).read_bytes(),'text/html' if page=='index.html' else 'text/javascript')
        self.reply({},status=404)
    def do_POST(self):
        h=self.server.hub
        route=self.route()
        if self.headers.get('X-Hub')!='1' or self.headers.get('Origin')!='http://'+self.server.host:
            return self.reply({},status=403)
        try:
            n=int(self.headers.get('Content-Length','0'))
            if not 0<=n<=LIMIT:return self.reply({'error':'文件超过 2 MiB'},status=413)
            data=self.rfile.read(n)
            if route=='import':return self.reply(dict(result=h.accept(data)))
            if route=='state':return self.reply(h.state())
            if route=='stop':
                self.server.running=False
                return self.reply({})
            if route=='samples' and h.demo:
                return self.reply(dict(result=' / '.join(h.accept((BASE/'samples'/name).read_bytes()) for name in ['01_github.md','02_fund.md'])))
            obj=json.loads(data)
            if route=='flag':
                h.flag(obj['k'],obj['id'],obj['name']);return self.reply({})
            if route=='raw':
                rec=h.db.execute('SELECT raw FROM reports WHERE k=? AND rev=?',(obj['k'],obj['v'])).fetchone()
                if rec:return self.reply(dict(raw=rec[0]))
            self.reply({},status=404)
        except (ValueError,TypeError,KeyError,sqlite3.Error,OSError,OverflowError):
            self.reply({'error':'操作失败，请检查参数或数据目录写入权限'},status=400)

def serve(h,open_browser=True):
    with HTTPServer(('127.0.0.1',0),Handler) as srv:
        srv.hub=h;srv.running=True;srv.timeout=.4
        srv.host='127.0.0.1:'+str(srv.server_port)
        srv.prefix='/'+secrets.token_urlsafe(24)+'/'
        addr='http://'+srv.host+srv.prefix
        print(addr,flush=True)
        if open_browser:webbrowser.open(addr)
        tick=0
        while srv.running:
            if time.monotonic()>=tick:
                try:h.scan()
                except sqlite3.Error:h.status='数据库暂时不可用'
                tick=time.monotonic()+2
            srv.handle_request()
    h.db.close()

if __name__=='__main__':
    p=argparse.ArgumentParser()
    p.add_argument('--demo',action='store_true')
    p.add_argument('--root',type=Path,default=BASE)
    p.add_argument('--inbox',type=Path)
    p.add_argument('--no-browser',action='store_true')
    args=p.parse_args()
    root=args.root.resolve()
    if args.demo:root=root/'Demo'
    inbox=args.inbox.resolve() if args.inbox else root/'Inbox'
    if not args.inbox:inbox.mkdir(exist_ok=True,parents=True)
    if root==inbox or inbox in root.parents:p.error('Inbox must be separate from data directory')
    try:serve(Hub(root,inbox,args.demo),not args.no_browser)
    except KeyboardInterrupt:pass
