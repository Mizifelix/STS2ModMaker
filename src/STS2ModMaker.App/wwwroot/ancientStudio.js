'use strict';
window.ancientStudio=(()=>{
 // When the assistant or window changes size, keep the full frame in view.
 // Manual scrolling into the reward list or inspector takes precedence.
 function align(){
  const hall=$('#ancientHall'),stage=$('#scenePreview');
  if(!stage||!stage.clientHeight)return;
  stage.style.setProperty('--stage-unit',stage.clientWidth/1920);
  const box=stage.getBoundingClientRect(),view=hall.getBoundingClientRect();
  if(box.top<view.top-2)return;
  const top=box.top-view.top+hall.scrollTop,bottom=box.bottom-view.bottom+hall.scrollTop;
  hall.scrollTop=Math.max(0,Math.min(top,bottom+6));
 }
 const alignStage=new ResizeObserver(align);
 const layers=[
  {key:'background',id:'sceneBackground',label:'背景',hint:'16:9',icon:'image'},
  {key:'portrait',id:'scenePortrait',label:'角色立绘',hint:'透明底',icon:'character'},
  {key:'avatar',id:'sceneAvatar',label:'独立小图标',hint:'方形',icon:'character'}
 ];
 const boxLayer={key:'dialogueBox',id:'sceneDialogueBox',label:'对话框底图',hint:'横版',icon:'image'};
 const boxDefaults={boxX:0,boxY:0,boxScale:100,boxWidth:680,boxHeight:76,textPadX:26,textPadY:14,fontSize:24,
  showAvatar:false,avatarSize:76,avatarGap:12,avatarX:0,avatarY:0,showTitle:true,titleX:0,titleY:0,titleScale:100};
 const boxRanges={
  boxX:['水平',-80,80,'%'],boxY:['垂直',-85,45,'%'],boxScale:['缩放',40,200,'%'],boxWidth:['宽度',240,1500],
  boxHeight:['最小高',40,360],fontSize:['字号',14,52],textPadX:['左右边距',6,180],textPadY:['上下边距',4,120],
  avatarSize:['大小',28,320],avatarGap:['间距',-160,240],avatarX:['横向微调',-360,360],avatarY:['纵向微调',-360,360],
  titleX:['水平',-60,60,'%'],titleY:['垂直',-45,65,'%'],titleScale:['缩放',30,180,'%'],boxOpacity:['不透明度',0,100,'%']
 };
 const rangeId=key=>'scene'+key[0].toUpperCase()+key.slice(1);
 const fractional=key=>/[XY]$|Scale$/.test(key)&&!key.startsWith('textPad');
 const sliders=(group,keys)=>'<div class="as-box-ranges">'+keys.map(key=>{
  const [label,min,max]=boxRanges[key],id=rangeId(key);
  return `<label class="as-box-slider">${label}<input type="range" id="${id}" aria-label="${group}${label}" min="${min}" max="${max}" step="${fractional(key)?'any':1}"><output for="${id}" id="${key==='boxOpacity'?'sceneBoxLevel':id+'Level'}"></output></label>`
 }).join('')+'</div>';
 const lines=[
  {key:'dialogue',id:'sceneDialogue',label:'开场',limit:500,voice:'voice',audio:'sceneVoice',hint:'每行一句，留空跳过对话'},
  {key:'farewell',id:'sceneFarewell',label:'选后',limit:180,voice:'farewellVoice',audio:'sceneFarewellVoice',hint:'选定奖励后说的话，留空不显示'}
 ];
 const expanded=new WeakMap();
 const src=png=>'data:image/png;base64,'+png;
 const rate=24000;
 let playing;
 function data(blob){
  return new Promise((resolve,reject)=>{
   const reader=new FileReader();
   reader.onload=()=>resolve(reader.result.split(',')[1]);
   reader.onerror=()=>reject(reader.error);
   reader.readAsDataURL(blob)
  })
 }
 async function readPng(files){
  if(files.length!==1)throw Error('每次请为这个图层选择一张 PNG。');
  const file=files[0];
  if(file.size>24*1024*1024)throw Error('请选择不超过 24 MB 的 PNG。');
  const head=new DataView(await file.slice(0,24).arrayBuffer());
  if(head.byteLength<24||head.getUint32(0)!==0x89504e47||head.getUint32(4)!==0x0d0a1a0a||head.getUint32(12)!==0x49484452)
   throw Error('这不是 PNG 文件，请先导出为 PNG。');
  const w=head.getUint32(16),h=head.getUint32(20);
  if(!w||!h||w>4096||h>4096)throw Error('PNG 宽、高均须在 1–4096 像素之间。');
  const png=await data(file);
  const image=new Image();
  image.src=src(png);
  await image.decode().catch(()=>{throw Error('无法解码这个 PNG，请重新导出。')});
  return png
 }

 // Decode and resample locally. Always export the same canonical mono PCM16 WAV to the project.
 function wave(buffer){
  const size=buffer.length*2;
  if(!size||size+44>4*1024*1024)throw Error('转码后每段需在 4 MiB 内，请剪到 87 秒以内。');
  const bytes=new Uint8Array(size+44),view=new DataView(bytes.buffer);
  const tag=(at,s)=>bytes.set(new TextEncoder().encode(s),at);
  tag(0,'RIFF');view.setUint32(4,size+36,true);tag(8,'WAVEfmt ');view.setUint32(16,16,true);
  view.setUint16(20,1,true);view.setUint16(22,1,true);view.setUint32(24,rate,true);
  view.setUint32(28,rate*2,true);view.setUint16(32,2,true);view.setUint16(34,16,true);
  tag(36,'data');view.setUint32(40,size,true);
  const channels=Array.from({length:buffer.numberOfChannels},(_,n)=>buffer.getChannelData(n));
  for(let i=0;i<buffer.length;i++){
   let sample=0;
   for(const channel of channels)sample+=channel[i];
   sample=Math.round(32768*sample/channels.length);
   view.setInt16(44+2*i,Math.max(-32768,Math.min(32767,sample)),true)
  }
  return bytes
 }
 async function readVoice(files){
  if(files.length!==1||files[0].size>24*1024*1024)throw Error('请拖入一段不超过 24 MiB 的音频。');
  const context=new OfflineAudioContext(1,1,rate);
  const buffer=await context.decodeAudioData(await files[0].arrayBuffer()).catch(()=>{throw Error('无法解码音频，请导出为 WAV 或 MP3。')});
  return data(new Blob([wave(buffer)],{type:'audio/wav'}))
 }
 const bytes64=s=>Uint8Array.from(atob(s),c=>c.charCodeAt(0));
 function duration(s){
  const head=new DataView(bytes64(s.slice(0,60)).buffer);
  return (head.getUint32(40,true)/head.getUint32(28,true)).toFixed(1)+' 秒'
 }
 function stop(){
  if(!playing)return;
  const {context,button,observer}=playing;
  playing=null;observer.disconnect();
  context.close();
  button.textContent='试听';button.setAttribute('aria-pressed','false')
 }
 async function listen(button,voice,volume,host){
  const same=playing?.button===button;
  stop();
  if(same)return;
  if(!volume)return say('当前为静音，请调高音量再试听。');
  const context=new AudioContext();
  const gain=context.createGain();
  const observer=new MutationObserver(()=>{if(!host.isConnected||host.hidden)stop()});
  observer.observe(host,{attributes:true,attributeFilter:['hidden']});
  observer.observe(document.getElementById('main'),{childList:true,subtree:true});
  const track=playing={context,gain,button,observer};
  button.textContent='停止';button.setAttribute('aria-pressed','true');
  try{
   await context.resume();
   if(playing!==track)return;
   const buffer=await context.decodeAudioData(bytes64(voice).buffer);
   if(playing!==track)return;
   const source=context.createBufferSource();
   source.buffer=buffer;
   gain.gain.value=Number(host.querySelector('#sceneVolume').value)/100;
   source.connect(gain).connect(context.destination);
   source.onended=()=>{if(playing===track)stop()};
   source.start()
  }catch(error){
   if(playing===track){stop();say('试听失败：'+error.message,true)}
  }
 }
 const tabs=[['Identity','角色与场景','image'],['Speech','台词与语音','event'],['Box','对话框与排版','settings'],['Motion','动画','play']];
 const slot=({id,label,hint,icon:mark})=>`
       <div class="as-layer">
        <input id="${id}File" type="file" accept="image/png,.png" aria-label="上传${label} PNG" hidden>
        <button id="${id}" type="button" class="as-pick" title="点击或拖入一张${hint} PNG · 最大 4096 × 4096，24 MiB">
         <span class="as-thumb">${icon(mark)}<img alt="" hidden draggable="false"></span>
         <span class="as-label"><b>${label}</b><small class="as-choose"></small></span>
        </button>
        <button type="button" id="${id}Draw" class="thin" title="预填助手请求，发送后生成">生成</button>
        <button id="${id}Clear" type="button" class="as-clear" hidden aria-label="清除${label}" title="清除本章${label}">${icon('close')}</button>
       </div>`;
 function render(host,act,keepBox){
  stop();
  const project=p,chapter='第'+'一二三'[act-1]+'章';
  // An unconfigured scene only owns fields the user actually touched. Empty
  // placeholders must not mask a concurrently generated background or portrait.
  const scene=project.ancientScenes.find(s=>s.act===act)??{act};
  const configured=()=>project.ancientScenes.includes(scene);
  const own=()=>configured()?scene.replaceOriginal!==false:live.takesChapter(act);
  host.innerHTML=`<section id="ancientStudio" data-act="${act}" aria-label="${chapter}场景编辑">
   <div class="as-head">
    <h2>${chapter}场景</h2>
    <div id="sceneTabs" role="group" aria-label="场景工具">${tabs.map(([key,label,mark])=>`<button type="button" id="scene${key}Tab" data-pane="${key}" aria-controls="scene${key}Host">${icon(mark)}${label}</button>`).join('')}</div>
    <span id="sceneSummary"></span>
    <label class="as-switch" title="开启后使用本章自定义先古，不沿用原称号、头像、台词和语音。"><input type="checkbox" id="sceneReplaceOriginal" role="switch"><span>整套替换</span></label>
    <button id="sceneToggle" type="button" aria-controls="sceneTools"></button>
   </div>
   <div id="sceneTools">
    <div id="sceneFit" class="fitBar"></div>
    <div class="as-wrap">
     <div class="as-monitor">
      <div id="scenePreview" role="group" aria-label="1920 × 1080 场景排版">
       <img id="sceneBackgroundImg" hidden alt="场景背景" draggable="false">
       <img id="scenePortraitImg" hidden alt="角色立绘" draggable="false">
       <span class="as-blank"></span>
       <div class="as-stage">
        <div class="as-banner" data-part="title">
         <b id="scenePreviewName"></b><small id="scenePreviewSubtitle"></small>
         <i data-handle="title"></i>
         <button type="button" id="sceneHideTitle" title="隐藏标题" aria-label="隐藏标题">×</button>
        </div>
        <div class="as-bubble" hidden>
         <div class="as-avatar" data-part="avatar">
          <img id="sceneAvatarImg" alt="对话头像" hidden draggable="false">
          <i data-handle="avatar"></i>
         </div>
         <div class="as-balloon" data-part="box">
          <span class="as-box-art"><img id="sceneDialogueBoxImg" alt="" hidden draggable="false"></span>
          <span id="scenePreviewLine"></span>
          <i data-handle="left"></i><i data-handle="right"></i><i data-handle="bottom"></i>
         </div>
        </div>
       </div>
       <span id="sceneBoxSample" hidden>样例 · 不写入游戏</span>
       <output class="as-hud" hidden></output>
       <button type="button" class="as-zoom"></button>
      </div>
      <details class="imFull" hidden><summary>展开完整文字</summary><div></div></details>
      <div class="as-line-nav" hidden>
       <button type="button" id="scenePrev" aria-label="上一句">‹</button>
       <span id="sceneLineCount"></span>
       <button type="button" id="sceneNext" aria-label="下一句">›</button>
      </div>
     </div>
     <div id="sceneIdentityHost" class="as-pane">
      <div class="as-fields">
       <label for="sceneName">先古名称<input id="sceneName" maxlength="24" autocomplete="off"></label>
       <label for="sceneSubtitle">称号<input id="sceneSubtitle" maxlength="48" autocomplete="off" placeholder="留空隐藏原称号"></label>
      </div>
      <div id="sceneSlots">${layers.map(slot).join('')}</div>
      <p class="as-tip" id="sceneHint"></p>
     </div>
     <div id="sceneSpeechHost" class="as-pane" hidden>
      <div class="as-phrases">${lines.map(({id,label,audio,hint,limit})=>`
       <div class="as-cue">
        <label for="${id}">${label}台词<small id="${id}Count"></small></label>
        <textarea id="${id}" maxlength="${limit}" placeholder="${hint}" rows="3"></textarea>
        <div class="as-voice">
         <input id="${audio}File" type="file" accept="audio/wav,audio/mpeg,audio/ogg,.wav,.mp3,.ogg" aria-label="上传${label}语音" hidden>
         <button id="${audio}" type="button" title="点击或拖入${label}音频"></button>
         <span id="${audio}Time"></span>
         <button id="${audio}Play" type="button" aria-pressed="false" aria-label="试听或停止${label}语音">试听</button>
         <button id="${audio}Clear" type="button" class="as-clear" hidden aria-label="移除${label}语音" title="移除${label}语音">${icon('close')}</button>
        </div>
       </div>`).join('')}
      </div>
      <div class="as-audio">
       <label for="sceneVolume">语音音量<input type="range" id="sceneVolume" min="0" max="100" step="1"><output id="sceneLevel" for="sceneVolume"></output></label>
       <span id="sceneAudioHint"></span>
      </div>
     </div>
     <div id="sceneBoxHost" class="as-pane" hidden>
      <div class="as-box-toolbar as-presets">
       <button type="button" id="sceneNovel">视觉小说贴边</button>
       <button type="button" id="sceneCompact">紧凑居中</button>
       <button type="button" id="sceneNoTitle">隐藏挡脸标题</button>
       <button type="button" id="sceneBoxReset" title="恢复本章默认排版，保留所有图片、颜色与台词">${icon('refresh')}重置排版</button>
      </div>
      <section>
       <div class="as-box-toolbar">
        <strong>对话框</strong>
        <div role="group" aria-label="预览台词">
         <button type="button" id="sceneBoxOpening">开场</button>
         <button type="button" id="sceneBoxFarewell">选后</button>
        </div>
        <button type="button" id="sceneArrange" title="附上当前对话框、背景或立绘，请助手调整开场分页与配色">按图排版</button>
       </div>
       ${sliders('对话框',['boxX','boxY','boxWidth','boxHeight','boxScale','fontSize','textPadX','textPadY'])}
      </section>
      <section>
       <div class="as-box-toolbar"><strong>头像</strong>
        <label class="as-switch"><input type="checkbox" id="sceneShowAvatar" role="switch"><span>显示对话头像</span></label>
       </div>
       ${sliders('头像',['avatarSize','avatarGap','avatarX','avatarY'])}
      </section>
      <section>
       <div class="as-box-toolbar"><strong>标题</strong>
        <label class="as-switch"><input type="checkbox" id="sceneShowTitle" role="switch"><span>显示标题与称号</span></label>
       </div>
       ${sliders('标题',['titleX','titleY','titleScale'])}
      </section>
      <div class="as-box-toolbar">
       <strong>样式</strong>${sliders('底图',['boxOpacity'])}
      </div>
      <div class="as-box-design">
       ${slot(boxLayer)}
       <label class="as-swatch">底色<input type="color" id="sceneBoxColor"><output for="sceneBoxColor"></output></label>
       <label class="as-swatch">文字<input type="color" id="sceneTextColor"><output for="sceneTextColor"></output></label>
      </div>
      <p class="as-tip" id="sceneBoxHint"></p>
     </div>
    </div>
    <div id="sceneMotionHost" hidden></div>
   </div></section>`;
  const root=host.firstElementChild,find=s=>root.querySelector(s);
  find('#sceneArrange').onclick=()=>imageDesk.arrange(scene);
  root.onclick=e=>e.stopPropagation();
  const preview=find('#scenePreview'),toggle=find('#sceneToggle'),replace=find('#sceneReplaceOriginal');
  const volume=find('#sceneVolume'),motion=find('#sceneMotionHost');
  let cue=0,line=0;
  function write(key,value){
   if(configured()&&scene[key]===value)return;
   if(!configured())project.ancientScenes.push(scene);
   scene[key]=value;
   changed(key)
  }
  function changed(key){
   dirty=true;buildResult=null;
   live.layer(act,key);
   status();
   caption()
  }
  function caption(){
   const custom=own(),title=scene.name||(custom?chapter+'先古':'游戏原名');
   replace.checked=custom;
   find('#sceneName').placeholder=custom?chapter+'先古':'输入名称';
   const blank=find('.as-blank');
   blank.hidden=!!(scene.portrait||scene.background);
   blank.textContent=custom?'等待添加场景':'原版画面';
   find('#scenePreviewName').textContent=title;
   find('#scenePreviewSubtitle').textContent=custom?scene.subtitle:'';
   find('#sceneSummary').textContent=title+' · '+(custom?'整套替换':'原版对白');
   find('#sceneHint').textContent=custom?'独立小图标用于地图和房间，留空沿用立绘。对话头像默认关闭，可在「对话框」开启。':
    configured()?'保留原版称号、头像、对白与语音。开启「整套替换」后使用自定义内容。':'本章尚未接管。开启「整套替换」或编辑任一字段即可启用。';
   find('#sceneAudioHint').textContent=configured()&&!custom?'原版对白生效中。开启「整套替换」后使用本章设置。':'WAV / MP3 / OGG · 本地转码后每段 ≤ 4 MiB（约 87 秒）· 未上传则静音';
   find('#sceneLevel').textContent=volume.value==='0'?'静音':volume.value+'%';
   speech()
  }
  function speech(){
   const text=scene[lines[cue].key]||'';
   const parts=cue?[text.trim()].filter(Boolean):text.split(/\r?\n/).map(t=>t.trim()).filter(Boolean);
   line=Math.min(line,Math.max(0,parts.length-1));
   const editing=root.dataset.pane==='Box',sample=editing&&!parts.length;
   const visible=editing||(own()&&parts.length>0);
   const copy=sample?(cue?'带上这份礼物，继续前行吧。':'旅人，请挑选一份礼物。'):parts[line];
   find('#sceneBoxSample').hidden=!sample;
   find('#sceneBoxOpening').setAttribute('aria-pressed',String(!cue));
   find('#sceneBoxFarewell').setAttribute('aria-pressed',String(!!cue));
   find('.as-bubble').hidden=!visible;
   find('#scenePreviewLine').textContent=visible?copy:'';
   find('.as-line-nav').hidden=!visible||parts.length<2;
   find('#sceneLineCount').textContent=parts.length?lines[cue].label+' '+(line+1)+' / '+parts.length:'';
   find('#scenePrev').disabled=!line;
   find('#sceneNext').disabled=line+1>=parts.length
  }
  function setCue(index){cue=index;line=0;speech()}
  find('#sceneBoxOpening').onclick=()=>setCue(0);
  find('#sceneBoxFarewell').onclick=()=>setCue(1);
  find('#scenePrev').onclick=()=>{line--;speech()};
  find('#sceneNext').onclick=()=>{line++;speech()};
  for(const [key,id] of [['name','sceneName'],['subtitle','sceneSubtitle']]){
   const field=find('#'+id);
   field.value=scene[key]||'';
   field.oninput=()=>{
    if(/\p{Cc}/u.test(field.value))field.value=field.value.replace(/\p{Cc}/gu,' ');
    write(key,field.value.trim())
   };
   field.onblur=()=>{field.value=scene[key]||''}
  }
  replace.onchange=()=>{
   stop();
   write('replaceOriginal',replace.checked);
   styleBox()
  };
  volume.value=scene.volume??100;
  volume.oninput=()=>{
   const value=Number(volume.value);
   if(playing)playing.gain.gain.value=value/100;
   write('volume',value)
  };
  function open(value){
   root.dataset.open=String(value);
   find('#sceneTools').hidden=!value;
   toggle.setAttribute('aria-expanded',String(value));
   toggle.innerHTML=value?'只看奖励'+icon('chevronUp'):'编辑场景'+icon('chevronDown');
   if(!value)stop()
  }
  function syncUnit(){if(preview.clientWidth)preview.style.setProperty('--stage-unit',preview.clientWidth/1920)}
  function tab(key){
   stop();
   root.dataset.pane=key;
   find('.as-wrap').hidden=key==='Motion';
   for(const [name] of tabs){
    find('#scene'+name+'Host').hidden=name!==key;
    find('#scene'+name+'Tab').setAttribute('aria-pressed',String(name===key))
   }
   syncUnit();
   speech();
   if(key==='Motion'&&root.dataset.open==='true')sceneMotion.refresh();
   else if(key!=='Motion')sceneMotion.paint(preview,scene)
  }
  toggle.onclick=()=>{
   const value=root.dataset.open!=='true';
   expanded.set(project,value);
   open(value);
   if(value)tab(root.dataset.pane)
  };
  for(const [key] of tabs)find('#scene'+key+'Tab').onclick=()=>tab(key);
  function zoom(value){
   root.dataset.zoom=String(value);
   const button=find('.as-zoom');
   button.setAttribute('aria-pressed',String(value));
   button.title=value?'还原场景预览':'放大场景预览';
   button.setAttribute('aria-label',button.title);
   button.innerHTML=icon(value?'shrink':'expand');
   syncUnit()
  }
  zoom(false);
  alignStage.disconnect();
  alignStage.observe(host.closest('#ancientHall'));
  alignStage.observe(preview);
  find('.as-zoom').onclick=()=>zoom(root.dataset.zoom!=='true');

  function bindFile(key,id,label,read,paint){
   const button=find('#'+id),input=find('#'+id+'File'),clear=find('#'+id+'Clear'),box=button.parentElement;
   let sequence=0;
   async function upload(files){
    const request=++sequence;
    const current=()=>request===sequence&&root.isConnected&&p===project;
    let value;
    box.setAttribute('aria-busy','true');
    try{value=await read(files)}
    catch(error){if(current())say(label+'：'+error.message,true);return}
    finally{if(current())box.removeAttribute('aria-busy')}
    if(!current())return;
    if(busy||taskDesk.committing)return say('正在写入工程，请稍后重新选择。',true);
    if(read===readPng)scene[key+'Fit']=autoFit.standard();
    write(key,value);
    paint();
    if(read===readPng)fitLayer(key);
    else say(chapter+label+'已更新，按 Ctrl+S 保存。')
   }
   if(read===readPng){
    const pick=document.createElement('button');
    pick.type='button';pick.textContent='图库';pick.className='thin';pick.title='选用图片或按 Ctrl+V 粘贴';
    button.after(pick);
    imageDesk.bind(pick,{name:chapter+label,valid:()=>root.isConnected&&p===project,
     apply:row=>upload([imageDesk.asFile(row.png)])})
   }
   button.onclick=()=>input.click();
   input.onchange=()=>{
    if(input.files.length)upload([...input.files]);
    input.value=''
   };
   function cancel(){
    sequence++;
    box.removeAttribute('aria-busy')
   }
   clear.onclick=()=>{
    cancel();
    write(key,'');
    paint();
    if(read===readPng)fitLayer(key);
    button.focus({preventScroll:true})
   };
   box.ondragover=e=>{
    e.preventDefault();e.stopPropagation();
    e.dataTransfer.dropEffect='copy';
    box.classList.add('as-over')
   };
   box.ondragleave=e=>{if(!box.contains(e.relatedTarget))box.classList.remove('as-over')};
   box.ondrop=e=>{
    e.preventDefault();e.stopPropagation();box.classList.remove('as-over');
    upload([...e.dataTransfer.files])
   }
   return cancel
  }
  function image(el,png){
   el.hidden=!png;
   delete el.dataset.fitted;
   if(png)el.src=src(png);else el.removeAttribute('src');
  }
  const show=find('#sceneShowAvatar'),reset=find('#sceneBoxReset'),bubble=find('.as-bubble');
  const title=find('.as-banner'),showTitle=find('#sceneShowTitle'),avatar=find('.as-avatar'),balloon=find('.as-balloon');
  const hud=find('.as-hud'),label=find('#scenePreviewLine'),art=find('.as-box-art');
  const ranges=Object.keys(boxRanges).map(key=>[key,find('#'+rangeId(key))]);
  const colors=[['boxColor',find('#sceneBoxColor')],['textColor',find('#sceneTextColor')]];
  const values=()=>({boxOpacity:100,...boxDefaults,...scene});
  let displayedAvatar,selected,saveTimer;
  function select(part){
   selected?.classList.remove('as-selected');
   selected=part;
   selected?.classList.add('as-selected');
   measure(values())
  }
  function measure(v){
   hud.hidden=!selected;
   if(!selected)return;
   const key=selected.dataset.part;
   const text=key==='title'?`标题 · X ${v.titleX}%  Y ${v.titleY}%  · ${v.titleScale}%`:
    key==='avatar'?`头像 · ${v.avatarSize}px  间距 ${v.avatarGap}  · X ${v.avatarX}  Y ${v.avatarY}`:
    `对话框 · X ${v.boxX}%  Y ${v.boxY}%  · ${v.boxWidth} × ${v.boxHeight}  · ${v.boxScale}%  · 字 ${v.fontSize}`;
   if(hud.textContent!==text)hud.textContent=text;
   hud.classList.toggle('as-low',key==='title'?v.titleY<20:v.boxY<-20)
  }
  function layout(v){
   syncUnit();
   const tail=art.classList.contains('as-tail');
   const left=tail?Math.max(40,v.textPadX+16):v.textPadX;
   const width=Math.max(v.boxWidth,Math.max(80,v.boxWidth-2*v.textPadX)+left+v.textPadX);
   title.hidden=!v.showTitle;
   showTitle.checked=v.showTitle;
   find('#sceneNoTitle').disabled=!v.showTitle;
   if(selected?.hidden)select(null);
   title.style.left=(50+v.titleX)+'%';
   title.style.top=(340+v.titleY*10.8)+'px';
   title.style.setProperty('--part-scale',v.titleScale/100);
   bubble.style.left=(50+v.boxX)+'%';
   bubble.style.bottom=(31-v.boxY)+'%';
   bubble.style.setProperty('--part-scale',v.boxScale/100);
   avatar.style.width=v.avatarSize+'px';
   avatar.style.marginRight=v.avatarGap+'px';
   avatar.style.transform=`translate(${v.avatarX}px,${v.avatarY}px)`;
   balloon.style.width=width+'px';
   balloon.style.minHeight=v.boxHeight+'px';
   balloon.style.padding=`${v.textPadY}px ${v.textPadX}px ${v.textPadY}px ${left}px`;
   label.style.fontSize=v.fontSize+'px';
   for(const [key,input] of ranges){
    const value=v[key];
    if(input.valueAsNumber===value&&input.dataset.synced===String(value))continue;
    input.value=value;
    input.dataset.synced=value;
    const sign=input.min<0&&value>0?'+':'';
    input.nextElementSibling.textContent=sign+Number(value.toFixed(2))+(boxRanges[key][3]||'px');
    input.setAttribute('aria-valuetext',input.nextElementSibling.textContent)
   }
   reset.disabled=Object.entries(boxDefaults).every(([key,value])=>v[key]===value);
   measure(v)
  }
  function styleBox(){
   const png=scene.dialogueBox;
   const level=scene.boxOpacity??100;
   show.checked=scene.showAvatar===true;
   const face=show.checked&&(scene.avatar||scene.portrait);
   avatar.hidden=!face;
   if(displayedAvatar!==face){
    image(find('#sceneAvatarImg'),face);
    if(face)autoFit.paint(find('#sceneAvatarImg'),scene,'avatar');
    displayedAvatar=face
   }
   for(const [key,field] of colors){
    field.value=scene[key]??(key==='boxColor'?'#264653':'#FFFFFF');
    field.disabled=key==='boxColor'&&!!png;
    field.nextElementSibling.textContent=field.value.toUpperCase()
   }
   art.style.backgroundColor=png?'transparent':scene.boxColor??'#264653';
   art.style.opacity=level/100;
   art.classList.toggle('as-picture',!!png);
   const tail=!!face&&!png&&level===100;
   art.classList.toggle('as-tail',tail);
   label.style.color=scene.textColor??'#FFFFFF';
   label.style.textShadow=tail?'1px 1px 1px #0005':'none';
   layout(values());
   find('#sceneBoxHint').textContent=(configured()&&!own()?'仅预览，开启「整套替换」后生效。':'')+
    (level===0?'底图已隐藏，文字仍然显示。':png?'底图铺满气泡，清除后可改底色。':'可拖入横版 PNG。')+
    (show.checked&&!face?'请在「角色与场景」添加小图标或立绘。':'拖动定位，拉手柄调尺寸，滚轮缩放，Alt + 滚轮调字号。')
  }
  function persist(){
   clearTimeout(saveTimer);
   saveTimer=setTimeout(()=>{if(project===p&&dirty)save(true).catch(report)},280)
  }
  function limit(key,value){
   const [,min,max]=boxRanges[key];
   return Math.min(max,Math.max(min,fractional(key)?Number(value.toFixed(2)):Math.round(value)))
  }
  function edit(patch){
   const v=values(),keys=Object.keys(patch);
   for(const key of keys)if(boxRanges[key])patch[key]=limit(key,patch[key]);
   const key=keys.find(k=>v[k]!==patch[k]);
   if(!key)return false;
   const first=!configured();
   if(first)project.ancientScenes.push(scene);
   Object.assign(scene,patch);
   if(first||!dirty)changed(key);
   else live.layer(act,key);
   if(first||keys.some(k=>['showAvatar','boxOpacity','boxColor','textColor'].includes(k)))styleBox();
   else layout(values());
   return true
  }
  function apply(patch){
   if(edit(patch))persist()
  }
  for(const [key,field] of [...ranges,...colors]){
   field.oninput=()=>edit({[key]:field.type==='range'?field.valueAsNumber:field.value.toUpperCase()});
   field.onchange=persist
  }
  show.onchange=()=>apply({showAvatar:show.checked});
  showTitle.onchange=()=>apply({showTitle:showTitle.checked});
  find('#sceneHideTitle').onclick=find('#sceneNoTitle').onclick=()=>apply({showTitle:false});
  reset.onclick=()=>apply(boxDefaults);
  find('#sceneNovel').onclick=()=>apply({boxX:0,boxY:22,boxScale:100,boxWidth:1060,boxHeight:128,
   showAvatar:true,avatarSize:128,avatarGap:-48,avatarX:0,avatarY:0,textPadX:66,textPadY:20,fontSize:28});
  find('#sceneCompact').onclick=()=>apply({boxX:0,boxY:0,boxScale:100,boxWidth:620,boxHeight:64,
   avatarSize:64,avatarGap:8,avatarX:0,avatarY:0,textPadX:20,textPadY:10,fontSize:22});

  // Use the gesture's starting transform: a resize must not change the units of the next move.
  let drag,frame;
  function move(){
   frame=0;
   const {start:v,scale,part,handle,unit,x,y,originX,originY}=drag;
   const dx=(x-originX)/unit,dy=(y-originY)/unit;
   const localX=dx/scale,localY=dy/scale;
   let patch;
   if(handle==='left'||handle==='right'){
    const sign=handle==='left'?-1:1;
    const boxWidth=limit('boxWidth',v.boxWidth+sign*localX);
    // Centered HBox: move its center half the width delta to pin the opposite edge.
    patch={boxWidth,boxX:v.boxX+sign*(boxWidth-v.boxWidth)*scale/38.4}
   }else if(handle==='bottom'){
    const boxHeight=limit('boxHeight',drag.height+localY);
    const height=Math.max(boxHeight,drag.minHeight),row=Math.max(height,drag.face);
    patch={boxHeight,boxY:v.boxY+(row-drag.row+(height-drag.height)*scale)/21.6}
   }else if(handle==='title'){
    patch={titleScale:v.titleScale+200*(dx*drag.width+dy*drag.height)/(drag.width**2+drag.height**2)}
   }else if(part==='title'){
    patch={titleX:v.titleX+dx/19.2,titleY:v.titleY+dy/10.8}
   }else if(part==='avatar'){
    // A negative gap changes the row's measured width. Offset its center so the
    // balloon stays still; spill motion beyond the gap limits into the icon.
    const size=handle?limit('avatarSize',v.avatarSize+(Math.abs(localX)>Math.abs(localY)?localX:localY)):v.avatarSize;
    const shift=handle?size-v.avatarSize:localX;
    const gap=limit('avatarGap',v.avatarGap-shift);
    const rowDelta=size-v.avatarSize+gap-v.avatarGap;
    patch={avatarSize:size,avatarGap:gap,avatarX:v.avatarX+shift+gap-v.avatarGap,
     avatarY:v.avatarY+(handle?(size-v.avatarSize)/2:localY),boxX:v.boxX-rowDelta*scale/38.4};
    if(handle)patch.boxY=v.boxY+(Math.max(size,drag.height)-drag.row)/21.6
   }else patch={boxX:v.boxX+dx/19.2,boxY:v.boxY+dy/10.8};
   if(edit(patch))drag.edited=true
  }
  preview.onpointerdown=e=>{
   if(drag||e.button!==0||e.target.closest('button'))return;
   const target=e.target.closest('[data-part]');
   select(target);
   if(!target)return;
   e.preventDefault();
   const start=values(),part=target.dataset.part;
   drag={id:e.pointerId,part,handle:e.target.dataset.handle,start,unit:preview.clientWidth/1920,scale:start.boxScale/100,
    originX:e.clientX,originY:e.clientY,width:target.offsetWidth,height:part==='title'?title.offsetHeight:balloon.offsetHeight,
    minHeight:label.offsetHeight+start.textPadY*2,row:bubble.offsetHeight,face:avatar.offsetHeight};
   preview.setPointerCapture(e.pointerId);
   preview.classList.add('as-dragging')
  };
  preview.onpointermove=e=>{
   if(drag?.id!==e.pointerId)return;
   drag.x=e.clientX;drag.y=e.clientY;
   if(!frame)frame=requestAnimationFrame(move)
  };
  preview.onpointerup=preview.onpointercancel=preview.onlostpointercapture=e=>{
   if(drag?.id!==e.pointerId)return;
   if(frame){cancelAnimationFrame(frame);move()}
   if(drag.edited)persist();
   drag=null;
   preview.classList.remove('as-dragging')
  };
  preview.addEventListener('wheel',e=>{
   const target=e.target.closest('[data-part]');
   if(!target||drag||e.target.closest('button')||!e.deltaY)return;
   e.preventDefault();
   select(target);
   const key=target===avatar?'avatarSize':target===title?'titleScale':e.altKey?'fontSize':'boxScale';
   const delta=key==='fontSize'?1:key==='avatarSize'?4:2;
   apply({[key]:values()[key]-Math.sign(e.deltaY)*delta})
  },{passive:false});
  const repaintLayers=[];
  for(const {key,id,label,hint} of [...layers,boxLayer]){
   find('#'+id+'Draw').onclick=()=>taskDesk.prefill('给'+chapter+'先古生成并替换'+(key==='avatar'?'头像':label)+' PNG，','review').catch(report);
   const button=find('#'+id);
   function paint(){
    const png=scene[key];
    image(button.querySelector('img'),png);
    if(key!=='avatar')image(find('#'+id+'Img'),png);
    if(png){
     autoFit.paint(button.querySelector('img'),scene,key);
     if(key!=='avatar')autoFit.paint(find('#'+id+'Img'),scene,key)
    }
    button.querySelector('.as-choose').textContent=key==='avatar'?'地图 / 房间':png?'更换图片':hint+' PNG';
    find('#'+id+'Clear').hidden=!png;
    button.parentElement.classList.toggle('as-set',!!png)
   }
   paint();repaintLayers.push(paint);
   bindFile(key,id,label,readPng,()=>{
    paint();styleBox();
    if(key==='background'||key==='portrait'){
     sceneMotion.paint(preview,scene);
     sceneMotion.refresh()
    }
   })
  }
  for(const [index,{key,id,label,limit,voice,audio}] of lines.entries()){
   const field=find('#'+id),play=find('#'+audio+'Play'),button=find('#'+audio);
   function count(){find('#'+id+'Count').textContent=field.value.length+' / '+limit}
   field.value=scene[key]||'';
   field.onfocus=()=>setCue(index);
   field.oninput=()=>{
    if(/[\u0000-\u0009\u000b\u000c\u000e-\u001f\u007f-\u009f]/u.test(field.value))
     field.value=field.value.replace(/[\u0000-\u0009\u000b\u000c\u000e-\u001f\u007f-\u009f]/gu,' ');
    cue=index;
    line=index?0:Math.max(0,field.value.slice(0,field.selectionStart).split(/\r?\n/).filter(t=>t.trim()).length-1);
    write(key,field.value);
    count()
   };
   count();
   function paint(){
    const value=scene[voice];
    button.textContent=value?'换语音':'＋ '+label+'语音';
    play.disabled=!value;
    find('#'+audio+'Time').textContent=value?duration(value):'未上传';
    find('#'+audio+'Clear').hidden=!value;
    button.parentElement.classList.toggle('as-set',!!value)
   }
   paint();repaintLayers.push(()=>{
    if(field!==document.activeElement)field.value=scene[key]||'';
    count();paint()
   });
   bindFile(voice,audio,label+'语音',readVoice,()=>{stop();setCue(index);paint()});
   play.onclick=()=>{
    setCue(index);
    listen(play,scene[voice],Number(volume.value),host).catch(report)
   }
  }
  // The live merge can land in the middle of a slider drag. Keep the mounted
  // controls, their handlers and their shared scene reference until focus leaves.
  root.refreshScene=()=>{
   const index=project.ancientScenes.findIndex(s=>s.act===act);
   if(scene!==project.ancientScenes[index]){
    for(const key of Object.keys(scene))delete scene[key];
    Object.assign(scene,project.ancientScenes[index]||{act});
    if(index>=0)project.ancientScenes[index]=scene
   }
   for(const [field,value] of [[find('#sceneName'),scene.name],[find('#sceneSubtitle'),scene.subtitle],[volume,scene.volume??100]])
    if(field!==document.activeElement)field.value=value??'';
   for(const paint of repaintLayers)paint();
   displayedAvatar=undefined;
   caption();styleBox();
   sceneMotion.paint(preview,scene)
  };
  caption();styleBox();
  open(expanded.get(project)??true);
  sceneMotion.mount(motion,scene,write);
  tab(keepBox?'Box':'Identity');
  const fitLayer=autoFit.controls(find('#sceneFit'),scene,true,()=>{
   for(const {id,key} of [...layers,boxLayer]){
    if(scene[key])autoFit.paint(find('#'+id+' img'),scene,key);
    autoFit.paint(find('#'+id+'Img'),scene,key)
   }
   sceneMotion.refresh()
  })
 }
 return {render,readPng,align}
})();
