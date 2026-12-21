'use strict';
// The editor receives a public view only. Secret fields are write-only, never part of a saved draft.
const aiProtocols={
 'codex-cli':'本机助手',
 'openai-chat':'通用对话',
 'openai-responses':'通用响应',
 'anthropic':'克劳德原生消息',
 'gemini':'谷歌原生生成'
};
const aiPresets=[
 ['cli','本机 Codex CLI','codex-cli','',''],
 ['openai','OpenAI 官方','openai-chat','https://api.openai.com/v1','gpt-4o-mini'],
 ['responses','OpenAI Responses','openai-responses','https://api.openai.com/v1','gpt-5'],
 ['deepseek','DeepSeek','openai-chat','https://api.deepseek.com/v1','deepseek-chat'],
 ['router','OpenRouter','openai-chat','https://openrouter.ai/api/v1','openai/gpt-4o-mini'],
 ['silicon','硅基流动 · SiliconFlow','openai-chat','https://api.siliconflow.cn/v1',''],
 ['glm','智谱 GLM','openai-chat','https://open.bigmodel.cn/api/paas/v4',''],
 ['dash','阿里百炼 · DashScope','openai-chat','https://dashscope.aliyuncs.com/compatible-mode/v1',''],
 ['kimi','月之暗面 · Kimi','openai-chat','https://api.moonshot.cn/v1',''],
 ['claude','Anthropic Claude','anthropic','https://api.anthropic.com',''],
 ['gemini','Google Gemini','gemini','https://generativelanguage.googleapis.com',''],
 ['ollama','本地 Ollama','openai-chat','http://127.0.0.1:11434/v1',''],
 ['custom','自定义中转站','openai-chat','','']
];
const aiOpenAI=protocol=>['openai-chat','openai-responses'].includes(protocol);
const aiReasoning=protocol=>protocol==='codex-cli'||aiOpenAI(protocol);
const aiModelName=p=>p.model||'CLI 默认模型';
const aiSlowEffort=effort=>['xhigh','ultra','max'].includes(effort);
const aiEffortName={none:'默认',low:'极速',medium:'均衡',high:'深度',xhigh:'强力',ultra:'超深',max:'极致'};
// Anchor to the host's elapsed time, including when re-opening a running task.
// The display keeps ticking even when polling waits for a response.
function aiRunClock(node){
 let timer,id,started,label;
 function tick(){
  const text='已用 '+Math.floor((performance.now()-started)/1000)+'s · '+label;
  if(node.textContent!==text)node.textContent=text
 }
 return job=>{
  node.hidden=!job;
  if(!job){clearInterval(timer);timer=null;return}
  const key=job.taskId||job.key,start=performance.now()-(job.seconds||0)*1000;
  if(!timer||key!==id){
   clearInterval(timer);id=key;started=start;timer=setInterval(tick,1000)
  }else started=Math.min(started,start);
  label=job.local?'本地规则':(aiEffortName[job.effort]||'默认')+(aiSlowEffort(job.effort)?'('+job.effort+')':'')+(job.localTools?' · 本地工具':'');
  tick()
 }
}
function providerPanel(root,call,options,saved){
 let config,item,version=0,clearKey=false,clearHeaders=false;
 const val=id=>$('#cfg-'+id).value.trim();
 const on=id=>$('#cfg-'+id).checked;
 const num=id=>val(id)===''?null:Number(val(id));
 const label=(title,contents,cls='')=>`<label class="${cls}"><span>${title}</span>${contents}</label>`;
 const field=(id,value,hint='',type='text')=>`<input id="cfg-${id}" type="${type}" value="${H(value)}" placeholder="${H(hint)}" autocomplete="off" spellcheck="false">`;
 const check=(id,title,checked)=>`<label class="check"><input id="cfg-${id}" type="checkbox" ${checked?'checked':''}><span>${title}</span></label>`;
 const button=(act,title,cls='thin ghost')=>`<button type="button" class="${cls}" data-provider="${act}">${title}</button>`;
 const kind=protocol=>({'codex-cli':'本机','openai-chat':'对话','openai-responses':'响应','anthropic':'消息','gemini':'谷歌'})[protocol];
 function notice(text,state=''){
  const status=$('#cfgResult');status.textContent=text;status.title=text;status.dataset.state=state
 }
 function list(){
  $('#savedProfiles').innerHTML=config.profiles.map(p=>button('edit:'+p.id,
   `<div class="profileText"><strong>${H(!advanced&&p.id==='local'?'本机助手':p.name)}</strong><small>${H(advanced?aiModelName(p):aiProtocols[p.protocol])}</small></div><span>${kind(p.protocol)}</span>${config.activeProfileId===p.id?'<i title="已启用"></i>':''}`,
   'profileRow'+(p.id===item?.id?' selected':'')+(p.id===config.activeProfileId?' active':''))).join('');
  $('[data-provider=copy]').disabled=!item?.id;
  $('[data-provider=delete]').disabled=!item?.id||item.id==='local'
 }
 function open(data,id=data.activeProfileId){
  config=data;
  root.hidden=false;
  root.innerHTML=`<div class="providerSide">
    <div class="row between"><h2>接口方案</h2><small>${data.profiles.length} 个已保存</small></div>
    ${button('new',icon('plus')+' 新建方案','newProfile thin')}
    <div id="savedProfiles"></div>
    <div class="row profileOps">${button('copy',icon('copy')+'复制')+button('delete',icon('del')+'删除','thin ghost del')}</div>
   </div>
   <div class="providerBody">
    <div id="profileFields"></div>
    <div class="sharedPrefs">
     <b>通用偏好</b>${check('autoBuild','自动编译验证',data.autoBuild)}
     ${label('最多修复',`<select id="cfg-rounds">${[0,1,2].map(v=>option(v,v+' 轮',data.autoFixRounds===v)).join('')}</select>`)}
     ${check('autoDeploy','助手写入后自动编译替换进游戏',data.autoDeploy)}
     ${check('preferGpt','智能判断',data.preferGpt)}
    </div>
    <div class="row profileFoot">
     ${button('probe',icon('refresh')+'测试连接','thin outline')}
     ${button('testReply','实测回复','thin outline')}
     <output id="cfgResult" role="status"></output>
     <button data-ai="dismiss" class="thin ghost">返回对话</button>
     <button data-ai="saveSettings" class="primary">保存并启用</button>
    </div>
   </div>`;
  $('#cfg-autoDeploy').onchange=e=>{if(e.target.checked)$('#cfg-autoBuild').checked=true};
  $('#cfg-autoBuild').onchange=e=>{if(!e.target.checked)$('#cfg-autoDeploy').checked=false};
  edit(config.profiles.find(p=>p.id===id))
 }
 function begin(){
  version++;list();notice('');
  $('[data-provider=probe]').disabled=!item;
  $('[data-provider=testReply]').disabled=!item;
  $('[data-ai=saveSettings]').disabled=!item;
  $('#profileFields').scrollTop=0
 }
 function presets(){
  item=null;begin();
  $('#profileFields').innerHTML=`<h2>选择接入预设 <small>地址与模型均可修改</small></h2>
   <div class="presetGrid">${aiPresets.map(([code,title,proto])=>button('preset:'+code,
     `<b>${title}</b><small>${aiProtocols[proto]}</small>`,'preset')).join('')}</div>`
 }
 function preset(code){
  const [,name,protocol,baseUrl,model]=aiPresets.find(p=>p[0]===code);
  const cli=config.profiles.find(p=>p.id==='local');
  edit({id:'',name,protocol,baseUrl,model,codexPath:cli.codexPath,reasoningEffort:code==='cli'?'low':'none',stream:true,strictJson:true,fastMode:false,timeoutSeconds:120})
 }
 function edit(p){
  item=p;begin();clearKey=false;clearHeaders=false;
  const isCli=p.protocol==='codex-cli',claude=p.protocol==='anthropic',gemini=p.protocol==='gemini';
  const effort=label('思考强度 <small id="cfg-slow" hidden>· 深度较慢，推荐极速/均衡</small>',`<select id="cfg-effort">${options(p.reasoningEffort,p.protocol)}</select>`);
  const proto=`<select id="cfg-protocol" ${p.id==='local'?'disabled':''}>${Object.entries(aiProtocols).map(([code,name])=>option(code,name,code===p.protocol)).join('')}</select>`;
  const keyField=`<div class="secret row">${field('key','',p.hasApiKey?'已保存 '+p.apiKeyMask+' · 留空保留':'本机地址可免填','password')}${button('clearKey','清除')}</div>`;
  const modelField=`<div class="row modelField">${field('model',p.model,isCli?'留空使用 CLI 默认模型':'填写或拉取模型名称（必填）')}
    <select hidden id="cfg-models" aria-label="拉取到的模型"></select>${button('models',icon('refresh')+'拉取模型','thin')}${isCli?button('resetModel','恢复默认模型','thin'):''}</div>`;
  const fast=check('fastMode',isCli?'加速模式':'优先服务',p.fastMode);
  $('#profileFields').innerHTML=`<h2>${p.id?'方案配置':'新建方案'} <small>${p.id==='local'?'内置 · 自动定位本机助手':p.id===config.activeProfileId?'当前启用':'保存后即切换到此方案'}</small></h2>
   <div class="cfgGrid">
   ${label('方案名称',field('name',!advanced&&p.id==='local'&&p.name==='本机 Codex CLI'?'本机助手':p.name,'自定义显示名'))+label('接入协议',proto)}
   ${(isCli?`<details class="cfgMore both" ${advanced?'open':''}><summary>本机程序位置 · 自动定位</summary>${label('本机程序位置',field('path',p.codexPath,'codex.exe 或 codex.cmd'),'both')}</details>`:
      label('接口地址',field('base',p.baseUrl,'https://…/v1'))+label('访问密钥',keyField))+label('模型名称',modelField,'both')}
   ${aiOpenAI(p.protocol)?label('图像模型 ID · 可选（留空不生图，调用可能单独计费）',field('imageModel',p.imageModel??'','需支持 /images/generations 返回 PNG · b64_json'),'both'):''}
   ${isCli?effort+label('空闲超时 · 秒（1–3600）',field('timeout',p.timeoutSeconds,'120','number'))+
      '<small class="both">有新进展自动续时；每轮最多等待空闲时长的 4 倍，最长 1 小时。可随时停止。</small>':`<div class="cfgRange both">
    ${aiReasoning(p.protocol)?effort:claude?label('思考预算',field('budget',p.thinkingBudget,'关闭','number')):''}
    ${label('超时 · 秒',field('timeout',p.timeoutSeconds,'120','number'))}
    ${label('温度',field('temp',p.temperature,'默认','number'))}
    ${label('最大输出',field('tokens',p.maxTokens,'默认','number'))}
   </div>`}
   <div class="cfgFlags both">
    ${isCli||p.protocol==='openai-responses'?fast:''}
    ${isCli||gemini?'':check('stream','流式输出',p.stream)}
    ${!isCli&&aiReasoning(p.protocol)?check('strict','结构化输出',p.strictJson):''}
    <small>${isCli?(advanced?'未登录时在终端执行 codex login':'请先在本机登录助手'):gemini?'原生生成 · 结构化输出':claude?'思考预算须小于最大输出':'自动兼容结构化内容和纯文本'}</small>
   </div>
   ${isCli?'':`<details class="cfgMore both"><summary>代理与自定义请求头 ${p.hasExtraHeaders?'· 已加密保存':''}</summary>
      <div class="cfgGrid">${label('代理地址',field('proxy',p.proxyUrl,'留空跟随系统 · http://127.0.0.1:7890'))}
      ${label('附加请求头 · 每行一个“名称: 值”',`<div class="secret row"><textarea id="cfg-headers" rows="2" autocomplete="off" spellcheck="false" placeholder="${p.hasExtraHeaders?'已保存 · 留空保留':'X-Title: Workshop'}"></textarea>${button('clearHeaders','清除')}</div>`)}</div>
    </details>`}
   </div>`;
  if(aiReasoning(p.protocol)){
   $('#cfg-effort').onchange=()=>$('#cfg-slow').hidden=!aiSlowEffort(val('effort'));
   $('#cfg-effort').onchange()
  }
  $('#cfg-protocol').onchange=e=>{
   const proto=e.target.value,local=config.profiles.find(pr=>pr.id==='local');
   edit({...item,protocol:proto,name:val('name'),model:proto==='codex-cli'?'':val('model'),baseUrl:$('#cfg-base')?val('base'):'',codexPath:local.codexPath,
    imageModel:aiOpenAI(p.protocol)&&aiOpenAI(proto)?val('imageModel'):'',
    stream:true,strictJson:true,fastMode:false,reasoningEffort:proto==='codex-cli'?'low':'none',timeoutSeconds:proto==='codex-cli'||isCli?120:num('timeout')??120});
   if(item.hasApiKey||item.hasExtraHeaders)notice('更换协议后请重新填写或清除凭据。')
  };
  $('#cfg-models').onchange=e=>{if(e.target.value){$('#cfg-model').value=e.target.value;notice('已选择模型，请测试连接后保存。')}};
  if(!isCli){
   $('#cfg-key').oninput=()=>clearKey=false;
   $('#cfg-headers').oninput=()=>clearHeaders=false
  }
 }
 function readProfile(){
  const protocol=val('protocol');
  const data={id:item.id,name:!advanced&&item.id==='local'&&item.name==='本机 Codex CLI'&&val('name')==='本机助手'?item.name:val('name'),protocol,model:val('model'),reasoningEffort:aiReasoning(protocol)?val('effort'):'none',fastMode:!!$('#cfg-fastMode')?.checked};
  return protocol==='codex-cli'?{...data,codexPath:val('path'),timeoutSeconds:num('timeout')??120}:{...data,baseUrl:val('base'),apiKey:val('key'),clearApiKey:clearKey,
   imageModel:aiOpenAI(protocol)?val('imageModel'):'',
   proxyUrl:val('proxy'),extraHeaders:val('headers'),clearExtraHeaders:clearHeaders,stream:!!$('#cfg-stream')?.checked,strictJson:!!$('#cfg-strict')?.checked,
   temperature:num('temp'),maxTokens:num('tokens'),timeoutSeconds:num('timeout')??120,thinkingBudget:protocol==='anthropic'?num('budget'):null}
 }
 async function save(){
  const globals={autoBuild:on('autoBuild'),autoDeploy:on('autoDeploy'),autoFixRounds:num('rounds'),preferGpt:on('preferGpt')};
  const submit=$('[data-ai=saveSettings]');submit.disabled=true;
  try{return await call('saveProfile',{profile:readProfile(),globals})}
  catch(e){notice(e.message,'error');submit.disabled=false;throw e}
 }
 function close(){version++;root.hidden=true;root.replaceChildren();item=null}
 async function press(b){
  const [key,a]=b.dataset.provider.split(':');
  switch(key){
   case 'edit':return edit(config.profiles.find(p=>p.id===a));
   case 'new':return presets();
   case 'resetModel':
    version++;$('#cfg-model').value='';$('#cfg-models').value='';$('#cfg-effort').value='none';
    $('#cfg-effort').dispatchEvent(new Event('change'));$('#cfg-fastMode').checked=false;
    notice('已恢复 CLI 默认模型和档位，关闭加速。点「保存并启用」后生效。');return;
   case 'preset':return preset(a);
   case 'copy':return edit({...item,id:'',name:item.name+' 副本',hasApiKey:false,apiKeyMask:'',hasExtraHeaders:false});
   case 'delete':{
    if(!confirm('删除方案「'+item.name+'」？'))return;
    const data=await call('removeProfile',{id:item.id});saved(data);open(data);return
   }
   case 'clearKey':case 'clearHeaders':{
    const isKey=key==='clearKey',el=$(isKey?'#cfg-key':'#cfg-headers');
    if(isKey)clearKey=true;else clearHeaders=true;
    el.value='';el.placeholder='保存时清除';notice('保存后生效');return
   }
  }
  if(key==='testReply'&&!confirm('向当前填写的方案发送一条固定的 OK 测试，不传工程、不生图。可能消耗额度，继续吗？'))return;
  const seq=++version;b.disabled=true;
  notice(key==='models'?'正在拉取模型…':key==='testReply'?'正在实测文字回复…':'正在检查登录与模型目录…');
  try{
   const response=await call(key,{profile:readProfile()});
   if(seq!==version)return;
   if(key==='models'){
    const list=$('#cfg-models');
    list.innerHTML=option('','选择模型',true)+response.map(id=>option(id,id,false)).join('');
    list.hidden=!response.length;
    if(response.includes(val('model')))list.value=val('model');
    notice(response.length?'已拉取 '+response.length+' 个模型，请选择后保存':'服务未列出模型，可直接填写模型名称',response.length?'ok':'')
   }else notice(response.label+' · '+response.latencyMs+' ms · '+response.detail,response.ok?'ok':'error')
  }catch(e){if(version===seq)notice(e.message,'error')}
  finally{b.disabled=false}
 }
 root.addEventListener('click',e=>{const b=e.target.closest('[data-provider]');if(b)press(b).catch(report)});
 return {open,save,close}
}
