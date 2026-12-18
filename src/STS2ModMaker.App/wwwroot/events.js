'use strict';
// Preview the structured contract, not user-supplied C#. Unknown predicates are explicit assumptions.
const ruleKeys={relic:['requireRelic','needRelic','forbidRelic'],card:['requireCard','needCard'],character:['requireCharacter','needCharacter']};
function references(i,kind){
 const refs=new Set();
 const collect=o=>ruleKeys[kind].forEach(k=>{if(o[k])refs.add(o[k])});
 collect(i.spawn);
 for(const q of i.pages)for(const a of q.choices){collect(a);for(const e of a.effects)if(e.op===kind)refs.add(e.ref)}
 for(const item of p.items)if(item.kind===kind)refs.add('@'+item.id);
 return [...refs]
}
function replacePageTokens(i,oldName,plain,diff){
 function patch(key,field){
  const obj=read(key),s=obj[field];
  if(!s)return;
  obj[field]=s.replaceAll('{'+oldName+'}',plain).replaceAll('{'+oldName+':diff()}',diff);
  const el=$('[data-bind="'+key+'.'+field+'"]');if(el)el.value=obj[field]
 }
 i.pages.forEach((q,n)=>{
  const pk=path('pages.'+n);
  for(const field of ['text','english'])patch(pk,field);
  q.choices.forEach((a,j)=>{
   for(const field of ['text','english','lockedZh','lockedEn'])patch(pk+'.choices.'+j,field)
  })
 })
}
function resetSim(){
 sim={n:0,hp:44,max:60,gold:50,floor:1,relic:new Set(),card:new Set(),character:'Ironclad',upgrade:true,remove:true,slot:true,potion:false,assume:true,notes:[],trail:[],combat:''}
}
function expressionPass(expr){
 // Only parse simple numeric comparisons. Never execute arbitrary expressions in the browser.
 const match=/^(runState\.TotalFloor|(?:player|Owner!?)\.(?:Gold|Creature\.(?:CurrentHp|MaxHp)))\s*(==|!=|<=|>=|<|>)\s*(\d+)$/.exec(expr.trim());
 if(!match)return null;
 const x=sim[({TotalFloor:'floor',Gold:'gold',CurrentHp:'hp',MaxHp:'max'})[match[1].split('.').pop()]],y=+match[3];
 return {'==':x===y,'!=':x!==y,'<':x<y,'>':x>y,'<=':x<=y,'>=':x>=y}[match[2]]
}
function gates(a,spawn=false){
 const prefix=spawn?'require':'need',gold=spawn?a.minGold:a.needGold;
 const required=k=>a[prefix+k],list=[];
 const add=(text,pass,reason=text,assumed=false)=>list.push({text,pass,reason,assumed});
 if(spawn){
  if(a.minFloor||a.maxFloor)add(a.minFloor&&a.maxFloor?'第 '+a.minFloor+'–'+a.maxFloor+' 层':a.minFloor?'第 '+a.minFloor+' 层起':'不高于第 '+a.maxFloor+' 层',
   (!a.minFloor||sim.floor>=a.minFloor)&&(!a.maxFloor||sim.floor<=a.maxFloor),sim.floor<a.minFloor?'未到第 '+a.minFloor+' 层':'已超过第 '+a.maxFloor+' 层');
  if(a.maxGold)add('金币 ≤ '+a.maxGold,sim.gold<=a.maxGold,'金币多于 '+a.maxGold)
 }
 if(gold)add('金币 ≥ '+gold,sim.gold>=gold,'金币不足 '+gold);
 if(a.needHp)add('生命 ≥ '+a.needHp,sim.hp>=a.needHp,'生命不足 '+a.needHp);
 if(a.minHpPct)add('生命 ≥ '+a.minHpPct+'%',sim.hp*100>=sim.max*a.minHpPct,'生命低于 '+a.minHpPct+'%');
 if(a.maxHpPct)add('生命 ≤ '+a.maxHpPct+'%',sim.hp*100<=sim.max*a.maxHpPct,'生命高于 '+a.maxHpPct+'%');
 for(const k of ['Relic','Card']){
  const value=required(k),kind=k.toLowerCase();
  if(value)add('持有'+labels[kind]+'：'+workshopName(value,kind),sim[kind].has(value),'缺少'+workshopName(value,kind))
 }
 if(a.forbidRelic)add('未持有：'+workshopName(a.forbidRelic,'relic'),!sim.relic.has(a.forbidRelic),'持有'+workshopName(a.forbidRelic,'relic'));
 if(required('Character'))add('仅限'+workshopName(required('Character'),'character'),sim.character===required('Character'));
 if(required('Upgradable'))add('有可升级牌',sim.upgrade,'没有可升级牌');
 if(required('Removable'))add('有可移除牌',sim.remove,'没有可移除牌');
 if(required('PotionSlot'))add('有空药水栏',sim.slot,'药水栏已满');
 if(required('HasPotion'))add('持有药水',sim.potion,'没有药水');
 const entry=spawn?current():a;
 for(const expr of [spawn?a.expr:a.needExpr,(spawn||entry.preConditionMode!=='none')&&entry.preConditionExpr]){
  if(!expr)continue;
  const ok=expressionPass(expr);
  const label=ok===null?'特殊判定':expr.trim().startsWith('runState.TotalFloor')?'楼层 '+expr.split('TotalFloor')[1].trim().replace('!=','≠').replace('==','='):'附加判定';
  add(label,ok??sim.assume,'未满足'+label,ok===null)
 }
 return list
}
const fightOf=a=>a.effects.find(e=>e.op==='fight');
function eventHealth(i){
 const warnings=new Set(),exit=new Set([-1]),reachable=new Set([0]);
 let step;
 do{
  step=exit.size+reachable.size;
  i.pages.forEach((q,n)=>{
   if((n&&!q.choices.length)||q.choices.some(a=>fightOf(a)||exit.has(a.next)))exit.add(n);
   if(reachable.has(n))q.choices.forEach(a=>{if(!fightOf(a)&&i.pages[a.next])reachable.add(a.next)})
  })
 }while(step!==exit.size+reachable.size);
 i.pages.forEach((q,n)=>{
  const prefix='第 '+(n+1)+' 屏';
  if(!reachable.has(n))warnings.add(prefix+' 没有入口');
  if(!exit.has(n))warnings.add(prefix+' 缺少离开出口');
  if(q.choices.length&&q.choices.every(a=>gates(a).length))warnings.add(prefix+(q.choices.every(a=>a.failMode==='hide')?' 可能全部隐藏':' 没有无条件出口')+'，已设离开兜底');
  for(const a of q.choices){
   if(a.next!==-1&&!i.pages[a.next])warnings.add(prefix+' 指向不存在的页面');
   if(fightOf(a)&&a.effects.at(-1).op!=='fight')warnings.add(prefix+' 请把战斗放在最后');
   if(a.needRelic&&a.needRelic===a.forbidRelic)warnings.add(prefix+' 的遗物门槛相互冲突');
   if(a.minHpPct&&a.maxHpPct&&a.minHpPct>a.maxHpPct)warnings.add(prefix+' 的生命区间颠倒')
  }
 });
 for(const [min,max] of [['minGold','maxGold'],['minFloor','maxFloor'],['minHpPct','maxHpPct']])
  if(i.spawn[max]&&i.spawn[min]>i.spawn[max])warnings.add('出现条件的上下限颠倒');
 if(i.spawn.requireRelic&&i.spawn.requireRelic===i.spawn.forbidRelic)warnings.add('出现条件的遗物要求相互冲突');
 return {exit,warnings:[...warnings]}
}
function gateFields(k,spawn){
 const num=(name,t)=>input(k+name,t,'num'),flag=(name,t)=>input(k+name,t,'check');
 const key=s=>(spawn?'require':'need')+s;
 const model=(name,t,kind)=>picker(k+name,t,kind);
 return fields((spawn?num('minFloor','最低层数')+num('maxFloor','最高层数')+num('minGold','最少金币')+num('maxGold','最多金币'):num('needGold','最少金币')+num('needHp','最低生命'))+
  num('minHpPct','生命下限（%）')+num('maxHpPct','生命上限（%）'),'three')+
  fields(model(key('Relic'),'需要遗物','relic')+model('forbidRelic','排除遗物','relic')+model(key('Card'),'牌组需要','card')+model(key('Character'),'限定角色','character'),'mt')+
  `<div class="gateChecks">${flag(key('Upgradable'),'有可升级牌')+flag(key('Removable'),'有可移除牌')+flag(key('PotionSlot'),'有空药水栏')+flag(key('HasPotion'),'持有药水')}</div>`+
  '<small>数值填 0 不限，区间包含两端。门槛不会自动扣费。</small>'+
  (advanced?input(k+(spawn?'expr':'needExpr'),spawn?'出现表达式 · runState、player':'选项表达式 · Owner、player、Rng','area','mt mono'):'')
}
function spawnBadges(i){
 const g=gates(i.spawn,true),{warnings}=eventHealth(i);
 const shared=i.isShared||i.pages.some(q=>q.choices.some(fightOf));
 const chips=[...(shared?['多人共选']:[]),...g.map(x=>x.text)];
 return `<div class="row between"><h2>${icon('event')}出现前置 <small>${g.length?g.length+' 项条件':'所选章节均可出现'}</small></h2>
 <span class="healthLabel ${warnings.length?'warn':''}" title="${H(warnings.join('；'))}">${warnings.length?'⚠ '+H(warnings[0]):'✓ 分支完整'}</span></div>
 <div class="gatePills">${badges(chips)}</div>${i.spawn.summary?'<p>'+H(i.spawn.summary)+'</p>':''}${warnings.length>1?'<small class="warn">'+H(warnings.slice(1).join('；'))+'</small>':''}`
}
function gateEditor(a,k){
 const locked=a.failMode!=='hide';
 return `<details class="gateEditor" data-fold="${k}.gates"><summary>选项前置与锁定方式</summary>
 ${gateFields(k+'.',false)}
 ${select(k+'.failMode','不满足时',[['lock','锁定并说明原因'],['hide','隐藏此选项']],'mt')}
 ${locked?fields(input(k+'.lockedZh','锁定提示','','','留空将按条件自动说明')+(advanced?input(k+'.lockedEn','英文锁定提示') :''),'mt'):''}
 </details>`
}
function effectAmount(i,e){return e.var?i.vars.find(v=>v.name===e.var)?.amount??e.amount:e.amount}
function reward(i,e){
 const kind=({card:'card',relic:'relic',fight:'encounter'})[e.op];
 if(kind){
  if(e.ref.startsWith('@')&&graph.nodes.has(e.ref.slice(1)))return nodeLink(e.ref.slice(1),labels[kind]);
  return '<span class="stat">'+H(ops[e.op]+' · '+workshopName(e.ref,kind))+'</span>'
 }
 if(e.op==='code')return '<span class="stat">特殊效果</span>';
 return '<span class="stat '+(e.op.startsWith('lose')?'loss':'gain')+'">'+H(ops[e.op]+(e.op.startsWith('random')?'':' '+effectAmount(i,e)))+'</span>'
}
function routeLine(i,a,n){
 const gate=gates(a);
 const target=fightOf(a)?'进入战斗':a.next===-1?'结束离开':i.pages[a.next]?'进入第 '+(a.next+1)+' 屏':'目标不存在';
 return `<div class="routeTitle"><b>${n+1}　${H(a.zh||'未命名选项')}</b><em>→ ${target}</em></div>
 <div class="routeGates">${gate.length?'<span class="'+(a.failMode==='hide'?'secretGate':'lockGate')+'">'+(a.failMode==='hide'?'隐藏路线 · ':'解锁需 ')+H(gate.map(g=>g.text).join('，'))+'</span>':'<span>无门槛</span>'}
 ${a.effects.map(e=>reward(i,e)).join('')}${!a.effects.length?numbers(i,a.text):''}</div>
 ${a.preConditionSummary||a.postConditionSummary?'<small>'+H([a.preConditionSummary,a.postConditionSummary].filter(Boolean).join(' → '))+'</small>':''}`
}
function eventFlow(i){
 if(!advanced)screenAt=Math.min(screenAt,i.pages.length-1);
 const pages=i.pages.map((q,n)=>{
  if(!advanced&&(partAt!==1||screenAt!==n))return '';
  const pk=path('pages.'+n);
  return `<section class="routePage" data-screen="${n}"><div class="routeHeader"><b>${n+1}</b><h3>第 ${n+1} 屏 · ${n===0?'开场':q.choices.length?'分支':'结局'}</h3><span class="storyText">${numbers(i,q.text)}</span>
   ${btn('story:'+n,'调整','','thin ghost')}</div>
   <details class="storyEditor" data-fold="${pk}"><summary hidden>编辑剧情</summary>${fields(advanced?input(pk+'.text','页面描述','area')+input(pk+'.english','英文描述','area'):naturalText(pk+'.text','剧情'))}${n?btn('delpage:'+n,'删除本页','del','thin ghost del'):''}</details>
   <div class="routes">${q.choices.map((a,j)=>{
    const k=pk+'.choices.'+j;
    return `<div class="routeNode">
     <div class="routeLine" data-route="${k}">${routeLine(i,a,j)}</div>
     <details class="choiceEditor" name="routeOption" data-fold="${k}"><summary>调整选项</summary>
      ${fields(input(k+'.zh','按钮名称')+(advanced?input(k+'.en','英文名称')+input(k+'.text','选项说明')+input(k+'.english','英文说明'):naturalText(k+'.text','选项说明')))}
      ${gateEditor(a,k)}<h3>奖惩与效果</h3>${effects(k+'.effects',eventOps)}
      ${select(k+'.next','执行后',[[-1,'结束离开'],...i.pages.map((_,z)=>[z,'进入第 '+(z+1)+' 屏'])],'mt')}
      ${advanced?logicPanel(a,k,'选项 · ')+input(k+'.customCode','跳转前追加代码','area','mono'):''}
      <div class="row between mt"><small>选项 ${j+1}</small>${controls(pk+'.choices',j)}</div>
     </details></div>`
   }).join('')}${btn('choice:'+n,'新增选项','plus','thin ghost')}</div>
  </section>`
 }).join('');
 const gatesPanel=`<section class="pane gateCard">
  <div id="spawnSummary">${spawnBadges(i)}</div>
  <details data-fold="appearance"><summary>调整出现前置</summary>
   ${fields(fi('zh','事件名称')+fi('isShared','多人共享选择','check')+fi('spawn.summary','出现说明','','wide'))}
   <p class="hint mt mb">出现章节 · 多选即可跨幕，含战斗时自动共享选择</p>
   ${chips(path('acts'),names('act').filter(a=>a!=='DeprecatedAct'))}
   ${gateFields(path('spawn.'),true)}
  </details></section>`;
 if(!advanced)return partAt===0?gatesPanel.replace('<details ','<details open ')+conditionSummary(i)+compactVars(i):
  `<section class="flowMap focusFlow"><div class="screenBar">${i.pages.map((q,n)=>mini('screen',n,'第 '+(n+1)+' 屏'+(n?'':' · 开场'),screenAt===n)).join('')}${btn('page','添加一屏','plus','thin ghost')}</div>${pages}</section>`;
 return `${gatesPanel}
 <section class="flowMap"><div class="row between"><h2>${linkIcon}事件脉络</h2><small>${i.pages.length} 屏 · ${i.pages.reduce((n,q)=>n+q.choices.length,0)} 个选项</small>${btn('page','添加一屏','plus','thin outline')}</div>${pages}</section>
 ${advanced?varEditor(i):conditionSummary(i)}`
}
function refreshFlow(i){
 if($('#spawnSummary'))$('#spawnSummary').innerHTML=spawnBadges(i);
 document.querySelectorAll('[data-route]').forEach(el=>el.innerHTML=routeLine(i,read(el.dataset.route),Number(el.dataset.route.split('.').at(-1))));
 document.querySelectorAll('.storyText').forEach(el=>el.innerHTML=numbers(i,i.pages[el.closest(".routePage").dataset.screen].text))
}

function stateFields(i){
 const num=(key,label,min=0)=>`<label><span>${label}</span><input type="number" min="${min}" value="${sim[key]}" data-sim="${key}"></label>`;
 const check=(key,label,ref)=>`<label class="check"><input type="checkbox" data-sim="${key}" ${ref?'value="'+H(ref)+'"':''} ${(ref?sim[key].has(ref):sim[key])?'checked':''}><span>${H(label)}</span></label>`;
 const people=[...new Set([...references(i,'character'),...db.templates])];
 const inventory=(k,other)=>[...new Set([...references(i,k),...other])].map(v=>check(k,workshopName(v,k),v)).join('');
 const flags=check('upgrade','可升级牌')+check('remove','可移除牌')+check('slot','空药水栏')+check('potion','持有药水');
 const assumed=[...gates(i.spawn,true),...i.pages.flatMap(q=>q.choices.flatMap(a=>gates(a)))].some(g=>g.assumed);
 return `<div class="trialControls">
  <div class="trialRows">${num('floor','楼层',1)+num('hp','当前生命')+num('max','生命上限',1)+num('gold','金币')}
   <label><span>角色</span><select data-sim="character">${people.map(v=>option(v,workshopName(v,'character'),sim.character===v)).join('')}</select></label></div>
  <div class="trialKit">${inventory('relic',['Anchor'])}
   <details data-fold="inventory"><summary>牌组与药水</summary><div>${inventory('card',['StrikeIronclad','Bash'])+flags}</div></details>
   ${assumed?check('assume','假定特殊条件成立'):''}</div></div>`
}
function applyCosts(i,a,s,log){
 for(const e of a.effects){
  const n=effectAmount(i,e);
  switch(e.op){
   case 'heal':s.hp=Math.min(s.max,s.hp+n);break;
   case 'loseHp':s.hp=Math.max(0,s.hp-n);break;
   case 'gold':s.gold+=n;break;
   case 'loseGold':s.gold=Math.max(0,s.gold-n);break;
   case 'maxHp':s.max+=n;s.hp+=n;break;
   case 'loseMaxHp':s.max=Math.max(0,s.max-n);s.hp=Math.min(s.hp,s.max);break;
   case 'fight':s.combat=workshopName(e.ref,'encounter');break;
   case 'relic':case 'card':if(log)s[e.op].add(e.ref);break
  }
  if(log)s.notes.push(['card','relic','fight'].includes(e.op)?ops[e.op]+' · '+workshopName(e.ref,e.op==='fight'?'encounter':e.op):e.op==='code'?'特殊效果以游戏为准':ops[e.op]+(e.op.startsWith('random')?'':' '+n));
  if(s.hp<=0)break
 }
 return s.hp<=0
}
function trialResults(i){
 const q=i.pages[sim.n],zh=lang==='zh';
 const failures=gates(i.spawn,true).filter(g=>!g.pass);
 const hidden=[],buttons=[];
 let open=0;
 if(q&&sim.hp>0)q.choices.forEach((a,n)=>{
  const fails=gates(a).filter(g=>!g.pass);
  if(fails.length&&a.failMode==='hide'){hidden.push(n);return}
  const why=(zh?a.lockedZh:a.lockedEn)||fails.map(g=>g.reason).join('、');
  const lethal=applyCosts(i,a,{...sim},false);
  if(!fails.length)open++;
  const text=(zh?a.text:a.english)||'';
  buttons.push(`<button class="trialChoice ${lethal?'danger':''}" data-act="branch:${n}" ${fails.length?'disabled':''}>
    <b>${fails.length?'锁定 · ':lethal?'致命 · ':''}${H(zh?a.zh:a.en)}</b><span>${numbers(i,fails.length?why:text)}</span><em>${fails.length?'锁':'→'}</em></button>`)
 });
 const blocked=q&&(sim.n===0||q.choices.length>0)&&(!open||!eventHealth(i).exit.has(sim.n));
 const custom=i.preCode||i.postCode||i.afterStartCode||i.pages.some(q=>q.choices.some(a=>a.preCode||a.postCode||a.customCode||a.effects.some(e=>e.op==='code')));
 const story=!sim.hp?'生命耗尽，预演结束。':sim.combat?'进入战斗 · '+sim.combat:q?zh?q.text:q.english:'你继续前行。';
 return `<div id="spawnVerdict" class="${failures.length?'skipped':'eligible'}" role="status">${failures.length?'⛔ 当前不会刷出 · '+H(failures.map(g=>g.reason).join('，')):'✓ 当前条件可刷出此事件'}</div>
  <div class="trialScene"><div class="art">${i.png?'<img alt="事件场景" src="data:image/png;base64,'+H(i.png)+'">':''}</div>
  <div class="sceneText"><small>${q&&q.choices.length?'第 '+(sim.n+1)+' 屏':'结局'}</small><h2>${H(zh?i.zh:i.en)}</h2><p>${numbers(i,story)}</p></div>
  <button data-ai="art" class="thin">${icon('image')}换图</button></div>
  <div class="trialOptions">${buttons.join('')}
  ${hidden.length?'<small class="hiddenCount">已隐藏 '+hidden.length+' 个条件选项 · 调整状态可查看</small>':''}
  ${blocked&&sim.hp?'<button data-act="escapeEvent" class="trialChoice escape"><b>离开</b><span>安全出口 · 继续前行</span><em>→</em></button>':''}
  ${!buttons.length&&!blocked?btn('resetSim','再试一次','refresh','thin outline'):''}
  ${sim.trail.length?'<small class="trail">'+H(sim.trail.join(' → '))+' · 金币 '+sim.gold+' · '+H(sim.notes.join('、'))+'</small>':''}
  <small>${i.isShared||i.pages.some(q=>q.choices.some(fightOf))?'按单人状态预演，多人共选需共同满足。':''}${custom?'特殊逻辑与随机奖励以游戏为准。':''}</small></div>`
}
function trial(i){return `<div class="trial">${stateFields(i)}<div id="trialOutcome">${trialResults(i)}</div></div>`}
function simulate(el){
 const k=el.dataset.sim;
 if(el.type==='number'){
  if(el.value==='')return;
  sim[k]=Math.max(+el.min,Math.floor(Number(el.value)));
  sim.hp=Math.min(sim.max,sim.hp);
  if(k==='max')$('[data-sim="hp"]').value=sim.hp
 }else if(k==='card'||k==='relic')el.checked?sim[k].add(el.value):sim[k].delete(el.value);
 else sim[k]=el.type==='checkbox'?el.checked:el.value;
 $('#trialOutcome').innerHTML=trialResults(current());
 if(!current().png&&current().art)loadArt(current().art,$('.trialScene .art'))
}
function branch(a){
 if(!a||sim.hp<=0||gates(a).some(g=>!g.pass))return;
 sim.trail.push(a.zh);
 const dead=applyCosts(current(),a,sim,true);
 sim.n=sim.combat||dead?-1:a.next;stage()
}
