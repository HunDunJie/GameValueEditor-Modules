using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using GameValueEditor.Services.Adapters;

internal static class LocalPackage
{
    internal static void Install(string archivePath,string root)
    {
        using var zip=ZipFile.OpenRead(archivePath);
        var entries=zip.Entries.Select(e=>e.FullName).Order().ToArray();
        if(!entries.SequenceEqual(new[]{"GameValueEditor.Modules.GuajiFumo.dll","module.json"}.Order()))throw new Exception("Unexpected local package contents");
        using var manifestStream=zip.GetEntry("module.json")!.Open();
        var manifest=JsonSerializer.Deserialize<InstalledModuleManifest>(manifestStream,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
        if(manifest.Id!="game.guaji-fumo"||!Version.TryParse(manifest.Version,out var version)||manifest.HostApiVersion!=8||!manifest.SupportsUnlistedBuildValidation)throw new Exception("Unexpected module identity");
        var assembly=typeof(GameModuleCatalogService).Assembly;
        var flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var lockType=assembly.GetType("GameValueEditor.Updates.ModuleMutationLock")!;
        using var lease=(IDisposable)lockType.GetMethod("Acquire",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(null,[root])!;
        var storeType=assembly.GetType("GameValueEditor.Services.Adapters.ModuleStateStore")!;
        var store=Activator.CreateInstance(storeType,flags,null,[root],null)!;
        var transactionType=assembly.GetType("GameValueEditor.Services.Adapters.ModuleInstallTransaction")!;
        var transaction=Activator.CreateInstance(transactionType,flags,null,[store],null)!;
        transactionType.GetMethod("RecoverAll",flags)!.Invoke(transaction,null);
        var before=(InstalledModuleDocument)storeType.GetMethod("ReadInstalled",flags)!.Invoke(store,null)!;
        var previous=before.Modules.SingleOrDefault(m=>m.Id==manifest.Id);
        if((previous is not null&&version<=Version.Parse(previous.Version))||
            Directory.Exists(Path.Combine(root,"packages",manifest.Id,manifest.Version)))
            throw new Exception("Local package version must be new and must not overwrite existing files");
        var after=new InstalledModuleDocument{Modules=[..before.Modules.Where(m=>m.Id!=manifest.Id),new(manifest.Id,manifest.Version,DateTime.UtcNow)]};
        var dir=(string)transactionType.GetMethod("CreateDirectory",flags)!.Invoke(transaction,null)!;
        var staged=Path.Combine(dir,"staged");Directory.CreateDirectory(staged);zip.ExtractToDirectory(staged);
        transactionType.GetMethod("Commit",flags)!.Invoke(transaction,[dir,manifest.Id,manifest.Version,before,after,null,null]);
        Console.WriteLine(JsonSerializer.Serialize(new{installed=manifest.Id,manifest.Version,packageSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(archivePath))),previousModules=before.Modules.Count,currentModules=after.Modules.Count}));
    }
}
