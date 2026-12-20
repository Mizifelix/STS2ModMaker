'use strict';
window.taskDesk=(()=>{
 const panel=$('#assistant'),flow=$('#taskFlow'),list=$('#taskList'),desk=$('#taskDesk');
 const mode=$('#taskMode'),prompt=$('#taskPrompt'),remove=$('#taskDelete'),only=$('#taskSelected');
 const stateLabel={running:'进行中',pending:'待应用',applied:'已写入',undone:'已撤销',failed:'未完成',stopped:'已停止',discarded:'已放弃',answered:'已答复'};
 const modes={ancient:'先古预览',instant:'极速草稿',chat:'只聊天',direct:'直接修改',review:'先预览'};
 const ideas=[
  ['chat','讨论平衡','根据当前工程分析这张牌的费用、升级收益和搭配，只讨论，不修改。'],
  ['instant','改当前卡牌 · 0 token','把这张牌改为2费，升级后1费'],
  ['instant','批量造物 · 0 token','新增卡 霜斩 1费 造成8点伤害 获得4点格挡 抽1张牌\n新增事件 雨巷 获得30金币或离开'],
  ['review','批量绘制遗物图标','请为全部遗物分别生成原创图标，按名称和效果设计，透明背景，统一手绘风格。'],
  ['review','写共用框架','新增共用框架 CombatRules，封装一个按层数计算格挡的纯函数，给出卡牌调用示例。']
 ];
 const drafts=new Map(),autos=new Set();
 const active=()=>panel.classList.contains('taskView');
 const expanded=()=>panel.dataset.expanded==='true'&&!panel.classList.contains('mini');
 const call=(route,data={})=>api('codex/tasks/'+route,{id:bound,thread,...data});
 const button=(action,label,cls='thin')=>'<button class="'+cls+'" data-task="'+H(action)+'">'+H(label)+'</button>';
 let pin='',attachments=[],reading=false;
 const pinned=()=>p.items.find(i=>i.id===pin&&i.kind==='relic');
 const focus=()=>pinned()?{kind:'relic',id:pin}:activeFramework()?{kind:'framework',id:activeFramework()}:kinds.includes(page)&&current()?{kind:page,id:current().id}:null;
 const lanes=new Map();
 let lane=0,work=[],writing=false;
 const key=()=>bound+'/'+(thread||'draft-'+lane);
 function switchProject(id){
  if(!lanes.has(id))lanes.set(id,Array.from({length:4},()=>({id:'',focus:null})));
  work=lanes.get(id);lane=0;thread=work[0].id
 }
 function nextLane(){
  const free=work.findIndex((l,n)=>n!==lane&&!l.id&&!drafts.get(bound+'/draft-'+n)?.text&&!drafts.get(bound+'/draft-'+n)?.attachments.length);
  return free<0?(lane+1)%4:free
 }
 function drawLanes(){
  $('#taskLanes').innerHTML=work.map((l,n)=>{
   const entry=data.list.find(t=>t.thread===l.id),draft=drafts.get(bound+'/draft-'+n)?.text;
   const title=entry?.title||draft||'新任务';
   const state=entry?.state==='running'?(entry.seconds||0)+'s':entry?stateLabel[entry.state]:draft?'草稿':'空闲';
   return '<button data-task="lane:'+n+'" data-phase="'+H(entry?.state||'')+'" title="Ctrl+'+(n+1)+' · '+H(title)+'" aria-pressed="'+(lane===n)+'">'+(n+1)+' · '+H(state)+'　'+H(title)+'</button>'
  }).join('')
 }
 let bound='',thread='',reference=null,data=null,timer,serial=0,sending=false,committing=false,loading=false,started=false;
 $('#taskBrand').insertAdjacentHTML('afterbegin',icon('spark'));
 const row=()=>data?.list.find(t=>t.thread===thread);
 function stash(){drafts.set(key(),{text:prompt.value,mode:mode.value,reference,selected:only.checked,pin,attachments})}
 function restore(){
  const draft=drafts.get(key());
  pin=draft?.pin||'';attachments=draft?.attachments||[];
  reference=draft?.reference||null;only.checked=!!draft?.selected;
  prompt.value=draft?.text||'';mode.value=draft?.mode||data?.list.find(t=>t.thread===thread)?.mode||'direct';
  remove.checked=false
 }
 function context(){
  const ref=focus(),count=chosen().length;
  if(!count)only.checked=false;
  $('#taskSelectedLabel').hidden=!count;
  $('#taskDeleteLabel').hidden=['instant','chat','ancient'].includes(mode.value);
  if($('#taskDeleteLabel').hidden)remove.checked=false;
  refreshMedia();
  const title=pin?'锁定 · '+(pinned()?.zh||'对象已移除'):only.checked?'限定 '+count+' 项':!ref?'全工程 · '+p.name:'全工程 · '+(ref.kind==='framework'?frameworkFile(ref.id):labels[ref.kind]+' · '+(current().zh||ref.id));
  $('#taskContext').textContent=title;
  $('#taskContext').title=pin?'点击解除本栏的先古目标':title+(only.checked?'':' · 当前焦点作为上下文，允许跨条目协作');
  const task=row(),running=task?.state==='running',pending=task?.state==='pending';
  $('#taskReference').hidden=!reference;
  if(reference){$('#taskReference').textContent='参考 · '+(reference.zh||reference.name)+' ×';$('#taskReference').title=reference.full+' · 点击取消关联'}
  const note=mode.value==='ancient'?'本地预览 · 每章独立抽 3 · 仅明确应用后写入':running?'并行发送将另开任务':pending?'本轮待应用，发送将另开任务':mode.value==='instant'?'仅本地 · 0 token · 写入后请手动构建':mode.value==='chat'?'只回答，不改工程':mode.value==='review'?'检查差异后再写入':'本地优先 · 复杂任务交给 Codex';
  $('#taskNote').textContent=note;$('#taskNote').title=note;
  $('#taskSend').textContent=running||pending?'并行发送 ↑':'发送 ↑';
  $('#taskSend').disabled=loading||sending||reading||!data;
  $('#taskStop').hidden=!running;
  $('#taskNew').disabled=sending;
  $('#taskFold').textContent=expanded()?'收起任务 ↓':'展开任务 ↑';
  $('#taskOpen').setAttribute('aria-pressed',String(active()));
  if(!data)return;
  const pendingCount=data.list.filter(t=>t.state==='pending').length;
  $('#taskCount').textContent=data.running+' / '+data.limit+' 运行中'+(data.queued?' · 排队 '+data.queued:'')+(pendingCount?' · 待应用 '+pendingCount:'');
  $('#taskModel').textContent=aiModelName(data)+' · '+data.reasoningEffort+' ⚙';
  $('#taskOpen').innerHTML=icon('spark')+'Codex 多任务'+(data.running?' · '+data.running:'')
 }
 function renderTurns(){
  const turns=data.turns;
  if(!turns.length){
   delete flow.dataset.rendered;
   flow.innerHTML='<h3>想先做哪一部分？</h3><small>每个任务单独记住对话。极速草稿仅用本地规则；调用 Codex 时按需提供相关工程文本。素材附图只在本地使用，不传给模型。</small>'+
     '<div class="ideas">'+ideas.map(([m,title],i)=>button('idea:'+i,title)).join('')+'</div><small>Enter 发送　Shift+Enter 换行　Ctrl+J 新任务</small>';return
  }
  const stamp=thread+turns.length+turns.map(t=>t.state).join() +row().phase+row().seconds;
  if(flow.dataset.rendered===stamp)return;
  const html=turns.map((t,n)=>{
   const running=t.state==='running',pending=t.state==='pending';
   const reply=running?row().phase+' · '+(row().seconds||0)+' 秒':t.reply;
   const meta=[modes[t.mode],t.focus?.id,t.local?'本地规则':t.model,t.tokens!=null?t.tokens.toLocaleString()+' token':'',t.ms?(t.ms<1000?t.ms+' ms':(t.ms/1000).toFixed(1)+' 秒'):'',t.repairs?'修复 '+t.repairs+' 次':'',t.built?'编译通过':t.edits.length?'未编译':''].filter(Boolean).join(' · ');
   const detail=t.edits.map((e,i)=>{
    const label=e.id+' · '+({'$add':'新增','$delete':'删除',code:'框架源码'}[e.field]||e.field);
    const val=JSON.parse(e.value);
    const old=e.kind==='project'?p:e.kind==='power'?p.powers.find(x=>x.id===e.id):p.items.find(x=>x.kind===e.kind&&x.id===e.id);
    const before=e.field==='png'?(old?.png?'已设图标':'未设图标'):e.kind==='framework'?p.framework[e.id]:old?.[e.field];
    const show=v=>H(typeof v==='string'?v:JSON.stringify(v,(k,x)=>['png','portrait','background','dialogueBox','avatar'].includes(k)&&x?'[图片]':x,2));
    return '<div class="row">'+(e.field!=='$delete'&&t.state==='applied'?button('jump:'+n+':'+i,label):'<small>'+H(label)+'</small>')+'</div>'+
           (e.field==='$delete'?'':(pending&&before!==undefined?'<small>当前</small><pre>'+show(before)+'</pre><small>建议</small>':'')+'<pre>'+show(val)+'</pre>')
   }).join('');
   const preview=pending&&t.edits.some(e=>e.field==='png'||e.field.startsWith('motion.')||/^ancientScenes\.\d+\.(portrait|avatar|background|dialogueBox)$/.test(e.field))?'<div class="iconPreview" data-icons="'+H(t.key)+'"></div>':'';
   const acts=pending?button('apply:'+n,'应用到画面','thin primary')+button('discard:'+n,'放弃') :
     t.state==='applied'?button('undo:'+n,'撤销本轮')+button('jump:'+n+':0','查看改动') :
     ['failed','stopped','discarded'].includes(t.state)?button('retry:'+n,'取回需求'):'';
   return '<article class="aiMessage user"><div class="reply"><p>'+H(t.text)+'</p></div></article>'+
    '<article class="aiMessage '+t.state+'"><b class="speaker">'+(t.local?'本地':'Codex')+'</b><div class="reply"><p>'+H(reply)+'</p>'+(pending?imageDesk.swatch(t):'')+preview+
    (detail?'<details><summary>'+t.edits.length+' 处变更 · 查看内容</summary>'+detail+'</details>':'')+
    '<div class="aiActions"><span class="'+t.state+'">'+stateLabel[t.state]+'</span><small>'+H(meta)+'</small>'+acts+'</div></div></article>'
  }).join('');
  flow.innerHTML=html;flow.dataset.rendered=stamp;flow.scrollTop=flow.scrollHeight;
  const tray=flow.querySelector('[data-icons]');
  if(tray)call('iconPreview',{turn:tray.dataset.icons}).then(icons=>{
   if(!tray.isConnected)return;
   tray.innerHTML=icons.map(i=>'<figure><img src="data:image/png;base64,'+H(i.png)+'" alt="'+H(i.name)+'"><figcaption>'+H(i.name)+'</figcaption></figure>').join('')
  }).catch(e=>{if(tray.isConnected)report(e)})
 }
 function draw(){
  list.innerHTML=(!thread?'<button aria-pressed="true" data-task="new"><strong>新任务</strong><small>准备就绪</small></button>':'')+
    data.list.map(t=>'<button data-task="switch:'+t.thread+'" aria-pressed="'+(thread===t.thread)+'" data-state="'+t.state+'" title="'+H(t.title)+'"><strong>'+H(t.title)+'</strong><small>'+H(t.phase||stateLabel[t.state])+' · '+modes[t.mode]+'</small></button>').join('');
  drawLanes();renderTurns();context()
 }
 function schedule(){clearTimeout(timer);if(data?.list.some(t=>t.state==='running')||autos.size)timer=setTimeout(()=>refresh().catch(report),data.list.some(t=>t.state==='running'&&t.mode==='instant')?60:autos.size&&!data.list.some(t=>t.state==='running')?20:380)}
 async function refresh(){
  clearTimeout(timer);
  const seq=++serial;
  const result=await call('state');
  if(seq!==serial)return;
  data=result;loading=false;
  if(!work[0].initialized){
   work[0].initialized=true;
   const existing=data.list.filter(t=>['running','pending'].includes(t.state)).slice(0,4);
   existing.forEach((t,n)=>work[n].id=t.thread);
   if(!thread && existing.length && !prompt.value.trim()){
    thread=work[0].id;restore();if(existing[0].mode==='ancient')fold(true);return refresh()
   }
  }
  draw();
  for(const task of data.list){
   if(!autos.has(task.key)||task.state==='running'||committing||sending)continue;
   autos.delete(task.key);
   if(task.state!=='pending')continue;
   if(!active()||busy||dirty||modal.open||media.open||sending||activeProject!==bound||p.id!==bound||live.uploading){
    say('Codex 已生成方案，当前有其他操作，请稍后手动应用');continue
   }
   await commit(task.thread,task.key,false);
   return
  }
  schedule()
 }
 function sync(){
  if(!started){started=true;enter(false);return}
  if(bound!==p.id){
   ++serial;clearTimeout(timer);stash();bound=p.id;switchProject(bound);data=null;autos.clear();restore();list.innerHTML=flow.innerHTML='';delete flow.dataset.rendered;
   if(active())refresh().catch(report)
  }
  context()
 }
 function fold(open){
  panel.classList.remove('mini');
  workshopAI.openDock(open);
  context();
  if(open){prompt.focus({preventScroll:true});flow.scrollTop=flow.scrollHeight}
 }
 function enter(open=true){
  if(!p)return;
  panel.classList.add('taskView');sync();fold(open);
  refresh().catch(report)
 }
 function leave(){
  panel.classList.remove('taskView','mini');autos.clear();
  $('#taskOpen').setAttribute('aria-pressed','false')
 }
 async function choose(id,n=lane,restoreFocus=false){
  if(sending||reading||media.open)return;
  stash();work[lane].focus=focus();
  const known=id?work.findIndex(l=>l.id===id):-1;
  lane=known<0?n:known;
  if(work[lane].id!==id)work[lane].focus=null;
  work[lane].id=thread=id;
  restore();loading=true;delete flow.dataset.rendered;flow.innerHTML='';
  const dest=work[lane].focus;
  if(restoreFocus&&dest&&!pin&&!writing&&!modal.open)jump(dest);
  fold(true);await refresh()
 }
 async function fresh(){
  if(sending||reading||media.open)throw Error('正在提交或读图，请稍后再试。');
  if(!active())enter();
  const n=thread||prompt.value.trim()||attachments.length||pin?nextLane():lane;
  await choose('',n)
 }
 async function prefill(text,m){
  if(prompt.value.trim()||attachments.length){fold(true);return say('已保留当前草稿，请先发送或清空。')}
  await fresh();reference=null;mode.value=m;only.checked=false;remove.checked=false;
  prompt.value=text;fold(true);context();prompt.focus()
 }
 async function forward(text,m,limited,allow){
  await fresh();reference=null;mode.value=m;only.checked=limited;remove.checked=allow;
  prompt.value=text;context();await send()
 }
 async function ancient(){
  const existing=data.list.find(t=>t.mode==='ancient'&&t.state==='pending');
  if(existing && thread!==existing.thread)return choose(existing.thread);
  const saved=await call('ancient');
  await fresh();reference=null;mode.value='ancient';only.checked=false;
  prompt.value=saved||'一层：\n\n二层：\n\n三层：\n';
  context();prompt.focus();say(saved?'已恢复分章清单，可编辑后发送预览。':'每层按「名称：机制」逐行粘贴。')
 }
 async function sendPhoto(a){
  const project=p,id=p.id,task=thread,input=prompt.value.trim(),m=a.act?'review':'chat';
  const fork=['pending','running'].includes(row()?.state);
  const changed=()=>bound!==id||p.id!==id||thread!==task||attachments[0]!==a||prompt.value.trim()!==input;
  sending=true;fold(true);context();
  try{
   const {ticket,destination:d}=await api('codex/visionTarget',{});
   if(changed()||p!==project)return;
   if(!confirm('发送单张预览「'+a.label+'」和本次问题给 '+d.name+' / '+d.model+'？\n'+d.endpoint+
    '\n不带工程和历史。需要支持看图的模型，可能消耗额度。'+(a.act?'\n先保存工程，再预览第'+a.act+'章的开场分页、对话框底色及字色。':'\n只分析，不改工程。')))return;
   if(a.act&&(dirty||activeProject!==id)&&!await save())return;
   if(changed()||a.act&&dirty)return;
   const text=input||'请判断文字是否重叠，给出具体的构图、留白、文字安全区与配色建议。';
   const res=await call('send',{images:[],vision:{png:a.png,act:a.act,destination:ticket},reference:'',
    thread:fork?'':task,text,mode:m,page,focus:null,selected:[],project:p,allowDelete:false,localTools:false});
   if(bound!==id||p.id!==id)return;
   drafts.delete(key());
   if(fork)lane=nextLane();work[lane].id=thread=res.thread;work[lane].focus=null;mode.value=m;
   attachments=[];if(prompt.value.trim()===input)prompt.value='';
   delete flow.dataset.rendered;await refresh()
  }finally{sending=false;context();schedule()}
 }
 async function send(){
  if($('#taskSend').disabled)return;
  if(attachments[0]?.vision)return sendPhoto(attachments[0]);
  const input=prompt.value.trim();
  if(attachments.length&&(!['instant','direct','review'].includes(mode.value)||only.checked||remove.checked||reference))
   throw Error('带图修改请选择直接修改、极速草稿或先预览，取消勾选项、参考和删除许可。');
  if(pin&&!pinned())throw Error('本栏目标已移除。请点击目标名称解除，再选择新的遗物。');
  if(attachments.some(a=>a.item&&!p.items.some(i=>i.id===a.item)))throw Error('图标对应的条目已移除，请重新添加图片。');
  const text=[input,...attachments.map((a,n)=>(a.item?'@'+a.item+' 图标':a.label)+'换成图'+(n+1))].filter(Boolean).join('\n');
  if(!text)return;
  const images=attachments.map(a=>a.png);
  const id=p.id,project=p,f=focus(),view=page,task=thread,allowed=remove.checked;
  const m=mode.value==='direct' && /^(?:第)?[一二三123][层章幕](?:先古(?:事件|奖励)?)?\s*[:：]?\s*$/m.test(text) && !only.checked&&!allowed?'ancient':mode.value;
  const fork=['running','pending'].includes(row()?.state);
  const selected=only.checked?chosen().map(({kind,id})=>({kind,id})):[];
  sending=true;fold(true);context();
  try{
   if(m!=='chat'&&(dirty||activeProject!==id)&&!await save())return;
   if(bound!==id||p.id!==id||thread!==task||m==='chat'&&project!==p)return;
   const iconTicket=!images.length&&['direct','review'].includes(m)?await window.workshopAI.confirmIcons(id,text,f,selected):'';
   if(iconTicket===null||bound!==id||p.id!==id||thread!==task||m!=='chat'&&dirty)return;
   const res=await call('send',{images,iconTicket,thread:fork?'':task,reference:reference?.full||'',text,mode:m,page:view,focus:f,selected,project:p,allowDelete:allowed});
   if(bound!==id||p.id!==id)return;
   drafts.delete(key());
   if(fork){work[lane].focus=f;lane=nextLane()}
   work[lane].id=thread=res.thread;work[lane].focus=f;mode.value=m;
   if((m==='direct'||m==='instant')&&active())autos.add(res.turn);
   attachments=[];if(prompt.value.trim()===input)prompt.value='';
   remove.checked=false;delete flow.dataset.rendered;await refresh()
  }finally{sending=false;context();schedule()}
 }
 function jump(e){
  if(e.field?.startsWith('ancientScenes.')){ancientHall.openAct(+e.field.split('.')[1]);return go('ancients')}
  if(e.field==='$delete'||e.kind==='project'||e.kind==='power')return go('settings');
  if(e.kind==='framework')return focusFramework(e.id);
  const index=p.items.findIndex(i=>i.id===e.id&&i.kind===e.kind);
  if(index<0)return say('该对象已不在当前工程中',true);
  go(e.kind,index)
 }
 async function commit(target,turn,undo){
  if(committing||sending||busy||modal.open||media.open||live.uploading)return say('请先完成当前操作');
  if(dirty&&!confirm('先保存画面中的手动编辑，再尝试合并？同一字段冲突时将保留手动编辑。'))return;
  const locked=[$('#top'),$('aside'),$('#main')];
  committing=true;
  const id=p.id;
  try{
   if((dirty||activeProject!==id)&&!await save())return;
   if(p.id!==id||bound!==id)return;
   say(undo?'正在撤销本轮…':'正在合并，有其他更新时将重新验证…');
   const screen=JSON.stringify(p),revision=live.revision;
   await call(undo?'preundo':'preapply',{thread:target,turn,project:p,revision});
   if(p.id!==id||bound!==id||dirty||JSON.stringify(p)!==screen||modal.open||busy){
    say('验证时画面已更新，改动仍保留，请稍后手动合并');return
   }
   writing=true;locked.forEach(el=>el.inert=true);
   const next=await call(undo?'undo':'apply',{thread:target,turn,project:p,revision});
   if(p.id!==id||JSON.stringify(p)!==screen)throw Error('磁盘已写入，但画面同时变化。请先导出当前编辑，再重新打开工程。');
   live.accept(next,undo?'助手已撤销':'助手已写入',undo);
   say(undo?'已撤销本轮，保留其他修改':'已写入工程并刷新画面')
  }finally{
   committing=false;writing=false;locked.forEach(el=>el.inert=false);
   await refresh()
  }
 }
 async function trigger(action){
  const [cmd,a,b]=action.split(':');
  switch(cmd){
   case 'new':return fresh();
   case 'lane':return choose(work[+a].id,+a,true);
   case 'ancient':return ancient();
   case 'detach':reference=null;context();return;
   case 'switch':return choose(a);
   case 'fold':fold(!expanded());return;
   case 'min':fold(false);panel.classList.add('mini');context();return;
   case 'legacy':leave();workshopAI.openDock(true);return;
   case 'settings':leave();$('#aiPrefs').click();return;
   case 'framework':if(!committing)return focusFramework(activeFramework());return;
   case 'idea':mode.value=ideas[a][0];prompt.value=ideas[a][2];context();prompt.focus();return;
   case 'send':return send();
   case 'stop':await call('stop',{turn:row().key});return refresh();
   case 'apply':case 'undo':return commit(thread,data.turns[a].key,cmd==='undo');
   case 'discard':await call('discard',{turn:data.turns[a].key});return refresh();
   case 'jump':return jump(data.turns[a].edits[b]);
   case 'retry':prompt.value=data.turns[a].text;prompt.focus();return
  }
 }
 $('#taskOpen').onclick=()=>enter();
 desk.addEventListener('click',e=>{const btn=e.target.closest('[data-task]');if(btn)trigger(btn.dataset.task).catch(report)});
 mode.onchange=only.onchange=context;
 document.addEventListener('keydown',e=>{
  if(modal.open||media.open||$('#imageDesk').open||e.isComposing)return;
  if(e.ctrlKey&&e.key.toLowerCase()==='j'){
   e.preventDefault();fresh().catch(report);return
  }
  if(!active())return;
  if(e.ctrlKey&&/^[1-4]$/.test(e.key)){
   e.preventDefault();const n=Number(e.key)-1;choose(work[n].id,n,true).catch(report);return
  }
  if(e.ctrlKey&&e.key.toLowerCase()==='k'){e.preventDefault();fold(true);return}
  if(e.key==='Escape'){e.preventDefault();fold(false);return}
  if(e.target===prompt&&e.key==='Enter'&&!e.shiftKey){e.preventDefault();send().catch(report)}
 });
 if(p)sync();
 async function refer(model){
  if(!active())enter();
  await fresh();
  reference=model;only.checked=false;
  if(!prompt.value.trim()){
   mode.value='review';
   prompt.value='参考「'+(model.zh||model.name)+'」的机制，创作一个新的'+(labels[model.kind]||'玩法')+'，使用原创名称和效果。'+(model.kind==='event'?'给出出现条件、各个选项的代价与奖励，并保留安全出口。':'')
  }
  context();prompt.focus()
 }
 const media=document.createElement('dialog');
 media.id='taskMediaBox';document.body.append(media);
 $('#taskMode').insertAdjacentHTML('afterend','<button id="taskMedia" type="button" class="thin" title="本栏添加先古图标、立绘、背景或对话框 PNG"></button>');
 const mediaBtn=$('#taskMedia');
 const viewBtn=document.createElement('button');
 viewBtn.id='taskPhoto';viewBtn.type='button';viewBtn.className='thin';viewBtn.textContent='图库 · 看图';
 viewBtn.title='选图或粘贴 · 聊天看图 / 先古排版配色';
 mediaBtn.after(viewBtn);
 viewBtn.onclick=()=>imageDesk.open('chat');
 function attachPhoto(png,label,act){
  if(sending||committing||reading||loading||busy)throw Error('正在读写，请稍后附图。');
  if(attachments.length&&!confirm('用这张看图预览替换本栏已有附图？'))return false;
  if(!active())enter();
  pin='';reference=null;attachments=[{vision:true,png,label,act}];
  fold(true);context();return true
 }
 const fieldNames=['图标','立绘','背景','对话框'];
 const isGift=i=>i?.kind==='relic'&&/^Ancient[123]_/.test(i.id);
 const preview=a=>'<img alt="'+H(a.label)+'" src="data:image/png;base64,'+H(a.png)+'">';
 const promptHint=prompt.placeholder;
 let previous=null;
 function refreshMedia(){
  if(previous!==attachments){
   const photo=attachments[0]?.vision?attachments[0]:null;
   viewBtn.textContent=photo?'换图':'图库 · 看图';
   mediaBtn.innerHTML=photo?preview(photo)+(photo.act?' 第'+photo.act+'章排版 ×':' 仅看图 ×'):attachments.length?attachments.map(preview).join('')+' '+attachments.length+'/4':icon('image')+'素材附图';
   previous=attachments
  }
  mediaBtn.disabled=sending||reading;
  $('#taskContext').classList.toggle('pinned',!!pin);
  prompt.placeholder=pinned()?'正在改「'+pinned().zh+'」 · 例如：改名为晨星。点「素材附图」可一起更换图标、立绘、背景和对话框。':promptHint
 }
 $('#taskContext').onclick=()=>{pin='';context()};
 async function artTarget(id){
  if(sending||reading||media.open)throw Error('正在提交，请稍后选择。');
  if(!active())enter();
  if(attachments.length&&pin!==id)throw Error('本栏已有附图，请先发送或切到空白任务栏。');
  if(only.checked||remove.checked||reference)throw Error('请取消本栏的目标限制、删除或参考，再选择先古。');
  if(!prompt.value.trim())mode.value='direct';
  pin=id;live.select(id);fold(true);refreshMedia();prompt.focus()
 }
 function manageMedia(){
  const list=p.items.filter(i=>['card','event','potion','relic','character','monster'].includes(i.kind));

  const first=attachments[0],target=pinned()||list.find(i=>i.id===first?.item)||list.find(i=>i===current())||live.target()||list[0];
  let act=Number(first?.act||(target&&isGift(target)?target.id[7]:1)),id=target?.id||'';
  let temp=attachments.slice();
  media.innerHTML='<div class="lvDialogHead"><h2>素材附图</h2><button id="tmClose" aria-label="取消">×</button></div>'+
    '<div class="lvDialogHead"><select id="tmAct" aria-label="场景章节">'+[1,2,3].map(n=>option(n,'第'+'一二三'[n-1]+'章',act===n)).join('')+'</select>'+
    '<select id="tmGift" aria-label="图片目标"></select></div>'+
    '<div class="lvSlots"></div><input type="file" id="tmFile" hidden accept="image/png,.png">'+
    '<p>点选或拖入 PNG · 每张最多 24 MB。图标对应所选条目，立绘、背景和对话框对应整章。图片只在本地处理。</p>'+
    '<div class="lvDialogHead"><small id="tmHint" role="status">添加后点发送，可同时输入效果改动。</small><button type="button" class="primary" id="tmDone">添加到本栏</button></div>';
  const slots=media.querySelector('.lvSlots'),picker=$('#tmFile'),gift=$('#tmGift'),acts=$('#tmAct'),done=$('#tmDone');
  function drawMedia(){
   gift.innerHTML=list.filter(i=>!isGift(i)||+i.id[7]===act).map(i=>option(i.id,i.zh+' · @'+i.id,id===i.id)).join('');
   id=gift.value;
   gift.disabled=!!temp.length||reading;acts.disabled=!!temp.length||reading;done.disabled=reading;
   slots.innerHTML=fieldNames.map((name,n)=>{
    const a=temp.find(a=>a.slot===n);
    return '<div class="lvSlot"><button type="button" data-slot="'+n+'" '+(reading||(!n&&!id)?'disabled':'')+'>'+
     (a?preview(a):icon('image'))+'<b>'+name+'</b><small>'+(a?'重新选择':'＋ PNG')+'</small></button>'+
     (a?'<button data-clear="'+n+'" title="移除'+name+'">×</button>':'')+'</div>'
   }).join('');
   $('#tmHint').textContent=reading?'正在检查 PNG…':temp.length?'已添加 '+temp.length+' 张，移除全部后可换目标。':id?'添加后点发送，可同时输入效果改动。':'该章没有已加入的奖励。'
  }
  async function add(slot,files){
   if(reading||(!slot&&!id))return;
   reading=true;drawMedia();
   try{
    const png=await ancientStudio.readPng(files);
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
   attachments=temp;
   if(temp.length){
    pin=list.some(i=>i.id===id&&isGift(i))?id:'';if(pin)live.select(id);
    if(!['direct','review','instant'].includes(mode.value))mode.value='direct'
   }
   media.close();context();prompt.focus()
  };
  drawMedia();media.showModal()
 }
 mediaBtn.onclick=()=>{
  if(!attachments[0]?.vision)return manageMedia();
  attachments=[];context()
 };
 function invalidated(){
  delete flow.dataset.rendered;
  if(active()&&!committing)refresh().catch(report)
 }
 return {attachPhoto,sync,leave,prefill,forward,reference:refer,artTarget,invalidated,get writing(){return writing},get committing(){return committing},
  get sending(){return sending||reading||media.open},
  get hasDraft(){
   return reading||!!attachments.length||!!prompt.value.trim()||[...drafts].some(([id,draft])=>id!==key()&&(draft.text.trim()||draft.attachments.length))
  }
 }
})();
