'use strict';
// The desk, editors and assistant share p. Keep only a disk revision and display selections here.
window.live=(()=>{
 const bar=$('#liveBar'),syncBtn=$('#liveSync');
 let bound='',revision='',saving=false,checking=false,issue='',missing=false,deploying=false,progress=null;
 let act=1,selected='',change=null,closed=false;
 const chapterOf=i=>Number(i?.id.match(/^Ancient([123])_/)?.[1]||0);
 const pool=n=>p.items.filter(i=>i.kind==='relic'&&chapterOf(i)===n);
 const takesChapter=n=>pool(n).filter(i=>i.rarity==='Ancient'&&!i.preConditionSummary?.startsWith('待实现：')&&(i.hook!=='Custom'||(i.customExtraMembers+i.customHookCode).trim())).length>=3;
 const title=n=>['','第一章','第二章','第三章'][n];
 const labelsFor={portrait:'立绘',background:'背景',name:'先古名称',replaceOriginal:'整套替换',subtitle:'称号',avatar:'地图小图标',dialogueBox:'对话框底图',boxColor:'框色',textColor:'字色',boxOpacity:'框透明度',showAvatar:'发言图标',dialogue:'开场台词',farewell:'选后台词',voice:'开场语音',farewellVoice:'选后语音',volume:'音量',portraitMotion:'立绘动画',backgroundMotion:'背景动画'};
 const image=(png,cls,alt)=>'<img class="'+cls+'" alt="'+H(alt)+'" src="data:image/png;base64,'+H(png)+'">';
 function bind(id,key){
  bound=id;revision=key;issue='';missing=false;window.legacyMergeWarning=''
 }
 function reset(id,key){
  bind(id,key);act=1;selected='';change=null;progress=null;closed=false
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
   if(prev.zh!==item.zh)fields.push('名称');
   if(prev.desc!==item.desc)fields.push('说明');
   if(prev.customExtraMembers!==item.customExtraMembers||prev.customHookCode!==item.customHookCode)fields.push('机制');
   if(prev.cost!==item.cost)fields.push('费用 '+prev.cost+' → '+item.cost);
   if(fields.length||JSON.stringify(prev)!==JSON.stringify(item))
    changes.push({item,fields:fields.length?fields:['内容'],old:prev.desc!==item.desc?prev.desc:''})
  }
  for(const n of [1,2,3]){
   const prev=before.ancientScenes.find(s=>s.act===n),next=after.ancientScenes.find(s=>s.act===n);
   const fields=Object.keys(labelsFor).filter(k=>k.endsWith('Motion')?JSON.stringify(prev?.[k])!==JSON.stringify(next?.[k]):(prev?.[k]??'')!==(next?.[k]??'')).map(k=>labelsFor[k]);
   if(fields.length)scenes.push({act:n,fields})
  }
  const first=changes.find(c=>c.item.kind==='relic'&&chapterOf(c.item))||changes[0];
  const n=chapterOf(first?.item)||scenes[0]?.act||act||1;
  const fields=[...(first?.fields||[]),...scenes.flatMap(s=>s.fields.map(f=>s.act===n?f:title(s.act)+f))];
  if(changes.length>1)fields.push('共 '+changes.length+' 项');
  selected=first?.item.id||'';act=n;closed=false;
  change={reason,act,id:selected,fields,old:first?.old};
  if(page==='ancients'&&(scenes.length||chapterOf(first?.item)))ancientHall.openAct(n)
 }
 function accept(result,reason,undo=false){
  const prev=current(),next=result.project;
  note(p,next,reason);workbench.changed(p,next,undo,reason);
  bind(next.id,result.revision);p=next;activeProject=p.id;dirty=false;buildResult=null;buildLog='';
  if(!ids.includes(p.id))ids.push(p.id);
  at=prev?p.items.findIndex(i=>i.id===prev.id&&i.kind===prev.kind):-1;
  if(at<0&&kinds.includes(page))at=p.items.findIndex(i=>i.kind===page);
  const keep=chosen();batch.clear();keep.forEach(i=>batch.add(itemKey(i)));
  if(!keep.length&&scopeMode==='selected')scopeMode='active';
  render(true);
  window.taskDesk?.invalidated()
 }
 const occupied=()=>busy||saving||modal.open||workshopAI.running||taskDesk.sending||taskDesk.committing;
 const blocked=()=>deploying||occupied();
 async function check(force=false){
  if(!p||checking||blocked()||(!force&&(document.hidden||dirty&&issue)))return;
  const blank=!activeProject&&page==='home'&&!dirty&&!p.items.length;
  if(!blank&&(!bound||bound!==activeProject))return;
  const prev=p,id=blank?p.id:bound,stamp=revision;
  checking=true;
  try{
   const result=await api('projectSync',{id,revision:stamp});
   if(p!==prev||stamp!==revision||blocked())return;
   missing=!result.revision&&!blank;
   if(!result.project){
    issue=missing?'工程文件已移走，保留画面':'';
    if(force&&!issue)say('当前画面已是磁盘最新版');
    return
   }
   if(dirty){
    issue='磁盘已更新 · 手动编辑已保留';
    if(!force||!confirm('放弃画面中尚未保存的工程编辑，重新载入磁盘版本？聊天草稿会保留。如需保留编辑，请先导出。'))return
   }
   accept(result,'已同步磁盘改动');
   say('已刷新 '+id+' · '+p.items.length+' 项，聊天草稿不变')
  }catch(e){
   if(p===prev&&stamp===revision)issue='读取失败：'+e.message
  }finally{checking=false;paint()}
 }
 async function saveProject(project){
  if(saving){say('当前正在保存，请稍后再试。');return}
  saving=true;
  try{
   let key=revision;
   if(bound.toLowerCase()!==project.id.toLowerCase())
    key=ids.some(id=>id.toLowerCase()===project.id.toLowerCase())?(await api('projectSync',{id:project.id})).revision:'';
   if(p!==project)throw Error('工程已切换，未保存');
   return await api('save',{project,sync:true,revision:key})
  }finally{saving=false}
 }
 function start(){
  syncBtn.onclick=()=>check(true);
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
 const deployButton=()=>'<button data-live="deploy" class="lvDeploy" title="保存工程，替换正式游戏的先古模组，通过 Steam 启动游戏核验加载">'+icon('deploy')+'替换并验证 · Steam</button>';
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
    (!deploying?'<button data-live="dismiss" aria-label="关闭部署结果">×</button>':'')+'</div>')
  }
  const content=parts.join('');
  if(content!==last||bar.hidden===!!content){bar.innerHTML=content;bar.hidden=!content;last=content}
  document.querySelectorAll('.lvScene[data-chapter]').forEach(root=>sceneMotion.paint(root,p.ancientScenes.find(s=>s.act===+root.dataset.chapter)));
  document.querySelectorAll('#hallPlay,[data-live="deploy"]').forEach(b=>b.disabled=deploying||!!issue)
 }
 let last='';
 function checked(message){
  progress={id:p.id,revision,phase:message.includes('一致')?'ok':'old',text:message};
  paint()
 }
 function reviewMods({mods,conflicts,pause,paused,copies=[]}){
  const conflict=conflicts.length>0;
  openDialog(conflict?'模组冲突 · 已阻止替换':'替换并验证 · Steam',`
   <section id="modPreflight">
    ${conflict?`<p class="red">发现 ${conflicts.length} 项冲突。未写入工程或模组，未启动 Steam。请处理后重新检查。</p>
      <label class="mt"><span>冲突详情 · 点击后可按 Ctrl+A、Ctrl+C 复制</span>
       <textarea id="modConflicts" readonly rows="5">${H(conflicts.join('\n\n'))}</textarea></label>`:
     `<p>请先退出游戏。仅替换 <b>mods/SpireWorkshopAncients</b> 的 27 件先古、关联卡和场景。</p>
      <p class="mt gold">Steam 启动后可能加载下列本地模组和创意工坊模组。请只在信任这些来源时继续。</p>`}
    <label class="mt"><span>其他本地模组 · ${mods.length} 个</span>
     <textarea id="modList" readonly rows="${Math.min(6,Math.max(2,mods.length))}">${H(mods.length?mods.join('\n'):'未发现其他本地模组')}</textarea></label>
    ${!conflict&&pause?`<div class="tile">
     <p>本工程旧包也会替换先古：<b>${H(pause)}</b>。继续会暂停整个旧包，包括普通内容。</p>
     <p class="hint">仅改名清单，不删除 DLL、PCK 或工程。以后可在这里恢复原包。</p>
     <label class="row mt"><input type="checkbox" id="modPause">我同意暂停本工程的整个旧模组</label>
    </div>`:''}
    ${!conflict&&paused?`<p class="mt">本工程原包已暂停：<b>${H(paused)}</b>。继续替换将保持暂停；恢复原包会停用先古专包，不启动 Steam。</p>`:''}
    ${conflict?'':'<p class="hint mt">取消不会保存工程、替换文件或启动 Steam。</p>'}
    <div class="row mt wrap">
     ${!conflict&&paused?'<button type="button" id="modRestore">恢复原包</button>':''}
     ${conflict&&copies.length?'<button type="button" id="modPark">停用同 ID 副本并复查</button>':''}
     <button type="button" class="right" id="modCancel" autofocus>${conflict?'关闭':'取消'}</button>
     ${conflict?'':`<button type="button" id="modConfirm" class="primary" ${pause?'disabled':''}>保存、替换并启动 Steam</button>`}
    </div>
   </section>`);
  return new Promise(resolve=>{
   let action='';
   const choose=value=>{if(modal.open){action=value;modal.close()}};
   modal.addEventListener('close',()=>resolve(action),{once:true});
   $('#modCancel').onclick=()=>choose('');
   if(conflict){
    if(copies.length)$('#modPark').onclick=()=>{
     if(confirm('保留标准位置的清单，仅停用下列同 ID 副本：\n'+copies.join('\n')+
        '\n副本将不再加载。仅将副本清单改名为 .off，不删除 DLL 或 PCK；此操作独立生效，不会启动游戏。确认？'))choose('park')
    };
    return
   }
   const submit=$('#modConfirm'),consent=$('#modPause');
   if(pause)consent.onchange=()=>{submit.disabled=!consent.checked};
   submit.onclick=()=>{
    if(!pause||consent.checked)choose(pause?'pause':'deploy')
   };
   if(paused)$('#modRestore').onclick=()=>{
    if(confirm('确认停用先古专包 SpireWorkshopAncients 并恢复原包？\n'+paused+'\n请先退出游戏。本操作不会启动 Steam。'))choose('restore')
   }
  })
 }
 async function deploy(){
  if(blocked()||issue)return say('请先完成当前写入或处理工程冲突。',true);
  const project=p,id=p.id,initial=revision;
  const stillCurrent=()=>project===p&&p.id===id&&initial===revision&&!issue&&!occupied();
  deploying=true;
  try{
   paint();
   let check=await api('ancientPreflight',{projectId:id});
   if(!stillCurrent())throw Error('当前工程或操作状态已改变，请重新检查。');
   let action=await reviewMods(check);
   if(action==='park'){
    if(!stillCurrent())throw Error('工程已变动，请重新检查。');
    const paths=await api('ancientParkCopies',{projectId:id,modStamp:check.stamp});
    say('已停用副本：'+paths.join('、'));
    check=await api('ancientPreflight',{projectId:id});
    if(!stillCurrent())throw Error('工程已变动，请重新检查。');
    action=await reviewMods(check);
    if(action==='park')throw Error('存在新副本，请重新检查。')
   }
   if(!action)return;
   if(!stillCurrent())throw Error('工程已变动，请重新检查。');
   if(action==='restore'){
    const message=await api('ancientRestore',{projectId:id,modStamp:check.stamp});
    if(project===p){
     progress={id,revision,text:message,phase:'ok'};
     say(message)
    }
    return
   }
   if(pool(1).length+pool(2).length+pool(3).length<27)throw Error('工程没有完整的 27 件先古，请先点「导入清单」并应用。');
   if((dirty||activeProject!==id)&&!await save())return;
   if(id!==p.id)return;
   const submitted=structuredClone(p);
   progress={id,revision,text:'正在校验工程和图片，随后通过 Steam 启动并读取本次游戏日志…',phase:'busy'};
   paint();
   const message=await api('ancientValidate',{project:submitted,revision,modStamp:check.stamp,pauseProject:action==='pause'});
   if(progress?.id!==id)return;
   progress.phase='ok';progress.text=message;
   if(id===p.id&&!dirty&&progress.revision===revision)workbench.deployed(message,submitted)
  }catch(e){
   progress={id,revision:progress?.revision||revision,text:'未通过 · '+e.message,phase:'error'};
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
   case 'deploy':return deploy()
  }
 });
 return {takesChapter,target:()=>{const i=resolve().item;return i?.kind==='relic'&&chapterOf(i)?i:null},get revision(){return revision},get uploading(){return deploying},bind,reset,check,checked,saveProject,start,chapter,select,note,layer,accept,stage,paint,deploy}
})();
