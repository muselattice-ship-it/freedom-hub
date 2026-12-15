'use strict'
const $=id=>document.getElementById(id)
let state,key='',current,source=false,last='',stopped=false,version=0
async function api(route,body={}){
 const res=await fetch(route,{method:'POST',headers:{'X-Hub':'1'},body:body instanceof File?body:JSON.stringify(body)})
 const data=await res.json()
 if(!res.ok)throw Error(data.error||'请求失败')
 return data
}
window.onunhandledrejection=e=>{$('message').textContent=e.reason.message}
function filterRows(reports,history,cat,filter,q){
 const keys=new Set(),rows=[]
 for(const r of reports){
  if(!history&&keys.has(r.k))continue
  keys.add(r.k)
  if(cat&&r.category!==cat)continue
  for(const i of r.items){
   if(![r.title,i.title,i.summary].join(' ').toLowerCase().includes(q.toLowerCase()))continue
   const task=i.action_required||i.done
   if(!({'所有条目':true,'全部消息':!task,'未读':!task&&!i.seen,'已完成':i.done,'收藏':i.star,'待办':i.action_required,'重点':i.zone==='重点','研究':i.zone==='研究'}[filter]??(filter===i.priority)))continue
   rows.push({r,i,key:JSON.stringify([r.k,r.v,i.id])})
  }
 }
 return rows.sort((a,b)=>a.i.priority.localeCompare(b.i.priority)||b.r.date.localeCompare(a.r.date))
}
function render(){
 if(!state)return
 const rows=filterRows(state.reports,$('history').checked,$('cat').value,$('filter').value,$('q').value)
 const all=filterRows(state.reports,false,'','所有条目','')
 $('counts').textContent=new Set(all.map(x=>x.r.k)).size+' 份报告  ·  '+all.filter(x=>!x.i.action_required&&!x.i.done).length+' 条消息  ·  '+all.filter(x=>x.i.action_required).length+' 项待办'
 $('list').replaceChildren()
 current=rows.find(x=>x.key===key)||rows[0]
 key=current?.key||''
 for(const x of rows){
  const {r,i}=x,b=document.createElement('button')
  b.className=x===current?'row active':'row'
  const parts=[['span',[i.priority,r.category,r.date,'v'+r.v,i.zone,i.action_required?'待办':i.done?'已完成':''].filter(Boolean).join('  ·  ')],['b',(i.action_required||i.done||i.seen?'':'● ')+(i.star?'★ ':'')+i.title],['p',i.summary]]
  for(const [tag,text] of parts){const n=document.createElement(tag);n.textContent=text;b.append(n)}
  b.onclick=()=>{key=x.key;source=false;render()}
  $('list').append(b)
 }
 $('actions').hidden=!current
 if(!current){
  $('list').textContent='　暂无匹配报告'
  $('meta').textContent='';$('title').textContent='等待报告'
  $('raw').textContent='可导入 Markdown，或将文件拖入窗口。';return
 }
 show()
}
async function show(){
 const x=current,{r,i}=x
 $('meta').textContent=r.category+'  /  '+r.date+' '+r.time+'  /  v'+r.v+'  /  入库 '+r.at
 $('title').textContent=r.title
 $('star').textContent=i.star?'★ 已收藏':'☆ 收藏'
 $('seen').hidden=!!(i.action_required||i.done)
 $('seen').textContent=i.seen?'标为未读':'标为已读'
 $('source').textContent=source?'查看正文':'查看完整文件'
 $('raw').textContent='读取中…'
 const {raw}=await api('raw',{k:r.k,v:r.v})
 if(x===current){$('raw').textContent=source?raw:raw.slice(raw.indexOf('\n---\n',4)+5).trim();$('detail').scrollTop=0}
}
async function refresh(){
 if(stopped)return
 const n=++version
 let s
 try{s=await api('state')}catch(e){$('status').textContent='接收端已断开，请重新启动';return}
 if(n!==version||stopped)return
 $('status').textContent=s.status+'   ·   每 2 秒检查一次目录'
 const signature=JSON.stringify([s.reports,s.errors])
 if(signature===last)return
 last=signature;state=s
 $('mode').textContent=s.demo?'演示模式 · 模拟数据':'Freedom Hub  /  本地收件箱'
 $('samples').hidden=!s.demo
 $('path').textContent='监听目录  '+s.inbox
 $('errors').textContent=s.errors.join('\n')
 const cat=$('cat'),old=cat.value
 cat.replaceChildren(new Option('全部分类',''))
 for(const c of new Set(s.reports.map(r=>r.category)))cat.add(new Option(c,c))
 cat.value=old;if(cat.selectedIndex<0)cat.selectedIndex=0
 render()
}
for(const name of ['seen','star'])$(name).onclick=async()=>{await api('flag',{k:current.r.k,id:current.i.id,name});refresh()}
$('source').onclick=()=>{source=!source;show()}
for(const name of ['q','filter','cat','history'])$(name).oninput=render
$('samples').onclick=async()=>{$('message').textContent=(await api('samples')).result;refresh()}
$('pick').onclick=()=>$('files').click()
async function upload(files){
 const results=[]
 for(const file of files){
  const msg=!/\.md$/i.test(file.name)?'仅支持 .md':file.size>2097152?'超过 2 MiB':(await api('import',file)).result
  results.push(file.name+' · '+msg)
 }
 $('message').textContent=results.join('\n');$('files').value='';refresh()
}
$('files').onchange=e=>upload([...e.target.files])
window.ondragover=e=>e.preventDefault()
window.ondrop=e=>{e.preventDefault();upload([...e.dataTransfer.files])}
$('stop').onclick=async()=>{await api('stop');stopped=true;document.body.textContent='接收端已退出，可以关闭此页。'}
refresh();setInterval(refresh,2500)
