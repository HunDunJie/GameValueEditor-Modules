using System.Text.Json;
using GameValueEditor.ModuleSdk;

namespace GameValueEditor.Modules.GuajiFumo;

public sealed class GuajiFumoGameAdapter : ICoordinatedGameEditorPageProvider, IGameCompatibilityDiagnosticsProvider,
    IGameEditorFieldPolicyProvider, IGameVersionMetadataProvider
{
    private readonly IGuajiClient _client;
    public GuajiFumoGameAdapter() : this(new GuajiClient()) { }
    internal GuajiFumoGameAdapter(IGuajiClient client) => _client = client;
    public string Id => "game.guaji-fumo";
    public string DisplayName => "挂机伏魔录专属修改模块";
    public string Description => "直接修改运行中的资源、背包数量和已有角色成长，并使用游戏自身刷新与保存。";
    public IReadOnlyList<GameEditorDescriptor> Editors { get; } = [
        new("game.guaji-fumo.resources", "资源", GameEditorKind.Custom, 100, "银两与物资。"),
        new("game.guaji-fumo.inventory", "背包", GameEditorKind.Custom, 200, "妖魂、材料、丹药、宝石、碎片与秘籍物品；包括当前数量为零的定义。"),
        new("game.guaji-fumo.characters", "角色成长", GameEditorKind.Custom, 300, "已有角色的等级、经验、境界、修为、额外气血、招式和绝技等级。")
    ];
    public bool Supports(GameProcessContext process, GameBuildIdentity fingerprint)
    {
        try { var session = OriginalGameSession.Resolve(process); var proof = SyntaxContract.Read(session.ArchivePath);
            return proof.Resources || proof.Inventory || proof.Characters; }
        catch { return false; }
    }
    public IGameEditorPage CreateEditorPage(string editorId, GameEditorPageContext context) =>
        Editors.Any(e => e.Id == editorId) ? new GuajiPage(this, context, editorId) : throw new InvalidOperationException("模块没有这个内容页面。");
    internal GameRead Read(GameProcessContext process) => _client.Read(process);
    public GameEditorFieldPolicy? GetFieldPolicy(string editorId, string entityId, string fieldId) => new(false, false);
    public AdapterFieldValue ReadField(GameProcessContext process, string fieldKey)
    {
        Parse(fieldKey); var row = Read(process).Rows.SingleOrDefault(r => r.FieldKey == fieldKey) ?? throw new InvalidOperationException("字段当前不存在或未通过校验。");
        return new(fieldKey, row.Value, row.Status);
    }
    public AdapterFieldValue WriteField(GameProcessContext process, string fieldKey, string displayValue)
    {
        var (editor,id,field) = Parse(fieldKey);
        if (string.IsNullOrWhiteSpace(displayValue)) throw new InvalidOperationException("请输入数值。");
        var result = _client.Write(process, editor, id, field, displayValue.Trim());
        return new(fieldKey, result.GetProperty("value").GetString()!,
            (result.TryGetProperty("unchanged", out var unchanged) && unchanged.GetBoolean() ? "数值相同，未写入。" : "已更新游戏并保存，实时状态与存档回读一致。")+
            (result.TryGetProperty("connectionWarning",out var warning)?warning.GetString():""));
    }
    private static (string Editor,string Id,string Field) Parse(string key)
    {
        if (!ModuleFieldKey.TryParse(key, out var editor, out var id, out var field) ||
            editor is not ("game.guaji-fumo.resources" or "game.guaji-fumo.inventory" or "game.guaji-fumo.characters") ||
            id.Length > 100 || field.Length > 32) throw new InvalidOperationException("模块字段键无效。");
        return (editor["game.guaji-fumo.".Length..], id, field);
    }
    public GameDeclaredVersionInfo ReadGameVersionMetadata(GameProcessContext process)
    {
        var session = OriginalGameSession.Resolve(process);
        using var package = JsonDocument.Parse(GameArchive.Read(session.ArchivePath,"package.json"));
        return new(package.RootElement.GetProperty("version").GetString()!, "挂机伏魔录", "");
    }
    public IReadOnlyList<GameCompatibilityDiagnostic> GetCompatibilityDiagnostics(GameProcessContext process, GameBuildIdentity fingerprint)
    {
        try
        {
            var session = OriginalGameSession.Resolve(process); var proof = SyntaxContract.Read(session.ArchivePath);
            var port = RuntimeBridge.Listener(9229); var entry = port.IsOwnedBy(session.ProcessId) || port.IsFree && NativeRuntimeActivation.Available(session);
            return [new("状态与保存链路", GameCompatibilityDiagnosticStatus.Passed, "已从当前安装包唯一解析状态根、克隆更新、界面通知、自动保存和文件写入链路；实际操作还会核对已加载代码与字段类型。"),
                new("直接接入", entry ? GameCompatibilityDiagnosticStatus.Passed : GameCompatibilityDiagnosticStatus.Warning,
                    entry ? "当前运行时提供可验证的本地接入入口；诊断未启用接口、更新或保存游戏。" : "当前入口不可用或端口被占用，刷新页面时会明确说明。"),
                Capability("资源",proof.Resources), Capability("背包",proof.Inventory),Capability("角色成长",proof.Characters)];
        }
        catch { return [new("游戏结构",GameCompatibilityDiagnosticStatus.Failed,"无法验证当前游戏实例及状态保存结构，已拒绝修改。")]; }
    }
    private static GameCompatibilityDiagnostic Capability(string title,bool enabled) => new(title,
        enabled?GameCompatibilityDiagnosticStatus.Passed:GameCompatibilityDiagnosticStatus.Warning,
        enabled?"已验证该能力的结构；页面刷新时仍需检查实际对象和保存状态。":"该能力结构有变化，保持禁用；其它通过验证的能力仍可使用。");
}
