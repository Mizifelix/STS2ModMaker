'use strict';
window.imageDesk=(()=>{
 const targets=new WeakMap();
 const kinds={card:'卡牌',relic:'遗物',potion:'药水',character:'角色',monster:'怪物',event:'事件'};
 const source={card:'cards',relic:'relics',potion:'potions',character:'characters',event:'events',monster:'scenes'};
 const layers={portrait:'立绘',background:'背景',avatar:'头像',dialogueBox:'对话框'};
 const src=png=>'data:image/png;base64,'+png;
 const dialog=document.createElement('dialog');
 dialog.id='imageDesk';
 dialog.setAttribute('aria-label','图片库与粘贴');
 document.body.append(dialog);
 const q=sel=>dialog.querySelector(sel);
 let session;
 function asFile(png){
  return new File([Uint8Array.from(atob(png),v=>v.charCodeAt(0))],'workshop.png',{type:'image/png'})
 }
 async function normalize(blob){
  if(!blob||!blob.size||blob.size>24*1024*1024)throw Error('图片不能为空或超过 24 MiB。');
  if(!/^image\/(png|jpe?g|webp|(?:x-ms-)?bmp|gif)$/i.test(blob.type)&&!/\.(png|jpe?g|webp|bmp|gif)$/i.test(blob.name))
   throw Error('支持 PNG、JPG、WebP、BMP 或 GIF 首帧。');
  if(blob.type==='image/png')return ancientStudio.readPng([blob]);
  const img=await createImageBitmap(blob);
  try{
   if(Math.max(img.width,img.height)>4096)throw Error('原图超过 4096 像素，请先缩小。');
   const c=document.createElement('canvas');
   c.width=img.width;c.height=img.height;
   const g=c.getContext('2d');g.imageSmoothingQuality='high';g.drawImage(img,0,0,c.width,c.height);
   const png=await new Promise((ok,no)=>c.toBlob(b=>b?ok(b):no(Error('无法转换为 PNG。')),'image/png'));
   return ancientStudio.readPng([png])
  }finally{img.close()}
 }
 function dimensions(png){
  const header=atob(png.slice(0,32));
  const size=offset=>header.charCodeAt(offset)*256+header.charCodeAt(offset+1);
  return size(18)+' × '+size(22)
 }
 function owned(project){
  const rows=[];
  const push=(name,png,hint)=>{if(png)rows.push({name,png,hint})};
  for(const i of project.items){
   push(i.zh||i.id,i.png,(kinds[i.kind]||i.kind)+' · @'+i.id);
   if(!i.motion)continue;
   for(const [key,png] of Object.entries(i.motion.images))push(i.zh+' · '+partNames[key],png,'角色部件 · @'+i.id);
   for(const [key,frames] of Object.entries(i.motion.frames))
    frames.forEach((png,n)=>push(i.zh+' · '+actionNames[key]+' '+(n+1),png,'动作帧 · @'+i.id))
  }
  for(const s of project.ancientScenes)for(const [key,name] of Object.entries(layers))
   push('第'+s.act+'章 · '+name,s[key],s.name||'先古场景');
  return rows
 }
 function gameRows(kind){
  const titles=new Map(group(kind).map(m=>[m.art,m.zh||m.en]));
  return db[source[kind]].map(art=>({art,kind,name:titles.get(art)||art.split('/').pop(),hint:art}))
 }
 function bind(button,entry){
  targets.set(button,entry);
  button.dataset.imageTarget='';
  button.onclick=e=>{e.stopPropagation();open(button)}
 }
 function itemEntry(i){
  const old=i.png,art=i.art,face=i.motion?.images.portrait;
  return {name:(i.zh||i.id)+' · '+kinds[i.kind],kind:i.kind,
   valid:()=>p.items.includes(i)&&current()===i&&i.png===old&&i.art===art&&i.motion?.images.portrait===face,
   apply:async row=>{
    if(face){
     if(row.art)throw Error('当前角色有独立选人立绘，请先在动作编辑中移除立绘，再选原版引用。');
     i.motion.images.portrait=row.png;
     if(window.autoFit)i.artFit=autoFit.standard()
    }else if(row.art){
     if(i.kind!=='monster'&&i.png){swappablePng.set(i,i.png);i.png=''}
     i.art=row.art
    }else{
     if(i.png)swappablePng.set(i,i.png);
     i.png=row.png;
     if(i.kind!=='monster'&&window.autoFit)i.artFit=autoFit.standard()
    }
    dirty=true;buildResult=null;render(true);
    say((row.art?'已引用原版路径':'已嵌入图片')+' · Ctrl+S 保存')
   }}
 }
 function showError(error){
  if(!dialog.open)return report(error);
  q('.imStatus').textContent=error.message;
  q('.imStatus').classList.add('imError')
 }
 function choose(row){
  const s=session;
  s.serial++;s.row=row;
  const stage=q('.imStage');stage.replaceChildren();
  const node=document.createElement('div');stage.append(node);
  if(row.png){
   const img=new Image();img.alt=row.name;node.append(img);
   img.onload=()=>{if(s===session&&s.row===row)q('.imSize').textContent=img.naturalWidth+' × '+img.naturalHeight+' · PNG'};
   img.src=src(row.png)
  }else if(row.kind!=='monster')loadArt(row.art,node);
  else node.textContent='原版怪物场景 · 保留节点';
  q('.imSize').textContent=row.art?'游戏资源 · 仅引用':'';
  q('.imName').textContent=row.name;
  q('.imStatus').classList.remove('imError');
  q('.imStatus').textContent=row.art?'游戏素材只引用到同类型目标，不导出或发送。'+row.art:'仅在本机预览，点击下方操作才会使用。';
  q('#imCopy').disabled=!row.png;
  q('#imAnalyze').disabled=!row.png;
  q('#imApply').disabled=!s.dest||!!row.art&&s.dest.kind!==row.kind;
  q('#imApply').textContent=(row.art?'引用到':'使用到')+' · '+(s.dest?.name||'请选目标');
  for(const b of dialog.querySelectorAll('[data-imrow]'))b.setAttribute('aria-pressed',String(s.list[b.dataset.imrow]===row))
 }
 function results(){
  const s=session,term=q('#imQuery').value.trim().toLowerCase();
  const rows=s.tab==='game'?gameRows(q('#imType').value):s.project;
  s.list=rows.filter(r=>(r.name+' '+r.hint).toLowerCase().includes(term));
  s.count=0;q('.imGrid').replaceChildren();q('.imGrid').scrollTop=0;
  q('.imTotal').textContent=s.list.length+' 项';
  more()
 }
 function more(){
  const s=session,grid=q('.imGrid');
  if(!s.list.length)grid.textContent='未找到图片。试试切换来源，或直接粘贴。';
  for(const row of s.list.slice(s.count,s.count+30)){
   const b=document.createElement('button');
   b.type='button';b.dataset.imrow=s.count++;
   b.setAttribute('aria-pressed',String(s.row===row));b.title=row.name+' · '+row.hint;
   b.innerHTML='<span class="imThumb"></span><b>'+H(row.name)+'</b><small>'+H(row.hint)+'</small>';
   b.onclick=()=>choose(row);
   grid.append(b);
   const thumb=b.firstElementChild;
   if(row.png){
    const img=new Image();img.alt=row.name;img.loading='lazy';img.src=src(row.png);thumb.append(img)
   }else if(row.kind==='monster')thumb.textContent='场景';
   else {thumb.dataset.art=row.art;visibleThumbs.observe(thumb)}
  }
  q('#imMore').hidden=s.count>=s.list.length
 }
 async function receive(blob){
  const s=session,n=++s.serial;
  const png=await normalize(blob);
  if(session!==s||s.serial!==n)return;
  choose({png,name:'新图片',hint:'来自粘贴或文件'})
 }
 async function paste(){
  if(!navigator.clipboard?.read)throw Error('请直接按 Ctrl+V 粘贴。');
  const s=session;
  let items;
  try{items=await navigator.clipboard.read()}catch{throw Error('系统未允许读取剪贴板，请直接按 Ctrl+V。')}
  if(s!==session)return;
  for(const item of items){
   const type=item.types.find(v=>v.startsWith('image/'));
   if(type){const blob=await item.getType(type);if(s===session)await receive(blob);return}
  }
  throw Error('请先在外部复制图片本身，不是文件路径。')
 }

 function open(anchor,incoming){
  if(dialog.open||!p)return;
  const dests=[...document.querySelectorAll('[data-image-target]')].map(el=>targets.get(el));
  if(page in kinds&&current()?.kind===page)dests.unshift(itemEntry(current()));
  if(document.querySelector('#frameInput')&&slot!=='spine'){
   const actor=current(),key=slot;
   dests.unshift({name:slots[key]+(key in actionNames?' · 追加一帧':''),
    valid:()=>current()===actor&&key===slot&&!!document.querySelector('#frameInput'),
    apply:row=>addFrames([asFile(row.png)])})
  }
  if(anchor?.apply)dests.unshift(anchor);
  let dest=anchor==='assistant'?null:anchor==='item'?dests.find(v=>v.kind):targets.get(anchor)||dests[0];
  const project=p,s=session={serial:0,project:owned(p),dest,tab:'project',count:0};
  dialog.innerHTML=`
   <header><strong>图片库</strong><button id="imProject" aria-pressed="true">当前工程</button><button id="imGame" aria-pressed="false">游戏素材</button>
    <span class="imTotal"></span><button id="imClose" aria-label="关闭图片库">关闭 ×</button></header>
   <div class="imBody"><section class="imBrowser">
    <div class="imTools"><input id="imQuery" type="search" placeholder="搜索名称、ID 或路径" aria-label="搜索图片">
     <select id="imType" aria-label="游戏素材分类" hidden>${Object.entries(kinds).map(([k,v])=>'<option value="'+k+'">'+v+'</option>').join('')}</select>
     <input type="file" id="imFile" hidden accept="image/png,image/jpeg,image/webp,image/gif,image/bmp">
     <button id="imBrowse">打开图片</button><button id="imPaste">粘贴 · Ctrl+V</button>
    </div>
    <div class="imGrid"></div><button id="imMore">再显示 30 项</button>
   </section>
   <section class="imReview">
    <div class="imStage">选择一张图，或按 Ctrl+V</div>
    <div class="imTools"><strong class="imName">图片预览</strong><small class="imSize"></small><button id="imCopy" disabled>复制</button></div>
    <div class="imStatus" role="status">工程图片可复用；游戏素材只引用同类型的原路径。</div>
    <div class="imTools"><select id="imDest" aria-label="本地替换目标"><option value="-1">仅查看 · 不替换</option>${dests.map((d,i)=>'<option value="'+i+'">'+H(d.name)+'</option>').join('')}</select>
     <button id="imApply" disabled>本地使用</button></div>
    <div class="imTools"><select id="imAim" aria-label="看图任务"><option value="0">交给助手处理</option>${[1,2,3].map(n=>'<option value="'+n+'">第'+n+'章 · AI 排版与配色</option>').join('')}</select>
     <button id="imAnalyze" disabled>附给助手</button></div>
    <small>加入助手输入框后可继续附图。直接换图在本机处理，复杂需求随图片发送至当前模型。</small>
   </section></div>`;
  q('#imDest').value=String(dests.indexOf(dest));
  q('#imDest').onchange=e=>{s.dest=dests[+e.target.value];if(s.row)choose(s.row)};
  if(dest?.kind)q('#imType').value=dest.kind;
  q('#imClose').onclick=()=>dialog.close();
  q('#imQuery').oninput=q('#imType').onchange=results;
  q('#imMore').onclick=more;
  q('#imGame').onclick=q('#imProject').onclick=e=>{
   const game=e.currentTarget.id==='imGame';
   s.tab=game?'game':'project';q('#imType').hidden=!game;
   q('#imProject').setAttribute('aria-pressed',String(!game));q('#imGame').setAttribute('aria-pressed',String(game));
   q('#imQuery').value='';results()
  };
  q('#imBrowse').onclick=()=>q('#imFile').click();
  q('#imFile').onchange=e=>{const f=e.target.files[0];if(f)receive(f).catch(showError);e.target.value=''};
  q('#imPaste').onclick=()=>paste().catch(showError);
  q('#imCopy').onclick=async()=>{
   try{
    await navigator.clipboard.write([new ClipboardItem({'image/png':asFile(s.row.png)})]);
    if(session===s)q('.imStatus').textContent='已复制 PNG，可在其他位置粘贴。'
   }catch{showError(Error('无法写入剪贴板，请检查系统权限。'))}
  };
  q('#imApply').onclick=async e=>{
   const btn=e.currentTarget;btn.disabled=true;
   try{
    if(p!==project||!s.dest.valid())throw Error('目标已变化，请重新打开图片库。');
    if(busy||taskDesk.committing)throw Error('工程正在写入，请稍后使用。');
    await s.dest.apply(s.row);
    if(session===s)dialog.close()
   }catch(err){showError(err);btn.disabled=false}
  };
  q('#imAnalyze').onclick=async e=>{
   const row=s.row,act=+q('#imAim').value,btn=e.currentTarget;btn.disabled=true;
   try{
    const png=row.png;
    if(session!==s||!dialog.open||s.row!==row)return;
    if(p!==project)throw Error('工程已切换，请重新选图。');
    if(taskDesk.attachPhoto(png,row.name,act)){dialog.close();document.querySelector('#taskPrompt').focus()}
   }catch(err){showError(err)}finally{btn.disabled=false}
  };
  dialog.showModal();results();q('#imQuery').focus();
  if(incoming)receive(incoming).catch(showError)
 }
 dialog.addEventListener('close',()=>{if(!dialog.open){session=null;dialog.replaceChildren()}});
 dialog.addEventListener('keydown',e=>e.stopPropagation());
 document.addEventListener('paste',e=>{
  if(!p||e.defaultPrevented||!dialog.open&&document.querySelector('dialog[open]'))return;
  const file=[...e.clipboardData.files].find(f=>f.type.startsWith('image/'));
  if(!file)return;
  e.preventDefault();
  if(dialog.open)receive(file).catch(showError);
  else open(null,file)
 });
 function arrange(scene){
  open('assistant');
  q('#imAim').value=String(scene.act);
  const png=scene.dialogueBox||scene.background||scene.portrait;
  if(png)choose({name:'第'+scene.act+'章 · '+(scene.dialogueBox?'对话框':scene.background?'背景':'立绘'),png});
  else q('.imStatus').textContent='选一张图作为第'+scene.act+'章的风格参考，再附给助手。'
 }
 function swatch(t){
  const colors=t.edits.filter(e=>e.kind==='ancient'&&['boxColor','textColor'].includes(e.field));
  if(!colors.length)return '';
  const id=colors[0].id,scene=p.ancientScenes.find(s=>String(s.act)===id);
  const field=(key,original)=>{
   const edit=t.edits.find(e=>e.kind==='ancient'&&e.id===id&&e.field===key);
   return edit?JSON.parse(edit.value):original
  };
  const bg=field('boxColor',scene?.boxColor||'#264653'),fg=field('textColor',scene?.textColor||'#FFFFFF');
  if(![bg,fg].every(c=>/^#[A-Fa-f0-9]{6}$/.test(c)))return '';
  const line=field('dialogue',scene?.dialogue||'').split('\n').find(v=>v.trim())||'与你相遇，是这段旅途的开始。';
  return '<div class="imSwatch" style="background:'+bg+';color:'+fg+'">'+H(line)+'</div><small>第'+H(id)+'章 · 纯色样张，未叠加底图和透明度</small>'
 }
 return {open,bind,asFile,normalize,dimensions,arrange,swatch}
})();

 // Fit the actual WebView font in the available rectangle, without mutating any project fields.
 (()=>{
  const selector='#stage .card,#scenePreview';
  const observed=new Set();
  let pending=0;
  const overflow=el=>el.scrollHeight>el.clientHeight+1||el.scrollWidth>el.clientWidth+1;
  function fit(el,min){
   el.style.fontSize='';el.style.letterSpacing='';el.style.lineHeight='';
   if(!el.clientWidth||!el.textContent||!overflow(el))return;
   el.style.letterSpacing='0';
   if(!overflow(el))return;
   if(el.matches('.rules'))el.style.lineHeight='1.32';
   if(!overflow(el))return;
   let lo=min,hi=Math.floor(parseFloat(getComputedStyle(el).fontSize));
   while(lo<hi){
    const mid=Math.ceil((lo+hi)/2);
    el.style.fontSize=mid+'px';
    if(overflow(el))hi=mid-1;else lo=mid
   }
   el.style.fontSize=lo+'px'
  }
  function layout(root){
   if(!root.clientWidth)return;
   if(root.id==='scenePreview'){
    const line=root.querySelector('#scenePreviewLine'),name=root.querySelector('#scenePreviewName'),sub=root.querySelector('#scenePreviewSubtitle');
    // Stage measurements belong to the exported 1920×1080 design. Never shrink its fonts to fit.
    const long=line.clientHeight>378;
    const words=[name,sub,line].filter(el=>el.clientWidth&&(overflow(el)||el===line&&long)).map(el=>el.textContent).join('\n');
    const full=root.nextElementSibling;
    full.hidden=!words;
    const hint=long?'长对白可能遮住标题，开场可换行分页 · 展开完整文字':'展开完整文字';
    if(full.firstElementChild.textContent!==hint)full.firstElementChild.textContent=hint;
    if(full.lastElementChild.textContent!==words)full.lastElementChild.textContent=words;
   }else{
    for(const el of root.querySelectorAll('.title,.type,.keys,.rules')){
     fit(el,el.matches('.title,.rules')?12:11);
     if(overflow(el)){el.title=el.textContent;el.tabIndex=0}
     else {el.removeAttribute('title');el.removeAttribute('tabindex')}
    }
   }
  }
  function queue(){
   if(pending)return;
   pending=requestAnimationFrame(()=>{
    pending=0;
    for(const root of observed)if(!root.isConnected){
     sizes.unobserve(root);
     if(root.id==='scenePreview')sizes.unobserve(root.querySelector('#scenePreviewLine'));
     observed.delete(root)
    }
    for(const root of document.querySelectorAll(selector)){
     if(!observed.has(root)){
      observed.add(root);sizes.observe(root);
      if(root.id==='scenePreview')sizes.observe(root.querySelector('#scenePreviewLine'))
     }
     layout(root)
    }
   })
  }
  const sizes=new ResizeObserver(queue);
  new MutationObserver(changes=>{
   if(changes.some(c=>c.target.parentElement?.closest(selector)||c.target.matches?.(selector)||
    [...c.addedNodes,...c.removedNodes].some(n=>n.matches?.(selector)||n.querySelector?.(selector))))queue()
  }).observe(document.querySelector('#main'),{subtree:true,childList:true,characterData:true});
  document.fonts.ready.then(queue)
 })();
