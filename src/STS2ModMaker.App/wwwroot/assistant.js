'use strict';
window.workshopAI=(()=>{
 const panel=$('#assistant'),feed=$('#aiFeed'),settingsBox=$('#aiSettings'),draft=$('#aiPrompt'),send=$('#aiSend');
 const connector=$('#aiConnection'),effort=$('#aiEffort'),scope=$('#aiScope'),autonomy=$('#aiAutonomy'),hint=$('#aiHint');
 const tiers=['low','medium','high','xhigh','ultra','max'];
 const tierName=t=>t==='none'?'默认':({low:'极速',medium:'均衡',high:'深度',xhigh:'强力',ultra:'超深',max:'极致'}[t]||'')+(advanced?' ('+t+')':'');
 const displayName=x=>!advanced&&x.id==='local'?'本机助手':x.name;
 let probe=0,checking=false,catalog,switching=false;
 const usable=()=>connected||!!settings&&settings.protocol!=='codex-cli'&&(settings.hasApiKey||['127.0.0.1','localhost','[::1]'].includes(new URL(settings.baseUrl).hostname));
 const picker=$('#aiProfile');
 async function confirmIcons(id,text,focus,selected,all=false){
  if(!/图标|配图|图案|换图|改图|生图|图片|画图|贴图|icon|绘制|重绘/i.test(text))return '';
  const {plan}=await call('iconPlan',{id,text,focus:focus||null,selected,all});
  if(!plan)return '';
  const n=plan.names.length,names=plan.names.slice(0,30).join('、')+(n>30?'…':'');
  return confirm('生成 '+n+' 张遗物图标？\n\n'+names+'\n\n方案：'+plan.provider+
    '\n将把要求和每件遗物的名称、效果分别交给生图服务，不发送原图或代码。'+
    '\n仅替换图标（已有自定义图 '+plan.existing+' 件），不修改机制。'+
    '\n预计调用 '+n+' 次，可能消耗额度或单独计费。整批成功后才提交，停止或失败也可能产生费用。')?plan.ticket:null
 }
 const eventRequest=text=>/^(?:新增|新建|添加|创建|制作)(?:一个)?事件/.test(text.trim());
 const timedOut=m=>m.failed&&/超时|CLI\s*超过\s*\d+\s*秒/.test(m.text);
 const ideas=[
  ['card','每次打出，伤害 +1','新增变量卡 晶锋 1费 自定义变量 Bonus 基础3 升级+2，造成Bonus点伤害，每次打出伤害+1'],
  ['spark','易伤金光 · 斩杀回能','把勾选的卡牌和遗物统一加上前后置逻辑：攻击牌遇到易伤目标时金光增伤，斩杀后回 1 费抽 1 张。由你自由判断遗物如何配合与平衡。'],
  ['event','赌上生命的三选一事件','在密林加入一个三选一事件，支付生命换取随机遗物、花费金币升级卡牌，或安全离开。请补齐分支、条件和中英文文案。'],
  ['image','批量绘制遗物图标','请为全部遗物分别生成原创图标，按各自的名称和效果设计，透明背景，统一手绘风格。'],
  ['monster','双阶段敌人与专属遭遇战','设计一个双阶段敌人和配套的精英遭遇战。首回合格挡，随后加权交替攻击和施加虚弱，低于半血后增强连击。']
 ];
 let settings=null,connected=false,offline=false,job=null,locking=false,chat={messages:[]},bound='',timer,sequence=0,problemCount=0;
 const running=()=>locking||!!job?.running;
 const action=(a,title,cls='thin')=>`<button data-ai="${H(a)}" class="${cls}">${H(title)}</button>`;
 const call=(route,data={})=>api('codex/'+route,data);
 const toggleHint=text=>{hint.textContent=text;hint.hidden=!text};
 const target=()=>kinds.includes(page)?current():null;
 const setOptions=(v,protocol)=>(protocol==='codex-cli'?[...tiers,'none']:['none',...tiers]).map(t=>option(t,tierName(t),t===v).replace('<option','<option title="'+t+'"')).join('');
 const setContext=()=>{
  let item=target();
  const selected=chosen();
  if(!selected.length&&scopeMode==='selected')scopeMode='active';
  const modes={active:item?'全工程 · 聚焦 '+(item.zh||item.id):'全工程 · 自动关联',
    ...(selected.length?{selected:'仅限已选 · '+selected.length+' 项'}:{}),all:'全工程 · 逐项分析',none:'不关联条目'};
  const caption=modes[scopeMode];
  if(scope.dataset.key!==JSON.stringify(modes)||scope.value!==scopeMode){
   scope.innerHTML=Object.entries(modes).map(([v,name])=>option(v,name,v===scopeMode)).join('');
   scope.dataset.key=JSON.stringify(modes)
  }
  scope.disabled=running();
  scope.title=scopeMode==='selected'?selected.map(i=>labels[i.kind]+' · '+(i.zh||i.id)).join('\n'):caption+' · 当前焦点只用于理解指代，可跨条目修改。删除需单独授权，生图发送前确认。';
  $('#aiTarget').textContent=caption;
  $('.aiLink').dataset.mode=scopeMode;
  $('#aiClearBatch').hidden=scopeMode!=='selected';
  $('#aiClearBatch').disabled=running();
  autonomy.disabled=!settings||running()||switching;
  const free=settings?.gptAutonomy!==false;
  autonomy.textContent=free?(advanced?'GPT 自主判断':'智能判断'):(advanced?'允许本地快模':'简单指令优先');
  autonomy.setAttribute('aria-pressed',String(free));
  panel.dataset.batch=String(scopeMode==='selected'||scopeMode==='all');
  const jumpArt=$('#aiArt');jumpArt.hidden=!$('#artwork')&&(advanced||!pillars.includes(page));
  if(!jumpArt.hidden)jumpArt.innerHTML=icon('image')+'<span>'+H(item.zh||item.id)+' · 换图</span>';
 };
 scope.onchange=()=>{scopeMode=scope.value;setContext()};
 let ticker,started;
 function controls(){
  const working=running();
  panel.dataset.busy=String(working);
  send.disabled=!working&&((!usable()&&!eventRequest(draft.value))||busy||switching);
  const watchFace=$('#aiTimer');
  if(working&&!ticker){
   started=performance.now();watchFace.hidden=false;watchFace.textContent='0.0 秒';
   ticker=setInterval(()=>watchFace.textContent=((performance.now()-started)/1000).toFixed(1)+' 秒',100)
  }else if(!working&&ticker){clearInterval(ticker);ticker=null;watchFace.hidden=true}
  send.innerHTML=working?'■ 停止':'✦ 发送生成';send.classList.toggle('stop',working);
  draft.disabled=locking;
  draft.placeholder=working?'继续输入按 Enter 并行发送 · 点停止只取消原任务':'描述你想做的玩法，也可粘贴分章清单或批量卡牌…';effort.disabled=picker.disabled=!settings||working||switching||!settingsBox.hidden;
  $('#aiDelete').disabled=working;
  panel.querySelectorAll('[data-ai="settings"],[data-ai="clear"],[data-ai^="undo:"],[data-ai^="retry:"],[data-ai^="recover:"],[data-ai="deploy"],[data-ai="art"]').forEach(b=>b.disabled=working||switching);
  if($('#projects'))$('#projects').disabled=locking;
  const tip=$('#aiProgress');tip.hidden=!working;
  const phase=job?.phase||'准备当前工程…';
  tip.querySelector('b').textContent=advanced?phase:phase.replaceAll('Codex','助手').replaceAll('DLL','模组').replaceAll(' API','资料');
  const waiting=job?.running&&settings?.protocol==='codex-cli'&&/正在生成结构化变更|正在分析 .*项/.test(phase);
  tip.querySelector('small').textContent=waiting
    ?(job.activity||'等待回应')+' · 有新进展自动续时 · 可停止或 Ctrl+J 并行'
    :job?.activity||'Ctrl+J 可开并行栏';
  main.querySelectorAll('[data-pick],[data-column]').forEach(el=>el.disabled=locking||!!el.dataset.column&&!p.items.some(i=>i.kind===el.dataset.column));
  if(p)setContext()
 }
 const manager=providerPanel(settingsBox,call,setOptions,data=>connection(true,true,data));
 function useCatalog(data){
  catalog=data;
  settings={...data.profiles.find(p=>p.id===data.activeProfileId),gptAutonomy:data.preferGpt};
  picker.innerHTML=data.profiles.map(p=>option(p.id,advanced?p.name+' · '+aiModelName(p):displayName(p),p.id===settings.id)).join('');
  effort.hidden=!aiReasoning(settings.protocol);
  effort.innerHTML=setOptions(settings.reasoningEffort,settings.protocol)
 }
 function drawConnection(){
  connector.classList.toggle('ready',connected&&!checking&&checked);
  connector.title=settings?[!checked?'聚焦时检测连接':checking?'正在检测连接…':connected?(offline?'离线模拟':'已就绪'):'连接失败',displayName(settings),advanced?aiModelName(settings):''].filter(Boolean).join(' · '):'助手方案';
  $('#aiPrefs').innerHTML=icon('settings');
  controls()
 }
 async function connection(refresh=false,checkLogin=true,data){
  const serial=++probe;
  panel.dataset.ready='false';checking=checkLogin;
  try{
   const state=data||await call('providers');if(serial!==probe)return;
   useCatalog(state);toggleHint('');
   connected=settings.protocol==='codex-cli'&&!!settings.codexPath;
   drawConnection();
   if(checkLogin){
    const s=await call('status',{refresh});if(serial!==probe)return;
    offline=s.offlineTest;connected=s.connection.ready;toggleHint(connected?'':s.connection.label)
   }
  }catch(e){if(serial!==probe)return;connected=false;toggleHint(e.message)}
  checking=false;drawConnection();panel.dataset.ready='true'
 }
 function prefs(){
  if(!settings){toggleHint('请先检查助手配置。');return}
  manager.open(catalog);fitDock();controls()
 }
 function dismiss(){
  manager.close();fitDock();controls();draft.focus()
 }
 async function savePrefs(){
  const data=await manager.save();
  checked=true;connection(true,true,data);dismiss();say('已启用 · '+settings.name)
 }
 picker.onchange=async()=>{
  const id=picker.value;
  ++probe;switching=true;panel.dataset.ready='false';connector.classList.remove('ready');controls();
  try{
   const data=await call('activate',{id});
   checked=true;connection(true,true,data);say('已切换 · '+displayName(settings))
  }catch(e){connection();report(e)}
  finally{switching=false;controls()}
 };
 function welcome(){
  const headings=['变量成长卡','批量前后置','分支事件','遗物图标','精英遭遇战'];
  return `<div class="aiIntro"><h3>从一个灵感开始</h3><small>点击填入示例，也可以直接描述你的想法</small></div>
   <div class="aiIdeas">${ideas.map(([k,label],n)=>`<button data-ai="idea:${n}">${icon(k)}<div><b>${headings[n]}</b><small>${H(label)}</small></div></button>`).join('')}</div>
   <p class="aiFine">Ctrl+K 聚焦 · Enter 发送 · Shift+Enter 换行</p>`
 }
 function messages(){
  feed.innerHTML=chat.messages.length?chat.messages.map((m,n)=>{
   const changes=m.changes||[];
   const group=changes.length>1 || m.snapshot&&['selected','all'].includes(chat.messages[n-1]?.scopeMode);
   const cards=changes.map((v,j)=>v.action==='删除'?`<small>已删除 ${H(v.name||v.id)}</small>`:
    group?`<div class="batchCard">
     <button data-ai="jump:${n}:${j}" title="点击查看 · ${H(v.summary||v.action)}">${icon(v.kind)}<span><strong>${H(v.name||v.id)}</strong> <em>${H(v.action)} · 查看</em><small>${H(v.summary||v.action)}</small></span></button>
     ${['settings','encounter','power'].includes(v.kind)?'':`<button class="batchArt" data-ai="swap:${n}:${j}" title="点击换图">${icon('image')}换图</button>`}</div>`:
    `<button data-ai="jump:${n}:${j}" class="thin">${icon(v.kind)}${H(v.action+' · '+(v.name||v.id))}<small>${['settings','encounter','power'].includes(v.kind)?'查看':'点击换图'}</small></button>`).join('');
   const badge=m.built?`<button data-ai="log" class="passed thin">✓ ${m.repairs?'自动修复 '+m.repairs+' 轮 · ':''}${advanced?'DLL 编译通过 · 0 Error':'构建通过 · 无错误'}</button>`:'<small>未编译 · 可手动构建</small>';
   const actions=m.snapshot?(m.undone?'<small>已撤销 · 记录保留</small>':`${action('undo:'+n,group?'撤销整批改动':'撤销此次改动','thin ghost')+ (m.built?action('deploy','立即部署到游戏','thin outline'):'')}`):'';
   const legacy=m.failed&&!m.details&&(m.text.length>145||/error CS\d+|\n/.test(m.text));
   const technical=m.details||(legacy?m.text:'');
   const detail=advanced&&technical?`<details class="aiDetails"><summary>查看技术诊断详情</summary><pre>${H(technical)}</pre></details>`:'';
   const source=!advanced?(m.profileName==='本机 Codex CLI'?'本机助手':m.profileName):[m.profileName,m.model?'('+m.model+')':''].filter(Boolean).join(' ');
   const duration=['耗时 '+(m.elapsedMs/1000).toFixed(1)+(advanced?'s':' 秒'),m.effort&&m.effort!=='none'?tierName(m.effort):'',source].filter(Boolean).join(' · ');
   const timing=m.elapsedMs>0?`<span class="aiTiming" title="${H(duration)}">${H(duration)}</span>`:'';
   const retryLabel=timedOut(m)?'重试（本地优先，不升档）':aiReasoning(settings?.protocol)?(m.effort==='max'?'重试（最高档）':'重试（提升思考档位）'):'重试';
   const retry=(m.canRetry||legacy)&&chat.messages[n-1]?.role==='user'?action('retry:'+n,retryLabel,'thin outline'):'';
   const recover=timedOut(m)&&chat.messages[n-1]?.role==='user'?action('recover:'+n,'取回原文','thin ghost'):'';
   const sender=m.role==='user'?'你':icon('spark')+(m.local?'本地模板':'造物助手');
   const row=`${cards?`<div class="aiItems${group?' batchResults':''}">${cards}</div>`:''}${m.snapshot&&!m.undone?badge:''}${timing}${actions}${retry}${recover}`;
   return `<article class="aiMessage ${m.role==='user'?'user':''} ${m.failed?'failed':''}"><small class="speaker">${sender}</small><div class="reply"><p>${H(legacy?'上次生成未完成，工程未改动。':m.text)}</p>${detail}${row?`<div class="aiActions">${row}</div>`:''}</div></article>`
  }).join(''):welcome();
  feed.scrollTop=feed.scrollHeight;
  controls()
 }
 async function history(id){
  const serial=++sequence;
  let s=await call('chat',{id});
  if(serial!==sequence||bound!==id)return;
  chat=s.chat;messages();
  if(s.progress?.running&&!job){job=s.progress;watch()}
 }
 function sync(){
  if(!p)return;
  window.taskDesk?.sync();
  if(running())controls();
  $('#aiToggle')?.setAttribute('aria-expanded',panel.dataset.expanded);
  if(bound!==p.id&&!locking){
   bound=p.id;draft.value='';sizeDraft();chat={messages:[]};messages();
   if(ids.includes(bound))history(bound).catch(report)
  }
  setContext()
 }
 const grip=$('#aiGrip'),sizeButton=$('#aiSize'),heightKey='sts2.dockHeight';
 const expanded=()=>panel.dataset.expanded==='true';
 const maximum=()=>Math.floor(innerHeight*.70);
 const standard=()=>expanded()?Math.max(312,Math.min(382,Math.round(innerHeight*.4))):180;
 const clamp=h=>Math.max(180,Math.min(maximum(),Math.round(h)));
 const draftKey='sts2.draftHeight';
 let preferred=Number(localStorage.getItem(heightKey)),draftHeight=Number(localStorage.getItem(draftKey)),drag,checked=false;
 function checkLogin(){
  if(!checked){checked=true;connection().catch(report)}
 }
 function sizeDraft(){
  panel.classList.toggle('hasText',draft.value.length>0)
 }
 function fitDock(){
  const height=clamp(Math.max((expanded()?preferred:draftHeight)||standard(),settingsBox.hidden?180:600));
  panel.style.setProperty('--dock-height',height+'px');
  grip.setAttribute('aria-valuemin',180);grip.setAttribute('aria-valuemax',maximum());grip.setAttribute('aria-valuenow',height);
  const large=height>standard()+20;
  sizeButton.innerHTML=icon(large?'shrink':'expand')+(large?'标准':'放大');
  sizeButton.title=large?'恢复标准高度':'放大底部工作栏'
 }
 function remember(height){
  if(expanded()){
   preferred=clamp(height);localStorage.setItem(heightKey,preferred);
   window.chrome?.webview?.postMessage(preferred)
  }else{
   draftHeight=clamp(height);localStorage.setItem(draftKey,draftHeight);
   window.chrome?.webview?.postMessage('draft:'+draftHeight)
  }
  fitDock()
 }
 function openDock(open){
  panel.classList.remove('minimized');
  panel.dataset.expanded=String(open);if(!settingsBox.hidden){manager.close();controls()}
  if(!open)$('#aiDelete').checked=false;
  fitDock();sync();sizeDraft();
  if(open){
   if(preferred && preferred<290)remember(standard());
   checkLogin();feed.scrollTop=feed.scrollHeight;
   if(!locking)draft.focus({preventScroll:true})
  }
 }
 panel.addEventListener('transitionend',e=>{
  if(e.target===panel&&e.propertyName==='height'&&expanded()){
   sizeDraft();feed.scrollTop=feed.scrollHeight
  }
 });
 grip.addEventListener('pointerdown',e=>{
  if(e.button!==0)return;
  drag={id:e.pointerId,y:e.clientY,h:panel.offsetHeight};
  if(e.isTrusted)grip.setPointerCapture(e.pointerId);
  panel.classList.add('resizing');document.body.classList.add('dragDock')
 });
 document.addEventListener('pointermove',e=>{
  if(drag?.id!==e.pointerId)return;
  const h=clamp(drag.h+drag.y-e.clientY);
  if(expanded())preferred=h;else draftHeight=h;
  fitDock()
 });
 function release(e){
  if(drag?.id!==e.pointerId)return;
  remember(panel.offsetHeight);
  drag=null;panel.classList.remove('resizing');document.body.classList.remove('dragDock')
 }
 document.addEventListener('pointerup',release);
 document.addEventListener('pointercancel',release);
 grip.addEventListener('dblclick',()=>{
  if(expanded()){preferred=0;localStorage.removeItem(heightKey);window.chrome?.webview?.postMessage(0);fitDock()}
  else remember(standard())
 });
 grip.addEventListener('keydown',e=>{
  if(e.key==='ArrowUp'||e.key==='ArrowDown'){e.preventDefault();remember(panel.offsetHeight+(e.key==='ArrowUp'?20:-20))}
 });
 window.addEventListener('resize',fitDock);
 draft.addEventListener('focus',checkLogin);
 draft.addEventListener('input',()=>{sizeDraft();if(!usable())controls()});
 $('.aiSpark').innerHTML=icon('spark');
 $('#aiClose').innerHTML='收起对话'+icon('chevronDown');
 $('#aiExpand').innerHTML='对话记录'+icon('chevronUp');
 fitDock();connection(false,false).then(()=>{if(!checked&&settings?.protocol==='codex-cli'){checked=true;return connection()}}).catch(report);
 function art(){
  if(!advanced&&pillars.includes(page)&&!$('#artwork'))showArt();
  const block=$('#artwork'),edit=$('#edit');
  if(!block)return;
  block.classList.add('alert');
  edit.scrollBy({top:block.getBoundingClientRect().top-edit.getBoundingClientRect().top-8,behavior:'smooth'});
  setTimeout(()=>block.classList.remove('alert'),2300)
 }
 function jump(key,highlight){
  if(key.kind==='settings')return go('settings');
  if(key.kind==='power'){
   go('settings');
   const target=document.getElementById('power-'+key.id);
   if(!target)return say('工程中已没有这项能力');
   target.open=true;target.scrollIntoView({behavior:'smooth',block:'start'});return
  }
  let index=p.items.findIndex(i=>i.kind===key.kind&&i.id===key.id);
  if(index===-1){say('该条目已被移除或重命名',true);return}
  go(key.kind,index);
  if(highlight==='logic'){
   const box=$('.logic[open]');
   if(box){showInspector('code');box.scrollIntoView({block:'start'})}
  }else if(highlight)requestAnimationFrame(art)
 }
 async function reload(focus){
  const previous=target(),id=bound;
  const was=p,result=await api('projectSync',{id});
  if(!result.project||dirty||p!==was)return live.check();
  live.note(p,result.project,'助手已写入');
  live.bind(id,result.revision);
  p=result.project;activeProject=p.id;dirty=false;buildResult=null;buildLog='';
  const keep=chosen();batch.clear();keep.forEach(i=>batch.add(itemKey(i)));
  let key=focus||previous;
  if(key&&(key.kind==='power'||p.items.some(i=>i.id===key.id&&i.kind===key.kind)))jump(key,false);
  else go(page)
 }
 async function watch(){
  clearTimeout(timer);
  const id=job.taskId;
  controls();
  try{
   const state=await call('poll',{taskId:id});
   if(job?.taskId!==id)return;
   job=state;
   if(state.running){controls();timer=setTimeout(watch,240);return}
   const records=await call('chat',{id:state.projectId});
   if(state.projectId!==p.id){job=null;controls();say('后台任务已结束：'+state.projectId);return}
   chat=records.chat;
   const applied=chat.messages.find(m=>m.snapshot===id);
   if(state.applied && dirty){window.legacyMergeWarning=state.projectId;say('后台任务已保存，保留了画面中未保存的改动。请先导出或重新载入，避免覆盖。',true)}
   else if(state.applied){
    buildResult=state.build;buildLog=state.build?.log||'';
    await reload(applied?.focusTarget||applied?.changes.find(v=>v.action!=='删除'));
    say(state.deployment||state.phase)
   }
   if(state.error){buildLog=await api('log');say(state.error,true)}
   job=null;messages()
  }catch(e){
   toggleHint(e.message);
   if(job?.running)timer=setTimeout(watch,1700);
   else {job=null;controls()}
  }
 }
 async function ask(retry=null){
  let text=retry?retry.text:draft.value.trim();if(!text||locking)return;
  const sheet=/^(?:第)?[一二三123][层章幕](?:先古(?:奖励|事件)?)?\s*[:：]?\s*$/m.test(text);
  const quick=(text.includes('\n')||!/回合开始|回合结束|附属能力|自定义代码/.test(text))&&/^(?:(?:批量)?(?:新增|新建|添加|创建|建|造|制作|做|生成)(?:一张)?(?:卡|成长卡|牌)|[^:：\n]{1,24}[:：]\s*\d费|(?:把|将)?(?:这张|当前)?(?:牌|卡牌|卡)?(?:费用|伤害|格挡|抽牌|改为\d费))/.test(text);
  if(job?.running || (!retry && !$('#aiDelete').checked && scopeMode!=='selected' && (sheet || quick&&settings?.protocol==='codex-cli'))){
   await window.taskDesk.forward(text,sheet?'ancient':'direct',scopeMode==='selected',$('#aiDelete').checked);
   draft.value='';sizeDraft();$('#aiDelete').checked=false;return
  }
  if(busy)return;
  if(!expanded())openDock(true);
  if(!usable()&&!switching&&eventRequest(text)&&!$('#aiDelete').checked&&(retry?.scopeMode||scopeMode)!=='selected'){
   await window.taskDesk.forward(text,'instant',false,false);
   if(!retry){draft.value='';sizeDraft()}
   return
  }
  if(!usable()||switching){toggleHint('请在助手设置里检查当前方案连接。');return}
  const active=retry?retry.focusTarget:scopeMode==='active'?target():null;
  const mode=retry?retry.scopeMode||'active':scopeMode==='none'?'active':scopeMode;
  const selectedItems=mode==='selected'?(retry?retry.selectedItems:chosen().map(({kind,id})=>({kind,id}))):[];
  locking=true;controls();
  try{
   if((dirty||activeProject!==p.id)&&!await save())return;
   if(bound!==p.id){bound=p.id;chat=(await call('chat',{id:bound})).chat}
   const id=p.id;
   const iconTicket=await confirmIcons(id,text,active&&{kind:active.kind,id:active.id},selectedItems,mode==='all');
   if(iconTicket===null||p.id!==id||dirty)return;
   ++sequence;
   job=await call('start',{id,text,iconTicket,scopeMode:mode,selectedItems,gptAutonomy:settings.gptAutonomy,retryEffort:retry?.effort,active:active?{id:active.id,kind:active.kind}:null,allowDelete:$('#aiDelete').checked});
   $('#aiDelete').checked=false;if(!retry){draft.value='';sizeDraft()}chat.messages.push({role:'user',text});
   messages();watch()
  }finally{locking=false;controls()}
 }
 async function press(btn){
  const [key,a,b]=btn.dataset.ai.split(':');
  switch(key){
   case 'minimize':openDock(false);panel.classList.add('minimized');return;
   case 'restore':openDock(false);draft.focus();return;
   case 'toggle':case 'close':openDock(!expanded());return;
   case 'size':remember(panel.offsetHeight>standard()+20?standard():Math.round(innerHeight*.57));return;
   case 'settings':if(!expanded())openDock(true);if(settingsBox.hidden)prefs();else dismiss();return;
   case 'saveSettings':await savePrefs();return;
   case 'dismiss':dismiss();return;
   case 'clear':
    if(chat.messages.length&&!confirm('清空本工程的对话和撤销入口？工程与快照文件将保留。'))return;
    chat=await call('clear',{id:p.id});draft.value='';sizeDraft();messages();return;
   case 'idea':draft.value=!advanced&&a==='0'?'制作一张成长卡「晶锋」，费用为 1，伤害基础为 3，升级增加 2 点。每次打出后伤害永久增加 1 点。':ideas[+a][2];sizeDraft();draft.focus();return;
   case 'art':art();return;
   case 'send':
    if(job?.running){await call('stop',{taskId:job.taskId});send.textContent='停止中…';return}
    await ask();return;
   case 'clearBatch':updateBatch(p.items,false);return;
   case 'autonomy':{
    useCatalog(await call('preference',{id:settings.id,preferGpt:!settings.gptAutonomy}));setContext();
    say(settings.gptAutonomy?'智能判断':'简单指令优先 · 条件与批量仍交给智能助手');return
   }
   case 'recover':{
    if(draft.value.trim()&&!confirm('输入框已有草稿，要换成上次的需求吗？'))return;
    draft.value=chat.messages[+a-1].text;sizeDraft();controls();draft.focus();return
   }
   case 'retry':{
    const last=chat.messages[+a],prior=chat.messages[+a-1];
    const next=!aiReasoning(settings.protocol)?'none':timedOut(last)?last.effort||settings.reasoningEffort:tiers[Math.min(tiers.length-1,tiers.indexOf(last.effort||settings.reasoningEffort)+1)];
    await ask({...prior,effort:next});return
   }
   case 'log':go('build');return;
   case 'jump':jump(chat.messages[+a].changes[+b],btn.closest('.batchCard')?'logic':true);return;
   case 'swap':jump(chat.messages[+a].changes[+b],true);return;
   case 'undo':{
    const msg=chat.messages[+a],undo=onlyUnchanged=>call('undo',{id:p.id,snapshot:msg.snapshot,onlyUnchanged});
    let confirmReset=dirty||!msg.appliedHash||chat.messages.slice(+a+1).some(m=>m.snapshot&&!m.undone);
    if(!confirmReset){
     try{chat=await undo(true)}
     catch(e){
      if(!e.message.includes('该轮之后工程已改变'))throw e;
      confirmReset=true
     }
    }
    if(confirmReset){
     if(!confirm('还原到这轮之前？此后的编辑将回退。'))return;
     chat=await undo(false)
    }
    buildResult=null;buildLog='';await reload();messages();say('已还原工程快照');return
   }
   case 'deploy':return deployNow().catch(report);
  }
 }
 document.addEventListener('click',e=>{
  const b=e.target.closest('button');if(!b)return;
  if(b.dataset.ai && b.dataset.ai!=='art' && panel.classList.contains('taskView'))window.taskDesk.leave();
  if(b.dataset.ai){e.stopImmediatePropagation();press(b).catch(e=>{toggleHint(e.message);report(e)});return}

 },true);
 document.addEventListener('keydown',e=>{
  if(modal.open||e.isComposing||panel.classList.contains('taskView'))return;
  if(e.ctrlKey&&e.key.toLowerCase()==='k'){e.preventDefault();panel.classList.remove('minimized');dismiss();draft.focus();return}
  if(e.key==='Escape'&&expanded()){e.preventDefault();if(settingsBox.hidden)openDock(false);else dismiss();return}

  if(e.target===draft&&e.key==='Enter'&&!e.shiftKey&&!e.isComposing){e.preventDefault();ask().catch(report)}
 });
 effort.addEventListener('change',async()=>{
  try{
   useCatalog(await call('preference',{id:settings.id,reasoningEffort:effort.value}));
   say('思考强度 · '+tierName(settings.reasoningEffort))
  }catch(e){effort.value=settings.reasoningEffort;report(e)}
 });
 document.addEventListener('dragover',e=>{
  if(!e.dataTransfer.types.includes('Files'))return;e.preventDefault();
  const drop=e.target.closest('#artwork,.card,.tip,.previewDrop,.trialScene');
  e.dataTransfer.dropEffect=drop&&!locking?'copy':'none';
  $('.dropPng')?.classList.toggle('hover',!!drop)
 });
 document.addEventListener('dragleave',e=>{if(!e.relatedTarget)$('.dropPng')?.classList.remove('hover')});
 document.addEventListener('drop',async e=>{
  e.preventDefault();$('.dropPng')?.classList.remove('hover');
  if(!e.target.closest('#artwork,.card,.tip,.previewDrop,.trialScene')||locking)return;
  if(!$('#artwork'))showArt();
  if(!$('#artwork'))return;
  if(!advanced&&page==='character'){
   slot='portrait';render();return addFrames(e.dataTransfer.files).catch(report)
  }
  const i=target(),file=e.dataTransfer.files[0];
  if(e.dataTransfer.files.length!==1||file.type!=='image/png'||file.size>24*1024*1024){say('请拖入一张不超过 24 兆的无损图片（PNG 格式）',true);return}
  const reader=new FileReader();
  reader.onload=async()=>{
   try{
    const png=reader.result.split(',')[1];
    await call('png',{png});
    if(target()!==i||locking)return;
    i.png=png;dirty=true;render(true);say('已换图，按 Ctrl+S 保存')
   }catch(ex){report(ex)}
  };
  reader.onerror=()=>report(reader.error);reader.readAsDataURL(file)
 });
 window.addEventListener('error',()=>problemCount++);
 window.addEventListener('unhandledrejection',()=>problemCount++);
 function modeChanged(){
  if(!settingsBox.hidden)manager.close();
  if(catalog){useCatalog(catalog);drawConnection()}
  fitDock();messages();setContext()
 }
 return {sync,modeChanged,openDock,confirmIcons,get running(){return running()||!!window.taskDesk?.committing},get errors(){return problemCount}}
})();
