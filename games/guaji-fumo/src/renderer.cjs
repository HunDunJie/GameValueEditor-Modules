function rendererOp(b, input) {
  let phase='not-executed';
  try {
  const fail=code=>{throw Error(code)};
  if(!b?.active()||!b.get||!b.change||!b.save||!b.parse) fail('GAME_NOT_LOADED');
  const state=b.get(),slot=b.slot(),storage=b.storage();
  if(state?.version!==1||storage.kind!=='desktop'||!Number.isInteger(slot)||slot<0||slot>2) fail('STATE_CHANGED');
  const saved=JSON.parse(storage.read()); if(saved?.version!==1) fail('SAVE_UNAVAILABLE');
  const rows=[], materialKeys=['wood','stone','iron'];
  const nonnegativeInteger=n=>Number.isSafeInteger(n)&&n>=0;
  const total=res=>materialKeys.reduce((sum,key)=>sum+BigInt(res[key]),0n);
  const quantityMax=b.quantityMax, progressMax=b.progressMax;
  if((input.caps.Resources||input.caps.Inventory)&&!nonnegativeInteger(quantityMax)) fail('QUANTITY_LIMIT_CHANGED');
  const add=(editor,id,field,name,category,value,stored,minimum,maximum,integer=true)=>{
    stored??=0;
    const valid=typeof value==='bigint'||(integer?nonnegativeInteger(value):Number.isFinite(value)&&value>=0);
    rows.push({editor,id,field,name,category,value:String(value),savedValue:String(stored),
      minimum:String(minimum),maximum:String(maximum),integer,canWrite:valid&&value>=minimum&&value<=maximum,
      status:valid?(value===stored?'已保存':'等待游戏自动保存'):'数值结构异常'});
  };
  if(input.caps.Resources) {
    if(!nonnegativeInteger(state.res?.copper)||typeof b.spend!=='function'||
      !materialKeys.every(key=>nonnegativeInteger(state.res[key])&&nonnegativeInteger(saved.res?.[key]))) fail('RESOURCE_TYPE_CHANGED');
    add('resources','copper','quantity','银两','资源',state.res.copper,saved.res?.copper,0,quantityMax);
    add('resources','supplies','quantity','物资','资源',total(state.res),total(saved.res),0n,BigInt(quantityMax)*BigInt(materialKeys.length));
  }
  if(input.caps.Inventory) {
    const defs=b.items;
    if(!Array.isArray(defs)||defs.length<5||new Set(defs.map(x=>x.id)).size!==defs.length||!defs.some(x=>x.id==='blood'&&x.name==='妖魂')) fail('ITEM_DEFINITIONS_CHANGED');
    for(const item of defs) {
      if(typeof item.id!=='string'||typeof item.name!=='string'||typeof item.type!=='string') fail('ITEM_TYPE_CHANGED');
      add('inventory',item.id,'quantity',item.name,item.type,state.bag[item.id]??0,saved.bag?.[item.id],0,quantityMax);
    }
    for(const id of Object.keys(state.bag)) if(!defs.some(x=>x.id===id)) {
      add('inventory',id,'quantity',id,'未识别物品',state.bag[id],saved.bag?.[id],0,quantityMax);rows.at(-1).canWrite=false;
    }
  }
  if(input.caps.Characters) {
    if(!Array.isArray(state.heroes)||!Array.isArray(b.heroes)||!nonnegativeInteger(b.realmMax)||
      !Number.isFinite(progressMax)||progressMax<0) fail('HERO_TYPE_CHANGED');
    const fields=[['level','等级',1,60],['exp','经验',0,progressMax,false],['realm','境界',0,b.realmMax],
      ['cult','修为',0,progressMax,false],['bonusHp','额外气血',0,progressMax,false],['skillLv','招式等级',1,50],['ultLv','绝技等级',1,50]];
    for(const hero of state.heroes) {
      const def=b.heroes.find(x=>x.id===hero.id);if(!def||typeof def.name!=='string') fail('HERO_DEFINITION_CHANGED');
      const old=saved.heroes?.find(x=>x.id===hero.id);
      for(const [field,name,min,max,integer] of fields) add('characters',hero.id,field,name,def.name,hero[field],old?.[field],min,max,integer);
    }
  }
  if(input.operation==='read') return {ok:true,slot,rows};
  const row=rows.find(x=>x.editor===input.editor&&x.id===input.id&&x.field===input.field);
  if(!row?.canWrite||typeof input.target!=='string') fail('FIELD_OR_RANGE_INVALID');
  const isSupplies=row.editor==='resources'&&row.id==='supplies';
  const raw=input.target.trim();
  let target;
  if(row.integer){
    if(!/^[+-]?\d+$/.test(raw)) fail('FIELD_OR_RANGE_INVALID');
    const exact=BigInt(raw);
    if(exact<BigInt(row.minimum)||exact>BigInt(row.maximum)) fail('FIELD_OR_RANGE_INVALID');
    target=isSupplies?exact:Number(exact);
  }else{
    if(!/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?$/.test(raw)) fail('FIELD_OR_RANGE_INVALID');
    target=Number(raw);
    if(!Number.isFinite(target)||target<Number(row.minimum)||target>Number(row.maximum)) fail('FIELD_OR_RANGE_INVALID');
  }
  const targetText=String(target);
  if(input.expectedSlot!==undefined&&input.expectedSlot!==slot) fail('SAVE_SLOT_CHANGED');
  if(input.expected!==undefined&&input.expected!==row.value) fail('VALUE_CHANGED_REFRESH');
  if(targetText===row.value) return {ok:true,slot,unchanged:true,before:row.value,value:row.value,saved:false,rows};
  const getPath=obj=>input.editor==='resources'?obj.res:input.editor==='inventory'?obj.bag:obj.heroes.find(x=>x.id===input.id);
  const leaf=input.editor==='characters'?input.field:input.id;
  const valueOf=obj=>isSupplies?total(obj.res):(getPath(obj)[leaf]??0);
  const assignSupplies=res=>{
    let remaining=target-total(res);
    const cap=BigInt(quantityMax);
    if(remaining>=0n){
      for(const key of materialKeys){
        const room=cap-BigInt(res[key]);
        const amount=remaining<room?remaining:room;
        res[key]+=Number(amount);
        remaining-=amount;
      }
      if(remaining!==0n) fail('RESOURCE_TYPE_CHANGED');
    }else{
      // The game spends wood, then stone, then iron. Keep each call in its exact integer range.
      if(cap===0n) fail('RESOURCE_SPEND_REJECTED');
      while(remaining<0n){
        const amount=-remaining<cap?-remaining:cap;
        if(!b.spend(res,Number(amount))) fail('RESOURCE_SPEND_REJECTED');
        remaining+=amount;
      }
    }
  };
  const assign=obj=>{
    if(isSupplies) assignSupplies(obj.res);
    else getPath(obj)[leaf]=target;
    if(input.editor==='inventory'&&target===0)delete obj.bag[input.id];
  };
  const candidate=structuredClone(state);assign(candidate);
  const normalizedBefore=b.parse(JSON.stringify(state)),normalizedAfter=b.parse(JSON.stringify(candidate));
  if(!normalizedBefore||!normalizedAfter||valueOf(normalizedAfter)!==target) fail('GAME_VALIDATION_REJECTED');
  const normalizedExpected=structuredClone(normalizedBefore);assign(normalizedExpected);
  if(JSON.stringify(normalizedExpected)!==JSON.stringify(normalizedAfter)) fail('RELATED_FIELDS_WOULD_CHANGE');
  if(input.operation==='prepare')return {ok:true,slot,before:row.value,value:targetText,unchanged:false};
  const diffs=(a,z,p='',out=[])=>{
    if(Object.is(a,z))return out;
    if(a&&z&&typeof a==='object'&&typeof z==='object'&&Array.isArray(a)===Array.isArray(z)){
      for(const k of new Set([...Object.keys(a),...Object.keys(z)]))diffs(a[k],z[k],p?`${p}.${k}`:k,out);
    }else out.push(p);return out;
  };
  const path=input.editor==='resources'?`res.${input.id}`:input.editor==='inventory'?`bag.${input.id}`:`heroes.${state.heroes.findIndex(x=>x.id===input.id)}.${input.field}`;
  phase='uncertain';b.change(assign);
  const after=b.get(),differences=diffs(state,after);
  const validDiff=isSupplies?differences.length>0&&differences.every(p=>materialKeys.some(key=>'res.'+key===p))&&total(after.res)===target:differences.length===1&&differences[0]===path;
  if(!validDiff)return {ok:false,stage:'uncertain',code:'UNEXPECTED_GAME_UPDATE',differences};
  if(!b.save())return {ok:false,stage:'uncertain',code:'GAME_SAVE_FAILED'};
  const persisted=JSON.parse(b.storage().read()),value=valueOf(b.get());
  if(value!==target||valueOf(persisted)!==target)return {ok:false,stage:'uncertain',code:'SAVE_READBACK_FAILED'};
  const savedDiff=diffs(b.get(),persisted);
  if(savedDiff.length)return {ok:false,stage:'uncertain',code:'SAVE_CONTENT_MISMATCH',differences:savedDiff};
  return {ok:true,slot,before:row.value,value:targetText,saved:true,differences,counts:{items:Object.keys(after.bag).length,equipment:after.equips.length,heroes:after.heroes.length}};
  } catch(error) {return {ok:false,stage:phase,code:/^[A-Z_]+$/.test(error.message)?error.message:'RENDERER_OPERATION_UNCONFIRMED'};}
}
