using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GameValueEditor.ModuleSdk;
using GameValueEditor.Modules.GuajiFumo;

internal static class IsolatedRestart
{
    internal static void Run(GameSession original,string output)
    {
        Directory.CreateDirectory(output);var saves=Path.Combine(output,"SavesDir");Directory.CreateDirectory(saves);
        File.Copy(Path.Combine(Path.GetDirectoryName(original.ExecutablePath)!,"SavesDir","save.json"),Path.Combine(saves,"save.json"),false);
        var deskName="gve-fumo-test-"+Guid.NewGuid().ToString("N");
        var desk=CreateDesktopW(deskName,IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
        if(desk==IntPtr.Zero)throw new Exception("Cannot create isolated test desktop");
        GameSession? active=null;
        try{
            active=Launch(original.ExecutablePath,output,deskName);
            Enter(active);
            var context=Context(active);var client=new GuajiClient();var before=client.Read(context);
            var silver=before.Rows.Single(r=>r.Editor=="resources"&&r.Id=="copper");
            var blood=before.Rows.Single(r=>r.Editor=="inventory"&&r.Id=="blood");
            var zero=before.Rows.First(r=>r.Editor=="inventory"&&!r.HasQuantity);
            var hero=before.Rows.First(r=>r.Editor=="characters"&&r.Field=="bonusHp");
            var cases=new[]{silver,before.Rows.Single(r=>r.Editor=="resources"&&r.Id=="supplies"),blood,zero,hero};
            var targets=cases.ToDictionary(r=>r.FieldKey,r=>r.Field=="bonusHp"?"1.125":r==zero?"1":r.Maximum);
            var adapter=new GuajiFumoGameAdapter();
            foreach(var row in cases)adapter.WriteField(context,row.FieldKey,targets[row.FieldKey]);
            Thread.Sleep(1000);
            var ui=Control(active,"(()=>({title:document.body.innerText.includes('伏魔营'),sample:document.body.innerText.slice(0,240)}))()");
            Console.WriteLine(JsonSerializer.Serialize(new{phase="isolated-consumer",ui}));
            Quit(active);active=null;
            active=Launch(original.ExecutablePath,output,deskName);Enter(active);
            var after=client.Read(Context(active));
            foreach(var row in cases){var got=after.Rows.Single(r=>r.FieldKey==row.FieldKey);if(got.Value!=targets[row.FieldKey]||got.SavedValue!=targets[row.FieldKey])throw new Exception("Restart persistence mismatch: "+row.Name);}
            Console.WriteLine(JsonSerializer.Serialize(new{phase="isolated-restart",verified=cases.Select(r=>r.Name),values=cases.Select(r=>targets[r.FieldKey]),originalGameRestarted=false,portFree=RuntimeBridge.Listener(9229).IsFree}));
        }finally{
            if(active is not null)Quit(active);
            CloseDesktop(desk);
        }
    }
    private static GameProcessContext Context(GameSession session){using var p=Process.GetProcessById(session.ProcessId);return new(p.Id,p.ProcessName,session.ExecutablePath,p.StartTime.ToUniversalTime());}
    private static GameSession Launch(string exe,string root,string desktop)
    {
        var env=Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().ToDictionary(e=>(string)e.Key,e=>(string?)e.Value??"",StringComparer.OrdinalIgnoreCase);
        env["PORTABLE_EXECUTABLE_DIR"]=root;
        var environment=string.Join('\0',env.OrderBy(e=>e.Key,StringComparer.OrdinalIgnoreCase).Select(e=>e.Key+"="+e.Value))+"\0\0";
        var block=Marshal.StringToHGlobalUni(environment);
        var startup=new StartupInfo{Size=Marshal.SizeOf<StartupInfo>(),Desktop=desktop};
        ProcessInfo info;
        try{if(!CreateProcessW(exe,new StringBuilder('"'+exe+"\" --user-data-dir=\""+Path.Combine(root,"profile")+"\""),IntPtr.Zero,IntPtr.Zero,false,0x400,block,Path.GetDirectoryName(exe)!,ref startup,out info))throw new Exception("Isolated game launch failed: "+Marshal.GetLastWin32Error());}
        finally{Marshal.FreeHGlobal(block);}
        CloseHandle(info.Thread);CloseHandle(info.Process);
        for(var i=0;i<100;i++){
            Thread.Sleep(100);
            try{using var p=Process.GetProcessById((int)info.ProcessId);var result=OriginalGameSession.Resolve(new(p.Id,p.ProcessName,exe,p.StartTime.ToUniversalTime()));
                if(NativeRuntimeActivation.Available(result)){Thread.Sleep(2500);return result;}}
            catch(ArgumentException){}
        }
        throw new Exception("Isolated startup timeout");
    }
    private static void Enter(GameSession session)
    {
        var result=Control(session,"(()=>{const b=[...document.querySelectorAll('button')].find(b=>b.innerText.includes('继续江湖'));if(!b)return {entered:false,buttons:[...document.querySelectorAll('button')].map(b=>b.innerText).slice(0,15)};b.click();return {entered:true}})()");
        if(!result.GetProperty("entered").GetBoolean())throw new Exception("Isolated continue action unavailable: "+result.GetRawText());
        Thread.Sleep(1200);
    }
    private static JsonElement Control(GameSession session,string expression)
    {
        if(!session.ProfilePath.Contains("profile",StringComparison.Ordinal)||!OriginalGameSession.CommandLine(Process.GetProcessById(session.ProcessId)).Contains("--user-data-dir="))throw new Exception("Not an isolated test instance");
        using var bridge=RuntimeBridge.Connect(session);
        var script="process.mainModule.require('electron').BrowserWindow.getAllWindows()[0].webContents.executeJavaScript("+JsonSerializer.Serialize(expression)+")";
        return GuajiClient.Send(bridge.Uri,JsonSerializer.Serialize(new{id=91,method="Runtime.evaluate",@params=new{expression=script,returnByValue=true,awaitPromise=true}}),91).GetAwaiter().GetResult();
    }
    private static void Quit(GameSession session)
    {
        // The guard prevents this helper ever closing the user's normal instance.
        using var p=Process.GetProcessById(session.ProcessId);
        if(!OriginalGameSession.CommandLine(p).Contains("--user-data-dir="+"\""+session.ProfilePath+"\""))throw new Exception("Cannot quit non-fixture game");
        using(var bridge=RuntimeBridge.Connect(session)){
            var expression="(()=>{setTimeout(()=>process.mainModule.require('electron').app.quit(),1000);return {scheduled:true}})()";
            _=GuajiClient.Send(bridge.Uri,JsonSerializer.Serialize(new{id=92,method="Runtime.evaluate",@params=new{expression,returnByValue=true}}),92).GetAwaiter().GetResult();bridge.Finish();
        }
        if(!p.WaitForExit(10000))throw new Exception("Isolated game did not exit normally");
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]private struct StartupInfo{public int Size;public string? Reserved,Desktop,Title;public int X,Y,XSize,YSize,XCount,YCount,Fill,Flags;public short Show,Reserved2;public IntPtr Reserved3,Input,Output,Error;}
    [StructLayout(LayoutKind.Sequential)]private struct ProcessInfo{public IntPtr Process,Thread;public uint ProcessId,ThreadId;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]private static extern IntPtr CreateDesktopW(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll")]private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]private static extern bool CreateProcessW(string application,StringBuilder command,IntPtr processSecurity,IntPtr threadSecurity,bool inherit,uint flags,IntPtr environment,string directory,ref StartupInfo startup,out ProcessInfo process);
    [DllImport("kernel32.dll")]private static extern bool CloseHandle(IntPtr handle);
}
