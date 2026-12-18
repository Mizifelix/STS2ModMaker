'use strict';
(()=>{
 const stats=[
  ['Damage','damage',8,3,'造成 # 点伤害。','Deal # damage.'],
  ['Block','block',0,0,'获得 # 点格挡。','Gain # Block.'],
  ['Draw','draw',0,0,'抽 # 张牌。','Draw # cards.'],
  ['Energy','energy',0,0,'获得 # 点能量。','Gain # Energy.']
 ];
 const rules={
  none:{label:'基础效果'},
  execute:{
   label:'斩杀 · 回能抽牌',zh:'斩杀时获得 1 点能量，抽 1 张牌。',en:'On kill, gain 1 Energy and draw 1 card.',
   code:{postConditionSummary:'斩杀后回复 1 点能量并抽 1 张牌',
    postCode:'if (lastDamage?.WasTargetKilled == true) {\n    await PlayerCmd.GainEnergy(1m, Owner);\n    await CardPileCmd.Draw(choiceContext, 1m, Owner);\n}'}
  },
  exposed:{
   label:'易伤 · 金光护盾',zh:'若目标有易伤，获得 4 点格挡。',en:'If the target is Vulnerable, gain 4 Block.',
   code:{preConditionMode:'glow',preConditionSummary:'场上有易伤敌人时发出金光',
    preConditionExpr:'CombatState?.HittableEnemies.Any(e => e.HasPower<VulnerablePower>()) == true',
    preCode:'bool exposed = cardPlay.Target?.HasPower<VulnerablePower>() == true;',
    postConditionSummary:'攻击易伤目标后额外获得 4 点格挡',
    postCode:'if (exposed) await CreatureCmd.GainBlock(Owner.Creature, 4m, ValueProp.Move, cardPlay);'}
  }
 };
 const row=(key,label,value,up,limit)=>`<span>${label}</span>
  <input id="fast${key}" type="number" required min="0" max="${limit}" value="${value}" aria-label="${label}基础值">
  <input id="fast${key}Up" type="number" required min="${-limit}" max="${limit}" value="${up}" aria-label="${label}升级增量">
  <output id="fast${key}Final"></output>`;
 $('#fastOpen').onclick=()=>{
  openDialog('极速造卡',`<form id="fastCard" novalidate>
   <div class="fastColumns">
    <div>
     <div class="row fastPair">
      <label class="grow"><span>卡名</span><input id="fastName" maxlength="32" required value="晨光一闪" autofocus></label>
      <label class="grow"><span>机制</span><select id="fastPreset">${Object.entries(rules).map(([k,v])=>option(k,v.label,k==='none')).join('')}</select></label>
     </div>
     <div class="fastGrid">
      <small>效果</small><small>基础值</small><small>升级增量</small><small>升级后</small>
      ${row('Cost','费用',1,0,9)}
      ${stats.map(([key,op,base,up])=>row(key,ops[op],base,up,op==='damage'||op==='block'?999:99)).join('')}
     </div>
     <p id="fastHint" class="hint" role="status"></p>
    </div>
    <div class="fastStage">
     <div class="row compact"><button type="button" class="tab" id="fastBase">普通</button><button type="button" class="tab" id="fastUp">升级 +</button></div>
     <div id="fastPreview">
      <div class="fastCost"></div><h3></h3>
      <div class="fastEmblem"><span></span></div>
      <strong></strong><div class="fastRules"></div>
     </div>
    </div>
   </div>
   <div class="row between fastActions"><small>本地生成 · 0 Token · 仅添加到当前工程，按 Ctrl+S 保存</small><button class="primary" type="submit" id="fastAdd">${icon('plus')}加到画面</button></div>
  </form>`);
  const form=$('#fastCard'),name=$('#fastName'),preset=$('#fastPreset'),preview=$('#fastPreview');
  let upgraded=false;
  function update(){
   const item=blank('card'),rule=rules[preset.value];
   const zh=[],en=[];
   function read(key){
    const base=$('#fast'+key),delta=$('#fast'+key+'Up'),amount=Number(base.value);
    if(key!=='Cost'){
     delta.disabled=base.value==='0';
     if(delta.disabled)delta.value='0'
    }
    const up=Number(delta.value),total=amount+up;
    delta.setCustomValidity(total<0||total>Number(base.max)?'升级后的数值应在 0 到 '+base.max+' 之间。':'');
    $('#fast'+key+'Final').textContent=total;
    return {amount,up}
   }
   item.zh=name.value.trim();name.setCustomValidity(item.zh?'':'请填写卡名。');
   const cost=read('Cost');
   item.cost=cost.amount;item.costUp=cost.up;
   for(const [key,op,,,cn,english] of stats){
    const values=read(key);
    if(!values.amount)continue;
    item.effects.push({...effect(op),...values,aim:op==='damage'?'enemy':'self'});
    const token='{'+vars(item).at(-1)+':diff()}';
    zh.push(cn.replace('#',token));en.push(english.replace('#',token))
   }
   const attack=item.effects.some(e=>e.op==='damage');
   item.type=attack?'Attack':'Skill';item.target=attack?'AnyEnemy':'Self';
   const warning=!item.effects.length?'至少添加一种效果。':!attack&&rule.code?'斩杀和易伤机制需要伤害。':'';
   preset.setCustomValidity(warning);
   if(rule.code){
    Object.assign(item,rule.code);
    zh.push(rule.zh);en.push(rule.en)
   }
   item.desc=zh.join('\n');item.descEn=en.join('\n');
   const hint=$('#fastHint');
   hint.classList.toggle('red',Boolean(warning));
   hint.textContent=warning||rule.code?.preConditionSummary||'伤害为 0 时自动生成技能牌。基础值为 0 的效果不加入卡牌。';
   $('#fastBase').setAttribute('aria-pressed',String(!upgraded));
   $('#fastUp').setAttribute('aria-pressed',String(upgraded));
   preview.classList.toggle('fastPlus',upgraded);
   preview.querySelector('.fastCost').textContent=item.cost+(upgraded?item.costUp:0);
   preview.querySelector('h3').textContent=item.zh+(upgraded?'+':'');
   preview.querySelector('strong').textContent=labelFor(item.type)+' · '+labelFor(item.target);
   const values=vars(item);
   preview.querySelector('.fastRules').innerHTML=H(item.desc).replace(/\{(\w+):diff\(\)\}/g,(_,v)=>'<b>'+varNumber(item.effects[values.indexOf(v)],upgraded)+'</b>');
   return item
  }
  form.oninput=update;
  $('#fastBase').onclick=()=>{upgraded=false;update()};
  $('#fastUp').onclick=()=>{upgraded=true;update()};
  form.onsubmit=e=>{
   e.preventDefault();
   const item=update();
   if(!form.reportValidity())return;
   modal.close();append(item);say('已添加「'+item.zh+'」，尚未保存')
  };
  update();name.select()
 }
})();
