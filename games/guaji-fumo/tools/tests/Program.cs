using System.Diagnostics;
using System.Text.Json;
using GameValueEditor.ModuleSdk;
using GameValueEditor.Modules.GuajiFumo;

if(args[0]=="--install-local") {LocalPackage.Install(args[1],args[2]);return;}
var targetId = int.Parse(args[1]);
using var target = Process.GetProcessById(targetId);
var context = new GameProcessContext(target.Id, target.ProcessName, target.MainModule!.FileName!, target.StartTime.ToUniversalTime());
var session = OriginalGameSession.Resolve(context);
if(args[0]=="--packaged-read") {
    using var registry=new GameValueEditor.Services.Adapters.GameAdapterRegistry(args[2]);
    if(registry.LoadErrors.Count>0)throw new Exception(string.Join(";",registry.LoadErrors));
    var adapter=registry.FindById("game.guaji-fumo")??throw new Exception("Packaged adapter missing");
    if(!adapter.Supports(context,new("","","","")))throw new Exception("Packaged adapter rejected compatible missing fingerprints");
    foreach(var pair in new[]{("resources","copper"),("resources","supplies"),("inventory","blood")}){
        var value=adapter.ReadField(context,ModuleFieldKey.Create("game.guaji-fumo."+pair.Item1,pair.Item2,"quantity"));
        Console.WriteLine(JsonSerializer.Serialize(new{packaged=true,item=pair.Item2,value=value.DisplayValue}));
    }
    Console.WriteLine(JsonSerializer.Serialize(new{portFree=RuntimeBridge.Listener(9229).IsFree}));return;
}
if(args[0]=="--tests") {ContractTests.Run(context,session);UiTests.Run(args[2]);return;}
if(args[0]=="--isolated") {IsolatedRestart.Run(session,args[2]);return;}
if (args[0] == "--check-entry")
{
    Console.WriteLine(JsonSerializer.Serialize(new {available=NativeRuntimeActivation.Available(session), portFree=RuntimeBridge.Listener(9229).IsFree})); return;
}
if (args[0] == "--transport")
{
    using var bridge=RuntimeBridge.Connect(session);
    var result=GuajiClient.Send(bridge.Uri,JsonSerializer.Serialize(new {id=1,method="Runtime.evaluate",@params=new {expression="({pid:process.pid,electron:process.versions.electron,node:process.versions.node})",returnByValue=true}}),1).GetAwaiter().GetResult();
    Console.WriteLine(result.GetRawText()); bridge.Finish(); Console.WriteLine(JsonSerializer.Serialize(new {cleanup=bridge.Warning=="",portFree=RuntimeBridge.Listener(9229).IsFree}));
}
if(args[0]=="--contract") Console.WriteLine(JsonSerializer.Serialize(SyntaxContract.Read(session.ArchivePath)));
if(args[0]=="--read") {
    var read=new GuajiClient().Read(context);
    Console.WriteLine(JsonSerializer.Serialize(new {slot=read.Slot, counts=read.Rows.GroupBy(r=>r.Editor).ToDictionary(g=>g.Key,g=>g.Count()),
        values=read.Rows.Where(r=>r.Id is "copper" or "blood").Select(r=>new{r.Name,r.Value,r.SavedValue}),
        heroes=read.Rows.Where(r=>r.Editor=="characters").Select(r=>r.Category).Distinct(),portFree=RuntimeBridge.Listener(9229).IsFree}));
}
if(args[0]=="--live-smoke") {
    var adapter=new GuajiFumoGameAdapter();
    var client=new GuajiClient();
    var read=client.Read(context);
    var cases=new[]{read.Rows.Single(r=>r.Editor=="resources"&&r.Id=="copper"),read.Rows.Single(r=>r.Editor=="inventory"&&r.Id=="blood"),
        read.Rows.First(r=>r.Editor=="characters"&&r.Field=="bonusHp")};
    foreach(var row in cases){
        var original=long.Parse(adapter.ReadField(context,row.FieldKey).DisplayValue);
        var confirmed=false;
        try {
            var result=adapter.WriteField(context,row.FieldKey,(original+1).ToString());confirmed=true;
            Thread.Sleep(1300);
            var actual=long.Parse(adapter.ReadField(context,row.FieldKey).DisplayValue);
            if(actual!=original+1)throw new Exception("Small test readback changed unexpectedly");
            Console.WriteLine(JsonSerializer.Serialize(new{editor=row.Editor,item=row.Name,before=original,after=actual,saved=result.Status}));
        }finally{
            if(confirmed){
                var current=long.Parse(adapter.ReadField(context,row.FieldKey).DisplayValue);
                if(current<original+1)throw new Exception("Test delta cannot be identified safely");
                adapter.WriteField(context,row.FieldKey,(current-1).ToString());
                var restored=long.Parse(adapter.ReadField(context,row.FieldKey).DisplayValue);
                if(restored!=current-1)throw new Exception("Restore readback mismatch");
                Console.WriteLine(JsonSerializer.Serialize(new{editor=row.Editor,restored}));
            }
        }
    }
    Console.WriteLine(JsonSerializer.Serialize(new{finished=true,portFree=RuntimeBridge.Listener(9229).IsFree}));
}
if(args[0]=="--dom") {
    using var bridge=RuntimeBridge.Connect(session);
    var js="(()=>[...document.querySelectorAll('[title],img[alt]')].filter(e=>/银两|妖魂/.test((e.getAttribute('title')||'')+' '+(e.getAttribute('alt')||''))).slice(0,10).map(e=>({title:e.getAttribute('title'),alt:e.getAttribute('alt'),text:e.parentElement.innerText.slice(0,160)})))()";
    var expression="process.mainModule.require('electron').BrowserWindow.getAllWindows()[0].webContents.executeJavaScript("+JsonSerializer.Serialize(js)+")";
    Console.WriteLine(GuajiClient.Send(bridge.Uri,JsonSerializer.Serialize(new{id=9,method="Runtime.evaluate",@params=new{expression,returnByValue=true,awaitPromise=true}}),9).GetAwaiter().GetResult().GetRawText());
}
