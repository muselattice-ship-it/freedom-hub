using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]
public class Item {
 public string title,summary,priority,zone,id,due_date;
 public int seen,star;
 public int? score;
 public bool action_required,done,focus;
 public bool IsTask {get{return action_required||done;}}
 public bool Checked {get{return IsTask?done:seen!=0;}}
}
public class Report {
 public string k,v,title,date,time,category,at;
 public List<Item> items;
 public bool latest;
}
public class Row {
 public Report r; public Item i;
 public string Id {get{return r.k+"\n"+r.v+"\n"+i.id;}}
}
public class Data {
 public List<Report> reports=new List<Report>();
 public string[] errors=new string[0];
 public string inbox;
}
public class Reply {
 public Data state;
 public string raw,error,message,status,snapshot,prefs;
 public string[] alerts;
 public string[][] matches;
}
public class Options {
 public double left=-99999,top=-99999,opacity=1;
 public bool folded,privacy,alerts;
 public bool pin=false;
 public bool recursive=true;
 public float screenScale;
 public string folder="",expected="";
 public int hour=20;
 public bool quiet=true;
}

public class Pipe : IDisposable {
 Process proc;
 readonly SemaphoreSlim gate=new SemaphoreSlim(1);
 readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};
 bool disposed;
 public Pipe(string root,bool demo){
  string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  string python=new[]{"311","312","313","314","310","39"}.Select(v=>Path.Combine(local,"Programs","Python","Python"+v,"python.exe")).FirstOrDefault(File.Exists);
  string bundled=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime","python.exe");
  string exe=File.Exists(bundled)?bundled:(python??"python.exe");
  string args="-I -S -u -X utf8 desktop_worker.py \""+root+"\""+(demo?" --demo":"");
  var start=new ProcessStartInfo(exe,args){
   WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,
   CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)
  };
  proc=Process.Start(start);
 }
 public async Task<Reply> Request(object obj){
  await gate.WaitAsync();
  try{
   if(disposed || proc.HasExited) throw new IOException();
   // StandardInput encoding depends on the Windows console code page.
   byte[] data=Encoding.UTF8.GetBytes(json.Serialize(obj)+"\n");
   var sink=proc.StandardInput.BaseStream;
   await sink.WriteAsync(data,0,data.Length);
   await sink.FlushAsync();
   var pending=proc.StandardOutput.ReadLineAsync();
   using(var cancel=new CancellationTokenSource()){
    if(await Task.WhenAny(pending,Task.Delay(120000,cancel.Token))!=pending){
     disposed=true;
     try{proc.Kill();}catch(InvalidOperationException){}
     throw new IOException("接收器响应超时");
    }
    cancel.Cancel();
   }
   var line=await pending;
   if(line==null)throw new IOException();
   return await Task.Run(()=>json.Deserialize<Reply>(line));
  }finally{gate.Release();}
 }
 public void Dispose(){
  disposed=true;
  if(proc==null)return;
  try{
   proc.StandardInput.Close();
   var limit=Stopwatch.StartNew();
   while(!proc.HasExited&&limit.ElapsedMilliseconds<1800)Thread.Sleep(25);
   if(!proc.HasExited)proc.Kill();
  }catch{}
  proc.Dispose();proc=null;
 }
}

partial class HubApp {
 readonly string home=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
 readonly bool demo;
 readonly string root,prefs;
 string saveError="";
 ToolStripMenuItem pinMenu;
 CheckBox pinBox;
 Options opt=new Options();
 Pipe worker;
 Form reader,settings;
 Forms.NotifyIcon tray;
 Forms.ContextMenuStrip menu;
 Drawing.Icon icon;
 EventWaitHandle wake;
 Forms.Timer timer=new Forms.Timer(),watch=new Forms.Timer();
 Data data=new Data();
 List<Row> rows=new List<Row>();
 string filter="未读",status="",today="";
 bool closing,loading,ready,failed;
 DateTime clickTime;
 static string Today(){return DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd");}
 HubApp(bool demo,EventWaitHandle wake){
  this.demo=demo;this.wake=wake;
  root=demo?Path.Combine(home,"Demo"):home;
  Directory.CreateDirectory(root);
  string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  #if CHECK
  local=Path.Combine(home,"TestProfile");
  #endif
  prefs=SettingsPath(local,home,demo);
  opt=LoadOptions(prefs,Path.Combine(root,"desktop.json"));
 }
 static string SettingsPath(string local,string install,bool isDemo){
  using(var hash=System.Security.Cryptography.SHA256.Create()){
   string id=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(install.ToUpperInvariant())),0,8).Replace("-","");
   return Path.Combine(local,"FreedomHub",id,isDemo?"Demo":"Main");
  }
 }
 static string[] Snapshots(string dir){
  if(!Directory.Exists(dir))return new string[0];
  return Directory.GetFiles(dir,"prefs-*.json")
   .Where(p=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(p),@"^prefs-[0-9]{19}-[0-9a-f]{32}[.]json$"))
   .OrderByDescending(p=>p,StringComparer.Ordinal).ToArray();
 }
 static Options LoadOptions(string dir,string legacy){
  var json=new JavaScriptSerializer();
  try{
   foreach(string file in Snapshots(dir)){
    try{
     var saved=json.Deserialize<Options>(File.ReadAllText(file));
     if(saved!=null)return saved;
    }catch(Exception){ /* Recover from an interrupted write using the previous profile. */ }
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  Options old=null;
  if(File.Exists(legacy)){
   try{old=json.Deserialize<Options>(File.ReadAllText(legacy));}catch(Exception){}
  }
  if(old==null)old=new Options();
  old.pin=false;
  return old;
 }
 static void WriteOptions(string dir,Options value){
  if(!Path.IsPathRooted(dir))throw new IOException("未找到用户目录");
  Directory.CreateDirectory(dir);
  var files=Snapshots(dir);
  long seq=DateTime.UtcNow.Ticks;
  if(files.Length!=0)seq=Math.Max(seq,1+long.Parse(Path.GetFileName(files[0]).Substring(6,19)));
  string path=Path.Combine(dir,"prefs-"+seq.ToString("D19",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N")+".json");
  byte[] bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value));
  using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
   stream.Write(bytes,0,bytes.Length);
   stream.Flush(true);
  }
  // Keep one previous complete snapshot. Cleanup never blocks a new save.
  foreach(string obsolete in files.Skip(1)){
   try{File.Delete(obsolete);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
 void Save(){
  try{WriteOptions(prefs,opt);saveError="";}
  catch(Exception ex){saveError=ex.GetType().Name+"  0x"+ex.HResult.ToString("X8");}
  UpdateStatus();
 }
 void SetPinned(bool value){
  opt.pin=value;win.TopMost=value;pinMenu.Checked=value;
  if(pinBox!=null&&!pinBox.IsDisposed)pinBox.Checked=value;
 }
 static int CheckPreferences(){
  string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FH-check-"+Guid.NewGuid().ToString("N"));
  try{
   Directory.CreateDirectory(dir);
   string file=SettingsPath(dir,"test",false);
   string legacy=Path.Combine(dir,"desktop.json");
   if(LoadOptions(file,legacy).pin || file==SettingsPath(dir,"test",true))return 11;
   File.WriteAllText(legacy,new JavaScriptSerializer().Serialize(new Options{pin=true,privacy=true,left=48}));
   Options state=LoadOptions(file,legacy);
   if(state.pin||!state.privacy||state.left!=48)return 12;
   state.pin=true;WriteOptions(file,state);
   if(!LoadOptions(file,legacy).pin)return 13;
   using(var locked=File.Open(Snapshots(file)[0],FileMode.Open,FileAccess.Read,FileShare.None)){
    state.pin=false;WriteOptions(file,state);
    if(LoadOptions(file,legacy).pin)return 14;
   }
   for(int i=0;i<20;i++){
    state.top=i;WriteOptions(file,state);
    if(LoadOptions(file,legacy).top!=i)return 15;
   }
   return 0;
  }catch(Exception){return 16;}
  finally{try{Directory.Delete(dir,true);}catch{}}
 }
 [STAThread] static void Main(string[] args){
  if(args.Length==1&&args[0]=="--check-preferences"){int result=CheckPreferences();Console.WriteLine("Preferences check: "+result);Environment.ExitCode=result;return;}
  bool demo=args.Contains("--demo");
  string id=@"Local\FreedomHub_"+AppDomain.CurrentDomain.BaseDirectory.ToLowerInvariant().GetHashCode().ToString("X")+(demo?"_Demo":"");
  bool created;
  using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,id,out created)){
   if(!created){ev.Set();return;}
   HubApp hub=null;
   try{
        EnablePixels();Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    #if CHECK
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    #endif
    hub=new HubApp(demo,ev);
    hub.Init();
    Application.Run(hub.win);
   }catch(Exception e){
    #if CHECK
    File.WriteAllText("failure.txt",e.ToString());Environment.ExitCode=1;
    #else
    MessageBox.Show("桌面端未能启动或已停止。\n"+e.Message+"\n请检查项目文件与 Python 环境。","Freedom Hub");
    #endif
   }finally{if(hub!=null)hub.Dispose();
   }
  }
 }

 // Ask the Windows 11 compositor to round the actual window, without an HRGN.
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 static void Frame(Form form){
  if(!form.IsHandleCreated)return;
  try{
   int corners=2;
   if(DwmSetWindowAttribute(form.Handle,33,ref corners,4)==0){
    if(form.Region!=null){var previous=form.Region;form.Region=null;previous.Dispose();}
    int edge=0x00E1DAD4;
    DwmSetWindowAttribute(form.Handle,34,ref edge,4);
    return;
   }
  }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
  Shape(form,8);
 }
 static Color Mix(Color a,Color b,float t){
  return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
 }
 static void Surface(Graphics g,Rectangle bounds,int radius,Color fill,Color stroke){
  var state=g.Save();
  g.SmoothingMode=SmoothingMode.AntiAlias;
  g.PixelOffsetMode=PixelOffsetMode.HighQuality;
  g.TranslateTransform(bounds.Left+.5f,bounds.Top+.5f);
  using(var path=Round(bounds.Width-1,bounds.Height-1,radius))
  using(var brush=new SolidBrush(fill)){
   g.FillPath(brush,path);
   if(stroke.A!=0)using(var pen=new Pen(stroke,1))g.DrawPath(pen,path);
  }
  g.Restore(state);
 }
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
 static float initial=1;
 static void EnablePixels(){
  try{if(!SetProcessDpiAwarenessContext(new IntPtr(-4)))SetProcessDPIAware();}
  catch(EntryPointNotFoundException){SetProcessDPIAware();}
  using(var g=Graphics.FromHwnd(IntPtr.Zero))initial=g.DpiX/96f;
  #if CHECK
  if(Environment.GetEnvironmentVariable("FH_TEST_150")=="1")initial=1.5f;
  #endif
 }
 static int Px(int n,float f){return (int)Math.Round(n*f);}
 static Rectangle Rect(int x,int y,int w,int h,float f){return new Rectangle(Px(x,f),Px(y,f),Px(w,f),Px(h,f));}
 static float Zoom(Control c){var form=c.FindForm() as PixelWindow;return form==null?initial:form.factor;}
 static void Line(Graphics g,string text,Font font,Rectangle bounds,Color color,TextFormatFlags align){
  var state=g.Save();
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
  TextRenderer.DrawText(g,text,font,bounds,color,align|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping);
  g.Restore(state);
 }
 class PixelWindow:Form{
  public float factor=initial;
  public Action resized;
  public int Px(int n){return HubApp.Px(n,factor);}
  public void ResizeDpi(float next){
   if(next<.75f||next>6||Math.Abs(next-factor)<.01f)return;
   float ratio=next/factor;factor=next;
   SuspendLayout();
   MinimumSize=Size.Empty;
   ClientSize=new Size(HubApp.Px(ClientSize.Width,ratio),HubApp.Px(ClientSize.Height,ratio));
   ResizeChildren(this,ratio);
   if(resized!=null)resized();else MinimumSize=Size;
   ResumeLayout();Invalidate(true);
  }
  void ResizeChildren(Control parent,float ratio){
   foreach(Control c in parent.Controls){
    if(!(c.Tag is Rectangle))continue;
    var r=(Rectangle)c.Tag;
    c.Bounds=Rect(r.X,r.Y,r.Width,r.Height,factor);
    if(c is ListBox)((ListBox)c).ItemHeight=Px(98);
    ResizeChildren(c,ratio);
    if(!(c is Panel))c.Font=Scaled(c.Font,ratio);
   }
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x02E0 && resized!=null){
    var b=(Bounds)Marshal.PtrToStructure(m.LParam,typeof(Bounds));
    Location=new Point(b.l,b.t);
    ResizeDpi((m.WParam.ToInt64()&65535)/96f);m.Result=IntPtr.Zero;return;
   }
   base.WndProc(ref m);
  }
 }
 class Mark:Control {
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.Clear(Parent.BackColor);
   Surface(g,ClientRectangle,9,C("107B6F"),Color.Transparent);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   g.ScaleTransform(Zoom(this),Zoom(this));g.FillPolygon(Brushes.White,new Point[]{new Point(8,7),new Point(25,7),new Point(22,11),new Point(12,11),new Point(12,15),new Point(21,15),new Point(18,19),new Point(12,19),new Point(12,25),new Point(8,25)});
  }
 }
 class SoftLabel:Label {
  protected override void OnPaint(PaintEventArgs e){
   Line(e.Graphics,Text,Font,ClientRectangle,ForeColor,TextAlign==ContentAlignment.MiddleCenter?TextFormatFlags.HorizontalCenter:TextAlign==ContentAlignment.MiddleRight?TextFormatFlags.Right:TextFormatFlags.Left);
  }
 }
 // UI-thread clock. Retarget from the last painted value, never queue frames.
 sealed class Motion {
  static readonly Forms.Timer clock=new Forms.Timer{Interval=10};
  static readonly HashSet<Motion> live=new HashSet<Motion>();
  static Motion(){clock.Tick+=(s,e)=>{
   long now=Stopwatch.GetTimestamp();
   foreach(var m in live.ToArray())if(live.Contains(m))m.Step(now);
  };}
  long start;
  int duration;
  Action<float> paint;
  public bool Running{get{return live.Contains(this);}}
  public void Stop(){if(live.Remove(this)&&live.Count==0)clock.Stop();paint=null;}
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
  public void Play(Control owner,int ms,Action<float> draw){
   Stop();
   int enabled;
   if(!owner.Visible||!owner.IsHandleCreated||!SystemInformation.IsMenuAnimationEnabled||(SystemParametersInfo(0x1042,0,out enabled,0)&&enabled==0)){draw(1);return;}
   duration=ms;start=Stopwatch.GetTimestamp();paint=draw;live.Add(this);clock.Start();
  }
  void Step(long now){
   float t=Math.Max(0,(float)((now-start)*1000.0/Stopwatch.Frequency/duration));
   var draw=paint;
   if(t>=1){Stop();draw(1);}
   else draw(t*t*(3-2*t));
  }
 }
 class SoftButton:Button {
  readonly Motion tone=new Motion(),push=new Motion();
  Color face;
  float depth;
  bool inside;
  public SoftButton(){
   DoubleBuffered=true;
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
  }
  void Shade(){
   Color goal=inside?FlatAppearance.MouseOverBackColor:BackColor;
   Color from=face.IsEmpty?BackColor:face;
   tone.Play(this,inside?125:165,t=>{face=Mix(from,goal,t);Invalidate();});
  }
  void Press(float target){
   float from=depth;
   push.Play(this,target>0?65:130,t=>{depth=from+(target-from)*t;Invalidate();});
  }
  protected override void OnBackColorChanged(EventArgs e){base.OnBackColorChanged(e);if(tone!=null)Shade();}
  protected override void Dispose(bool disposing){if(disposing){tone.Stop();push.Stop();}base.Dispose(disposing);}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);inside=true;Shade();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);inside=false;Shade();Press(0);}
  protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left)Press(1);base.OnMouseDown(e);}
  protected override void OnMouseUp(MouseEventArgs e){Press(0);base.OnMouseUp(e);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.Clear(Parent.BackColor);
   Color bg=Mix(face.IsEmpty?BackColor:face,C("0A453E"),.15f*depth);
   Surface(g,ClientRectangle,Px(Height==Px(31,Zoom(this))?14:10,Zoom(this)),bg,Focused&&ShowFocusCues?C("2D8577"):Color.Transparent);
   Line(g,Text,Font,ClientRectangle,Enabled?ForeColor:SystemColors.GrayText,TextFormatFlags.HorizontalCenter);
  }
 }
 class SmoothPanel:Panel {
  public SmoothPanel(){DoubleBuffered=true;ResizeRedraw=true;}
 }
 class Sheet:SmoothPanel {
  #if CHECK
  public void CheckAt(int x,int y){OnMouseClick(new MouseEventArgs(MouseButtons.Left,1,x,y,0));}
  #endif
  int P(int n){return Px(n,Zoom(this));}
  public Row row;
  public string today;
  bool hot;
  void Edge(bool value){
   if(row==null||hot==value)return;
   hot=value;
   using(var edge=new Region(ClientRectangle)){
    edge.Exclude(Rectangle.Inflate(ClientRectangle,-P(7),-P(7)));
    Invalidate(edge);
   }
  }
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Edge(true);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Edge(false);}
  protected override void OnPaintBackground(PaintEventArgs e){
   var g=e.Graphics;
   g.Clear(Parent.BackColor);
   Surface(g,new Rectangle(1,2,Width-2,Height-2),P(15),C("E0E9E7"),Color.Transparent);
   Surface(g,new Rectangle(0,0,Width,Height-2),P(15),Color.White,hot?C("9DCEC3"):C("E1EBE9"));
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);if(row==null)return;
   var g=e.Graphics;var r=row.r;var i=row.i;
   using(var small=At(Zoom(this),9.25f))using(var label=At(Zoom(this),9f,true,"Segoe UI"))
   using(var title=At(Zoom(this),11.5f,true))using(var copy=At(Zoom(this),10f)){
    Rectangle badge=Rect(15,12,32,20,Zoom(this));
    Surface(g,badge,P(9),C(i.priority=="P0"?"FDE6E7":i.priority=="P1"?"FFF0D8":"EAF0F5"),Color.Transparent);
    Line(g,i.priority,label,badge,C(i.priority=="P0"?"A12432":i.priority=="P1"?"A25C0C":"426583"),TextFormatFlags.HorizontalCenter);
    Line(g,r.category+Tags(i),small,new Rectangle(P(55),P(11),Width-P(159),P(22)),C("237567"),TextFormatFlags.Left);
    Line(g,i.action_required?Due(i):(r.date==today?"今天":r.date.Substring(5))+"  "+r.time,small,new Rectangle(Width-P(103),P(11),P(87),P(22)),C(Due(i).StartsWith("逾期")?"AC422C":"63787D"),TextFormatFlags.Right);
    int x=P(42);
    TickBox(g,16,40,Zoom(this),i.Checked);
    Line(g,(i.star==1?"★  ":"")+i.title,title,new Rectangle(x,P(36),Width-x-P(16),P(25)),C(i.Checked?"627576":"173238"),TextFormatFlags.Left);
    Line(g,i.summary,copy,new Rectangle(P(16),P(63),Width-P(32),P(23)),C("53696F"),TextFormatFlags.Left);
   }
  }
 }

 class PanelForm:PixelWindow {
  protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);Frame(this);}
  public PanelForm(){DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;}
 }
 PanelForm win=new PanelForm();
 ToolTip hints=new ToolTip();
 Label badge,heading,date,notice,statusText;
 Button fold,eye;
 Panel feed,grip;
 readonly string[] tabNames={"未读","全部","待办","重点"};
 Button[] tabs=new Button[4];
 static bool Match(Item i,string f){
  switch(f){
   case "全部":case "全部消息":return !i.IsTask;
   case "所有条目":return true;
   case "未读":return !i.IsTask&&i.seen==0;
   case "已读":return !i.IsTask&&i.seen!=0;
   case "收藏":return i.star!=0;
   case "待办":return i.action_required;
   case "已完成":return i.done;
   case "重点":return i.focus;
   case "研究":return i.zone=="研究";
   default:return i.priority==f;
  }
 }
 static string Tags(Item i){
  return (i.focus?" · 重点":i.zone=="研究"?" · 研究":"")+(i.done?" · 已完成":i.action_required?" · 待办":"");
 }

 static Color C(string s){return ColorTranslator.FromHtml("#"+s);}
 static Font Face(float size=9.5f,bool bold=false,string family="Microsoft YaHei UI"){return new Font(family,size*initial*96f/72f,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
 static Font Scaled(Font font,float scale){
  return new Font(font.FontFamily,font.Size*scale,font.Style,GraphicsUnit.Pixel);
 }
 static Font At(float zoom,float points,bool bold=false,string family="Microsoft YaHei UI"){
  return new Font(family,points*zoom*96f/72f,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
 }
 static GraphicsPath Round(int w,int h,int radius){
  int d=radius*2;
  var path=new GraphicsPath();
  path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);
  path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();return path;
 }
 static void Shape(Control c,int r){using(var path=Round(c.Width,c.Height,r)){var old=c.Region;c.Region=new Region(path);if(old!=null)old.Dispose();}}
 static T Put<T>(Control host,T ctrl,int x,int y,int w,int h) where T:Control{
  ctrl.Tag=new Rectangle(x,y,w,h);ctrl.Bounds=Rect(x,y,w,h,Zoom(host));host.Controls.Add(ctrl);if(!(ctrl is Panel)&&Math.Abs(Zoom(host)-initial)>.01f)ctrl.Font=Scaled(ctrl.Font,Zoom(host)/initial);return ctrl;
 }
 static Label Text(Control host,string msg,int x,int y,int w,int h,float size=9.5f,string color="183B40",bool bold=false){
  return Put(host,new SoftLabel{Text=msg,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,BackColor=Color.Transparent,ForeColor=C(color),Font=Face(size,bold)},x,y,w,h);
 }
 static Button Btn(Control host,string name,int x,int y,int w,int h,Action click,string bg="E0EEEA",string fg="1F514C"){
  var b=Put(host,new SoftButton{Text=name,UseMnemonic=false,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,Font=Face(9.5f),BackColor=C(bg),ForeColor=C(fg),TabStop=true},x,y,w,h);
  b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=C(bg=="126C5D"?"105449":"C5E4DC");
  b.Click+=(s,e)=>click();return b;
 }
 Button Glyph(Control host,string symbol,string hint,int x,int y,Action click,string bg="DDF3ED"){
  var b=Btn(host,symbol,x,y,31,31,click,bg);b.Font=Face(10.5f,false,"Segoe MDL2 Assets");hints.SetToolTip(b,hint);return b;
 }
 void Tell(string msg){if(!closing)MessageBox.Show(win,msg,"Freedom Hub",MessageBoxButtons.OK,MessageBoxIcon.Information);}
 void Init(){
  win.Text=demo?"Freedom Hub · 演示":"Freedom Hub";win.Opacity=Math.Min(1,Math.Max(.65,opt.opacity));
  win.BackColor=C("F3F7F7");win.Font=Face();win.Width=win.Px(350);win.resized=()=>{win.Width=win.Px(350);if(feed!=null)LayoutPanel();};
  win.FormClosing+=(s,e)=>{if(!closing&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
  win.AllowDrop=true;win.DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
  win.DragDrop+=(s,e)=>{if(ready&&e.Data.GetDataPresent(DataFormats.FileDrop))Import((string[])e.Data.GetData(DataFormats.FileDrop));};
  win.KeyPreview=true;win.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Hide();};
  MakeTray();SetPinned(opt.pin);win.Icon=icon;
  grip=Put(win,new Panel{BackColor=C("DDF3ED")},0,0,350,54);
  Put(grip,new Mark(),14,11,32,32);
  Text(grip,"Freedom Hub",52,8,130,37,12,"153F3A",true).Font=Face(11.7f,true,"Segoe UI");
  badge=Text(grip,"",181,11,65,32,9,"106A59",true);
  foreach(Control part in grip.Controls.Cast<Control>().Concat(new[]{grip})){
   part.Cursor=Cursors.SizeAll;part.MouseDown+=StartDrag;part.MouseMove+=Drag;part.MouseUp+=EndDrag;
   part.DoubleClick+=(s,e)=>Fold();
  }
  Glyph(grip,"\uE712","更多操作",244,12,()=>menu.Show(Cursor.Position));
  fold=Glyph(grip,"\uE70E","折叠 / 展开",277,12,Fold);
  Glyph(grip,"\uE921","收起到系统托盘",310,12,Hide);
  heading=Text(win,"",18,64,280,27,13,"163C3B",true);
  date=Text(win,"",18,92,315,20,9,"587475");
  eye=Glyph(win,"\uE7B3","隐私模式 · 隐藏内容并暂停提醒",303,64,Privacy,"F3F7F7");
  for(int j=0;j<tabNames.Length;j++){
   string f=tabNames[j];
   tabs[j]=Btn(win,f,14+j*81,121,79,32,()=>{filter=f;feed.AutoScrollPosition=Point.Empty;Render();});
  }
  notice=Text(win,"",17,156,317,26,9,"965921");
  notice.Cursor=Cursors.Hand;notice.Click+=(sender,eventArgs)=>{if(Issues().Length>0)Tell(String.Join("\n",Issues()));};
  feed=Put(win,new SmoothPanel{AutoScroll=true},14,162,322,330);
  Btn(win,"全部报告",14,501,156,38,()=>Read(null));
  Btn(win,"＋  导入报告",179,501,156,38,Pick,"126C5D","FFFFFF");
  statusText=Text(win,"正在连接本地收件箱…",17,543,283,32,8.5f,"587475");
  Glyph(win,"\uE72C","立即刷新",302,544,async()=>await Scan(true),"F3F7F7");
  var area=Screen.PrimaryScreen.WorkingArea;
  float previous=opt.screenScale>0?opt.screenScale:1f;
  win.Left=opt.left==-99999?area.Right-win.Width-16:(int)(opt.left*initial/previous);win.Top=opt.top==-99999?area.Top+16:(int)(opt.top*initial/previous);
  opt.left=win.Left;opt.top=win.Top;opt.screenScale=initial;
  win.Shown+=async(s,e)=>{
   #if !CHECK
   try{win.ResizeDpi(GetDpiForWindow(win.Handle)/96f);}catch(EntryPointNotFoundException){}
   #endif
   if(!demo&&Environment.GetCommandLineArgs().Contains("--quiet"))win.Hide();
   await Connect();
   if(closing)return;
   timer.Interval=2000;timer.Tick+=async(a,b)=>await Scan(false);timer.Start();
   #if CHECK
   await Test();
   #endif
  };
  watch.Interval=400;watch.Tick+=(s,e)=>{if(wake.WaitOne(0))Restore();};watch.Start();
  Render();
 }
 Point? offset;
 Point dragOrigin,mouseOrigin;
 bool dragging;
 void StartDrag(object sender,MouseEventArgs e){
  offset=null;dragging=false;
  if(e.Button!=MouseButtons.Left || e.Clicks>1)return;
  mouseOrigin=Cursor.Position;dragOrigin=win.Location;
  offset=win.PointToClient(mouseOrigin);
 }
 void Drag(object sender,MouseEventArgs e){
  if(!offset.HasValue||e.Button!=MouseButtons.Left)return;
  Point cursor=Cursor.Position;
  if(!dragging){
   Size threshold=SystemInformation.DragSize;
   if(Math.Abs(cursor.X-mouseOrigin.X)<Math.Max(4,threshold.Width)&&Math.Abs(cursor.Y-mouseOrigin.Y)<Math.Max(4,threshold.Height))return;
   dragging=true;
  }
  win.Location=new Point(cursor.X-offset.Value.X,cursor.Y-offset.Value.Y);
 }
 void EndDrag(object sender,MouseEventArgs e){
  bool moved=dragging&&offset.HasValue&&e.Button==MouseButtons.Left;
  offset=null;dragging=false;
  if(!moved)return;
  Position(true);
  if(win.Location==dragOrigin)return;
  opt.left=win.Left;opt.top=win.Top;Save();
 }
 void Position(bool snap){
  var a=Screen.FromRectangle(win.Bounds).WorkingArea;
  int l=a.Left,r=a.Right-win.Width,t=a.Top,b=a.Bottom-win.Height;
  win.Left=Math.Max(l,Math.Min(r,win.Left));win.Top=Math.Max(t,Math.Min(b,win.Top));
  if(snap){if(win.Left-l<15)win.Left=l;if(r-win.Left<15)win.Left=r;if(win.Top-t<15)win.Top=t;if(b-win.Top<15)win.Top=b;}
 }
 readonly Motion roll=new Motion();
 void Fold(){opt.folded=!opt.folded;LayoutPanel(true);Save();}
 void LayoutPanel(bool animate=false){
  animate=animate||roll.Running;
  roll.Stop();
  int start=win.Height;
  int y=win.Px(notice.Text==""?162:186);
  feed.Top=y;feed.Height=Math.Min(Math.Max(win.Px(132),Screen.FromRectangle(win.Bounds).WorkingArea.Height-y-win.Px(112)),win.Px(feed.Controls.Count==1?184:feed.Controls.Count==2?216:324));
  int baseY=feed.Bottom+win.Px(6);
  foreach(Control c in win.Controls){
   if(c==grip)continue;
   c.Visible=animate||!opt.folded;
   if(c==statusText||c.Top>=win.Px(300))c.Top=baseY+(c==statusText||c.Width==win.Px(31)?win.Px(43):0);
  }
  notice.Visible=(animate||!opt.folded)&&notice.Text!="";
  int goal=opt.folded?win.Px(54):baseY+win.Px(82);
  fold.Text=opt.folded?"\uE70D":"\uE70E";
  Action<float> resize=t=>{
   int h=(int)Math.Round(start+(goal-start)*t);
   if(win.Height!=h){
    win.Height=h;
    if(win.Region!=null)Shape(win,8);
    Position(false);
   }
   if(t==1){
    if(opt.folded)foreach(Control c in win.Controls)if(c!=grip)c.Visible=false;
    Frame(win);Position(false);
   }
  };
  if(animate&&start!=goal)roll.Play(win,opt.folded?185:220,resize);
  else resize(1);
 }
 void Privacy(){
  opt.privacy=!opt.privacy;
  if(opt.privacy && reader!=null)reader.Close();
  if(opt.privacy && settings!=null)settings.Close();
  Save();Render();
 }
 void Hide(){if(reader!=null)reader.Close();if(settings!=null)settings.Close();win.Hide();}
 void Restore(){if(!win.Visible&&filter!="未读"){filter="未读";feed.AutoScrollPosition=Point.Empty;Render();}win.Show();win.Activate();Position(false);}
 void Exit(){if(maintenance){Tell("备份或恢复正在进行，请稍后退出。");return;}closing=true;timer.Stop();win.Close();}
 void Dispose(){
  closing=true;roll.Stop();timer.Stop();watch.Stop();
  hints.Dispose();
  if(tray!=null){tray.Visible=false;tray.Dispose();}
  if(menu!=null)menu.Dispose();
  if(icon!=null)icon.Dispose();
  if(worker!=null)worker.Dispose();
 }
 void MakeTray(){
  icon=Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
  menu=new Forms.ContextMenuStrip();
  menu.Items.Add("显示 / 收起",null,(s,e)=>{if(win.Visible)Hide();else Restore();});
  menu.Items.Add("折叠 / 展开",null,(s,e)=>{Restore();Fold();});
  pinMenu=new ToolStripMenuItem("悬浮栏置顶");
  pinMenu.Click+=(s,e)=>{SetPinned(!opt.pin);Save();};
  menu.Items.Add(pinMenu);
  menu.Items.Add("历史报告",null,(s,e)=>Read(null));
  menu.Items.Add("立即刷新",null,async(s,e)=>await Scan(true));
  menu.Items.Add("隐私模式  开 / 关",null,(s,e)=>Privacy());
  menu.Items.Add("立即备份",null,async(s,e)=>await Backup(true));
  menu.Items.Add("恢复备份…",null,(s,e)=>Recover());
  menu.Items.Add("设置   ·   v1.0.0",null,(s,e)=>Settings());
  menu.Items.Add(new Forms.ToolStripSeparator());
  menu.Items.Add(demo?"启动正式版":"启动演示版",null,(s,e)=>Process.Start(Assembly.GetExecutingAssembly().Location,demo?"":"--demo"));
  menu.Items.Add("退出"+(demo?"演示版":" Freedom Hub"),null,(s,e)=>Exit());
  tray=new Forms.NotifyIcon{Icon=icon,Text=win.Text,ContextMenuStrip=menu,Visible=true};
  tray.MouseClick+=async(s,e)=>{
   if(e.Button!=Forms.MouseButtons.Left)return;
   var stamp=clickTime=DateTime.UtcNow;
   await Task.Delay(Forms.SystemInformation.DoubleClickTime);
   if(!closing && stamp==clickTime){if(win.Visible)Hide();else Restore();}
  };
  tray.MouseDoubleClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left){clickTime=DateTime.MinValue;Read(null,true);}};
  tray.BalloonTipClicked+=(s,e)=>Restore();
 }


 // Health checks and recovery are local to the active profile.
 DateTime nextRetry,backupRetry;
 int retrySeconds=2;
 string lastOK="",backupDay="",warning="",missing="";
 bool maintenance;
 void DelayReconnect(){
  ready=false;failed=true;
  nextRetry=DateTime.UtcNow.AddSeconds(retrySeconds);
  status="连接中断，"+retrySeconds+" 秒后重试"+(lastOK==""?"":" · 上次成功 "+lastOK);
  retrySeconds=Math.Min(120,retrySeconds*2);UpdateStatus();
 }
 async Task Backup(bool manual){
  if(maintenance||!ready){if(manual)Tell("请等待接收器就绪后再试。");return;}
  maintenance=true;
  try{
   var r=await Send(new{cmd="backup",daily=!manual,settings=opt});
   if(r==null||String.IsNullOrEmpty(r.snapshot)){
    warning="备份失败，请检查磁盘空间和目录权限";
    backupRetry=DateTime.UtcNow.AddMinutes(10);
    if(manual)Tell(warning);
   }else{
    if(!manual)backupDay=Today();
    warning="";
    if(manual)Tell("备份校验通过。\n"+Path.Combine(root,"Backups","Recovery",r.snapshot));
   }
   if(!closing){UpdateStatus();Render();}
  }finally{maintenance=false;}
 }
 async void Recover(){
  if(!ready||maintenance||opt.privacy){Tell("请在接收器就绪且关闭隐私模式后恢复。");return;}
  string dir=Path.Combine(root,"Backups","Recovery");
  if(!Directory.Exists(dir)){Tell("当前还没有恢复点。");return;}
  string file;
  using(var dlg=new OpenFileDialog{InitialDirectory=dir,Filter="Freedom Hub 备份|FH-*.sqlite3",Title="选择本机恢复点"}){
   if(dlg.ShowDialog(win)!=DialogResult.OK)return;
   if(!String.Equals(Path.GetDirectoryName(dlg.FileName),dir,StringComparison.OrdinalIgnoreCase)){Tell("请选择当前恢复目录中的文件。");return;}
   file=Path.GetFileName(dlg.FileName);
  }
  if(MessageBox.Show(win,"将恢复报告库、已读、待办、截止日期及设置。\n恢复前会自动备份当前状态。原始 Markdown 不变，目录中的文件会重新扫描。\n\n"+file+"\n\n继续恢复吗？","恢复确认",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  if(maintenance||!ready)return;
  maintenance=true;win.Enabled=false;
  if(reader!=null)reader.Close();if(settings!=null)settings.Close();
  string result="恢复失败，请查看状态栏。";
  try{
   var r=await Send(new{cmd="restore",name=file,settings=opt});
   if(r!=null){
    result="报告库已恢复。恢复前的状态保存在\n"+r.snapshot;
    var restored=new JavaScriptSerializer().Deserialize<Options>(r.prefs);
    opt=restored;SetPinned(opt.pin);win.Opacity=Math.Max(.65,Math.Min(1,opt.opacity));
    win.Location=new Point((int)(opt.left*win.factor/Math.Max(.75f,opt.screenScale)),(int)(opt.top*win.factor/Math.Max(.75f,opt.screenScale)));
    filter="未读";Save();Render();Position(false);
    await Connect();
    if(saveError!="")result+="\n设置保存失败，请检查目录权限。";
   }else result=status;
  }catch(Exception){result+="\n设置未能完全恢复，请检查设置。";}
  finally{maintenance=false;if(!closing)win.Enabled=true;}
  if(!closing)Tell(result);
 }
 const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 string RunName(){return "FreedomHub-"+new DirectoryInfo(prefs).Parent.Name;}
 bool StartsAtLogin(){
  if(demo)return false;
  try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))return key!=null&&key.GetValue(RunName())!=null;}
  catch{return false;}
 }
 bool Login(bool enable,bool quiet){
  try{
   using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)){
    if(enable)key.SetValue(RunName(),"\""+Application.ExecutablePath+"\""+(quiet?" --quiet":""));
    else key.DeleteValue(RunName(),false);
   }
   return true;
  }catch{Tell("无法修改当前用户的登录启动项，请检查 Windows 权限。");return false;}
 }
 static string Due(Item i){
  if(!i.action_required)return "";
  if(String.IsNullOrEmpty(i.due_date)||i.due_date.Length!=10)return "无期限";
  int diff=String.CompareOrdinal(i.due_date,Today());
  string day=i.due_date.Substring(5);
  return diff<0?"逾期 "+day:diff==0?"今天到期":i.due_date.Substring(0,4)==Today().Substring(0,4)?day+" 到期":i.due_date;
 }
 static IEnumerable<Row> Sorted(IEnumerable<Row> items,string mode){
  return mode=="待办"?items.OrderBy(x=>String.IsNullOrEmpty(x.i.due_date)?"9999-99-99":x.i.due_date):items;
 }
 async void SetDue(Row row,string day){
  if(await Send(new{cmd="deadline",k=row.r.k,id=row.i.id,due=day})==null&&!closing)Tell("截止日期未保存，请重试。");
 }
 void DueMenu(ContextMenuStrip m,Row row){
  if(!row.i.action_required)return;
  var item=new ToolStripMenuItem("截止日期  ·  "+Due(row.i));
  item.DropDownItems.Add("今天",null,(a,b)=>SetDue(row,Today()));
  item.DropDownItems.Add("明天",null,(a,b)=>SetDue(row,DateTime.UtcNow.AddHours(8).AddDays(1).ToString("yyyy-MM-dd")));
  item.DropDownItems.Add("选择日期…",null,(a,b)=>{
   using(var d=Dialog("截止日期",300,125)){
    var date=Put(d,new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd"},20,17,260,34);
    DateTime value;
    if(DateTime.TryParse(row.i.due_date,out value)&&value>=date.MinDate&&value<=date.MaxDate)date.Value=value;
    Btn(d,"保存日期",20,66,260,36,()=>d.DialogResult=DialogResult.OK,"126C5D","FFFFFF");
    if(d.ShowDialog()==DialogResult.OK)SetDue(row,date.Value.ToString("yyyy-MM-dd"));
   }
  });
  item.DropDownItems.Add("无期限",null,(a,b)=>SetDue(row,""));
  item.DropDownItems.Add("采用报告原值",null,(a,b)=>SetDue(row,null));
  m.Items.Add(item);
 }
 string MissingReports(){
  if(String.IsNullOrWhiteSpace(opt.expected)||!ready||failed||opt.privacy||DateTime.UtcNow.AddHours(8).Hour<opt.hour)return "";
  var ids=new HashSet<string>(data.reports.Where(r=>r.latest&&r.date==Today()).Select(r=>new JavaScriptSerializer().Deserialize<string[]>(r.k)[0]));
  var absent=opt.expected.Split(new[]{',','，',' '},StringSplitOptions.RemoveEmptyEntries).Where(id=>!ids.Contains(id)).Distinct().ToArray();
  return absent.Length==0?"":"今日未收到 · "+String.Join("、",absent);
 }

 async Task Connect(){
  ready=false;
  if(worker!=null)worker.Dispose();
  try{worker=new Pipe(root,demo);}catch{DelayReconnect();status="找不到 Python，将自动重试";UpdateStatus();return;}
  var r=await Send(new{cmd="open",folder=opt.folder,recursive=opt.recursive});
  if(ready){retrySeconds=2;nextRetry=DateTime.MinValue;}
  else if(r==null&&nextRetry<=DateTime.UtcNow){string why=status;DelayReconnect();status=why+" · 自动重试";UpdateStatus();}
 }
 async Task<Reply> Send(object req){
  var active=worker;
  try{
   var res=await active.Request(req);
   if(active!=worker)return null;
   if(closing)return null;
   if(res.error!=null){
    status=res.error;failed=true;UpdateStatus();return null;
   }
   if(res.status!=null){
    status=res.status;failed=!status.StartsWith("最近扫描");
    if(!failed)lastOK=DateTime.UtcNow.AddHours(8).ToString("MM-dd HH:mm");
    else if(lastOK!="")status+=" · 上次成功 "+lastOK;
   }
   if(res.state!=null){
    data=res.state;ready=true;
    rows=data.reports.SelectMany(r=>r.items.Select(i=>new Row{r=r,i=i})).OrderByDescending(x=>x.r.date).ThenBy(x=>x.i.priority).ThenByDescending(x=>x.r.time).ToList();
    Render();if(reader!=null)RefreshReader(true);
   }else if(today!=Today()){Render();if(reader!=null)RefreshReader(true);}
   UpdateStatus();
   if(res.alerts!=null && res.alerts.Length>0 && opt.alerts && !opt.privacy && !demo && !FullScreen()){
    tray.ShowBalloonTip(5000,"Freedom Hub",res.alerts.Length+" 条重要信息已更新，请在私密环境查看。",Forms.ToolTipIcon.Info);
   }
   if(res.message!=null)Tell(opt.privacy?"导入已处理，关闭隐私模式后查看。":res.message);
   return res;
  }catch(Exception){
   if(!closing&&active==worker)DelayReconnect();
   return null;
  }
 }
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [StructLayout(LayoutKind.Sequential)] struct Bounds{public int l,t,r,b;}
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Bounds rect);
 static bool FullScreen(){
  var h=GetForegroundWindow();Bounds r;
  var a=Forms.Screen.FromHandle(h).Bounds;
  return GetWindowRect(h,out r)&&r.l<=a.Left&&r.t<=a.Top&&r.r>=a.Right&&r.b>=a.Bottom;
 }
 async Task Scan(bool force){
  if(loading || closing||maintenance)return;
  loading=true;
  try{
   if(ready)await Send(new{cmd=force?"refresh":"tick"});
   else if(force||DateTime.UtcNow>=nextRetry)await Connect();
   if(!closing&&ready){
    if(backupDay!=Today()&&DateTime.UtcNow>=backupRetry)await Backup(false);
    if(!closing&&missing!=MissingReports())Render();
   }
  }finally{loading=false;}
 }

 void UpdateStatus(){
  bool ok=!failed&&status.StartsWith("最近扫描");
  statusText.Text=ok?"●  "+status:status;
  statusText.ForeColor=C(ok?"34776B":"996126");
  if(saveError!=""){
   statusText.Text="设置仅本次生效  ·  "+(ok?"正在监听":"请检查接收器");
   statusText.ForeColor=C("996126");
  }
  hints.SetToolTip(statusText,opt.privacy?"":data.inbox+"\n"+status+(saveError==""?"":"\n设置未写入  "+saveError));
 }
 void Pick(){
  using(var dlg=new OpenFileDialog{Filter="Markdown 报告|*.md",Multiselect=true})if(dlg.ShowDialog(win)==DialogResult.OK)Import(dlg.FileNames);
 }
 async void Import(string[] files){await Send(new{cmd="import",paths=files});}
 string[] Issues(){
  return opt.privacy?new string[0]:new[]{warning,missing}.Concat(data.errors).Where(x=>!String.IsNullOrEmpty(x)).Take(12).ToArray();
 }
 void Render(){
  today=Today();
  var all=rows.Where(x=>x.r.latest).ToList();
  int unread=all.Count(x=>Match(x.i,"未读"));
  string count=unread>99?"99+":unread.ToString();
  badge.Text=demo?"演示 "+count:count+" 未读";
  tray.Text=win.Text+" · "+count+" 未读";
  int n=data.reports.Count(x=>x.latest&&x.date==today);
  int tasks=all.Count(x=>x.i.action_required);
  int overdue=all.Count(x=>Due(x.i).StartsWith("逾期"));
  int due=all.Count(x=>Due(x.i)=="今天到期");
  heading.Text=opt.privacy?"隐私模式":(demo?"演示 · ":"")+"今日 "+n+" 份报告";
  date.Text=opt.privacy?"内容已隐藏，提醒已暂停":"未读 "+unread+"    待办 "+tasks+"    今日到期 "+due+"    逾期 "+overdue;
  date.ForeColor=C(overdue>0&&!opt.privacy?"AA4A28":"48716B");
  eye.Text=opt.privacy?"\uED1A":"\uE7B3";
  missing=MissingReports();
  var issues=Issues();
  notice.Text=issues.FirstOrDefault()??"";
  hints.SetToolTip(notice,String.Join("\n",issues));
  for(int j=0;j<tabNames.Length;j++){
   string f=tabNames[j];
   tabs[j].Text=f+"  "+all.Count(x=>Match(x.i,f));
   tabs[j].BackColor=C(f==filter?"D4EBE5":"F3F7F7");
  }
  var matches=Sorted(all.Where(x=>Match(x.i,filter)),filter).ToList();
  int scroll=feed.VerticalScroll.Value;feed.SuspendLayout();
  feed.AutoScrollPosition=Point.Empty;
  while(feed.Controls.Count>0)feed.Controls[0].Dispose();
  if(opt.privacy||matches.Count==0){
   var box=Put(feed,new Sheet{BackColor=Color.White},0,0,322,178);
   var art=Text(box,opt.privacy?"\uE72E":all.Count==0?"\uE896":"\uE73E",0,23,322,34,16,"287569");art.Font=At(Zoom(art),19,false,"Segoe MDL2 Assets");
   var title=Text(box,opt.privacy?"隐私模式已开启":all.Count==0?"把报告拖到这里":"暂无"+filter+"消息",0,62,322,26,11,"194C49",true);
   var info=Text(box,opt.privacy?"内容已隐藏，提醒已暂停":all.Count==0?"也可将 .md 文件放入收件箱":filter=="重点"?"P0、P1、高分商机或手动标记的消息":filter=="待办"?"在「已完成」里取消勾选即可恢复":filter=="全部"?"需要确认或执行的事项请到「待办」查看":"在「全部」里取消勾选即可恢复未读",0,89,322,21,9,"5F7475");
   art.TextAlign=title.TextAlign=info.TextAlign=ContentAlignment.MiddleCenter;
   if(!opt.privacy&&all.Count==0)Btn(box,demo?"载入演示报告":"打开收件箱",94,123,134,34,async()=>{if(demo)await Send(new{cmd="samples"});else OpenFolder();});
  }else{
   int k=0;
   foreach(var row in matches.Take(30)){
    var card=Put(feed,new Sheet{BackColor=Color.White,row=row,today=today,Cursor=Cursors.Hand,AccessibleName=row.i.title,AccessibleRole=AccessibleRole.PushButton},0,k++*108,matches.Count>3?302:322,101);

    card.MouseClick+=(s,e)=>{if(e.Button!=MouseButtons.Left)return;
     if(e.X<win.Px(43)&&e.Y>=win.Px(31)&&e.Y<=win.Px(66))ToggleBox(row);
     else Read(row);};
    var menuItem=new ContextMenuStrip();
    var i=row.i;
    if(!i.IsTask)menuItem.Items.Add(i.seen==0?"标为已读":"标为未读",null,(a,b)=>ToggleSeen(row));
    menuItem.Items.Add(i.focus?"取消重点":"设为重点",null,(a,b)=>Change(row,"focus",!i.focus));
    menuItem.Items.Add(i.star==1?"取消收藏":"收藏",null,(a,b)=>Change(row,"star",i.star==0));
    menuItem.Items.Add(i.done?"恢复待办":i.action_required?"完成待办":"转为待办",null,(a,b)=>ToggleTask(row));
    if(i.action_required||i.done)menuItem.Items.Add("转回消息",null,(a,b)=>Change(row,"todo",false));
    DueMenu(menuItem,row);
    card.ContextMenuStrip=menuItem;
    card.Disposed+=(a,b)=>menuItem.Dispose();
   }
  }
  feed.ResumeLayout();LayoutPanel();if(scroll>0)feed.AutoScrollPosition=new Point(0,scroll);UpdateStatus();
 }
 void OpenFolder(){
  try{if(!Directory.Exists(data.inbox))throw new IOException();Process.Start(new ProcessStartInfo(data.inbox){UseShellExecute=true});}
  catch{Tell("无法打开收件箱，请在设置中检查目录。");}
 }



 Form Dialog(string title,int w,int h){
  var d=new PixelWindow{Text=win.Text+"  /  "+title,ClientSize=new Size(Px(w,initial),Px(h,initial)),StartPosition=FormStartPosition.CenterScreen,Icon=icon,Font=Face(),BackColor=C("F3F7F7"),TopMost=false,KeyPreview=true,AutoScaleMode=AutoScaleMode.None};
  d.MinimumSize=d.Size;d.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)d.Close();};return d;
 }
 void Settings(){
  Restore();if(settings!=null){settings.Activate();return;}
  var d=settings=Dialog("设置",450,535);d.MaximizeBox=false;d.FormBorderStyle=FormBorderStyle.FixedDialog;d.FormClosed+=(s,e)=>{settings=null;pinBox=null;};
  Text(d,"桌面与提醒",20,16,380,32,14,"153F3A",true);
  var pin=pinBox=Put(d,new CheckBox{Text="悬浮栏始终置顶",Checked=opt.pin},23,57,360,26);
  var alert=Put(d,new CheckBox{Text="新出现或升级的 P0 / P1 提醒（不含正文）",Checked=opt.alerts,Enabled=!demo},23,88,400,24);
  Text(d,"启动补扫、演示、全屏及隐私模式下不弹出提醒",40,115,400,23,9,"577473");
  Text(d,"不透明度   65% – 100%",20,149,380,23);
  var alpha=Put(d,new TrackBar{Minimum=65,Maximum=100,Value=(int)(win.Opacity*100),TickFrequency=5},16,176,414,38);
  Text(d,"监听目录   ·   留空使用默认收件箱",20,221,410,24);
  var folder=Put(d,new TextBox{Text=opt.folder},23,254,314,32);
  Btn(d,"浏览…",347,251,80,30,()=>{using(var dlg=new FolderBrowserDialog()){if(dlg.ShowDialog(d)==DialogResult.OK)folder.Text=dlg.SelectedPath;}});
  Btn(d,"打开当前目录",23,296,128,32,OpenFolder);
  Btn(d,"重置位置",160,296,116,32,()=>{win.Left=Screen.PrimaryScreen.WorkingArea.Right-win.Width-16;win.Top=Screen.PrimaryScreen.WorkingArea.Top+16;opt.left=win.Left;opt.top=win.Top;Save();});
  var recursive=Put(d,new CheckBox{Text="同时扫描子文件夹内的 .md 报告",Checked=opt.recursive},23,342,403,30);
  bool registered=StartsAtLogin();
  var login=Put(d,new CheckBox{Text="登录 Windows 自动启动",Checked=registered,Enabled=!demo},23,376,210,25);
  var quiet=Put(d,new CheckBox{Text="自动启动时收起到托盘",Checked=opt.quiet,Enabled=registered},238,376,196,25);
  login.CheckedChanged+=(a,b)=>quiet.Enabled=login.Checked;
  Text(d,"每日到报检查 · 填 task_id，逗号分隔，留空关闭",21,408,410,23,9,"577473");
  var expect=Put(d,new TextBox{Text=opt.expected},23,437,265,28);
  var hour=Put(d,new NumericUpDown{Minimum=0,Maximum=23,Value=Math.Max(0,Math.Min(23,opt.hour))},298,437,55,27);
  Text(d,"时起检查",358,435,86,26,9);
  Btn(d,"保存设置",23,482,404,37,async()=>{
   if(maintenance){Tell("正在备份，请稍后保存。");return;}
   string path=folder.Text.Trim().Trim('"');
   if(path!=""&&(!Path.IsPathRooted(path)||!Directory.Exists(path))){Tell("请选择已有文件夹的完整路径。");return;}
   if(path!=opt.folder||recursive.Checked!=opt.recursive){
    var res=await Send(new{cmd="open",folder=path,recursive=recursive.Checked});
    if(res==null){Tell(status);return;}
    opt.folder=path;opt.recursive=recursive.Checked;
   }
   if(!demo&&(registered!=login.Checked||login.Checked&&quiet.Checked!=opt.quiet)&&!Login(login.Checked,quiet.Checked))return;
   opt.expected=expect.Text.Trim();opt.hour=(int)hour.Value;opt.quiet=quiet.Checked;
   SetPinned(pin.Checked);opt.alerts=!demo&&alert.Checked;
   opt.opacity=win.Opacity=alpha.Value/100.0;Save();Render();d.Close();
  },"126C5D","FFFFFF");d.Show();
 }

 // Checked rows can be completed without changing the current reading selection.
 class InboxList:ListBox {
  public Action<Row> check;
  #if CHECK
  public void Sweep(Point p){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));}
  #endif
  // Paint the complete visible area into the WinForms back buffer. A pointer
  // passing over a row never changes the row's pixels or schedules a frame.
  public InboxList(){
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   Cursor=Cursors.Hand;
  }
  protected override void OnPaint(PaintEventArgs e){
   int first=TopIndex;
   if(first<0)return;
   int selected=SelectedIndex;
   for(int j=first;j<Items.Count;j++){
    Rectangle r=GetItemRectangle(j);
    if(r.Top>=e.ClipRectangle.Bottom)break;
    if(!r.IntersectsWith(e.ClipRectangle))continue;
    OnDrawItem(new DrawItemEventArgs(e.Graphics,Font,r,j,j==selected?DrawItemState.Selected:DrawItemState.None,ForeColor,BackColor));
   }
  }
  protected override void OnSelectedIndexChanged(EventArgs e){
   Invalidate();base.OnSelectedIndexChanged(e);
  }
  public bool choosing;
  public Action commit;
  bool held;
  protected override void WndProc(ref Message m){
   if(m.Msg==0x201||m.Msg==0x203){
    var p=new Point(unchecked((short)m.LParam.ToInt32()),unchecked((short)(m.LParam.ToInt32()>>16)));
    int idx=IndexFromPoint(p);
    if(idx>=0&&idx<Items.Count){
     var x=(Row)Items[idx];var rect=GetItemRectangle(idx);
     if(p.X>=0&&p.X<Px(43,Zoom(this))&&p.Y-rect.Top<Px(45,Zoom(this))){
      held=true;Capture=true;
      if(m.Msg==0x201)check(x);return;
     }
     choosing=true;
    }
   }
   if(m.Msg==0x202&&held){held=false;Capture=false;return;}
   bool finish=m.Msg==0x202&&choosing;
   if(m.Msg==0x215&&!finish){held=false;choosing=false;}
   base.WndProc(ref m);
   if(finish&&!IsDisposed){choosing=false;commit();}
   if(m.Msg==0x115||m.Msg==0x20A||m.Msg==0x197)Invalidate();
  }
 }
 static void TickBox(Graphics g,int x,int y,float z,bool done){
  var box=Rect(x,y,18,18,z);
  Surface(g,box,Px(6,z),done?C("107965"):Color.White,done?C("107965"):C("68968D"));
  if(done){
   using(var pen=new Pen(Color.White,2*z)){
    g.SmoothingMode=SmoothingMode.AntiAlias;
    g.DrawLines(pen,new[]{new PointF((x+4)*z,(y+9)*z),new PointF((x+8)*z,(y+13)*z),new PointF((x+14)*z,(y+5)*z)});
   }
  }
 }
 TextBox search;
 RichTextBox body;
 Label brief;
 void Summary(string text){
  float z=Zoom(body);
  int top=Px(123,z);
  brief.Visible=false;
  if(!String.IsNullOrWhiteSpace(text)){
   var pad=new Padding(Px(14,z),Px(9,z),Px(14,z),Px(9,z));
   brief.Padding=pad;
   brief.Text=text;
   int h=TextRenderer.MeasureText(text,brief.Font,new Size(Math.Max(1,brief.Width-pad.Horizontal),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+pad.Vertical;
   brief.Height=h;brief.Visible=true;
   top=brief.Bottom+Px(15,z);
  }
  body.SetBounds(body.Left,top,body.Width,Math.Max(Px(100,z),body.Parent.ClientSize.Height-top-Px(20,z)));
 }
 ComboBox cats,kind;
 CheckBox versions;
 InboxList list;
 Label subject,meta;
 Button todoBtn,fullBtn,moreBtn,filters;
 Button[] views;
 readonly string[] readerViews={"未读","全部消息","待办","已完成"};
 Row selected;
 bool updating,source,full;
 string markAfterRead;
 int ticket,queryId;
 string preferred;
 static bool TaskView(string view){return view=="待办"||view=="已完成";}
 void ToggleBox(Row row){
  if(row.i.IsTask)ToggleTask(row);else ToggleSeen(row);
 }
 string dismiss;
 void ToggleSeen(Row x){
  if(x==null||x.i.IsTask)return;
  if(markAfterRead==x.Id)markAfterRead=null;
  if(reader!=null&&selected!=null&&selected.Id==x.Id&&(string)kind.SelectedItem=="未读")dismiss=x.Id;
  Change(x,"seen",x.i.seen==0);
 }
 void ToggleTask(Row x){
  if(x==null)return;
  Change(x,x.i.done||x.i.action_required?"done":"todo",!x.i.done);
 }
 void Popup(Button anchor,Action<ContextMenuStrip> build){
  var m=new ContextMenuStrip{Font=Face(10),ShowImageMargin=true};
  build(m);m.Closed+=(a,b)=>{if(anchor.IsHandleCreated)anchor.BeginInvoke(new Action(m.Dispose));else m.Dispose();};m.Show(anchor,0,anchor.Height);
 }
 void More(){
  if(selected==null)return;
  var x=selected;var i=x.i;
  Popup(moreBtn,m=>{
   if(!i.IsTask)m.Items.Add(i.seen==0?"标为已读":"标为未读",null,(a,b)=>Flag("seen"));
   m.Items.Add(i.focus?"取消重点":"设为重点",null,(a,b)=>Flag("focus"));
   m.Items.Add(i.star==1?"取消收藏":"收藏",null,(a,b)=>Flag("star"));
   if(i.action_required||i.done)m.Items.Add("转回消息",null,(a,b)=>Change(x,"todo",false));
   DueMenu(m,x);
   m.Items.Add(new ToolStripSeparator());
   m.Items.Add(source?"返回阅读":"查看源文件",null,(a,b)=>ToggleRaw());
  });
 }
 void ToggleRaw(){source=!source;ShowRow();}
 void FilterMenu(){
  Popup(filters,m=>{
   var category=new ToolStripMenuItem("分类  ·  "+(string)cats.SelectedItem);
   foreach(string label in cats.Items){
    var item=new ToolStripMenuItem(label){Checked=label==(string)cats.SelectedItem};
    item.Click+=(s,e)=>cats.SelectedItem=label;category.DropDownItems.Add(item);
   }
   m.Items.Add(category);
   foreach(string label in new[]{"所有条目","收藏","重点","已读","研究","P0","P1","P2","P3"}){
    var item=new ToolStripMenuItem(label){Checked=(string)kind.SelectedItem==label};
    item.Click+=(s,e)=>kind.SelectedItem=label;m.Items.Add(item);
   }
   m.Items.Add(new ToolStripSeparator());
   var old=new ToolStripMenuItem("包含旧版"){Checked=versions.Checked};
   old.Click+=(s,e)=>{versions.Checked=!versions.Checked;FilterReader(false);};m.Items.Add(old);
   m.Items.Add("清空筛选",null,(s,e)=>{updating=true;search.Clear();cats.SelectedIndex=kind.SelectedIndex=0;versions.Checked=false;updating=false;FilterReader(false);});
  });
 }
 void Read(Row row,bool inbox=false){
  Restore();
  if(opt.privacy){Tell("隐私模式已开启。请点击眼睛图标后查看。");return;}
  string view=inbox?"未读":row==null?"所有条目":"全部消息";
  if(row!=null){
   if(row.i.IsTask)view=row.i.done?"已完成":"待办";
   else if(filter=="未读"&&row.i.seen==0)view=filter;
  }
  dismiss=null;
  source=full=false;preferred=row==null?null:row.Id;markAfterRead=row!=null&&!row.i.IsTask?row.Id:null;
  updating=true;
  if(reader!=null){
   search.Clear();cats.SelectedIndex=0;kind.SelectedItem=view;versions.Checked=false;updating=false;RefreshReader();
   reader.WindowState=FormWindowState.Normal;reader.Activate();return;
  }
  var d=reader=Dialog("收件箱",960,608);d.BackColor=Color.White;
  d.FormClosed+=(s,e)=>{reader=null;displayed=null;selected=null;ticket++;queryId++;cats.Dispose();kind.Dispose();versions.Dispose();};
  var side=Put(d,new SmoothPanel{BackColor=C("F3F7F6")},0,0,330,608);
  side.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left;
  var bar=Put(side,new SmoothPanel{BackColor=Color.White},16,18,230,37);
  Text(bar,"\uE721",12,0,26,37).Font=Face(11,false,"Segoe MDL2 Assets");
  search=Put(bar,new TextBox{Font=Face(10.5f),BorderStyle=BorderStyle.None,ForeColor=C("25403F")},39,8,182,24);
  hints.SetToolTip(search,"搜索标题、摘要和正文");
  var hint=Text(bar,"搜索消息",40,0,182,37,10,"657977");hint.Click+=(a,b)=>search.Focus();
  hint.BringToFront();search.GotFocus+=(a,b)=>hint.Hide();search.LostFocus+=(a,b)=>hint.Visible=search.Text.Length==0;
  filters=Btn(side,"筛选",253,18,61,37,FilterMenu,"E5EFEB");
  cats=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  kind=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  kind.Items.AddRange(new[]{"全部消息","未读","已读","待办","已完成","重点","收藏","研究","P0","P1","P2","P3","所有条目"});kind.SelectedItem=view;
  versions=new CheckBox();
  views=new Button[readerViews.Length];
  for(int j=0;j<views.Length;j++){
   string label=readerViews[j];
   views[j]=Btn(side,label,10+j*77,69,76,34,()=>kind.SelectedItem=label);
   views[j].Font=Face(9);
  }
  list=Put(side,new InboxList{check=ToggleBox,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(98,initial),BackColor=side.BackColor,BorderStyle=BorderStyle.None,IntegralHeight=false},8,116,314,483);
  hints.SetToolTip(views[0],"勾选方框后，消息会从未读列表隐藏");
  hints.SetToolTip(views[1],"取消勾选可将消息放回未读列表");
  hints.SetToolTip(views[2],"勾选即可完成，任务会从待办移出");
  hints.SetToolTip(views[3],"取消勾选可恢复待办");
  list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left;
  list.DrawItem+=(s,e)=>{
   if(e.Index<0||e.Index>=list.Items.Count)return;
   var x=(Row)list.Items[e.Index];var i=x.i;float z=Zoom(list);
   int w=(int)(e.Bounds.Width/z);
   if(e.Bounds.Width<=0||e.Bounds.Height<=0)return;
   var saved=e.Graphics.Save();var g=e.Graphics;g.TranslateTransform(0,e.Bounds.Top);
   using(var bg=new SolidBrush(side.BackColor))g.FillRectangle(bg,0,0,e.Bounds.Width,e.Bounds.Height);
   bool active=(e.State&DrawItemState.Selected)!=0;
   if(active)Surface(g,Rect(3,2,w-6,93,z),Px(12,z),C("DCEFE9"),Color.Transparent);
   using(var small=At(z,9.25f))using(var title=At(z,11.5f,true))using(var copy=At(z,10)){
    TickBox(g,15,16,z,i.Checked);
    g.Restore(saved);
    Func<int,int,int,int,float,Rectangle> cell=(left,top,width,height,scale)=>{
     var rect=Rect(left,top,width,height,scale);rect.Offset(0,e.Bounds.Top);return rect;
    };
    Line(g,(i.star==1?"★ ":"")+i.title,title,cell(43,11,w-56,27,z),C(i.Checked?"607573":"153833"),TextFormatFlags.Left);
    Line(g,i.summary,copy,cell(43,39,w-57,24,z),C("465E5C"),TextFormatFlags.Left);
    Line(g,x.r.category+Tags(i),small,cell(43,65,w-150,20,z),C("49716C"),TextFormatFlags.Left);
    Line(g,i.action_required?Due(i):x.r.date.Substring(5),small,cell(w-105,65,91,20,z),C(Due(i).StartsWith("逾期")?"AC422C":"56706C"),TextFormatFlags.Right);
   }

  };
  var detail=Put(d,new SmoothPanel{BackColor=Color.White},330,0,630,608);detail.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
  meta=Text(detail,"",34,21,320,32,10,"4F726B");
  todoBtn=Btn(detail,"",367,19,107,36,()=>ToggleTask(selected),"126C5D","FFFFFF");
  fullBtn=Btn(detail,"全文",480,19,66,36,()=>{full=source||!full;source=false;ShowRow();},"EFF5F3");
  moreBtn=Btn(detail,"···",553,19,43,36,More,"EFF5F3");moreBtn.Font=Face(13,true);
  hints.SetToolTip(moreBtn,"消息与待办操作、重点、收藏和源文件");
  foreach(var b in new[]{todoBtn,fullBtn,moreBtn})b.Anchor=AnchorStyles.Right|AnchorStyles.Top;
  subject=Text(detail,"",32,67,566,43,18,"112F30",true);
  subject.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  brief=Put(detail,new Label{Font=Face(11.5f,true),UseMnemonic=false,BackColor=C("E9F5F0"),ForeColor=C("145B50"),TextAlign=ContentAlignment.MiddleLeft,Visible=false},34,119,562,50);
  brief.Anchor=subject.Anchor;
  body=Put(detail,new RichTextBox{ReadOnly=true,DetectUrls=false,WordWrap=true,ScrollBars=RichTextBoxScrollBars.Vertical,Font=Face(12),BorderStyle=BorderStyle.None,ForeColor=C("243F41"),BackColor=Color.White,MaxLength=int.MaxValue},35,123,565,465);
  body.Anchor=detail.Anchor;
  d.Shown+=(a,b)=>d.BeginInvoke(new Action(()=>{if(!d.IsDisposed)list.Focus();}));
  d.KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.F){search.Focus();search.SelectAll();e.SuppressKeyPress=true;}else if(e.Control&&e.KeyCode==Keys.Enter){ToggleTask(selected);e.SuppressKeyPress=true;}};

  list.commit=()=>{
   if(updating||list.SelectedIndex<0)return;
   var next=list.SelectedItem as Row;
   if(next==selected){
    if(!next.i.IsTask&&next.i.seen==0&&markAfterRead!=next.Id){
     markAfterRead=next.Id;ShowRow();
    }
    return;
   }
   selected=next;source=full=false;markAfterRead=selected.i.IsTask?null:selected.Id;ShowRow();
  };
  list.SelectedIndexChanged+=(s,e)=>{if(!list.choosing)list.commit();};
  search.TextChanged+=(s,e)=>{hint.Visible=!search.Focused&&search.Text.Length==0;FilterReader(true);};
  cats.SelectedIndexChanged+=(s,e)=>FilterReader(false);kind.SelectedIndexChanged+=(s,e)=>FilterReader(false);

  updating=false;RefreshReader();d.Show();d.Activate();
 }
 void RefreshReader(bool keep=false){
  updating=true;var category=(string)cats.SelectedItem;
  cats.Items.Clear();cats.Items.Add("全部分类");cats.Items.AddRange(data.reports.Select(r=>r.category).Distinct().ToArray());
  cats.SelectedItem=category;if(cats.SelectedIndex<0)cats.SelectedIndex=0;
  updating=false;FilterReader(false,keep);
 }
 async void FilterReader(bool wait,bool keep=false){
  if(updating||reader==null)return;
  int n=++queryId;
  string q=search.Text.Trim(),cat=(string)cats.SelectedItem,f=(string)kind.SelectedItem;
  string focus=preferred??(selected==null?null:selected.Id);
  var hits=new HashSet<string>();
  if(q!=""){
   if(wait)await Task.Delay(200);
   if(n!=queryId)return;
   var res=await Send(new{cmd="search",text=q});
   if(n!=queryId||reader==null)return;
   if(res!=null)foreach(var a in res.matches)hits.Add(a[0]+"\n"+a[1]);
  }
  preferred=null;updating=true;
  int previousIndex=list.SelectedIndex;
  int top=keep?list.TopIndex:0;
  list.BeginUpdate();list.Items.Clear();
  int[] counts=new int[readerViews.Length];int idx=-1;
  foreach(var x in Sorted(rows,f)){
   var r=x.r;var i=x.i;
   if(!r.latest&&versions.Checked!=true || cats.SelectedIndex>0&&r.category!=cat)continue;

   if(q!=""&&!hits.Contains(r.k+"\n"+r.v)&&(r.title+i.title+i.summary).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;

   for(int j=0;j<counts.Length;j++)if(Match(i,readerViews[j]))counts[j]++;
   if(!Match(i,f))continue;
   if(x.Id==focus)idx=list.Items.Count;
   list.Items.Add(x);
  }
  selected=null;
  // Keep a just-opened message visible while reading, never a converted task.
  if(keep&&idx<0&&focus!=null&&focus!=dismiss&&!TaskView(f))
   selected=rows.FirstOrDefault(z=>z.Id==focus&&z.r.latest&&!z.i.IsTask);
  dismiss=null;
  if(keep&&idx<0&&selected==null){
   markAfterRead=null;source=full=false;
   idx=Math.Min(previousIndex,list.Items.Count-1);
  }
  if(selected==null&&list.Items.Count>0){list.SelectedIndex=Math.Max(idx,0);selected=(Row)list.SelectedItem;}
  if(keep&&top>=0&&top<list.Items.Count)list.TopIndex=top;
  list.EndUpdate();list.Invalidate();
  for(int j=0;j<views.Length;j++){
   string label=readerViews[j];
   views[j].Text=(label=="全部消息"?"全部":label)+" "+(counts[j]>99?"99+":counts[j].ToString());
   views[j].BackColor=C(f==label?"D7EBE5":"F3F7F6");
  }
  filters.Text=!readerViews.Contains(f)?f:cats.SelectedIndex>0||versions.Checked?"筛选 •":"筛选";
  reader.Text=win.Text+"  /  "+f+(cats.SelectedIndex>0?"  ·  "+cat:"");
  updating=false;ShowRow(keep);
 }
 void Flag(string name){
  if(selected==null)return;
  if(name=="seen"){ToggleSeen(selected);return;}
  var i=selected.i;
  Change(selected,name,name=="star"?i.star==0:!i.focus);
 }
 async void Change(Row x,string name,bool value){
  if(await Send(new{cmd="set",k=x.r.k,id=x.i.id,name=name,value=value})==null&&!closing)
   Tell("状态未保存，请检查本地接收器。");
 }
 static string Section(string content,string title){
  var lines=content.Split('\n');int start=-1;string fence=null;
  for(int j=0;j<lines.Length;j++){
   var trimmed=lines[j].Trim();
   if(fence!=null){if(trimmed.StartsWith(fence)&&trimmed.Trim(fence[0]).Length==0)fence=null;continue;}
   var block=Regex.Match(trimmed,@"^(`{3,}|~{3,})");
   if(block.Success){fence=block.Value;continue;}
   if(!lines[j].StartsWith("## ")&&!lines[j].StartsWith("##\t"))continue;
   if(start>=0)return string.Join("\n",lines,start,j-start).Trim();
   if(lines[j].Substring(2).Trim()==title)start=j;
  }
  return start<0?content:string.Join("\n",lines,start,lines.Length-start).Trim();
 }
 // Keep report text selectable. Only the presentation changes, never the source file.
 sealed class Article {
  readonly StringBuilder doc=new StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil Microsoft YaHei UI;}{\f1\fmodern Consolas;}}{\colortbl ;\red40\green57\blue64;\red14\green111\blue94;\red18\green49\blue52;\red81\green105\blue115;\red224\green242\blue236;\red42\green94\blue147;}\uc1\f0 ");
  readonly List<string> links=new List<string>();
  static readonly Regex label=new Regex(@"^\*\*([^*\r\n]{1,16}?)\*\*\s*([：:]?)\s*(.*)$");
  static readonly Regex plain=new Regex(@"^([\u4e00-\u9fff]{2,9})[：:]\s*(.+)$");
  static readonly Regex refLink=new Regex(@"\[([^\[\]\r\n]+)\]\((https?://[^\s()]+)\)");
  static readonly Regex listItem=new Regex(@"^([-*+]|\d{1,3}[.)、])\s+(.+)$");
  static readonly Regex score=new Regex(@"^(\d{1,3}\s*分[（(][\d +＋.]+[）)])。?\s*");
  bool first=true;
  int number;
  void Start(string style){
   if(!first)doc.Append(@"\par ");
   first=false;
   doc.Append(@"\pard\plain\f0\cf1\fs24\sl-385\slmult0\ri100 ").Append(style).Append(' ');
  }
  void Write(string s,bool literal=false){
   bool bold=false,mono=false;
   for(int j=0;j<s.Length;j++){
    char c=s[j];
    if(!literal&&!mono&&c=='*'&&j+1<s.Length&&s[j+1]=='*'&&(bold||s.IndexOf("**",j+2,StringComparison.Ordinal)>=0)){
     bold=!bold;doc.Append(bold?@"{\b\cf3 ":"}");j++;continue;
    }
    if(!literal&&!bold&&c==(char)96&&(mono||s.IndexOf((char)96,j+1)>=0)){
     mono=!mono;doc.Append(mono?@"{\f1\highlight5\cf2 ":"}");continue;
    }
    if(c>=32&&c<127&&c!='\\'&&c!='{'&&c!='}')doc.Append(c);
    else doc.Append(@"\u").Append(unchecked((short)c)).Append('?');
   }
   if(bold||mono)doc.Append('}');
  }
  string References(string text){
   return refLink.Replace(text,m=>{
    string url=m.Groups[2].Value;
    int index=links.IndexOf(url);
    if(index<0){index=links.Count;links.Add(url);}
    return m.Groups[1].Value+" ["+(index+1)+"]";
   });
  }
  void Heading(string name,bool major=false){
   if(major)number=0;
   Start((first?"":major?@"\sb300":@"\sb175")+(major?@"\fs31\sl-480\sa90\b\cf3":@"\fs27\sl-420\sa60\b\cf3"));
   if(!major){
    doc.Append(@"{\cf2\fs21 ");Write((++number).ToString("00")+"   ");doc.Append("}");
   }
   Write(name);
  }
  void Paragraph(string line){
   line=References(line);
   if(line.Length==0)return;
   var rating=score.Match(line);
   if(rating.Success){
    Start(@"\cf4\fs21\sl-320\sa65");
    string value=rating.Groups[1].Value;
    int split=value.IndexOf('分')+1;
    doc.Append(@"{\b\cf2 ");Write(value.Substring(0,split));doc.Append("}  ");
    Write(value.Substring(split));line=line.Substring(rating.Length);
   }
   if(line.Length==0)return;
   // Split only at sentence boundaries. Never break a decimal, version or Markdown span.
   int from=0,marks=0,units=0;bool inline=false;
   for(int j=0;j<line.Length;j++){
    char c=line[j];
    if(c==(char)96)inline=!inline;
    if(!inline&&c=='*'&&j+1<line.Length&&line[j+1]=='*'){marks++;j++;continue;}
    units+=c<128?1:2;
    if(inline||marks%2!=0||units<92||line.Length-j<38)continue;
    if("。！？".IndexOf(c)<0&&!(c=='.'&&j>0&&Char.IsLetter(line[j-1])&&line[j+1]==' '&&Char.IsUpper(line[j+2])))continue;
    while(j+1<line.Length&&"”’」』）".IndexOf(line[j+1])>=0)j++;
    Start(@"\sa105");Write(line.Substring(from,j-from+1));from=j+1;units=0;
   }
   Start(@"\sa75");Write(line.Substring(from).TrimStart());
  }
  static string[] Cells(string s){return s.Trim().Trim('|').Split('|').Select(t=>t.Trim()).ToArray();}
  public string Format(string content,string title){
   var lines=content.Split('\n');bool code=false;
   for(int k=0;k<lines.Length;k++){
    string line=lines[k].Trim();
    if(line.StartsWith(new string((char)96,3))){code=!code;continue;}
    if(code){Start(@"\li200\f1\fs21\sl-340\cf4");Write(lines[k].TrimEnd('\r'),true);continue;}
    if(line==""||line=="报告结束。"||line.StartsWith("报告结束｜")||line=="---")continue;
    int hashes=line.Length-line.TrimStart('#').Length;
    if(hashes>0&&hashes<=6&&hashes<line.Length&&Char.IsWhiteSpace(line[hashes])){
     string name=line.Substring(hashes).Trim();
     if(first&&name.Replace("**","")==title)continue;
     Heading(name,hashes<=2);continue;
    }
    if(line.Contains("|")&&k+1<lines.Length&&lines[k+1].Contains("|")&&Cells(lines[k+1]).All(t=>Regex.IsMatch(t,"^:?-{2,}:?$"))){
     var headers=Cells(line);
     if(k+2<lines.Length&&Cells(lines[k+2]).Length==headers.Length&&headers.Length>1&&!line.Contains("\\|")){
      k++;
      while(k+1<lines.Length&&lines[k+1].Contains("|")&&!lines[k+1].Contains("\\|")){
       var cells=Cells(lines[k+1]);if(cells.Length!=headers.Length)break;k++;
       Start(@"\sb90\sa40\cf2\b");Write(headers[0]+"  ·  "+References(cells[0]));
       for(int j=1;j<cells.Length;j++){
        Start(@"\li210\sa30\fs23");doc.Append(@"{\cf4 ");Write(headers[j]+"    ");doc.Append("}");Write(References(cells[j]));
       }
      }
      continue;
     }
    }
    var item=listItem.Match(line);
    if(item.Success){
     Start(@"\li385\fi-365\tx385\sa90");string tag=item.Groups[1].Value;
     doc.Append(@"{\b\cf2 ");Write(tag.Length==1?"•":tag);doc.Append(@"}\tab ");Write(References(item.Groups[2].Value));continue;
    }
    if(line.StartsWith("> ")){Start(@"\li240\cf4\sa120");Write(References(line.Substring(2)));continue;}
    if(line.StartsWith("来源")&&(line.Contains("｜")||line.Contains("：")||line.Contains("]("))){
     Start(@"\sb140\fs21\sl-335\cf4\sa90");Write(References(line));continue;
    }
    var match=label.Match(line);
    if(match.Success){
     string name=match.Groups[1].Value,rest=match.Groups[3].Value;
     if(rest==""||match.Groups[2].Length>0||"。:：".Contains(name.Last())||Regex.IsMatch(name,"^(事实|应用|分析|结论|建议|行动|风险|下一步|进展|背景|成本与取舍|判断|待办)$")){
      Heading(name.TrimEnd('。',':','：'));Paragraph(rest);continue;
     }
    }
    match=plain.Match(line);
    if(match.Success){Heading(match.Groups[1].Value);Paragraph(match.Groups[2].Value);continue;}
    Paragraph(line);
   }
   if(links.Count>0){
    Start(@"\sb230\fs26\sl-420\sa80\b\cf3");Write("参考链接");
    for(int j=0;j<links.Count;j++){
     Start(@"\li420\fi-410\tx420\fs20\sl-320\sa80\cf6");Write("["+(j+1)+"]");doc.Append(@"\tab ");Write(links[j],true);
    }
   }
   return doc.Append('}').ToString();
  }
 }
 static string Reading(string content,string title){return new Article().Format(content,title);}

 string displayed;
 async void ShowRow(bool keep=false){
  int n=++ticket;var x=selected;
  foreach(var b in new[]{todoBtn,fullBtn,moreBtn})b.Visible=x!=null;
  if(x==null){
   Summary(null);displayed=null;meta.Text="";
   string mode=(string)kind.SelectedItem;
   subject.Text=mode=="未读"?"暂无未读消息":mode=="待办"?"暂无待办":mode=="已完成"?"暂无已完成任务":"暂无匹配消息";
   body.Text=mode=="未读"?"可在「全部」中取消勾选，将消息放回未读。":mode=="待办"?"在「已完成」中取消勾选，即可恢复待办。":mode=="已完成"?"勾选完成的待办会显示在这里。":"请调整筛选条件或导入报告。";
   return;
  }
  var i=x.i;var r=x.r;
  subject.Text=source||full?r.title:i.title;hints.SetToolTip(subject,r.title);
  meta.Text=r.category+"   ·   "+r.date+" "+r.time+(i.done?"   ·   已完成":i.action_required?"   ·   "+Due(i):i.focus?"   ·   重点":"");
  hints.SetToolTip(meta,i.priority+"  ·  v"+r.v+"  ·  入库时间 "+r.at);
  todoBtn.Text=i.done?"恢复待办":i.action_required?"完成待办":"转为待办";
  fullBtn.Text=source?"返回":full?"单条":"全文";
  hints.SetToolTip(meta,meta.Text+"  "+i.due_date+"  "+i.priority+"  ·  v"+r.v);
  string key=x.Id+"|"+r.v+"|"+r.at+"|"+full+"|"+source;
  if(keep&&displayed==key&&markAfterRead==null)return;
  displayed=null;
  var delay=Task.Delay(160);
  var read=Send(new{cmd="read",k=r.k,v=r.v});
  if(await Task.WhenAny(delay,read)==delay&&ticket==n&&reader!=null)body.Text="读取中…";
  var res=await read;
  if(ticket!=n||reader==null)return;
  if(res==null){Summary(null);body.Text="暂时无法读取，请刷新重试。";return;}
  string content=source?res.raw:res.raw.Substring(res.raw.IndexOf("\n---\n",4,StringComparison.Ordinal)+5).Trim();
  if(!source&&!full&&i.id!="")content=Section(content,i.title);
  string abstractText=source||full?null:i.summary;
  if(abstractText!=null&&(abstractText.Length>120||content.Contains(abstractText)))abstractText=null;
  body.Parent.SuspendLayout();
  try{
  Summary(abstractText);
  if(!source)body.Rtf=Reading(content,subject.Text);
  else body.Text=content.Replace("\n","\r\n").Replace("\r\r\n","\r\n");
  }finally{body.Parent.ResumeLayout();}
  displayed=key;body.Select(0,0);body.ScrollToCaret();
  if(markAfterRead==x.Id){
   markAfterRead=null;
   if(!i.IsTask&&i.seen==0)Change(x,"seen",true);
  }
 }
}

