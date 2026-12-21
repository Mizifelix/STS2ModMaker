'use strict';
// The project always owns the untouched source. The desktop and PCK use the same C# rasterizer.
window.autoFit=(()=>{
 const kinds=['card','event','relic','potion','character'];
 const layers={background:'背景',portrait:'立绘',avatar:'头像',dialogueBox:'对话框'};
 const standard=()=>({mode:'cover',focus:'center',scale:100,x:0,y:0});
 const field=kind=>layers[kind]?kind+'Fit':'artFit';
 const source=(obj,kind)=>kind==='avatar'?obj.avatar||obj.portrait:layers[kind]?obj[kind]:
  kind==='character'?obj.motion?.images.portrait||obj.png:obj.png;
 const cache=new WeakMap();
 function raster(obj,kind){
  const png=source(obj,kind),fit=obj[field(kind)]||standard(),signature=JSON.stringify(fit);
  if(!cache.has(obj))cache.set(obj,new Map());
  const entries=cache.get(obj),last=entries.get(kind);
  if(last?.png===png&&last.signature===signature)return last;
  const entry={png,signature};
  entries.set(kind,entry);
  entry.ready=api('artFit',{kind,png,fit}).then(bytes=>'data:image/png;base64,'+bytes).catch(err=>{
   if(entries.get(kind)===entry)entries.delete(kind);
   throw err
  });
  return entry
 }
 const targets=new WeakMap();
 function paint(img,obj,kind){
  if(!img||!source(obj,kind))return;
  const entry=raster(obj,kind);
  if(targets.get(img)===entry&&img.dataset.fitted===kind)return;
  targets.set(img,entry);
  entry.ready.then(url=>{
   if(img.isConnected&&targets.get(img)===entry&&entry.png===source(obj,kind)){
    img.src=url;img.dataset.fitted=kind
   }
  }).catch(err=>{if(img.isConnected&&targets.get(img)===entry){targets.delete(img);report(err)}})
 }
 // Start expensive decodes only for visible shelf tiles, not the entire project.
 const thumbs=new IntersectionObserver(entries=>{
  for(const {target,isIntersecting} of entries)if(isIntersecting){
   thumbs.unobserve(target);
   if(!target.isConnected)continue;
   const item=p.items.find(i=>i.id===target.dataset.fitItem);
   if(item&&kinds.includes(item.kind))paint(target,item,item.kind)
  }
 });
 function observe(root){
  thumbs.disconnect();
  root.querySelectorAll('img[data-fit-item]').forEach(img=>thumbs.observe(img))
 }
 function controls(bar,obj,isScene,refresh){
  const project=p;
  const choices=isScene?Object.keys(layers):[obj.kind];
  let kind=choices.find(k=>obj[k])||choices[0],revision=0,delay;
  const select=(key,name,values)=>'<select aria-label="'+name+'" data-fit-'+key+'>'+
   Object.entries(values).map(([value,label])=>'<option value="'+value+'">'+label+'</option>').join('')+'</select>';
  bar.innerHTML='<div class="fitLine"><button type="button" data-auto-fit title="恢复自动适配位置与比例并保存">'+
    (isScene?'✨ 自动适配铺满':'✨ 自动适配填满')+'</button>'+
    (isScene?select('layer','适配图层',layers):'')+
    select('mode','适配模式',{cover:'铺满',contain:'完整'})+select('focus','重心',{center:'居中',top:'偏上',bottom:'偏下'})+
    '<button type="button" data-adjust aria-expanded="false">微调</button><output data-fit-status aria-live="polite"></output></div>'+
    '<div class="fitTune" hidden>'+[['scale','缩放',25,300],['x','横移',-100,100],['y','纵移',-100,100]].map(([id,title,min,max])=>
     '<label>'+title+'<input type="range" min="'+min+'" max="'+max+'" data-offset="'+id+'"><span></span></label>').join('')+'</div>';
  const find=q=>bar.querySelector(q),badge=find('output'),mode=find('[data-fit-mode]'),focus=find('[data-fit-focus]');
  const layer=find('[data-fit-layer]'),adjust=find('[data-adjust]'),tune=find('.fitTune'),sliders=[...bar.querySelectorAll('input')];
  const notify=(label,status)=>{badge.textContent=label;bar.dataset.status=status};
  function sync(){
   if(layer)layer.value=kind;
   const active=!!source(obj,kind),fit=obj[field(kind)]||standard();
   mode.value=fit.mode;focus.value=fit.focus;
   mode.disabled=focus.disabled=adjust.disabled=!active;
   for(const slider of sliders){
    slider.value=fit[slider.dataset.offset];slider.disabled=!active;
    slider.nextElementSibling.textContent=slider.value+'%'
   }
   find('[data-auto-fit]').disabled=!choices.some(k=>source(obj,k))
  }
  async function show(persist,all=false){
   const seq=++revision,keys=(all?choices:[kind]).filter(k=>source(obj,k));
   if(!keys.length)return notify('等待图片','empty');
   const current=()=>bar.isConnected&&p===project&&revision===seq;
   notify('正在适配…','working');
   try{
    refresh();
    await Promise.all(keys.map(k=>raster(obj,k).ready));
    if(!current())return;
    if(persist){
     const ok=await save(true);
     if(!current())return;
     if(!ok&&dirty)return notify('待保存','dirty')
    }
    notify(mode.value==='contain'?'✓ 已完整适配':'✓ 已适配填满','ready')
   }catch(err){if(current()){notify('适配未完成','error');report(err)}}
  }
  function update(persist){
   clearTimeout(delay);
   obj[field(kind)]={mode:mode.value,focus:focus.value,...Object.fromEntries(sliders.map(s=>[s.dataset.offset,+s.value]))};
   dirty=true;buildResult=null;status();
   if(persist)show(true);
   else {revision++;notify('预览中…','working');delay=setTimeout(()=>show(false),90)}
  }
  find('[data-auto-fit]').onclick=()=>{
   clearTimeout(delay);
   for(const k of choices)if(source(obj,k))obj[field(k)]=standard();
   if(!source(obj,kind))kind=choices.find(k=>source(obj,k));
   dirty=true;buildResult=null;status();sync();show(true,true)
  };
  if(layer)layer.onchange=()=>{kind=layer.value;sync();show(false)};
  mode.onchange=focus.onchange=()=>update(true);
  adjust.onclick=()=>{tune.hidden=!tune.hidden;adjust.setAttribute('aria-expanded',String(!tune.hidden))};
  for(const s of sliders){
   s.oninput=()=>{s.nextElementSibling.textContent=s.value+'%';update(false)};
   s.onchange=()=>update(true)
  }
  sync();show(false);
  return key=>{kind=key;sync();show(true)}
 }
 function item(bar,i){
  if(!bar||!kinds.includes(i.kind))return;
  const refresh=()=>{
   for(const node of document.querySelectorAll('img[data-fit-item]'))if(node.dataset.fitItem===i.id)paint(node,i,i.kind);
   if(current()===i&&i.kind==='character'&&$('#motionPlayer')&&slot==='portrait')stage();
   if(current()===i)paint($('#stage .art img'),i,i.kind)
  };
  controls(bar,i,false,refresh)
 }
 function editor(i){
  if(!kinds.includes(i.kind))return;
  const slot=$('#artwork')||$('#viewBar');
  if(!slot)return;
  const bar=document.createElement('div');
  bar.className='fitBar';bar.id='itemFit';
  if(slot.id==='artwork')slot.prepend(bar);else slot.after(bar);
  item(bar,i)
 }
 return {paint,observe,controls,item,editor,standard,raster}
})();
