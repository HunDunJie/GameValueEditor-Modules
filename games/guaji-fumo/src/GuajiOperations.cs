using System.IO;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameValueEditor.ModuleSdk;

namespace GameValueEditor.Modules.GuajiFumo;

internal interface IGuajiClient
{
    GameRead Read(GameProcessContext context);
    JsonElement Write(GameProcessContext context,string editor,string id,string field,string target);
}
internal sealed partial class GuajiClient : IGuajiClient
{
    private static readonly object Gate = new();
    private static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GuajiFumo." + name + ".js")!;
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
    private static readonly Lazy<string> Script = new(() => Resource("Renderer") + "\n" + Resource("Runtime"));
    public GameRead Read(GameProcessContext context) => new(Exchange(context, "read", null));
    public JsonElement Write(GameProcessContext context, string editor, string id, string field, string target) =>
        Exchange(context, "write", new { editor, id, field, target });
    internal JsonElement Exchange(GameProcessContext context, string operation, object? input)
    {
        lock (Gate)
        {
            var session = OriginalGameSession.Resolve(context);
            var proof = SyntaxContract.Read(session.ArchivePath);
            using var claim = operation == "write" ? MutationGate.Acquire(RuntimeBridge.Root, "write-" + RuntimeBridge.Key(session)) : null;
            using var bridge = RuntimeBridge.Connect(session);
            bridge.AssertEndpoint();
            var config = JsonSerializer.Serialize(new { pid = session.ProcessId, exe = session.ExecutablePath, archive = session.ArchivePath,
                profile = session.ProfilePath, contract = proof, operation, input });
            var expression = "(async()=>{" + Script.Value + "\nreturn await guajiRuntime(" + config + ");})()";
            var request = JsonSerializer.Serialize(new { id = 301, method = "Runtime.evaluate", @params = new { expression, returnByValue = true, awaitPromise = true } });
            try
            {
                claim?.Claim();
                var result = Send(bridge.Uri, request, 301).GetAwaiter().GetResult();
                if (!result.GetProperty("ok").GetBoolean())
                {
                    if (result.TryGetProperty("stage", out var stage) && stage.GetString() == "not-executed") claim?.Reject();
                    else claim?.Uncertain();
                    throw new InvalidOperationException(Explain(result.GetProperty("code").GetString()!));
                }
                claim?.Confirm(); bridge.Finish();
                var response=JsonNode.Parse(result.GetRawText())!;response["connectionWarning"]=bridge.Warning;
                return JsonSerializer.SerializeToElement(response);
            }
            catch { claim?.Uncertain(); throw; }
        }
    }
    internal static string Explain(string code) => code switch
    {
        "GAME_NOT_LOADED" or "STORE_NOT_ACTIVE" => "请先进入游戏存档，再刷新模块。",
        "DEBUGGER_BUSY" => "游戏正被其它调试工具连接，请关闭该连接后刷新。",
        "FIELD_OR_RANGE_INVALID" => "该字段不可修改，或输入数量超出允许范围。",
        "VALUE_CHANGED_REFRESH" or "SAVE_SLOT_CHANGED" => "游戏数值或存档位已变化，本次没有修改，请刷新后重试。",
        "RELATED_FIELDS_WOULD_CHANGE" or "GAME_VALIDATION_REJECTED" => "这个数值会使角色或物品关系不合法，游戏校验已拒绝修改。",
        "LOADED_CODE_CHANGED_RESTART" => "安装文件和正在运行的代码不同，请正常保存并重启游戏。",
        _ => $"当前游戏操作未通过核验（{code}），不会自动重复修改。"
    };
}

internal sealed record GameRow(string Editor, string Id, string Field, string Name, string Category, string Value, string SavedValue,
    string Minimum, string Maximum, bool CanWrite, string Status)
{
    public bool HasQuantity => Value != "0";
    public string Quantity => Format(Value);
    public string SavedQuantity => Format(SavedValue);
    public string Range => $"{Format(Minimum)} ～ {Format(Maximum)}";
    public string FieldKey => ModuleFieldKey.Create("game.guaji-fumo." + Editor, Id, Field);

    private static string Format(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer) ? integer.ToString("N0") : value;
}
internal sealed class GameRead
{
    internal int Slot { get; }
    internal GameRow[] Rows { get; }
    internal string ConnectionWarning { get; } = "";
    internal GameRead(int slot,GameRow[] rows) { Slot=slot;Rows=rows; }
    internal GameRead(JsonElement result)
    {
        Slot = result.GetProperty("slot").GetInt32();
        ConnectionWarning=result.TryGetProperty("connectionWarning",out var warning)?warning.GetString()??"":"";
        Rows = result.GetProperty("rows").Deserialize<GameRow[]>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        if (Rows.Length > 3000 || Rows.Select(r => r.FieldKey).Distinct().Count() != Rows.Length) throw new InvalidOperationException("游戏字段列表未通过核验。");
    }
}
