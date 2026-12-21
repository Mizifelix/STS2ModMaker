'use strict';
// Offline event harness. Real layout and pointer dispatch also run in Smoke.Workbench.cs.
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path'),vm=require('node:vm');
const root=process.argv[2]||path.join(__dirname,'../src/STS2ModMaker.App/wwwroot');
const listeners={},frames=new Map(),timers=[],nodes=new Map(),writes=[];
let clock=0,seq=0,frameId=0,horizontal=false,tiles=[],sent=0,hold;
function on(name,fn,capture){
 const list=listeners[name]??=[];
 if(capture)list.unshift(fn);else list.push(fn)
}
function emit(name,target,params={}){
 const event={target,button:0,pointerId:1,preventDefault(){this.prevented=true},stopImmediatePropagation(){this.stop=true},...params};
 for(const handler of listeners[name]){handler(event);if(event.stop)break}
 return event
}
function tick(count=1){
 for(let n=0;n<count;n++){
  clock+=16;
  for(const [id,fn] of frames){frames.delete(id);fn(clock);break}
 }
}
function element(selector,parent){
 return {
  selector,parent,dataset:{},style:{},classList:{add(){},remove(){}},isConnected:true,
  matches(s){return s.split(',').includes(this.selector)},
  closest(s){return this.matches(s)?this:this.parent?.closest(s)},
  contains(node){return node.closest(this.selector)===this},
  append(node){nodes.set('#'+node.id,node)},
  hasPointerCapture(){return false},
  blur(){doc.activeElement=doc.body},
  querySelectorAll(s){
   if(s.startsWith('[data-index]'))return tiles.filter(t=>!t.hidden);
   if(s==='[data-pick]')return tiles.map(t=>t.pick);
   if(s==='.pillarList')return [lane];
   if(s.includes('.pillarList,'))return [lane];
   return []
  }
 }
}
for(const id of ['main','popup','toast','selectionBox','multiActions','multiCount','multiCodex','multiAll','multiClear','multiDelete'])
 nodes.set('#'+id,element('#'+id));
const $=s=>nodes.get(s)||null;
const doc={body:element('body'),querySelector:$,createElement:element,addEventListener:on};
doc.activeElement=doc.body;
const area=element('.pillars',$('#main')),lane=element('.pillarList',area);
const bounds=()=>({left:0,top:0,right:240,bottom:240});
area.getBoundingClientRect=lane.getBoundingClientRect=bounds;
function layout(items){
 lane.selector=horizontal?'.tabs':'.pillarList';
 lane.scrollLeft=lane.scrollTop=0;lane.clientWidth=lane.clientHeight=240;
 lane.scrollWidth=horizontal?items.length*60:240;lane.scrollHeight=horizontal?240:items.length*60;
 tiles=items.map((item,n)=>{
  const row=element('[data-index]',lane);
  row.dataset.index=String(n);row.pick=element('[data-pick]',element('.pickBox',row));
  row.pick.dataset.pick=String(n);
  row.getBoundingClientRect=()=>{
   const left=(horizontal?n*60:0)+8-lane.scrollLeft,top=(horizontal?0:n*60)+8-lane.scrollTop;
   return {left,top,right:left+(horizontal?48:215),bottom:top+(horizontal?215:48)}
  };
  return row
 })
}
const context=vm.createContext({
 document:doc,addEventListener:on,IntersectionObserver:class {},queueMicrotask,
 performance:{now:()=>clock},requestAnimationFrame:fn=>{frames.set(++frameId,fn);return frameId},cancelAnimationFrame:id=>frames.delete(id),
 setTimeout:(fn,ms)=>{if(!ms)timers.push(fn)},clearTimeout(){},
 workshopAI:{sync(){}},taskDesk:{batch(){sent++}},layout,
 confirm(){throw Error('Unexpected confirmation')},
 async mockApi(route,data){
  assert.equal(route,'save');assert.equal(data.quickEdit,true);assert.equal(data.revision,String(seq));
  writes.push(JSON.stringify(data.project));
  if(hold)await hold;
  return {ids:[data.project.id],revision:String(++seq)}
 }
});
context.window=context;
const run=source=>vm.runInContext(source,context);
for(const file of ['events.js','app.js','live.js','marquee.js'])
 vm.runInContext(fs.readFileSync(path.join(root,file),'utf8'),context,{filename:file});
run("render=()=>{layout(p.items);reflectBatch()};status=()=>{};api=mockApi;report=e=>{throw e};page='overview'");
function reset(n){
 const kinds=['card','relic','monster','encounter','event','potion','character'];
 const items=Array.from({length:n},(_,i)=>({
  kind:kinds[i%7],id:'Test'+i,zh:'测试'+i,png:'QUJD',customExtraMembers:'private int value;',moves:[],effects:[],pages:[],team:[],startingDeck:[],startingRelics:[],spawn:{}
 }));
 items[0].customPower={zh:'附属能力'};
 items[2].moves=[{buff:'@Test0Power'}];items[3].team=['@Test2'];
 items[4].spawn.requireRelic='@Test1';items[4].pages=[{choices:[{needCard:'@Test0',effects:[{op:'card',ref:'@Test0'}]}]}];
 items[5].pool='@Test6';items[6].startingDeck=['@Test0'];items[6].startingRelics=['@Test1'];
 context.fixture={id:'Synthetic',items,hiddenAncientTemplates:[]};
 run("p=fixture;db={ancientTemplates:[]};activeProject=p.id;ids=[p.id];live.bind(p.id,'"+seq+"');dirty=false;batch.clear();render()")
}
const pointer=(type,target,x,y,extras)=>emit('pointer'+type,target,{clientX:x,clientY:y,...extras});
const key=(key,ctrlKey=false)=>emit('keydown',doc.activeElement,{key,ctrlKey});
const size=()=>run('chosen().length'),snapshot=()=>run('JSON.stringify(p)');
const settle=async()=>{while(timers.length)timers.shift()();while(run('saveTail'))await run('saveTail')};

async function test(){
 reset(12);
 const pristine=snapshot();
 pointer('down',tiles[0],14,18);pointer('move',tiles[0],20,18);pointer('up',tiles[0],20,18);
 assert.equal(size(),0,'6px movement must leave click intact');
 pointer('down',lane,2,5);pointer('move',lane,90,105);tick();
 assert.equal(size(),2);assert.equal($('#selectionBox').hidden,false);assert.equal(tiles[1].pick.checked,true);
 pointer('up',lane,90,105);assert.equal($('#selectionBox').hidden,true);assert.equal(frames.size,0);
 assert(emit('click',tiles[0]).prevented,'drag suppresses the trailing click');
 pointer('down',lane,2,127,{ctrlKey:true});pointer('move',lane,90,157);pointer('up',lane,90,157);
 assert.equal(size(),3,'Ctrl adds a rectangle');
 emit('click',tiles[1]);emit('click',tiles[4],{shiftKey:true});
 assert.equal(size(),5,'Shift extends from the anchor');
 assert.equal($('#multiCount').textContent,'已选 5 项');
 $('#multiCodex').onclick();assert.equal(sent,1);
 $('#multiClear').onclick();assert.equal(size(),0);
 tiles[2].hidden=true;$('#multiAll').onclick();assert.equal(size(),11);tiles[2].hidden=false;
 $('#multiClear').onclick();
 pointer('down',tiles[0].pick,14,16);pointer('move',lane,14,168);tick();pointer('up',lane,14,168);
 assert.equal(size(),3,'sweep selects intervening rows');
 pointer('down',tiles[0].pick,14,16);pointer('move',lane,14,168);pointer('up',lane,14,168);
 assert.equal(size(),0,'sweep deselects');
 pointer('down',lane,2,4);pointer('move',lane,80,238);tick(15);pointer('up',lane,80,238);
 assert(lane.scrollTop>150);assert(size()>=7);assert(tiles[0].pick.checked,'scroll keeps earlier rows');
 horizontal=true;reset(12);
 pointer('down',tiles[0].pick,14,18);pointer('move',lane,238,18);tick(15);pointer('up',lane,238,18);
 assert(lane.scrollLeft>150);assert(size()>=7,'sweep follows horizontal scroll');
 horizontal=false;reset(12);
 run('updateBatch(p.items.slice(0,3),true)');
 for(const tag of ['input','select','textarea','[contenteditable]']){
  doc.activeElement=element(tag);assert(!key('Delete').prevented);assert(!key('Backspace').prevented)
 }
 doc.activeElement=doc.body;
 assert(key('Delete').prevented);assert.equal(tiles.length,9);assert.equal(size(),0);
 assert.equal($('#toast').textContent,'已删除 3 项 · ');
 assert.equal(run('p.items[1].pages[0].choices[0].effects.length'),0);
 assert.equal(run('p.items[3].startingRelics.length'),0);
 await settle();assert.equal(writes.at(-1),snapshot());
 doc.activeElement=element('textarea');assert(!key('z',true).prevented);doc.activeElement=doc.body;
 assert(key('z',true).prevented);assert.equal(snapshot(),pristine);assert.equal(size(),3);
 await settle();assert.equal(writes.at(-1),pristine);
 const del=element('button',tiles[0]);del.dataset.act='deleteEntry:0';
 emit('click',del);assert.equal(tiles.length,11);assert.equal(run('p.items[1].moves[0].buff'),'');
 $('#undoDelete').onclick();assert.equal(snapshot(),pristine);
 $('#multiDelete').onclick();assert.equal(tiles.length,9);key('z',true);assert.equal(snapshot(),pristine);
 await settle();
 // Hold the write open, then undo before it returns. The second write must use the new revision.
 let release;hold=new Promise(resolve=>{release=resolve});
 key('Backspace');timers.shift()();assert.equal(tiles.length,9);
 key('z',true);timers.shift()();assert.equal(snapshot(),pristine);
 hold=null;release();await settle();assert.equal(writes.at(-1),pristine);
 reset(25);for(let i=0;i<21;i++)run('removeEntry(0)');
 for(let i=0;i<21;i++)key('z',true);
 assert.equal(tiles.length,24,'undo history is capped at 20');
 await settle();
 run('removeEntry(0)');reset(11);assert(!key('z',true).prevented,'no undo across projects');
 run(`db.ancientTemplates=[
   {id:'Ancient3_OldBell',zh:'风铃'},{id:'Ancient1_OtherBell',zh:'风铃'},{id:'Ancient3_Gear',zh:'齿轮'}
  ];p.items[1].zh='风铃';p.items[1].id='Ancient3_WindChime';render()`);
 const custom=snapshot();
 // The visible template has a stable non-numeric reference, never an index in project.items.
 tiles[0].dataset.index=tiles[0].pick.dataset.pick='template:Ancient3_Gear';
 pointer('down',lane,2,5);pointer('move',lane,80,107);pointer('up',lane,80,107);
 assert.equal(size(),2);assert(tiles[0].pick.checked&&tiles[1].pick.checked);
 assert.equal(run("chosen().map(itemKey).join()"),'relic:Ancient3_WindChime,template:Ancient3_Gear');
 assert(key('Delete').prevented);assert.equal(tiles.length,10);
 assert.equal(run("p.hiddenAncientTemplates.join()"),'Ancient3_OldBell,Ancient3_Gear');
 await settle();assert.equal(writes.at(-1),snapshot());
 assert(key('z',true).prevented);assert.equal(snapshot(),custom);assert.equal(size(),2);
 await settle();assert.equal(writes.at(-1),custom);
 run("marquee.remove([marquee.item('template:Ancient3_Gear')])");
 assert.equal(tiles.length,11);assert.equal(run("p.hiddenAncientTemplates.join()"),'Ancient3_Gear');
 run("marquee.restoreTemplates(['Ancient3_Gear'])");
 assert.equal(snapshot(),custom);assert(!key('z',true).prevented);
 await settle();assert.equal(writes.at(-1),custom);
 console.log('PASS ancient templates: mixed rectangle, AI selection, chapter-local suppression, save, undo and restore');
 console.log('PASS marquee: threshold, Ctrl/Shift, sweep +/- and two-axis edge scroll');
 console.log('PASS delete: single, batch, Delete/Backspace, text focus, linked data, toast and Ctrl+Z, serialized saves, 20-step limit')
}
test().catch(e=>{console.error(e);process.exitCode=1});
