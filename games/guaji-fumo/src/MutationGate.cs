using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace GameValueEditor.Modules.GuajiFumo;
internal sealed class MutationGate : IDisposable
{
    private readonly FileStream _lease;
    private readonly string _statePath;
    private bool _claimed;
    private MutationGate(string root, string key)
    {
        if (key.Length > 128 || !Regex.IsMatch(key, "^[A-Za-z0-9-]+$")) throw new InvalidOperationException("会话记录键无效。");
        EnsureNoLinks(root);
        Directory.CreateDirectory(root);
        EnsureNoLinks(root);
        EnsureNoLinks(Path.Combine(root, key + ".lock"));
        EnsureNoLinks(Path.Combine(root, key + ".json"));
        _lease = new(Path.Combine(root, key + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        _statePath = Path.Combine(root, key + ".json");
        try
        {
            if (File.Exists(_statePath))
            {
                if (new FileInfo(_statePath).Length > 8192) throw new InvalidOperationException("会话记录无效，已停止写入。");
                using var document = JsonDocument.Parse(File.ReadAllBytes(_statePath));
                if (document.RootElement.GetProperty("phase").GetString() is not ("confirmed" or "rejected"))
                    throw new InvalidOperationException("本游戏会话有结果不确定的操作，只允许读取；请正常重启游戏后再修改，不会自动重试。");
            }
        }
        catch { _lease.Dispose(); throw; }
    }
    internal static MutationGate Acquire(string root, string key) => new(root, key);
    internal static void EnsureNoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("会话记录目录包含链接，已拒绝写入。");
    }
    internal void Claim() { Persist("pending"); _claimed = true; }
    internal void Confirm() { Persist("confirmed"); _claimed = false; }
    internal void Reject() { Persist("rejected"); _claimed = false; }
    internal void Uncertain() { if (_claimed) { try { Persist("uncertain"); } catch { } } }
    private void Persist(string phase)
    {
        // A torn file is intentionally unreadable and blocks further writes.
        using var stream = new FileStream(_statePath, FileMode.Create, FileAccess.Write, FileShare.Read);
        stream.Write(JsonSerializer.SerializeToUtf8Bytes(new { phase, requestId = Guid.NewGuid(), observedAt = DateTimeOffset.UtcNow }));
        stream.Flush(true);
    }
    public void Dispose() => _lease.Dispose();
}
