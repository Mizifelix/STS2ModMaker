'use strict';
// The revision always describes baseProject, not the editor's unsaved working tree.
window.live=(()=>{
 const bar=$('#liveBar'),syncBtn=$('#liveSync');
 let bound='',revision='',baseProject,saving=false,checking=false,issue='',missing=false,deploying=false,progress=null;
 let act=1,selected='',change=null,closed=false;
 const chapterOf=i=>Number(i?.id.match(/^Ancient([123])_/)?.[1]||0);
 const pool=n=>p.items.filter(i=>i.kind==='relic'&&chapterOf(i)===n);
 const takesChapter=n=>pool(n).filter(i=>i.rarity==='Ancient'&&!i.preConditionSummary?.startsWith('待实现：')&&(i.hook!=='Custom'||(i.customExtraMembers+i.customHookCode).trim())).length>=3;
 const title=n=>['','第一章','第二章','第三章'][n];
 const labelsFor={backgroundFit:'背景适配',portraitFit:'立绘适配',dialogueBoxFit:'对话框适配',avatarFit:'头像适配',portrait:'立绘',background:'背景',name:'先古名称',replaceOriginal:'整套替换',subtitle:'称号',avatar:'地图小图标',dialogueBox:'对话框底图',boxColor:'框色',textColor:'字色',boxOpacity:'框透明度',boxX:'横向位置',boxY:'纵向位置',boxScale:'气泡大小',
  boxWidth:'框宽',boxHeight:'框高',textPadX:'文字水平内距',textPadY:'文字垂直内距',fontSize:'台词字号',
  avatarSize:'头像大小',avatarGap:'头像间距',avatarX:'头像横向微调',avatarY:'头像纵向微调',
  showTitle:'显示标题',titleX:'标题横向位置',titleY:'标题纵向位置',titleScale:'标题大小',showAvatar:'发言图标',dialogue:'开场台词',farewell:'选后台词',voice:'开场语音',farewellVoice:'选后语音',volume:'音量',portraitMotion:'立绘动画',backgroundMotion:'背景动画'};
 const image=(png,cls,alt)=>'<img class="'+cls+'" alt="'+H(alt)+'" src="data:image/png;base64,'+H(png)+'">';
 function bind(id,key,snapshot=captureData(p)){
  bound=id;revision=key;baseProject=snapshot;issue='';missing=false
 }
 function reset(id,key){
  bind(id,key);act=1;selected='';change=null;progress=null;closed=false;pendingView=null
 }
 function select(id,reason){
  selected=id;
  const item=p.items.find(i=>i.id===id);
  act=chapterOf(item)||act;
  if(reason){closed=false;change={id,act,reason,fields:[]}}
  paint()
 }
 function chapter(n){
  act=n;closed=false;
  if(!pool(n).some(i=>i.id===selected))selected='';
  paint()
 }
 function layer(n,key){
  act=n;closed=false;change={act,reason:'画面已更新',fields:[labelsFor[key]]}
 }
 function note(before,after,reason){
  const changes=[],scenes=[];
  const old=new Map(before.items.map(i=>[i.id,i]));
  for(const item of after.items){
   const prev=old.get(item.id);
   if(!prev){changes.push({item,fields:['新增']});continue}
   const fields=[];
   if(prev.png!==item.png)fields.push('图标');
   if(!sameData(prev.artFit,item.artFit))fields.push('画幅适配');
   if(prev.zh!==item.zh)fields.push('名称');
   if(prev.desc!==item.desc)fields.push('说明');
   if(prev.customExtraMembers!==item.customExtraMembers||prev.customHookCode!==item.customHookCode)fields.push('机制');
   if(prev.cost!==item.cost)fields.push('费用 '+prev.cost+' → '+item.cost);
   if(fields.length||!sameData(prev,item))
    changes.push({item,fields:fields.length?fields:['内容'],old:prev.desc!==item.desc?prev.desc:''})
  }
  for(const n of [1,2,3]){
   const prev=before.ancientScenes.find(s=>s.act===n),next=after.ancientScenes.find(s=>s.act===n);
   const fields=Object.keys(labelsFor).filter(k=>k.endsWith('Motion')||k.endsWith('Fit')?!sameData(prev?.[k],next?.[k]):(prev?.[k]??'')!==(next?.[k]??'')).map(k=>labelsFor[k]);
   if(fields.length)scenes.push({act:n,fields})
  }
  const first=changes.find(c=>c.item.kind==='relic'&&chapterOf(c.item))||changes[0];
  const n=chapterOf(first?.item)||scenes[0]?.act||act||1;
  const fields=[...(first?.fields||[]),...scenes.flatMap(s=>s.fields.map(f=>s.act===n?f:title(s.act)+f))];
  if(changes.length>1)fields.push('共 '+changes.length+' 项');
  selected=first?.item.id||'';act=n;closed=false;
  change={reason,act,id:selected,fields,old:first?.old};
  if(page==='ancients'&&!editing()&&(scenes.length||chapterOf(first?.item)))ancientHall.openAct(n)
 }
 // Apply incoming fields in place. Slider handlers, open image pickers and deletion
 // undo steps retain references to their rows even when siblings are added/removed.
 function mergeTree(base,local,disk,field){
  if(local===disk||base===disk)return local;
  if(!local||!disk||typeof local!=='object'||typeof disk!=='object')
   return sameData(local,base)?disk:local;
  if(Array.isArray(local)){
   if(field==='hiddenAncientTemplates')
    return [...disk.filter(id=>!base.includes(id)||local.includes(id)),...local.filter(id=>!base.includes(id)&&!disk.includes(id))];
   const key=field==='items'?itemKey:field==='powers'?i=>i.id:field==='ancientScenes'?s=>s.act:null;
   if(key){
    const index=rows=>new Map(rows.map(row=>[key(row),row]));
    const prior=index(base),left=index(local),right=index(disk);
    // Keep the order from the side that inserted rows (notably Ctrl+Z).
    const localOrder=local.some(row=>!prior.has(key(row)));
    const keys=new Set(localOrder?[...left.keys(),...right.keys()]:[...right.keys(),...left.keys()]);
    return [...keys].map(id=>mergeTree(prior.get(id),left.get(id),right.get(id))).filter(Boolean)
   }
   // Appending a frame/effect must not discard edits to the existing prefix.
   // Shorter positional lists have no stable row identity after a removal.
   if(!base||local.length<base.length||disk.length<base.length)return sameData(local,base)?disk:local;
   if(local.length>base.length||disk.length>base.length){
    const additions=local.slice(base.length);
    return [...base.map((row,i)=>mergeTree(row,local[i],disk[i])),...disk.slice(base.length),
     ...additions.filter((row,i)=>!sameData(row,disk[i+base.length]))]
   }
   return local.map((row,i)=>mergeTree(base[i],row,disk[i]))
  }
  for(const key of new Set([...Object.keys(local),...Object.keys(disk)])){
   const value=mergeTree(base?.[key],local[key],disk[key],key);
   if(value===undefined)delete local[key];else local[key]=value
  }
  return local
 }
 // Never tear down a focused editor or a dialog's destination during a refresh.
 // The data and preview update now; repaint the full editor after interaction.
 let pendingView=null;
 // WebView2 keeps activeElement when the host window loses OS focus (:focus
 // does not). Do not rebuild the active slider when a background job finishes.
 const editing=()=>document.activeElement?.matches('#main :is(input,textarea,select,[contenteditable])')||
  !!document.querySelector('dialog[open],#main :active,#main [aria-busy=true]');
 function resume(){
  if(!pendingView||editing())return;
  const view=pendingView;pendingView=null;
  if(view.isConnected)render(true)
 }
 function accept(result,reason,undo=false,base=p){
  const prev=current(),next=result.project,oldIndex=at;
  note(base,next,reason);workbench.changed(base,next,undo,reason);
  bind(next.id,result.revision,captureData(next));
  mergeTree(base,p,next);
  activeProject=p.id;dirty=base!==p&&!sameData(p,next);buildResult=null;buildLog='';
  if(!ids.includes(p.id))ids.push(p.id);
  at=prev?p.items.indexOf(prev):-1;
  if(at<0&&kinds.includes(page))at=p.items.findIndex(i=>i.kind===page);
  const keep=chosen();batch.clear();keep.forEach(i=>batch.add(itemKey(i)));
  if(!keep.length&&scopeMode==='selected')scopeMode='active';
  if(editing()&&(!prev||prev===current())){
   pendingView=main.firstElementChild;
   if(at!==oldIndex)for(const el of main.querySelectorAll('[data-bind^="items.'+oldIndex+'."]'))
    el.dataset.bind='items.'+at+'.'+el.dataset.bind.split('.').slice(2).join('.');
   status();
   if(page==='ancients')$('#ancientStudio')?.refreshScene();
   else preview()
  }else{pendingView=null;render(true)}
  window.taskDesk?.invalidated()
 }
 function mergeIncoming(result,reason,undo=false,submitted){
  if(!dirty&&!submitted)return accept(result,reason,undo);
  // A save response already includes everything up to submission, not just
  // baseProject. Replaying older local values here would undo server completion.
  accept(result,reason,undo,submitted||baseProject);
  if(dirty&&!submitted)save(true).catch(report)
 }
 const occupied=()=>busy||saving||taskDesk.transferring;
 const blocked=()=>deploying||occupied();
 async function check(force=false){
  if(!p||checking||blocked()||(!force&&(taskDesk.awaitingResult||document.hidden)))return;
  const blank=!activeProject&&page==='home'&&!dirty&&!p.items.length;
  if(!blank&&(!bound||bound!==activeProject||bound!==p.id))return;
  const prev=p,id=blank?p.id:bound,stamp=revision;
  checking=true;
  try{
   const result=await api('projectSync',{id,revision:stamp});
   if(p!==prev||p.id!==id||stamp!==revision||blocked()||!force&&taskDesk.awaitingResult)return;
   missing=!result.revision&&!blank;
   if(!result.project){
    issue=missing?'工程文件已移走，保留画面':'';
    if(force&&!issue)say('当前画面已是磁盘最新版');
    return
   }
   mergeIncoming(result,'已自动合并最新改动');
   if(force)say('已刷新 '+id+' · '+p.items.length+' 项，聊天草稿不变')
  }catch(e){
   if(p===prev&&stamp===revision)issue='读取失败：'+e.message
  }finally{checking=false;paint()}
 }
 async function saveProject(project,quickEdit){
  const screen=p;
  saving=true;
  try{
   let key=revision;
   if(bound.toLowerCase()!==project.id.toLowerCase())
    key=!quickEdit&&ids.some(id=>id.toLowerCase()===project.id.toLowerCase())?(await api('projectSync',{id:project.id})).revision:'';
   if(p!==screen||p.id!==project.id)return;
   return await api('save',{project,sync:true,revision:key,quickEdit})
  }finally{saving=false}
 }
 function start(){
  syncBtn.onclick=()=>check(true);
  for(const event of ['focusout','pointerup','pointercancel','close'])
   document.addEventListener(event,()=>{if(pendingView)requestAnimationFrame(resume)},true);
  setInterval(()=>check(),1500);
  window.addEventListener('focus',()=>check());
  document.addEventListener('visibilitychange',()=>check())
 }
 function resolve(){
  const n=act||1,items=pool(n),scene=p.ancientScenes.find(s=>s.act===n);
  const item=p.items.find(i=>i.id===selected)||items.find(i=>i.png)||items[0];
  return {n,items,scene,item}
 }
 function visual(scene,n){
  const takeover=scene?scene.replaceOriginal!==false:takesChapter(n);
  const titleText=scene?.name||(takeover?title(n)+'先古':'游戏原名');
  const caption=takeover?[scene?.subtitle,scene?.dialogue?.split('\n')[0]].filter(Boolean).join(' · '):'';
  return '<button class="lvScene" data-chapter="'+n+'" data-live="scene" title="进入'+title(n)+'场景编辑">'+
   (scene?.background?image(scene.background,'lvBg','先古背景'):'')+
   (scene?.portrait?image(scene.portrait,'lvActor','角色立绘'):'')+
   (!scene?.background&&!scene?.portrait?icon('ancients'):'')+
   '<span>'+H(titleText)+'　↗'+(caption?'<small class="lvSub">'+H(caption)+'</small>':'')+'</span></button>'
 }
 function effect(item,n){
  const note=change?.act===n&&(!change.id||change.id===item?.id)?change:null;
  const text=note?[note.reason,...note.fields].join(' · '):'当前工程 · '+title(n);
  return '<div class="lvEffect"><div class="lvKicker">'+H(text)+'</div><div class="lvRow">'+
    (item?'<button type="button" data-live="item" class="lvIcon" title="打开编辑器">'+(item.png?image(item.png,'',item.zh+'图标'):icon(item.kind))+'</button>':'')+
    '<div class="lvText"><b>'+H(item?.zh||title(n)+'场景')+'</b>'+
    (note?.old?'<del title="'+H(note.old)+'">'+H(note.old)+'</del>':'')+
    '<p title="'+H(item?.desc)+'">'+H(item?.desc||'在先古殿堂中查看和编辑场景')+'</p></div></div></div>'
 }
 const deployButton=()=>'<button data-live="deploy" class="lvDeploy" title="保存并替换完整工程，不启动游戏">⚡ 极速编译替换</button>';
 const askButton=item=>item?.kind==='relic'&&chapterOf(item)?'<button data-live="ask">'+icon('spark')+'聊天修改</button>':'';
 function stage(){
  if(![1,2,3].some(n=>pool(n).length))return '';
  const {n,scene,item,items}=resolve();
  const tabs=[1,2,3].map(a=>'<button aria-pressed="'+(n===a)+'" data-live="act" data-actnum="'+a+'">'+title(a)+' · '+pool(a).length+'</button>').join('');
  const list=items.map(i=>option(i.id,i.zh,i.id===item?.id)).join('');
  return '<section id="liveStage" aria-label="先古实时画面">'+visual(scene,n)+'<div class="lvDetail">'+
   '<div class="lvTabs">'+tabs+'<select id="lvPick" aria-label="查看本章奖励">'+list+'</select></div>'+
   effect(item,n)+'<div class="lvActions">'+askButton(item)+'<button data-live="scene">角色 · 语音 · 动画</button><button data-live="check">检查生效</button>'+deployButton()+'</div></div></section>'
 }
 function paint(){
  if(!p)return;
  const state=issue||(!activeProject?'新工程':dirty?'正在编辑':'实时同步');
  syncBtn.hidden=!activeProject&&!issue;
  syncBtn.textContent='↻ '+state;
  syncBtn.dataset.issue=String(!!issue);
  const hasAncients=[1,2,3].some(n=>pool(n).length);
  const parts=[];
  if(issue)parts.push('<div class="lvWarn"><span>'+H(issue)+'</span>'+btn('export','导出当前编辑')+(!missing?'<button data-live="sync">重新载入</button>':'')+'</div>');
  if(!closed&&page!=='home'&&(page==='ancients'&&act&&hasAncients||change&&page!=='ancients')){
   const {n,item,scene}=resolve();
   const extra=hasAncients&&(page==='ancients'||chapterOf(item));
   parts.push('<div class="lvSmall">'+(extra?visual(scene,n):'')+effect(item,n)+'<div class="lvActions">'+askButton(item)+(extra?deployButton():'')+
     '<button data-live="close" aria-label="收起实况" class="ghost">×</button></div></div>')
  }
  if(progress?.id===p.id){
   const stale=dirty||revision!==progress.revision;
   parts.push('<div role="status" class="lvProgress" data-state="'+(stale?'old':progress.phase)+'"><span>'+H((stale?'工程已变动，以下为旧版本 · ':'')+progress.text)+'</span>'+
    (!deploying&&progress.locked?'<button data-live="retryReplace">关闭游戏并立即替换</button>':'')+
    (!deploying?'<button data-live="dismiss" aria-label="关闭部署结果">×</button>':'')+'</div>')
  }
  const content=parts.join('');
  if(content!==last||bar.hidden===!!content){bar.innerHTML=content;bar.hidden=!content;last=content}
  document.querySelectorAll('.lvScene[data-chapter]').forEach(root=>sceneMotion.paint(root,p.ancientScenes.find(s=>s.act===+root.dataset.chapter)));
  document.querySelectorAll('#hallPlay,#hallLaunch,[data-live="deploy"],[data-act="quickReplace"],[data-act="game"],[data-act="deploy"]').forEach(b=>b.disabled=deploying||busy)
 }
 let last='';
 function checked(message){
  progress={id:p.id,revision,phase:message.includes('一致')?'ok':'old',text:message};
  paint()
 }
 async function deploy(closeGame=false){
  if(deploying||busy||taskDesk.transferring)return;
  const screen=p,id=p.id,start=performance.now();
  const current=()=>screen===p&&p.id===id;
  deploying=true;
  try{
   paint();
   while(saveTail)await saveTail;
   if(!current())return;
   if((dirty||activeProject!==id||!revision)&&!await save())return;
   if(!current())return;
   const submitted=captureData(p);
   progress={id,revision,text:'正在编译并替换 mods/'+id+'…',phase:'busy'};
   paint();
   // The revisioned save has already merged manual edits. Don't send the PNGs twice.
   const result=await api('quickReplace',{id,closeGame,launchGame:false});
   if(!current())return;
   const seconds=((performance.now()-start)/1000).toFixed(1);
   const message=result.locked?result.message:result.message+' · '+seconds+' 秒';
   progress={id,revision:result.revision,text:message,phase:result.locked?'old':'ok',locked:result.locked};
   if(!dirty&&revision===result.revision){
    buildResult=result.build;buildLog=buildResult.log;
    if(page==='build')logs();
    if(!result.locked)workbench.deployed(message,submitted)
   }
   say(message)
  }catch(e){
   if(!current())return;
   progress={id,revision,text:'替换未完成 · '+e.message,phase:'error'};
   report(e)
  }finally{deploying=false;paint()}
 }
 function redraw(){const stage=$('#liveStage');if(stage)stage.outerHTML=live.stage();paint()}
 document.addEventListener('change',e=>{
  if(e.target.id==='lvPick'){select(e.target.value);redraw()}
 });
 document.addEventListener('click',e=>{
  const b=e.target.closest('button[data-live]');if(!b)return;
  const {item,n}=resolve();
  switch(b.dataset.live){
   case 'act':chapter(+b.dataset.actnum);return redraw();
   case 'check':return workbench.verify();
   case 'scene':ancientHall.openAct(n);return go('ancients');
   case 'item':return go(item.kind,p.items.indexOf(item));
   case 'ask':return taskDesk.artTarget(item.id).catch(report);
   case 'close':closed=true;return paint();
   case 'sync':return check(true);
   case 'dismiss':progress=null;return paint();
   case 'retryReplace':return deploy(true);
   case 'deploy':return deploy()
  }
 });
 return {labelsFor,takesChapter,target:()=>{const i=resolve().item;return i?.kind==='relic'&&chapterOf(i)?i:null},get revision(){return revision},get saving(){return saving},get uploading(){return deploying},bind,reset,check,checked,saveProject,start,chapter,select,note,layer,accept,mergeIncoming,stage,paint,deploy}
})();
