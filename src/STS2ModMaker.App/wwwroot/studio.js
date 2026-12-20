'use strict';
let advanced=localStorage.getItem('sts2.advanced')==='true',relationsOpen=false,relationFilter='全部';
const linkIcon='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 14a5 5 0 0 1 0-7l3-3a5 5 0 1 1 7 7l-2 2m-2-3a5 5 0 0 1 0 7l-3 3a5 5 0 0 1-7-7l2-2" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/></svg>';
function switchView(){
 advanced=!advanced;localStorage.setItem('sts2.advanced',String(advanced));
 window.chrome?.webview?.postMessage(advanced);
 lang='zh';inspectMode='live';focusText='';
 if(!advanced&&!kinds.includes(libKind)&&libKind!=='power'){libKind='card';libQuery=''}
 render(true);window.workshopAI?.modeChanged()
}
function workshopName(v,kind){
 if(!v)return '';
 if(v.startsWith('@')){
  const name=v.slice(1);
  const found=kind==='power'?p.powers.find(x=>x.id===name)||p.items.find(x=>x.customPower&&x.id+'Power'===name)?.customPower:
    p.items.find(x=>x.kind===kind&&x.id===name);
  return found?.zh||(/[\u4e00-\u9fff]/.test(name)?name:'待补全的'+labels[kind])
 }
 const m=group(kind).find(x=>x.name===v||x.zh===v);
 return m?.zh||words[v]||(/[\u4e00-\u9fff]/.test(v)?v:'原版'+labels[kind]+' '+(group(kind).indexOf(m)+1))
}
function zhPicker(key,title,kind,cls){
 const value=read(key);
 const name=kind==='art'?(value?'已选原版'+(page==='monster'?'场景':'插画'):'使用默认插画'):workshopName(value,kind);
 return `<label class="${cls}"><span>${H(title)}</span><div class="row compact">
  ${btn('pick:'+key+':'+kind,name||'不限 · 点击选择','search','zhPicker grow')}
  ${value&&kind!=='art'?btn('clear:'+key,'','close','thin ghost','清除'):''}</div></label>`
}
function conditionSummary(entry,scope=''){
 const pre=entry.preConditionSummary||((entry.preCode||entry.preConditionExpr)?'满足特定条件时触发':''),post=entry.postConditionSummary||(entry.postCode?'结算后有额外效果':'');
 if(!pre&&!post)return '';
 return `<div class="outcomes">${pre?'<p><b>触发前</b>'+H(pre)+'</p>':''}${post?'<p><b>触发后</b>'+H(post)+'</p>':''}${btn('guide',scope+'调整判定','spark','ghost thin')}</div>`
}
function askForRule(){
 const draft=$('#assistant').classList.contains('taskView')?$('#taskPrompt'):$('#aiPrompt');
 document.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true}));
 scopeMode='active';window.workshopAI.sync();
 if(!draft.value)draft.value='请调整「'+current().zh+'」的'+(page==='event'?'出现条件和选项分支：':'触发条件和效果：');
 draft.focus();draft.setSelectionRange(draft.value.length,draft.value.length);draft.dispatchEvent(new Event('input',{bubbles:true}));return draft
}

// Keep technical variable keys in the model; edit only their Chinese display tokens.
function varLabel(i,name){
 const labels={Damage:'伤害',Block:'格挡',Cards:'抽牌',Energy:'能量',Bonus:'加成',Stacks:'层数',Hits:'段数',Shield:'护盾',Gold:'金币',Heal:'回复',Toll:'代价',Radiance:'星辉',HpLoss:'失去生命',Spawn:'衍生数量'};
 const base=name.replace(/\d+$/,'');
 if(labels[base])return labels[base]+name.slice(base.length);
 if(/^[\u4e00-\u9fff]+\d*$/.test(name))return name;
 const idx=[...new Set([...i.vars.map(v=>v.name),...vars(i)])].indexOf(name);
 return '数值'+(idx>=0?idx+1:'')
}
function naturalText(key,title,i=current()){
 const tokens=new Map();
 const text=read(key).replace(/\{([_\p{L}][_\p{L}\p{Nd}]*)(?::diff\(\))?\}/gu,(code,name)=>{
  let label=varLabel(i,name),alias='【'+label+'】',n=2;
  while(tokens.has(alias)&&tokens.get(alias)!==code)alias='【'+label+' '+n+++'】';
  tokens.set(alias,code);return alias
 });
 return `<label class="wide"><span>${title}</span><textarea data-bind="${key}" data-tokens="${H(JSON.stringify([...tokens]))}">${H(text)}</textarea></label>`
}
function restoreTokens(input){
 let text=input.value;
 for(const [alias,code] of JSON.parse(input.dataset.tokens))text=text.replaceAll(alias,code);
 return text
}
function plainSettings(){
 return block('模组信息',fields(input('name','名称')+input('author','作者')+input('description','模组介绍','area','wide')+input('version','版本')+input('minGameVersion','最低游戏版本')+input('affectsGameplay','影响游戏玩法','check')))+
 (p.powers.length?block('自定义状态',p.powers.map((v,n)=>`<details id="power-${H(v.id)}" class="powerEdit"><summary>${H(v.zh)} · ${v.type==='Buff'?'增益':'减益'}</summary>${fields(input('powers.'+n+'.zh','中文名')+select('powers.'+n+'.type','类型',[['Buff','增益'],['Debuff','减益']])+input('powers.'+n+'.desc','效果说明','area','wide'))}${relatedPanel(v.id)}</details>`).join('')):'')
}
function plainBuild(){
 const state=busy?'正在构建…':buildResult?'构建成功':buildLog?'未完成构建':'尚未构建';
 main.innerHTML=`<div class="heading row between"><h1>构建与部署</h1>${btn('dist','打开导出目录','folder')+btn('mods','打开模组目录','folder')}</div>
 <div class="scroll log">${block(H(p.name),`<div class="row between"><h2 class="mint" id="buildState">${state}</h2>${btn('deploy','部署到游戏','deploy','thin outline')}</div>
 <p class="hint mt">${busy?'正在生成并核对模组内容。':buildResult?'模组已准备好，可以部署到本机游戏。':buildLog?'请开启高级源码查看详细原因。':'点击右上角一键构建，工坊将自动保存并打包。'}</p>`)}
 ${buildResult?block('构建成果',buildResult.files.map(f=>`<div class="result row between">${({dll:'玩法逻辑',json:'模组信息',pck:'图像与文本'})[f.name.split('.').pop()]}<span>${f.size.toLocaleString()} 字节</span></div>`).join('')):''}</div>`
}
function compactVars(i){
 if(!i.vars.length)return '';
 return block('成长与数值变量',i.vars.map((v,n)=>{
  const k='vars.'+n;
  return `<div class="numberRow"><b>${H(varLabel(i,v.name))}</b>${fi(k+'.amount','基础数值','dec')}${i.kind==='card'?fi(k+'.up','升级增量','dec'):''}</div>`
 }).join(''))
}
function quickArt(i){
 return `<div id="artwork"><div class="dropPng row" data-drop="png">${icon('image')}<div class="grow"><b>拖入图片换图</b><small>也可以直接拖到右侧预览</small></div>
 ${btn('imageDesk','图库 · 粘贴','image','thin')+btn('drawArt','助手生成','spark','thin')+btn('png','选择图片','','thin outline')+btn('pick:'+path('art')+':art',page==='monster'?'原版场景':'原版插画','','thin')}
 ${swappablePng.has(i)&&!i.png?btn('restorePng','恢复','','thin'):''}${i.png?btn('removePng','','close','thin ghost','移除自定义图片'):''}</div></div>`
}
function outcomeEditor(i){
 const card=page==='card',relic=page==='relic',potion=page==='potion',monster=page==='monster';
 let form=fi('zh','名称');
 if(card||relic||potion)form+=sel('pool','所属'+labels[page]+'池',poolChoices(page));
 if(card)form+=fi('cost','费用','num')+fi('costUp','升级费用增量','num')+sel('type','类型',enums('CardType'))+sel('rarity','稀有度',enums('CardRarity'))+sel('target','目标',enums('TargetType'));
 if(relic)form+=sel('rarity','稀有度',enums('RelicRarity'))+fi('counter','显示计数','check');
 if(potion)form+=sel('rarity','稀有度',enums('PotionRarity'))+sel('usage','使用时机',['CombatOnly','AnyTime'])+sel('target','目标',['AnyPlayer','Self','AnyEnemy','AllEnemies','AnyAlly']);
 if(monster)form+=sel('pattern','行动模式',['cycle','random','opener'])+fi('hpMin','最低生命','num')+fi('hpMax','最高生命','num');

 if(page==='encounter')return block('遭遇编队',fields(form+sel('room','房间类型',['Monster','Elite','Boss']))+'<p class="hint mt mb">出现章节</p>'+chips(path('acts'),names('act').filter(a=>a!=='DeprecatedAct'))+i.team.map((x,j)=>`<div class="row mt">${picker(path('team.'+j),'位置 '+(j+1),'monster','grow')}${controls(path('team'),j)}</div>`).join('')+(i.team.length<4?btn('member','添加成员','plus','thin mt'):''));
 let body=block('基础属性',fields(form,card?'four':'')+(card?`<details class="keywordBox"><summary>关键词 · ${H(i.keywords.map(labelFor).join('、')||'未添加')}</summary>${chips(path('keywords'),enums('CardKeyword'))}</details>`:''));
 if(page==='character')return body+characterForm(i);
 body+=conditionSummary(i);
 if(!monster)body+=block('效果说明',fields(naturalText(path('desc'),'中文描述')+(relic?fi('flavor','风味文本','area','wide'):'')));
 if(monster)return body+quickArt(i)+compactVars(i)+moves(i);
 return body
}


// One typed graph drives the overview, directional lanes and reverse links in previews.
let graph;
function linkGraph(){
 const nodes=new Map(),edges=[],seen=new Set();
 for(const i of p.items){
  nodes.set(i.id,i);
  if(i.customPower)nodes.set(i.id+'Power',{...i.customPower,kind:'power',id:i.id+'Power',host:i})
 }
 for(const ability of p.powers)nodes.set(ability.id,{...ability,kind:'power'});
 function add(from,to,role,lane='机制联动'){
  const key=from+'>'+to+role;
  if(!nodes.has(from)||!nodes.has(to)||seen.has(key))return;
  seen.add(key);edges.push({from,to,role,lane})
 }
 for(const i of p.items){
  function ref(v,role,lane){if(v?.startsWith('@'))add(i.id,v.slice(1),role,lane)}
  if(i.kind==='character'){
   i.startingDeck.forEach(v=>ref(v,'初始牌组','角色脉络'));
   i.startingRelics.forEach(v=>ref(v,'初始遗物','角色脉络'))
  }
  if(i.pool.startsWith('@'))add(i.pool.slice(1),i.id,'专属'+labels[i.kind],'角色脉络');
  if(i.kind==='event'){
   const bind=(src,keys,tag)=>keys.forEach(k=>ref(src[k],tag,'事件脉络'));
   bind(i.spawn,['requireRelic','requireCard','requireCharacter'],'出现需要');ref(i.spawn.forbidRelic,'出现排除','事件脉络');
   for(const q of i.pages)for(const c of q.choices){
    bind(c,['needRelic','needCard','needCharacter'],'选项需要');ref(c.forbidRelic,'选项排除','事件脉络');
    for(const e of c.effects)ref(e.ref,e.op==='fight'?'进入战斗':'分支奖励','事件脉络')
   }
  }
  for(const e of i.effects)ref(e.ref,e.op==='power'?'施加状态':e.op==='spawn'?'衍生卡牌':'获得');
  for(const m of i.moves){ref(m.buff,'自身增益');ref(m.debuff,'对手减益')}
  for(const v of i.team)ref(v,'出场敌人');
  if(i.customPower)add(i.id,i.id+'Power','附属状态')
 }
 return {nodes,edges}
}
function nodeLink(id,title,full=false){
 const x=graph.nodes.get(id);
 if(!x)return '';
 const art=full&&x.kind!=='power'?thumbnail(x):icon(x.kind==='power'?'spark':x.kind);
 return `<button type="button" data-node="${H(id)}" class="nodeLink ${full?'bigNode':''}" data-kind="${x.kind}" title="${H(title+' · '+x.zh+' · 点击编辑')}">${art}<span>${title?'<small>'+H(title)+'</small>':''}<b>${H(x.zh||'未命名'+labels[x.kind])}</b></span></button>`
}
function openNode(id){
 const item=graph.nodes.get(id);
 if(item.kind==='power'&&!item.host){
  go('settings');const block=document.getElementById('power-'+item.id);block.open=true;block.scrollIntoView({block:'nearest'});return
 }
 const target=item.host||item;
 go(target.kind,p.items.indexOf(target));
 if(item.host){const section=$('#edit .codeSlots');if(section)section.open=true;$('#edit').scrollTop=$('#edit').scrollHeight}
}
function edgesOf(id){return graph.edges.filter(e=>e.from===id||e.to===id)}
function relatedChips(id,small=false){
 const refs=edgesOf(id),seen=new Set(),links=[];
 for(const e of refs){
  const to=e.from===id,other=to?e.to:e.from;
  const key=small?other:other+to;
  if(seen.has(key))continue;
  seen.add(key);
  const role=small?to?e.role:'来自':(to?'→ ':'← ')+refs.filter(r=>r.from===e.from&&r.to===e.to).map(r=>r.role).join(' · ');
  links.push(nodeLink(other,role))
 }
 if(!links.length)return small?'':`<small>独立条目 · 尚未与其他成果关联</small>`;
 return links.join('')
}
function relatedPanel(id){
 return `<section class="relatedPanel"><h3>${linkIcon}与本项的关联</h3><div class="nodeChips">${relatedChips(id)}</div></section>`
}
function viewModes(){
 return `<div class="viewModes row"><button data-act="view:overview" aria-pressed="${!relationsOpen}">${icon('overview')}五栏成果</button><button data-act="view:links" aria-pressed="${relationsOpen}">${linkIcon}关联脉络</button></div>`
}
function relationMap(){
 const groups=['角色脉络','事件脉络','机制联动','独立条目'];
 const {edges,nodes}=graph;
 const floating=[...nodes.keys()].filter(id=>!edgesOf(id).length);
 const tabs=['全部',...groups].map(t=>btn('lane:'+t,t,'','thin chip '+(relationFilter===t?'on':''))).join('');
 const lanes=groups.map((lane,n)=>{
  if(relationFilter!=='全部'&&relationFilter!==lane)return '';
  const rows=edges.filter(e=>e.lane===lane);
  let content='';
  if(n===3)content=`<div class="singleNodes">${floating.map(id=>nodeLink(id,labels[nodes.get(id).kind],true)).join('')}</div>`;
  else{
   const ids=[...new Set(rows.map(e=>e.from))];
   content=ids.map(id=>{
    const destinations=new Map();
    for(const e of rows.filter(e=>e.from===id)){
     if(!destinations.has(e.to))destinations.set(e.to,[]);
     destinations.get(e.to).push(e.role)
    }
    return `<div class="mapRow">${nodeLink(id,labels[nodes.get(id).kind],true)}<span class="arrowLine"></span><div class="endpoints">${[...destinations].map(([to,names])=>nodeLink(to,names.join(' · '),true)).join('')}</div></div>`
   }).join('')
  }
  const count=n===3?floating.length:rows.length;
  return `<section class="relationLane" data-lane="${n}"><header class="laneLabel">${icon(['character','event','spark','card'][n])}<h2>${lane}</h2><span>${count}</span></header><div>${count?content:'<small>'+(n===3?'每件成果都已建立联系':'暂无关联，创建后会自动出现在这里')+'</small>'}</div></section>`
 }).join('');
 main.innerHTML=`<section class="relationBoard"><div class="overviewBar row">${viewModes()}<b class="modName">${H(p.name)}</b><small>${nodes.size} 项成果 · ${edges.length} 条联系</small><div class="row right compact">${tabs}</div></div><div class="scroll lanes">${lanes}</div></section>`;
 mountThumbs()
}
function markNodes(e){
 const focus=e.target.closest('[data-node],.overviewItem,.selectExtra');
 if(focus&&focus.contains(e.relatedTarget))return;
 const id=focus?.dataset.node||p?.items[focus?.dataset.index]?.id;
 if(!id)return;
 const linked=new Set(edgesOf(id).flatMap(x=>[x.from,x.to]));
 for(const el of main.querySelectorAll('[data-node],.overviewItem,.selectExtra')){
  const key=el.dataset.node||p.items[el.dataset.index]?.id;
  el.classList.toggle('linked',e.type==='mouseover'&&linked.has(key))
 }
}
document.addEventListener('mouseover',markNodes);
document.addEventListener('mouseout',markNodes);
