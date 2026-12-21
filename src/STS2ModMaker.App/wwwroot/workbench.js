'use strict';
window.workbench=(()=>{
 icons.home='M2 11 12 2l10 9M5 10v11h5v-7h4v7h5V10';
 icons.ancients='m12 2 9 10-9 10-9-10zM8 15l4-8 4 8zM2 4h3m14 0h3';
 icons.pencil='M4 16 17 3l4 4L8 20l-5 1zM14 6l4 4';
 const shelves={card:'卡牌图鉴',event:'事件分支',relic:'遗物图鉴'};
 function navigation(){
  const link=(target,mark=target,text=labels[target])=>`<button data-go="${target}" ${page===target?'class="on" aria-current="page"':''}>${icon(mark)}${text}</button>`;
  const shelf=k=>`<div class="wbNav">${link(k+'Shelf',k,shelves[k])}<button data-go="${k}" class="wbPen ${page===k?'on':''}" aria-label="编辑${labels[k]}" title="直接编辑${labels[k]}">${icon('pencil')}</button></div>`;
  return `<h3>工作台</h3>${link('home','home','创作首页')}${link('overview','overview','工程总览')}
   <h3>内容创作</h3>${link('ancients','ancients','先古殿堂')}${['card','event','relic'].map(shelf).join('')}
   ${['potion','character','monster','encounter'].map(k=>link(k)).join('')}
   <h3>工具</h3>${['library','settings','build'].map(k=>link(k)).join('')}`
 }
 const panorama=`<svg class="wbSky" viewBox="0 0 1050 228" preserveAspectRatio="xMaxYMid slice" aria-hidden="true">
  <defs>
   <linearGradient id="wbGlow" x2="0" y2="1"><stop stop-color="#182940"/><stop offset=".58" stop-color="#437481"/><stop offset="1" stop-color="#ffce91"/></linearGradient>
   <linearGradient id="wbSun" x2="0" y2="1"><stop stop-color="#ffe6a7"/><stop offset="1" stop-color="#ebac77"/></linearGradient>
   <linearGradient id="wbFade"><stop stop-color="#101c2c"/><stop offset=".35" stop-color="#101c2c" stop-opacity=".96"/><stop offset=".74" stop-color="#112031" stop-opacity="0"/></linearGradient>
   <path id="wbPine" d="M0 0l-5 14 3-1-6 12 4-2-7 13h22L4 23l4 2-6-12 3 1Z"/>
   <path id="wbStar" d="m0-6 1 5 4 1-4 1-1 6-1-6-4-1 4-1Z"/>
  </defs>
  <path fill="url(#wbGlow)" d="M0 0h1050v228H0z"/>
  <g opacity=".55" stroke="#eed198" fill="none"><circle cx="801" cy="103" r="96"/><circle cx="801" cy="103" r="80"/><path d="M651 104h310m-236-77 149 149M712 192 888 16"/></g>
  <circle cx="801" cy="103" r="69" fill="url(#wbSun)"/>
  <g fill="#ffe7ad">${[[635,39],[942,31],[577,86],[690,72],[1021,51],[878,27],[529,31],[904,104]].map(([x,y])=>`<use href="#wbStar" x="${x}" y="${y}"/>`).join('')}
  ${Array.from({length:73},(_,i)=>`<circle cx="${470+i*79%580}" cy="${8+(i*i*43)%125}" r="${i%2+.5}" opacity=".62"/>`).join('')}</g>
  <path fill="#90b5ad" opacity=".45" d="m479 114 121-9 64 6 59-3-66 9zm349-2 126-15 31 5 45-5-12 12z"/>
  <path fill="#416c76" d="M350 228 542 68l97 82 51-36 101 62 80-31 87-83 92 82v84Z"/>
  <path fill="#87aca9" d="m484 116 58-48 52 44-40-23-7 13-7-23-28 32 1-13zm426-8 48-46 46 42-42-26 8 29-16-21-21 33 3-20z"/>
  <path fill="#274958" d="M360 228 516 121l74 30 28-26 93 46 44-10 112 25 63-53 18 6 102-63v152Z"/>
  <g fill="#142e40"><path d="M428 228 556 162l31 22 98-15 79 43 155-10 88-74 43 5v95Z"/>
  <path d="M745 196v-55l-12 1 24-32 12 13 14-28-10-2 17-30 11-47 10 47 17 30-10 2 13 32 15-21 23 34-11-2v60Z"/></g>
  <g fill="#0e1d2c"><path d="m801 16 9 46 18 31-25-10v54l16-21 12 11 15-21 1 33 22 1-11 4v54h-35l-26-17 4-75-28-13 20-24Z"/>
  <path d="m0 201 562-16 104 25 70-33 35-5 29-22 63 26 19 25 67-21 101-30v84H0Z"/>
  ${Array.from({length:46},(_,i)=>`<use href="#wbPine" transform="translate(${i<24?448+i*11:920+(i-24)*7} ${(i<24?163:159)-(i*7%21)+(i<24?i:-i+24)}) scale(${1+i%4*.22})"/>`).join('')}</g>
  <g fill="#f2c47d"><path d="M796 77l4-11 3 11-3 7zm-42 62 3-7 2 7v8h-5zm87 2 3-7 2 7v8h-5zm-47-35h3v11h-3zm10 0h3v11h-3zM782 137h4v11h-4zm33-2h4v11h-4z"/>
  <path d="M793 163v-11q7-23 14 0v11zm-7 6h28l3 3h-34zm-7 9h42l4 4h-50zm-9 12h60l6 5h-72zm-14 18h88l9 7H747Z" opacity=".8"/></g>
  <path fill="url(#wbFade)" d="M0 0h1050v228H0z"/>
 </svg>`;
 const plates={
  card:'<g transform="rotate(13 55 54)"><rect x="36" y="18" width="50" height="71" rx="5" fill="#1b4853"/><rect x="43" y="25" width="36" height="57" rx="2" opacity=".5"/></g><g transform="rotate(-11 50 50)"><rect x="19" y="15" width="51" height="74" rx="5" fill="#13363e"/><rect x="25" y="21" width="39" height="62" rx="2" opacity=".5"/><path d="m33 62 14-29 10-6-1 12-18 26Zm-4-6 13 10m-8-4-6 10" fill="currentColor"/></g>',
  event:'<path d="M25 22h55v61H25z" fill="#392f2b"/><path d="M30 14h54q12 0 6 15H77V20q0-6 7-6M25 23q0-9 6-9H80M77 29v54q0 9-8 9H21q-10 0-7-14h47q-2 14 8 14" fill="#614735"/><path d="M51 70V54L36 40m15 14 15-14M51 54V31"/><path d="m45 31 6-6 6 6-6 6zm-13 9 4-4 4 4-4 4zm30 0 4-4 4 4-4 4z" fill="currentColor"/>',
  ancients:'<circle cx="52" cy="48" r="37" opacity=".4"/><path d="M11 48h82M52 3v90M22 19l60 60M22 79l60-60" opacity=".5"/><path d="M52 11 80 47 52 82 24 47Z" fill="#372e52"/><path d="M52 11 40 47l12 35 12-35ZM24 47h56"/><path d="M52 28 64 47 52 65 40 47Z" fill="#c6a3ee"/><path d="M30 79 19 92h66L74 79m-46 7h48"/>'
 };

 let latest,receipt;
 function changed(before,after,undo,reason){
  const edits=[];
  const byId=new Map(before.items.map(i=>[i.id,i]));
  const names={zh:'名称',desc:'说明',cost:'费用',costUp:'升级费用',effects:'效果',customHookCode:'触发逻辑',customExtraMembers:'机制代码',customOnPlayCode:'出牌逻辑',pages:'事件分支',png:'图标',vars:'变量'};
  for(const i of after.items){
   const prev=byId.get(i.id);byId.delete(i.id);
   if(!prev){edits.push({id:i.id,summary:'新增 '+labels[i.kind]});continue}
   const fields=Object.keys(i).filter(k=>!sameData(prev[k],i[k]));
   if(!fields.length)continue;
   const summary=fields.map(k=>(names[k]||k)+(typeof i[k]==='number'?' '+prev[k]+' → '+i[k]:'')).join(' · ');
   edits.push({id:i.id,summary})
  }
  latest={id:after.id,edits,summary:(reason||(undo?'助手已撤销':'助手已写入'))+' · 更新 '+edits.length+' 项'+(byId.size?' · 移除 '+byId.size+' 项':'')}
 }
 function deployed(message,submitted){receipt={id:submitted.id,message,snapshot:captureData(submitted)}}
 async function verify(){
  if(busy||taskDesk.committing)return say('正在写入，请稍后检查。');
  const project=p,snapshot=captureData(p);
  try{
   const msg=await api('ancientCheck',{project});
   if(p!==project||!sameData(snapshot,p))return say('检查期间设计发生变化，请重试');
   deployed(msg,p);live.checked(msg);
   $('#status').textContent=msg;
   if($('#wbReceipt'))$('#wbReceipt').textContent=msg;
   say(msg)
  }catch(e){report(e)}
 }
 function canvas(){
  const scenes=p.ancientScenes;
  const note=latest?.id===p.id?latest:null;
  const stamp=receipt?.id===p.id&&sameData(receipt.snapshot,p)?receipt.message:'';
  if(!scenes.length&&!p.items.length&&!stamp&&!note)return '';
  const byId=new Map(p.items.map(i=>[i.id,i]));
  const updated=new Map(note?.edits.map(e=>[e.id,e.summary]));
  const ordered=[...updated.keys(),...p.items.map(i=>i.id).reverse().filter(id=>!updated.has(id))];
  const tiles=scenes.map(s=>`<button class="wbShot" data-wb-act="${s.act}"><span class="wbLayers">${s.background?'<img class="wbBg" alt="" src="data:image/png;base64,'+H(s.background)+'">':''}${s.portrait?'<img alt="" class="wbActor" src="data:image/png;base64,'+H(s.portrait)+'">':''}${!s.portrait&&!s.background?icon('ancients'):''}</span><span><b>${H(s.name||(s.replaceOriginal===false?'游戏原名':'第'+'一二三'[s.act-1]+'章先古'))}</b><small>第${s.act}章 · ${[s.background&&'背景',s.portrait&&'立绘',s.replaceOriginal!==false&&(s.voice||s.farewellVoice)&&'语音',(s.portraitMotion?.frames.length||s.backgroundMotion?.frames.length)&&'动画'].filter(Boolean).join(' + ')||'角色'}</small></span></button>`);
  for(const id of ordered){
   const i=byId.get(id);if(!i)continue;
   const detail=[updated.get(id),i.desc].filter(Boolean).join(' · ')||labels[i.kind];
   const n=p.items.indexOf(i);
   tiles.push(`<div class="wbRow" data-index="${n}">${pickBox(i,n)}
    <button class="wbShot" data-wb-id="${H(id)}" title="${H(detail)}"><span class="wbLayers">${i.png?'<img alt="" class="wbIcon" src="data:image/png;base64,'+H(i.png)+'">':icon(i.kind)}</span><span><b>${H(i.zh||i.id)}</b><small>${H(detail)}</small></span></button>
    ${deleteButton(i,n)}</div>`);
  }
  return `<section id="wbCanvas" aria-label="工程实况"><div class="wbTitle"><h2>当前画面</h2><span id="wbSaveState">${dirty?'● 尚未保存':note?H(note.summary):'工程已保存'}</span><button id="wbVerify" class="thin">检查先古生效</button></div>
    <div class="wbShots">${tiles.join('')}</div><div id="wbReceipt">${stamp?'上次结果：'+H(stamp):''}</div></section>`
 }
 function home(){
  const tile=(kind,title,hint,tag)=>`<button class="wbTile wb-${kind}" data-go="${kind==='ancients'?kind:kind+'Shelf'}">
    <svg viewBox="0 0 104 104" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${plates[kind]}</svg>
    <small>${tag}</small><strong>${title}</strong><span>${hint}</span><i aria-hidden="true">↗</i></button>`;
  const count=kind=>p.items.filter(i=>i.kind===kind).length;
  main.innerHTML=`<section id="workHome" aria-label="创作首页">
   ${live.stage()}
   <div class="wbBanner">${panorama}
    <div class="wbCopy"><small>✦　尖 塔 工 坊　 /　 创 作 台</small>
    <h1>${activeProject||dirty?H(p.name):'从哪里开始？'}</h1>
    <p>${activeProject||dirty?`${p.items.length} 项成果　·　${p.powers.length} 种能力　·　${Object.keys(p.framework).length} 个框架文件`:'当前是空白工作台。浏览和试选不会写入工程。'}</p>
    <div class="row">${activeProject||dirty?'<button data-go="overview" class="primary">打开工程总览</button>':btn('new','新建工程','plus','primary')}${btn('import','导入工程','folder')}<button id="homeFast">${icon('build')}极速造卡</button></div></div>
   </div>
   ${canvas()}
   <div class="wbTitle"><h2>浏览与创作</h2><button class="thin ghost" data-go="library">${icon('library')}原版资料库　›</button></div>
   <div class="wbTiles">${tile('ancients','先古殿堂','奖励 · 图标 · 背景与角色','三章设计　/　原版先古')}${tile('event','事件分支','逐页查看选项和去向','工程内 '+count('event')+' 个事件')}${tile('card','卡牌图鉴','费用、效果与升级对比','工程内 '+count('card')+' 张牌')}</div>
   <div class="wbShortcuts">${['relic','potion','character','monster','encounter'].map(k=>`<button data-go="${k==='relic'?'relicShelf':k}">${icon(k)}${labels[k]}<span>${count(k)}</span></button>`).join('')}</div>
  </section>`;
  live.paint();
  $('#homeFast').onclick=()=>$('#fastOpen').click();
  if($('#wbCanvas')){
   $('#wbVerify').onclick=verify;
   document.querySelectorAll('[data-wb-act]').forEach(b=>sceneMotion.paint(b.querySelector('.wbLayers'),p.ancientScenes.find(s=>s.act===+b.dataset.wbAct)));
   $('.wbShots').onclick=e=>{
    const b=e.target.closest('.wbShot');
    if(!b)return;
    if(b.dataset.wbAct){ancientHall.openAct(+b.dataset.wbAct);return go('ancients')}
    const n=p.items.findIndex(i=>i.id===b.dataset.wbId);
    if(n>=0)go(p.items[n].kind,n)
   }
  }
 }
 return {navigation,home,changed,deployed,verify}
})();
