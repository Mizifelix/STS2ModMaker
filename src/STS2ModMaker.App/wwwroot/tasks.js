'use strict';
window.taskDesk=(()=>{
 const panel=$('#assistant'),flow=$('#taskFlow'),list=$('#taskList'),desk=$('#taskDesk');
 const prompt=$('#taskPrompt'),menu=$('#taskMenu'),tools=$('#taskTools'),strict=$('#taskStrict'),sendButton=$('#taskSend');
 const fastRetry=$('#taskFastRetry'),clock=aiRunClock($('#taskElapsed'));
 const autoDeploy=$('#taskAutoDeploy');
 const stateLabel={running:'进行中',pending:'待应用',applied:'已写入',undone:'已撤销',failed:'未完成',stopped:'已停止',discarded:'已放弃',answered:'已答复'};
 const modes={ancient:'先古预览',instant:'仅本地',direct:'全权工作模式',review:'先预览'};
 const drafts=new Map(),autos=new Map(),turnImages=new Map();
 const call=(route,data={})=>api('codex/tasks/'+route,{id:bound,thread,...data});
 let pin='',attachments=[],reading=false,sendAfterRead=false;
 const pinned=()=>p.items.find(i=>i.id===pin&&i.kind==='relic');
 const focus=()=>pinned()?{kind:'relic',id:pin}:activeFramework()?{kind:'framework',id:activeFramework()}:kinds.includes(page)&&current()?{kind:page,id:current().id}:page==='ancients'?{kind:'ancient',id:String(ancientHall.act)}:null;
 let bound='',thread='',mode='direct',reference=null,data=null,timer,serial=0;
 let sending=false,committing=false,receiving=false,writing=false,loading=false,quickUntil=0;
 const row=()=>data?.list.find(t=>t.thread===thread);
 const key=()=>bound+'/'+thread;
 const selected=()=>pin?[pinned()].filter(Boolean):mode==='ancient'?[]:chosen();
 const canRetry=t=>!t.local&&(!t.hadPhoto||turnImages.has(t.key));
 function rememberImages(res,files){
  if(!files.length)return;
  turnImages.set(res.turn,{thread:res.thread,files});
  if(turnImages.size>8)turnImages.delete(turnImages.keys().next().value)
 }
 function stash(){drafts.set(key(),{text:prompt.value,mode,reference,pin,attachments})}
 function restore(){
  const d=drafts.get(key());
  prompt.value=d?.text||'';mode=d?.mode||'direct';reference=d?.reference||null;
  pin=d?.pin||'';attachments=d?.attachments||[]
 }
 function context(){
  const task=row(),running=task?.state==='running',count=selected().length;
  const chip=$('#taskContext'),ref=$('#taskReference');
  chip.textContent=pin?(pinned()?.zh||'对象已移除'):count?'已选 '+count+' 项 ×':'全工程';
  chip.title=pin||count?(strict.checked?'严格仅改已选，点击清空选择':'优先处理这些条目，可联动修改。点击清空选择'):'自动读取全工程 · '+p.name;
  chip.disabled=!pin&&!count;
  ref.hidden=!reference;
  if(reference){ref.textContent='参考 · '+(reference.zh||reference.name)+' ×';ref.title=reference.full}
  refreshMedia();
  for(const radio of menu.querySelectorAll('[name=taskMode]'))radio.checked=radio.value===mode;
  tools.parentElement.hidden=!data?.cli;
  $('#taskMore').textContent=mode!=='direct'?modes[mode]+' ▾':tools.checked&&data?.cli?'工具开启 ▾':'更多 ▾';
  const hint=$('#taskHint'),provider=data?.cli?'本机 Codex':data?.profileName;
  hint.textContent=reading?'正在读取图片…':attachments.length?attachments.length+'/6 张 · '+(mode==='instant'?'仅本地处理':'复杂请求将附图发给 '+(provider||'当前方案')+' · '+(data?aiModelName(data):'')):
   mode==='ancient'?'分章预览 · 应用后写入工程':'Ctrl+K 聚焦　 Shift+Enter 换行';
  hint.title=hint.textContent;
  $('#taskProgress').hidden=!running;
  clock(running?task:null);
  fastRetry.hidden=!running||!canRetry(task)||(task.effort==='low'&&!task.localTools)||task.profileId!==data.profileId||!aiReasoning(data.protocol);
  const phase=$('#taskPhase');
  if(running&&phase.textContent!==task.phase)phase.textContent=phase.title=task.phase;
  sendButton.textContent=running?'■ 停止':'✦ 发送';
  sendButton.classList.toggle('stop',running);
  sendButton.disabled=fastRetry.disabled=loading||sending||(!running&&reading)||committing||!data;
  $('#taskNew').disabled=$('#taskClear').disabled=sending||committing;
  $('#taskFold').textContent=panel.classList.contains('mini')?'展开':'收起';
  $('#aiToggle')?.setAttribute('aria-expanded',panel.dataset.expanded);
  autoDeploy.disabled=!data||loading||sending||committing||data.list.some(t=>t.state==='running')||autoDeploy.hasAttribute('aria-busy');
  autoDeploy.setAttribute('aria-pressed',String(!!data?.autoDeploy));
  if(!data)return;
  const model=$('#taskModel');
  model.textContent=(aiEffortName[data.reasoningEffort]||'默认')+' · '+aiModelName(data)+' ⚙';
  model.title=model.textContent+(aiSlowEffort(data.reasoningEffort)?' · 深度档位较慢，日常推荐极速或均衡':' · 连接与模型设置');
  $('#taskHistory').textContent='历史对话'+(data.running?' · '+data.running:'')+' ▾'
 }
 function details(t){
  const edits=t.edits.map(e=>{
   const value=JSON.parse(e.value);
   return {...e,value:e.field==='png'||e.field?.startsWith('motion.')||/^ancientScenes\.\d+\.(portrait|avatar|background|dialogueBox)$/.test(e.field)?'[媒体]':value}
  });
  const diff=JSON.stringify(edits,(k,v)=>['png','portrait','background','dialogueBox','avatar'].includes(k)&&v?'[图片]':v,2);
  return '<details><summary>查看细节 · '+edits.length+' 处修改</summary><pre>'+H(diff)+'</pre></details>'
 }
 function chapter(n){return '第'+'一二三'[n-1]+'章'}
 function renderTurn(t,n){
  const pending=t.state==='pending',applied=t.state==='applied',running=t.state==='running';
  const meta=[stateLabel[t.state],t.ms?(t.ms<1000?t.ms+' ms':(t.ms/1000).toFixed(1)+' 秒'):'',t.repairs?'修复 '+t.repairs+' 次':'',t.built?'编译通过':''].filter(Boolean).join(' · ');
  const seen=new Set();
  const badges=t.edits.map((e,i)=>{
   const scene=/^ancientScenes\.([123])\.(.+)$/.exec(e.field);
   const act=scene?.[1]||(e.kind==='ancient'?e.id:'');
   const label=act?chapter(act)+' · '+(live.labelsFor[scene?.[2]||e.field]||'先古设置'):'';
   const id=label||e.kind+'/'+e.id;
   if(seen.has(id))return '';
   seen.add(id);
   const item=e.kind==='template'?db.ancientTemplates.find(x=>x.id===e.id):p.items.find(x=>x.kind===e.kind&&x.id===e.id);
   return '<button data-jump="'+i+'" title="'+H(e.id)+'">'+H(({'$add':'新增 · ','$delete':'删除 · '}[e.field]||'')+(label||item?.zh||e.id||'工程'))+'</button>'
  }).join('');
  const preview=(applied||pending||t.state==='undone')&&t.edits.some(e=>['png','$add'].includes(e.field)||e.field.startsWith('motion.')||/^ancientScenes\.\d+\.(portrait|avatar|background|dialogueBox)$/.test(e.field))?'<div data-icons="'+H(t.key)+'"></div>':'';
  const retry=t.state==='failed'||(t.state==='stopped'&&n===data.turns.length-1);
  const actions=pending?'<button data-apply class="primary">应用</button><button data-discard>放弃</button>':
   applied?'<button data-undo>撤销</button>':retry&&canRetry(t)?'<button data-retry>按当前设置重试</button><button data-fast>改用极速重试</button><button data-model-settings>模型设置</button><button data-draft>取回需求</button>':
   retry||t.state==='stopped'||t.state==='discarded'?'<button data-draft>取回需求</button>':'';
  return '<article data-state="'+t.state+'" data-turn-index="'+n+'">'+
   '<button data-turn-delete="'+H(t.key)+'" title="删除这一轮问答" aria-label="删除这一轮问答">×</button>'+
   '<p class="question">'+H(t.text)+'</p>'+
   (running?'':'<div class="aiAnswer"><b>✦</b><div><p>'+H(t.reply)+'</p>'+(pending?imageDesk.swatch(t):'')+preview+
   (badges?'<div class="aiBadges">'+badges+'</div>'+details(t):'')+
   '<div class="aiActions"><small>'+H(meta)+'</small>'+actions+
   (t.locked&&n===data.turns.length-1&&(applied||t.state==='answered')?'<button data-replace-locked>关闭游戏并立即替换</button>':'')+'</div></div></div>')+'</article>'
 }
 // A direct turn has only a .before snapshot. Reuse the already loaded screen,
 // rather than requesting every full-size historical image on every state poll.
 function committedIcons(turn){
  if(turn.state!=='applied'||turn.afterRevision!==live.revision)return [];
  const images=[];
  for(const edit of turn.edits){
   const scene=/^ancientScenes\.([123])\.(portrait|avatar|background|dialogueBox)$/.exec(edit.field);
   if(scene){
    const png=p.ancientScenes.find(s=>s.act===+scene[1])?.[scene[2]];
    if(png)images.push({name:chapter(scene[1])+' · '+live.labelsFor[scene[2]],png});
    continue
   }
   const item=p.items.find(i=>i.kind===edit.kind&&i.id===edit.id);
   if(!item)continue;
   const [field,group,part]=edit.field.split('.');
   const value=field==='motion'?item.motion?.[group]?.[part]:['png','$add'].includes(field)?item.png:'';
   const png=Array.isArray(value)?value[0]:value;
   if(png)images.push({name:item.zh||item.id,png})
  }
  return images
 }
 function draw(){
  const history=data.list.map(t=>'<div><button data-thread="'+H(t.thread)+'" aria-pressed="'+(thread===t.thread)+'" title="'+H(t.title)+'"><span>'+H(t.title)+'</span><small>'+stateLabel[t.state]+'</small></button>'+
    '<button data-delete="'+H(t.thread)+'" title="删除这段对话" aria-label="删除这段对话">×</button></div>').join('')||'<small>暂无历史对话</small>';
  if(list.dataset.rendered!==history){
   list.innerHTML=history;list.dataset.rendered=history
  }
  context();
  const stamp=key()+data.turns.map(t=>t.key+':'+t.state).join();
  if(flow.dataset.rendered===stamp)return;
  flow.dataset.rendered=stamp;
  flow.innerHTML=data.turns.map(renderTurn).join('')||'<div class="aiWelcome"><strong>想为这个工程做点什么？</strong><span>直接输入问题，或告诉我想改的条目和图片。</span></div>';
  flow.scrollTop=flow.scrollHeight;
  for(const tray of flow.querySelectorAll('[data-icons]')){
   const turn=data.turns[tray.closest('article').dataset.turnIndex];
   const source=turn.afterRevision?Promise.resolve(committedIcons(turn)):call('iconPreview',{turn:turn.key});
   source.then(icons=>{
    if(!tray.isConnected)return;
    const bottom=flow.scrollHeight-flow.scrollTop-flow.clientHeight<8;
    for(const {name,png} of icons){
     const figure=document.createElement('figure'),img=new Image(),caption=document.createElement('figcaption');
     img.alt=caption.textContent=name;img.src='data:image/png;base64,'+png;
     figure.append(img,caption);tray.append(figure)
    }
    if(bottom)flow.scrollTop=flow.scrollHeight
   }).catch(e=>{if(tray.isConnected)report(e)})
  }
 }
 const holdResult=()=>busy||sending||committing||live.saving||live.uploading;
 function schedule(deferred=false){
  clearTimeout(timer);
  if(!data?.list.some(t=>t.state==='running')&&!autos.size)return;
  const delay=deferred?150:performance.now()<quickUntil?15:data.list.some(t=>t.state==='running'&&t.mode==='instant')?60:380;
  timer=setTimeout(()=>refresh().catch(report),delay)
 }
 async function refresh(){
  clearTimeout(timer);
  const seq=++serial;
  // A transient loopback disconnect must not end polling after a successful write.
  // Only read status again; never repeat send/apply/undo or start a second image job.
  let result;
  try{result=await call('state')}
  catch(error){
   if(seq!==serial)return;
   if(!(error instanceof TypeError))throw error;
   say('连接中断，正在重新读取任务进度…');
   await new Promise(resolve=>setTimeout(resolve,180));
   if(seq!==serial)return;
   try{result=await call('state')}
   catch(retryError){if(seq===serial)schedule(true);throw retryError}
  }
  if(seq!==serial)return;
  data=result;loading=false;
  // A direct job has already committed. One latest-project read can acknowledge
  // multiple finished jobs, including an earlier turn followed by another send.
  const ready=[];
  let applied;
  for(const [turn,owner] of autos){
   const task=data.list.find(t=>t.key===turn)||data.turns.find(t=>t.key===turn);
   if(task?.state==='running')continue;
   if(task&&(task.state!=='applied'||task.afterRevision===live.revision)){
    autos.delete(turn);continue
   }
   ready.push(turn);
   if(task)applied={thread:owner,turn}
  }
  if(ready.length&&!receiving&&!holdResult()&&activeProject===bound&&p.id===bound){
   const id=bound,screen=p,revision=live.revision;
   // This is a read. Leave editing, sending and saving available during transfer.
   receiving=true;
   try{
    const next=applied?await call('result',applied):await api('projectSync',{id,revision});
    if(seq===serial&&p===screen&&p.id===id&&revision===live.revision&&!holdResult()){
     if(next.project&&next.revision!==revision)live.mergeIncoming(next,'助手已写入');
     for(const turn of ready)autos.delete(turn)
    }
   }catch(err){if(seq===serial)report(err)}
   finally{receiving=false}
   if(seq!==serial)return
  }
  draw();schedule(ready.some(turn=>autos.has(turn)))
 }
 function sync(){
  if(bound!==p.id){
   ++serial;clearTimeout(timer);
   if(bound)stash();
   bound=p.id;thread='';data=null;autos.clear();turnImages.clear();restore();
   list.innerHTML=flow.innerHTML='';delete list.dataset.rendered;delete flow.dataset.rendered;
   refresh().catch(report)
  }
  context()
 }
 function popup(target){
  list.hidden=target!==list;menu.hidden=target!==menu;
  $('#taskHistory').setAttribute('aria-expanded',String(!list.hidden));
  $('#taskMore').setAttribute('aria-expanded',String(!menu.hidden))
 }
 function fold(open){
  popup(null);
  if(!$('#aiSettings').hidden)workshopAI.close();
  panel.classList.toggle('mini',!open);
  panel.dataset.expanded=String(open);
  context();
  if(open){prompt.focus({preventScroll:true});flow.scrollTop=flow.scrollHeight}
  if(page==='ancients')ancientStudio.align()
 }
 async function choose(id){
  if(sending||reading||committing||media.open)return;
  stash();thread=id;restore();
  loading=true;delete flow.dataset.rendered;flow.innerHTML='';
  fold(true);await refresh()
 }
 async function fresh(){
  if(!thread&&(prompt.value.trim()||attachments.length))return fold(true);
  await choose('')
 }
 function batch(){
  pin='';reference=null;mode='direct';fold(true)
 }
 async function prefill(message,m){
  if(prompt.value.trim()||attachments.length){
   fold(true);return say('已保留当前草稿，请先发送或清空。')
  }
  await fresh();mode=m;reference=null;pin='';prompt.value=message;fold(true)
 }
 async function ancient(){
  const existing=data.list.find(t=>t.mode==='ancient'&&t.state==='pending');
  if(existing && thread!==existing.thread)return choose(existing.thread);
  const saved=await call('ancient');
  if(prompt.value.trim()||attachments.length)return say('已保留当前草稿，请先发送或清空。');
  await fresh();reference=null;mode='ancient';
  prompt.value=saved||'一层：\n\n二层：\n\n三层：\n';
  context();prompt.focus();say(saved?'已恢复分章清单，可编辑后发送预览。':'每层按「名称：机制」逐行粘贴。')
 }
 async function send(){
  if(reading&&!media.open&&!sending){sendAfterRead=true;return}
  if(sendButton.disabled)return;
  if(row()?.state==='running')return stop();
  const input=prompt.value.trim();
  if(pin&&!pinned())throw Error('本栏目标已移除。请点击目标名称解除，再选择新的遗物。');
  if(attachments.some(a=>a.item&&!p.items.some(i=>i.id===a.item)))throw Error('图标对应的条目已移除，请重新添加图片。');
  // Assignment/layout instructions are already included in t.text. Restoring them
  // a second time as slot metadata would append duplicate commands on resend.
  const sentAttachments=attachments.map(({png,label})=>({png,label}));
  const images=sentAttachments.map(a=>a.png);
  if(!input&&!images.length)return;
  const text=[input,...attachments.map((a,n)=>{
   if(a.arrange)return '参考图'+(n+1)+'为第'+a.arrange+'章先古开场对白按留白分页并调整对话框底色和字色。只插入换行，不改原文。';
   if(a.slot!==undefined)return (a.item?'@'+a.item+' 图标':a.label)+'换成图'+(n+1);
   return ''
  })].filter(Boolean).join('\n');
  const id=p.id,f=focus(),view=page,task=thread;
  const m=mode;
  const fork=['running','pending'].includes(row()?.state);
  const targets=selected().map(({kind,id})=>({kind,id}));
  const localTools=tools.checked&&data.cli;
  const strictSelection=strict.checked&&targets.length>0;
  const source=reference?.full||'';
  sending=true;fold(true);
  try{
   if((dirty||activeProject!==id)&&!await save())return;
   if(bound!==id||p.id!==id||thread!==task||dirty)return;
   ++serial;clearTimeout(timer);
   const revision=live.revision;
   const res=await call('send',{images,thread:fork?'':task,reference:source,text,mode:m,page:view,
    focus:f,selected:targets,revision,allowDelete:true,localTools,strictSelection});
   if(bound!==id||p.id!==id)return;
   drafts.delete(key());
   thread=res.thread;
   rememberImages(res,sentAttachments);
   if(images.length)quickUntil=performance.now()+200;
   if(m==='direct'||m==='instant')autos.set(res.turn,res.thread);
   attachments=[];if(prompt.value.trim()===input)prompt.value='';
   delete flow.dataset.rendered
  }finally{
   sending=false;context();
   if(bound===id)await refresh()
  }
 }
 async function stop(){
  const task=row();sending=true;context();
  try{await call('stop',{turn:task.key})}
  finally{sending=false;await refresh()}
 }
 async function retry(task,fast){
  const id=bound,target=thread;
  if(loading||sending||committing||busy||reading)return;
  const files=turnImages.get(task.key)?.files||[];
  if(task.hadPhoto&&!files.length)throw Error('本轮原图已不在当前页面，请取回需求并重新附图。');
  sending=true;context();
  try{
   if((dirty||activeProject!==id)&&!await save())return;
   if(p.id!==id||bound!==id||thread!==target||dirty)return;
   ++serial;clearTimeout(timer);
   const revision=live.revision;
   const res=await call(fast?'retryFast':'retry',{turn:task.key,revision,localTools:tools.checked&&data.cli,
    images:files.map(a=>a.png)});
   if(bound!==id)return;
   rememberImages(res,files);
   if(task.mode!=='review'&&task.mode!=='ancient')autos.set(res.turn,res.thread)
  }finally{
   sending=false;
   if(bound===id)await refresh()
  }
 }
 async function remove(route,target=thread,turnKey){
  if(sending||reading||committing)return;
  const id=bound,all=route==='clearAll';
  ++serial;clearTimeout(timer);sending=true;context();
  try{
   const result=await call(route,{thread:target,turnKey});
   if(all){
    for(const k of drafts.keys())if(k.startsWith(id+'/'))drafts.delete(k)
   }else if(!result.thread)drafts.delete(id+'/'+target);
   if(bound!==id)return;
   for(const [k,entry] of turnImages)
    if(all||entry.thread===target&&(!turnKey||k===turnKey))turnImages.delete(k);
   if(all)autos.clear();
   else if(turnKey)autos.delete(turnKey);
   else for(const [turn,owner] of autos)if(owner===target)autos.delete(turn);
   if(all||target===thread&&!result.thread){
    thread='';restore();flow.innerHTML='';delete flow.dataset.rendered
   }
   popup(null)
  }finally{
   sending=false;
   if(bound===id)await refresh()
  }
 }
 function jump(e){
  if(e.kind==='ancient'||e.kind==='template'){ancientHall.openAct(e.kind==='template'?+e.id[7]:+e.id);return go('ancients')}
  if(e.field?.startsWith('ancientScenes.')){ancientHall.openAct(+e.field.split('.')[1]);return go('ancients')}
  if(e.field==='$delete'||e.kind==='project'||e.kind==='power')return go('settings');
  if(e.kind==='framework')return focusFramework(e.id);
  const index=p.items.findIndex(i=>i.id===e.id&&i.kind===e.kind);
  if(index<0)return say('该对象已不在当前工程中',true);
  go(e.kind,index)
 }
 async function commit(target,turn,undo){
  if(committing||sending||busy||modal.open||media.open||live.uploading)return say('请先完成当前操作');
  const locked=[$('#top'),$('aside'),$('#main')];
  committing=true;context();
  const id=p.id;
  try{
   if((dirty||activeProject!==id)&&!await save())return;
   if(p.id!==id||bound!==id)return;
   say(undo?'正在撤销本轮…':'正在合并，有其他更新时将重新验证…');
   if(dirty||modal.open||busy)return;
   const screen=p,revision=live.revision;
   writing=true;locked.forEach(el=>el.inert=true);
   let next=await call(undo?'undo':'apply',{thread:target,turn,revision});
   if(live.revision!==revision)next=await api('projectSync',{id,revision:live.revision});
   if(p!==screen||p.id!==id)return;
   if(next.project)live.mergeIncoming(next,undo?'助手已撤销':'助手已写入',undo);
   if(!undo&&thread===target&&mode==='ancient')mode='direct';
   say(undo?'已撤销本轮，保留其他修改':'已写入工程并刷新画面')
  }finally{
   committing=false;writing=false;locked.forEach(el=>el.inert=false);
   await refresh()
  }
 }
 async function click(b){
  const d=b.dataset;
  if(b.id==='taskMore')return popup(menu.hidden?menu:null);
  if(b.id==='taskHistory')return popup(list.hidden?list:null);
  popup(null);
  switch(b.id){
   case 'taskAutoDeploy':
    b.setAttribute('aria-busy','true');b.disabled=true;
    try{
     await api('codex/preference',{id:data.profileId,autoDeploy:!data.autoDeploy});
     await refresh()
    }finally{b.removeAttribute('aria-busy');context()}
    return;
   case 'taskNew':return fresh();
   case 'taskClear':return remove('clearAll');
   case 'taskFold':return fold(panel.classList.contains('mini'));
   case 'taskModel':fold(true);return workshopAI.settings();
   case 'taskReference':reference=null;return context();
   case 'taskContext':if(pin)pin='';else updateBatch(chosen(),false);return context();
   case 'taskAncient':return ancient();
   case 'taskFastRetry':return retry(row(),true);
   case 'taskSend':return send()
  }
  if(d.thread)return choose(d.thread);
  if(d.delete)return remove('delete',d.delete);
  if(d.turnDelete)return remove('deleteTurn',thread,d.turnDelete);
  const article=b.closest('article');
  if(!article||loading)return;
  const t=data.turns[article.dataset.turnIndex];
  if('replaceLocked' in d)return quickReplace(true);
  if('apply' in d||'undo' in d)return commit(thread,t.key,'undo' in d);
  if('discard' in d){await call('discard',{turn:t.key});return refresh()}
  if('jump' in d)return jump(t.edits[d.jump]);
  if('fast' in d||'retry' in d)return retry(t,'fast' in d);
  if('modelSettings' in d)return workshopAI.settings();
  if('draft' in d&&!sending&&!reading){
   prompt.value=t.text;
   if(t.hadPhoto&&!attachments.length){
    const files=turnImages.get(t.key)?.files;
    if(files)attachments=files.slice();
    else say('本轮原图已不在当前页面，请重新附图。')
   }
   fold(true)
  }
 }
 desk.addEventListener('click',e=>{
  const button=e.target.closest('button');
  if(button)click(button).catch(report)
 });
 menu.onchange=e=>{
  if(e.target.name==='taskMode')mode=e.target.value;
  popup(null);fold(true)
 };
 document.addEventListener('click',e=>{
  if(e.target.closest('#aiToggle'))return fold(panel.dataset.expanded!=='true');
  if(!e.target.closest('#taskMenu,#taskList,#taskHistory,#taskMore'))popup(null)
 });
 document.addEventListener('keydown',e=>{
  if(modal.open||media.open||$('#imageDesk').open||e.isComposing)return;
  if(e.ctrlKey&&e.key.toLowerCase()==='j'){e.preventDefault();fresh().catch(report);return}
  if(e.ctrlKey&&e.key.toLowerCase()==='k'){e.preventDefault();fold(true);return}
  if(e.key==='Escape'){
   if(!menu.hidden||!list.hidden)popup(null);
   else if(!$('#aiSettings').hidden)workshopAI.close();
   else if(panel.contains(e.target))fold(false);
   return
  }
  if(e.target===prompt&&e.key==='Enter'&&!e.shiftKey){
   e.preventDefault();if(!e.repeat&&row()?.state!=='running')send().catch(report)
  }
 });
 prompt.onfocus=()=>{if(panel.dataset.expanded!=='true')fold(true)};
 async function refer(model){
  if(!attachments.length)await fresh();
  reference=model;
  if(!prompt.value.trim()){
   prompt.value='参考「'+(model.zh||model.name)+'」的机制，创作一个新的'+(labels[model.kind]||'玩法')+'，使用原创名称和效果。'+(model.kind==='event'?'给出出现条件、各个选项的代价与奖励，并保留安全出口。':'')
  }
  context();prompt.focus()
 }
 const media=document.createElement('dialog');
 media.id='taskMediaBox';document.body.append(media);
 const tray=$('#taskAttachments'),picker=$('#taskFile'),attach=$('#taskAttach'),gallery=$('#taskPhoto');
 const mediaBtn=$('#taskMedia');
 const fieldNames=['图标','立绘','背景','对话框'];
 const isGift=i=>i?.kind==='relic'&&/^Ancient[123]_/.test(i.id);
 const preview=a=>'<img alt="'+H(a.label)+'" src="data:image/png;base64,'+a.png+'" draggable="false">';
 const promptHint=prompt.placeholder;
 let previous=null;
 function refreshMedia(){
  if(previous!==attachments){
   tray.hidden=!attachments.length;
   tray.innerHTML=attachments.map((a,n)=>{
    const size=imageDesk.dimensions(a.png);
    const label=a.arrange?' · 第'+a.arrange+'章':a.slot!==undefined?' · '+fieldNames[a.slot]:'';
    return '<figure role="listitem" title="'+H(a.label)+'"><img alt="'+H(a.label)+'" draggable="false"><figcaption>图'+(n+1)+label+
     '<small>'+size+'</small></figcaption><button type="button" data-unattach="'+n+'" aria-label="移除图'+(n+1)+'">×</button></figure>'
   }).join('');
   tray.querySelectorAll('img').forEach((img,n)=>img.src='data:image/png;base64,'+attachments[n].png);
   tray.scrollLeft=tray.scrollWidth;
   previous=attachments
  }
  mediaBtn.disabled=reading||sending;
  gallery.disabled=attach.disabled=reading||sending||attachments.length>=6;
  for(const button of tray.querySelectorAll('button'))button.disabled=reading||sending;
  $('#taskContext').classList.toggle('pinned',!!pin);
  prompt.placeholder=pinned()?'正在改「'+pinned().zh+'」 · 直接丢图更换图标，或输入具体需求':attachments.length?
   '直接发送以自动适配，或输入“参考图1制作独立图标并替换”…':promptHint
 }
 function attachPhoto(png,label,arrange){
  if(sending||reading)throw Error('正在读写，请稍后附图。');
  if(attachments.length>=6)throw Error('每轮最多附 6 张图片。');
  attachments=attachments.concat({png,label,arrange});
  fold(true);return true
 }
 async function addFiles(files){
  if(!files.length)return;
  if(sending||reading)throw Error('正在读写，请稍后附图。');
  if(attachments.length+files.length>6)throw Error('每轮最多附 6 张图片。');
  const scope=key();
  reading=true;fold(true);
  let submit=false;
  try{
   // Decode one at a time to bound peak memory and keep the exact selection order.
   const additions=[];
   for(const file of files)additions.push({png:await imageDesk.normalize(file),label:file.name||'粘贴的图片'});
   if(key()!==scope)return;
   attachments=attachments.concat(additions);submit=sendAfterRead
  }finally{
   sendAfterRead=reading=false;context()
  }
  if(submit)await send()
 }
 attach.onclick=()=>picker.click();
 gallery.onclick=()=>imageDesk.open('assistant');
 picker.onchange=()=>{addFiles([...picker.files]).catch(report);picker.value=''};
 tray.onclick=e=>{
  const b=e.target.closest('[data-unattach]');
  if(!b||sending||reading)return;
  attachments=attachments.filter((a,n)=>n!==+b.dataset.unattach);
  context();prompt.focus()
 };
 panel.addEventListener('dragover',e=>{
  if(!e.dataTransfer.types.includes('Files'))return;
  e.preventDefault();e.stopPropagation();
  e.dataTransfer.dropEffect='copy';
  panel.classList.add('overFiles')
 });
 panel.addEventListener('dragleave',e=>{if(!panel.contains(e.relatedTarget))panel.classList.remove('overFiles')});
 panel.addEventListener('drop',e=>{
  if(!e.dataTransfer.files.length)return;
  e.preventDefault();e.stopPropagation();panel.classList.remove('overFiles');
  addFiles([...e.dataTransfer.files]).catch(report)
 });
 prompt.addEventListener('paste',e=>{
  const files=[...e.clipboardData.files];
  if(!files.length)return;
  e.preventDefault();e.stopPropagation();
  addFiles(files).catch(report)
 });
 async function artTarget(id){
  if(sending||reading||media.open)throw Error('正在提交，请稍后选择。');
  pin=id;live.select(id);fold(true)
 }
 function manageMedia(){
  const list=p.items.filter(i=>['card','event','potion','relic','character','monster'].includes(i.kind));

  const first=attachments[0],target=pinned()||list.find(i=>i.id===first?.item)||list.find(i=>i===current())||live.target()||list[0];
  let act=Number(first?.act||(target&&isGift(target)?target.id[7]:1)),id=target?.id||'';
  let temp=attachments.filter(a=>a.slot!==undefined);
  const queue=attachments.filter(a=>a.slot===undefined);
  media.innerHTML='<div class="lvDialogHead"><h2>素材附图</h2><button id="tmClose" aria-label="取消">×</button></div>'+
    '<div class="lvDialogHead"><select id="tmAct" aria-label="场景章节">'+[1,2,3].map(n=>option(n,'第'+'一二三'[n-1]+'章',act===n)).join('')+'</select>'+
    '<select id="tmGift" aria-label="图片目标"></select></div>'+
    '<div class="lvSlots"></div><input type="file" id="tmFile" hidden accept="image/png,image/jpeg,image/bmp,image/webp,image/gif">'+
    '<p>图标对应所选条目，立绘、背景和对话框对应整章。与已附图片合计最多 6 张。</p>'+
    '<div class="lvDialogHead"><small id="tmHint" role="status">添加后点发送，可同时输入效果改动。</small><button type="button" class="primary" id="tmDone">添加到本栏</button></div>';
  const slots=media.querySelector('.lvSlots'),picker=$('#tmFile'),gift=$('#tmGift'),acts=$('#tmAct'),done=$('#tmDone');
  function drawMedia(){
   gift.innerHTML=list.filter(i=>!isGift(i)||+i.id[7]===act).map(i=>option(i.id,i.zh+' · @'+i.id,id===i.id)).join('');
   id=gift.value;
   gift.disabled=!!temp.length||reading;acts.disabled=!!temp.length||reading;done.disabled=reading;
   slots.innerHTML=fieldNames.map((name,n)=>{
    const a=temp.find(a=>a.slot===n);
    return '<div class="lvSlot"><button type="button" data-slot="'+n+'" '+(reading||(!n&&!id)?'disabled':'')+'>'+
     (a?preview(a):icon('image'))+'<b>'+name+'</b><small>'+(a?'重新选择':'＋ 图片')+'</small></button>'+
     (a?'<button data-clear="'+n+'" title="移除'+name+'">×</button>':'')+'</div>'
   }).join('');
   $('#tmHint').textContent=reading?'正在读取图片…':temp.length?'已添加 '+temp.length+' 张，移除全部后可换目标。':id?'添加后点发送，可同时输入效果改动。':'该章没有已加入的奖励。'
  }
  async function add(slot,files){
   if(reading||(!slot&&!id))return;
   reading=true;drawMedia();
   try{
    if(files.length!==1)throw Error('每个位置请放入一张图片。');
    const png=await imageDesk.normalize(files[0]);
    const name=list.find(i=>i.id===id)?.zh||'';
    const label=(slot?'第'+'一二三'[act-1]+'章先古':name)+fieldNames[slot];
    temp=temp.filter(a=>a.slot!==slot).concat({slot,act,item:slot?'':id,name,label,png}).sort((a,b)=>a.slot-b.slot)
   }finally{reading=false;drawMedia()}
  }
  acts.onchange=()=>{act=Number(acts.value);drawMedia()};
  gift.onchange=()=>{id=gift.value};
  slots.onclick=e=>{
   const b=e.target.closest('button');if(!b||reading)return;
   if(b.dataset.clear!==undefined){temp=temp.filter(a=>a.slot!==+b.dataset.clear);return drawMedia()}
   picker.dataset.slot=b.dataset.slot;picker.value='';picker.click()
  };
  picker.onchange=()=>{if(picker.files.length)add(+picker.dataset.slot,[...picker.files]).catch(e=>$('#tmHint').textContent=e.message)};
  slots.ondragover=e=>e.preventDefault();
  slots.ondrop=e=>{
   e.preventDefault();
   const slot=e.target.closest('[data-slot]');
   if(slot)add(+slot.dataset.slot,[...e.dataTransfer.files]).catch(err=>$('#tmHint').textContent=err.message)
  };
  media.oncancel=e=>{if(reading)e.preventDefault()};
  $('#tmClose').onclick=()=>{if(!reading)media.close()};
  done.onclick=()=>{
   if(queue.length+temp.length>6){$('#tmHint').textContent='每轮最多附 6 张图片。';return}
   attachments=queue.concat(temp);
   if(temp.length){
    pin=list.some(i=>i.id===id&&isGift(i))?id:'';if(pin)live.select(id);
    if(!['direct','review','instant'].includes(mode))mode='direct'
   }
   media.close();context();prompt.focus()
  };
  drawMedia();media.showModal()
 }
 mediaBtn.onclick=manageMedia;
 function invalidated(){
  delete flow.dataset.rendered;
  if(!committing&&!receiving&&bound)refresh().catch(report)
 }
 if(p)sync();
 return {attachPhoto,sync,prefill,batch,reference:refer,artTarget,invalidated,get writing(){return writing},get committing(){return committing},
  get awaitingResult(){return autos.size>0},get transferring(){return sending||committing},
  get sending(){return sending||reading||media.open},
  get hasDraft(){
   return reading||!!attachments.length||!!prompt.value.trim()||[...drafts].some(([id,draft])=>id!==key()&&(draft.text.trim()||draft.attachments.length))
  }
 }
})();
