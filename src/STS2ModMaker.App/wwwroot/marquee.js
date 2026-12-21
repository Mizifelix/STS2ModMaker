'use strict';
window.marquee=(()=>{
 const bar=$('#multiActions'),box=$('#selectionBox'),history=[];
 const scopes='.pillars,.extraList,.tabs,.wgResults,#hallGrid,.wbShots';
 const lists='.pillarList,.extraList,.tabs,.wgResults,#ancientHall,.wbShots';
 const locked=()=>busy||live.uploading||taskDesk.committing||taskDesk.sending||workshopAI.running||!!document.querySelector('dialog[open]');
 // A catalog tile is a reference, never an extra project relic or a fake numeric index.
 const item=index=>index.startsWith('template:')?{kind:'template',id:index.slice(9)}:p.items[index];
 const key=row=>itemKey(item(row.dataset.index));
 const replaces=(i,t)=>i.kind==='relic'&&i.id.startsWith(t.id.slice(0,9))&&(i.id===t.id||i.zh.trim()===t.zh);
 function rememberName(item,before){
  const match=db.ancientTemplates.find(t=>t.id!==item.id&&replaces({...item,zh:before},t));
  if(match&&!p.hiddenAncientTemplates.includes(match.id))p.hiddenAncientTemplates.push(match.id)
 }
 function chosen(){
  const selected=p.items.filter(i=>batch.has(itemKey(i)));
  if(selected.length!==batch.size)for(const t of db.ancientTemplates){
   if(batch.has('template:'+t.id)&&!p.hiddenAncientTemplates.includes(t.id)&&!p.items.some(i=>replaces(i,t)))
    selected.push({kind:'template',id:t.id,zh:t.zh})
  }
  return selected
 }
 const rows=area=>Array.from(area.querySelectorAll('[data-index]:not([hidden])'));
 let owner,projectId,anchor,drag,frame,blockClick;
 function sync(items){
  // A project reload (including external writes) invalidates object references in the inverse edits.
  if(owner!==p||projectId!==p.id){
   history.length=0;anchor=blockClick=null;owner=p;projectId=p.id;
   if($('#undoDelete'))say('')
  }
  bar.hidden=!items.length;
  $('#multiCount').textContent='已选 '+items.length+' 项';
  $('#multiDelete').title='立即删除已选 ('+items.length+') · Delete / Backspace'
 }
 function select(keys){
  if(keys.size===batch.size&&[...keys].every(k=>batch.has(k)))return;
  batch.clear();for(const k of keys)batch.add(k);
  scopeMode=batch.size?'selected':'active';
  reflectBatch();workshopAI.sync()
 }
 function range(keys,list,a,b){
  const first=list.indexOf(a),last=list.indexOf(b);
  if(first<0||last<0)return;
  for(let i=Math.min(first,last);i<=Math.max(first,last);i++)keys.add(list[i])
 }

 // Keep only the detached rows and the linked fields we actually modified.
 // In particular, a 20-step history does not clone every image in every project snapshot.
 function unlink(removed){
  const missing=new Set(),changes=[];
  for(const i of removed){
   missing.add('@'+i.id);
   if(i.customPower)missing.add('@'+i.id+'Power')
  }
  function write(obj,field,next){
   changes.push({obj,field,before:obj[field],after:JSON.stringify(next)});
   obj[field]=next
  }
  function prune(obj,field){
   const next=obj[field].filter(v=>!missing.has(field==='effects'?v.ref:v));
   if(next.length!==obj[field].length)write(obj,field,next)
  }
  const pools={card:'ColorlessCardPool',relic:'SharedRelicPool',potion:'SharedPotionPool'};
  for(const i of p.items){
   if(pools[i.kind]&&missing.has(i.pool))write(i,'pool',pools[i.kind]);
   if(i.kind==='character'){prune(i,'startingDeck');prune(i,'startingRelics')}
   if(i.kind==='encounter')prune(i,'team');
   for(const move of i.moves)for(const f of ['buff','debuff'])if(missing.has(move[f]))write(move,f,'');
   prune(i,'effects');
   if(i.kind!=='event')continue;
   const choices=i.pages.flatMap(q=>q.choices);
   for(const rule of [i.spawn,...choices])
    for(const f of Object.values(ruleKeys).flat())if(missing.has(rule[f]))write(rule,f,'');
   for(const choice of choices)prune(choice,'effects')
  }
  return changes
 }
 function repaint(focus){
  const positions=[...main.querySelectorAll(lists)].map(el=>[el.scrollLeft,el.scrollTop]);
  const project=p,search=$('#overviewFilter')?.value,query=$('#gallerySearch')?.value,filter=$('#galleryFilter')?.value;
  dirty=true;buildResult=null;buildLog='';
  const index=p.items.indexOf(focus);
  if(kinds.includes(page)&&index<0)resetFocus(page);
  at=index<0?p.items.findIndex(i=>i.kind===page):index;
  resetSim();render(true);
  if(search){$('#overviewFilter').value=search;filterOverview(search)}
  if((query||filter)&&$('#galleryFilter')){
   const field=$('#galleryFilter');
   if([...field.options].some(o=>o.value===filter))field.value=filter;
   $('#gallerySearch').value=query;field.onchange()
  }
  main.querySelectorAll(lists).forEach((el,n)=>{
   if(positions[n]) [el.scrollLeft,el.scrollTop]=positions[n]
  });
  // Yield before serializing PNGs; the new list and the undo action are live immediately.
  setTimeout(()=>{if(project===p&&dirty)save(true).catch(report)},0)
 }
 function remove(items){
  if(!items.length)return;
  if(locked())return say('请等当前构建或写入完成。');
  const removed=new Set(items.filter(i=>i.kind!=='template')),entries=[];
  const hidden=db.ancientTemplates.filter(t=>!p.hiddenAncientTemplates.includes(t.id)&&
   items.some(i=>i.kind==='template'?i.id===t.id:replaces(i,t))).map(t=>t.id);
  const step={entries,hidden,count:items.length,selected:[...batch],mode:scopeMode,focus:current(),page,anchor};
  for(const i of items)batch.delete(itemKey(i));
  p.hiddenAncientTemplates.push(...hidden);
  if(removed.size)p.items=p.items.filter((i,n)=>{
   if(!removed.has(i))return true;
   entries.push({i,n});return false
  });
  if(!batch.size&&scopeMode==='selected')scopeMode='active';
  step.links=removed.size?unlink(removed):[];
  history.push(step);if(history.length>20)history.shift();
  repaint(step.focus);
  say('已删除 '+step.count+' 项 · ');
  const undo=document.createElement('button');
  undo.id='undoDelete';undo.textContent='撤销 (Ctrl+Z)';undo.onclick=restore;
  $('#toast').append(undo)
 }
 function restore(){
  const step=history.at(-1);
  if(!step||owner!==p||projectId!==p.id)return;
  if(locked())return say('请等当前构建或写入完成。');
  const ids=new Set(p.items.map(i=>i.id.toLowerCase()));
  if(step.entries.some(({i})=>ids.has(i.id.toLowerCase())))return say('有条目占用了原 ID，请先改名再撤销。',true);
  history.pop();
  const focus=page===step.page?step.focus:current();
  p.hiddenAncientTemplates=p.hiddenAncientTemplates.filter(id=>!step.hidden.includes(id));
  for(const {i,n} of step.entries)p.items.splice(n,0,i);
  let conflicts=0;
  for(const {obj,field,before,after} of step.links){
   if(JSON.stringify(obj[field])===after)obj[field]=before;
   else conflicts++
  }
  batch.clear();for(const k of step.selected)batch.add(k);
  anchor=step.anchor;scopeMode=step.mode;
  repaint(focus);
  say('已恢复 '+step.count+' 项'+(conflicts?' · 保留了 '+conflicts+' 处后续修改':''))
 }
 function restoreTemplates(ids){
  if(locked())return say('请等当前构建或写入完成。');
  p.hiddenAncientTemplates=p.hiddenAncientTemplates.filter(id=>!ids.includes(id));
  // A chapter restore already reverses pure template removals from that chapter.
  for(let n=history.length-1;n>=0;n--){
   const step=history[n];
   if(!step.entries.length&&step.hidden.every(id=>ids.includes(id)))history.splice(n,1)
  }
  repaint(current());
  say('已恢复本章内置项 · 同名工程遗物仍优先显示')
 }
 $('#multiDelete').onclick=()=>remove(chosen());
 $('#multiCodex').onclick=()=>taskDesk.batch();
 $('#multiAll').onclick=()=>updateBatch(rows(main).map(row=>item(row.dataset.index)),true);
 $('#multiClear').onclick=()=>select(new Set());

 // Segment/box intersection avoids gaps when a single pointer event crosses multiple rows.
 function crossed(ax,ay,bx,by,r){
  let lo=0,hi=1;
  function axis(a,b,min,max){
   if(a===b)return a>=min&&a<=max;
   const near=(min-a)/(b-a),far=(max-a)/(b-a);
   lo=Math.max(lo,Math.min(near,far));hi=Math.min(hi,Math.max(near,far));
   return lo<=hi
  }
  return axis(ax,bx,r.left,r.right)&&axis(ay,by,r.top,r.bottom)
 }
 const clamp=(v,min,max)=>Math.max(min,Math.min(max,v));
 function speed(point,min,max){
  const zone=Math.min(48,(max-min)/2);
  return clamp((zone-(max-point))/zone,0,1)-clamp((zone-(point-min))/zone,0,1)
 }
 function paint(d,time){
  const area=d.area.getBoundingClientRect(),first=d.lanes[0].el.getBoundingClientRect();
  const viewport=d.area.matches('.pillars')?{left:area.left,right:area.right,top:first.top,bottom:first.bottom}:first;
  const x=clamp(d.x,viewport.left,viewport.right),y=clamp(d.y,viewport.top,viewport.bottom);
  const step=clamp(time-d.last,0,32)*.95;
  d.last=time;
  const next=d.sweep?d.painted:new Set(d.add?d.original:[]);
  const hits=[];
  let scrolling=false;
  for(const lane of d.lanes){
   const {el}=lane,rect=el.getBoundingClientRect();
   const active=d.lanes.length===1||x>=rect.left&&x<=rect.right;
   if(active&&step){
    const startX=el.scrollLeft,startY=el.scrollTop;
    if(el.scrollHeight>el.clientHeight)el.scrollTop+=speed(d.y,rect.top,rect.bottom)*step;
    if(el.scrollWidth>el.clientWidth)el.scrollLeft+=speed(d.x,rect.left,rect.right)*step;
    scrolling=el.scrollLeft!==startX||el.scrollTop!==startY
   }
   // Keep the origin in content coordinates, even when it is now outside the viewport.
   const ax=lane.ax-el.scrollLeft,ay=lane.ay-el.scrollTop;
   const left=Math.min(ax,x),right=Math.max(ax,x),top=Math.min(ay,y),bottom=Math.max(ay,y);
   if(!d.sweep&&(active||lane===d.lanes[0])){
    const l=Math.max(viewport.left,left),t=Math.max(viewport.top,top);
    Object.assign(box.style,{left:l+'px',top:t+'px',width:Math.min(viewport.right,right)-l+'px',height:Math.min(viewport.bottom,bottom)-t+'px'});
    box.hidden=false
   }
   for(const row of lane.rows){
    const r=row.getBoundingClientRect();
    if(d.sweep){
     if(crossed(lane.prevX-el.scrollLeft,lane.prevY-el.scrollTop,x,y,r))
      d.on?next.add(key(row)):next.delete(key(row))
    }else if(r.left<=right&&r.right>=left&&r.top<=bottom&&r.bottom>=top){
     next.add(key(row));hits.push(key(row))
    }
   }
   lane.prevX=x+el.scrollLeft;lane.prevY=y+el.scrollTop
  }
  if(d.shift&&hits.length)range(next,d.order,anchor,d.y<d.oy||d.y===d.oy&&d.x<d.ox?hits[0]:hits.at(-1));
  select(next);
  return scrolling
 }
 function tick(time){
  frame=null;
  if(!drag.area.isConnected){finish(false);return}
  if(paint(drag,time))frame=requestAnimationFrame(tick)
 }
 function finish(commit){
  const d=drag;if(!d)return;
  drag=null;
  if(!d.started)return;
  cancelAnimationFrame(frame);frame=null;
  if(d.area.hasPointerCapture(d.id))d.area.releasePointerCapture(d.id);
  document.body.classList.remove('marqueeActive');box.hidden=true;
  if(!d.area.isConnected)return;
  if(!commit){select(d.original);return}
  paint(d,performance.now());box.hidden=true;
  if(!d.shift)anchor=d.first||d.order.find(k=>batch.has(k));
  blockClick=d.id
 }
 document.addEventListener('pointerdown',e=>{
  blockClick=null;
  if(e.button!==0||e.pointerType==='touch'||drag||!p)return;
  const area=e.target.closest(scopes);
  if(!area||locked())return;
  const row=e.target.closest('[data-index]'),sweep=!!e.target.closest('.pickBox');
  if(!sweep&&e.target.closest('input,textarea,select,label,summary,[contenteditable],button:not(.entryTab,.entryBody,.wgTile,.wbShot,[data-act^="openEntry:"])'))return;
  const all=rows(area);
  if(!all.length)return;
  const x=e.clientX,y=e.clientY,first=row&&key(row);
  if(e.target.matches(lists)){
   const r=e.target.getBoundingClientRect();
   if(x>=r.left+e.target.clientWidth||y>=r.top+e.target.clientHeight)return
  }
  const panels=area.matches('.pillars')?[...area.querySelectorAll('.pillarList')]:
    [area.matches('.wgResults')&&area.scrollHeight<=area.clientHeight?area.closest('.wgList'):area.closest(lists)];
  const lanes=panels.map(el=>({
   el,rows:all.filter(r=>el.contains(r)),ax:x+el.scrollLeft,ay:y+el.scrollTop,
   prevX:x+el.scrollLeft,prevY:y+el.scrollTop
  }));
  drag={area,lanes,id:e.pointerId,x,y,ox:x,oy:y,sweep,on:!batch.has(first),first,order:all.map(key),
   shift:e.shiftKey,add:e.ctrlKey||e.shiftKey,original:new Set(batch),painted:new Set(batch)}
 },true);
 document.addEventListener('dragstart',e=>{if(drag)e.preventDefault()});
 document.addEventListener('pointermove',e=>{
  const d=drag;
  if(!d||d.id!==e.pointerId)return;
  if(e.isTrusted&&!(e.buttons&1)){finish(false);return}
  d.x=e.clientX;d.y=e.clientY;
  if(!d.started&&Math.hypot(d.x-d.ox,d.y-d.oy)>6){
   d.started=true;
   document.activeElement.blur();
   if(e.isTrusted)d.area.setPointerCapture(d.id);
   document.body.classList.add('marqueeActive');
  }
  if(d.started&&frame==null){d.last=performance.now()-16;frame=requestAnimationFrame(tick)}
 });
 document.addEventListener('pointerup',e=>{
  if(drag?.id!==e.pointerId)return;
  drag.x=e.clientX;drag.y=e.clientY;finish(true)
 });
 document.addEventListener('pointercancel',e=>{if(drag?.id===e.pointerId)finish(false)});
 window.addEventListener('blur',()=>finish(false));
 document.addEventListener('click',e=>{
  if(blockClick!=null&&(e.pointerId===blockClick||e.detail>0)){
   blockClick=null;e.preventDefault();e.stopImmediatePropagation();return
  }
  if(e.detail&&e.target.matches('[data-pick],[data-column]'))e.target.blur();
  const row=e.target.closest('[data-index]');
  if(!row||e.target.closest('button.quickDelete'))return;
  if(e.shiftKey&&anchor&&!e.target.closest('button[data-hall-icon],button[data-hall-ask],button[data-hall-rename]')){
   const order=rows(row.closest(scopes)).map(key);
   if(order.includes(anchor)){
    e.preventDefault();e.stopImmediatePropagation();
    const selected=new Set(batch);
    range(selected,order,anchor,key(row));select(selected);
    queueMicrotask(reflectBatch);return
   }
  }
  anchor=key(row)
 },true);
 document.addEventListener('keydown',e=>{
  if(drag){if(e.key==='Escape')finish(false);return}
  if(!p||e.defaultPrevented||e.repeat||e.altKey||e.isComposing||document.querySelector('dialog[open],.composerWriting'))return;
  const typing=target=>target.isContentEditable||target.closest('input,textarea,select,[contenteditable]');
  if(typing(document.activeElement)||e.target!==document&&typing(e.target))return;
  if(e.ctrlKey&&!e.shiftKey&&e.key.toLowerCase()==='z'&&history.length){
   e.preventDefault();restore()
  }else if(!e.ctrlKey&&(e.key==='Delete'||e.key==='Backspace')&&batch.size){
   e.preventDefault();remove(chosen())
  }
 });
 return {sync,remove,item,chosen,restoreTemplates,rememberName}
})();
