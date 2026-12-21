'use strict';
const $ = s=>document.querySelector(s), main=$('#main'), modal=$('#popup');
const H=x=>String(x??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const icons={
 overview:'M4 4h16v16H4zM4 9h16m-11 0v11m6-11v11M9 2v4m6-4v4',
 potion:'M9 3h6M10 3v5l-5 8a3 3 0 0 0 3 5h8a3 3 0 0 0 3-5l-5-8V3M8 12c3-2 5 3 8 0m-5 4h.1m3 2h.1',
 character:'M3 21c0-6 3-8 6-8m6 0c3 0 6 2 6 8M6 10l6-8 6 8M4 10h16M8 10a4 4 0 0 0 8 0M9 16l3 3 3-3',
 chevronUp:'m6 15 6-6 6 6',chevronDown:'m6 9 6 6 6-6',expand:'M4 10V4h6m4 0h6v6m0 4v6h-6m-4 0H4v-6',shrink:'M4 10h6V4m4 0v6h6m0 4h-6v6m-4 0v-6H4',
 clock:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 7v5l4 2',send:'M12 20V4m-7 7 7-7 7 7',
 spark:'M10 3c1 6 3 8 9 9-6 1-8 3-9 9-1-6-3-8-9-9 6-1 8-3 9-9zm9-2v6m-3-3h6m-2 12v6m-3-3h6',
 settings:'M4 6h7m5 0h4M4 18h3m5 0h8M4 12h2m5 0h9M11 4v4h5V4zm-5 6v4h5v-4zm1 6v4h5v-4z',
 card:'M4 4l13-2 3 18-13 2zM8 12l3-5 5 4-3 5z',relic:'M3 8l5-5h8l5 5-9 13zM3 8h18M8 8l4 13 4-13-4-5z',
 event:'M5 4a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v3h-4M5 4v14a3 3 0 0 0 3 3h8a2 2 0 0 0 2-2V4a2 2 0 0 1 2-2M8 21a3 3 0 0 0 3-3H3M9 8h5M9 12h4',
 monster:'M5 9 3 3l6 3h6l6-3-2 6 2 4-4 6-5 3-5-3-4-6zM7 11l3 2m7-2-3 2m-4 4h4',
 encounter:'M3 2l4 1 13 14-3 3L3 6zM14 20l6-6m-1 5 3 3M9 14l-5 5m0-4 5 5m5-11 7-7-1 5-4 4M2 22l4-4',
 library:'M2 4h6l4 2v15l-4-2H2zM22 4h-6l-4 2v15l4-2h6z',build:'M14 2 4 14h7l-1 8 10-13h-7z',
 plus:'M12 4v16M4 12h16',save:'M4 3h13l4 4v14H3V3h3m1 0v7h9V3M7 21v-7h10v7',
 deploy:'M3 14v6h18v-6M12 16V3m-5 5 5-5 5 5',folder:'M3 6V4h6l3 3h9v13H3V6m0 4h18',
 play:'M6 3v18l15-9z',refresh:'M20 10a8 8 0 1 0-1 7M20 4v6h-6',copy:'M8 8h12v13H8zM16 8V3H3v13h5',del:'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7',
 search:'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0M15 15l6 6',code:'M7 6l-6 6 6 6m10-12 6 6-6 6M14 3l-4 18',
 image:'M3 4h18v16H3zM3 17l6-6 5 5 3-3 4 4M16 8h1v1h-1z',close:'M5 5l14 14M19 5 5 19'
};
const icon=k=>icons[k]?`<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="${icons[k]}"/></svg>`:'';
const btn=(act,text,k='',cls='',tip='')=>`<button type="button" class="${cls}" data-act="${H(act)}" title="${H(tip||text)}">${icon(k)}${H(text)}</button>`;
const option=(v,label,on)=>`<option value="${H(v)}" ${on?'selected':''}>${H(label)}</option>`;
const block=(title,body,extra='')=>`<section class="pane"><h2>${title}<div class="row right compact">${extra}</div></h2>${body}</section>`;
const fields=(s,cls='')=>`<div class="fields ${cls}">${s}</div>`;
const labels={overview:'五栏总览',potion:'药水',character:'角色',settings:'模组设置',card:'卡牌',relic:'遗物',event:'事件',monster:'怪物',encounter:'遭遇战',library:'原版资料库',build:'构建与日志',power:'能力',act:'章节',enum:'枚举',class:'其他类',cardPool:'卡池',relicPool:'遗物池',potionPool:'药水池',path:'PCK 路径',loc:'双语文本'};
const words={CombatOnly:'战斗中',AnyTime:'随时使用',Fool:'愚者',Attack:'攻击',Skill:'技能',Power:'能力',Status:'状态',Curse:'诅咒',Quest:'任务',Self:'自身',AnyEnemy:'单个敌人',AllEnemies:'全体敌人',RandomEnemy:'随机敌人',AnyAlly:'任意盟友',AnyPlayer:'任意玩家',AllAllies:'全体盟友',Basic:'基础',Common:'普通',Uncommon:'罕见',Rare:'稀有',Ancient:'先古',Event:'事件',Token:'衍生',None:'无',Shop:'商店',Starter:'初始',Exhaust:'消耗',Ethereal:'虚无',Innate:'固有',Unplayable:'不能打出',Retain:'保留',Sly:'狡猾',Eternal:'永恒',BeforeCombatStart:'战斗开始前',AfterCombatEnd:'战斗结束后',AfterRoomEntered:'进入房间后',AfterDamageReceived:'受到伤害',AfterObtained:'获得时',AfterCardPlayed:'打出卡牌后',AfterPlayerTurnStart:'自己的回合开始后',Monster:'普通',Elite:'精英',Boss:'首领',cycle:'顺序循环',random:'加权随机',opener:'首招固定 → 加权随机',self:'自己',enemy:'所选目标',all:'全体敌人',Ironclad:'铁甲战士',Colorless:'无色',Silent:'静默猎手',Defect:'故障机器人',Necrobinder:'亡灵契约师',Regent:'储君',Shared:'通用'};
const ops={damage:'伤害',aoe:'群体伤害',block:'格挡',draw:'抽牌',energy:'能量',power:'施加能力',heal:'回复生命',loseHp:'失去生命',spawn:'衍生手牌',maxHp:'增加生命上限',loseMaxHp:'降低生命上限',gold:'获得金币',loseGold:'失去金币',card:'获得指定卡牌',randomCard:'获得随机卡牌',relic:'获得指定遗物',randomRelic:'获得随机遗物',upgrade:'升级卡牌',remove:'移除卡牌',fight:'进入遭遇战',code:'自定义 C#'};
const pillars=['card','relic','event','potion','character'],extras=['monster','encounter'],kinds=[...pillars,...extras];
let db,p,ids,template,page='card',at=0,dirty=false,busy=false,buildLog='',buildResult=null,up=false,lang='zh',fileKey='',sourceData={},previewTimer,rev=0,infoTimer,focusText='',picks=[],activeProject='',sim,libKind='card',libQuery='',libCount=0,libSeq=0,libRows=[],libCurrent=null;
const current=()=>p.items[at], group=k=>db.models.filter(m=>m.kind===k), names=k=>group(k).map(m=>m.name), enums=k=>group('enum').find(m=>m.name===k).values.filter(s=>s!=='None');
const read=path=>path.split('.').reduce((o,k)=>o[k],p);
function set(path,v){const parts=path.split('.'), key=parts.pop();(parts.length?read(parts.join('.')):p)[key]=v;dirty=true;status()}
const path=k=>`items.${at}.${k}`;
function labelFor(n){let stem=n.replace(/(Card|Relic|Potion)Pool$/,'');return words[n]||words[stem]||n}
function input(key,title,type='',cls='',hint=''){
 const val=read(key), common=`data-bind="${key}" placeholder="${H(hint)}"`;
 let html=type==='area'?`<textarea rows="3" ${common}>${H(val)}</textarea>`:type==='check'?`<input type="checkbox" ${common} ${val?'checked':''}>`:`<input type="${type==='num'||type==='dec'?'number':'text'}" ${type==='dec'?'step="any"':''} ${common} value="${H(val)}">`;
 return `<label class="${cls} ${type==='check'?'check':''}"><span>${H(title)}</span>${html}</label>`
}
function select(key,title,options,cls=''){
 const val=read(key);return `<label class="${cls}"><span>${H(title)}</span><select data-bind="${key}">${options.map(v=>Array.isArray(v)?option(v[0],v[1],val==v[0]):option(v,labelFor(v),val===v)).join('')}</select></label>`
}
const fi=(key,...args)=>input(path(key),...args),sel=(key,...args)=>select(path(key),...args);
const swappablePng=new WeakMap();
const picker=(key,title,kind,cls='')=>!advanced?zhPicker(key,title,kind,cls):`<label class="${cls}"><span>${H(title)}</span><div class="row compact"><input ${kind==='power'||kind==='card'?`data-bind="${key}" placeholder="名称或 @ID，缺失自动补全"`:'readonly placeholder="请选择"'} value="${H(read(key))}" title="${H(read(key))}">${btn('pick:'+key+':'+kind,'选择','search','thin')}${read(key)&&!['art','monster'].includes(kind)?btn('clear:'+key,'','close','thin ghost','清除'):''}</div></label>`;
const chips=(key,values)=>`<div class="row wrap compact">${values.map(n=>btn('chip:'+key+':'+n,group('act').find(a=>a.name===n)?.zh||labelFor(n),'','chip '+(read(key).includes(n)?'on':''),advanced?n:'')).join('')}</div>`;
function say(s,error=false){clearTimeout(infoTimer);let t=$('#toast');t.textContent=s;t.className='visible'+(error?' error':'');infoTimer=setTimeout(()=>t.className='',error?6100:2900)}
async function api(route,data={}){
 const r=await fetch('/api/'+route,{method:'POST',headers:{'Content-Type':'application/json','X-Studio':'1'},body:JSON.stringify(data)});
 const result=await r.json();if(!r.ok)throw Error(result.error||result);return result
}
const post=route=>api(route,{project:p});
// Clean previews read the latest revision; unsaved previews use the visible project.
const previewInput=()=>!dirty&&activeProject===p.id&&live.revision?{id:p.id,revision:live.revision}:{project:p};
// Projects are JSON trees. Copy only their structure for an in-flight save, sharing
// immutable strings (large PNGs/voice clips) rather than encoding the project twice.
function captureData(value){
 if(!value||typeof value!=='object')return value;
 if(Array.isArray(value))return value.map(captureData);
 const copy={...value};
 for(const key of Object.keys(value))copy[key]=captureData(value[key]);
 return copy
}
function sameData(a,b){
 if(a===b)return true;
 if(!a||!b||typeof a!=='object'||typeof b!=='object'||Array.isArray(a)!==Array.isArray(b))return false;
 const keys=Object.keys(a);
 return keys.length===Object.keys(b).length&&keys.every(key=>Object.hasOwn(b,key)&&sameData(a[key],b[key]))
}
function report(e){say(e.message||e,true);$('#status').textContent='操作失败 · '+(e.message||e)}
window.addEventListener('unhandledrejection',e=>report(e.reason));
window.addEventListener('error',e=>report(e.error||e.message));
function status(){
 $('#status').textContent=`${dirty?'● 有未保存的更改':'就绪'}   /   ${advanced?p.id:p.name}   /   ${p.items.length} 项成果`;
 live.paint();
 $('#stats').textContent=`${db.paths.toLocaleString()} 项资源    ·    ${db.counts.card} 张卡牌    ·    ${db.counts.power} 个能力`
}
function shell(){
 $('#top').innerHTML=`<select id="projects" title="切换工程">${[...new Set([activeProject||p.id,...ids])].map(id=>option(id,!advanced&&id===p.id?p.name:id,activeProject===id)).join('')}</select>
 ${btn('new','新建','plus','ghost')}${btn('save','保存','save','', '保存 · Ctrl+S')}<div class="grow"></div>
 <button id="developerToggle" data-act="advanced" class="thin ghost" aria-pressed="${advanced}"><i></i>高级源码</button>
 <button id="aiToggle" aria-controls="assistant" title="展开或收起 AI 助手 · Ctrl+K 聚焦">✦ AI 助手</button>
 ${btn('refresh','','refresh','ghost','刷新原版索引')}${btn('dist','','folder','ghost','打开导出目录')}
 <div class="sep"></div>${btn('build',busy?'构建中':'一键构建','build','outline','仅编译打包 · Ctrl+B')}${btn('quickReplace','⚡ 极速编译替换','','primary','保存、编译并替换整个工程，不启动游戏')}${btn('game','启动游戏','play','ghost','通过 Steam 启动游戏')}`;
 $('[data-act="build"]').disabled=busy;
 $('#nav').innerHTML=workbench.navigation();
 status();queueMicrotask(()=>window.workshopAI?.sync())
}
let inspectMode='live';
function showInspector(mode){
 inspectMode=mode;
 $('.preview').dataset.view=mode;
 document.querySelectorAll('.inspectTabs button').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.act==='inspect:'+mode)));
 if(mode==='code')revealSource()
}
function revealSource(){
 const box=$('#source');
 if(box?.clientHeight && box.dataset.start){
  box.scrollTop=Number(box.dataset.start)*parseFloat(getComputedStyle(box).lineHeight);
  delete box.dataset.start
 }
}
function go(k,index=-1){resetFocus(k);relationsOpen=false;relationFilter='全部';inspectMode='live';page=k;at=index>=0?index:p.items.findIndex(i=>i.kind===page);fileKey='';up=false;focusText='';resetSim();render()}
function render(scroll=false){
 marquee.sync(chosen());
 const y=scroll?$('#edit')?.scrollTop:0;
 const folds=scroll?[...document.querySelectorAll('[data-fold][open]')].map(e=>e.dataset.fold):[];
 document.body.dataset.mode=advanced?'developer':'simple';document.body.dataset.page=page;
 graph=linkGraph();shell();
 if(page==='home'){workbench.home();return}
 if(page==='ancients'){ancientHall.render(scroll);return}
 if(['cardShelf','eventShelf','relicShelf'].includes(page)){workGallery.render(page.slice(0,-5));return}
 if(page==='overview'){relationsOpen?focusMap():overview();return}
 if(page==='library'){library();return}
 if(page==='build'){logs();return}
 const settings=page==='settings',i=current();
 let actions=settings?btn('import','导入工程','folder')+btn('export','导出工程','deploy')+btn('restore','载入示例')+btn('drop','删除工程','del','ghost del'):
  btn('go:overview','总览','overview','thin ghost')+(['card','event','relic'].includes(page)?btn('go:'+page+'Shelf','图鉴','library','thin ghost'):'')+btn('library:'+page,'从原版克隆','copy','outline thin')+btn('add','新建'+labels[page],'plus','thin');
 const heading=`<div class="heading row between"><div class="row"><h1>${labels[page]}${settings?'':'制作器'}</h1><span class="sub low" title="${H(p.name)}">${H(p.name)}</span></div><div class="row">${actions}</div></div>`;
 if(!settings&&!i){main.innerHTML=heading+`<div class="empty"><h2>还没有${labels[page]}</h2>新建一项，或从原版资料库选择原型。</div>`;return}
 const tabs=settings?'':`<div class="editTabs row">${columnBox(page)}<div class="tabs grow">${p.items.map((x,n)=>x.kind===page?entryTab(x,n):'' ).join('')}</div>
  <div class="row compact">${btn('copy','复制','copy','thin ghost')}${btn('delete','删除','del','thin ghost del')}</div></div>`;
 const modes=settings?'':`<div id="viewBar" class="row boxhead">
  ${advanced?`<div class="inspectTabs row" role="group" aria-label="切换预览">${btn('inspect:live','实时预览','','thin ghost')}${btn('inspect:code','源码预览','code','thin ghost')}</div>`:'<h2 class="resultHeading">'+icon(page)+(page==='event'?'实战预演':page==='character'&&partAt===1?'动作舞台':'成果预览')+'</h2>'}
  <div class="row compact right" id="switch"></div>
 </div><div class="stage" id="stage"></div>`;
 main.innerHTML=`<div class="editorSplit split">
  <div class="editStack stack">${heading}${tabs}${!settings&&!advanced?sectionBar():''}<div id="edit" class="scroll">${settings?(advanced?settingsForm():plainSettings()+frameworkForm()):advanced?editor(i):focusForm(i)}</div></div>
  ${!advanced&&settings?'':`<div class="preview box" data-view="${settings?'code':inspectMode}">${modes}
   ${advanced?`<div class="source"><div class="boxhead row">${icon('code')}<h3>${settings?'源码预览':'源文件'}</h3>
     <select id="files" aria-label="选择源码文件"></select>${btn('wide','','search','thin ghost','放大阅读')}</div>
    <pre id="source" tabindex="0">正在生成…</pre></div>`:''}
  </div>`}</div>`;
 if(!settings){showInspector(inspectMode);mountThumbs();reflectBatch()}
 document.querySelectorAll('[data-fold]').forEach(el=>{if(folds.includes(el.dataset.fold))el.open=true});
 $('#edit').scrollTop=y||0;
 $('.tabs .on')?.scrollIntoView({block:'nearest',inline:'nearest'});
 preview();
 if(!settings)autoFit.editor(i)
}
function settingsForm(){
 return block('基础信息',fields(input('id','Mod ID')+input('name','名称')+input('author','作者')+input('version','版本')+input('description','描述','area','wide')+input('minGameVersion','最低游戏版本')+input('affectsGameplay','影响游戏玩法','check')+input('dependencies','依赖项 · 逗号分隔','','wide','示例：Core@1.2.0, OtherMod'))+'<p class="hint mt">更换 ID 后另存。旧版本保存在 projects/backups。</p>')+
 frameworkForm()+powerList()+block('工程清单',kinds.map(k=>`<div class="row between result">${icon(k)}${labels[k]} <small class="grow">${p.items.filter(i=>i.kind===k).length} 个</small>${btn('go:'+k,'编辑 →','','thin ghost')}</div>`).join(''))
}
const frameworkFile=name=>'Framework.'+name+'.cs';
function activeFramework(){return $('#frameworkSelect')?.value||''}
function focusFramework(name){
 if(name&&!Object.hasOwn(p.framework,name))return say('工程中已没有这份框架文件',true);
 if(page!=='settings')go('settings');
 fileKey=name?frameworkFile(name):'';
 if(!advanced)switchView();else render(true);
 $('#frameworkPane').closest('.pane').scrollIntoView({block:'start'});
 $('#frameworkCode')?.focus({preventScroll:true})
}
function frameworkForm(){
 const names=Object.keys(p.framework);
 if(!advanced)return block('共用框架',`<p class="hint">已有 ${names.length} 个文件。把卡牌、遗物和事件共用的逻辑放在这里，随模组一起构建。</p>`,btn('manageFramework','管理框架','code','thin outline','开启高级源码并管理框架'));
 const name=names.find(n=>frameworkFile(n)===fileKey)||names[0];
 if(name&&!fileKey)fileKey=frameworkFile(name);
 const editor=name?`<div class="row">
   <select id="frameworkSelect" aria-label="当前框架文件" class="grow mono">${names.map(n=>option(n,frameworkFile(n),n===name)).join('')}</select>
   ${btn('removeFramework','移除','del','thin ghost del')}</div>
   <textarea id="frameworkCode" aria-label="编辑框架源码" class="mono mt" rows="13" maxlength="131072" wrap="off" spellcheck="false">
${H(p.framework[name])}</textarea>`:'';
 return block(`框架源码 <small>C# · ${names.length} / 32</small>`,`<div id="frameworkPane">${editor}
  <p class="hint mt">每份文件都是完整的 C# 源码，可在 <code class="mint">Mod_${H(p.id)}</code> 下编写共用类或 Harmony 补丁。随工程保存和编译，请在部署前检查代码。</p></div>`,
  btn('newFramework','新建文件','plus','thin outline'))
}
const combat=['damage','aoe','block','draw','energy','power','heal','loseHp','spawn','code'],social=['heal','loseHp','gold','loseGold','maxHp','loseMaxHp'],eventOps=[...social,'card','randomCard','relic','randomRelic','upgrade','remove','fight','code'];
Object.assign(words,{Custom:'特殊触发',Osty:'灾厄之骨',TargetedNoCreature:'非生物目标',Fallback:'备用',Mock:'测试',Deprecated:'已停用',Deprived:'剥夺'});
const hookList=['Custom','BeforeCombatStart','AfterObtained','AfterPlayerTurnStart','AfterCardPlayed','AfterDamageReceived','AfterCombatEnd','AfterRoomEntered'];
const validVar=name=>/^[_\p{L}][_\p{L}\p{Nd}]*$/u.test(name);
const varNumber=(v,plus)=>Number((v.amount+(plus?v.up:0)).toPrecision(15));
function vars(i){
 const counts=new Map();
 return i.effects.map(e=>{
  if(e.op==='code')return '';
  if(e.var)return e.var;
  const v=({damage:'Damage',aoe:'Damage',block:'Block',draw:'Cards',energy:'Energy',power:e.ref.replace(/^@/,''),heal:'Heal',loseHp:'HpLoss',spawn:'Spawn'})[e.op]||'Amount';
  const n=(counts.get(v)||0)+1;counts.set(v,n);
  return v+(n>1?n:'')
 })
}
function insertChips(i){
 return [...new Set([...vars(i),...i.vars.map(v=>v.name)])].filter(validVar)
  .map(v=>btn('insert:'+v,'{'+v+':diff()}','','thin chip','插入到上次选中的中英文描述')).join('')
}
function varOutput(v){
 return validVar(v.name)?btn('insert:'+v.name,'{'+v.name+'}','','thin chip varInsert','插入 '+v.name+':diff() 到描述')+
  `<small>${varNumber(v,false)}${page==='card'?' → <b>'+varNumber(v,true)+'</b>':''}</small>`:'<small class="red">请填有效变量名</small>'
}
function varEditor(i){
 const card=page==='card';
 const rows=i.vars.map((v,n)=>{
  const key=path('vars.'+n);
  return `<div class="varRow ${card?'':'relicVar'}">
   ${input(key+'.name','变量名','','','Bonus')+input(key+'.amount','基础值','dec')+(card?input(key+'.up','升级增量','dec'):'')}
   <div class="varOut">${varOutput(v)}</div>${btn('removeVar:'+n,'','del','thin ghost del','删除变量')}</div>`
 }).join('');
 return block('自定义变量 <small>DynamicVar</small>',rows||'<div class="hint">例如 Bonus：基础 3，升级 +2。点击变量标签插入描述，或绑定到积木数值。</div>',btn('addVar','添加变量','plus','thin outline'))
}
function varChoices(i,selected){
 const list=[...new Set(i.vars.map(v=>v.name).filter(validVar))];
 if(selected&&!list.includes(selected))list.push(selected);
 return option('','直接填数值',!selected)+list.map(name=>option(name,advanced?name:varLabel(i,name),name===selected)).join('')
}
function retargetText(i,oldName,newName){
 if(!oldName||oldName===newName||vars(i).includes(oldName)||i.vars.some(v=>v.name===oldName))return;
 if(i.kind==='event'){
  replacePageTokens(i,oldName,'{'+newName+'}','{'+newName+':diff()}');
  return
 }
 for(const field of ['desc','descEn']){
  i[field]=i[field].replaceAll('{'+oldName+':diff()}','{'+newName+':diff()}').replaceAll('{'+oldName+'}','{'+newName+'}');
  if(advanced)document.querySelector('[data-bind="'+path(field)+'"]').value=i[field]
 }
}
function refreshVars(i){
 if($('#varChips'))$('#varChips').innerHTML=insertChips(i);
 document.querySelectorAll('.varOut').forEach((el,n)=>el.innerHTML=varOutput(i.vars[n]));
 document.querySelectorAll('[data-var-source]').forEach(el=>el.innerHTML=varChoices(i,read(el.dataset.bind)))
}
function powerList(){
 if(!p.powers.length)return '';
 return block('工程能力 <small>PowerModel</small>',p.powers.map((v,n)=>{
  const key='powers.'+n+'.';
  return `<details class="powerEdit" id="power-${H(v.id)}">
   <summary>${H(v.zh)} <small>@${H(v.id)}</small> <span>${v.type==='Buff'?'增益':'减益'}</span></summary>
   ${fields(input(key+'zh','中文名')+input(key+'en','英文名')+
    input(key+'desc','中文描述','area')+input(key+'descEn','英文描述','area')+
    select(key+'type','类型',[['Buff','增益'],['Debuff','减益']])+select(key+'stackType','叠加',[['Counter','计数'],['Single','单层']])+
    input(key+'instanced','每份独立结算','check')+input(key+'members','字段与钩子 · C#','area','wide mono'))}
   </details>`
 }).join(''))
}
function logicPanel(entry,key,scope=''){
 if(!advanced)return conditionSummary(entry,scope);
 const base=key+'.',card=page==='card',event=page==='event';
 if(event&&entry===current())return `<details class="pane logic" ${entry.preConditionExpr||entry.preCode||entry.postCode?'open':''}>
  <summary>事件开场与离场 <small>高级逻辑</small></summary>
  <div class="logicGrid">
  ${fi('preConditionSummary','出现前置说明')+fi('preConditionExpr','额外出现表达式 · runState、player','','mono')}
  ${fi('preCode','开场时 · BeforeEventStarted','area','mono')+fi('afterStartCode','本机开始后 · AfterEventStarted','area','mono')}
  ${fi('postConditionSummary','离场说明')+fi('postCode','结束或离场 · OnEventFinished（同步）','area','mono')}
  <small>以上三个阶段不共享局部变量。选项自己的前后置逻辑在对应分支中调整。</small>
  </div></details>`;
 const modes=[['none','无条件'],...(card?[['glow','满足时金光提示']]:[]),
  ['require',card?'必须满足才可打出':page==='potion'?'必须满足才可饮用':event?'必须满足才可选择':'必须满足才触发'],
  ['branch',event?'选择前判定':'执行前判断']];
 const active=entry.preConditionMode&&entry.preConditionMode!=='none'||entry.preConditionExpr||entry.preCode||entry.postCode||entry.preConditionSummary||entry.postConditionSummary;
 const hint=card?'例：PileType.Hand.GetPile(Owner).Cards.Count <= 3':event?'例：Owner!.Gold >= 10':page==='monster'?'例：Creature.Block == 0':'例：Owner.Creature.Block == 0';
 const field=(id,title,type='',cls='',tip='')=>input(base+id,title,type,cls,tip);
 return `<details class="pane logic" ${active?'open':''}>
  <summary>${icon('spark')}${scope}前后置条件与逻辑 <small>${active?'已配置':'按需添加'} · C#</small></summary>
  <div class="logicGrid">
   <div class="logicHead">${select(base+'preConditionMode','前置模式',modes)}${field('preConditionSummary','前置说明','','','何时触发？')}</div>
   ${field('preConditionExpr','条件表达式 · 真或假','','mono',hint)}
   ${field('preCode','触发前 · 主效果之前','area','mono','记录状态或调整变量')}
   ${field('postConditionSummary','后置说明','','','主效果结算后发生什么？')}
   ${field('postCode','触发后 · 主效果之后','area','mono','可读取前置局部变量、lastDamage 与 lastAttack')}
   <small>${card?'金光与准入在选定目标前检查。':event?'不满足条件时锁定选项。':'分支条件不成立时跳过执行。'}后置可读前置局部变量、lastDamage 与 lastAttack。</small>
  </div></details>`
}
function editor(i){
 let card=page==='card',relic=page==='relic',potion=page==='potion';
 let common=fields(fi('zh','中文名称')+fi('en','英文名称')+(relic&&/^Ancient[123]_/.test(i.id)?'<label><span>存档 ID · 改显示名不影响机制</span><input readonly value="'+H(i.id)+'"></label>':fi('id','模型 ID'))+(card||relic||potion?sel('pool',labels[page]+'池',poolChoices(page)):''));
 if(i.source)common+=`<p class="hint mt">${H(i.notes)}</p>${btn('original','查看原型 '+i.source.split('.').pop(),'code','ghost thin')}`;
 if(card) common+=`<div class="mt">${fields(sel('type','卡牌类型',enums('CardType'))+sel('rarity','稀有度',enums('CardRarity'))+sel('target','目标',enums('TargetType')),'three')}</div><div class="mt">${fields(fi('cost','基础费用','num')+fi('costUp','升级费用增量','num'))}</div>
 <div class="hint mt mb">关键词</div>${chips(path('keywords'),enums('CardKeyword'))}`;
 if(relic) common+=`<div class="mt">${fields(sel('rarity','稀有度',enums('RelicRarity'))+sel('hook','触发时机',hookList)+fi('counter','显示触发次数','check'))}</div>`;
 if(page==='encounter')common+='<div class="hint mt mb">出现章节 · 可多选</div>'+chips(path('acts'),names('act').filter(a=>a!=='DeprecatedAct'));
 if(page==='monster')common+=`<div class="mt">${fields(fi('hpMin','最低生命','num')+fi('hpMax','最高生命','num')+sel('pattern','行动模式',['cycle','random','opener']),'three')}</div>`;
 if(potion)common+=`<div class="mt">${fields(sel('rarity','稀有度',enums('PotionRarity'))+sel('usage','使用时机',['CombatOnly','AnyTime'])+sel('target','效果目标',['AnyPlayer','Self','AnyEnemy','AllEnemies','AnyAlly']),'three')}</div>`;
 let html=block('基础属性',common);
 if(page==='character')html+=characterForm(i);
 if(card||relic||potion){
  html+=varEditor(i)+block('双语文案',fields(fi('desc','中文描述','area')+fi('descEn','英文描述','area')+(relic?fi('flavor','风味文本','area')+fi('flavorEn','英文风味文本','area'):''))+
  `<div class="row wrap mt compact"><small>插入变量</small><div id="varChips" class="row wrap compact">${insertChips(i)}</div></div>`);
  html+=block('效果积木',effects(path('effects'),card||potion?combat:['BeforeCombatStart','AfterPlayerTurnStart','AfterCardPlayed','AfterDamageReceived'].includes(i.hook)?[...combat,'gold','loseGold']:[...social,'code']))
 }
 if(card||relic){
  const cp=i.customPower;
  const panel=cp?fields(fi('customPower.zh','能力名')+fi('customPower.en','英文名')+
   fi('customPower.desc','能力说明','area')+fi('customPower.descEn','英文说明','area')+
   sel('customPower.type','类型',[['Buff','增益'],['Debuff','减益']])+sel('customPower.stackType','叠加',[['Counter','计数'],['Single','单层']])+
   fi('customPower.autoApply','自动施加给自己','check')+fi('customPower.instanced','每份独立结算','check')+
   fi('customPower.amount','施加层数','num')+(card?fi('customPower.amountUp','升级层数增量','num'):'')+
   fi('customPower.members','能力钩子与字段 · C#','area','wide mono'))+btn('detachPower','移除附属能力','minus','thin ghost mt'):
   '<p class="hint mb">为持续触发的效果生成独立 PowerModel，自动写入双语能力表。</p>'+btn('attachPower','添加附属能力','plus','thin');
  html+=`<details class="pane codeSlots"><summary>${icon('spark')} 附属能力${cp?' · '+H(cp.zh):''}</summary>${panel}</details>`
 }
 if(['card','relic','potion','event','monster'].includes(page)&&!(relic&&i.hook==='Custom'))html+=logicPanel(i,'items.'+at);
 if(page==='event')html+=eventFlow(i);
 if(page==='monster')html+=moves(i);
 if(page==='encounter')html+=block('遭遇编队',sel('room','房间类型',['Monster','Elite','Boss'])+i.team.map((x,j)=>`<div class="row mt">${picker(path('team.'+j),'位置 '+(j+1),'monster','grow')}${controls(path('team'),j)}</div>`).join('')+(i.team.length<4?btn('member','添加成员','plus','thin mt'):'')+'<p class="hint mt">选择本地或原版怪物。编队按从左到右的顺序生成，最多 4 名。</p>');
 else html+='<div id="artwork">'+block(page==='monster'?'场景与贴图叠加':relic?'遗物图标':card?'卡面插画':potion?'药水图标':page==='character'?'选人立绘与头像':'事件插画',`<div class="dropPng row" data-drop="png">${icon('image')}<div class="grow"><b>拖入 PNG 换图</b><br><small>上限 4096 × 4096 · 保留原版路径</small></div>${btn('png','选图','','thin outline')}</div>`+picker(path('art'),page==='monster'?'通过结构检查的 NCreatureVisuals 场景':'引用游戏内资源','art')+
 `<div class="row wrap mt">${swappablePng.has(i)&&!i.png?btn('restorePng','恢复上张 PNG','image','thin outline'):''}${btn('imageDesk','图库 · 粘贴','image','thin')+btn('drawArt','助手生成','spark','thin outline')}${btn('png',i.png?'更换 PNG':'导入 PNG','image','thin')}${i.png?btn('exportPng','导出 PNG','deploy','thin')+btn('removePng','移除贴图','close','thin ghost'):''}<small>${i.png?'已嵌入工程':'尚无自定义贴图'}</small></div><p class="hint mt">${page==='monster'?'保留场景及定位节点，PNG 叠加在场景前方。':'PNG 优先于原版引用。仅自定义图片随 PCK 导出。'}</p>`);
 if(page!=='encounter')html+='</div>';
 const extra=potion?fi('customOnUseCode','饮用后 · customOnUseCode（choiceContext, target）','area','wide mono'):card?fi('customOnPlayCode','打出后 · customOnPlayCode','area','wide mono')+fi('customOnUpgradeCode','升级时 · customOnUpgradeCode','area','wide mono'):relic?fi('customHookCode','触发后 · customHookCode','area','wide mono'):page==='encounter'?fi('customGenerateMonstersCode','替换 GenerateMonsters 方法体（需 return）','area','wide mono'):'';
 html+=`<details class="pane codeSlots"><summary>${icon('code')} 自定义 C# 扩展</summary><p class="hint mt mb">附加方法体在积木后执行；类成员可写字段及其他 override。</p>${fields(extra+fi('customUsings','额外 using 语句','area','wide mono')+fi('customExtraMembers','类成员与自定义虚方法','area','wide mono'))}</details>`;
 return html
}
function controls(k,j){return `<div class="row compact">${j?btn('move:'+k+':'+j,'↑','','thin ghost','上移'):''}${btn('minus:'+k+':'+j,'','del','thin ghost del','删除')}</div>`}
function effects(k,allowed){
 if(!advanced)allowed=allowed.filter(x=>x!=='code');
 let rows=read(k).map((e,n)=>{
  let key=k+'.'+n, ref=({power:'power',card:'card',spawn:'card',relic:'relic',fight:'encounter'})[e.op];
  let amount=!['code','card','relic','randomCard','randomRelic','fight'].includes(e.op);
  const bind=amount&&['card','relic','potion','event'].includes(page)&&(current().vars.length||e.var);
  let sub=ref?picker(key+'.ref',labels[ref],ref,'grow'):'';
  if(e.op==='power')sub+=select(key+'.aim','施加对象',page==='card'||page==='potion'?['self','enemy','all']:['self','all'],'grow');
  if(bind)sub+=`<label class="grow"><span>数值来源</span><select data-var-source data-bind="${key}.var">${varChoices(current(),e.var)}</select></label>`;
  return `<div class="tile"><div class="effect"><div class="idx">${String(n+1).padStart(2,'0')}</div>${select(key+'.op','动作',[...new Set([...allowed,e.op])].map(v=>[v,v==='code'&&!advanced?'特殊效果':ops[v]]))}
  ${amount&&!e.var?input(key+'.amount','数值','num')+(page==='card'?input(key+'.up','升级增量','num'):''):'<div class="grow"></div>'}
  <div class="ops">${controls(k,n)}</div></div>${sub?`<div class="row wrap mt effectParams">${sub}</div>`:''}${advanced&&e.op==='code'?input(key+'.code','C# 方法体','area','mt mono'):''}</div>`
 }).join('');
 return rows+`<div class="row compact mt"> <select id="add-${k.replaceAll('.','-')}">${allowed.map(op=>option(op,ops[op])).join('')}</select>${btn('effect:'+k,'添加效果','plus','thin outline')}</div>`
}

function moves(i){
 return block('招式与意图',i.moves.map((m,n)=>{
  let key=path('moves.'+n);
  return `<div class="tile"><div class="row between mb"><b class="gold">${n===0&&i.pattern==='opener'?'起手':'招式 '+(n+1)} · ${intent(m)}</b>${controls(path('moves'),n)}</div>
   ${fields(input(key+'.zh','招式名')+(advanced?input(key+'.en','英文名'):''))}<div class="mt">${fields(['damage','hits','block','weight'].map((k,j)=>input(key+'.'+k,['单次伤害','段数','格挡','权重'][j],'num')).join(''),'four')}</div>
   ${['buff','debuff'].map((k,j)=>`<div class="row mt">${picker(key+'.'+k,j?'对手减益':'自身增益','power','grow')}${input(key+'.'+k+'Amount','层数','num','grow')}</div>`).join('')}${logicPanel(m,key,'招式 · ')}${advanced?`<details class="mt"><summary>招式 C# 扩展</summary>${input(key+'.customCode','招式后执行 · targets','area','mono')}</details>`:''}</div>`
 }).join('')+btn('moveAdd','添加招式','plus','outline thin')+'<p class="hint mt">伤害填 0 表示不攻击；可在同一招式中组合攻击、格挡和能力。</p>')
}
function intent(m){return [m.damage>0?m.damage+' × '+m.hits:'',m.block>0?'格挡 '+m.block:'',m.buff?'增益':'',m.debuff?'减益':''].filter(Boolean).join(' · ')||'未知意图'}
function colorCode(s){
 return s.split(/("(?:\\.|[^"\\])*"|\/\/[^\n]*|\b(?:public|private|protected|override|static|internal|void|class|sealed|namespace|using|return|new|async|await|int|string|true|false|bool|null|if|else|var|foreach|in|typeof|nameof)\b|\b[A-Z]\w*\b)/g).map((v,i)=>{
  if(i%2===0)return H(v);
  let tag=v.startsWith('"')?'u':v.startsWith('//')?'s':/^[A-Z]/.test(v)?'b':'em';
  return '<'+tag+'>'+H(v)+'</'+tag+'>'
 }).join('')
}
function preview(){
 if(!['settings',...kinds].includes(page))return;
 const i=current();graph=linkGraph();
 if(i&&page==='event')refreshFlow(i);
 if(!advanced){++rev;clearTimeout(previewTimer);if(i)stage();return}
 if(!$('#source'))return;
 if(i)stage();
 let seq=++rev;clearTimeout(previewTimer);
 previewTimer=setTimeout(async()=>{
  try{
   const g=await api('preview',previewInput());if(seq!==rev||!$('#source'))return;
   sourceData={...g.sources,[p.id+'.json']:g.manifest,...g.localization};
   if(i?.preConditionSummary?.startsWith('待实现：')&&/^Ancient[123]_/.test(i.id))sourceData[p.id+'_'+i.id+'.cs']='// '+i.preConditionSummary+'\n// '+i.desc;
   if(!(fileKey in sourceData))fileKey=i?p.id+'_'+i.id+'.cs':p.id+'.json';
   $('#files').innerHTML=Object.keys(sourceData).map(f=>option(f,f,fileKey===f)).join('');
   const code=sourceData[fileKey],box=$('#source');
   const initial=box.textContent==='正在生成…';
   box.innerHTML=colorCode(code);
   if(initial&&fileKey.endsWith('.cs')&&!fileKey.startsWith('Framework.')){
    const header=code.slice(0,code.indexOf('namespace Mod_'));
    const marker=$('.logic[open]') && code.search(/protected override bool (?:ShouldGlowGoldInternal|IsPlayable)|public override bool PassesCustomUsabilityCheck|public override async Task |private async Task (?:Choose|Act)|protected override async Task (?:OnPlay|OnUse)/);
    box.dataset.start=(marker>0?code.slice(0,marker):header).split('\n').length-1;revealSource()
   }
  }catch(e){if($('#source')&&seq===rev){$('#source').textContent='请先修正：'+e.message;$('#files').innerHTML='';sourceData={}}}
 },165)
}
function numbers(i,text){
 const values=new Map();
 vars(i).forEach((name,n)=>{if(name&&!values.has(name))values.set(name,i.effects[n])});
 for(const v of i.vars)values.set(v.name,v);
 return H(text).replace(/\{([_\p{L}][_\p{L}\p{Nd}]*)(?::diff\(\))?\}/gu,(s,k)=>{
   const v=values.get(k);return v?'<b data-variable="'+k+'">'+varNumber(v,up&&page==='card')+'</b>':advanced?s:'【'+H(varLabel(i,k))+'】'
 }).replace(/\[gold\]/g,'<b>').replace(/\[\/gold\]/g,'</b>')
}

function stage(){
 const i=current(),el=$('#stage');if(!el||!i)return;
 let zh=!advanced||lang==='zh',name=H(zh?i.zh:i.en);
 if(!advanced&&page==='character'&&partAt===1)return playStage(i,el);
 $('#switch').innerHTML=(page==='card'?btn('down','普通','','tab '+(!up?'on':''))+btn('up','升级 +','','tab '+(up?'on':'')):page==='event'?btn('resetSim','重置','refresh','thin ghost'):'')+(advanced?btn('lang',zh?'中':'EN','','thin ghost','切换中英文'):'');
 let illustration=`<div class="art">${i.png?'<img alt="自定义插画" src="data:image/png;base64,'+H(i.png)+'">':i.art?'<span class="hint">读取贴图…</span>':'<div class="empty">未指定插画</div>'}</div>`;
 if(page==='character'&&i.motion?.images.portrait)illustration='<div class="art"><img alt="角色立绘" src="data:image/png;base64,'+H(i.motion.images.portrait)+'"></div>';
 if(page==='card'){
  const placeholder=!i.png&&(!i.art||i.art.endsWith('/beta.tres'));
  const swap=placeholder?`<button class="artSlot" data-ai="art" title="插画占位 · 点击或拖入图片换图">
    <svg viewBox="0 0 200 116" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
     <defs><linearGradient id="night" x2="0" y2="1"><stop stop-color="#142b51"/><stop offset=".67" stop-color="#639db0"/><stop offset="1" stop-color="#f7d8aa"/></linearGradient></defs>
     <path fill="url(#night)" d="M0 0H200V116H0z"/>
     <g stroke="#fff0bb" stroke-width=".6" fill="none"><circle cx="100" cy="48" r="38"/><path d="M25 12v8m-4-4h8m136 13v9m-4-5h8M49 36v6m-3-3h6m70-35v7m-4-4h8"/></g>
     <circle cx="100" cy="48" r="31" fill="#fce5b5"/>
     <path fill="#547998" d="M0 56 23 38 57 68 80 50 128 73 163 48 174 55 200 29V116H0z"/>
     <path fill="#d3e9ec" d="M2 56 23 38 54 66 29 50 31 56 22 48 12 53 16 47zm128 16 33-24 12 8-13-3-5 6-2-3zm43-16 27-27v16l-5-4-3 7-3-4z"/>
     <path fill="#234063" d="M0 43 34 71 66 57 86 76 130 56 139 67 200 44V116H0z"/>
     <path fill="#15283f" d="M0 69 50 91 67 78 80 76 80 55 84 42 88 55 88 62 93 57 93 40 100 14 107 40 107 57 112 62 112 55 116 42 120 55 120 76 169 86 200 64V116H0z"/>
     <path fill="#ffde9a" d="M99 40h2v12h-2zm0 19h2v7h-2zm-16-3h2v5h-2zm32 0h2v5h-2z"/>
    </svg>
    <span>占位图 · 点击换图</span></button>`:'';
  el.innerHTML=`<div class="card ${up?'up':''} ${(zh?i.desc:i.descEn).length>52?'dense':''}"><div class="cost">${i.cost+(up?i.costUp:0)}</div><div class="title">${name}${up?'+':''}</div><div class="portrait">${illustration}${swap}</div><div class="type">${H(zh?labelFor(i.type):i.type)} · ${H(zh?labelFor(i.rarity):i.rarity)}</div><div class="rules">${numbers(i,zh?i.desc:i.descEn)}</div><div class="keys">${i.keywords.map(k=>H(zh?labelFor(k):k)).join(' · ')}</div><div class="orn"></div></div>`;
 }else if(page==='potion')el.innerHTML=`<div class="tip potionTip"><div class="row">${illustration}<div><small>${H(labelFor(i.rarity))}药水 · ${H(labelFor(i.usage))}</small><h2>${name}</h2></div></div><p>${numbers(i,zh?i.desc:i.descEn)}</p><div class="row wrap">${badges([labelFor(i.target),poolName(i.pool)])}</div></div>`;
 else if(page==='character')el.innerHTML=heroPreview(i,illustration,zh);
 else if(page==='relic')el.innerHTML=`<div class="tip"><div class="row">${illustration}<div><h2>${name}</h2><small>${H(labelFor(i.rarity))} · ${H(labelFor(i.hook))}</small></div></div><p>${numbers(i,zh?i.desc:i.descEn)}</p><small>${H(zh?i.flavor:i.flavorEn)}</small></div>`;
 else if(page==='event'){
  el.innerHTML=trial(i);
 }else if(page==='monster')el.innerHTML=`<div class="tip"><h2>${name}  ·  ${i.hpMin} – ${i.hpMax} 生命</h2>${advanced?'<p class="path">'+H(i.art)+'</p>':''}${i.png?illustration:''}<small>${H(labelFor(i.pattern))}</small>${i.moves.map((m,n)=>`<div class="row between mt">${H(zh?m.zh:m.en)} <span class="mint">${intent(m)}</span></div>`).join('')}</div>`;
 else el.innerHTML=`<div class="tip"><h2>${name}</h2><p>${H(labelFor(i.room))} · ${i.team.length}/4</p>${i.team.map((v,n)=>`<div class="result">${n+1}　${H(modelTitle(v,'monster'))}</div>`).join('')}</div>`;
 if(!advanced&&page!=='event'){
  const drop=page==='encounter'?'':`<button data-ai="art" class="previewDrop">${icon('image')}拖入图片，或点击更换插画</button>`;
  el.innerHTML=`<div class="resultStage"><div class="resultVisual">${el.innerHTML}</div>${drop}${relatedPanel(i.id)}</div>`
 }
 if(advanced&&page!=='event'&&$('#artwork'))el.insertAdjacentHTML('beforeend',`<button data-ai="art" class="artJump thin" title="定位换图区，也可将 PNG 拖到预览上">${icon('image')}换图</button>`);
 if(i.kind!=='monster')autoFit.paint(el.querySelector('.art img'),i,i.kind);
 if(!i.png&&!i.motion?.images.portrait&&i.art&&el.querySelector('.art'))loadArt(i.art,el.querySelector('.art'))
}
let lastTexture;
async function loadArt(art,box){
 try{
  const t=lastTexture?.art===art?lastTexture.t:await api('texture',{art});lastTexture={art,t};
  if(!box.isConnected)return;
  if(t.format===1||t.format===2){box.innerHTML=`<img alt="游戏资源" src="data:image/${t.format===1?'png':'webp'};base64,${t.data}">`;return}
  let canvas=document.createElement('canvas');canvas.width=t.width;canvas.height=t.height;
  let gl=canvas.getContext('webgl2',{preserveDrawingBuffer:true,premultipliedAlpha:false}),ext=gl?.getExtension('EXT_texture_compression_bptc');
  if(!ext||t.pixels!==22)throw Error('显卡未支持 BC7');
  let program=gl.createProgram();
  function shader(type,src){let s=gl.createShader(type);gl.shaderSource(s,'#version 300 es\n'+src);gl.compileShader(s);gl.attachShader(program,s)}
  shader(gl.VERTEX_SHADER,'out vec2 uv;void main(){vec2 p=vec2((gl_VertexID<<1)&2,gl_VertexID&2);uv=vec2(p.x,1.-p.y);gl_Position=vec4(p*2.-1.,0.,1.);}');
  shader(gl.FRAGMENT_SHADER,'precision highp float; in vec2 uv; uniform sampler2D pic;out vec4 color;void main(){color=texture(pic,uv);}');
  gl.linkProgram(program);gl.useProgram(program);gl.bindTexture(gl.TEXTURE_2D,gl.createTexture());gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
  gl.compressedTexImage2D(gl.TEXTURE_2D,0,ext.COMPRESSED_RGBA_BPTC_UNORM_EXT,t.width,t.height,0,Uint8Array.from(atob(t.data),c=>c.charCodeAt(0)));
  gl.drawArrays(gl.TRIANGLES,0,3);if(gl.getError())throw Error('BC7 解码失败');
  const image=document.createElement('canvas');image.width=t.width;image.height=t.height;
  image.getContext('2d').drawImage(canvas,0,0);box.replaceChildren(image);
  gl.getExtension('WEBGL_lose_context')?.loseContext()
 }catch(e){box.innerHTML='<small title="'+H(e.message)+'">仅路径引用</small>'}
}
function modelTitle(v,kind){
 if(!advanced)return workshopName(v,kind);
 let m=v.startsWith('@')?p.items.find(i=>'@'+i.id===v&&i.kind===kind):group(kind).find(i=>i.name===v);
 return m?.zh?m.zh+' / '+v:v
}
function openDialog(title,body){
 modal.innerHTML=`<div class="row between mb"><h2>${H(title)}</h2>${btn('close','','close','ghost thin','关闭')}</div>${body}`;
 if(!modal.open)modal.showModal()
}
let pickedKey='';
function pick(key,kind){
 pickedKey=key;
 const isArt=kind==='art';
 if(isArt)picks=db[({card:'cards',relic:'relics',monster:'scenes',event:'events',potion:'potions',character:'characters'})[page]].map(v=>({v,label:(['potion','character'].includes(page)?(group(page).find(m=>m.art===v)?.zh||'')+'   ':'')+v}));
 else picks=[...p.items.filter(x=>x.kind===kind).map(x=>({v:'@'+x.id,label:'本地 · '+x.zh+' / @'+x.id})),...group(kind).map(x=>({v:x.name,label:(x.zh?x.zh+'   /   ':'')+x.name+'    '+x.en}))];
 if(kind==='power')picks.unshift(...p.powers.map(v=>({v:'@'+v.id,label:'工程能力 · '+v.zh+' / @'+v.id})),...p.items.filter(i=>i.customPower).map(i=>({v:'@'+i.id+'Power',label:'附属能力 · '+i.customPower.zh+' / @'+i.id+'Power'})));
 if(!advanced){
  const titles=isArt?new Map(group(page).map(m=>[m.art,m.zh])):null;
  picks.forEach((x,n)=>{
   x.search=x.label;
   x.preview=isArt&&page!=='monster';
   x.label=isArt?(titles.get(x.v)||('原版'+(page==='monster'?'场景':'插画')+' '+(n+1))):(x.v.startsWith('@')?'本工程 · ':'')+workshopName(x.v,kind)
  })
 }
 openDialog(isArt?'选择原版资源':'选择'+labels[kind],'<input id="filter" placeholder="输入名称筛选" autofocus><div class="list mt" id="picks"></div>');
 filterPicks('');$('#filter').focus()
}
function filterPicks(q){
 const list=picks.map((o,n)=>({...o,n})).filter(x=>(x.label+' '+(x.search||'')).toLowerCase().includes(q.toLowerCase()));
 $('#picks').innerHTML='<p class="hint mb">'+list.length+' 项</p>'+list.map(x=>x.preview?`<button data-act="pickOne:${x.n}" class="ghost">${thumbnail({kind:page,art:x.v,zh:x.label})}${H(x.label)}</button>`:btn('pickOne:'+x.n,x.label,'','ghost')).join('');
 modal.querySelectorAll('[data-art]').forEach(e=>visibleThumbs.observe(e))
}
function displayCode(title,src){openDialog(title,`<pre style="max-height:65vh">${colorCode(src)}</pre>`)}
let libAct='',libTag='',libView='',actTitles,indexing=false;
async function refreshLibrary(){
 if(indexing)return say('正在反编译，仍可使用工坊其他功能');
 indexing=true;
 const buttons=document.querySelectorAll('[data-act="refresh"]');
 buttons.forEach(b=>b.disabled=true);
 const label=$('#libraryRefresh');
 if(label)label.textContent='正在反编译…';
 say('正在更新本地反编译缓存和原版索引…');
 try{
  db=await api('refresh');
  if(page==='library')render(true);else status();
  say('原版索引已更新')
 }finally{
  indexing=false;
  buttons.forEach(b=>b.disabled=false);
  if(label)label.textContent='反编译并索引'
 }
}
const eventActs=info=>info.acts.length?info.acts.map(a=>actTitles.get(a)||a).join('、'):'未识别章节';
const eventCounts=info=>`${info.pages} 页 · ${info.choices} 个选项`;
function library(){
 const events=libKind==='event',types=advanced?[...kinds,'power','act','cardPool','relicPool','potionPool','enum','class','path','loc']:[...kinds,'power'];
 let filters='';
 if(events){
  actTitles=new Map(group('act').map(m=>[m.name,m.zh||m.name]));
  const infos=group('event').map(m=>m.eventInfo);
  const acts=[...new Set(infos.flatMap(i=>i.acts))],tags=[...new Set(infos.flatMap(i=>i.tags))].sort((a,b)=>a.localeCompare(b,'zh-CN'));
  filters=`<div class="row compact libFilters">
   <select id="libAct" aria-label="按章节筛选">${option('','全部章节',!libAct)+acts.map(a=>option(a,actTitles.get(a)||a,a===libAct)).join('')+option('-','未识别章节',libAct==='-')}</select>
   <select id="libTag" aria-label="按机制筛选">${option('','全部机制',!libTag)+tags.map(t=>option(t,t,t===libTag)).join('')}</select>
   ${btn('libReset','重置','','thin ghost')}</div>`
 }
 main.innerHTML=`<div class="heading row between"><h1>原版资料库</h1><div class="row"><small>读取本机游戏文件</small><button data-act="refresh" title="更新原版索引，首次为当前游戏版本生成本地反编译缓存">${icon('refresh')}<span id="libraryRefresh">反编译并索引</span></button></div></div>
 <div class="tabs">${types.map(k=>btn('lib:'+k,labels[k],'',k===libKind?'on':'')).join('')}</div>
 <div class="library split"><div class="stack">
  <input id="query" type="search" aria-label="搜索原版资料" placeholder="${events?'名称、章节、机制 · 空格组合搜索':'中文名、英文名或类名'}" value="${H(libQuery)}">${filters}
  <div class="row between libCount"><small id="count" role="status"></small>${btn('more','加载更多','','thin ghost')}</div>
  <div class="scroll" id="results"></div>
 </div><div class="source box" id="reference"></div></div>`;
 $('.tabs .on')?.scrollIntoView({block:'nearest',inline:'nearest'});
 search(false,libCurrent?.full)
}
function libEntry(m,n){
 const info=m.eventInfo;
 const meta=info?`<small class="libMeta">${H(eventActs(info))} · ${eventCounts(info)}</small><small class="libTags">${H(info.tags.join(' · '))}</small>`:'';
 const title=m.zh||m.name||m.key;
 const detail=advanced?m.name?(m.zh?m.name:m.full):m.table||m.size+' bytes':'';
 return `<button data-act="read:${n}" class="ghost"><span><strong>${H(title)}</strong>${detail?`<span class="path">${H(detail)}</span>`:''}${meta}</span></button>`
}
async function search(more,keep){
 clearTimeout(queryTimer);
 const seq=++libSeq,terms=libQuery.trim().toLowerCase().split(/\s+/);
 if(!more){
  libCount=0;libRows=[];libCurrent=null;
  $('#results').innerHTML='';
  $('#reference').innerHTML=`<div class="refEmpty">${icon(libKind)}<h2>选择一项${labels[libKind]}</h2><p>${libKind==='event'?'先按章节和机制筛选，再查看分支路线或新建事件。':'在左侧选择条目，查看详情。'}</p></div>`
 }
 let batch,total;
 if(libKind==='path'||libKind==='loc')batch=await api('search',{kind:libKind,query:libQuery,offset:libCount});
 else{
  const matches=group(libKind).filter(m=>{
   const info=m.eventInfo;
   if(info&&libAct&&(libAct==='-'?info.acts.length:!info.acts.includes(libAct)))return false;
   if(info&&libTag&&!info.tags.includes(libTag))return false;
   const words=[m.full,m.zh,m.en,...m.values];
   if(info)words.push(...info.tags,...info.acts,eventActs(info));
   const text=words.join(' ').toLowerCase();
   return terms.every(t=>text.includes(t))
  });
  total=matches.length;batch=matches.slice(libCount,libCount+150)
 }
 if(seq!==libSeq||!$('#results'))return;
 $('#results').insertAdjacentHTML('beforeend',batch.map((m,n)=>libEntry(m,n+libCount)).join(''));
 libRows.push(...batch);libCount+=batch.length;
 if(!libCount)$('#results').innerHTML='<p class="hint">没有匹配项，请更换关键词或筛选条件。</p>';
 $('#count').textContent=`已载入 ${libCount}${total!=null?' / '+total:''} 项`;
 $('[data-act="more"]').hidden=batch.length<150||libCount===total;
 if(keep){
  const i=libRows.findIndex(m=>m.full===keep);
  if(i>=0)return inspect(i,libView)
 }
}
function inspect(n,view){
 const m=libCurrent=libRows[n];
 $('#results .on')?.classList.remove('on');
 $('[data-act="read:'+n+'"]').classList.add('on');
 const clone=kinds.includes(m.kind)&&(m.kind!=='character'||db.templates.includes(m.name));
 const title=m.zh||m.name||m.key;
 $('#reference').innerHTML=`<div class="boxhead row" id="refHead"><h3 class="grow" title="${H(title)}">${H(title)}</h3>
  ${m.full?btn('askReference','问 Codex','spark','thin refAsk','把所选模型作为参考，带到 Codex 对话'):''}
  ${clone?btn('clone','以此为骨架','copy','thin primary','只导入参数和可识别的结构，效果与文案需自行核对'):''}</div>
  ${m.full?`<div class="row compact refViews">${btn('refView:info','资料','','thin ghost')}${m.eventInfo?btn('refView:structure','分支结构','','thin ghost'):''}${btn('refView:source','本地源码','code','thin ghost')}</div>`:''}
  <div id="refBody" class="stack"></div>`;
 return referenceView(view||(advanced&&m.full&&!m.eventInfo?'source':'info'))
}
function branchMap(pages){
 return `<p class="hint mb">下方是工坊能提取的骨架，不代表完整剧情或实际结算。请对照本地源码检查动态选项和跳转。</p>`+
 pages.map((page,n)=>`<section class="refPage"><b>${n===0?'开场 · ':''}第 ${n+1} 页</b>
  ${page.choices.length?page.choices.map((c,j)=>{
   const effects=c.effects.map(e=>ops[e.op]||e.op).join('、');
   return `<div class="row"><small>选项 ${j+1}</small><span class="grow">${H(effects||'—')}</span><strong>→ ${c.next<0?'结束':'第 '+(c.next+1)+' 页'}</strong></div>`
  }).join(''):'<small class="mint">　结局</small>'}</section>`).join('')
}
function sourceReader(el,source){
 const lines=source.split(/\r?\n/);
 el.innerHTML=lines.map(s=>`<span>${colorCode(s)}</span>`).join('\n');
 el.insertAdjacentHTML('beforebegin',`<div class="row compact refFind"><input id="sourceNeedle" type="search" class="grow" aria-label="在反编译源码中查找" placeholder="查找源码 · Enter 下一行">
  <small id="sourceCount">${lines.length} 行</small><button class="thin" aria-label="上一处">↑</button><button class="thin" aria-label="下一处">↓</button></div>`);
 const input=$('#sourceNeedle'),count=$('#sourceCount'),buttons=document.querySelectorAll('.refFind button');
 let hits=[],index=0,marked;
 function show(step){
  marked?.classList.remove('refMatch');
  if(!hits.length){count.textContent=input.value?'无匹配':lines.length+' 行';return}
  index=(index+hits.length+step)%hits.length;
  marked=el.children[hits[index]];marked.classList.add('refMatch');
  count.textContent=`${index+1} / ${hits.length} 行`;
  marked.scrollIntoView({block:'center'})
 }
 input.oninput=()=>{
  const term=input.value.toLowerCase();hits=[];index=0;
  if(term)lines.forEach((line,n)=>{if(line.toLowerCase().includes(term))hits.push(n)});
  show(0)
 };
 input.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)show(e.shiftKey?-1:1)};
 buttons[0].onclick=()=>show(-1);buttons[1].onclick=()=>show(1)
}
async function referenceView(view){
 libView=view;
 const m=libCurrent,info=m.eventInfo;
 document.querySelectorAll('.refViews button').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.act==='refView:'+view)));
 $('#refBody').innerHTML=`<pre id="original" data-view="${view}" tabindex="0"></pre>`;
 const el=$('#original');
 if(!m.full){el.textContent=JSON.stringify(m,null,2);return}
 if(view==='info'){
  el.innerHTML=`<div class="refInfo"><div class="row">${icon(libKind)}<span>${H(labels[libKind])}</span>${info?`<strong class="mint">${eventCounts(info)}</strong>`:''}</div>
   <h2>${H(m.zh||m.name)}</h2><p class="path">${H(m.full)}</p>
   ${info?`<div class="refActs">章节 · ${H(eventActs(info))}</div>
    ${info.tags.includes('待解析')?'<p class="gold mb">请点击右上角「反编译并索引」，补充章节和机制信息。</p>':''}
    <div class="row wrap compact">${info.tags.map(t=>`<span class="refTag">${H(t)}</span>`).join('')}</div>
    <p class="hint">页数和选项数取自本地文本索引。切换到「分支结构」查看可提取的路线；用「以此为骨架」创建可编辑的事件，不复制原版剧情或方法。</p>`:''}
   ${m.art&&m.kind!=='monster'?'<div class="art"></div>':''}
   ${m.doc?`<p>${H(m.doc)}</p>`:''}${m.values.length?`<p>${H(m.values.join(' · '))}</p>`:''}</div>`;
  if(el.querySelector('.art'))loadArt(m.art,el.querySelector('.art'));
  return
 }
 el.textContent=view==='source'?'正在读取本地反编译源码…':'正在提取分支结构…';
 let data;
 try{data=await api(view==='source'?'source':'clone',{full:m.full})}
 catch(error){el.textContent='读取失败，点击上方标签重试。\n'+error.message;throw error}
 if(!el.isConnected)return;
 if(view==='source')sourceReader(el,data);
 else el.innerHTML=branchMap(data.pages)
}
function logs(){
 if(!advanced)return plainBuild();
 main.innerHTML=`<div class="heading row between"><h1>构建与日志</h1><div class="row">${btn('generated','生成源码','code')}${btn('dist','打开导出目录','folder')}${btn('mods','打开 mods','folder')}</div></div>
 <div class="scroll log">${block('编译与打包',`<div class="row between mb"><span id="buildState">${busy?'构建中…':buildResult?'已构建 '+H(buildResult.id)+' · '+(buildResult.milliseconds/1000).toFixed(2)+' 秒':'尚未生成本次产物'}</span>${btn('deploy','部署','deploy','thin outline')}</div><pre id="log">${H(buildLog||'点击右上角「一键构建」。工坊会自动保存工程，生成 .NET 9 源码，编译 DLL 并打包 PCK。')}</pre>`)}
 ${buildResult?block('产物 · SHA-256',buildResult.files.map(f=>`<div class="result"><div class="row between"><b>${H(f.name)}</b>${f.size.toLocaleString()} 字节</div><span class="path">${f.sha256}</span></div>`).join('')):''}</div>`
}
// Serialize autosaves with explicit saves. A second delete or Ctrl+Z can repaint
// immediately; the next write will pick up the revision returned by the first.
let saveTail;
async function save(quickEdit=false){
 const project=p;
 while(saveTail)await saveTail;
 if(p!==project)return false;
 if(quickEdit&&!dirty)return true;
 saveTail=saveNow(quickEdit);
 try{return await saveTail}finally{saveTail=null}
}
async function saveNow(quickEdit){
 const id=p.id;
 if(activeProject.toLowerCase()!==id.toLowerCase()&&ids.some(x=>x.toLowerCase()===id.toLowerCase())){
  if(quickEdit)throw Error('当前草稿与已有工程同名，未自动覆盖。请另存或按 Ctrl+S 手动保存。');
  if(!confirm('覆盖已有工程 '+id+'？'))return false
 }
 if(dirty)buildResult=null;
 const before=p,snapshot=captureData(p),saved=await live.saveProject(snapshot,quickEdit);
 if(!saved||p!==before||p.id!==id)return false;
 ids=saved.ids;activeProject=id;
 // Only changes since the submitted snapshot are still unsaved. In particular a
 // stale quick delete may have received both a newer image and an updated card.
 if(saved.completed)live.mergeIncoming({project:saved.completed,revision:saved.revision},'已合并工程更新',false,snapshot);
 else{
  live.bind(id,saved.revision,snapshot);
  dirty=!sameData(p,snapshot)
 }
 if(dirty)return saveNow(quickEdit);
 if(quickEdit){
  status();
  if($('#wbSaveState'))$('#wbSaveState').textContent='工程已保存';
  return true
 }
 if(!saved.completed){shell();if(page==='home')workbench.home()}
 say('已保存 '+(advanced?id:p.name)+(saved.completed?' · 已合并最新内容':''))
 return true
}
function quickReplace(closeGame=false){return live.deploy(closeGame)}
async function launchGame(){
 if(!live.uploading&&!busy)say(await api('game'))
}
async function build(){
 if(live.uploading)return;
 if(busy||!await save())return;
 busy=true;buildResult=null;buildLog='开始生成…';go('build');
 const started=performance.now();
 const timer=setInterval(async()=>{
  let time=((performance.now()-started)/1000).toFixed(1)+' 秒';
  $('[data-act="build"]').textContent=time;
  if($('#buildState'))$('#buildState').textContent='构建中 · '+time;
  const s=await api('log');if(!busy)return;buildLog=s;if($('#log'))$('#log').textContent=s
 },450);
 try{
  buildResult=await post('build');buildLog=buildResult.log;
  say('构建成功，可以部署到游戏')
 }
 catch(e){buildLog=await api('log');report(e)}
 finally{clearInterval(timer);busy=false;shell();if(page==='build')logs()}
}
function unique(stem){let s=stem,n=2;while(p.items.some(x=>x.id.toLowerCase()===s.toLowerCase()))s=stem+n++;return s}
function removeEntry(index){
 marquee.remove([p.items[index]])
}
function append(i){
 i.id=unique(i.id);p.items.push(i);dirty=true;go(i.kind,p.items.length-1)
}
function blank(kind){
 let x=structuredClone(template.items.find(i=>i.kind===kind));
 x.id=unique('New'+kind[0].toUpperCase()+kind.slice(1));x.zh='新'+labels[kind];x.en=x.id;x.desc=x.descEn=x.flavor=x.flavorEn=x.png='';x.effects=[];x.counter=false;
 if(kind==='potion'){x.vars=[];x.rarity='Common';x.usage='CombatOnly';x.pool='SharedPotionPool'}
 if(kind==='character'){x.startingDeck=[...Array(5).fill('StrikeIronclad'),...Array(4).fill('DefendIronclad'),'Bash'];x.startingRelics=['BurningBlood'];x.title=x.titleEn='';x.startingHp=80;x.startingGold=99;x.templateCharacter='Ironclad';x.art=group('character').find(m=>m.name==='Ironclad').art}
 if(kind==='encounter')x.team=['LeafSlimeS'];
 if(kind==='event')x.pages=[{text:'',english:'',choices:[choice()]}];
 if(kind==='monster')x.moves=[structuredClone(x.moves[0])];
 return x
}
const choice=()=>({customCode:'',zh:'离开',en:'Leave',text:'',english:'',needGold:0,needHp:0,minHpPct:0,maxHpPct:0,needExpr:'',lockedZh:'',lockedEn:'',failMode:'lock',next:-1,effects:[]});
function effect(op){return {op,var:'',amount:1,up:0,aim:'self',ref:({power:'StrengthPower',card:'StrikeIronclad',spawn:'StrikeIronclad',relic:'Anchor',fight:'FogmogNormal'})[op]||'',code:''}}
function maySwitch(){return !busy&&(!dirty||confirm('离开将丢失未保存内容，继续吗？'))}
async function emptyWorkbench(){
 const fresh=await api('new',{id:'NewMod'});
 fresh.name='未命名模组';
 project(fresh,false,'home')
}
async function loadProject(id,landing='overview'){
 const prev=p,state=dirty&&captureData(p);
 const result=await api('projectSync',{id});
 if(prev!==p||!sameData(dirty&&p,state))return say('读取期间画面已改变，已取消切换。');
 if(!result.project)throw Error('工程文件不存在：'+id);
 project(result.project,true,landing,result.revision);
 if(result.canInspect&&p.items.some(i=>i.kind==='relic'&&/^Ancient[123]_/.test(i.id)))workbench.verify()
}
function project(obj,saved=true,landing='overview',revision=''){p=obj;live.reset(saved?obj.id:'',revision);batch.clear();scopeMode='active';dirty=!saved&&landing!=='home';activeProject=saved?p.id:'';buildResult=null;buildLog='';go(landing)}
let queryTimer;
document.addEventListener('click',async ev=>{
 let button=ev.target.closest('button');if(!button)return;
 if(button.dataset.node)return openNode(button.dataset.node);
 if(button.dataset.go)return go(button.dataset.go);
 if(!button.dataset.act)return;
 let [act,a,b]=button.dataset.act.split(':'),i=p&&current();
 switch(act){
 case 'setup':return say(await api('setup'));
 case 'workshopAbout':
  return openDialog('尖塔工坊 · 开源与升级',`<section class="releaseInfo">
   <h3>下载新版本</h3>
   <p>将链接粘贴到浏览器，下载 Windows x64 发行包。升级前保存并退出工坊，先备份 projects，再将新版解压到新目录。不会自动覆盖当前工程。</p>
   <div class="row">${btn('workshopRelease','复制下载链接','copy','primary')}${btn('workshopSource','复制仓库地址','code','outline')}</div>
   <h3>让 AI 改造工坊本身</h3>
   <p>普通聊天修改的是 Mod。要改工坊的界面或功能，请在克隆的源码仓库中使用本机 Codex CLI。AI 只生成源码补丁，审查和测试通过后再合入。</p>
   <div class="row">${btn('workshopCommand','复制 PowerShell 命令','spark','primary')}${btn('workshopGuide','复制操作指南链接','copy','outline')}</div>
   <input aria-label="可复制的链接或命令" id="releaseAddress" readonly value="https://github.com/Mizifelix/STS2ModMaker/releases/latest">
   <p><small>Mizifelix / STS2ModMaker · MIT · 非官方社区工具</small></p>
  </section>`);
 case 'workshopRelease':case 'workshopSource':case 'workshopGuide':case 'workshopCommand':{
  const address=$('#releaseAddress'),repo='https://github.com/Mizifelix/STS2ModMaker';
  address.value={workshopRelease:repo+'/releases/latest',workshopSource:repo,workshopGuide:repo+'/blob/main/docs/ai-upgrade.md',
   workshopCommand:"pwsh -NoProfile -File scripts/ai-upgrade.ps1 -Request (Read-Host '请输入工坊改造需求')"}[act];
  address.focus();address.select();
  try{await navigator.clipboard.writeText(address.value);say('已复制')}
  catch{say('请按 Ctrl+C 复制选中内容')}
  return
 }
 case 'advanced':return switchView();
 case 'manageFramework':return focusFramework('');
 case 'newFramework':
  if(Object.keys(p.framework).length>=32)return say('每个工程最多 32 个框架文件。',true);
  return openDialog('新建框架文件',`<label><span>文件名 · 不含 .cs 后缀</span><input id="frameworkName" autofocus maxlength="64" placeholder="例如 CombatRules"></label>
   <div class="row between mt"><span class="hint">英文字母开头，只用字母、数字和下划线。</span>${btn('createFramework','创建文件','plus','primary')}</div>`);
 case 'createFramework':{
  const field=$('#frameworkName'),name=field.value.trim();
  const valid=/^[A-Za-z][A-Za-z0-9_]{0,63}$/.test(name)&&!/^(con|prn|aux|nul|com[0-9]|lpt[0-9])$/i.test(name);
  field.setCustomValidity(!valid?'请输入合法文件名，不能使用设备名。':Object.keys(p.framework).some(n=>n.toLowerCase()===name.toLowerCase())?'文件名已存在。':'');
  if(!field.reportValidity())return;
  p.framework[name]=`namespace Mod_${p.id};\n\npublic static class @${name}\n{\n    // 在这里编写共用方法。\n}\n`;
  dirty=true;modal.close();return focusFramework(name)
 }
 case 'removeFramework':{
  const name=activeFramework();
  if(!confirm('移除 '+frameworkFile(name)+'？引用它的代码也需要调整。'))return;
  delete p.framework[name];dirty=true;return focusFramework('')
 }
 case 'view':relationsOpen=a==='links';relationFilter='全部';return render();
 case 'lane':relationFilter=a;focusId='';return focusMap();
 case 'guide':return askForRule();
 case 'story':{
  const detail=$('.routePage[data-screen="'+a+'"] .storyEditor');detail.open=!detail.open;return
 }
 case 'escapeEvent':sim.n=-1;return stage();
 case 'batchAll':return updateBatch(p.items,true);
 case 'batchClear':return updateBatch(chosen(),false);
 case 'go':return go(a);
 case 'openEntry':return go(p.items[a].kind,+a);
 case 'artEntry':go(p.items[a].kind,+a);return $('#stage [data-ai="art"]').click();
 case 'deleteEntry':return removeEntry(+a);
 case 'startAdd':pick(path(a+'.'+i[a].length),b);return;
 case 'startCopy':i[a].splice(+b,0,i[a][b]);break;
 case 'tab':return go(page,+a);
 case 'inspect':return showInspector(a);
 case 'close':return modal.close();
 case 'refresh':return refreshLibrary();
 case 'save':return save();
 case 'new':
  if(!maySwitch())return;
  openDialog('新建工程','<label><span>'+(advanced?'模组标识 · 以英文字母开头':'模组名称')+'</span><input id="newId" autofocus value="'+(advanced?'NewMod':'新模组')+'"></label><div class="row mt">'+btn('create','创建工程','plus','primary')+'</div>');return;
 case 'create':{
  const name=$('#newId').value.trim(),id=advanced?name:'MyMod'+Date.now();
  if(!name){$('#newId').setCustomValidity('请填写名称');$('#newId').reportValidity();return}
  if(!/^[A-Za-z][A-Za-z0-9_]{0,63}$/.test(id)){$('#newId').setCustomValidity('请填写有效 ID');$('#newId').reportValidity();return}
  if(ids.some(v=>v.toLowerCase()===id.toLowerCase())){$('#newId').setCustomValidity('此 ID 已存在');$('#newId').reportValidity();return}
  const fresh=await api('new',{id});if(!advanced)fresh.name=name;
  modal.close();project(fresh,false);return save()
 }
 case 'drop':
  if(!activeProject||!confirm('将工程 '+(advanced?activeProject:p.name)+' 移到备份目录？'))return;
  ids=await api('delete',{id:activeProject,revision:live.revision});return ids.length?loadProject(ids[0]):emptyWorkbench();
 case 'restore':if(maySwitch())project(structuredClone(template),false);return;
 case 'import':if(maySwitch()){let value=await api('import');if(value){project(value,false);say('工程已导入')}}return;
 case 'quickReplace':case 'deploy':return quickReplace();
 case 'game':return launchGame();
 case 'export':case 'dist':case 'generated':case 'mods':{
  let result=await (act==='mods'?api(act):post(act));if(result)say(result);return
 }
 case 'build':return build();
 case 'library':case 'lib':libKind=a;libQuery=libAct=libTag='';libCurrent=null;return go('library');
 case 'libReset':libQuery=libAct=libTag='';libCurrent=null;return library();
 case 'refView':return referenceView(a);
 case 'askReference':return window.taskDesk.reference(libCurrent);
 case 'more':return search(true);
 case 'read':return inspect(+a);
 case 'original':return displayCode(i.source,await api('source',{full:i.source}));
 case 'wide':return displayCode(fileKey,sourceData[fileKey]||$('#source').textContent);
 case 'clone':{
  const model=libCurrent,project=p;button.disabled=true;
  try{
   const item=await api('clone',{full:model.full});
   if(p!==project||page!=='library'||libCurrent!==model)return say('工程或所选原型已切换，未添加骨架');
   append(item);say('已添加骨架，请核对分支和效果，补写原创文案')
  }finally{button.disabled=false}
  return
 }
 case 'add':return append(blank(a||page));
 case 'copy':{let value=structuredClone(i);value.id=i.id.slice(0,56)+'Copy';value.zh+=' · 副本';return append(value)}
 case 'delete':return removeEntry(at);
 case 'pick':return pick(a,b);
 case 'pickOne':if(pickedKey.endsWith('.art')&&page!=='monster'&&i.png){swappablePng.set(i,i.png);i.png=''}set(pickedKey,picks[+a].v);modal.close();break;
 case 'clear':set(a,'');break;
 case 'imageDesk':return imageDesk.open('item');
 case 'drawArt':return taskDesk.prefill('给'+({card:'卡牌',relic:'遗物',potion:'药水',event:'事件',character:'角色',monster:'怪物'})[i.kind]+' @'+i.id+' 生成并替换原创图片 PNG，','review');
 case 'png':{
  const image=await api('png');if(!image||current()!==i)return;
  i.png=image;
  if(i.kind==='monster')break;
  i.artFit=autoFit.standard();dirty=true;render(true);return save(true)
 }
 case 'exportPng':{const dest=await api('exportPng',{project:{id:p.id,items:[i]}});if(dest)say(dest);return}
 case 'restorePng':i.png=swappablePng.get(i);swappablePng.delete(i);break;
 case 'removePng':swappablePng.set(i,i.png);i.png='';break;
 case 'chip':{let v=read(a);if(v.includes(b))v.splice(v.indexOf(b),1);else v.push(b);break}
 case 'addVar':{
  const taken=new Set([...vars(i),...i.vars.map(v=>v.name)]);
  let name='Bonus',n=2;while(taken.has(name))name='Bonus'+n++;
  i.vars.push({name,amount:1,up:0});dirty=true;render(true);
  const row=[...document.querySelectorAll('.varRow')].at(-1);
  row.scrollIntoView({block:'nearest'});row.querySelector('input').select();return
 }
 case 'removeVar':{
  const [v]=i.vars.splice(+a,1);
  for(const e of [...i.effects,...i.pages.flatMap(q=>q.choices.flatMap(a=>a.effects))])if(e.var===v.name){
   e.var='';if(Number.isInteger(v.amount))e.amount=v.amount;if(Number.isInteger(v.up))e.up=v.up
  }
  if(i.kind==='event')replacePageTokens(i,v.name,String(v.amount),String(v.amount));
  if(!vars(i).includes(v.name))for(const field of ['desc','descEn'])
   i[field]=i[field].replaceAll('{'+v.name+':diff()}',String(v.amount)).replaceAll('{'+v.name+'}',String(v.amount));
  break
 }
 case 'effect':{let op=$('#add-'+a.replaceAll('.','-')).value;read(a).push(effect(op));if(page==='card'&&op==='damage'&&!['AnyEnemy','RandomEnemy'].includes(i.target))i.target='AnyEnemy';break}
 case 'minus':read(a).splice(+b,1);break;
 case 'move':{let arr=read(a);arr.splice(+b-1,0,...arr.splice(+b,1));break}
 case 'attachPower':
  i.customPower={zh:i.zh,en:i.en,desc:i.desc,descEn:i.descEn,type:'Buff',stackType:'Counter',autoApply:true,instanced:false,amount:1,amountUp:0,members:''};break;
 case 'detachPower':if(!confirm('移除这项附属能力以及对应的钩子和能力文案？'))return;delete i.customPower;break;
 case 'member':if(i.team.length<4)i.team.push('LeafSlimeS');break;
 case 'moveAdd':i.moves.push(structuredClone(template.items.find(v=>v.kind==='monster').moves[0]));break;
 case 'choice':i.pages[+a].choices.push(choice());break;
 case 'page':screenAt=i.pages.length;i.pages.push({text:'',english:'',choices:[]});break;
 case 'delpage':
  if(!confirm('删除页面？指向该页的分支将改为结束。'))return;
  i.pages.splice(+a,1);for(let q of i.pages)for(let o of q.choices)if(o.next===+a)o.next=-1;else if(o.next>+a)o.next--;resetSim();break;
 case 'up':case 'down':up=act==='up';return stage();
 case 'lang':lang=lang==='zh'?'en':'zh';return stage();
 case 'resetSim':resetSim();return stage();
 case 'branch':return branch(i.pages[sim.n].choices[+a]);
 case 'insert':{
  const active=document.activeElement;
  const el=isDescription(active)?active:document.querySelector('textarea[data-bind="'+(focusText||path(lang==='en'?'descEn':'desc'))+'"]');
  el.setRangeText('{'+a+':diff()}',el.selectionStart,el.selectionEnd,'end');set(el.dataset.bind,el.value);el.focus();return preview()
 }
 default:throw Error('未知操作 '+act)
 }
 dirty=true;render(true)
});
function isDescription(el){
 return el.tagName==='TEXTAREA'&&[path('desc'),path('descEn')].includes(el.dataset.bind)
}
for(const event of ['focusin','pointerdown','input'])document.addEventListener(event,e=>{
 if(isDescription(e.target))focusText=e.target.dataset.bind
});
document.addEventListener('input',e=>{
 let el=e.target,k=el.dataset.bind;
 if(el.dataset.sim)return simulate(el);
 if(el.id==='overviewFilter'){filterOverview(el.value);return}
 if(el.id==='query'){libQuery=el.value;clearTimeout(queryTimer);queryTimer=setTimeout(()=>{if(page==='library')search(false)},180)}
 if(el.id==='filter')filterPicks(el.value);
 if(el.id==='newId')el.setCustomValidity('');
 if(el.id==='frameworkCode'){
  const name=activeFramework();
  p.framework[name]=el.value;fileKey=frameworkFile(name);dirty=true;status();return preview()
 }
 if(!k||el.tagName==='SELECT')return;
 const before=read(k);set(k,el.type==='number'?Number(el.value):el.type==='checkbox'?el.checked:el.dataset.tokens?restoreTokens(el):el.value);
 if(k===path('id')){
  if(batch.delete(page+':'+before))batch.add(itemKey(current()));
  window.workshopAI?.sync();
  for(let item of p.items){
   item.team=item.team.map(x=>x==='@'+before?'@'+el.value:x);
   const renamed=ref=>ref==='@'+before?'@'+el.value:current().customPower&&ref==='@'+before+'Power'?'@'+el.value+'Power':ref;
   item.pool=renamed(item.pool);
   if(item.kind==='event')for(const rule of [item.spawn,...item.pages.flatMap(q=>q.choices)])
    for(const field of Object.values(ruleKeys).flat())if(rule[field])rule[field]=renamed(rule[field]);
   item.startingDeck=item.startingDeck.map(renamed);item.startingRelics=item.startingRelics.map(renamed);
   for(let effect of [...item.effects,...item.pages.flatMap(q=>q.choices.flatMap(a=>a.effects))])effect.ref=renamed(effect.ref);
   for(let move of item.moves){move.buff=renamed(move.buff);move.debuff=renamed(move.debuff)}
  }
  fileKey=''
 }
 if(k.includes('.vars.')||k.endsWith('.ref')&&$('#varChips')){
  if(k.endsWith('.name')&&validVar(el.value)){
   const oldName=el.dataset.lastVar||el.defaultValue;
   for(const effect of [...current().effects,...current().pages.flatMap(q=>q.choices.flatMap(a=>a.effects))])if(oldName&&effect.var===oldName)effect.var=el.value;
   retargetText(current(),oldName,el.value);el.dataset.lastVar=el.value
  }
  refreshVars(current())
 }
 if(k===path('zh')&&page==='relic'&&el.dataset.oldName===undefined)el.dataset.oldName=before;
 if(k===path('zh')&&page==='relic'&&current().en===before){
  current().en=el.value;
  const eng=document.querySelector('[data-bind="'+path('en')+'"]');if(eng)eng.value=el.value
 }
 if(k===path('zh')){$('.tabs .on strong').textContent=el.value;window.workshopAI?.sync()}
 preview()
});
document.addEventListener('change',async e=>{
 let el=e.target,k=el.dataset.bind;
 if(el.dataset.oldName!==undefined&&el.dataset.oldName.trim()!==el.value.trim()){
  marquee.rememberName(current(),el.dataset.oldName);
  delete el.dataset.oldName
 }
 if(el.id==='libAct'){libAct=el.value;return search(false)}
 if(el.id==='libTag'){libTag=el.value;return search(false)}
 if(el.dataset.pick!==undefined)return updateBatch([marquee.item(el.dataset.pick)],el.checked);
 if(el.dataset.column)return updateBatch(p.items.filter(i=>i.kind===el.dataset.column),el.checked);
 if(el.id==='projects'){
  if(!maySwitch()){shell();return}
  if(ids.includes(el.value))await loadProject(el.value);return
 }
 if(el.id==='frameworkSelect')return focusFramework(el.value);
 if(el.id==='files'&&page==='settings'&&el.value.startsWith('Framework.'))return focusFramework(el.value.slice('Framework.'.length,-3));
 if(el.id==='files'){fileKey=el.value;delete $('#source').dataset.start;$('#source').scrollTop=0;$('#source').innerHTML=colorCode(sourceData[fileKey]);return}
 if(!k||el.tagName!=='SELECT')return;
 if(k.endsWith('.preConditionMode')){set(k,el.value);preview();return}
 if(k.endsWith('.var')&&page!=='event'){
  const i=current(),index=Number(k.split('.').at(-2)),oldName=vars(i)[index];
  set(k,el.value);retargetText(i,oldName,vars(i)[index])
 }
 else if(k.endsWith('.op')){set(k.slice(0,-3),effect(el.value));if(el.value==='damage'&&page==='card')current().target='AnyEnemy'}
 else if(k===path('templateCharacter')){
  const i=current(),findArt=name=>group('character').find(m=>m.name===name).art;
  if(!i.art||i.art===findArt(i.templateCharacter))i.art=findArt(el.value);
  set(k,el.value)
 }
 else set(k,k.endsWith('.next')?+el.value:el.value);
 render(true)
});
document.addEventListener('keydown',e=>{
 if(e.ctrlKey&&e.key.toLowerCase()==='f'&&!modal.open&&$('#sourceNeedle')){e.preventDefault();$('#sourceNeedle').select();return}
 if(e.ctrlKey&&!modal.open&&!window.taskDesk?.writing&&['s','b'].includes(e.key)){e.preventDefault();if(e.key==='s')save();else build()}
 if(e.key==='Enter'&&e.target.id==='newId')$('[data-act="create"]').click()
 if(e.key==='Enter'&&!e.isComposing&&e.target.id==='frameworkName')$('[data-act="createFramework"]').click()
});
async function start(){
 [db,ids,template]=await Promise.all([api('catalog'),api('projects'),api('sample')]);
 const id=ids.includes('NewMod')?'NewMod':ids.includes('StarterShowcaseMod')?'StarterShowcaseMod':ids[0];
 if(id)await loadProject(id,'home');else await emptyWorkbench();
 live.start();
 document.body.dataset.ready='ok'
}


function poolName(v){return v.startsWith('@')?(p.items.find(x=>x.kind==='character'&&'@'+x.id===v)?.zh||v)+' · 专属':labelFor(v)}
function poolChoices(kind){
 const local=p.items.filter(i=>i.kind==='character').map(i=>['@'+i.id,i.zh+' · 专属'+(advanced?' @'+i.id:'')]);
 const pools=names(kind+'Pool').filter(k=>kind!=='potion'||!['MockPotionPool','DeprecatedPotionPool'].includes(k));
 return [...local,...pools]
}
function badges(list){return list.map(t=>`<span class="stat">${H(t)}</span>`).join('')}
function stats(i){
 switch(i.kind){
  case 'card':return [(i.cost<0?'X':i.cost)+' 费',labelFor(i.rarity),labelFor(i.type)];
  case 'relic':return [labelFor(i.rarity),labelFor(i.hook)];
  case 'potion':return [labelFor(i.rarity),labelFor(i.usage)];
  case 'event':return [...i.acts.map(v=>group('act').find(m=>m.name===v)?.zh||v),i.pages.reduce((a,b)=>a+b.choices.length,0)+' 个选项'];
  case 'character':return [i.startingHp+' 生命',i.startingGold+' 金',i.maxEnergy+' 能量'];
  case 'monster':return [i.hpMin+'–'+i.hpMax+' 生命',i.moves.length+' 招'];
  case 'encounter':return [labelFor(i.room),i.team.length+' 人']
 }
}
function thumbnail(i){
 const png=i.motion?.images.avatar||i.motion?.images.portrait||i.png;
 const img=png?`<img ${i.motion?.images.avatar?'':'data-fit-item="'+H(i.id)+'"'} loading="lazy" alt="${H(i.zh)}" src="data:image/png;base64,${H(png)}">`:icon(i.kind);
 const original=!png&&i.art&&(advanced||!i.art.endsWith('/beta.tres'))&&i.kind!=='monster';
 return `<span class="art thumb ${i.kind}Thumb" ${original?'data-art="'+H(i.art)+'"':''}>${img}</span>`
}
const visibleThumbs=new IntersectionObserver(entries=>{
 for(const {target,isIntersecting} of entries)if(isIntersecting){
  visibleThumbs.unobserve(target);loadArt(target.dataset.art,target)
 }
});
function mountThumbs(){
 autoFit.observe(main);
 visibleThumbs.disconnect();main.querySelectorAll('[data-art]').forEach(e=>visibleThumbs.observe(e))
}
// Batch selection follows stable model identities, never a filtered row number.
const batch = new Set();
let scopeMode='active';
const itemKey=i=>i.kind+':'+i.id;
const chosen=()=>marquee.chosen();
const pickBox=(i,n)=>`<label class="pickBox" title="勾选 · ${H(i.zh||i.id)} · 按住滑选，Shift 连选，Delete 删除"><input type="checkbox" data-pick="${n}" aria-label="选择 ${H(i.zh||i.id)}" ${batch.has(itemKey(i))?'checked':''}></label>`;
const deleteButton=(i,n)=>btn('deleteEntry:'+n,'','del','ghost thin del quickDelete','删除 '+(i.zh||i.id)+' · Ctrl+Z 撤销');
const columnBox=kind=>`<label class="pickColumn" title="全选或取消整栏"><input type="checkbox" data-column="${kind}">全选本栏</label>`;
function reflectBatch(){
 const items=chosen();
 if(items.length!==batch.size){
  batch.clear();items.forEach(i=>batch.add(itemKey(i)))
 }
 if(!items.length&&scopeMode==='selected')scopeMode='active';
 marquee.sync(items);
 main.querySelectorAll('[data-pick]').forEach(box=>box.checked=batch.has(itemKey(marquee.item(box.dataset.pick))));
 main.querySelectorAll('[data-column]').forEach(box=>{
  const rows=p.items.filter(i=>i.kind===box.dataset.column),count=rows.filter(i=>batch.has(itemKey(i))).length;
  box.checked=!!count&&count===rows.length;box.indeterminate=count>0&&count<rows.length;box.disabled=!rows.length
 });
 if($('#pickedCount')){
  $('#pickedCount').textContent='已勾选 '+items.length+' 项';
  $('#pickedCount').title=items.map(i=>i.zh||i.id).join('、');
  $('[data-act="batchClear"]').disabled=!items.length
 }
}
function updateBatch(items,add){
 for(const i of items)add?batch.add(itemKey(i)):batch.delete(itemKey(i));
 scopeMode=batch.size?'selected':'active';
 reflectBatch();window.workshopAI.sync()
}
function entryTab(i,n){
 return `<div class="selectTab" data-index="${n}">${pickBox(i,n)}<button data-act="tab:${n}" class="entryTab ${n===at?'on':''}" title="${H(advanced?i.zh+' / '+i.id:i.zh)}">
  ${thumbnail(i)}<span><strong>${H(i.zh||i.id)}</strong><small>${H(stats(i).slice(0,2).join(' · '))}</small></span></button>${deleteButton(i,n)}</div>`
}
function overviewEntry(i,n){
 const text=i.kind==='event'?numbers(i,i.pages[0]?.text):numbers(i,i.desc||(advanced?i.descEn:''));
 return `<article class="overviewItem" data-index="${n}" data-grade="${H(i.rarity)}">
  ${pickBox(i,n)}<button data-act="openEntry:${n}" class="entryBody" title="编辑 ${H(advanced?i.zh+' / '+i.id:i.zh)}">
   <span class="thumbFrame">${thumbnail(i)}${i.kind==='card'?' <span class="smallCost">'+(i.cost<0?'X':i.cost)+'</span>':''}</span>
   <strong>${H(i.zh||i.id)}</strong>${advanced?'<small>'+H(i.en||i.id)+'</small>':''}
   <span class="badges">${badges(stats(i).slice(i.kind==='card'?1:0))}</span>
   <span class="summary">${text||'添加效果描述…'}</span>
  </button>
  <div class="nodeChips overviewLinks">${relatedChips(i.id,true)}</div>
  <div class="entryActions row">${btn('artEntry:'+n,'换图','image','thin ghost')}${deleteButton(i,n)}</div>
 </article>`
}
function overview(){
 const entries=p.items.map((i,n)=>({i,n}));
 const col=kind=>{
  const items=entries.filter(e=>e.i.kind===kind);
  return `<section class="pillar" data-kind="${kind}">
   <div class="pillarName row">${icon(kind)}<h2>${labels[kind]}</h2><span>${items.length}</span>${columnBox(kind)}</div>
   <div class="pillarTools row">${btn('add:'+kind,'新建','plus','thin')+btn('library:'+kind,'克隆','copy','thin ghost','从原版克隆'+labels[kind])}</div>
   <div class="pillarList">${items.map(({i,n})=>overviewEntry(i,n)).join('')}<div class="emptyColumn">${icon(kind)}${items.length?'无匹配结果':'还没有'+labels[kind]}</div></div>
  </section>`
 };
 main.innerHTML=`<div class="overview">
  <div class="overviewBar row">${viewModes()}<span class="modName">${H(p.name)}</span><small id="viewCount">共 ${p.items.length} 项</small>
   <div class="batchTools row"><b id="pickedCount"></b>${btn('batchAll','全选全部','','thin ghost')+btn('batchClear','清空选择','','thin ghost')}</div>
   <label class="finder row">${icon('search')}<input id="overviewFilter" type="search" aria-label="搜索创作内容" placeholder="搜索名称或效果"></label>

  </div>
  <div class="pillars">${pillars.map(col).join('')}</div>
  <div class="extraStrip row">${extras.map(k=>`<div class="row"><button data-go="${k}" class="thin ghost">${icon(k)}${labels[k]}</button><div class="extraList row">${entries.filter(e=>e.i.kind===k).map(({i,n})=>`<div class="selectExtra row" data-index="${n}">${pickBox(i,n)}<button data-act="openEntry:${n}" class="thin">${H(i.zh||i.id)} <small>${H(stats(i).join(' · '))}</small></button>${deleteButton(i,n)}</div>`).join('')}${btn('add:'+k,'','plus','thin ghost','新建'+labels[k])}</div></div>`).join('')}</div>
 </div>`;
 mountThumbs();reflectBatch()
}
function filterOverview(query){
 let count=0,q=query.trim().toLowerCase();
 for(const el of main.querySelectorAll('[data-index]')){
  const i=p.items[el.dataset.index];
  el.hidden=![i.id,i.zh,i.en,i.desc,i.descEn,i.title,labels[i.kind],...stats(i),...i.pages.map(x=>x.text)].join(' ').toLowerCase().includes(q);
  if(!el.hidden)count++
 }
 for(const col of main.querySelectorAll('.pillar'))col.querySelector('.pillarName span').textContent=col.querySelectorAll('article:not([hidden])').length;
 $('#viewCount').textContent=q?count+' / '+p.items.length+' 项':'共 '+count+' 项'
}
function characterForm(i){
 if(!advanced&&partAt===2)return loadoutGrid(i);
 function loadout(key,kind,title){
  const selected=i[key].map((v,j)=>`<div class="row startPick">
    <span class="idx">${j+1}</span>${advanced?`<input data-bind="${path(key+'.'+j)}" value="${H(v)}" aria-label="${title} ${j+1}">`:''}
    <small title="${H(modelTitle(v,kind))}">${H(modelTitle(v,kind).split(' / ')[0])}</small>
    ${btn('pick:'+path(key+'.'+j)+':'+kind,'','search','thin ghost','选择'+labels[kind])}
    ${kind==='card'?btn('startCopy:'+key+':'+j,'','copy','thin ghost','再加一张'):''}${controls(path(key),j)}</div>`).join('');
  return block(title+' <small>'+i[key].length+'</small>',selected||'<small>留空时使用铁甲战士的默认配置。</small>',btn('startAdd:'+key+':'+kind,'添加'+labels[kind],'plus','thin outline'))
 }
 return block('角色设定',fields(fi('title','中文称号')+(advanced?fi('titleEn','英文称号'):'')+sel('templateCharacter','战斗与场景模板',db.templates)+
  `<label><span>卡池主题色</span><input type="color" data-bind="${path('poolColor')}" value="#${H(i.poolColor.replace(/^#/,''))}"></label>`)+
  '<div class="mt">'+fields(fi('startingHp','生命','num')+fi('startingGold','金币','num')+fi('maxEnergy','能量','num')+fi('baseOrbSlots','充能球槽','num'),'four')+'</div><div class="hint mt">卡牌、遗物和药水的所属池可选择本角色'+(advanced?' · @'+H(i.id):'')+'</div>')+
  block('角色简介',fields(fi('desc','中文描述','area',advanced?'':'wide')+(advanced?fi('descEn','英文描述','area'):'')))+
  (advanced?loadout('startingDeck','card','初始牌组')+loadout('startingRelics','relic','初始遗物'):'')
}
function heroPreview(i,illustration,zh){
 function groupNames(list,kind){
  const counts=new Map();
  for(const v of list){
   const m=v.startsWith('@')?p.items.find(x=>x.kind===kind&&'@'+x.id===v):group(kind).find(x=>x.name===v);
   const title=advanced?m?.[zh?'zh':'en']||v:workshopName(v,kind);
   counts.set(title,1+(counts.get(title)||0))
  }
  return badges([...counts].map(([k,n])=>k+(n>1?' ×'+n:'')))
 }
 return `<div class="tip heroTip">
  <div class="row">${illustration}<div><small>${H(zh?i.title:i.titleEn)}</small><h2>${H(zh?i.zh:i.en)}</h2><div class="badges">${badges(stats(i))}</div></div></div>
  <p>${H(zh?i.desc:i.descEn)}</p>
  <div class="loadout"><small>初始牌组 · ${i.startingDeck.length}</small><div class="badges">${groupNames(i.startingDeck,'card')}</div></div>
  <div class="loadout"><small>初始遗物</small><div class="badges">${groupNames(i.startingRelics,'relic')}</div></div>
 </div>`
}
document.addEventListener('DOMContentLoaded',()=>start().catch(e=>{document.body.dataset.ready='error';main.innerHTML='<div class="empty">'+H(e.message)+'</div>';report(e)}));
