'use strict';
// One settings panel and one conversation. Keep the editor's PNG drop targets independent.
window.workshopAI=(()=>{
 const settingsBox=$('#aiSettings'),target=()=>kinds.includes(page)?current():null;
 const call=(route,data={})=>api('codex/'+route,data);
 let problemCount=0;
 const tiers=['low','medium','high','xhigh','ultra','max'];
 const tierName=t=>aiEffortName[t]+(advanced&&t!=='none'?' ('+t+')':'');
 const setOptions=(v,protocol)=>(protocol==='codex-cli'?[...tiers,'none']:['none',...tiers]).map(t=>option(t,tierName(t),t===v).replace('<option','<option title="'+t+'"')).join('');
 const manager=providerPanel(settingsBox,call,setOptions,()=>taskDesk.invalidated());
 async function settings(){
  manager.open(await call('providers'))
 }
 function close(){
  manager.close();$('#taskPrompt').focus({preventScroll:true})
 }
 async function save(){
  await manager.save();taskDesk.invalidated();close();say('已保存并启用连接')
 }
 document.addEventListener('click',e=>{
  switch(e.target.closest('[data-ai]')?.dataset.ai){
   case 'art':return art();
   case 'dismiss':return close();
   case 'saveSettings':return save().catch(report)
  }
 });
 function art(){
  if(!advanced&&pillars.includes(page)&&!$('#artwork'))showArt();
  const block=$('#artwork'),edit=$('#edit');
  if(!block)return;
  block.classList.add('alert');
  edit.scrollBy({top:block.getBoundingClientRect().top-edit.getBoundingClientRect().top-8,behavior:'smooth'});
  setTimeout(()=>block.classList.remove('alert'),2300)
 }
 document.addEventListener('dragover',e=>{
  if(!e.dataTransfer.types.includes('Files'))return;e.preventDefault();
  const drop=e.target.closest('#artwork,.card,.tip,.previewDrop,.trialScene');
  e.dataTransfer.dropEffect=drop&&!taskDesk.committing?'copy':'none';
  $('.dropPng')?.classList.toggle('hover',!!drop)
 });
 document.addEventListener('dragleave',e=>{if(!e.relatedTarget)$('.dropPng')?.classList.remove('hover')});
 document.addEventListener('drop',async e=>{
  e.preventDefault();$('.dropPng')?.classList.remove('hover');
  if(!e.target.closest('#artwork,.card,.tip,.previewDrop,.trialScene')||taskDesk.committing)return;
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
    if(target()!==i||taskDesk.committing)return;
    i.png=png;dirty=true;
    if(i.kind==='monster'){render(true);say('已换图，按 Ctrl+S 保存');return}
    i.artFit=autoFit.standard();render(true);
    if(await save(true))say('图片已自动适配并保存')
   }catch(ex){report(ex)}
  };
  reader.onerror=()=>report(reader.error);reader.readAsDataURL(file)
 });
 window.addEventListener('error',()=>problemCount++);
 window.addEventListener('unhandledrejection',()=>problemCount++);
 function sync(){window.taskDesk?.sync()}
 function modeChanged(){if(!settingsBox.hidden)manager.close();sync()}
 return {sync,modeChanged,settings,close,get running(){return !!window.taskDesk?.committing},get errors(){return problemCount}}
})();
