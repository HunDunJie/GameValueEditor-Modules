using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using GameValueEditor.ModuleSdk;

namespace GameValueEditor.Modules.GuajiFumo;

internal sealed record GameSession(int ProcessId, long StartTicks, string ExecutablePath, string ArchivePath, string ProfilePath);
internal static partial class OriginalGameSession
{
    internal static GameSession Resolve(GameProcessContext context, bool requireInterface = false)
    {
        using var selected = Process.GetProcessById(context.ProcessId);
        if (selected.StartTime.ToUniversalTime().Ticks != context.StartTimeUtc.ToUniversalTime().Ticks ||
            !string.Equals(selected.MainModule?.FileName, context.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("游戏实例已改变，请重新连接。");
        var parents = Parents();
        var rootId = selected.Id;
        for (var depth = 0; depth < 8 && parents.TryGetValue(rootId, out var parentId) && parentId != 0; depth++)
        {
            using var parent = Process.GetProcessById(parentId);
            if (!string.Equals(parent.MainModule?.FileName, context.ExecutablePath, StringComparison.OrdinalIgnoreCase)) break;
            rootId = parentId;
        }
        using var main = Process.GetProcessById(rootId);
        if (Regex.IsMatch(CommandLine(main), @"(?:^|\s)--type=")) throw new InvalidOperationException("无法确认游戏主进程。");
        var archive = Path.Combine(Path.GetDirectoryName(context.ExecutablePath)!, "resources", "app.asar");
        var package = GameArchive.Read(archive, "package.json");
        using var json = System.Text.Json.JsonDocument.Parse(package);
        if (json.RootElement.GetProperty("build").GetProperty("appId").GetString() != "app.guajifumo")
            throw new InvalidOperationException("选中的进程不是挂机伏魔录。");
        var profileArg = Regex.Match(CommandLine(main), "(?:^|\\s)--user-data-dir=(?:\"(?<dir>[^\"]+)\"|(?<dir>[^\\s]+))");
        var profile = profileArg.Success ? Path.GetFullPath(profileArg.Groups["dir"].Value) :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), json.RootElement.GetProperty("name").GetString()!);
        var result = new GameSession(main.Id, main.StartTime.ToUniversalTime().Ticks, context.ExecutablePath, archive,profile);
        Assert(result, requireInterface); return result;
    }
    internal static void Assert(GameSession session, bool requireInterface)
    {
        using var target = Process.GetProcessById(session.ProcessId);
        if (target.StartTime.ToUniversalTime().Ticks != session.StartTicks ||
            !string.Equals(target.MainModule?.FileName, session.ExecutablePath, StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(CommandLine(target), @"(?:^|\s)--type="))
            throw new InvalidOperationException("游戏主进程或实例已改变，请重新连接。");
        if (requireInterface && !RuntimeBridge.Listener(9229).IsOwnedBy(session.ProcessId))
            throw new InvalidOperationException("游戏接入尚未确认。");
    }
}
