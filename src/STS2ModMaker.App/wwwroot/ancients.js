'use strict';
window.ancientHall=(()=>{
 // The short reading applies only to untouched built-ins. Installed items always show the project's own text.
 const notes=new Map([
  ['圣水','获得时 · 第二章开始','立即回满生命，进入第二章时再回满。','','M16 3C13 9 7 14 7 20a9 9 0 0 0 18 0c0-6-6-11-9-17Zm-5 17q0 4 4 5M24 4v6m-3-3h6'],
  ['染血骨骰','卡牌奖励','每次卡牌奖励可重掷 1 次。','重掷失去 2 点生命。','M4 10l12-6 12 6v13l-12 6-12-6Zm0 0 12 6 12-6M16 16v13M15 10h2M8 16h1m2 5h1m8 1h1m2-5h1'],
  ['盟约信物','商店 · 购买前','未购物时，可刷新 1 次商人的货物。','','M16 3l9 4v9l-9 7-9-7V7Zm0 5 4 5-4 5-4-5ZM9 18 7 29l6-4 3 4 3-4 6 4-2-11'],
  ['团队之手','每赢得 3 场战斗','获得 50 金币。','同时将 1 张「愧疚」加入牌组。','M9 28 4 16q0-3 3-1l4 5-2-13q2-3 4 0l2 9V5q2-4 4 0v11l2-9q2-2 3 1l-1 10 3-5q3-1 2 3l-5 12Z'],
  ['幸运硬币','卡牌奖励','可让命运替你随机选 1 张牌，并额外获得 25 金币。','','M28 16a12 12 0 1 1-24 0 12 12 0 1 1 24 0ZM16 8l3 5 5 3-5 3-3 5-3-5-5-3 5-3Z'],
  ['金环','连续领取卡牌','与上张奖励牌类型或稀有度相同，获得 5 金币；两项都相同，改为获得 30 金币。','','M10 10a10 10 0 1 0 12 0M12 12a7 7 0 1 0 8 0M9 7l4-4h6l4 4-7 8Zm0 0h14'],
  ['神圣的D','卡牌奖励','三选一时增加第 4 张牌，稀有度不超过原有选项中的最高值。','','M7 4h8q12 0 12 12T15 28H7l3-4V8Zm8 5v14q7 0 7-7t-7-7ZM3 16h6M6 13v6'],
  ['星空球','牌组 · 每章一次','查看牌组顺序，还能提前得知本章第 1 个精英是谁。','','M26 14a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM16 7l2 5 4 2-4 2-2 5-2-5-4-2 4-2ZM11 23l-4 5h18l-4-5'],
  ['紧急逃生协议','非首领战败时','保留 1 点生命，前往最近且不低于当前楼层的商店，获得 100 金币并回复 15 点生命。没有商店时，按优先级改造房间。','','M15 28H6V10l9-6 9 6v3M9 26l8-5v-9l-8-2Zm10-8h10l-4-4m4 4-4 4'],
  ['罗盘','房间计数','每经过 3 个普通怪物房、3 个问号房或 2 个精英房，分别额外获得普通、罕见或稀有卡牌奖励。','','M28 16a12 12 0 1 1-24 0 12 12 0 1 1 24 0ZM9 23l4-10 10-4-4 10ZM13 13l6 6M16 2v5m0 18v5M2 16h5m18 0h5'],
  ['染血圣物','每回合开始','获得 1 点能量。','拾取时将 1 张诅咒「血契」加入牌组。','M16 3 27 9l-2 13-9 7-9-7L5 9Zm0 6q-5 7-5 10a5 5 0 0 0 10 0q0-3-5-10Z'],
  ['高利贷','获得时','立即获得 999 金币。','此后无法再获得金币。','M5 22q11 6 22 0v4q-11 6-22 0ZM6 16q10 5 20 0v4Q16 25 6 20ZM22 9a6 6 0 1 1-12 0 6 6 0 1 1 12 0ZM14 9h4'],
  ['丰壤挂坠','每回合开始','获得 1 点能量。','卡牌奖励必须做出选择，不能跳过。','M4 4q2 9 12 10Q26 13 28 4M16 13l7 7-7 9-7-9Zm0-3V4m-4 4-3-4m11 4 3-4M13 20h6'],
  ['圣盾','获得时','将 1 张「暂避锋芒」加入牌组，获得无实体、缓冲、格挡并保留手牌。','打出后结束回合。','M5 8 16 3l11 5v7q0 8-11 14Q5 23 5 15ZM16 8v14M10 14h12'],
  ['奇妙权杖','每回合 · 首次打出两类牌','从攻击、技能、能力中，随机将 1 张尚未打过的类别的牌加入手牌。','这张牌带有虚无。','M4 26 18 12l3 3L7 29ZM21 3l2 5 6 2-6 2-2 6-2-6-6-2 6-2ZM6 5v6M3 8h6m13 15h6m-3-3v6'],
  ['奥的火焰瓶','战斗中 · 主动使用','对单体造成 20 点伤害并施加 10 层日怒。每层日怒使火焰瓶伤害提高 1 点。每场初始 1 次，洗牌后增加 1 次。','','M11 5h10v4H11Zm2 4v4a9 9 0 1 0 6 0V9M7 21h7l3-3 3 3h5M23 3l4 3'],
  ['灵魂锁链','战斗中 · 每回合一次','我方共享格挡，敌方共享生命。可主动断开或重新连接任一方的锁链。','','M13 12l6-6a5 5 0 1 1 7 7l-6 6m-8-6-6 6a5 5 0 1 0 7 7l6-6m-8 1L21 11M4 6l4 2m17 16 3 3'],
  ['神圣麦穗','战斗奖励 · 商店','跳过战斗的全部选牌，下次战斗多 1 次卡牌奖励。商店不花钱，下次进店获得 300 金币。','','M16 29V12Q9 7 16 2q7 5 0 10ZM16 24Q7 23 6 16q9 0 10 8Zm0 0q9-1 10-8-9 0-10 8Zm0-8Q7 15 6 8q9 0 10 8Zm0 0q9-1 10-8-9 0-10 8Z'],
  ['不稳定传送门','战斗首回合','普通敌人和精英生命降低 20%。随机获得攻击、技能、能力牌各 1 张，均带保留。','下一行随机落点，可跨越未连接的路线。','M26 16a10 13 0 1 1-20 0 10 13 0 1 1 20 0Zm-5 0a5 9 0 1 1-10 0 5 9 0 1 1 10 0ZM3 20l26-8'],
  ['精确核打击','地图 · 主动标记','选中地图上的 3 处敌人，将其生命降至 1 点。','','M26 16a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM16 2v9m0 10v9M2 16h9m10 0h9M16 14l2 2-2 2-2-2Z'],
  ['天道经','战斗首回合','自动使用「天人形态」，从下回合起每回合开始获得 1 点能量。','首回合失去 1 点能量，每回合少抽 1 张牌。','M4 7q6-4 12 1 6-5 12-1v19q-6-4-12 1-6-5-12-1ZM16 8v19M8 12h4m-4 5h4m8-5h4m-4 5h4'],
  ['海神三叉戟','使用攻击牌时','上一操作为喝药、没有其他攻击手牌、友方受过伤，每满足一项伤害 +2。全部满足时伤害再乘 3，并播放指定语音。','','M16 29V3l-3 5m3-5 3 5M6 7v7q0 5 10 5t10-5V7m-23 4 3-4 3 4m14 0 3-4 3 4M12 23h8'],
  ['风铃','每回合开始','每回合获得 1 层荆棘。每 3 回合抽 3 弃 1，每 5 回合伤害翻倍 1 回合，每 7 回合获得 1 层无实体。','拾取时将 1 张「执迷」加入牌组。','M16 4v3M6 18h20l-3-5a7 7 0 0 0-14 0ZM12 21q4 6 8 0M16 24v5M7 23l-3 3m21-3 3 3'],
  ['古旧保险箱','获得时 · 移除后','将「保险箱」加入牌组。移除后获得角色先古卡、冷光和涅奥之怒，并升级初始遗物。','','M5 6h22v20H5ZM9 10h14v12H9ZM19 16a3 3 0 1 1-6 0 3 3 0 1 1 6 0ZM9 26v3m14-3v3'],
  ['精密齿轮','获得时 · 后续选牌','选择 3 张牌附魔固有。之后卡牌奖励里的牌也获得固有。','','M13 4h6l1 4 4 2 4-1 2 6-4 3-1 4 1 3-5 3-5-3-5 3-5-3 1-3-1-4-4-3 2-6 4 1 4-2ZM21 16a5 5 0 1 1-10 0 5 5 0 1 1 10 0Z'],
  ['禁忌魔盒','卡牌奖励','奖励池加入无色和其他角色的牌。从奖励中获得的这些牌费用降低 1 点。','','M4 11l12-7 12 7v12l-12 6-12-6Zm0 0 12 6 12-6M16 17v12M10 8l12 6v7M5 3l3 2m19-2-3 2'],
  ['寄生藤蔓','获得格挡 · 受到攻击','格挡转为一半层数的柔韧（愚者的「拉伸」）。受到的攻击总伤害降低 20%，但多 1 段。','例如 20 × 1 变为 8 × 2。','M5 28Q19 20 18 5M17 15Q5 16 5 5q10-1 12 10Zm-3 6q12 1 13-11-11 1-13 11ZM18 9q7 0 8-6-7-1-8 6Z']
 ].map(([name,when,gain,cost,art])=>[name,{when,gain,cost,art}]));
 const crest=`<svg class="ah-crest" viewBox="0 0 72 76" fill="none" stroke="currentColor" aria-hidden="true">
   <circle cx="36" cy="38" r="28" opacity=".45"/><path d="M36 2 67 38 36 74 5 38Z M36 10 60 38 36 66 12 38Z" opacity=".6"/>
   <path fill="currentColor" stroke="none" d="M36 13 41 30 38 32 46 45 53 49H19L26 45 34 32 31 30Z M24 52H48L36 58Z"/>
   <path fill="#142332" d="m36 34 3 6-3 5-3-5Z"/><path d="M5 32v12M0 38h10m57-6v12m-5-6h10"/>
  </svg>`;
 const skyline=`<svg class="ah-sky" viewBox="0 0 520 110" aria-hidden="true" fill="none">
   <g stroke="#ebc785" stroke-width=".8"><circle cx="268" cy="64" r="49" opacity=".32"/><circle cx="268" cy="64" r="39" opacity=".48"/>
    <path opacity=".34" d="M26 105 126 28 173 72 213 52 279 97 361 40 467 105 M104 108 169 34 206 66 268 10 328 77 356 61 413 105 M268 0v108 M194 63h149"/>
    <path d="M204 22v12m-5-6h10m117-8v8m-4-4h8M170 52v10m-5-5h10M375 12v13m-5-6h10"/></g>
   <path fill="#45646c" opacity=".38" d="M27 110 144 60 175 85 205 48 244 81 304 62 337 74 365 35 467 110Z"/>
   <path fill="#0d1723" d="M4 110 132 97 192 80 214 93 235 78 243 56 250 78 262 49 268 23 272 50 283 78 295 46 306 79 322 90 362 66 501 110Z"/>
   <path stroke="#c0a677" opacity=".64" d="M205 99 234 81 243 56 249 77 261 49 268 18 273 49 283 78 295 46 307 80 329 96M256 63h24m-26 6h28m-15-14v26m-8 0h18m-24 5h30m-36 5h42"/>
  </svg>`;
 const showNumbers=text=>text.split(/([+−-]?\d+(?:\.\d+)?%?)/g).map((s,n)=>n%2?`<strong>${s}</strong>`:H(s)).join('');
 const actName=n=>['','第一章','第二章','第三章'][n];
 const activeCount=options=>options.filter(o=>o.ready).length;
 const jump=(id,kind,label)=>`<button type="button" data-hall-jump="${H(id)}" data-kind="${kind}">${H(label)}<span aria-hidden="true">↗</span></button>`;
 const cardText=c=>c.zh+' · '+(c.cost<0?'无费用':c.cost+' 费');
 const find=(kind,id)=>p.items.find(i=>i.kind===kind&&i.id===id);
 function syncOption(o){
  const item=find('relic',o.id);
  o.installed=!!item;
  if(item){
   o.zh=item.zh;o.desc=item.desc;o.png=item.png;
   o.ready=item.rarity==='Ancient'&&!/^待实现：/.test(item.preConditionSummary)&&
    (item.hook!=='Custom'||!!(item.customExtraMembers+item.customHookCode).trim());
   o.cards=p.items.filter(c=>c.kind==='card'&&c.id.startsWith(o.id+'_'))
  }else o.cards=o.cards.map(c=>find('card',c.id)||c);
 }
 function seal(o){
  if(o.png)return `<div class="ah-seal ah-png"><img data-fit-item="${H(o.id)}" alt="${H(o.zh)}图标" draggable="false" src="data:image/png;base64,${H(o.png)}"></div>`;
  const art=notes.get(o.preset)?.art;
  return `<div class="ah-seal">${art?`<svg viewBox="0 0 32 32" aria-hidden="true" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" fill="none"><path d="${art}"/></svg>`:icon('relic')}</div>`
 }
 function gift(o,trial,info){
  const title=o.installed?'已加入 · 当前工程':'内置模板 · 未加入';
  const entry=o.installed?find('relic',o.id):{kind:'template',id:o.id,zh:o.zh};
  const n=o.installed?p.items.indexOf(entry):itemKey(entry);
  const cards=o.cards.map(c=>`<div class="ah-extra">${c.png?thumbnail(c):icon('card')}<div>
    ${find('card',c.id)?jump(c.id,'card',cardText(c)):`<b>${H(cardText(c))}</b>`}
    <p>${H(c.desc)}</p></div></div>`).join('');
  return `<article data-hall-option="${H(o.id)}" data-ready="${o.ready}" data-installed="${o.installed}" ${trial?'':'data-index="'+H(n)+'"'}>
   ${trial?'':pickBox(entry,n)}
   <div class="ah-top">${seal(o)}<div><h3>${H(o.zh||o.id)}</h3><span>${title}</span></div>
   <span class="ah-state">${o.ready?'机制可用':'待实现'}</span></div>
   <div class="ah-gain">${showNumbers(info?info.when+' · '+info.gain:o.desc)}</div>
   ${info?.cost?`<p class="ah-cost">${showNumbers(info.cost)}</p>`:''}
   ${cards}
   <div class="ah-bottom">
    ${trial?'':o.installed?deleteButton(entry,n):
      `<button type="button" class="quickDelete" data-hall-hide="${H(o.id)}" title="从本工程移除内置模板 · Ctrl+Z 撤销" aria-label="移除内置模板 ${H(o.zh)}">${icon('del')}</button>`}
    ${info?`<details><summary>设计原文</summary><p>${H(o.desc)}</p></details>`:''}
    <button type="button" data-hall-desk="${H(o.id)}" title="图库与粘贴 · 未加入的遗物和关联卡将一并加入工程">图库</button>
    <button type="button" data-hall-icon="${H(o.id)}" title="${o.installed?'选择 PNG 或拖到本卡，保留其他字段':'换图时将遗物及关联卡加入工程，尚不保存'}">${icon('image')}换图标</button>
    ${o.installed?`<button type="button" data-hall-rename="${H(o.id)}" title="只改显示名，保留脚本和存档 ID">改名</button><button type="button" data-hall-ask="${H(o.id)}" title="在 AI 助手中预填这件遗物，不自动发送">${icon('spark')}聊天改</button>${jump(o.id,'relic','改效果')}`:
      `<button type="button" data-hall-add="${H(o.id)}" title="加入当前工作台并编辑，保存前不写入磁盘">${o.ready?'加入并编辑':'加入草稿'} ＋</button>`}
   </div>
   ${trial?`<button type="button" data-hall-pick="${H(o.id)}" aria-pressed="false">选择${H(o.zh)}</button>`:''}
  </article>`;
 }
 function draw(options,previous){
  const pool=options.filter(o=>o.ready);
  for(let i=0;i<3;i++){
   const j=i+Math.floor(Math.random()*(pool.length-i));
   [pool[i],pool[j]]=[pool[j],pool[i]]
  }
  const picks=pool.slice(0,3);
  if(pool.length>3&&picks.every(x=>previous.includes(x)))picks[2]=pool[3];
  return picks
 }
 let projectId='',chapter=1,requestedAct=0;
 function openAct(n){requestedAct=+n}
 async function render(keepView=false){
  const y=keepView?$('#ancientHall')?.scrollTop:0;
  let query=keepView&&$('#hallSearch')?$('#hallSearch').value:'';
  chapter=requestedAct||(projectId===p.id?chapter:1);
  const keepBox=keepView&&projectId===p.id&&$('#ancientStudio')?.dataset.pane==='Box'&&+$('#ancientStudio').dataset.act===chapter;
  requestedAct=0;projectId=p.id;
  main.innerHTML='<section id="ancientHall" aria-label="先古殿堂"><div class="ah-message" role="status">正在读取三章设计…</div></section>';
  const host=main.firstElementChild;
  let catalog;
  try{catalog=await api('ancientCatalog',previewInput())}
  catch(e){
   if(!host.isConnected)return;
   host.innerHTML=`<div class="ah-message" role="alert">读取先古设计失败：${H(e.message)} <button type="button">重新读取</button></div>`;
   host.querySelector('button').onclick=render;
   return
  }
  if(!host.isConnected)return;
  const {acts,text,originals}=catalog,all=acts.flatMap(a=>a.options);
  const designs=new Set(text.split(/\r?\n/));
  const infoFor=o=>!o.installed&&designs.has(o.zh+'：'+o.desc)?notes.get(o.zh):null;
  let current=acts.find(a=>a.act===chapter),picks=[],original=originals[0],native=false,updating=false;
  all.forEach(syncOption);
  host.innerHTML=`<div class="ah-wrap">
   <div class="ah-hero">${skyline}${crest}
    <div class="ah-name"><h1>先古殿堂</h1><p>三章独立奖励池 <span>·</span> 共 ${all.length} 件设计 <span>·</span> 工程已加入 <b id="hallUsed">${all.filter(o=>o.installed).length}</b> 件</p></div>
    <div class="ah-modes" role="group" aria-label="设计与原版对照">
     <button type="button" id="hallDesigns">自制三章</button><button type="button" id="hallOriginals">原版先古</button>
    </div>
    <button type="button" id="hallPreview" title="将未加入的内置清单填入先古预览草稿，不自动发送">${icon('event')}导入清单</button>
    <button type="button" id="hallPlay" title="保存、编译并替换当前工程的完整模组">⚡ 极速编译替换</button>
    <button type="button" id="hallLaunch" title="通过 Steam 启动游戏">${icon('play')}启动游戏</button>
    <button type="button" id="hallCheck" title="检查先古模组是否生效">检查生效</button>
   </div>
   <div class="ah-acts" role="group" aria-label="选择章节">${acts.map(({act,options})=>`
    <button type="button" data-hall-act="${act}"><span class="ah-numeral" aria-hidden="true">${['','Ⅰ','Ⅱ','Ⅲ'][act]}</span>
     <b>${actName(act)}</b><span class="ah-count">${activeCount(options)} / ${options.length} 可用</span>
    </button>`).join('')}</div>
   <input type="file" id="hallIconFile" hidden accept=".png,image/png">
   <div id="hallStudio"></div>
   <div id="hallBody"></div></div>`;
  const body=host.querySelector('#hallBody');
  function showNative(){
   if(!originals.length){
    body.innerHTML='<div class="ah-message">本地索引中还没有先古之民，请更新原版索引后再查看。</div>';
    return
   }
   body.innerHTML=`<div class="ah-native" role="group" aria-label="原版先古之民">
    ${originals.map(o=>`<button type="button" data-hall-original="${H(o.id)}" aria-pressed="${o===original}" title="${H(o.id)}">${H(o.zh||o.id)}<small>${o.options.length}</small></button>`).join('')}
    </div><div class="ah-bar"><div class="ah-summary"><h2>${H(original.zh||original.id)}</h2>
    <span>本地索引静态推断 · 仅供查阅，不进入自制奖励池</span></div></div>
    <div class="ah-grid" id="hallNativeGrid">${original.options.length?original.options.map(o=>`
     <article data-native-reward="${H(o.id)}">
      <div class="ah-top">${thumbnail({kind:'relic',art:o.art,zh:o.zh})}<div><h3>${H(o.zh||o.id)}</h3><span>${H(o.id)}</span></div></div>
      <div class="ah-gain">${o.desc?showNumbers(o.desc):'本地索引中没有效果说明。'}</div>
     </article>`).join(''):'<div class="ah-message">本地索引未能辨识该先古的奖励，请更新索引。</div>'}</div>`;
   mountThumbs()
  }
  function counts(){
   host.querySelector('#hallUsed').textContent=all.filter(o=>o.installed).length;
   host.querySelectorAll('[data-hall-act]').forEach(b=>{
    const a=acts.find(a=>a.act===+b.dataset.hallAct);
    b.setAttribute('aria-pressed',String(a===current));
    b.querySelector('.ah-count').textContent=`${activeCount(a.options)} / ${a.options.length} 可用`
   });
   const summary=body.querySelector('#hallSummary');
   if(summary){
    const ready=current.options.filter(o=>o.ready),own=ready.filter(o=>o.installed).length;
    summary.textContent=`本章可用 ${ready.length} 件 · 工程 ${own} 件 + 内置 ${ready.length-own} 件`
   }
  }
  function showGrid(){
   current.options.forEach(syncOption);
   const words=query.trim().toLowerCase().split(/\s+/);
   const rows=current.options.filter(o=>{
    const info=infoFor(o);
    const keywords=[o.zh,o.id,o.desc,info?.when,info?.gain,info?.cost,o.ready?'机制可用':'待实现',o.installed?'已加入 当前工程':'未加入 内置',...o.cards.flatMap(c=>[cardText(c),c.id,c.desc])].join(' ').toLowerCase();
    return words.every(w=>keywords.includes(w))
   });
   body.querySelector('#hallGrid').innerHTML=rows.length?rows.map(o=>gift(o,false,infoFor(o))).join(''):
    (query?'<div class="ah-message">本章没有匹配的设计。<button type="button" id="hallClear">清空搜索</button></div>':
      '<div class="ah-message">本章暂无奖励。可恢复已移除的内置项，或请 AI 助手设计新奖励。</div>');
   reflectBatch();mountThumbs()
  }
  function show(){
   host.querySelector('#hallOriginals').setAttribute('aria-pressed',String(native));
   host.querySelector('#hallDesigns').setAttribute('aria-pressed',String(!native));
   host.querySelector('#hallPreview').hidden=native;
   host.querySelector('#hallPlay').hidden=native;
   host.querySelector('#hallLaunch').hidden=native;
   host.querySelector('#hallCheck').hidden=native;
   host.querySelector('.ah-acts').hidden=native;
   host.querySelector('#hallStudio').hidden=native;
   if(native){live.chapter(0);return showNative()}
   all.forEach(syncOption);
   window.ancientStudio.render(host.querySelector('#hallStudio'),current.act,keepBox);
   live.chapter(current.act);
   const {options}=current,available=activeCount(options);
   if(picks.length){
    body.innerHTML=`<div class="ah-bar"><div class="ah-summary"><h2>三选一</h2><span id="hallSummary"></span></div>
      <button type="button" id="hallBack">返回全览</button><button type="button" id="hallRedraw">${icon('refresh')}重抽</button></div>
      <div id="hallOutcome" aria-live="polite"></div>
      <div class="ah-grid" id="hallTrial">${picks.map(o=>gift(o,true,infoFor(o))).join('')}</div>`;
    mountThumbs();
   }else{
    body.innerHTML=`<div class="ah-bar"><div class="ah-summary"><h2>奖励一览</h2>
     <span id="hallSummary"></span></div>
     ${current.hidden.length?`<button type="button" id="hallRestore">恢复已移除内置项 (${current.hidden.length})</button>`:''}
     <label class="ah-filter">${icon('search')}<input type="search" id="hallSearch" placeholder="搜索本章名称或效果" aria-label="搜索本章名称或效果" value="${H(query)}"></label>
     <button type="button" id="hallDraw" ${available<3?'disabled title="可用奖励不足 3 件"':'title="从本章可用奖励中抽取，不写入工程"'}>${icon('card')}试抽三选一</button>
     </div><p class="ah-guide">「改名」和「换图标」只改外观，不重建机制和存档 ID。可拖入 PNG。未加入的遗物会连同关联卡一起加入，按 Ctrl+S 保存。</p>
     <div class="ah-grid" id="hallGrid"></div>`;
    body.querySelector('#hallSearch').oninput=e=>{query=e.target.value;showGrid()};
    showGrid()
   }
   counts()
  }
  function choose(id,scroll=true){
   const o=picks.find(x=>x.id===id);
   syncOption(o);
   const info=infoFor(o);
   body.querySelectorAll('[data-hall-pick]').forEach(b=>{
    const selected=b.dataset.hallPick===id;
    b.setAttribute('aria-pressed',String(selected));
    b.closest('article').classList.toggle('ah-picked',selected)
   });
   body.querySelector('#hallOutcome').innerHTML=`<div id="hallResult" tabindex="-1">
    <div>${seal(o)}<b>试选结果 · 获得遗物「${H(o.zh||o.id)}」</b><span>试选不改动工程</span></div>
    <p>${info?H(info.when)+'：'+showNumbers(info.gain+info.cost):showNumbers(o.desc)}</p>
    ${o.cards.length?`<p>附带卡牌：${o.cards.map(c=>H(cardText(c))).join('、')}</p>`:''}
   </div>`;
   mountThumbs();
   if(scroll)body.querySelector('#hallResult').scrollIntoView({block:'nearest'})
  }
  function repaint(id){
   const o=all.find(o=>o.id===id);
   syncOption(o);
   counts();
   const tile=[...body.querySelectorAll('[data-hall-option]')].find(a=>a.dataset.hallOption===id);
   if(!tile)return;
   const y=tile.getBoundingClientRect().top,chosen=tile.classList.contains('ah-picked');
   const fragment=document.createElement('template');
   fragment.innerHTML=gift(o,picks.length>0,infoFor(o));
   const next=fragment.content.firstElementChild;
   tile.replaceWith(next);mountThumbs();
   if(chosen)choose(id,false);
   host.scrollTop+=next.getBoundingClientRect().top-y
  }
  function draft(message,mode){return taskDesk.prefill(message,mode)}
  async function readIcon(file){
   if(file.size>24*1024*1024||!(file.type==='image/png'||(!file.type&&/\.png$/i.test(file.name))))
    throw Error('请选择 1 张不超过 24 MB 的 PNG 图标。');
   const png=await new Promise((resolve,reject)=>{
    const reader=new FileReader();
    reader.onload=()=>resolve(reader.result.split(',')[1]);
    reader.onerror=()=>reject(reader.error);
    reader.readAsDataURL(file)
   });
   await api('codex/png',{png});
   return png
  }
  const locked=()=>busy||workshopAI.running||taskDesk.committing;
  async function addOrChange(id,file){
   if(updating||locked())return say('请等当前换图、写入或构建完成。');
   const project=p,projectId=p.id,existing=find('relic',id);
   updating=true;
   try{
    const png=file?await readIcon(file):'';
    const items=existing?[]:await api('ancientPick',{projectId,id});
    if(!host.isConnected||p!==project||p.id!==projectId)return;
    if(locked()||existing!==find('relic',id))return say('工程状态已改变，请重新操作。',true);
    const added=items.filter(x=>{
     const taken=p.items.find(i=>i.id.toLowerCase()===x.id.toLowerCase());
     if(!taken)return true;
     if(taken.kind==='card'&&x.kind==='card'&&taken.id===x.id)return false;
     throw Error('工程中已有同名 ID「'+x.id+'」，未覆盖。')
    });
    const relic=existing||items[0];
    if(file){relic.png=png;relic.artFit=autoFit.standard()}
    if(added.length){
     p.items.push(...added);
     if(batch.delete('template:'+id))batch.add(itemKey(relic))
    }
    dirty=true;buildResult=null;
    live.select(relic.id,'图标已更新');
    if(!file){
     go('relic',p.items.indexOf(relic));
     say('已加入「'+relic.zh+'」'+(added.length>1?'及关联卡':'')+'，尚未保存。');
     return
    }
    shell();
    repaint(id);
    say('已'+(existing?'更换':'加入并更换')+'「'+relic.zh+'」图标'+(added.length>1?'，已添加关联卡':'')+'。按 Ctrl+S 保存。')
   }catch(error){report(error)}
   finally{updating=false}
  }
  const file=host.querySelector('#hallIconFile');
  file.onchange=()=>{
   if(file.files.length)addOrChange(file.dataset.id,file.files[0]);
   file.value=''
  };
  body.ondragover=e=>{
   const tile=e.target.closest('[data-hall-option]');
   if(!tile||!e.dataTransfer.types.includes('Files'))return;
   e.preventDefault();e.stopPropagation();
   e.dataTransfer.dropEffect='copy';tile.classList.add('ah-drop')
  };
  body.ondragleave=e=>{
   const tile=e.target.closest('[data-hall-option]');
   if(tile&&!tile.contains(e.relatedTarget))tile.classList.remove('ah-drop')
  };
  body.ondrop=e=>{
   const tile=e.target.closest('[data-hall-option]');
   if(!tile)return;
   e.preventDefault();e.stopPropagation();tile.classList.remove('ah-drop');
   if(e.dataTransfer.files.length!==1)return say('请一次拖入 1 张 PNG 图标。',true);
   return addOrChange(tile.dataset.hallOption,e.dataTransfer.files[0])
  };
  function rename(id){
   if(locked()||updating)return say('请等待当前写入完成。');
   const item=find('relic',id),tile=body.querySelector('[data-hall-option="'+CSS.escape(id)+'"]');
   const heading=tile.querySelector('h3'),field=document.createElement('input');
   if(heading.firstElementChild)return heading.firstElementChild.focus();
   const before=item.zh,english=item.en;
   field.value=before;field.maxLength=64;field.className='ah-rename';
   field.setAttribute('aria-label','遗物显示名');field.title='回车确定，Esc 取消 · ID 与脚本不变';
   heading.replaceChildren(field);
   function update(name){
    item.zh=name;
    if(english===before)item.en=name;
    dirty=true;buildResult=null;
    live.select(id,'仅改显示名 · 机制不变');status()
   }
   field.oninput=()=>{
    const name=field.value.trim();
    const ok=!!name&&!/[\[\]{}\p{Cc}]/u.test(name);
    field.setCustomValidity(ok?'':'请填写显示名，不能包含格式标签。');
    if(ok&&name!==item.zh)update(name)
   };
   field.onkeydown=e=>{
    if(e.isComposing)return;
    if(e.key==='Escape'){e.preventDefault();if(item.zh!==before)update(before);field.value=before;field.setCustomValidity('');field.blur()}
    if(e.key==='Enter'&&field.reportValidity()){e.preventDefault();field.blur()}
   };
   field.onblur=()=>{
    if(!field.isConnected||item!==find('relic',id))return;
    heading.textContent=item.zh;
    if(!field.validity.valid)say('无效名称，保留最后一次有效输入。',true);
    else if(item.zh!==before)say('已改为「'+item.zh+'」，机制和 ID 不变。Ctrl+S 保存。');
    if(item.zh!==before){
     // Renaming the replacement must not resurrect the previous built-in.
     marquee.rememberName(item,before);
     if(db.ancientTemplates.some(t=>t.id!==id&&t.id[7]===id[7]&&(t.zh===item.zh||t.zh===before))){
      shell();render(true);return
     }
     syncOption(all.find(o=>o.id===id));
     const icon=tile.querySelector('.ah-png img'),pick=tile.querySelector('[data-hall-pick]');
     if(icon)icon.alt=item.zh+'图标';
     if(pick)pick.textContent='选择'+item.zh;
     if(tile.classList.contains('ah-picked'))choose(id,false);
     shell()
    }
   };
   field.focus();field.select()
  }
  host.onclick=async e=>{
   const b=e.target.closest('button');
   if(!b||b.closest('#hallStudio'))return;
   const {hallAct,hallPick,hallJump,hallOriginal,hallIcon,hallAsk,hallAdd,kind}=b.dataset;
   if(b.dataset.hallHide)return marquee.remove([{kind:'template',id:b.dataset.hallHide}]);
   if(b.id==='hallRestore')return marquee.restoreTemplates(current.hidden);
   if(b.dataset.hallRename)return rename(b.dataset.hallRename);
   if(b.dataset.hallDesk){
    const id=b.dataset.hallDesk;
    return imageDesk.open({name:'遗物 · '+id,valid:()=>host.isConnected&&!updating&&!locked(),
     apply:row=>addOrChange(id,imageDesk.asFile(row.png))})
   }
   if(hallIcon){
    if(updating||locked())return say('请等当前换图、写入或构建完成。');
    file.dataset.id=hallIcon;file.click();return
   }
   if(hallAsk)return taskDesk.artTarget(hallAsk).catch(report);
   if(hallJump){
    const target=find(kind,hallJump);
    if(!target)return say('该条目已不在当前工程中。',true);
    go(target.kind,p.items.indexOf(target));
    return
   }
   if(hallPick)return choose(hallPick);
   if(hallAdd)return addOrChange(hallAdd);
   if(b.id==='hallCheck')return window.workbench.verify();
   if(b.id==='hallLaunch')return launchGame().catch(report);
   if(b.id==='hallPlay'){
    if(updating)return say('正在载入图标，请稍后再试。');
    return quickReplace()
   }
   if(b.id==='hallPreview'){
    const sheet=acts.map(a=>{
     const lines=a.options.filter(o=>!find('relic',o.id)).map(o=>o.zh+'：'+o.desc);
     return lines.length?[actName(a.act)+'：',...lines].join('\n'):''
    }).filter(Boolean).join('\n\n');
    if(!sheet)return say('三章没有可导入的内置项。');
    return draft(sheet,'ancient')
   }
   if(b.id==='hallOriginals'||b.id==='hallDesigns')native=b.id==='hallOriginals';
   else if(hallOriginal)original=originals.find(o=>o.id===hallOriginal);
   else if(hallAct){chapter=+hallAct;current=acts.find(a=>a.act===chapter);picks=[];query=''}
   else if(b.id==='hallDraw'||b.id==='hallRedraw')picks=draw(current.options,picks);
   else if(b.id==='hallBack')picks=[];
   else if(b.id==='hallClear')query='';
   else return;
   show();
   host.scrollTop=0
  };
  show();
  if(y)host.scrollTop=y;
  host.dataset.ready='true'
 }
 return {render,openAct,get act(){return chapter}}
})();
