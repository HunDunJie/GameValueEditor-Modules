async function guajiRuntime(config) {
  const req=process.mainModule.require.bind(process.mainModule),path=req('node:path'),crypto=req('node:crypto'),fs=req('node:fs');
  const {fileURLToPath}=req('node:url'),electron=req('electron'),norm=p=>path.resolve(p).toLowerCase();
  let stage='not-executed',attached=false,breakpoint=null,debuggerApi=null;
  const nonce='__gve_fumo_'+crypto.randomUUID().replaceAll('-',''),proof=config.contract;
  const failure=code=>{throw Error(code)};
  try {
    if(process.pid!==config.pid||norm(process.execPath)!==norm(config.exe)||norm(electron.app.getPath('userData'))!==norm(config.profile))failure('PROCESS_IDENTITY_CHANGED');
    const expectedIndex=path.join(config.archive,'dist-desktop','index.html');
    const windows=electron.BrowserWindow.getAllWindows().filter(w=>{try{return norm(fileURLToPath(w.webContents.getURL().split(/[?#]/)[0]))===norm(expectedIndex)}catch{return false}});
    if(windows.length!==1)failure('GAME_WINDOW_AMBIGUOUS');
    debuggerApi=windows[0].webContents.debugger;if(debuggerApi.isAttached())failure('DEBUGGER_BUSY');
    debuggerApi.attach('1.3');attached=true;
    const scripts=[],onMessage=(_event,method,data)=>{if(method==='Debugger.scriptParsed')scripts.push(data)};
    debuggerApi.on('message',onMessage);
    try{await debuggerApi.sendCommand('Debugger.enable')}finally{debuggerApi.removeListener('message',onMessage)}
    const candidates=scripts.filter(s=>{try{return norm(fileURLToPath(s.url))===norm(path.join(config.archive,proof.Entry))}catch{return false}});
    if(candidates.length!==1)failure('LIVE_SCRIPT_AMBIGUOUS');
    const scriptId=candidates[0].scriptId,{scriptSource}=await debuggerApi.sendCommand('Debugger.getScriptSource',{scriptId});
    if(crypto.createHash('sha256').update(scriptSource).digest('hex').toUpperCase()!==proof.SourceHash)failure('LOADED_CODE_CHANGED_RESTART');
    const lines=scriptSource.slice(0,proof.Offset).split('\n'),start={scriptId,lineNumber:lines.length-1,columnNumber:lines.at(-1).length};
    const end={...start,columnNumber:start.columnNumber+7+proof.State.length};
    const possible=await debuggerApi.sendCommand('Debugger.getPossibleBreakpoints',{start,end,restrictToFunction:true});
    if(!possible.locations?.length)failure('STORE_ENTRY_UNAVAILABLE');
    const condition=`(globalThis[${JSON.stringify(nonce)}]={get:${proof.Getter},change:${proof.Change},save:${proof.Save},parse:${proof.Parser},active:()=>${proof.Active},items:${proof.Items},heroes:${proof.Heroes},realmMax:${proof.RealmLimit},quantityMax:${proof.QuantityLimit},progressMax:${proof.ProgressLimit},spend:${proof.MaterialSpend},storage:${proof.Storage},slot:()=>${proof.Slot}},false)`;
    breakpoint=(await debuggerApi.sendCommand('Debugger.setBreakpoint',{location:possible.locations[0],condition})).breakpointId;
    const evaluate=async expression=>{
      const reply=await debuggerApi.sendCommand('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:false,timeout:5000});
      if(reply.exceptionDetails)failure(reply.exceptionDetails.exception?.description?.match(/^Error: ([A-Z_]+)/)?.[1]??'RENDERER_OPERATION_FAILED');
      return reply.result.value;
    };
    let captured=false;
    for(let i=0;i<100;i++){
      if(await evaluate(`Boolean(globalThis[${JSON.stringify(nonce)}])`)){captured=true;break}
      await new Promise(resolve=>setTimeout(resolve,50));
    }
    if(!captured)failure('STORE_NOT_ACTIVE');
    await debuggerApi.sendCommand('Debugger.removeBreakpoint',{breakpointId:breakpoint});breakpoint=null;
    const op=async input=>evaluate(`(${rendererOp.toString()})(globalThis[${JSON.stringify(nonce)}],${JSON.stringify({...input,caps:proof})})`);
    if(config.operation==='read')return await op({operation:'read'});
    const input={...config.input,operation:'prepare'},prepare=await op(input);
    if(!prepare.ok)return prepare;
    if(prepare.unchanged)return prepare;
    const gameRoot=process.env.PORTABLE_EXECUTABLE_DIR||(process.env.PORTABLE_EXECUTABLE_FILE?path.dirname(process.env.PORTABLE_EXECUTABLE_FILE):path.dirname(process.execPath));
    const dir=path.join(gameRoot,'SavesDir'),backup=path.join(electron.app.getPath('userData'),'gve-backups',new Date().toISOString().replaceAll(':','-')+'-'+crypto.randomUUID());
    fs.mkdirSync(backup,{recursive:true});
    for(const file of fs.readdirSync(dir).filter(f=>/^save[23]?(\.bak)?\.json$/.test(f)))fs.copyFileSync(path.join(dir,file),path.join(backup,file),fs.constants.COPYFILE_EXCL);
    stage='uncertain';
    const result=await op({...input,operation:'apply',expected:prepare.before,expectedSlot:prepare.slot});
    if(result.ok)stage='confirmed';return {...result,backupCreated:true};
  }catch(error){return {ok:false,stage,code:/^[A-Z_]+$/.test(error.message)?error.message:'RUNTIME_OPERATION_UNCONFIRMED'}}
  finally{
    if(attached&&debuggerApi?.isAttached()){
      if(breakpoint)try{await debuggerApi.sendCommand('Debugger.removeBreakpoint',{breakpointId:breakpoint})}catch{}
      try{await debuggerApi.sendCommand('Runtime.evaluate',{expression:`delete globalThis[${JSON.stringify(nonce)}]`,timeout:1000})}catch{}
      try{await debuggerApi.sendCommand('Debugger.disable')}catch{}
      try{debuggerApi.detach()}catch{}
    }
  }
}
