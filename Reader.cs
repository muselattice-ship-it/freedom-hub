using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// Shared visual language for the floating inbox, navigation and reading pane.
partial class HubApp {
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
  if(active)Surface(g,Rect(0,9,4,ReaderRowHeight-18,z),Px(2,z),C(Teal),Color.Transparent);
  TickBox(g,17,16,z,i.Checked);
  Dot(g,19,84,z,CategoryInk(x.r.category));
  using(var pen=new Pen(C(Rule)))g.DrawLine(pen,Px(17,z),e.Bounds.Height-1,e.Bounds.Width-Px(12,z),e.Bounds.Height-1);
  g.Restore(saved);
  // TextRenderer uses device coordinates, including for rows partially above the viewport.
  Func<int,int,int,int,Rectangle> cell=(l,t,b,h)=>{
   var rect=Rect(l,t,b,h,z);rect.Offset(0,e.Bounds.Top);return rect;
  };
  int badge=i.focus?64:32;
  using(var small=At(z,9.25f))using(var title=At(z,11.5f,!i.Checked))using(var copy=At(z,10)){
   Line(g,(i.star==1?"★  ":"")+i.title,title,cell(44,10,w-60,28),C(i.Checked?Muted:Ink),TextFormatFlags.Left);
   Line(g,i.summary,copy,cell(18,42,w-34,24),C(Muted),TextFormatFlags.Left);
   int timeWidth=i.action_required?(Due(i).Length>10?105:Due(i).Length>=8?74:60):(DayLabel(x.r).Length>5?76:48);
   int tagX=w-timeWidth-badge-22;
   string category=(!x.r.latest?"旧版 · ":"")+x.r.category;
   Line(g,category,small,cell(33,76,tagX-78,23),C(CategoryInk(x.r.category)),TextFormatFlags.Left);
   Line(g,StateLabel(i),small,cell(tagX-45,76,42,23),C(i.action_required?"285D94":i.Checked?Muted:Teal),TextFormatFlags.HorizontalCenter);
   DrawPriority(g,i,cell(tagX,77,badge,21),z);
   Line(g,When(x,false),small,cell(w-timeWidth-14,76,timeWidth,23),C(DateInk(i)),TextFormatFlags.Right);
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
   using(var f=At(z,10.5f,active))Line(g,title,f,Rect(38,0,w-81,36,z),ink,TextFormatFlags.Left);
   using(var n=At(z,10,active,"Segoe UI"))Line(g,number,n,Rect(w-43,0,31,36,z),active?ink:C(Muted),TextFormatFlags.Right);
  }
 }
 static readonly string[] NavIcons={"\uE715","\uE8BD","\uE73A","\uE73E","\uE8FD","\uE945","\uE7C1","\uE734"};
 static readonly int[] NavOrder={4,5,0,2,6,7,1,3};
 readonly string[] readerViews={"未读","全部消息","待办","已完成","所有条目","优先处理","重点","收藏"};
 Panel rail,categoryPanel,stream,detail,searchBox,readingBar;
 Label streamTitle,categoryTitle,searchHint,byline,divider,railRule;
 int dateRange;
 bool readingOnly;
 Button readingMode;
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
  list=Put(stream,new InboxList{check=ToggleBox,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(ReaderRowHeight,initial),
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
  var line=Put(readingBar,new Panel{BackColor=C(Rule)},0,61,657,1);line.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  meta=Text(detail,"",38,84,580,26,10.25f,Teal,true);
  subject=Put(detail,new Label{Font=Face(18,true),UseMnemonic=false,AutoEllipsis=true,ForeColor=C(Ink),BackColor=Color.White,TextAlign=ContentAlignment.MiddleLeft},38,118,580,43);
  byline=Text(detail,"",38,167,580,23,9.5f,Muted);
  brief=Put(detail,new Label{Font=Face(11.25f),UseMnemonic=false,AutoEllipsis=true,BackColor=C("EAF5F0"),ForeColor=C("14594D"),TextAlign=ContentAlignment.MiddleLeft,Visible=false},38,210,580,55);
  body=Put(detail,new RichTextBox{ReadOnly=true,DetectUrls=false,WordWrap=true,ScrollBars=RichTextBoxScrollBars.Vertical,Font=Face(12),
   BorderStyle=BorderStyle.None,ForeColor=C(Ink),BackColor=Color.White,MaxLength=int.MaxValue,AccessibleName="报告正文"},39,217,580,480);
  ApplyZoom();
 }
 void ChangeZoom(int delta){
  int next=delta==0?100:Math.Min(150,Math.Max(90,opt.readingPercent+delta));
  if(next==opt.readingPercent)return;
  opt.readingPercent=next;ApplyZoom();Save();
 }
 void ApplyZoom(){
  opt.readingPercent=Math.Max(90,Math.Min(150,opt.readingPercent));
  resetZoom.Text=opt.readingPercent+"%";
  body.ZoomFactor=opt.readingPercent/100f;
  smaller.Enabled=opt.readingPercent>90;larger.Enabled=opt.readingPercent<150;
 }
 void SetReadingOnly(bool value){
  readingOnly=value;
  LayoutReader();
  if(value)body.Focus();else list.Focus();
 }
 void LayoutReader(){
  if(reader==null||body==null||body.IsDisposed||reader.WindowState==FormWindowState.Minimized)return;
  float z=Zoom(reader);
  int w=(int)Math.Round(reader.ClientSize.Width/z),h=(int)Math.Round(reader.ClientSize.Height/z);
  bool wide=!readingOnly&&w>=1030&&h>=525;
  stream.Visible=!readingOnly;
  int nav=wide?192:0;
  int panel=Math.Min(386,Math.Max(310,(w-nav)*35/100));
  int page=readingOnly?w:w-nav-panel;
  rail.Visible=wide;
  if(wide){
   Place(rail,0,0,nav,h,z);
   Place(categoryPanel,0,432,nav,h-444,z);SizeCategories();
  }
  Place(stream,nav,0,panel,h,z);
  Place(streamTitle,18,13,panel-114,36,z);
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
  Place(detail,readingOnly?0:nav+panel,0,page,h,z);
  Place(readingBar,1,0,page-1,62,z);
  int right=page-17;
  Place(moreBtn,right-38,14,38,34,z);
  Place(todoBtn,right-137,14,93,34,z);
  Place(focusBtn,right-225,14,82,34,z);
  Place(starBtn,right-268,14,37,34,z);
  Place(fullBtn,right-330,14,56,34,z);
  // Narrow windows still expose the full set of views and actions through the menus.
  readingMode.Visible=page>=598||readingOnly;
  readingMode.Text=readingOnly?"恢复列表":"专注阅读";
  resetZoom.Visible=page>=508;
  smaller.Left=Px(14,z);larger.Left=Px(page>=508?109:55,z);
  if(selected!=null)starBtn.Visible=page>=450;
  if(page<450)fullBtn.Left=Px(right-287,z);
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
  int maxLines=shortView?2:3;
  subject.SetBounds(pad-1,meta.Bottom+Px(6,z),width,Math.Max(Px(38,z),Math.Min(maxLines*subject.Font.Height,titleHeight+Px(6,z))));
  byline.SetBounds(pad,subject.Bottom+Px(5,z),width,Px(24,z));
  int top=byline.Bottom+Px(shortView?12:21,z);
  brief.Visible=false;
  if(!String.IsNullOrWhiteSpace(summaryText)){
   var space=new Padding(Px(14,z),Px(10,z),Px(14,z),Px(10,z));
   brief.Padding=space;
   brief.Text=summaryText;
   int height=TextRenderer.MeasureText(summaryText,brief.Font,new Size(Math.Max(1,width-space.Horizontal),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+space.Vertical;
   int max=Math.Min(brief.Font.Height*4+space.Vertical,detail.ClientSize.Height-top-Px(147,z));
   if(max>=brief.Font.Height+space.Vertical){
    hints.SetToolTip(brief,summaryText);
    brief.SetBounds(pad,top,width,Math.Min(max,height));brief.Visible=true;top=brief.Bottom+Px(18,z);
   }
  }
  body.SetBounds(pad+1,top,width,Math.Max(Px(70,z),detail.ClientSize.Height-top-Px(20,z)));
 }
 void Shortcut(object sender,KeyEventArgs e){
  if(e.KeyCode==Keys.F11)SetReadingOnly(!readingOnly);
  else if(e.Control&&e.KeyCode==Keys.F){if(readingOnly)SetReadingOnly(false);search.Focus();search.SelectAll();}
  else if(e.Control&&e.KeyCode==Keys.Enter)ToggleTask(selected);
  else if(e.Control&&(e.KeyCode==Keys.Oemplus||e.KeyCode==Keys.Add))ChangeZoom(10);
  else if(e.Control&&(e.KeyCode==Keys.OemMinus||e.KeyCode==Keys.Subtract))ChangeZoom(-10);
  else if(e.Control&&(e.KeyCode==Keys.D0||e.KeyCode==Keys.NumPad0))ChangeZoom(0);
  else if(!search.Focused&&e.Modifiers==Keys.None&&(e.KeyCode==Keys.J||e.KeyCode==Keys.K)){
   int next=list.SelectedIndex+(e.KeyCode==Keys.J?1:-1);
   if(next>=0&&next<list.Items.Count){
    if(!readingOnly)list.Focus();
    list.previewing=true;
    try{list.SelectedIndex=next;}finally{list.previewing=false;}
   }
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
  starBtn.Visible=detail.Width>=Px(450,Zoom(detail));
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
