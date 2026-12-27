using System;using System.IO;using System.Linq;using System.Threading.Tasks;using System.Windows.Forms;using System.Drawing;partial class HubApp {
 void AssertOk(bool ok,string name){
  if(!ok){
   File.AppendAllText("checks.txt","FAIL "+name+"\n");
   throw new Exception("FAIL "+name+" / "+status);
  }
  File.AppendAllText("checks.txt","OK "+name+"\n");
 }
 // RichEdit does not draw into Control.DrawToBitmap. Render the same document into the test capture.
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
 static extern IntPtr FormatPage(IntPtr hwnd,int msg,IntPtr draw,IntPtr info);
 void CaptureText(Bitmap bitmap,bool multi){
  using(var g=Graphics.FromImage(bitmap)){
   var origin=body.PointToScreen(Point.Empty);
   int x=origin.X-reader.Left,y=origin.Y-reader.Top;
   // EM_FORMATRANGE uses target-device twips. The synthetic layout scale may differ
   // from the actual graphics device (for example 150% on a 96 DPI runner).
   AssertOk((!stream.Visible||stream.Right<=detail.Left+1)&&x>=detail.PointToScreen(Point.Empty).X-reader.Left&&
     y>=byline.PointToScreen(new Point(0,byline.Height)).Y-reader.Top&&
     x+body.ClientSize.Width<=bitmap.Width&&y+body.ClientSize.Height<=bitmap.Height,"body inside detail pane");
   int[] rect=new[]{x,y,x+body.ClientSize.Width,y+body.ClientSize.Height}.Select(v=>(int)Math.Round(v*1440f/g.DpiX)).ToArray();
   var mem=System.Runtime.InteropServices.Marshal.AllocHGlobal(2*IntPtr.Size+40);
   var dc=g.GetHdc();
   try{
    System.Runtime.InteropServices.Marshal.WriteIntPtr(mem,dc);
    System.Runtime.InteropServices.Marshal.WriteIntPtr(mem,IntPtr.Size,dc);
    System.Runtime.InteropServices.Marshal.Copy(rect.Concat(rect).Concat(new[]{0,-1}).ToArray(),0,mem+2*IntPtr.Size,10);
    int end=FormatPage(body.Handle,0x439,new IntPtr(1),mem).ToInt32();
    AssertOk(multi?end>0:end>=body.TextLength,"render reading view");
   }finally{
    FormatPage(body.Handle,0x439,IntPtr.Zero,IntPtr.Zero);
    g.ReleaseHdc(dc);System.Runtime.InteropServices.Marshal.FreeHGlobal(mem);
   }
  }
 }
 void Shot(Form w,string name){using(var b=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(b,new Rectangle(0,0,w.Width,w.Height));if(w==reader)CaptureText(b,name!="history");b.Save(name+".png");}} async Task Until(Func<bool> readyNow,string name){
  for(int z=0;z<90&&!readyNow();z++)await Task.Delay(80);
  AssertOk(readyNow(),name);
 }
 void ClickRowBox(int index){
  var target=list.GetItemRectangle(index);
  var point=new IntPtr(((target.Top+win.Px(23))<<16)|win.Px(23));
  FormatPage(list.Handle,0x201,new IntPtr(1),point);
  FormatPage(list.Handle,0x202,IntPtr.Zero,point);
 }
 void SelectView(int index){
  if(views[index].Visible)views[index].PerformClick();
  else kind.SelectedItem=readerViews[index];
 }
 static bool CloseTo(float a,float b){return Math.Abs(a-b)<.015f;}
 void CheckReaderGeometry(string label){
  var d=(PixelWindow)reader;
  var actions=readingBar.Controls.OfType<Button>().Where(b=>b.Visible).OrderBy(b=>b.Left).ToArray();
  AssertOk(actions.All(b=>b.Left>=0&&b.Right<=readingBar.Width)&&
     actions.Skip(1).Select((b,n)=>actions[n].Right<=b.Left).All(ok=>ok),label+" toolbar fits");
  AssertOk(CloseTo(subject.Font.Size,24f*d.factor)&&CloseTo(todoBtn.Font.Size,9.5f*96f/72f*d.factor)
     &&list.ItemHeight==RowHeight(d.factor),label+" title, toolbar and row scale together");
  AssertOk(body.Top>byline.Bottom&&(!pager.Visible||body.Bottom<=pager.Top)&&body.Bottom<=detail.Height
     &&(!pager.Visible||!readToggle.Visible||nextEntry.Right<=readToggle.Left),label+" reading space");
  AssertOk(CloseTo(body.ZoomFactor,d.factor/WindowScale(body)*opt.readingPercent/100f),label+" document zoom");
 }
 async Task CheckReaderDpi(){
  // Emulate a process that started on a different DPI. Only the test process's
  // startup hint changes. Use the real HWND as the expected monitor DPI.
  float boot=initial,originalFloat=win.factor;
  int originalWidth=win.Width;
  reader.Close();
  opt.readingPercent=110;
  try{
   initial=WindowScale(win)>1.05f?1f:1.5f;
   Read(null);
   await Until(()=>displayed!=null&&body.IsHandleCreated&&selected!=null,"reopen after display change");
   await Task.Delay(80);
   AssertOk(CloseTo(Zoom(reader),FitScale(WindowScale(reader),100,Screen.FromControl(reader).WorkingArea)),
    "new reader takes live window DPI instead of cached startup DPI");
   CheckReaderGeometry("reopened");
  }finally{initial=boot;}
  var d=(PixelWindow)reader;
  var location=Screen.FromControl(reader).WorkingArea;
  var baseSize=d.ClientSize;
  string id=selected.Id;
  int seen=selected.i.seen;
  AssertOk(seen==0,"fresh preview starts unread");
  body.Select(1,2);
  foreach(int percent in new[]{125,150,110,100}){
   SetReaderSize(percent);
   CheckReaderGeometry("window "+percent);
   AssertOk(d.Width<=location.Width&&d.Height<=location.Height&&originalWidth==win.Width&&CloseTo(originalFloat,win.factor)
      &&LoadOptions(prefs,"").readerPercent==percent,"isolated and saved reader size "+percent);
  }
  AssertOk(Math.Abs(d.ClientSize.Width-baseSize.Width)<3&&Math.Abs(d.ClientSize.Height-baseSize.Height)<3,
     "restoring reader size undoes screen clamping");
  AssertOk(body.SelectionStart==1&&body.SelectionLength==2&&selected.Id==id&&selected.i.seen==seen,
     "window resizing preserves selection and unread state");
  // Exercise the actual per-monitor callback repeatedly, using simulated work areas.
  var simulated=new Rectangle(location.Left,location.Top,3840,2160);
  foreach(float factor in new[]{1f,1.25f,1.5f,2f,2.5f,1f}){
   FitReader(d,factor,simulated,Rectangle.Empty,true);
   AssertOk(CloseTo(d.factor,factor),"DPI transition "+factor);
   CheckReaderGeometry("DPI "+factor);
  }
  var laptop=new Rectangle(location.Left,location.Top,1024,720);
  opt.readerPercent=150;
  FitReader(d,1.25f,laptop,Rectangle.Empty,true);
  AssertOk(d.Width<=laptop.Width&&d.Height<=laptop.Height,"large UI fits a small work area");
  CheckReaderGeometry("small display");
  AssertOk(singlePane&&indexBtn.Visible&&detail.Visible&&!stream.Visible,"small display prioritizes reading");
  indexBtn.PerformClick();
  AssertOk(stream.Visible&&articleBtn.Visible&&filters.Visible&&!detail.Visible,"narrow list and filters available");
  articleBtn.PerformClick();
  AssertOk(detail.Visible&&!stream.Visible&&selected.Id==id&&selected.i.seen==seen,"return to article preserves state");
  Shortcut(reader,new KeyEventArgs(Keys.Control|Keys.F));
  AssertOk(stream.Visible&&search.Visible,"narrow search shows list");
  ShowIndex(false);
  d.MinimumSize=Size.Empty;
  d.ClientSize=new Size(d.Px(410),d.Px(342));
  CheckReaderGeometry("smallest reader");
  AssertOk(indexBtn.Visible&&displayBtn.Visible&&body.Height>0,"narrow reader retains size controls");
  opt.readerPercent=100;
  FitReader(d,WindowScale(d),location,Rectangle.Empty,true);
  SetReaderSize(125);
  await Send(new{cmd="refresh"});
  AssertOk(rows.Single(x=>x.Id==id).i.seen==seen,"rescaling never writes a read flag");
  reader.Close();Read(null);
  await Until(()=>displayed!=null&&body.IsHandleCreated&&selected!=null,"open with saved custom reader size");
  await Task.Delay(90);
  AssertOk(CloseTo(Zoom(reader),FitScale(WindowScale(reader),125,Screen.FromControl(reader).WorkingArea))&&resetZoom.Text=="110%",
   "remember interface and text sizes independently");
  CheckReaderGeometry("custom first load");
  SetReaderSize(100);
  for(int j=0;j<4;j++)FormatPage(body.Handle,0x20A,new IntPtr((-120<<16)|8),IntPtr.Zero);
  AssertOk(opt.readingPercent==90&&resetZoom.Text=="90%"&&CloseTo(body.ZoomFactor,.9f),"Ctrl wheel uses bounded reading preference");
  ChangeZoom(0);
  AssertOk(opt.readingPercent==100&&CloseTo(body.ZoomFactor,1),"restore body after wheel");
 }
 async Task CheckReader(){
  // Let the bundled demo command populate the isolated demo store. Never open an import dialog.
  var demoReply=await worker.Request(new{cmd="samples"});
  AssertOk(demoReply.message.Contains("product.md")&&demoReply.message.Contains("reading.md"),"mixed demo available");
  await Send(new{cmd="refresh"});
  var current=rows.Where(x=>x.r.latest).ToArray();
  AssertOk(current.Length==11&&current.Select(x=>x.r.category).Distinct().Count()==5,"five categories, no duplicate revisions");
  var urgent=Sorted(current.Where(x=>Match(x.i,"优先处理")),"优先处理").ToArray();
  AssertOk(urgent.Length==5&&urgent[0].i.id=="dashboard"&&urgent[1].i.id=="proofread"&&urgent[2].i.id=="scope","oldest overdue, today, then outstanding highlights");
  var normal=current.Single(x=>x.i.id=="interview");
  AssertOk(!Match(normal.i,"优先处理")&&Due(normal.i)=="无期限","body text alone is never a date");
  AssertOk(Match(new Item{focus=true,action_required=true,seen=1},"优先处理")&&!Match(new Item{done=true,focus=true},"优先处理"),"task independent of seen and completed states");
  AssertOk(!Match(new Item{focus=true,seen=1},"优先处理")&&Match(new Item{focus=true,seen=1},"重点"),"archive keeps processed highlights");
  tabs[0].PerformClick();
  await Task.Delay(200);
  Shot(win,"mixed-inbox");
  priorityBtn.PerformClick();
  await Until(()=>displayed!=null&&list.Items.Count==urgent.Length&&selected.i.id=="dashboard","priority shortcut");
  AssertOk(categoryLinks.Count==6&&views[4].number=="11"&&views[5].number=="5","cross-class counts");
  var product=categoryLinks.Single(b=>b.title=="产品设计");
  AssertOk(product.number=="2","category count scoped to view");
  if(product.Visible)product.PerformClick();else cats.SelectedItem=product.title;
  await Until(()=>list.Items.Count==2&&displayed!=null&&selected.i.id=="scope","category intersects priority");
  AssertOk(views[2].number=="1"&&views[4].number=="3","view counts scoped to category");
  dateRange=1;FilterReader(false);
  AssertOk(list.Items.Count==2&&datesBtn.Text.Contains("今天签发"),"date filters use report date");
  ResetReader();
  await Until(()=>list.Items.Count==11&&displayed!=null,"reset all filters");
  AssertOk(cats.SelectedIndex==0&&dateRange==0&&!versions.Checked,"reset all dimensions");
  await CheckReaderDpi();
  var item=current.Single(x=>x.i.id=="first-export");
  preferred=item.Id;FilterReader(false);
  await Until(()=>displayed!=null&&selected.Id==item.Id&&body.Text.Contains("权限窗口"),"readable mixed-category preview");
  AssertOk(selected.i.seen==0&&brief.Visible&&body.Top>=brief.Bottom,"preview keeps message unread, summary distinct");
  list.TopIndex=0;
  await Task.Delay(240);
  Shot(reader,"article");
  int slot=list.SelectedIndex;
  if(pager.Visible){
   nextEntry.PerformClick();
   await Until(()=>list.SelectedIndex==slot+1&&displayed!=null,"next preview button");
   previousEntry.PerformClick();
   await Until(()=>selected.Id==item.Id&&displayed!=null&&selected.i.seen==0,"previous preview keeps unread");
   AssertOk(readToggle.Visible&&readToggle.Text=="标为已读","explicit read action for preview");
  }
  var previousSize=reader.ClientSize;
  int oldTop=list.TopIndex;
  body.Select(1,2);
  Shortcut(reader,new KeyEventArgs(Keys.F11));
  AssertOk(readingOnly&&!rail.Visible&&!stream.Visible&&readingMode.Visible&&body.Width<=Px(740,initial),"focus reading bounds");
  Shot(reader,"reading");
  readingMode.PerformClick();
  AssertOk(!readingOnly&&stream.Visible&&selected.Id==item.Id&&selected.i.seen==0&&list.TopIndex==oldTop&&body.SelectionLength==2,"focus reading preserves selection and preview");
  body.Select(0,0);
  reader.ClientSize=new Size(Px(790,initial),Px(510,initial));
  await Task.Delay(120);
  AssertOk(!rail.Visible&&filters.Visible&&categoryBtn.Visible&&datesBtn.Visible&&larger.Right<fullBtn.Left,"compact controls reachable");
  string shortTitle=subject.Text;
  subject.Text=String.Concat(Enumerable.Repeat("一个比较长的条目标题需要换行才能读清楚",3));
  LayoutArticle();
  AssertOk(subject.Height>=subject.Font.Height*2&&byline.Top>=subject.Bottom&&body.Top>=byline.Bottom&&body.Bottom<detail.Height,"long title reflows in small window");
  subject.Text=shortTitle;
  LayoutArticle();
  Shot(reader,"compact");
  reader.ClientSize=previousSize;
  larger.PerformClick();
  AssertOk(opt.readingPercent==110&&body.ZoomFactor>1.05f&&LoadOptions(prefs,"").readingPercent==110,"body zoom saved");
  resetZoom.PerformClick();
  AssertOk(opt.readingPercent==100&&body.ZoomFactor==1,"body zoom restored");
  SelectView(5);
  await Until(()=>displayed!=null&&selected.Id==item.Id,"highlight preview");
  int index=list.SelectedIndex;
  Shortcut(reader,new KeyEventArgs(Keys.K));
  await Until(()=>displayed!=null&&list.SelectedIndex==index-1,"keyboard previous preview");
  Shortcut(reader,new KeyEventArgs(Keys.J));
  await Until(()=>displayed!=null&&selected.Id==item.Id&&selected.i.seen==0,"keyboard next preview without reading");
  list.commit();
  await Until(()=>list.Items.Count==4&&selected!=null&&selected.Id==item.Id&&selected.i.seen==1&&body.Text.Contains("权限窗口"),"open priority message keeps detail while removing queue entry");
  SelectView(6);
  await Until(()=>displayed!=null&&selected.Id==item.Id&&list.Items.Cast<Row>().Any(x=>x.Id==item.Id),"processed highlight still in focus view");
  SelectView(5);
  await Until(()=>displayed!=null&&selected.i.id=="dashboard","remaining priorities");
  preferred=urgent[1].Id;FilterReader(false);
  await Until(()=>displayed!=null&&selected.i.id=="proofread","overdue preview");
  await Task.Delay(200);
  Shot(reader,"priority");
  AssertOk(!readToggle.Visible,"no read command for tasks");
  todoBtn.PerformClick();
  await Until(()=>list.Items.Count==3&&selected.i.id!="proofread"&&rows.Any(x=>x.i.id=="proofread"&&x.i.done),"complete moves out of priority");
  SelectView(3);
  await Until(()=>selected.i.id=="proofread"&&displayed!=null,"completed accessible");
  todoBtn.PerformClick();
  await Until(()=>rows.Single(x=>x.i.id=="proofread").i.action_required,"restore overdue task");
  ResetReader();
  SetReadingOnly(true);
  Shortcut(reader,new KeyEventArgs(Keys.Control|Keys.F));
  AssertOk(!readingOnly&&stream.Visible&&search.Width>10,"search restores navigation");
  search.Text="试读版";
  await Until(()=>list.Items.Count==1&&selected.i.id=="proofread","hit one section only");
  SetReadingOnly(true);SetReadingOnly(false);
  AssertOk(search.Text=="试读版"&&list.Items.Count==1&&selected.i.id=="proofread","focus mode preserves query");
  search.Text="demo-product";
  await Until(()=>list.Items.Count==3&&list.Items.Cast<Row>().All(x=>x.r.category=="产品设计"),"lookup by task ID");
  search.Text="no-such-item";search.Text="demo-studio";
  await Until(()=>list.Items.Count==2&&list.Items.Cast<Row>().All(x=>x.r.category=="内容运营"),"latest query wins");
  search.Clear();
  await Until(()=>list.Items.Count==11&&displayed!=null,"search reset");
  preferred=normal.Id;FilterReader(false);
  await Until(()=>displayed!=null&&selected.Id==normal.Id,"pending no deadline");
  if(focusBtn.Visible)focusBtn.PerformClick();else Flag("focus");
  await Until(()=>selected.i.manual_focus&&meta.Text.Contains("手动重点")&&views[5].number=="5","manual focus enters priority once");
  if(focusBtn.Visible)focusBtn.PerformClick();else Flag("focus");
  await Until(()=>!selected.i.focus&&views[5].number=="4","remove manual focus");
  if(starBtn.Visible)starBtn.PerformClick();else Flag("star");
  await Until(()=>selected.i.star==1&&!selected.i.focus,"favorite independent of focus");
  Privacy();
  AssertOk(reader==null&&!priorityBtn.Visible&&feed.Controls.OfType<Sheet>().All(c=>c.row==null),"private category and priority data hidden");
  Privacy();
 }
 async Task Test(){
  try{
   timer.Stop();
   // Automated checks run on shared or non-interactive desktops. Drive focus
   // deterministically, but always test real HWND visibility, size and placement.
   bool active=false;
   readerInFront=d=>active;
   AssertOk(ready&&rows.Count==0&&demo,"empty demo");
   Shot(win,"empty");
   AssertOk(!win.TopMost&&!pinMenu.Checked,"pin off on first run");
   var click=new MouseEventArgs(MouseButtons.Left,1,0,0,0);
   StartDrag(win,click);EndDrag(win,click);
   AssertOk(!Directory.Exists(prefs),"click without a drag leaves profile untouched");
   pinMenu.PerformClick();AssertOk(win.TopMost&&pinMenu.Checked,"manual pin");
   pinMenu.PerformClick();AssertOk(!win.TopMost&&!pinMenu.Checked,"manual unpin");
   AssertOk(!LoadOptions(prefs,"").pin&&saveError=="","unpin saved");
   var rc=CheckPreferences();File.AppendAllText("checks.txt","self test "+rc+"\n");AssertOk(rc==0,"migration, save while old file locked and rapid saves");
   File.Copy(@"samples\01_github.md",Path.Combine(data.inbox,"日报.md"));
   File.Copy(@"samples\02_fund.md",Path.Combine(data.inbox,"基金.md"));
   await Scan(true);await Scan(true);
   AssertOk(rows.Count==3,"scan and display");
   AssertOk(filter=="未读","default unread inbox");
   AssertOk(feed.Controls.Count==2&&feed.Controls.OfType<Sheet>().All(c=>!c.row.i.IsTask)&&badge.Text.EndsWith("2"),"task excluded from unread and badge");
   Shot(win,"cards");
   var normal=feed.Controls.OfType<Sheet>().First(c=>c.row.i.id=="reader");
   normal.CheckAt(win.Px(25),win.Px(49));
   await Until(()=>reader==null&&feed.Controls.Count==1&&rows.Single(x=>x.i.id=="reader").i.seen==1,"card check hides without opening");
   tabs[1].PerformClick();
   AssertOk(feed.Controls.Count==2,"all includes checked message");
   normal=feed.Controls.OfType<Sheet>().First(c=>c.row.i.id=="reader");
   normal.CheckAt(win.Px(25),win.Px(49));
   await Until(()=>rows.Single(x=>x.i.id=="reader").i.seen==0,"uncheck in all");
   tabs[0].PerformClick();
   AssertOk(feed.Controls.Count==2,"returned to unread");
   for(int left=1;left>=0;left--){
    var next=feed.Controls.OfType<Sheet>().First(c=>c.row!=null);
    next.CheckAt(win.Px(25),win.Px(49));
    await Until(()=>rows.Count(x=>!x.i.IsTask&&x.i.seen==0)==left,"remaining unread "+left);
   }
   AssertOk(feed.Controls.OfType<Sheet>().All(c=>c.row==null),"empty unread inbox");
   await Connect();
   AssertOk(rows.All(x=>x.i.IsTask?x.i.seen==0:x.i.seen==1),"checked state persists");
   tabs[1].PerformClick();
   for(int left=1;left>=0;left--){
    var next=feed.Controls.OfType<Sheet>().First(c=>c.row.i.seen==1);
    next.CheckAt(win.Px(25),win.Px(49));
    await Until(()=>rows.Count(x=>x.i.seen==1)==left,"remaining checked "+left);
   }
   await Connect();
   AssertOk(rows.All(x=>x.i.seen==0),"restored unread persists");
   tabs[2].PerformClick();AssertOk(feed.Controls.OfType<Sheet>().Single().row.i.id=="dashboard","todo tab");
   tabs[3].PerformClick();AssertOk(feed.Controls.OfType<Sheet>().Single().row.i.focus,"focus tab");
   tabs[0].PerformClick();AssertOk(feed.Controls.Count==2,"unread initial");
   tabs[1].PerformClick();
   var startZoom=win.factor;
   win.ResizeDpi(1.5f);Shot(win,"zoom150");
   AssertOk(win.Width==525,"150 percent");
   win.ResizeDpi(1f);Shot(win,"zoom100");
   AssertOk(win.Width==350,"100 percent");
   win.ResizeDpi(startZoom);
   int openHeight=win.Height;
   int frames=0;EventHandler count=(sender,args)=>frames++;win.SizeChanged+=count;
   Fold();bool moving=roll.Running;await Until(()=>!roll.Running&&win.Height==win.Px(54),"fold");
   win.SizeChanged-=count;AssertOk(!moving||frames>1,"fold frames "+frames);Shot(win,"fold");
   Fold();await Task.Delay(75);Fold();await Task.Delay(40);Fold();
   await Until(()=>!roll.Running&&win.Height==openHeight&&feed.Visible,"reverse and expand");
   Hide();AssertOk(!win.Visible&&tray.Visible,"hide with tray");
   Restore();AssertOk(win.Visible,"restore");
   // Enter through the actual card hit target, not the checkbox. The test launcher
   // uses a hidden startup style, so Form.Visible alone does not prove it opened.
   Action openMessage=()=>feed.Controls.OfType<Sheet>().Single(c=>c.row.i.id=="reader").CheckAt(win.Px(112),win.Px(50));
   openMessage();
   AssertOk(ReaderVisible(reader)&&IsWindowVisible(body.Handle),"first card opens a native reader after hidden startup");
   await Until(()=>displayed!=null&&markAfterRead==null,"read attempt settles when backgrounded");
   await Send(new{cmd="refresh"});
   AssertOk(rows.Single(x=>x.i.id=="reader").i.seen==0,"background reader preserves unread in storage");
   active=true;
   openMessage();
   reader.Hide();
   await Until(()=>displayed!=null&&markAfterRead==null,"hidden during load");
   await Send(new{cmd="refresh"});
   AssertOk(rows.Single(x=>x.i.id=="reader").i.seen==0,"hidden reader preserves unread in storage");
   openMessage();
   AssertOk(ReaderVisible(reader),"another click restores hidden reader");
   reader.WindowState=FormWindowState.Minimized;
   await Until(()=>displayed!=null&&markAfterRead==null,"minimized during load");
   await Send(new{cmd="refresh"});
   AssertOk(rows.Single(x=>x.i.id=="reader").i.seen==0,"minimized reader preserves unread in storage");
   openMessage();
   AssertOk(ReaderVisible(reader),"card restores minimized reader");
   await Until(()=>selected.i.seen==1&&body.Text.Contains("未读管理")&&!body.Text.Contains("##")&&!body.Text.Contains("聚合面板"),"open section marks only one read");
   AssertOk(list.Items.Count==1&&(string)kind.SelectedItem=="未读","reader hides read item");
   ShowWindow(reader.Handle,0);
   AssertOk(!IsWindowVisible(reader.Handle),"simulate native hidden state");
   Read(rows.First(x=>x.i.id=="reader"));
   AssertOk(ReaderVisible(reader)&&IsWindowVisible(body.Handle),"visible flag and native visibility resynchronized");
   await Until(()=>displayed!=null&&markAfterRead==null,"reopen already read message");
   SelectView(1);
   await Until(()=>list.Items.Count==2&&selected.i.id=="reader"&&displayed!=null,"reader all shows checked item");
   AssertOk(!body.Text.Contains("报告结束")&&body.Text.Contains("正文传输"),"clean reading view");
   body.Select(1,2);RefreshReader(true);
   AssertOk(body.SelectionStart==1&&body.SelectionLength==2,"refresh preserves reading selection");
   body.Select(0,0);
   Shot(reader,"history");
   string originalTitle=subject.Text;
   subject.Text="字幕校对先查答案泄露";
   Summary("英文例句保留原稿，重点检查停顿期间字幕是否提前揭晓答案。");
   body.Rtf=Reading("## 字幕校对先查答案泄露\n**事实。** 示例段落。\\n**应用。** 81 分（22+14）。核对字幕。\n来源｜[记录](https://example.org/demo)\n报告结束｜测试".Replace("\\n","\n"),subject.Text);
   AssertOk(brief.Visible&&body.Text.Contains("01   事实")&&body.Text.Contains("02   应用")&&body.Text.Contains("81 分")&&body.Text.Contains("https://example.org/demo")&&!body.Text.Contains("报告结束"),"article headings, summary and sources");
   body.Rtf=Reading("|项目|进度|\n|---|---|\n|字幕|已完成|\n1. 核对\n- 复查\n> 保留引用","测试");
   AssertOk(body.Text.Contains("项目")&&body.Text.Contains("已完成")&&body.Text.Contains("核对")&&body.Text.Contains("复查")&&body.Text.Contains("保留引用"),"table, steps, quote");
   // PREVIEW
   Summary(null);subject.Text=originalTitle;
   int paints=0,reads=ticket;
   InvalidateEventHandler track=(sender,args)=>paints++;
   list.Invalidated+=track;
   for(int k=0;k<24;k++){
    int index=new[]{0,1,0,1}[k%4];
    var at=list.GetItemRectangle(index);
    list.Sweep(new Point(at.Width/2,at.Top+at.Height/2));
    await Task.Delay(18);
   }
   await Task.Delay(180);list.Invalidated-=track;
   AssertOk(paints==0&&ticket==reads&&selected.i.id=="reader","hover sweep, invalidations "+paints);
   int startIndex=list.SelectedIndex;
   var down=new IntPtr(((list.ItemHeight/2)<<16)|list.Width/2);
   FormatPage(list.Handle,0x201,new IntPtr(1),down);
   list.SelectedIndex=1-startIndex;list.SelectedIndex=startIndex;
   FormatPage(list.Handle,0x202,IntPtr.Zero,new IntPtr(((startIndex*list.ItemHeight+list.ItemHeight/2)<<16)|list.Width/2));
   AssertOk(ticket==reads&&selected.i.id=="reader"&&!list.choosing,"drag across rows without opening previews");
   AssertOk(views[2].Text.EndsWith("1"),"task counter");
   body.Rtf=Reading("## 测试\n### 进度\n- **已核对** {1} \\ 🟢","测试");
   AssertOk(body.Text.Contains("进度")&&body.Text.Contains("已核对 {1} \\ 🟢")&&!body.Text.Contains("**"),"rich text escaping");
   tabs[0].PerformClick();AssertOk(feed.Controls.Count==1,"read removed from unread");
   ClickRowBox(list.SelectedIndex);
   await Until(()=>selected.i.seen==0&&feed.Controls.Count==2,"uncheck restores to floating inbox");
   SelectView(0);AssertOk(list.Items.Count==2,"uncheck restores to reader inbox");
   ClickRowBox(list.SelectedIndex);
   await Until(()=>list.Items.Count==1&&feed.Controls.Count==1&&selected.i.id!="reader","manual check hides selection without reading next");
   SelectView(1);
   ClickRowBox(list.Items.Cast<Row>().ToList().FindIndex(x=>x.i.id=="reader"));
   await Until(()=>feed.Controls.Count==2,"restore another row from all");
   list.SelectedIndex=list.Items.Cast<Row>().ToList().FindIndex(x=>x.i.id=="reader");
   await Until(()=>selected.i.seen==1,"open after restoring unread");
   Flag("seen");await Until(()=>selected.i.seen==0&&feed.Controls.Count==2,"restore unread");
   Flag("seen");await Until(()=>selected.i.seen==1,"seen");
   Flag("star");await Until(()=>selected.i.star==1,"star");
   Flag("focus");await Until(()=>selected.i.focus,"set focus");
   tabs[3].PerformClick();AssertOk(feed.Controls.Count==2,"manual focus count");
   Flag("focus");await Until(()=>!selected.i.focus&&feed.Controls.Count==1,"remove focus");
   tabs[2].PerformClick();
   todoBtn.PerformClick();
   await Until(()=>feed.Controls.Count==2&&list.Items.Count==1&&selected.i.id!="reader","convert message removes it from messages");
   SelectView(2);
   AssertOk(list.Items.Count==2&&list.Items.Cast<Row>().All(x=>x.i.IsTask&&!x.i.Checked),"tasks ignore previous read state");
   list.SelectedIndex=list.Items.Cast<Row>().ToList().FindIndex(x=>x.i.id=="reader");
   await Until(()=>selected.i.id=="reader"&&displayed!=null,"reader tasks");
   ClickRowBox(list.SelectedIndex);
   await Until(()=>list.Items.Count==1&&feed.Controls.Count==1&&selected.i.id=="dashboard"&&rows.Any(x=>x.i.id=="reader"&&x.i.done&&x.i.seen==1),"check removes task and advances preview");
   var last=feed.Controls.OfType<Sheet>().Single();
   AssertOk(last.row.i.IsTask&&last.row.i.seen==0,"unread task still pending");
   last.CheckAt(win.Px(25),win.Px(49));
   await Until(()=>list.Items.Count==0&&selected==null&&feed.Controls.OfType<Sheet>().All(c=>c.row==null)&&rows.Any(x=>x.i.id=="dashboard"&&x.i.done&&x.i.seen==0),"floating check clears last task and preserves unread");
   AssertOk(subject.Text=="暂无待办"&&views[2].Text.EndsWith("0")&&views[3].Text.EndsWith("2"),"empty detail and counters");
   SelectView(0);AssertOk(list.Items.Count==1&&selected.i.id=="overview","completed task never leaks into unread");
   SelectView(1);AssertOk(list.Items.Count==1,"completed task excluded from messages");
   await Connect();SelectView(3);
   AssertOk(list.Items.Count==2,"completed tasks persist");
   ClickRowBox(list.Items.Cast<Row>().ToList().FindIndex(x=>x.i.id=="dashboard"));
   await Until(()=>list.Items.Count==1&&selected.i.id=="reader"&&feed.Controls.OfType<Sheet>().Any(c=>c.row!=null&&c.row.i.id=="dashboard"&&c.row.i.seen==0),"uncheck restores task without reading");
   todoBtn.PerformClick();await Until(()=>selected==null&&list.Items.Count==0&&feed.Controls.Count==2,"restore button clears completed detail");
   SelectView(2);AssertOk(list.Items.Count==2,"both restored to pending");
   Read(rows.First(x=>x.i.id=="dashboard"));
   await Until(()=>displayed!=null&&selected.i.id=="dashboard"&&selected.i.seen==0&&selected.i.action_required,"opening a task never marks read or done");
   SelectView(1);AssertOk(list.Items.Count==1,"only messages");
   SelectView(2);
   Change(rows.First(x=>x.i.id=="reader"),"todo",false);
   await Until(()=>list.Items.Count==1&&rows.Any(x=>x.i.id=="reader"&&!x.i.IsTask&&x.i.seen==1),"convert back restores prior read state");
   SelectView(1);
   AssertOk(list.Items.Count==2&&list.Items.Cast<Row>().All(x=>!x.i.IsTask),"converted item only in messages");
   kind.SelectedItem="所有条目";AssertOk(list.Items.Count==3,"archive retains everything");
   kind.SelectedItem="收藏";AssertOk(list.Items.Count==1&&selected.i.id=="reader","favorites");
   kind.SelectedItem="所有条目";fullBtn.PerformClick();await Until(()=>body.Text.Contains("聚合面板"),"full report");
   ToggleRaw();await Until(()=>body.Text.Contains("schema_version"),"source");
   tabs[1].PerformClick();
   search.Text="不代表实际研究结果";await Until(()=>list.Items.Count==2,"full text search");
   search.Text="";
   File.Copy(@"samples\03_github_v2.md",Path.Combine(data.inbox,"升级.md"));
   await Scan(true);await Scan(true);
   AssertOk(rows.Count==5&&rows.Any(x=>x.r.v=="2"&&x.i.star==1&&x.i.seen==1),"revision");
   versions.Checked=true;FilterReader(false);AssertOk(list.Items.Count==5,"history");
   kind.SelectedItem="所有条目";
   list.TopIndex=0;
   int dest=list.SelectedIndex==0?1:0;
   var wanted=(Row)list.Items[dest];
   var hit=list.GetItemRectangle(dest);
   var release=new IntPtr(((hit.Top+hit.Height/2)<<16)|hit.Width/2);
   var prior=selected;
   FormatPage(list.Handle,0x201,new IntPtr(1),release);
   AssertOk(selected==prior,"defer reading until release");
   FormatPage(list.Handle,0x202,IntPtr.Zero,release);
   await Until(()=>selected.Id==wanted.Id&&displayed!=null,"mouse release opens chosen item");
   Privacy();AssertOk(reader==null,"privacy");Shot(win,"private");Privacy();
   Settings();Shot(settings,"settings");settings.Close();
   await Connect();AssertOk(rows.Count==5&&opt.privacy==false&&Snapshots(prefs).Length>0,"restart worker and preferences");
   AssertOk(Section("## 测试\n~~~\n## 模拟\n~~~\n结尾\n## 其他","测试").Contains("结尾"),"ignore fenced headings");
   var task=rows.First(r=>r.r.latest&&r.i.action_required);
   await Send(new{cmd="deadline",k=task.r.k,id=task.i.id,due=Today()});
   AssertOk(rows.Any(r=>Due(r.i)=="今天到期")&&date.Text.Contains("今日到期 1"),"deadline overview");
   await Send(new{cmd="deadline",k=task.r.k,id=task.i.id,due="2000-01-01"});
   AssertOk(date.Text.Contains("逾期 1")&&Due(Sorted(rows.Where(r=>r.r.latest&&r.i.action_required),"待办").First().i).StartsWith("逾期"),"overdue first");
   opt.expected="daily-expected";opt.hour=0;Render();
   AssertOk(notice.Text.Contains("daily-expected"),"missing report notice");
   opt.expected="";Render();
   await Backup(false);
   AssertOk(backupDay==Today()&&File.Exists(Directory.GetFiles(Path.Combine(root,"Backups","Recovery"),"FH-daily-*.sqlite3").First()),"verified daily backup");
   var point=await Send(new{cmd="backup",settings=opt});
   await Send(new{cmd="deadline",k=task.r.k,id=task.i.id,due=""});
   var restored=await Send(new{cmd="restore",name=point.snapshot,settings=opt});
   AssertOk(restored!=null&&restored.snapshot.StartsWith("FH-before-")&&date.Text.Contains("逾期 1"),"restore plus safety copy");
   worker.Dispose();await Scan(false);
   AssertOk(!ready&&retrySeconds==4&&status.Contains("重试"),"lost connection backoff");
   await Scan(false);AssertOk(!ready,"waiting before retry");
   timer.Start();await Until(()=>ready,"automatic timer tick");timer.Stop();
   AssertOk(ready&&retrySeconds==2&&rows.Count==5,"automatic reconnect");
   await CheckReader();
   File.AppendAllText("checks.txt","PASS\n");
  }catch(Exception ex){File.WriteAllText("failure.txt",ex.ToString());Environment.ExitCode=1;}
  finally{Exit();}
 }
}





