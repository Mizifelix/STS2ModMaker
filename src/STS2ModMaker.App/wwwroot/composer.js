'use strict';
(()=>{
 const panel=$('#assistant'),desk=$('#taskDesk'),composer=$('.taskComposer');
 const prompt=$('#taskPrompt'),options=$('.taskOptions'),send=$('#taskSend');

 // Reuse the live controls: tasks.js owns drafts, keyboard handling and dispatch.
 composer.id='taskComposer';
 desk.append(composer);
 composer.append(options);
 prompt.rows=5;
 composer.insertAdjacentHTML('afterbegin','<div id="composerGrip" role="separator" tabindex="0" aria-orientation="horizontal" aria-controls="taskPrompt" aria-label="调整输入框高度" title="上下拖动调整输入框 · 双击恢复默认高度"></div>');
 options.insertAdjacentHTML('beforeend','<small class="composerKeys">Shift+Enter 换行</small><button type="button" class="thin" id="composerFull" aria-controls="taskPrompt"></button>');
 options.append(send);
 const compact=$('#taskDesk [data-task=min]');
 compact.textContent='折叠输入';
 compact.title='收为底部细条，保留各栏草稿';

 const grip=$('#composerGrip'),full=$('#composerFull');
 const heightKey='sts2.composerHeight',standard=136,minimum=76;
 let preferred=Number(localStorage.getItem(heightKey))||standard,drag;
 function fit(){
  // Reserve space above the prompt for the toolbar, lanes and conversation.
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
  full.innerHTML=on?icon('shrink')+'还原 · Esc':icon('expand')+'全屏写作'
 }
 full.onclick=()=>{
  setWriting(!writing());
  prompt.focus({preventScroll:true})
 };
 function beforeSend(){
  if(writing()&&!send.disabled&&prompt.value.trim())setWriting(false)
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
  if(!panel.classList.contains('taskView')||panel.classList.contains('mini'))setWriting(false);
  fit()
 }).observe(panel,{attributes:true,attributeFilter:['class','data-expanded']});
 window.addEventListener('resize',fit);
 setWriting(false);fit()
})();
