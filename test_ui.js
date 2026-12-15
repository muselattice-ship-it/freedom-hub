const fs=require('fs'), assert=require('assert'),vm=require('vm')
const code=fs.readFileSync(__dirname+'/ui.js','utf8')
const env={}
vm.runInNewContext(code.slice(code.indexOf('function filterRows'),code.indexOf('function render')),env)
const r=JSON.parse(fs.readFileSync(0,'utf8')).reports
const n=(filter='全部消息',history=false,cat='',q='')=>env.filterRows(r,history,cat,filter,q).length
assert.equal(n(),2)
assert.equal(n("所有条目"),3)
assert.equal(n('全部消息',true),3)
assert.equal(n('重点'),2)
assert.equal(n('待办'),1)
assert.equal(n('P1'),2)
assert.equal(n('P2'),1)
assert.equal(n('全部消息',false,'证券投资'),1)
assert.equal(n('全部消息',false,'','阅读器'),1)
const sample=[{k:"one",items:[{priority:"P2",seen:0,action_required:true},{priority:"P2",seen:0,done:true},{priority:"P2",seen:0}]}]
for(const f of ["未读","全部消息","待办","已完成"])assert.equal(env.filterRows(sample,false,"",f,"").length,1)
console.log("filter assertions passed")
