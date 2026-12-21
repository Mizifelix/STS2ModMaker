'use strict';
(()=>{
 const panel=$('#assistant'),prompt=$('#taskPrompt'),send=$('#taskSend');
 const grip=$('#composerGrip'),full=$('#composerFull');
 const heightKey='sts2.composerHeight',standard=96,minimum=76;
 let preferred=Number(localStorage.getItem(heightKey))||standard,drag;
 function fit(){
  // Reserve space above the prompt for the toolbar and conversation.
  const maximum=Math.max(minimum,Math.floor(innerHeight*.7)-(panel.dataset.expanded==='true'?245:111));
  const h=Math.max(minimum,Math.min(maximum,Math.round(preferred)));
  panel.style.setProperty('--composer-height',h+'px');
  grip.setAttribute('aria-valuemin',minimum);
  grip.setAttribute('aria-valuemax',maximum);
  grip.setAttribute('aria-valuenow',h);
  return h
 }
 function resize(height){
  preferred=height;
  preferred=fit()
 }
 function remember(){
  localStorage.setItem(heightKey,preferred);
  window.chrome?.webview?.postMessage('composer:'+preferred)
 }
 grip.addEventListener('pointerdown',e=>{
  if(e.button!==0)return;
  drag={id:e.pointerId,y:e.clientY,h:prompt.offsetHeight};
  if(e.isTrusted)grip.setPointerCapture(e.pointerId);
  document.body.classList.add('dragDock')
 });
 document.addEventListener('pointermove',e=>{
  if(drag?.id===e.pointerId)resize(drag.h+drag.y-e.clientY)
 });
 function finish(e){
  if(drag?.id!==e.pointerId)return;
  drag=null;
  document.body.classList.remove('dragDock');
  remember()
 }
 document.addEventListener('pointerup',finish);
 document.addEventListener('pointercancel',finish);
 grip.addEventListener('dblclick',()=>{
  preferred=standard;fit();remember()
 });
 grip.addEventListener('keydown',e=>{
  if(!['ArrowUp','ArrowDown'].includes(e.key))return;
  e.preventDefault();
  resize(prompt.offsetHeight+(e.key==='ArrowUp'?24:-24));
  remember()
 });

 const writing=()=>panel.classList.contains('composerWriting');
 function setWriting(on){
  panel.classList.toggle('composerWriting',on);
  full.setAttribute('aria-pressed',String(on));
  full.innerHTML=on?icon('shrink')+'还原 · Esc':icon('expand')+'放大'
 }
 full.onclick=()=>{
  setWriting(!writing());
  prompt.focus({preventScroll:true})
 };
 function beforeSend(){
  if(writing()&&!send.disabled&&(prompt.value.trim()||!$('#taskAttachments').hidden))setWriting(false)
 }
 send.addEventListener('click',beforeSend);
 document.addEventListener('keydown',e=>{
  if(!writing()||e.isComposing||modal.open)return;
  if(e.key==='Escape'){
   e.preventDefault();e.stopPropagation();
   setWriting(false);prompt.focus({preventScroll:true})
  }else if(e.target===prompt&&e.key==='Enter'&&!e.shiftKey)beforeSend()
 },true);
 new MutationObserver(()=>{
  if(writing()&&panel.classList.contains('mini'))setWriting(false);
  fit()
 }).observe(panel,{attributes:true,attributeFilter:['class','data-expanded']});
 window.addEventListener('resize',fit);
 setWriting(false);fit()
})();
