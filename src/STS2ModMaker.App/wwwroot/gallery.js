'use strict';
window.workGallery=(()=>{
 const pagesize=12;
 const actName=a=>group('act').find(m=>m.name===a)?.zh||({Overgrowth:'密林',Underdocks:'暗港',Hive:'巢穴',Glory:'荣耀'}[a]||a);
 const cost=(i,plus)=>i.cost<0?'X':i.cost+(plus?i.costUp:0);
 const name=i=>i.zh||i.en||i.id;
 const stat=(text,cls='')=>`<span class="wgStat ${cls}">${H(text)}</span>`;

 // A hand-drawn plate for an empty slot. It never becomes part of the project.
 function engraving(kind){
  const emblem={
   card:'<path d="M136 99 177 39l19-7-3 20-51 52z" fill="#9be2d7"/><path d="M136 99 196 32l-3 20-51 52z" fill="#318298"/><path d="m129 98 13 11-22 23-9-8z" fill="#95573e"/><path d="m114 80 16 14 17 13 13 18-22-12-14-15z" fill="#efc17b"/>',
   event:'<path d="M116 131V78q0-32 34-50 34 18 34 50v53h-14V77q0-21-20-34-20 13-20 34v54z" fill="#354d66"/><path d="M123 128V78q0-25 27-43 27 18 27 43v50M129 53l-16-14 4 22m54-8 16-14-4 22" fill="none"/><path d="M146 104h8l28 45h-64z" fill="#bca074"/>',
   relic:'<path d="m150 26 34 50-34 52-34-52z" fill="#297681"/><path d="m150 26 34 50-34-9-34 9z" fill="#8cdbce"/><path d="m150 26 34 50-34 52-34-52zm0 22 14 28-14 29-14-29z" fill="none" stroke-width="3"/><path d="m150 53 9 23-9 21-9-21z" fill="#ffe4aa"/>'
  };
  return `<svg class="wgEtching" viewBox="0 0 300 160" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
   <g fill="none" stroke="#d4bc87"><circle cx="150" cy="78" r="62" opacity=".45"/><circle cx="150" cy="78" r="54" opacity=".3"/>
    <path d="M150 0v22m0 111v30M22 78h68m120 0h68M64 34v12m-6-6h12m166 57v10m-5-5h10m-25-73v6m-3-3h6" opacity=".75"/></g>
   <path fill="#428698" opacity=".55" d="M0 81 43 61l18 21 23-12 43 42 57 10 43-51 12 11 35-34 26 27v85H0z"/>
   <path fill="#183d51" d="m0 65 49 35 33-10 54 40h32l34-20 44-18 24-24 30 26v66H0z"/>
   <g stroke="#f3cc83" stroke-linejoin="round" stroke-width="1.4">${emblem[kind]}</g>
   <path fill="#0f2236" d="m0 102 58 20 36-5 43 23 59-12 32-21 39 10 33-22v65H0z"/>
   <path stroke="#78b8ad" fill="none" opacity=".38" d="m0 113 67 19 28-3 44 19 63-11 28-19 42 9 28-23"/>
  </svg>`
 }
 function art(i){
  const local=i.png,reference=!local && i.art && !i.art.endsWith('/beta.tres');
  return `<span class="wgArt"${reference?' data-art="'+H(i.art)+'"':''}>${local?'<img data-fit-item="'+H(i.id)+'" loading="lazy" alt="" src="data:image/png;base64,'+H(local)+'">':engraving(i.kind)}</span>`
 }

 function values(i){
  const map=new Map();
  vars(i).forEach((key,n)=>{if(key&&!map.has(key))map.set(key,i.effects[n])});
  i.vars.forEach(v=>map.set(v.name,v));
  return map
 }
 function description(i,text,plus){
  const map=values(i);
  return H(text).replace(/\{([_\p{L}][_\p{L}\p{Nd}]*)(?::diff\(\))?\}/gu,(_,key)=>
   map.has(key)?'<b>'+varNumber(map.get(key),plus)+'</b>':'【'+H(varLabel(i,key))+'】')
   .replace(/\[gold\]/g,'<b>').replace(/\[\/gold\]/g,'</b>')
 }
 function traits(i){
  if(i.kind==='event')return [...i.acts.map(actName),i.pages.length+' 屏',i.pages.reduce((n,q)=>n+q.choices.length,0)+' 个选项'];
  if(i.kind==='relic')return [labelFor(i.rarity),labelFor(i.hook)];
  return [labelFor(i.type),labelFor(i.rarity),labelFor(i.target),...i.keywords.map(labelFor)]
 }
 function facets(i){
  const list=i.kind==='event'?i.acts.map(actName):i.kind==='card'?[labelFor(i.type),cost(i,false)+' 费',...i.keywords.map(labelFor)]:[labelFor(i.hook)];
  if(i.kind!=='event')list.push(labelFor(i.rarity));
  const effects=i.kind==='event'?i.pages.flatMap(q=>q.choices.flatMap(c=>c.effects)):i.effects;
  return [...new Set(list.concat(effects.map(e=>ops[e.op]||e.op)).filter(Boolean))]
 }
 function tile(row,selected,plus){
  const {i,n}=row,story=i.kind==='event';
  return `<article class="wgCard" data-index="${n}">${pickBox(i,n)}${deleteButton(i,n)}
   <button class="wgTile" data-gallery-item="${n}" aria-pressed="${n===selected}" title="${H(name(i))}">
   ${art(i)}${i.kind==='card'?'<span class="wgPrice">'+cost(i,plus)+'</span>':''}
   <span class="wgTileInfo"><strong>${H(name(i))}${plus?' +':''}</strong><small>${H(traits(i).slice(0,story?4:2).join(' · '))}</small>
   <span class="wgExcerpt">${description(i,story?i.pages[0]?.text:i.desc,plus)||'尚未填写描述'}</span></span></button></article>`
 }
 function mechanics(i,plus){
  const isCard=i.kind==='card',map=values(i),keys=vars(i);
  let stats=isCard?stat('费用 '+cost(i,false)+(i.costUp?' → '+cost(i,true):''),'golden'):'';
  i.effects.forEach((e,n)=>{
   const value=map.get(keys[n]);
   const label=e.op==='code'?'自定义效果':(ops[e.op]||e.op)+(e.ref?' · '+workshopName(e.ref,e.op==='spawn'?'card':e.op):'');
   stats+=stat(label+(value?' '+varNumber(value,false)+(isCard&&value.up?' → '+varNumber(value,true):''):''),plus&&value?.up?'gain':'')
  });
  const notes=[i.preConditionSummary,i.postConditionSummary,i.customPower?.zh,i.counter?'带计数器':''].filter(Boolean);
  return `<div class="wgText">${description(i,i.desc,plus)||'尚未填写描述'}</div>
   ${stats?'<h3>效果与数值</h3><div class="wgStats">'+stats+'</div>':''}
   ${notes.length?'<h3>触发与联动</h3><p>'+H(notes.join(' · '))+'</p>':''}
   ${i.kind==='relic'&&i.flavor?'<p class="wgLore">'+H(i.flavor)+'</p>':''}`
 }
 function eventEffect(i,e){
  const refKind=({card:'card',relic:'relic',fight:'encounter'})[e.op];
  if(refKind)return stat(ops[e.op]+' · '+workshopName(e.ref,refKind),e.op==='fight'?'golden':'gain');
  if(e.op==='code')return stat('自定义结算');
  if(e.op==='randomCard'||e.op==='randomRelic')return stat(ops[e.op],'gain');
  const label=({loseGold:'支付金币',loseHp:'失去生命',loseMaxHp:'降低生命上限'})[e.op]||ops[e.op]||e.op;
  return stat(label+' '+effectAmount(i,e),e.op.startsWith('lose')?'loss':'gain')
 }
 function route(i,c,n){
  const to=c.next,fight=fightOf(c),linked=!fight&&to>=0&&i.pages[to];
  const next=fight?'进入战斗':to<0?'结束':linked?'第 '+(to+1)+' 屏':'目标缺失';
  const needs=gates(c).map(g=>g.text);
  const extras=[c.preConditionSummary,c.postConditionSummary,c.customCode?'含自定义结算':''].filter(Boolean);
  const tag=linked?'button':'div';
  return `<${tag} class="wgChoice" ${linked?'data-gallery-next="'+to+'"':''}>
   <span class="wgRoute"><b>${n+1}. ${H(c.zh||'未命名选项')}</b><em>→ ${next}</em></span>
   ${needs.length?'<small>门槛 · '+H(needs.join('，'))+'</small>':''}
   ${c.text?'<span>'+description(i,c.text,false)+'</span>':''}
   ${c.effects.length?'<span class="wgStats">'+c.effects.map(e=>eventEffect(i,e)).join('')+'</span>':''}
   ${extras.length?'<small>'+H(extras.join(' · '))+'</small>':''}
  </${tag}>`
 }
 function story(i,n){
  const q=i.pages[n];
  if(!q)return '<p>尚未添加开场。</p>';
  return `<div class="wgPages" aria-label="切换事件画面">${i.pages.map((_,j)=>`<button data-gallery-page="${j}" aria-pressed="${n===j}">${j===0?'开场':'第 '+(j+1)+' 屏'}</button>`).join('')}</div>
   <p class="wgText">${description(i,q.text,false)||'尚未填写剧情'}</p>
   ${q.choices.map((c,j)=>route(i,c,j)).join('')||'<div class="wgEnding">本条路线结束</div>'}
   ${i.spawn.summary||i.preConditionSummary?'<h3>出现条件</h3><p>'+H(i.spawn.summary||i.preConditionSummary)+'</p>':''}`
 }

 function render(kind){
  const title=labels[kind],card=kind==='card',event=kind==='event',unit=card?'张':event?'个':'件';
  const rows=p.items.map((i,n)=>({i,n})).filter(row=>row.i.kind===kind);
  const sample=template.items.find(i=>i.kind===kind);
  const originals=group(kind).filter(m=>m.zh);
  const empty=!rows.length;
  for(const row of rows){
   const i=row.i;
   row.tags=facets(i);
   row.query=[i.zh,i.en,i.id,i.desc,...row.tags,...traits(i),i.preConditionSummary,i.postConditionSummary,
    ...i.pages.flatMap(q=>[q.text,...q.choices.flatMap(c=>[c.zh,c.text])])].join(' ').toLowerCase()
  }
  const filters=[...new Set(rows.flatMap(r=>r.tags))];
  let selected=rows[0],plus=false,screen=0,offset=0;
  main.innerHTML=`<section id="workGallery" data-kind="${kind}">
   <div class="wgHead">
    <div class="wgHeading"><span>${icon(kind)}</span><h1>${title}画廊</h1><small>${rows.length} ${unit}作品</small></div>
    <button id="galleryLibrary">${icon('library')}原版资料库</button>
    <button id="galleryNew" class="wgPrimary">${icon('plus')}新建${title}</button>
   </div>
   <div class="wgBody">
    <div class="wgList">
     ${empty?`<section id="galleryEmpty">
      <div><h2>${{card:'创作第一张卡牌',event:'写下第一个事件',relic:'设计第一件遗物'}[kind]}</h2>
      <p>${{card:'从费用、伤害和升级开始。',event:'先写一段开场，再为每个选择安排去向。',relic:'选择触发时机，再添加战斗效果。'}[kind]}</p>
      <button data-gallery-new>${icon('plus')}从空白开始</button><button id="gallerySample">预览示例</button></div>${engraving(kind)}
     </section>`:''}
     <div class="wgTools">
      ${empty?'<b>本机原版</b>':''}
      <div class="wgSearch">${icon('search')}<input id="gallerySearch" type="search" placeholder="${empty?'搜索原版'+title:'搜索名称、效果或标识'}" aria-label="搜索${title}"></div>
      ${empty?'':`<select id="galleryFilter" aria-label="按类型或机制筛选"><option value="">全部机制</option>${filters.map(v=>option(v,v,false)).join('')}</select>`}
      <small id="galleryCount" role="status"></small>
     </div>
     <div class="wgResults"><div id="galleryGrid"></div><div class="wgPager"></div></div>
    </div>
    <section id="galleryDetail" aria-label="${title}详情"></section>
   </div></section>`;
  const root=$('#workGallery'),panel=$('#galleryDetail'),grid=$('#galleryGrid'),search=$('#gallerySearch'),filter=$('#galleryFilter');
  function detail(){
   const i=empty?sample:selected?.i;
   if(!i){panel.innerHTML='<div class="wgNone">选择一项作品查看详情</div>';return}
   panel.innerHTML=`<div class="wgDetailHead">
    <div class="wgDetailTitle"><small>${empty?'本地示例 · 未加入工程':'作品详情'}</small><h2>${H(name(i))}${plus?' +':''}</h2></div>
    ${card?`<button id="galleryUpgrade" aria-pressed="${plus}" title="切换普通与升级状态">${plus?'已升级':'升级 +'}</button>`:''}
    ${empty?'<button id="galleryImport" class="wgPrimary">加入工程</button>':'<button id="galleryEdit" class="wgPrimary">进入编辑</button>'}
   </div>
   <div class="wgDetailScroll">
    <div class="wgCover">${!empty?'<button id="galleryArt" title="点选 PNG 或拖放到这里，自动适配并保存">'+icon('image')+(kind==='relic'?'换图标':'换插画')+'</button>':''}${art(i)}${card?'<span class="wgPrice">'+cost(i,plus)+'</span>':''}</div>
    <div class="wgNotes"><div class="wgTraits">${traits(i).map(t=>stat(t)).join('')}</div>
     ${event?story(i,screen):mechanics(i,plus)}
    </div></div>`;
   if(!empty){
    const box=panel.querySelector('.wgCover');
    box.insertAdjacentHTML('afterend','<div class="fitBar"></div>');
    autoFit.item(panel.querySelector('.fitBar'),i);
    async function swap(files){
     if(busy||workshopAI.running||taskDesk.committing)return say('请等当前构建或写入完成');
     try{
      const png=files?await ancientStudio.readPng(files):await api('png');
      if(!png||!box.isConnected||selected.i!==i||!p.items.includes(i))return;
      i.png=png;i.artFit=autoFit.standard();dirty=true;buildResult=null;status();list(false);
      if(await save(true))say('已适配并保存「'+name(i)+'」的图片')
     }catch(e){report(e)}
    }
    panel.querySelector('#galleryArt').onclick=()=>swap();
    box.ondragover=e=>{e.preventDefault();e.stopPropagation()};
    box.ondrop=e=>{e.preventDefault();e.stopPropagation();swap([...e.dataTransfer.files])}
   }
   panel.querySelectorAll('[data-art]').forEach(el=>visibleThumbs.observe(el))
  }
  function list(reset=true){
   const terms=search.value.trim().toLowerCase().split(/\s+/);
   const matches=text=>terms.every(t=>text.includes(t));
   const source=empty?originals.filter(m=>matches([m.zh,m.en,m.name,...(m.eventInfo?.tags||[])].join(' ').toLowerCase())):
    rows.filter(row=>(!filter.value||row.tags.includes(filter.value))&&matches(row.query));
   // Only the read-only game library is paginated. Dragging can reach the last project item.
   const shown=empty?source.slice(offset,offset+pagesize):source;
   if(!empty&&!shown.includes(selected)){selected=shown[0];screen=0}
   $('#galleryCount').textContent=source.length+' '+unit;
   grid.innerHTML=shown.map(row=>{
    if(!empty)return tile(row,selected.n,plus);
    const info=row.eventInfo;
    return `<button class="wgOriginal" data-gallery-reference="${originals.indexOf(row)}"><span>${icon(kind)}</span>
     <span><b>${H(row.zh)}</b><small>${H(info?info.pages+' 屏 · '+info.choices+' 个选项':row.en||row.name)}</small></span>${icon('chevronUp')}</button>`
   }).join('')||'<div class="wgNone">没有匹配项。<button data-gallery-reset>清除筛选</button></div>';
   const pager=root.querySelector('.wgPager');
   pager.innerHTML=!empty||source.length<=pagesize?'':`<button data-gallery-shift="-1" ${offset===0?'disabled':''}>上一页</button><span>${offset/pagesize+1} / ${Math.ceil(source.length/pagesize)}</span><button data-gallery-shift="1" ${offset+pagesize>=source.length?'disabled':''}>下一页</button>`;
   if(reset)grid.parentElement.scrollTop=0;
   detail();mountThumbs()
  }
  function refresh(){offset=0;list()}
  search.oninput=refresh;
  if(filter)filter.onchange=refresh;
  root.onclick=e=>{
   const button=e.target.closest('button');if(!button)return;
   const data=button.dataset,id=button.id;
   if(id==='galleryLibrary'||data.galleryReference!=null){
    const model=originals[data.galleryReference];
    libKind=kind;libAct=libTag='';libQuery=model?.name||'';libCurrent=model||null;libView='info';return go('library')
   }
   if(id==='galleryNew'||data.galleryNew!=null||id==='galleryImport'){
    if(busy||window.workshopAI?.running||window.taskDesk?.committing)return say('请等当前写入或构建完成后再添加。');
    return append(id==='galleryImport'?structuredClone(sample):blank(kind))
   }
   if(id==='galleryEdit')return go(kind,selected.n);
   if(id==='gallerySample'){
    screen=0;plus=false;root.classList.remove('wgUp');detail();
    panel.querySelector('#galleryImport').focus({preventScroll:true});
    panel.querySelector('.wgCover').scrollIntoView({block:'nearest'});
    panel.animate([{borderColor:'#f1c879'},{borderColor:'#34485c'}],{duration:850});return
   }
   if(id==='galleryUpgrade'){plus=!plus;root.classList.toggle('wgUp',plus);list(false);$('#galleryUpgrade').focus({preventScroll:true});return}
   if(data.galleryReset!=null){search.value='';if(filter)filter.value='';return refresh()}
   if(data.galleryShift){offset+=Number(data.galleryShift)*pagesize;return list()}
   if(data.galleryItem!=null){
    selected=rows.find(row=>row.n===Number(data.galleryItem));screen=0;
    grid.querySelector('[aria-pressed="true"]')?.setAttribute('aria-pressed','false');
    button.setAttribute('aria-pressed','true');return detail()
   }
   if(data.galleryPage!=null||data.galleryNext!=null){
    screen=Number(data.galleryPage??data.galleryNext);
    const item=empty?sample:selected.i;
    const content=panel.querySelector('.wgNotes');
    content.innerHTML=content.querySelector('.wgTraits').outerHTML+story(item,screen);
    content.querySelector('.wgPages').scrollIntoView({block:'nearest'})
   }
  };
  list()
 }
 return {render}
})();
