using System;using System.IO;using System.Linq;using System.Threading.Tasks;using System.Windows.Forms;using System.Drawing;partial class HubApp {
 void AssertOk(bool ok,string name){
  if(!ok)throw new Exception("FAIL "+name+" / "+status);
  File.AppendAllText("checks.txt","OK "+name+"\n");
 }
 // RichEdit does not draw into Control.DrawToBitmap. Render the same document into the test capture.
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
 static extern IntPtr FormatPage(IntPtr hwnd,int msg,IntPtr draw,IntPtr info);
 void CaptureText(Bitmap bitmap,bool multi){
  using(var g=Graphics.FromImage(bitmap)){
   var origin=body.PointToScreen(Point.Empty);
   int x=origin.X-reader.Left,y=origin.Y-reader.Top;
   int[] rect=new[]{x,y,x+body.ClientSize.Width,y+body.ClientSize.Height}.Select(v=>(int)(v*15/initial)).ToArray();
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
 void Shot(Form w,string name){using(var b=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(b,new Rectangle(0,0,w.Width,w.Height));if(w==reader)CaptureText(b,name=="article");b.Save(name+".png");}} async Task Until(Func<bool> readyNow,string name){
  for(int z=0;z<90&&!readyNow();z++)await Task.Delay(80);
  AssertOk(readyNow(),name);
 }
 void ClickRowBox(int index){
  var target=list.GetItemRectangle(index);
  var point=new IntPtr(((target.Top+win.Px(23))<<16)|win.Px(23));
  FormatPage(list.Handle,0x201,new IntPtr(1),point);
  FormatPage(list.Handle,0x202,IntPtr.Zero,point);
 }
 async Task Test(){
  try{
   timer.Stop();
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
   Read(rows.First(x=>x.i.id=="reader"));
   await Until(()=>selected.i.seen==1&&body.Text.Contains("未读管理")&&!body.Text.Contains("##")&&!body.Text.Contains("聚合面板"),"open section marks only one read");
   AssertOk(list.Items.Count==1&&(string)kind.SelectedItem=="未读","reader hides read item");
   views[1].PerformClick();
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
   views[0].PerformClick();AssertOk(list.Items.Count==2,"uncheck restores to reader inbox");
   ClickRowBox(list.SelectedIndex);
   await Until(()=>list.Items.Count==1&&feed.Controls.Count==1&&selected.i.id!="reader","manual check hides selection without reading next");
   views[1].PerformClick();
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
   views[2].PerformClick();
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
   views[0].PerformClick();AssertOk(list.Items.Count==1&&selected.i.id=="overview","completed task never leaks into unread");
   views[1].PerformClick();AssertOk(list.Items.Count==1,"completed task excluded from messages");
   await Connect();views[3].PerformClick();
   AssertOk(list.Items.Count==2,"completed tasks persist");
   ClickRowBox(list.Items.Cast<Row>().ToList().FindIndex(x=>x.i.id=="dashboard"));
   await Until(()=>list.Items.Count==1&&selected.i.id=="reader"&&feed.Controls.OfType<Sheet>().Any(c=>c.row!=null&&c.row.i.id=="dashboard"&&c.row.i.seen==0),"uncheck restores task without reading");
   todoBtn.PerformClick();await Until(()=>selected==null&&list.Items.Count==0&&feed.Controls.Count==2,"restore button clears completed detail");
   views[2].PerformClick();AssertOk(list.Items.Count==2,"both restored to pending");
   Read(rows.First(x=>x.i.id=="dashboard"));
   await Until(()=>displayed!=null&&selected.i.id=="dashboard"&&selected.i.seen==0&&selected.i.action_required,"opening a task never marks read or done");
   views[1].PerformClick();AssertOk(list.Items.Count==1,"only messages");
   views[2].PerformClick();
   Change(rows.First(x=>x.i.id=="reader"),"todo",false);
   await Until(()=>list.Items.Count==1&&rows.Any(x=>x.i.id=="reader"&&!x.i.IsTask&&x.i.seen==1),"convert back restores prior read state");
   views[1].PerformClick();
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
   File.AppendAllText("checks.txt","PASS\n");
  }catch(Exception ex){File.WriteAllText("failure.txt",ex.ToString());Environment.ExitCode=1;}
  finally{Exit();}
 }
}





