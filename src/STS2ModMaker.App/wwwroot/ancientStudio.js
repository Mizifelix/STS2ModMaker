'use strict';
window.ancientStudio=(()=>{
 const layers=[
  {key:'background',id:'sceneBackground',label:'背景',hint:'16:9',icon:'image'},
  {key:'portrait',id:'scenePortrait',label:'角色立绘',hint:'透明底',icon:'character'},
  {key:'avatar',id:'sceneAvatar',label:'独立小图标',hint:'方形',icon:'character'}
 ];
 const boxLayer={key:'dialogueBox',id:'sceneDialogueBox',label:'对话框底图',hint:'横版',icon:'image'};
 const boxDefaults={dialogueBox:'',boxColor:'#264653',textColor:'#FFFFFF',boxOpacity:100,showAvatar:false};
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
 const tabs=[['Identity','角色与场景','image'],['Speech','台词与语音','event'],['Box','对话框','settings'],['Motion','动画','play']];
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
 function render(host,act){
  stop();
  const project=p,chapter='第'+'一二三'[act-1]+'章';
  const scene=project.ancientScenes.find(s=>s.act===act)??{act,name:'',background:'',portrait:'',replaceOriginal:true};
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
    <div class="as-wrap">
     <div class="as-monitor">
      <button id="scenePreview" type="button" aria-pressed="false">
       <img id="sceneBackgroundImg" hidden alt="场景背景" draggable="false">
       <img id="scenePortraitImg" hidden alt="角色立绘" draggable="false">
       <span class="as-blank"></span>
       <span class="as-bubble" hidden>
        <img id="sceneAvatarImg" alt="对话头像" hidden draggable="false">
        <span class="as-balloon">
         <span class="as-box-art"><img id="sceneDialogueBoxImg" alt="" hidden draggable="false"></span>
         <span id="scenePreviewLine"></span>
        </span>
       </span>
       <span id="sceneBoxSample" hidden>样例 · 不写入游戏</span>
       <span class="as-banner"><b id="scenePreviewName"></b><small id="scenePreviewSubtitle"></small></span>
       <span class="as-zoom"></span>
      </button>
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
      <div class="as-box-toolbar">
       <div role="group" aria-label="预览台词">
        <button type="button" id="sceneBoxOpening">开场</button>
        <button type="button" id="sceneBoxFarewell">选后</button>
       </div>
       <label class="as-switch"><input type="checkbox" id="sceneShowAvatar" role="switch"><span>显示对话头像</span></label>
       <button type="button" id="sceneArrange" title="按当前对话框、背景或立绘建议开场分页与配色，发送前确认">按图排版</button>
       <button type="button" id="sceneBoxReset" title="恢复本章默认样式，移除底图，保留台词、图标和语音">${icon('refresh')}重置样式</button>
      </div>
      <div class="as-box-design">
       ${slot(boxLayer)}
       <label class="as-swatch">底色<input type="color" id="sceneBoxColor"><output for="sceneBoxColor"></output></label>
       <label class="as-swatch">文字<input type="color" id="sceneTextColor"><output for="sceneTextColor"></output></label>
      </div>
      <label class="as-box-slider">底图不透明度<input type="range" id="sceneBoxOpacity" min="0" max="100" step="1"><output for="sceneBoxOpacity" id="sceneBoxLevel"></output></label>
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
   find('.as-bubble').title=visible?copy:'';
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
  function tab(key){
   stop();
   root.dataset.pane=key;
   find('.as-wrap').hidden=key==='Motion';
   for(const [name] of tabs){
    find('#scene'+name+'Host').hidden=name!==key;
    find('#scene'+name+'Tab').setAttribute('aria-pressed',String(name===key))
   }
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
   preview.setAttribute('aria-pressed',String(value));
   preview.title=value?'还原场景预览':'放大场景预览';
   preview.setAttribute('aria-label',preview.title);
   find('.as-zoom').innerHTML=icon(value?'shrink':'expand')
  }
  zoom(false);
  preview.onclick=()=>zoom(root.dataset.zoom!=='true');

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
    write(key,value);
    paint();
    say(chapter+label+'已更新，按 Ctrl+S 保存。')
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
   if(png)el.src=src(png);else el.removeAttribute('src')
  }
  const show=find('#sceneShowAvatar'),opacity=find('#sceneBoxOpacity'),reset=find('#sceneBoxReset');
  const colors=[['boxColor',find('#sceneBoxColor')],['textColor',find('#sceneTextColor')]];
  let displayedAvatar;
  function styleBox(){
   const png=scene.dialogueBox;
   const level=scene.boxOpacity??boxDefaults.boxOpacity;
   show.checked=scene.showAvatar===true;
   const face=show.checked&&(scene.avatar||scene.portrait);
   if(displayedAvatar!==face){
    image(find('#sceneAvatarImg'),face);
    displayedAvatar=face
   }
   opacity.value=level;
   find('#sceneBoxLevel').textContent=level+'%';
   for(const [key,field] of colors){
    field.value=scene[key]??boxDefaults[key];
    field.disabled=key==='boxColor'&&!!png;
    field.nextElementSibling.textContent=field.value.toUpperCase()
   }
   const art=find('.as-box-art');
   art.style.backgroundColor=png?'transparent':scene.boxColor??boxDefaults.boxColor;
   art.style.opacity=level/100;
   art.classList.toggle('as-picture',!!png);
   const tail=!!face&&!png&&level===100;
   art.classList.toggle('as-tail',tail);
   const label=find('#scenePreviewLine');
   label.style.color=scene.textColor??boxDefaults.textColor;
   label.style.textShadow=tail?'1px 1px 1px #0005':'none';
   reset.disabled=Object.entries(boxDefaults).every(([key,value])=>(scene[key]??value)===value);
   find('#sceneBoxHint').textContent=(configured()&&!own()?'仅预览，开启「整套替换」后生效。':'')+
    (level===0?'底图已隐藏，文字仍然显示。':png?'底图按框拉伸，清除后可改底色。':'点击或拖入横版 PNG，自适应对话框。')+
    (show.checked&&!face?'请在「角色与场景」添加小图标或立绘。':'开场与选后共用本章样式。')
  }
  for(const [key,field] of colors)field.oninput=()=>{write(key,field.value.toUpperCase());styleBox()};
  opacity.oninput=()=>{write('boxOpacity',Number(opacity.value));styleBox()};
  show.onchange=()=>{write('showAvatar',show.checked);styleBox()};
  for(const {key,id,label,hint} of [...layers,boxLayer]){
   find('#'+id+'Draw').onclick=()=>taskDesk.prefill('给'+chapter+'先古生成并替换'+(key==='avatar'?'头像':label)+' PNG，','review').catch(report);
   const button=find('#'+id);
   function paint(){
    const png=scene[key];
    image(button.querySelector('img'),png);
    if(key!=='avatar')image(find('#'+id+'Img'),png);
    button.querySelector('.as-choose').textContent=key==='avatar'?'地图 / 房间':png?'更换图片':hint+' PNG';
    find('#'+id+'Clear').hidden=!png;
    button.parentElement.classList.toggle('as-set',!!png)
   }
   paint();
   const cancel=bindFile(key,id,label,readPng,()=>{
    paint();styleBox();
    if(key==='background'||key==='portrait'){
     sceneMotion.paint(preview,scene);
     sceneMotion.refresh()
    }
   })
   if(key==='dialogueBox')reset.onclick=()=>{
    cancel();
    Object.assign(scene,boxDefaults);
    changed('dialogueBox');
    paint();styleBox()
   }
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
   paint();
   bindFile(voice,audio,label+'语音',readVoice,()=>{stop();setCue(index);paint()});
   play.onclick=()=>{
    setCue(index);
    listen(play,scene[voice],Number(volume.value),host).catch(report)
   }
  }
  caption();styleBox();
  open(expanded.get(project)??true);
  sceneMotion.mount(motion,scene,write);
  tab('Identity')
 }
 return {render,readPng}
})();
