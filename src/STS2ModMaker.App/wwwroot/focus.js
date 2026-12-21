'use strict';
const sections={
 card:['基础与文案','效果与变量','触发前后与能力','插画与关联'],
 relic:['基础与文案','触发时机与效果','插画与关联'],
 potion:['基础与效果','触发条件','插画与关联'],
 event:['出现条件','分支路线','插画与关联'],
 character:['基础档案','外观与动画','初始牌组与遗物','专属池与脉络']
};
const triggers={BeforeCombatStart:'战斗开始',AfterPlayerTurnStart:'回合开始',AfterCardPlayed:'打出卡牌',AfterDamageReceived:'受到伤害',AfterCombatEnd:'战斗结束',AfterObtained:'获得时',AfterRoomEntered:'进入房间',Custom:'自定义触发'};
let partAt=0,screenAt=0,stepAt=0,slot='idle',focusId='',triggerView='';
function resetFocus(kind){
 triggerView='';partAt=kind==='event'?1:0;screenAt=stepAt=0;slot='idle';focusId=''
}
function mini(group,key,text,on=false){
 return `<button type="button" class="mini" data-${group}="${H(key)}" aria-pressed="${on}">${H(text)}</button>`
}
function sectionBar(){
 const list=sections[page];
 return list?`<div class="sectionBar">${list.map((v,n)=>mini('part',n,v,n===partAt)).join('')}</div>`:''
}
function showArt(){
 if(!sections[page])return;
 partAt=page==='character'?1:sections[page].length-1;
 if(page==='character')slot='portrait';
 render()
}
function loadoutGrid(i){
 return [['startingDeck','card','初始牌组'],['startingRelics','relic','初始遗物']].map(([key,kind,title])=>{
  const entries=[...new Set(i[key])].map(v=>{
   const index=i[key].indexOf(v),num=i[key].filter(s=>s===v).length;
   const obj=v.startsWith('@')?p.items.find(x=>x.id===v.slice(1)):group(kind).find(x=>x.name===v);
   return `<div class="countPick">${obj?thumbnail({...obj,kind}):icon(kind)}
   ${btn('pick:'+path(key+'.'+index)+':'+kind,workshopName(v,kind),'','grow thin ghost')}
   ${btn('minus:'+path(key)+':'+index,'−','','thin ghost','减少一项')}<b>${num}</b>
   ${kind==='card'?btn('startCopy:'+key+':'+index,'＋','','thin ghost','增加一张'):''}</div>`
  });
  return block(title+' · '+i[key].length,`<div class="countGrid">${entries.join('')||'<small>还没有内容</small>'}</div>`,btn('startAdd:'+key+':'+kind,'添加'+labels[kind],'plus','thin outline'))
 }).join('')
}
function heroPools(i){
 return ['card','relic','potion','event'].map(k=>{
  const entries=p.items.filter(x=>x.kind===k&&(k==='event'?edgesOf(i.id).some(e=>e.from===x.id):x.pool==='@'+i.id));
  return block((k==='event'?'关联':'专属')+labels[k]+' · '+entries.length,
    '<div class="nodeChips">'+(entries.map(x=>nodeLink(x.id,'',true)).join('')||'<small>暂无内容</small>')+'</div>',
    mini('exclusive',k,'＋ 新建'+labels[k]))
 }).join('')
}
function focusForm(i){
 if(!sections[page])return outcomeEditor(i);
 if(page==='character'){
  if(partAt===1)return motionForm(i);
  if(partAt===2)return loadoutGrid(i);
  if(partAt===3)return heroPools(i);
  return outcomeEditor(i)
 }
 if(partAt===sections[page].length-1)return quickArt(i)+relatedPanel(i.id);
 if(page==='event')return eventFlow(i);
 const stack=()=>block('效果积木',effects(path('effects'),page!=='relic'?combat:['BeforeCombatStart','AfterPlayerTurnStart','AfterCardPlayed','AfterDamageReceived'].includes(i.hook)?[...combat,'gold','loseGold']:[...social,'code']))+compactVars(i);
 if(partAt===0)return outcomeEditor(i)+(page==='potion'?stack():'');
 if(page==='card'&&partAt===1)return stack();
 const attached=()=>i.customPower?block('附属状态 · '+H(i.customPower.zh),fields(fi('customPower.zh','名称')+fi('customPower.amount','层数','num')+fi('customPower.desc','效果描述','area','wide')),btn('detachPower','移除','','thin ghost del')):block('附属能力','<small>可添加一项持续生效的状态，向助手描述具体触发方式。</small>',btn('attachPower','添加状态','plus','thin outline'));
 if(page==='relic'){
  const timing=block('触发时机',`<div class="hookGrid">${Object.entries(triggers).map(([key,title])=>mini('timing',key,title,key===(triggerView||i.hook))).join('')}</div>`);
  if(triggerView&&triggerView!==i.hook){
   const note=triggerView==='Custom'?'请在下方说明触发条件，由助手编写专属时机与效果。':'此时机不在战斗中，不能保留原有的战斗积木。请让助手改写，或先回到当前时机调整效果。';
   return timing+block(triggers[triggerView]+' · 待调整','<p class="phaseText">'+note+'</p><p class="hint mt">尚未变更，当前为「'+H(triggers[i.hook])+'」。</p>',mini('rewrite',triggerView,'交给助手调整'))
  }
  if(i.hook==='Custom')return timing+block('自定义触发','<small>在下方描述触发时机与效果，由助手编写判定。</small>',btn('guide','说明需求','spark','thin'));
  return timing+conditionSummary(i)+stack()+(i.customPower?attached():'')
 }
 const head=`<div class="screenBar">${['触发前','触发后',...(page==='card'?['附属能力']:[])].map((t,n)=>mini('phase',n,t,n===stepAt)).join('')}</div>`;
 if(stepAt===2)return head+attached();
 const before=stepAt===0,summary=before?i.preConditionSummary:i.postConditionSummary;
 const desc=summary||(before?i.preConditionExpr||i.preCode?'已配置特殊触发条件':'满足基本使用条件即可生效':i.postCode?'结算后有额外联动':'主效果结束后，不再追加效果');
 return head+block(before?'发动条件与准备':'结算与连锁',`<div class="phaseText">${H(desc)}</div><p class="hint mt">直接告诉下方助手想要的条件与结果，即可调整判定。</p>`,btn('guide','调整判定','spark','thin outline'))
}

function focusMap(){
 const {nodes,edges}=graph,all=[...nodes.values()];
 const filters=[['全部','全部脉络'],['角色脉络','按角色看'],['事件脉络','按事件看'],['牌物','按卡牌与遗物看'],['机制联动','按触发机制看'],['独立条目','独立条目']];
 const list=all.filter(i=>({
  '全部':true,'角色脉络':i.kind==='character','事件脉络':i.kind==='event','牌物':['card','relic'].includes(i.kind),
  '机制联动':i.kind==='power'||i.kind==='relic'||i.customPower||i.preCode||i.postCode||edgesOf(i.id).some(e=>e.lane==='机制联动'),
  '独立条目':!edgesOf(i.id).length
 })[relationFilter]);
 const selected=list.find(i=>i.id===focusId)||list[0];focusId=selected?.id||'';
 function column(left){
  const roles=new Map();
  for(const e of edgesOf(focusId)){
   const reverse=['出现需要','出现排除','选项需要','选项排除'].includes(e.role);
   if((reverse?e.from===focusId:e.to===focusId)!==left)continue;
   const id=e.from===focusId?e.to:e.from;
   if(!roles.has(id))roles.set(id,[]);
   roles.get(id).push(e.role)
  }
  return `<div class="flowCol"><h3>${left?'来自与条件':'奖励与联动'}<span>${roles.size}</span></h3>${[...roles].map(([id,roles])=>nodeLink(id,roles.join(' · '),true)).join('')||'<div class="voidLink">'+(left?'没有依赖':'没有后续联动')+'</div>'}</div>`
 }
 const rail=list.map(i=>`<button class="railItem" data-center="${H(i.id)}" aria-pressed="${i===selected}">${icon(i.kind==='power'?'spark':i.kind)}<b>${H(i.zh||'未命名')}</b><small>${edgesOf(i.id).length}</small></button>`).join('');
 const name=selected?labels[selected.kind]||'状态':'';
 const hub=selected?`<div class="mapRow focusPath">${column(true)}<div class="hub"><div class="hubBadge">${name} · 当前焦点</div>${nodeLink(focusId,'',true)}
  <div class="row wrap">${selected.kind==='power'?'':badges(stats(selected))}</div>
  <p>${H(selected.spawn?.summary||selected.preConditionSummary||selected.postConditionSummary||selected.kind==='relic'&&triggers[selected.hook]||'')}</p>
  <small>点击成果前往编辑</small></div>${column(false)}</div>`:'<div class="empty">此分类下还没有成果</div>';
 main.innerHTML=`<section class="relationBoard focused"><div class="overviewBar row">${viewModes()}<b class="modName">${H(p.name)}</b><small>${nodes.size} 项成果 · ${edges.length} 条联系</small></div>
 <div class="row wrap focusFilters">${filters.map(([id,label])=>btn('lane:'+id,label,'','thin chip '+(id===relationFilter?'on':''))).join('')}</div>
 <div class="focusBody"><div class="rail"><input id="focusQuery" placeholder="查找成果" aria-label="查找成果"><div class="scroll">${rail}</div></div>
 <div class="relationLane scroll">${hub}</div></div></section>`;
 $('#focusQuery').oninput=e=>document.querySelectorAll('.railItem').forEach(button=>button.hidden=!button.textContent.includes(e.target.value));
 mountThumbs()
}

document.addEventListener('click',e=>{
 const x=e.target.closest('button')?.dataset;
 if(!x){
  const line=e.target.closest('.focusFlow .routeLine');if(line)line.nextElementSibling.open=!line.nextElementSibling.open;
  return
 }
 if(x.center){const search=$('#focusQuery').value;focusId=x.center;focusMap();$('#focusQuery').value=search;$('#focusQuery').dispatchEvent(new Event('input'));$('.railItem[aria-pressed=true]')?.scrollIntoView({block:'nearest'});return}
 if(x.exclusive){
  const item=blank(x.exclusive);
  if(x.exclusive==='event')item.spawn.requireCharacter='@'+current().id;
  else item.pool='@'+current().id;
  return append(item)
 }
 if(x.rewrite){
  askForRule().value='将这件遗物改为「'+triggers[x.rewrite]+'」，重新安排适用的前后条件与效果：';return
 }
 if(x.timing){
  triggerView='';
  const i=current();
  if(x.timing==='Custom'&&i.hook!=='Custom'){triggerView=x.timing;return render()}
  if(['AfterCombatEnd','AfterObtained','AfterRoomEntered'].includes(x.timing)&&i.effects.some(v=>!social.includes(v.op)&&v.op!=='code')){
   triggerView=x.timing;return render()
  }
  set(path('hook'),x.timing);render();return
 }
 if(x.part!==undefined){triggerView='';partAt=Number(x.part);stepAt=0;render();return}
 if(x.phase!==undefined){stepAt=Number(x.phase);render();return}
 if(x.screen!==undefined){screenAt=Number(x.screen);render();return}
});

const actionNames={idle:'待机',attack:'攻击',hit:'受击',cast:'施法',low:'残血',dead:'倒地'};
const partNames={portrait:'选人立绘',avatar:'选人头像',camp:'营地篝火',energy:'能量球'};
const slots={...actionNames,...partNames,spine:'骨骼文件'};
const drivers={frames:'图片帧动画与呼吸',template:'复用原版角色骨骼',spine:'导入骨骼文件'};
const motionKey=i=>({projectId:p.id,hero:i.id});
const folderReady=new WeakMap();
let writes=Promise.resolve(),dragFrame=-1;
function ensureMotion(i){
 i.motion??={mode:'frames',frames:{},images:{},spine:{},fps:{},breath:3,speed:1,scale:1,x:0,y:0,anchorX:.5,anchorY:1,flip:false};
 const id=p.id+':'+i.id;
 if(folderReady.get(i)!==id){
  folderReady.set(i,id);
  const data={...motionKey(i),motion:i.motion};
  writes=writes.then(()=>api('motionInit',data)).catch(error=>{folderReady.delete(i);report(error)})
 }
 return i.motion
}
function persistSlot(i,key){
 const data={...motionKey(i),motion:structuredClone(i.motion),slot:key};
 writes=writes.then(()=>api('motionSave',data)).catch(report);
 dirty=true;status()
}
function motionForm(i){
 const m=ensureMotion(i);
 if(m.mode!=='frames'&&slot in actionNames)slot=m.mode==='spine'?'spine':'portrait';
 const anim=slot in actionNames,rig=slot==='spine';
 const images=anim?m.frames[slot]||[]:rig?[]:m.images[slot]?[m.images[slot]]:[];
 const preview=images.map((s,n)=>`<div class="film" draggable="${anim}" data-frame="${n}"><img draggable="false" alt="第 ${n+1} 帧" src="data:image/png;base64,${H(s)}"><span>${n+1}</span><button data-cut="${n}" aria-label="移除第 ${n+1} 帧">×</button></div>`).join('');
 function slide(key,label,min,max,step=1,unit=''){
  const v=key==='fps'?m.fps[slot]??10:m[key];
  return `<label class="slider"><span>${label}</span><input type="range" data-tune="${key}" min="${min}" max="${max}" step="${step}" value="${v}"><output data-unit="${unit}">${v+unit}</output></label>`
 }
 const tuning=anim?`<div class="tuners">${slide('fps','播放帧率',1,60,1,' 帧')+slide('breath','呼吸幅度',0,20,.5,'%')+slide('scale','角色缩放',.1,4,.05,' 倍')+slide('speed','呼吸速度',0,5,.1)+slide('x','水平位置',-300,300)+slide('y','垂直位置',-300,300)}</div>
 <div class="row between anchor"><details><summary>调整锚点</summary>${slide('anchorX','水平锚点',0,1,.01)+slide('anchorY','垂直锚点',0,1,.01)}</details>
 <label class="row"><input data-tune="flip" type="checkbox" ${m.flip?'checked':''}> 左右翻转</label></div>`:'';
 const assetBox=`<div id="artwork" data-motion-drop>
 <input type="file" hidden id="frameInput" accept="${rig?'.png,.atlas,.skel,.res,.tres,.spatlas,.spskel':'image/png'}" ${anim||rig?'multiple':''}>
 ${rig?'':'<button type="button" class="thin" data-framedesk>图库 · 粘贴到'+slots[slot]+'</button>'}
 <button class="dropPng" data-framepick>${icon('image')}${rig?'选择或拖入骨骼资源包':anim?'拖入多张图片，或点此选帧':'拖入或选择'+slots[slot]}<small>${anim?'拖动排序 · '+images.length+' 帧':rig?'支持多文件':'透明底图片'}</small></button>
 ${anim?'<div class="row wrap mt"><label>帧数 <input id="poseCount" type="number" min="3" max="24" value="9" style="width:72px"></label><button type="button" data-compose class="thin primary">生成'+actionNames[slot]+'帧</button><small>从立绘或已有帧生成 · 3–24 帧</small></div>':rig?'':'<button type="button" class="thin" data-drawpart>助手生成'+partNames[slot]+'</button>'}
 ${preview?'<div class="filmstrip">'+preview+'</div>':''}
 ${rig?'<p class="hint">导入与模板动作同名、依赖完整的骨骼资源。优先提供已导入的骨骼数据，游戏不支持原始加载时保留原版动作。舞台仅预览图片。</p>'+Object.keys(m.spine).map(s=>'<button class="thin" data-remove-rig="'+H(s)+'">'+H(s)+' ×</button>').join(''):''}</div>`;
 return `<div class="motionBox">
 <div class="row between motionCommands">${mini('folder','open','打开角色素材文件夹')+mini('folder','read','从文件夹同步素材')}</div>
 <div class="driver">${Object.entries(drivers).map(([key,t])=>mini('drive',key,t,key===m.mode)).join('')}</div>
 <div class="slotKeys">${Object.entries(slots).filter(([key])=>key==='spine'?m.mode==='spine':m.mode==='frames'||key in partNames).map(([key,t])=>mini('slot',key,t,key===slot)).join('')}</div>
 ${m.mode!=='frames'?sel('templateCharacter','原版动作模板',db.templates):''}
 ${assetBox}${tuning}</div>`
}
function playStage(i,el){
 const m=i.motion,key=slot,anim=key in actionNames;
 const frames=anim?m.frames[key]||[]:m.images[key]?[m.images[key]]:[];
 const show=frames.length?frames:m.images.portrait?[m.images.portrait]:i.png?[i.png]:[];
 $('#switch').innerHTML=`<span class="liveCount">${H(slots[key])} · ${frames.length?anim?frames.length+' 帧':'静态预览':'立绘参考'}</span>`;
 const demos={...(m.mode==='frames'?actionNames:{}),camp:'营地',portrait:'选人'};
 el.innerHTML=`<div class="playShell" data-motion-drop>
 <div class="playWorld"><div class="sky"></div><div class="plinth"></div>
 <div class="spriteTitle"><b>${H(i.zh)}</b><small>${H(i.title)}</small></div>
 <canvas id="motionPlayer" width="720" height="450" aria-label="动作预览"></canvas>
 <div class="stageInfo"><button data-play class="thin">暂停</button><small id="frameInfo"></small></div></div>
 <div class="screenBar demos">${Object.entries(demos).map(([k,t])=>mini('slot',k,t,key===k)).join('')}</div></div>`;
 const canvas=$('#motionPlayer'),c=canvas.getContext('2d'),info=$('#frameInfo'),pause=$('[data-play]');
 const imgs=show.map(data=>{const img=new Image();img.src='data:image/png;base64,'+data;return img});
 if(imgs.length&&(!frames.length||key==='portrait'))
  autoFit.raster(i,'character').ready.then(url=>{if(canvas.isConnected)imgs[0].src=url}).catch(report);
 if(!imgs.length&&i.art){
  const holder=document.createElement('div');holder.hidden=true;canvas.after(holder);
  loadArt(i.art,holder).then(()=>{const image=holder.querySelector('canvas,img');if(image)imgs.push(image)})
 }
 let paused=false,t=0,last=performance.now(),tick=-1;
 pause.onclick=()=>{paused=!paused;pause.textContent=paused?'播放':'暂停'};
 function paint(now){
  if(!canvas.isConnected)return;
  requestAnimationFrame(paint);
  if(now-last<15||paused){if(paused)last=now;return}
  t+=(now-last)/1000;last=now;
  const rate=m.fps[key]??10,idx=imgs.length?Math.floor(t*rate)%imgs.length:0,img=imgs[idx];
  if(!img||img.complete===false||!img.width)return;
  c.clearRect(0,0,720,450);
  c.save();
  const active=anim&&frames.length,pulse=active&&(key==='idle'||key==='low')?Math.sin(t*3*m.speed)*m.breath/100:0;
  const height=active?347*m.scale:Math.min(335,525*img.height/img.width),w=height*img.width/img.height;
  c.translate(360+(active?m.x*347/260:0),404+(active?m.y*347/260:0));
  c.scale(active&&m.flip?-1:1,1+pulse);
  c.drawImage(img,-w*(active?m.anchorX:.5),-height*(active?m.anchorY:1),w,height);
  c.restore();
  if(tick!==idx){tick=idx;canvas.dataset.frame=idx;canvas.dataset.draws=Number(canvas.dataset.draws||0)+1}
  info.textContent=active?`${idx+1} / ${imgs.length}　每秒 ${rate} 帧`:frames.length?'外观预览':'模板参考图'
 }
 requestAnimationFrame(paint)
}
async function addFrames(raw){
 const list=[...raw].sort((a,b)=>a.name.localeCompare(b.name,'zh-CN',{numeric:true}));
 const i=current(),key=slot,m=i.motion;
 if(!list.length)return;
 if(key in partNames&&list.length>1)throw Error('这个部位只需要一张图片');
 const values=[];
 for(const f of list){
  if(key!=='spine'&&!/\.png$/i.test(f.name))throw Error('请使用透明底无损图片（PNG 格式）');
  const v=await new Promise((ok,no)=>{const r=new FileReader();r.onload=()=>ok(r.result.split(',')[1]);r.onerror=()=>no(r.error);r.readAsDataURL(f)});
  if(/\.png$/i.test(f.name))await api('codex/png',{png:v});
  values.push(v)
 }
 if(current()!==i||slot!==key)return;
 if(key in actionNames)(m.frames[key]??=[]).push(...values);
 else if(key==='spine')list.forEach((f,n)=>m.spine[f.name]=values[n]);
 else m.images[key]=values[0];
 if(key==='portrait')i.artFit=autoFit.standard();
 persistSlot(i,key);render(true);
 if(key==='portrait')await save(true)
}
document.addEventListener('input',e=>{
 const x=e.target,key=x.dataset.tune;
 if(!key)return;
 const m=current().motion;
 if(key==='fps')m.fps[slot]=+x.value;else m[key]=key==='flip'?x.checked:+x.value;
 if(key!=='flip')x.nextElementSibling.textContent=x.value+x.nextElementSibling.dataset.unit;
 dirty=true;status()
});
document.addEventListener('change',e=>{
 if(e.target.dataset.tune)persistSlot(current(),'settings');
 if(e.target.id==='frameInput')addFrames(e.target.files).catch(report)
});
document.addEventListener('click',async e=>{
 const b=e.target.closest('button')?.dataset;
 if(!b||!$('#motionPlayer'))return;
 const i=current(),m=i.motion;
 if(b.slot){slot=b.slot;return render()}
 if(b.drawpart!==undefined)return taskDesk.prefill('给角色 @'+i.id+' 生成并替换'+partNames[slot]+' PNG，','review').catch(report);
 if(b.compose!==undefined){
  const btn=e.target.closest('button'),action=slot,before=m.frames[action];
  const source=()=>m.images.portrait||i.png||m.frames.idle?.[0]||m.frames[action]?.[0];
  const png=source();
  if(!png)return say('请先导入选人立绘、待机帧或当前动作的第一帧。',true);
  if(before?.length&&!confirm('生成将替换当前「'+actionNames[action]+'」的 '+before.length+' 帧，其他动作不变。继续？'))return;
  btn.disabled=true;
  try{
   const frames=await api('designFrames',{png,action,count:+$('#poseCount').value});
   if(!btn.isConnected||current()!==i||m!==i.motion||action!==slot||before!==m.frames[action]||png!==source())return;
   m.frames[action]=frames;persistSlot(i,action);render()
  }catch(error){report(error)}finally{btn.disabled=false}
  return
 }
 if(b.framedesk!==undefined)return imageDesk.open();
 if(b.framepick!==undefined)return $('#frameInput').click();
 if(b.folder){
  try{
   await writes;
   const result=await api(b.folder==='open'?'motionOpen':'motionRead',motionKey(i));
   if(b.folder==='open'||i!==current())return;
   i.motion=result;
   if(result.mode!=='frames')slot=result.mode==='spine'?'spine':'portrait';
   else if(slot==='spine')slot='idle';
   dirty=true;render();say('已同步文件夹素材，保存工程即可随包带走')
  }catch(error){report(error)}
  return
 }
 if(b.drive){m.mode=b.drive;slot={frames:'idle',template:'portrait',spine:'spine'}[b.drive];persistSlot(i,'settings');return render()}
 if(b.removeRig){delete m.spine[b.removeRig];persistSlot(i,'spine');return render(true)}
 if(b.cut!==undefined){
  if(slot in actionNames)m.frames[slot].splice(+b.cut,1);else delete m.images[slot];
  persistSlot(i,slot);render(true)
 }
});
document.addEventListener('dragstart',e=>{const film=e.target.closest('[data-frame]');dragFrame=film?Number(film.dataset.frame):-1});
document.addEventListener('dragend',()=>dragFrame=-1);
for(const name of ['dragover','drop'])document.addEventListener(name,e=>{
 if(!e.target.closest('[data-motion-drop]'))return;
 e.preventDefault();e.stopImmediatePropagation();
 if(window.workshopAI?.running||name==='dragover')return;
 if(e.dataTransfer.files.length)return addFrames(e.dataTransfer.files).catch(report);
 const to=e.target.closest('[data-frame]');
 if(dragFrame>=0&&to&&slot in actionNames){
  const i=current(),seq=i.motion.frames[slot];
  seq.splice(Number(to.dataset.frame),0,seq.splice(dragFrame,1)[0]);dragFrame=-1;
  persistSlot(i,slot);render(true)
 }
},true);
