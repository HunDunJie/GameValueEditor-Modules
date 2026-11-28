using System.Diagnostics;
using System.Text.RegularExpressions;
using GameValueEditor.ModuleSdk;
using GameValueEditor.Modules.GuajiFumo;

internal static class ContractTests
{
    internal static void Run(GameProcessContext context,GameSession session)
    {
        var count=0;void Check(bool ok){count++;if(!ok)throw new Exception("Semantic compatibility test failed: "+count);}
        void Reject(Action call){try{call();}catch{count++;return;}throw new Exception("Changed contract accepted");}
        var adapter=new GuajiFumoGameAdapter();
        var before=RuntimeBridge.Listener(9229);
        Check(adapter.Supports(context,new("changed","changed","","")));
        Check(adapter.Supports(context,new("","","","")));
        Check(!adapter.Supports(context with{StartTimeUtc=context.StartTimeUtc.AddSeconds(1)},new("","","","")));
        using var own=Process.GetCurrentProcess();
        Check(!adapter.Supports(new(own.Id,own.ProcessName,own.MainModule!.FileName!,own.StartTime.ToUniversalTime()),new("","","","")));
        Check(adapter.GetCompatibilityDiagnostics(context,new("","","","")).All(d=>!d.Message.Contains(session.ExecutablePath)));
        Check(RuntimeBridge.Listener(9229)==before);
        var proof=SyntaxContract.Read(session.ArchivePath);var source=GameArchive.Read(session.ArchivePath,proof.Entry);
        var changed=SyntaxContract.Analyze("/*small build change*/\n"+source);
        Check(changed.Resources&&changed.Inventory&&changed.Characters&&changed.SourceHash!=proof.SourceHash);
        var renamed=Regex.Replace(source,@"\b"+proof.Getter+@"\b","gveRenamedGetter");
        Check(SyntaxContract.Analyze(renamed).Getter=="gveRenamedGetter");
        var inventoryOff=SyntaxContract.Analyze(source.Replace("id:`blood`,name:`妖魂`","id:`blood`,name:`改名物品`"));
        Check(!inventoryOff.Inventory&&inventoryOff.Resources&&inventoryOff.Characters);
        var charactersOff=SyntaxContract.Analyze(source.Replace(".level,1,60)",".level,1,61)"));
        Check(!charactersOff.Characters&&charactersOff.Resources&&charactersOff.Inventory);
        var resourcesOff=SyntaxContract.Analyze(source.Replace("e[t]-=r,n-=r","e[t]-=r,n-=r+1"));
        Check(!resourcesOff.Resources&&resourcesOff.Inventory&&resourcesOff.Characters);
        Reject(()=>SyntaxContract.Analyze(source.Replace("JSON.stringify("+proof.State+")","JSON.stringify({})")));
        Reject(()=>SyntaxContract.Analyze(source+"function duplicateUpdater(e){let t=structuredClone("+proof.State+");}"));
        Reject(()=>SyntaxContract.Analyze(source.Replace("function "+proof.Change+"(e)","function "+proof.Change+"(e,x)")));
        Reject(()=>SyntaxContract.Analyze(source.Replace("Math.floor(e.res[t])","Number(e.res[t])")));
        Console.WriteLine($"Semantic compatibility: {count} checks passed; diagnostics left endpoint state unchanged.");
    }
}
