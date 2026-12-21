'use strict';
window.sceneMotion=(()=>{
 const clamp=(n,a,b)=>Math.min(b,Math.max(a,n));
 const round=n=>Math.round(n*100)/100;
 const key=(time,extra)=>({time,x:0,y:0,scale:100,angle:0,opacity:100,ease:'smooth',...extra});
 const track=()=>({duration:4,loop:true,frames:[]});
 const properties=[['x','水平','%',-125,125,.5],['y','垂直','%',-125,125,.5],['scale','缩放','%',5,300,1],['angle','旋转','°',-720,720,1],['opacity','透明度','%',0,100,1]];
 const presets={
  '悬浮':{duration:3,loop:true,frames:[key(0),key(50,{y:-3,angle:2}),key(100)]},
  '呼吸':{duration:4,loop:true,frames:[key(0),key(50,{scale:105,opacity:86}),key(100)]},
  '登场':{duration:1.1,loop:false,frames:[key(0,{opacity:0,scale:68,y:14,ease:'out'}),key(74,{scale:104,y:-1}),key(100)]},
  '摇摆':{duration:3,loop:true,frames:[key(0,{angle:-6}),key(50,{angle:6}),key(100,{angle:-6})]},
  '推镜':{duration:8,loop:true,frames:[key(0),key(50,{scale:117,x:3}),key(100)]}
 };
 function sample(t,time){
  const ks=t.frames;
  if(!ks.length)return key(time);
  const end=ks.findIndex(f=>f.time>time);
  if(end<=0)return {...(end===0?ks[0]:ks.at(-1)),time};
  const a=ks[end-1],b=ks[end],z=(time-a.time)/(b.time-a.time);
  const u=({linear:z,smooth:z*z*(3-2*z),in:z*z,out:z*(2-z),hold:0})[a.ease];
  const frame={...a,time};
  for(const [name] of properties)frame[name]=a[name]+(b[name]-a[name])*u;
  return frame
 }
 function position(seconds,t){
  const ratio=seconds/t.duration;
  return 100*(t.loop?ratio-Math.floor(ratio):Math.min(1,ratio))
 }
 function draw(node,frame,w,h){
  const x=frame.x*w/100,y=frame.y*h/100;
  let scale=frame.scale/100;
  if(w&&h&&node.matches('#sceneBackgroundImg,.mv-background,.lvBg,.wbBg')){
   const angle=frame.angle*Math.PI/180,c=Math.cos(angle),s=Math.sin(angle);
   // Inverse-transform the viewport corners. The furthest one sets the minimum zoom.
   scale=Math.max(scale,(Math.abs(c)*w+Math.abs(s)*h+2*Math.abs(c*x+s*y))/w,
    (Math.abs(s)*w+Math.abs(c)*h+2*Math.abs(c*y-s*x))/h)
  }
  node.style.transform='translate('+x+'px,'+y+'px) rotate('+frame.angle+'deg) scale('+scale+')';
  node.style.opacity=String(frame.opacity/100)
 }
 // Preview transforms match the generated Godot node's pivot and stage-relative units.
 const views=new Map();
 let tick=0,active;
 function update(now){
  tick=0;
  for(const [root,view] of views){
   if(!root.isConnected){views.delete(root);continue}
   const w=root.clientWidth,h=root.clientHeight;
   if(!w||!h)continue;
   for(const [img,t] of view.layers)draw(img,sample(t,position((now-view.start)/1000,t)),w,h)
  }
  if(views.size)tick=requestAnimationFrame(update)
 }
 function paint(root,scene){
  if(!root)return;
  const layers=[];
  for(const [prop,sel] of [['backgroundMotion','#sceneBackgroundImg,.lvBg,.wbBg'],['portraitMotion','#scenePortraitImg,.lvActor,.wbActor']]){
   const img=root.querySelector(sel);
   if(!img)continue;
   const name=prop==='backgroundMotion'?'background':'portrait';
   if(scene?.[name])autoFit.paint(img,scene,name);
   const t=scene?.[prop];
   if(t?.frames.length)layers.push([img,t]);
   else {img.style.removeProperty('transform');img.style.removeProperty('opacity')}
  }
  const old=views.get(root);
  if(layers.length){
   if(!old||layers.some(([img,t],i)=>t!==old.layers[i]?.[1]||img!==old.layers[i][0])||layers.length!==old.layers.length)
    views.set(root,{layers,start:performance.now()});
   if(!tick)tick=requestAnimationFrame(update)
  }else views.delete(root)
 }
 function mount(host,scene,write){
  active?.stop();
  let layer='portrait',pos=0,playing=false,raf=0,drag,started=0;
  const undo=[],redo=[];
  const dest=()=>layer+'Motion';
  const get=()=>scene[dest()]||track();
  const find=s=>host.querySelector(s);
  const button=(cmd,label,cls='')=>'<button type="button" class="'+cls+'" data-mv="'+cmd+'">'+label+'</button>';
  const chips=Object.keys(presets).map(name=>button('preset:'+name,name)).join('');
  host.innerHTML='<div class="mv-toolbar">'+button('portrait','角色立绘')+button('background','背景')+
   '<i></i><span>一键动作</span>'+chips+button('reset','静止')+'<i></i>'+button('undo','撤销')+button('redo','重做')+'</div>'+
   '<div class="mv-toolbar mv-compose"><span>生成轨道</span><select aria-label="动作风格" id="mvStyle">'+
   ['自动','悬浮','呼吸','摇摆','推镜','横移','登场','震动'].map(v=>'<option>'+v+'</option>').join('')+'</select>'+
   '<label>关键帧 <input id="mvCount" value="9" type="number" min="3" max="64"></label>'+
   '<label>强度 <input id="mvStrength" value="1" type="number" min="0.1" max="3" step="0.1"></label>'+
   button('compose','生成并播放','primary')+'<small>沿用下方时长与循环 · 可撤销</small></div>'+
   '<div class="mv-grid"><div class="mv-left"><div class="mv-stage"><img class="mv-background" alt="场景背景" draggable="false"><img class="mv-portrait" alt="先古立绘" draggable="false">'+
   '<span class="mv-empty"></span><div class="mv-safe">三选一显示区</div></div>'+
   '<div class="mv-controls">'+button('play','▶ 播放','primary')+button('begin','回开头')+
   '<output class="mv-time"></output><label>时长 <input id="mvDuration" type="number" min="0.2" max="60" step="0.1"> 秒</label><label><input type="checkbox" id="mvLoop"> 循环</label></div>'+
   '<div class="mv-line"><div class="mv-marks"></div><input aria-label="时间轴" id="mvSeek" type="range" min="0" max="100" step=".1" value="0"></div>'+
   '<div class="mv-controls">'+button('prev','‹')+button('next','›')+button('add','＋ 关键帧')+button('remove','删除帧')+'<span class="mv-count"></span></div></div>'+
   '<div class="mv-right"><div class="mv-heading"><strong>当前姿态</strong><span class="mv-stamp"></span></div>'+
   properties.map(([k,label,unit,min,max,step])=>'<label class="mv-field"><span>'+label+'</span><input type="range" aria-label="'+label+'" data-p="'+k+'" min="'+min+'" max="'+max+'" step="'+step+'"><input aria-label="'+label+'数值" type="number" data-p="'+k+'" min="'+min+'" max="'+max+'" step="'+step+'"><span>'+unit+'</span></label>').join('')+
   '<label class="mv-pair">到下一帧 <select id="mvEase"><option value="smooth">平滑</option><option value="linear">匀速</option><option value="in">加速</option><option value="out">减速</option><option value="hold">保持后跳切</option></select></label>'+
   '<label class="mv-pair">帧位置 (%) <input id="mvTime" type="number" min="0" max="100" step=".1"></label>'+
   '<p>拖动画面移动所选图层。在时间轴停到任意位置，调节参数即自动落帧。浅色区域提示奖励位置，不会打包进游戏。</p></div></div>';
  const stage=find('.mv-stage'),seek=find('#mvSeek'),ease=find('#mvEase'),timing=find('#mvTime');
  const action=name=>find('[data-mv="'+name+'"]');
  const props=Array.from(host.querySelectorAll('[data-p]'));
  const index=()=>get().frames.findIndex(f=>f.time===pos);
  const setPlay=()=>action('play').textContent=playing?'Ⅱ 暂停':'▶ 播放';
  function stop(){cancelAnimationFrame(raf);playing=false;setPlay()}
  function saveUndo(){
   undo.push({layer,t:structuredClone(get()),pos});
   if(undo.length>48)undo.shift();
   redo.length=0
  }
  function apply(t){
   write(dest(),t);
   paint(document.querySelector('#scenePreview'),scene);
   renderControls()
  }
  function edit(t){
   stop();saveUndo();apply(t)
  }
  function history(from,to){
   if(!from.length)return;
   stop();to.push({layer,t:structuredClone(get()),pos});
   const step=from.pop();layer=step.layer;pos=step.pos;apply(step.t)
  }
  function setPose(values,remember){
   stop();
   pos=round(pos);
   const t=get(),i=index();
   if(i<0&&t.frames.length>=64){say('本层已有 64 帧，请先移除一个关键帧。',true);return}
   if(remember)saveUndo();
   const f=sample(t,pos);
   for(const [k] of properties)f[k]=round(f[k]);
   const frames=t.frames.slice();
   if(i<0)frames.push({...f,...values});else frames[i]={...f,...values};
   frames.sort((a,b)=>a.time-b.time);
   apply({...t,frames})
  }
  function preview(seconds){
   const w=stage.clientWidth,h=stage.clientHeight;
   for(const name of ['background','portrait']){
    const img=find('.mv-'+name);
    const t=scene[name+'Motion']||track();
    const at=layer===name?pos:position(seconds,t);
    draw(img,sample(t,at),w,h)
   }
  }
  function display(){
   const t=get(),f=sample(t,pos),i=index();
   seek.value=pos;
   find('.mv-time').textContent=(pos*t.duration/100).toFixed(2)+' s';
   find('.mv-stamp').textContent=i<0?'调节即落帧':'关键帧 '+(i+1);
   for(const input of props)if(document.activeElement!==input||input.type==='range')input.value=round(f[input.dataset.p]);
   ease.value=f.ease;timing.value=round(pos);timing.disabled=i<0||playing;
   action('remove').disabled=i<0;action('add').disabled=i>=0||t.frames.length>=64;
   find('.mv-marks').querySelectorAll('button').forEach(b=>b.classList.toggle('selected',+b.dataset.mark===pos));
   preview(t.duration*pos/100)
  }
  function renderControls(){
   const t=get();
   for(const k of ['portrait','background'])action(k).setAttribute('aria-pressed',String(layer===k));
   action('undo').disabled=!undo.length;action('redo').disabled=!redo.length;
   find('#mvDuration').value=t.duration;find('#mvLoop').checked=t.loop;
   find('.mv-count').textContent=t.frames.length+' / 64 帧';
   find('.mv-marks').innerHTML=t.frames.map((f,i)=>'<button type="button" aria-label="关键帧 '+(i+1)+'" title="'+round(f.time*t.duration/100)+' 秒" style="left:'+f.time+'%" data-mark="'+f.time+'"></button>').join('');
   find('.mv-empty').textContent=scene[layer]?'':'请先在「角色与场景」添加'+(layer==='portrait'?'立绘':'背景');
   stage.dataset.layer=layer;
   display()
  }
  function refresh(){
   for(const name of ['background','portrait']){
    const img=find('.mv-'+name),png=scene[name];
    img.hidden=!png;
    if(png)autoFit.paint(img,scene,name);else img.removeAttribute('src')
   }
   renderControls()
  }
  function advance(now){
   if(!host.isConnected||host.hidden||!stage.clientWidth)return stop();
   const t=get(),seconds=Math.max(0,(now-started)/1000);
   pos=position(seconds,t);
   if(!t.loop&&seconds>=t.duration)stop();
   display();preview(seconds);
   if(playing)raf=requestAnimationFrame(advance)
  }
  function play(){
   if(playing){pos=round(pos);stop();display();return}
   if(pos>=100)pos=0;
   started=performance.now()-pos*get().duration*10;
   playing=true;setPlay();raf=requestAnimationFrame(advance)
  }
  function seekTo(percent){stop();pos=round(percent);display()}
  seek.oninput=()=>seekTo(+seek.value);
  find('#mvDuration').onchange=e=>{
   const t=get();
   if(!e.target.value){e.target.value=t.duration;return}
   edit({...t,duration:round(clamp(+e.target.value,.2,60))})
  };
  find('#mvLoop').onchange=e=>edit({...get(),loop:e.target.checked});
  timing.onchange=()=>{
   const t=get(),i=index(),time=round(clamp(+timing.value,0,100));
   if(i<0||t.frames.some((f,j)=>i!==j&&time===f.time)){say('这个位置已有关键帧。',true);return display()}
   saveUndo();pos=time;apply({...t,frames:t.frames.map((f,j)=>i===j?{...f,time}:f).sort((a,b)=>a.time-b.time)})
  };
  ease.onchange=()=>setPose({ease:ease.value},true);
  for(const input of props){
   let fresh=true;
   const change=()=>{
    if(input.value==='')return display();
    const v=round(clamp(+input.value,+input.min,+input.max));input.value=v;
    setPose({[input.dataset.p]:v},fresh);fresh=false
   };
   if(input.type==='range')input.oninput=change;
   input.onchange=()=>{if(input.type==='number')change();fresh=true}
  }
  stage.onpointerdown=e=>{
   if(e.button!==0||!scene[layer])return;
   stop();pos=round(pos);
   drag={id:e.pointerId,sx:e.clientX,sy:e.clientY,pose:sample(get(),pos),first:true};
   stage.setPointerCapture(e.pointerId)
  };
  stage.onpointermove=e=>{
   if(drag?.id!==e.pointerId)return;
   const x=drag.pose.x+(e.clientX-drag.sx)*100/stage.clientWidth;
   const y=drag.pose.y+(e.clientY-drag.sy)*100/stage.clientHeight;
   setPose({x:round(clamp(x,-125,125)),y:round(clamp(y,-125,125))},drag.first);drag.first=false
  };
  stage.onlostpointercapture=()=>drag=null;
  host.onclick=async e=>{
   e.stopPropagation();
   const btn=e.target.closest('button');if(!btn)return;
   if(btn.dataset.mark!==undefined)return seekTo(+btn.dataset.mark);
   const [cmd,arg]=btn.dataset.mv.split(':');
   const t=get();
   switch(cmd){
    case 'portrait':case 'background':stop();layer=cmd;pos=0;return renderControls();
    case 'begin':return seekTo(0);
    case 'play':return play();
    case 'prev':return seekTo(t.frames.findLast(f=>f.time<pos)?.time??0);
    case 'next':return seekTo(t.frames.find(f=>f.time>pos)?.time??100);
    case 'add':return setPose({},true);
    case 'remove':return edit({...t,frames:t.frames.filter(f=>f.time!==pos)});
    case 'undo':return history(undo,redo);
    case 'redo':return history(redo,undo);
    case 'reset':edit(track());return seekTo(0);
    case 'compose':{
     const before=scene[dest()],target=layer;
     btn.disabled=true;
     try{
      const next=await api('designTrack',{layer,style:find('#mvStyle').value,count:+find('#mvCount').value,
       strength:+find('#mvStrength').value,duration:t.duration,loop:t.loop});
      if(!btn.isConnected||target!==layer||scene[dest()]!==before)return;
      edit(next);seekTo(0);play()
     }catch(error){report(error)}finally{btn.disabled=false}
     return
    }
    case 'preset':edit(structuredClone(presets[arg]));seekTo(0);return play()
   }
  };
  active={refresh,stop};refresh()
 }
 return {mount,paint,refresh:()=>active?.refresh()}
})();
