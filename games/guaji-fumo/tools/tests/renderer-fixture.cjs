const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const [sourceFile,saveFile]=process.argv.slice(2);
let source=fs.readFileSync(sourceFile,'utf8').replaceAll('import.meta','({url:"file:///fixture/game.js"})');source=source.slice(0,source.lastIndexOf('var tB=document.getElementById'));
const ctx={console:{log(){},warn(){},error(){}},structuredClone,TextEncoder,TextDecoder,URL,URLSearchParams,performance,queueMicrotask,setTimeout(){return 1},clearTimeout(){},setInterval(){return 1},clearInterval(){}};
vm.createContext(ctx);vm.runInContext(source,ctx,{timeout:10000});
const original=fs.readFileSync(saveFile,'utf8');ctx.seed=original;ctx.window={};
vm.runInContext('wh=true;Ch=ug(seed);globalThis.fixture={get:K,change:q,save:G,parse:ug,active:()=>wh,items:vs,heroes:Vo,realmMax:Go,quantityMax:Zl,progressMax:rg,spend:ql,storage:()=>Ih(),slot:()=>Mh};globalThis.reset=()=>{Ch=ug(seed);globalThis.saved=JSON.stringify(Ch);Ih=()=>({kind:"desktop",read:()=>saved,write:s=>{saved=s}})};',ctx);
vm.runInContext(fs.readFileSync(new URL('../../src/renderer.cjs','file:///'+__filename.replaceAll('\\','/')),'utf8'),ctx);
let checks=0;const run=input=>{ctx.input={...input,caps:{Resources:true,Inventory:true,Characters:true}};return vm.runInContext('rendererOp(fixture,input)',ctx)};
vm.runInContext('reset()',ctx);const rows=run({operation:'read'}).rows;
let applied=0;
for(const row of rows){
 vm.runInContext('reset()',ctx);
 const current=Number(row.value),target=String(current<Number(row.maximum)?current+1:current-1);
 const r=run({operation:'apply',editor:row.editor,id:row.id,field:row.field,target});
 assert(r.ok);assert.equal(r.value,target);assert(r.saved);applied++;checks++;
}
const silver=rows.find(r=>r.id==='copper'),supplies=rows.find(r=>r.id==='supplies'),blood=rows.find(r=>r.id==='blood');
const hero=field=>rows.find(r=>r.editor==='characters'&&r.field===field);
const write=(row,target)=>run({editor:row.editor,id:row.id,field:row.field,target,operation:'apply'});
const verifyWrite=(row,target)=>{
 const result=write(row,target);
 assert(result.ok,JSON.stringify(result));assert.equal(result.value,target);assert(result.saved);
 const after=run({operation:'read'}).rows.find(r=>r.editor===row.editor&&r.id===row.id&&r.field===row.field);
 assert.equal(after.value,target);assert.equal(after.savedValue,target);checks++;
};
const max='9007199254740991',suppliesMax='27021597764222973';
for(const row of [silver,blood,hero('exp'),hero('cult'),hero('bonusHp')]){
 vm.runInContext('reset()',ctx);assert.equal(row.maximum,max);verifyWrite(row,max);
}
assert.equal(supplies.maximum,suppliesMax);
vm.runInContext('reset()',ctx);
verifyWrite(supplies,suppliesMax);
assert(vm.runInContext('["wood","stone","iron"].every(k=>Ch.res[k]===Zl)',ctx));
verifyWrite(supplies,'27021597764222971');
assert(vm.runInContext('Ch.res.wood===Zl-2&&Ch.res.stone===Zl&&Ch.res.iron===Zl',ctx));
verifyWrite(supplies,'0');
assert(vm.runInContext('["wood","stone","iron"].every(k=>Ch.res[k]===0)',ctx));
for(const row of [hero('exp'),hero('cult'),hero('bonusHp')]){
 vm.runInContext('reset()',ctx);verifyWrite(row,'1.125');
}
for(const [row,target] of [[silver,'-1'],[silver,'1.5'],[silver,'9007199254740992'],[blood,'9007199254740992'],
 [supplies,'27021597764222974'],[hero('level'),'61'],[hero('realm'),'50'],[hero('skillLv'),'51'],
 [hero('bonusHp'),'9007199254740992'],[{...blood,id:'__proto__'},'1']]){
 const result=write(row,target);
 assert.equal(result.ok,false);assert.equal(result.code,'FIELD_OR_RANGE_INVALID');assert.equal(result.stage,'not-executed');checks++;
}
vm.runInContext('reset()',ctx);verifyWrite(blood,'0');
const same=write(silver,silver.value);assert(same.unchanged&&!same.saved);checks++;
console.log(JSON.stringify({checks,rows:rows.length,applied,maximums:{quantity:max,supplies:suppliesMax},fractionalProgress:true,actualGameLoader:true,originalFileWritten:false}));
