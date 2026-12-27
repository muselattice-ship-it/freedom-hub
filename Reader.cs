using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// Shared visual language for the floating inbox, navigation and reading pane.
partial class HubApp {
 const int MinReaderWidth=410,MinReaderHeight=342;
 static readonly int[] ReaderSizes={100,110,125,140,150};
 static int RowHeight(float z){return Math.Min(255,Px(ReaderRowHeight,z));}
 static float WindowScale(Control c){
  if(c.IsHandleCreated){
   try{
    uint dpi=GetDpiForWindow(c.Handle);
    if(dpi!=0)return dpi/96f;
   }catch(EntryPointNotFoundException){}
  }
  return initial;
 }
 float readerDpi;
 Size preferredReaderSize;
 void RememberReaderSize(PixelWindow d){
  preferredReaderSize=new Size(1200,740);
  Size before=Size.Empty;
  d.ResizeBegin+=(s,e)=>before=d.ClientSize;
  d.ResizeEnd+=(s,e)=>{
   if(!d.resizing&&d.WindowState==FormWindowState.Normal&&d.ClientSize!=before)
    preferredReaderSize=new Size(Px(d.ClientSize.Width,1/d.factor),Px(d.ClientSize.Height,1/d.factor));
  };
 }
 static float FitScale(float dpi,int percent,Rectangle area){
  // Keep every action reachable on a small laptop as well as a high-DPI display.
  float fit=Math.Min((area.Width-32*dpi)/MinReaderWidth,(area.Height-54*dpi)/MinReaderHeight);
  return Math.Max(.75f,Math.Min(dpi*percent/100f,fit));
 }
 void SyncReaderScale(PixelWindow d){
  if(reader!=d||d.IsDisposed||!d.IsHandleCreated||d.resizing||d.WindowState==FormWindowState.Minimized)return;
  float dpi=WindowScale(d);
  var area=Screen.FromControl(d).WorkingArea;
  if(Math.Abs(dpi-readerDpi)>.001f||Math.Abs(d.factor-FitScale(dpi,opt.readerPercent,area))>.001f)
   FitReader(d,dpi,area,Rectangle.Empty,false);
 }
 void FitReader(PixelWindow d,float dpi,Rectangle area,Rectangle suggested,bool opening){
  if(d.resizing||d!=reader||d.IsDisposed||dpi<=0)return;
  if(!ReaderSizes.Contains(opt.readerPercent))opt.readerPercent=100;
  float next=FitScale(dpi,opt.readerPercent,area);
  bool resize=opening||Math.Abs(next-d.factor)>.001f;
  int top=list.Items.Count>0?list.TopIndex:0;
  int scroll=categoryPanel.VerticalScroll.Value;
  var previous=d.Bounds;
  float old=d.factor;
  var client=d.ClientSize;
  var frame=new Size(d.Width-client.Width,d.Height-client.Height);
  d.resizing=true;d.SuspendLayout();
  try{
   readerDpi=dpi;
   d.MinimumSize=Size.Empty;
   if(resize){
    categoryPanel.AutoScrollPosition=Point.Empty;
    d.SetReaderScale(next);
   }
   var min=new Size(Px(MinReaderWidth,next)+frame.Width,Px(MinReaderHeight,next)+frame.Height);
   int maxW=area.Width-Px(14,dpi),maxH=area.Height-Px(14,dpi);
   d.MinimumSize=new Size(Math.Min(min.Width,maxW),Math.Min(min.Height,maxH));
   if(d.WindowState==FormWindowState.Normal){
    // A window clipped to the desktop at 150% should return to its original footprint
    // at 100%. Only a user's resize replaces the desired logical client size.
    int w=Px(preferredReaderSize.Width,next)+frame.Width;
    int h=Px(preferredReaderSize.Height,next)+frame.Height;
    if(!suggested.IsEmpty){
     w=suggested.Width;h=suggested.Height;
    }
    w=Math.Min(maxW,Math.Max(min.Width,w));h=Math.Min(maxH,Math.Max(min.Height,h));
    Rectangle center=opening?area:previous;
    int x=suggested.IsEmpty?center.Left+(center.Width-w)/2:suggested.Left;
    int y=suggested.IsEmpty?center.Top+(center.Height-h)/2:suggested.Top;
    d.SetBounds(Math.Max(area.Left,Math.Min(x,area.Right-w)),Math.Max(area.Top,Math.Min(y,area.Bottom-h)),w,h);
   }
  }finally{d.ResumeLayout(false);d.resizing=false;}
  LayoutReader();
  if(resize&&scroll>0)categoryPanel.AutoScrollPosition=new Point(0,Px(scroll,next/old));
  if(top>=0&&top<list.Items.Count)list.TopIndex=top;
  ApplyZoom();
 }
 void SetReaderSize(int value){
  if(!ReaderSizes.Contains(value)||reader==null)return;
  var d=(PixelWindow)reader;
  opt.readerPercent=value;
  FitReader(d,WindowScale(d),Screen.FromControl(d).WorkingArea,Rectangle.Empty,false);
  Save();
 }
 void DisplayMenu(){
  Popup(displayBtn,m=>{
   var group=new ToolStripMenuItem("整个阅读窗口"){Enabled=false};
   m.Items.Add(group);
   foreach(int size in ReaderSizes){
    int value=size;
    var choice=new ToolStripMenuItem(size==100?"跟随系统":"放大到 "+size+"%"){Checked=opt.readerPercent==size};
    choice.Click+=(s,e)=>SetReaderSize(value);
    m.Items.Add(choice);
   }
   m.Items.Add(new ToolStripSeparator());
   if(!larger.Visible){
    m.Items.Add("放大正文    Ctrl++",null,(s,e)=>ChangeZoom(10));
    m.Items.Add("缩小正文    Ctrl+−",null,(s,e)=>ChangeZoom(-10));
   }
   m.Items.Add("还原正文字号    Ctrl+0",null,(s,e)=>ChangeZoom(0));
   m.Items.Add(readingOnly?"恢复列表    F11":"专注阅读    F11",null,(s,e)=>SetReadingOnly(!readingOnly));
  });
 }
 // Native wheel zoom would bypass the toolbar and saved reading preference.
 // Keep Ctrl+wheel on the same bounded, stored scale as A− and A+.
 sealed class ArticleBox:RichTextBox {
  public Action<int> zoomStep;
  int delta;
  protected override void WndProc(ref Message m){
   if(m.Msg==0x020A&&(m.WParam.ToInt64()&8)!=0&&zoomStep!=null){
    delta+=unchecked((short)(m.WParam.ToInt64()>>16));
    int steps=delta/120;delta%=120;
    if(steps!=0)zoomStep(steps*10);
    m.Result=IntPtr.Zero;return;
   }
   base.WndProc(ref m);
  }
 }
 const int ReaderRowHeight=110;
 const string Paper="FFFFFF",Rail="F1F6F5",Ink="173536",Muted="506766",Teal="0A695D",Rule="DFE8E6";
 static readonly string[] Palette={"317D76","725699","3972A4","A5612D","A24B6D","5B7839","4960AC","9B5541"};
 // Preserve a category's hue during this session. Use the name as the primary cue.
 static readonly Dictionary<string,string> categoryColors=new Dictionary<string,string>();
 static string CategoryInk(string name){
  string color;
  if(categoryColors.TryGetValue(name,out color))return color;
  uint code=0;
  foreach(char c in name)code=unchecked(code*31+c);
  int index=(int)(code%Palette.Length);
  while(categoryColors.Count<Palette.Length&&categoryColors.ContainsValue(Palette[index]))index=(index+1)%Palette.Length;
  return categoryColors[name]=Palette[index];
 }
 static string CountText(int n){return n>99?"99+":n.ToString();}
 static string RowDescription(Row x){
  return String.Join("，",new[]{x.r.category,StateLabel(x.i),x.i.priority,FocusReason(x.i),Due(x.i),x.i.title,x.i.summary}.Where(s=>s!=""));
 }
 static string DayLabel(Report r){
  return r.date==Today()?"今天":r.date.Substring(0,4)==Today().Substring(0,4)?r.date.Substring(5):r.date;
 }
 static string When(Row x,bool clock){
  var i=x.i;
  if(i.action_required)return Due(i);
  return DayLabel(x.r)+(clock?"  "+x.r.time:"");
 }
 static string DateInk(Item i){return Attention(i)==0?"AC3226":Attention(i)==1?"915308":Muted;}
 static void Dot(Graphics g,int x,int y,float z,string color){
  var s=g.Save();
  g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
  using(var brush=new SolidBrush(C(color)))g.FillEllipse(brush,Rect(x,y,8,8,z));
  g.Restore(s);
 }
 static void Chip(Graphics g,string text,Rectangle box,float z,string bg,string fg){
  Surface(g,box,Px(5,z),C(bg),Color.Transparent);
  using(var font=At(z,9,true))Line(g,text,font,box,C(fg),TextFormatFlags.HorizontalCenter);
 }
 static void Priority(Graphics g,Item i,int left,int top,float z){
  DrawPriority(g,i,Rect(left,top,i.focus?64:32,21,z),z);
 }
 static void DrawPriority(Graphics g,Item i,Rectangle box,float z){
  bool severe=i.priority=="P0";
  bool hot=i.focus&&!i.Checked;
  string fg=hot?(severe?"A12828":"8C4C09"):"485E70";
  string bg=hot?(severe?"FDE5E5":"FFECCB"):"EAF0F4";
  Chip(g,i.priority+(i.focus?" 重点":""),box,z,bg,fg);
 }
 static void DrawCard(Graphics g,Row x,int pixels,float z){
  int w=(int)(pixels/z);
  var i=x.i;
  int left=i.focus?85:53;
  Priority(g,i,15,11,z);
  using(var small=At(z,9.25f))using(var title=At(z,11.5f,true))using(var copy=At(z,10)){
   Dot(g,left,18,z,CategoryInk(x.r.category));
   int right=i.action_required?(Due(i).Length>10?105:76):DayLabel(x.r).Length>5?114:91;
   string kind=i.IsTask?StateLabel(i)+" · ":"";
   Line(g,kind+x.r.category,small,Rect(left+13,11,w-left-right-24,22,z),C(Ink),TextFormatFlags.Left);
   Line(g,When(x,true),small,Rect(w-right-15,11,right,22,z),C(DateInk(i)),TextFormatFlags.Right);
   TickBox(g,16,40,z,i.Checked);
   Line(g,(i.star==1?"★  ":"")+i.title,title,Rect(42,36,w-58,25,z),C(i.Checked?Muted:Ink),TextFormatFlags.Left);
   Line(g,i.summary,copy,Rect(16,63,w-32,23,z),C(Muted),TextFormatFlags.Left);
  }
 }
 void DrawEntry(object sender,DrawItemEventArgs e){
  if(e.Index<0||e.Index>=list.Items.Count||e.Bounds.Width<=0)return;
  var x=(Row)list.Items[e.Index];var i=x.i;
  float z=Zoom(list);int w=(int)(e.Bounds.Width/z);
  var g=e.Graphics;
  bool active=(e.State&DrawItemState.Selected)!=0;
  var saved=g.Save();
  g.TranslateTransform(0,e.Bounds.Top);
  using(var bg=new SolidBrush(C(active?"E0F2EB":Paper)))g.FillRectangle(bg,0,0,e.Bounds.Width,e.Bounds.Height);
  if(active)Surface(g,Rect(0,9,4,(int)(e.Bounds.Height/z)-18,z),Px(2,z),C(Teal),Color.Transparent);
  TickBox(g,17,e.Bounds.Height/z<74?8:16,z,i.Checked);
  int rowUnits=(int)Math.Round(e.Bounds.Height/z);
  int last=rowUnits-(rowUnits<74?26:34);
  Dot(g,19,last+8,z,CategoryInk(x.r.category));
  using(var pen=new Pen(C(Rule)))g.DrawLine(pen,Px(17,z),e.Bounds.Height-1,e.Bounds.Width-Px(12,z),e.Bounds.Height-1);
  g.Restore(saved);
  // TextRenderer uses device coordinates, including for rows partially above the viewport.
  Func<int,int,int,int,Rectangle> cell=(l,t,b,h)=>{
   var rect=Rect(l,t,b,h,z);rect.Offset(0,e.Bounds.Top);return rect;
  };
  int badge=i.focus?64:32;
  using(var small=At(z,9.75f))using(var title=At(z,12,!i.Checked))using(var copy=At(z,10.5f)){
   Line(g,(i.star==1?"★  ":"")+i.title,title,cell(44,rowUnits<74?2:10,w-60,28),C(i.Checked?Muted:Ink),TextFormatFlags.Left);
   if(last>=66)Line(g,i.summary,copy,cell(18,42,w-34,24),C(Muted),TextFormatFlags.Left);
   int timeWidth=i.action_required?(Due(i).Length>10?105:Due(i).Length>=8?74:60):(DayLabel(x.r).Length>5?76:48);
   int tagX=w-timeWidth-badge-22;
   string category=(!x.r.latest?"旧版 · ":"")+x.r.category;
   Line(g,category,small,cell(33,last,tagX-78,23),C(CategoryInk(x.r.category)),TextFormatFlags.Left);
   Line(g,StateLabel(i),small,cell(tagX-45,last,42,23),C(i.action_required?"285D94":i.Checked?Muted:Teal),TextFormatFlags.HorizontalCenter);
   DrawPriority(g,i,cell(tagX,last+1,badge,21),z);
   Line(g,When(x,false),small,cell(w-timeWidth-14,last,timeWidth,23),C(DateInk(i)),TextFormatFlags.Right);
  }
 }
 sealed class NavButton:Button {
  public string title,glyph,number="",dot;
  public bool active;
  bool hover;
  public NavButton(){
   DoubleBuffered=true;Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;UseMnemonic=false;
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
  }
  public void UpdateCount(int count,bool on){
   number=CountText(count);active=on;
   Text=title+" "+number;
   AccessibleName=title+" "+count+(on?"，当前":"");
   Invalidate();
  }
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;float z=Zoom(this);int w=(int)(Width/z);
   g.Clear(Parent.BackColor);
   if(active||hover||Focused&&ShowFocusCues)Surface(g,ClientRectangle,Px(8,z),
     C(active?"D3EBE3":hover?"E4EEEC":Rail),Focused&&ShowFocusCues?C(Teal):Color.Transparent);
   Color ink=C(active?Teal:Ink);
   if(dot!=null)Dot(g,15,14,z,dot);
   else using(var icon=At(z,11,false,"Segoe MDL2 Assets"))
    Line(g,glyph,icon,Rect(8,0,23,36,z),C(active?Teal:title=="优先处理"?"A45814":Muted),TextFormatFlags.HorizontalCenter);
   using(var f=At(z,11,active))Line(g,title,f,Rect(38,0,w-81,36,z),ink,TextFormatFlags.Left);
   using(var n=At(z,10,active,"Segoe UI"))Line(g,number,n,Rect(w-43,0,31,36,z),active?ink:C(Muted),TextFormatFlags.Right);
  }
 }
 static readonly string[] NavIcons={"\uE715","\uE8BD","\uE73A","\uE73E","\uE8FD","\uE945","\uE7C1","\uE734"};
 static readonly int[] NavOrder={4,5,0,2,6,7,1,3};
 readonly string[] readerViews={"未读","全部消息","待办","已完成","所有条目","优先处理","重点","收藏"};
 Panel rail,categoryPanel,stream,detail,searchBox,readingBar,pager;
 Button previousEntry,nextEntry,readToggle;
 Label pageCount;
 int previewSlot;
 Label streamTitle,categoryTitle,searchHint,byline,divider,railRule;
 int dateRange;
 bool readingOnly,singlePane,showIndex;
 Button indexBtn,articleBtn;
 Button readingMode,displayBtn;
 readonly string[] dates={"全部日期","今天签发","近 7 天"};
 Button datesBtn,categoryBtn,clearSearch,clearAll,focusBtn,starBtn,smaller,larger,resetZoom;
 NavButton[] views;
 readonly List<NavButton> categoryLinks=new List<NavButton>();
 static string ViewTitle(string value){return value=="未读"?"未读消息":value;}
 static void Place(Control c,int x,int y,int w,int h,float z){c.Bounds=Rect(x,y,Math.Max(w,1),Math.Max(h,1),z);}
 void BuildNavigation(){
  rail=Put(reader,new SmoothPanel{BackColor=C(Rail)},0,0,192,720);
  Put(rail,new Mark(),19,18,32,32);
  Text(rail,"Freedom Hub",60,14,130,40,12,Ink,true).Font=Face(12,true,"Segoe UI");
  views=new NavButton[readerViews.Length];
  for(int j=0;j<NavOrder.Length;j++){
   int id=NavOrder[j];
   var b=views[id]=Put(rail,new NavButton{title=ViewTitle(readerViews[id]),glyph=NavIcons[id]},10,69+j*38,172,36);
   b.Click+=(s,e)=>kind.SelectedItem=readerViews[id];
  }
  hints.SetToolTip(views[5],"按逾期、今天到期、其余未处理重点排序");
  hints.SetToolTip(views[6],"所有重点，包括已读消息与已完成任务");
  hints.SetToolTip(views[1],"仅消息，包括已读与未读");
  railRule=Text(rail,"",19,387,154,1);railRule.BackColor=C("D7E4DF");
  categoryTitle=Text(rail,"报告分类",22,398,155,25,9.5f,Muted,true);
  categoryPanel=Put(rail,new SmoothPanel{AutoScroll=true,BackColor=C(Rail)},0,432,192,277);
 }
 void SyncCategories(){
  string[] next=cats.Items.Cast<string>().ToArray();
  if(categoryLinks.Select(b=>b.title).SequenceEqual(next))return;
  categoryPanel.SuspendLayout();
  foreach(var button in categoryLinks)button.Dispose();
  categoryLinks.Clear();
  for(int j=0;j<next.Length;j++){
   int index=j;
   var b=Put(categoryPanel,new NavButton{title=next[j],dot=j>0?CategoryInk(next[j]):null,glyph="\uE8B7"},10,38*j,155,36);
   hints.SetToolTip(b,next[j]);
   b.Click+=(s,e)=>cats.SelectedIndex=index;
   categoryLinks.Add(b);
  }
  categoryPanel.ResumeLayout();
  SizeCategories();
 }
 void SizeCategories(){
  float z=Zoom(categoryPanel);
  int bar=categoryLinks.Count*Px(38,z)>categoryPanel.Height?SystemInformation.VerticalScrollBarWidth:0;
  foreach(var b in categoryLinks)b.Width=Math.Max(1,categoryPanel.Width-Px(20,z)-bar);
 }
 void BuildStream(){
  stream=Put(reader,new SmoothPanel{BackColor=Color.White},192,0,350,720);
  streamTitle=Text(stream,"",18,13,218,36,15,Ink,true);
  articleBtn=Btn(stream,"正文 ›",185,15,68,33,()=>ShowIndex(false),"E0F0EB",Teal);
  filters=Btn(stream,"筛选",270,15,64,33,FilterMenu,"EAF2F0");
  hints.SetToolTip(filters,"切换视图、选择分类或查看旧版");
  searchBox=Put(stream,new SmoothPanel{BackColor=C("F0F4F4")},16,59,318,38);
  Text(searchBox,"\uE721",12,0,24,38,10,Muted).Font=Face(11,false,"Segoe MDL2 Assets");
  search=Put(searchBox,new TextBox{Font=Face(10.5f),BorderStyle=BorderStyle.None,ForeColor=C(Ink),BackColor=searchBox.BackColor,AccessibleName="搜索条目"},38,9,240,24);
  hints.SetToolTip(search,"在当前范围搜索标题、摘要、正文、报告或任务 ID  (Ctrl+F)");
  searchHint=Text(searchBox,"搜索条目或报告 ID",38,0,243,38,10,Muted);
  searchHint.BackColor=searchBox.BackColor;
  searchHint.AccessibleName="搜索条目或报告 ID";
  searchHint.Click+=(a,b)=>search.Focus();searchHint.BringToFront();
  search.GotFocus+=(a,b)=>RefreshSearchBox();
  search.LostFocus+=(a,b)=>RefreshSearchBox();
  clearSearch=Glyph(searchBox,"\uE711","清空搜索",283,3,()=>{search.Clear();search.Focus();},"F0F4F4");
  clearSearch.Visible=false;
  categoryBtn=Btn(stream,"全部分类",16,107,182,29,CategoryMenu,"EDF4F2");
  datesBtn=Btn(stream,"全部日期",166,107,90,29,DateMenu,"EDF4F2");
  hints.SetToolTip(datesBtn,"按报告签发日期筛选（北京时间），不按任务截止日期筛选");
  clearAll=Btn(stream,"清空筛选",254,107,80,29,ResetReader,Paper);
  list=Put(stream,new InboxList{check=ToggleBox,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=RowHeight(initial),
   BackColor=Color.White,BorderStyle=BorderStyle.None,IntegralHeight=false,AccessibleName="条目列表"},0,146,350,574);
  list.DrawItem+=DrawEntry;
  list.KeyDown+=(s,e)=>{
   if(e.KeyCode==Keys.Enter&&!e.Control){list.commit();e.SuppressKeyPress=true;}
  };
  divider=Text(stream,"",0,145,350,1);divider.BackColor=C(Rule);
 }
 void RefreshSearchBox(){
  bool empty=search.Text.Length==0;
  searchHint.Visible=empty&&!search.Focused;
  clearSearch.Visible=!empty;
  // Keep the native edit control in the tab order without covering its placeholder.
  search.Width=empty&&!search.Focused?1:searchHint.Width;
 }
 void BuildDetail(){
  detail=Put(reader,new SmoothPanel{BackColor=Color.White},542,0,658,720);
  var edge=Put(detail,new Panel{BackColor=C(Rule)},0,0,1,720);
  edge.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left;
  readingBar=Put(detail,new SmoothPanel{BackColor=Color.White},1,0,657,62);
  indexBtn=Btn(readingBar,"‹ 列表",13,14,58,34,()=>ShowIndex(true),"E0F0EB",Teal);
  displayBtn=Btn(readingBar,"界面 ▾",13,14,70,34,DisplayMenu,"E0F0EB",Teal);
  displayBtn.AccessibleName="阅读窗口大小";
  smaller=Btn(readingBar,"A−",16,15,36,32,()=>ChangeZoom(-10),"F1F5F4");
  resetZoom=Btn(readingBar,"100%",54,15,53,32,()=>ChangeZoom(0),Paper);
  larger=Btn(readingBar,"A+",109,15,36,32,()=>ChangeZoom(10),"F1F5F4");
  hints.SetToolTip(smaller,"缩小正文  (Ctrl+−)");hints.SetToolTip(larger,"放大正文  (Ctrl++)");
  hints.SetToolTip(resetZoom,"还原正文字号  (Ctrl+0)");
  readingMode=Btn(readingBar,"专注阅读",158,15,79,32,()=>SetReadingOnly(!readingOnly),"F1F5F4");
  hints.SetToolTip(readingMode,"隐藏或恢复左侧列表  (F11)");
  smaller.AccessibleName="缩小正文";larger.AccessibleName="放大正文";resetZoom.AccessibleName="还原正文字号";
  fullBtn=Btn(readingBar,"全文",266,14,60,34,()=>{full=source||!full;source=false;ShowRow();},"EDF4F2");
  starBtn=Btn(readingBar,"☆",332,14,36,34,()=>Flag("star"),"EDF4F2");starBtn.Font=Face(13,true,"Segoe UI Symbol");
  focusBtn=Btn(readingBar,"设为重点",374,14,80,34,()=>Flag("focus"),"EDF4F2");
  todoBtn=Btn(readingBar,"",460,14,94,34,()=>ToggleTask(selected),"126C5D","FFFFFF");
  moreBtn=Btn(readingBar,"···",560,14,39,34,More,"EDF4F2");moreBtn.Font=Face(13,true);
  moreBtn.AccessibleName="更多操作";hints.SetToolTip(moreBtn,"更多操作、截止日期和源文件");
  readingBar.Paint+=(s,e)=>{using(var pen=new Pen(C(Rule)))e.Graphics.DrawLine(pen,0,readingBar.Height-1,readingBar.Width,readingBar.Height-1);};
  meta=Text(detail,"",38,84,580,26,10.25f,Teal,true);
  subject=Put(detail,new Label{Font=Face(18,true),UseMnemonic=false,AutoEllipsis=true,ForeColor=C(Ink),BackColor=Color.White,TextAlign=ContentAlignment.MiddleLeft},38,118,580,43);
  byline=Text(detail,"",38,167,580,23,10,Muted);
  brief=Put(detail,new Label{Font=Face(11.25f),UseMnemonic=false,AutoEllipsis=true,BackColor=C("EAF5F0"),ForeColor=C("14594D"),TextAlign=ContentAlignment.MiddleLeft,Visible=false},38,210,580,55);
  body=Put(detail,new ArticleBox{zoomStep=ChangeZoom,ReadOnly=true,DetectUrls=false,WordWrap=true,ScrollBars=RichTextBoxScrollBars.Vertical,Font=Face(12),
   BorderStyle=BorderStyle.None,ForeColor=C(Ink),BackColor=Color.White,MaxLength=int.MaxValue,AccessibleName="报告正文"},39,217,580,480);
  pager=Put(detail,new SmoothPanel{BackColor=Color.White},38,660,580,47);
  previousEntry=Btn(pager,"上一条",0,7,76,33,()=>Preview(-1),"EBF3F1",Teal);
  pageCount=Text(pager,"",80,7,88,33,10,Muted);
  pageCount.TextAlign=ContentAlignment.MiddleCenter;
  nextEntry=Btn(pager,"下一条",172,7,76,33,()=>Preview(1),"EBF3F1",Teal);
  readToggle=Btn(pager,"标为已读",474,7,100,33,()=>ToggleSeen(selected),"E1F1EB",Teal);
  hints.SetToolTip(previousEntry,"预览上一条，不改变处理状态  (K)");
  hints.SetToolTip(nextEntry,"预览下一条，不改变处理状态  (J)");
  hints.SetToolTip(pageCount,"当前筛选范围内的位置");
  ApplyZoom();
 }
 int Adjacent(int step){
  int index=list.SelectedIndex;
  // A just-read message stays open even though its unread row is gone.
  return index>=0?index+step:previewSlot+(step<0?-1:0);
 }
 void Preview(int step){
  int index=Adjacent(step);
  if(index<0||index>=list.Items.Count)return;
  if(!readingOnly&&stream.Visible)list.Focus();
  list.previewing=true;
  try{list.SelectedIndex=index;}finally{list.previewing=false;}
 }
 void UpdatePager(){
  int n=list.Items.Count,idx=list.SelectedIndex;
  previousEntry.Enabled=Adjacent(-1)>=0&&n>0;
  nextEntry.Enabled=Adjacent(1)<n&&n>0;
  pageCount.Text=idx>=0?(idx+1)+" / "+n:"余 "+n+" 条";
  bool message=selected!=null&&!selected.i.IsTask;
  readToggle.Visible=message;
  if(message)readToggle.Text=selected.i.seen==0?"标为已读":"恢复未读";
 }
 void ChangeZoom(int delta){
  int next=delta==0?100:Math.Min(150,Math.Max(90,opt.readingPercent+delta));
  if(next==opt.readingPercent)return;
  opt.readingPercent=next;ApplyZoom();Save();
 }
 void ApplyZoom(){
  opt.readingPercent=Math.Max(90,Math.Min(150,opt.readingPercent));
  resetZoom.Text=opt.readingPercent+"%";
  // RichEdit uses physical monitor DPI for RTF. Add the user's reader scale only once.
  if(body.IsHandleCreated){
   float zoom=opt.readingPercent/100f*Zoom(reader)/WindowScale(body);
   if(Math.Abs(body.ZoomFactor-zoom)>.001f)body.ZoomFactor=zoom;
  }
  displayBtn.BackColor=C(opt.readerPercent==100?"E7F1EE":"C9E9DD");
  string display=opt.readerPercent==100?"跟随系统":opt.readerPercent+"%";
  hints.SetToolTip(displayBtn,"界面大小  ·  "+display+"\n缩放整个阅读窗口，悬浮窗保持原样");
  hints.SetToolTip(resetZoom,"正文字号 "+resetZoom.Text+"  ·  点击还原  (Ctrl+0)");
  smaller.Enabled=opt.readingPercent>90;larger.Enabled=opt.readingPercent<150;
 }
 void ShowIndex(bool value){
  readingOnly=false;showIndex=value;
  LayoutReader();
  if(value)list.Focus();else body.Focus();
 }
 void SetReadingOnly(bool value){
  readingOnly=value;
  showIndex=!value&&singlePane;
  LayoutReader();
  if(value)body.Focus();else list.Focus();
 }
 void LayoutToolbar(int page,float z){
  bool hasRow=selected!=null;
  bool star=page>=570,focus=page>=525;
  int x=page-14;
  Place(moreBtn,x-=36,14,36,34,z);
  Place(todoBtn,x-=94,14,88,34,z);
  if(focus)Place(focusBtn,x-=84,14,78,34,z);
  if(star)Place(starBtn,x-=40,14,34,34,z);
  Place(fullBtn,x-=60,14,54,34,z);
  starBtn.Visible=star&&hasRow;
  focusBtn.Visible=focus&&hasRow;
  indexBtn.Visible=singlePane;
  int offset=singlePane?64:0;
  Place(displayBtn,13+offset,14,70,34,z);
  bool zoom=x>=174+offset,percent=x>=230+offset;
  smaller.Visible=larger.Visible=zoom;
  Place(smaller,91+offset,15,36,32,z);
  resetZoom.Visible=percent;
  Place(resetZoom,130+offset,15,49,32,z);
  Place(larger,(percent?182:130)+offset,15,36,32,z);
  readingMode.Visible=x>=311&&!singlePane;
  readingMode.Text=readingOnly?"恢复列表":"专注阅读";
  Place(readingMode,226,14,78,34,z);
 }
 void LayoutReader(){
  if(reader==null||body==null||body.IsDisposed||reader.WindowState==FormWindowState.Minimized)return;
  float z=Zoom(reader);
  int w=(int)Math.Round(reader.ClientSize.Width/z),h=(int)Math.Round(reader.ClientSize.Height/z);
  bool wide=!readingOnly&&w>=1030&&h>=525;
  singlePane=w<724;
  if(!singlePane)showIndex=false;
  stream.Visible=!readingOnly&&(!singlePane||showIndex);
  detail.Visible=!singlePane||!showIndex;
  int nav=wide?192:0;
  int panel=singlePane?w:Math.Min(386,Math.Max(310,(w-nav)*35/100));
  int page=readingOnly||singlePane?w:w-nav-panel;
  rail.Visible=wide;
  if(wide){
   Place(rail,0,0,nav,h,z);
   Place(categoryPanel,0,432,nav,h-444,z);SizeCategories();
  }
  Place(stream,nav,0,panel,h,z);
  articleBtn.Visible=singlePane;
  Place(articleBtn,panel-166,15,68,33,z);
  Place(streamTitle,18,13,panel-(singlePane?196:114),36,z);
  Place(filters,panel-89,15,73,33,z);
  Place(searchBox,16,59,panel-32,38,z);
  searchHint.Width=Px(panel-108,z);RefreshSearchBox();
  clearSearch.Left=Px(panel-66,z);
  Place(categoryBtn,16,107,panel-197,29,z);
  Place(datesBtn,panel-175,107,91,29,z);
  Place(clearAll,panel-81,107,73,29,z);
  filters.Text=wide?"筛选":"切换视图";
  divider.Width=stream.Width;
  Place(list,0,146,panel,h-146,z);
  Place(detail,readingOnly||singlePane?0:nav+panel,0,page,h,z);
  Place(readingBar,1,0,page-1,62,z);
  LayoutToolbar(page,z);
  LayoutArticle();
 }
 string summaryText;
 void Summary(string text){
  summaryText=text;
  LayoutArticle();
 }
 void LayoutArticle(){
  float z=Zoom(detail);
  int pad=Math.Max(Px(detail.ClientSize.Width<Px(530,z)?23:36,z),(detail.ClientSize.Width-Px(740,z))/2);
  int width=Math.Max(Px(150,z),detail.ClientSize.Width-pad*2);
  bool shortView=detail.ClientSize.Height<Px(560,z);
  meta.SetBounds(pad,Px(shortView?72:84,z),width,Px(25,z));
  int titleHeight=TextRenderer.MeasureText(subject.Text,subject.Font,new Size(width,int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height;
  int maxLines=detail.Height<Px(350,z)?1:shortView?2:3;
  subject.SetBounds(pad-1,meta.Bottom+Px(6,z),width,Math.Max(Px(38,z),Math.Min(maxLines*subject.Font.Height,titleHeight+Px(6,z))));
  byline.SetBounds(pad,subject.Bottom+Px(5,z),width,Px(24,z));
  int top=byline.Bottom+Px(shortView?12:21,z);
  bool showPager=selected!=null&&detail.Height-top>=Px(230,z);
  pager.Visible=showPager;
  pager.SetBounds(pad,detail.Height-Px(54,z),width,Px(47,z));
  bool tight=pager.Width<Px(360,z);
  Place(previousEntry,0,7,tight?62:76,33,z);
  Place(pageCount,tight?64:80,7,tight?74:88,33,z);
  Place(nextEntry,tight?140:172,7,tight?62:76,33,z);
  readToggle.Width=Px(tight?82:100,z);
  readToggle.Left=pager.Width-readToggle.Width;
  int bottom=showPager?pager.Top-Px(8,z):detail.ClientSize.Height-Px(18,z);
  brief.Visible=false;
  if(!String.IsNullOrWhiteSpace(summaryText)){
   var space=new Padding(Px(14,z),Px(10,z),Px(14,z),Px(10,z));
   brief.Padding=space;
   brief.Text=summaryText;
   int height=TextRenderer.MeasureText(summaryText,brief.Font,new Size(Math.Max(1,width-space.Horizontal),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+space.Vertical;
   int max=Math.Min(brief.Font.Height*4+space.Vertical,bottom-top-Px(144,z));
   if(max>=brief.Font.Height+space.Vertical){
    hints.SetToolTip(brief,summaryText);
    brief.SetBounds(pad,top,width,Math.Min(max,height));brief.Visible=true;top=brief.Bottom+Px(18,z);
   }
  }
  body.SetBounds(pad+1,top,width,Math.Max(1,bottom-top));
 }
 void Shortcut(object sender,KeyEventArgs e){
  if(e.KeyCode==Keys.F11)SetReadingOnly(!readingOnly);
  else if(e.Control&&e.KeyCode==Keys.F){if(singlePane)ShowIndex(true);else if(readingOnly)SetReadingOnly(false);search.Focus();search.SelectAll();}
  else if(e.Control&&e.KeyCode==Keys.Enter)ToggleTask(selected);
  else if(e.Control&&(e.KeyCode==Keys.Oemplus||e.KeyCode==Keys.Add))ChangeZoom(10);
  else if(e.Control&&(e.KeyCode==Keys.OemMinus||e.KeyCode==Keys.Subtract))ChangeZoom(-10);
  else if(e.Control&&(e.KeyCode==Keys.D0||e.KeyCode==Keys.NumPad0))ChangeZoom(0);
  else if(!search.Focused&&e.Modifiers==Keys.None&&(e.KeyCode==Keys.J||e.KeyCode==Keys.K)){
   Preview(e.KeyCode==Keys.J?1:-1);
  }else return;
  e.SuppressKeyPress=true;
 }
 void DateMenu(){
  Popup(datesBtn,m=>{
   for(int j=0;j<dates.Length;j++){
    int index=j;
    var item=new ToolStripMenuItem(dates[j]){Checked=index==dateRange};
    item.Click+=(s,e)=>{dateRange=index;FilterReader(false);};m.Items.Add(item);
   }
  });
 }
 void CategoryMenu(){
  Popup(categoryBtn,m=>AddCategories(m.Items));
 }
 void AddCategories(ToolStripItemCollection items){
  for(int j=0;j<cats.Items.Count;j++){
   int index=j;
   string name=(string)cats.Items[j];
   var item=new ToolStripMenuItem(name.Replace("&","&&")+"    "+categoryLinks[j].number){Checked=index==cats.SelectedIndex};
   item.Click+=(s,e)=>cats.SelectedIndex=index;items.Add(item);
  }
 }
 void ResetReader(){
  updating=true;dateRange=0;search.Clear();cats.SelectedIndex=0;kind.SelectedItem="所有条目";versions.Checked=false;
  updating=false;RefreshReader();
 }
 void FilterMenu(){
  Popup(filters,m=>{
   var category=new ToolStripMenuItem("分类");
   AddCategories(category.DropDownItems);m.Items.Add(category);
   foreach(string label in NavOrder.Select(id=>readerViews[id]).Concat(new[]{"已读","研究","P0","P1","P2","P3"})){
    var item=new ToolStripMenuItem(ViewTitle(label)){Checked=(string)kind.SelectedItem==label};
    item.Click+=(s,e)=>kind.SelectedItem=label;m.Items.Add(item);
   }
   m.Items.Add(new ToolStripSeparator());
   var old=new ToolStripMenuItem("包含旧版"){Checked=versions.Checked};
   old.Click+=(s,e)=>{versions.Checked=!versions.Checked;RefreshReader();};m.Items.Add(old);
   m.Items.Add("清空筛选",null,(s,e)=>ResetReader());
  });
 }
 void UpdateCounts(int[] counts,Dictionary<string,int> grouped,string f){
  for(int j=0;j<views.Length;j++)views[j].UpdateCount(counts[j],f==readerViews[j]);
  for(int j=0;j<categoryLinks.Count;j++){
   int number;
   if(j==0)number=grouped.Values.Sum();
   else grouped.TryGetValue((string)cats.Items[j],out number);
   categoryLinks[j].UpdateCount(number,cats.SelectedIndex==j);
  }
  categoryTitle.Text="分类  ·  "+ViewTitle(f);
  datesBtn.Text=dates[dateRange]+"   ▾";
  datesBtn.BackColor=C(dateRange==0?"EDF4F2":"CFEADE");
  streamTitle.Text=ViewTitle(f)+"  "+list.Items.Count;
  categoryBtn.Text=(string)cats.SelectedItem+(versions.Checked?"   ·   含旧版":"")+"   ▾";
  clearAll.Visible=dateRange!=0||cats.SelectedIndex>0||versions.Checked||search.Text.Length>0||!readerViews.Contains(f);
  reader.Text=win.Text+"  /  "+ViewTitle(f)+(cats.SelectedIndex>0?"  ·  "+(string)cats.SelectedItem:"");
 }
 void DetailHeader(Row x){
  foreach(var b in new[]{todoBtn,fullBtn,moreBtn,focusBtn,starBtn})b.Visible=x!=null;
  if(x==null){
   hints.SetToolTip(meta,null);hints.SetToolTip(subject,null);hints.SetToolTip(byline,null);
   meta.Text="";byline.Text="";return;
  }
  var i=x.i;var r=x.r;
  LayoutToolbar((int)Math.Round(detail.Width/Zoom(detail)),Zoom(detail));
  starBtn.Text=i.star==1?"★":"☆";
  starBtn.ForeColor=C(i.star==1?"925419":Teal);
  starBtn.AccessibleName=i.star==1?"取消收藏":"收藏";
  hints.SetToolTip(starBtn,starBtn.AccessibleName);
  focusBtn.Text=i.focus?"取消重点":"设为重点";
  focusBtn.BackColor=C(i.focus?"FFF0D6":"EDF4F2");
  focusBtn.ForeColor=C(i.focus?"854A0B":Teal);
  hints.SetToolTip(focusBtn,"重点与收藏独立。手动标记不改变原优先级或通知。");
  subject.Text=source||full?r.title:i.title;
  string due=Due(i);
  var info=new[]{StateLabel(i),due,i.priority,FocusReason(i),i.zone=="研究"&&!i.focus?"研究":""};
  meta.Text=String.Join("   ·   ",info.Where(t=>t!=""));
  meta.ForeColor=C(Attention(i)<2?DateInk(i):i.focus&&!i.Checked?"91500B":Teal);
  byline.Text=r.category+"   /   "+r.date+"  "+r.time+(r.latest?"":"   ·   旧版")+"   ·   r"+r.v+(source||full?"":"   ·   "+r.title);
  hints.SetToolTip(byline,byline.Text+"\n入库时间 "+r.at);
  hints.SetToolTip(subject,subject.Text);
  hints.SetToolTip(meta,meta.Text+(i.action_required&&due!="无期限"?"\n截止日期  "+i.due_date:""));
  todoBtn.Text=i.done?"恢复待办":i.action_required?"完成待办":"转为待办";
  todoBtn.BackColor=C(i.action_required?"126C5D":"E4F0EC");todoBtn.ForeColor=C(i.action_required?Paper:Teal);
  todoBtn.FlatAppearance.MouseOverBackColor=C(i.action_required?"105449":"C5E4DC");
  fullBtn.Text=source?"返回":full?"单条":"全文";
 }
}
