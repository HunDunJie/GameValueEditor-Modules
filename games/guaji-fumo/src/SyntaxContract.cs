using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameValueEditor.Modules.GuajiFumo;

internal sealed record SyntaxContract(string Entry, string SourceHash, string Getter, string State, string Change, string Save,
    string Parser, string Active, string Items, string Heroes, string Storage, string Slot, string RealmLimit,
    string QuantityLimit, string ProgressLimit, string MaterialTotal, string MaterialSpend, int Offset, bool Resources, bool Inventory, bool Characters)
{
    private const string Id = @"[A-Za-z_$][\w$]*";
    internal static SyntaxContract Read(string archive)
    {
        using var package = JsonDocument.Parse(GameArchive.Read(archive, "package.json"));
        if (package.RootElement.GetProperty("build").GetProperty("appId").GetString() != "app.guajifumo") throw Bad();
        var html = GameArchive.Read(archive, "dist-desktop/index.html");
        var scripts = Regex.Matches(html, "<script[^>]+src=[\"'](?<path>[^\"']+\\.js)[\"']");
        if (scripts.Count != 1) throw Bad();
        var entry = "dist-desktop/" + scripts[0].Groups["path"].Value.TrimStart('.', '/');
        if (!Regex.IsMatch(entry, @"\Adist-desktop/assets/[A-Za-z0-9_.-]+\.js\z")) throw Bad();
        var source = GameArchive.Read(archive, entry);
        var preload = GameArchive.Read(archive, "electron/preload.cjs"); var main = GameArchive.Read(archive, "electron/main.cjs");
        if (!preload.Contains("gameDesktop") || !preload.Contains("save:read") || !preload.Contains("save:write") ||
            !main.Contains("save:write-background") || !main.Contains("SavesDir") || !main.Contains("slotOf(n).write(txt)")) throw Bad();
        var persistence=Regex.Replace(GameArchive.Read(archive,"electron/saveFile.cjs"),@"\s+","");
        if(!new[]{"j.version===1", "fs.readFileSync(main,\"utf8\")", "valid(m)", "data:m", "!valid(txt)",
            "fs.openSync(tmp,\"w\")", "fs.writeFileSync(fd,txt,\"utf8\")", "fs.fsyncSync(fd)",
            "fs.copyFileSync(main,bak)", "fs.renameSync(tmp,main)"}.All(persistence.Contains))throw Bad();
        return Analyze(source, entry);
    }
    internal static SyntaxContract Analyze(string source, string entry = "dist-desktop/assets/test.js")
    {
        // Discover semantic ownership from the clone/update path, then prove its
        // getter, notification, clamp, debounce and file-storage call graph.
        var updates = Regex.Matches(source, $@"function (?<fn>{Id})\((?<arg>{Id})\)\{{let (?<draft>{Id})=structuredClone\((?<state>{Id})\);");
        if (updates.Count != 1) throw Bad();
        var update = updates[0]; var change = update.Groups["fn"].Value; var state = update.Groups["state"].Value;
        var draft = update.Groups["draft"].Value; var body = Body(source, change);
        var notify = One(body, $@"{Regex.Escape(state)}={Regex.Escape(draft)},(?<notify>{Id})\(\),(?<schedule>{Id})\(\)\z");
        if (!body.Contains($"{update.Groups["arg"].Value}({draft})") || !body.Contains($"{draft}.codex") || !body.Contains($"{draft}.heroes")) throw Bad();
        var getter = One(source, $@"function (?<get>{Id})\(\)\{{return {Regex.Escape(state)}\}}");
        var candidates = Regex.Matches(source, $@"function (?<fn>{Id})\((?<arg>{Id})=!1\)\{{");
        var saves = candidates.Cast<Match>().Where(m => Body(source, m.Groups["fn"].Value).Contains($"JSON.stringify({state})") &&
            Body(source, m.Groups["fn"].Value).Contains($"structuredClone({state}.sectTalents)")).ToArray();
        if (saves.Length != 1) throw Bad();
        var save = saves[0].Groups["fn"].Value; var saveArg = saves[0].Groups["arg"].Value; var saveBody = Body(source, save);
        var active = One(saveBody, $@"typeof window>`u`\|\|!(?<active>{Id})\)return!1").Groups["active"].Value;
        if (!saveBody.Contains(".at=") || !saveBody.Contains("lastActive:")) throw Bad();
        var write = One(saveBody, $@"(?<write>{Id})\(JSON\.stringify\({Regex.Escape(state)}\),{Regex.Escape(saveArg)}\)\z").Groups["write"].Value;
        var writeBody = Body(source, write);
        if (!writeBody.Contains(".writeBackground") || !writeBody.Contains(".write(") || !writeBody.Contains(".catch(")) throw Bad();
        var storage = One(writeBody, $@"let {Id}=(?<storage>{Id})\(\);return").Groups["storage"].Value;
        var storageBody = Body(source, storage);
        var slot = One(storageBody, $@"return {Id}\?\?={Id}\({Id},(?<slot>{Id})\)\z").Groups["slot"].Value;
        var scheduleBody = Body(source, notify.Groups["schedule"].Value);
        if (!scheduleBody.Contains($"setTimeout(()=>{save}(!0),")) throw Bad();
        var notifyBody = Body(source, notify.Groups["notify"].Value);
        if (!notifyBody.Contains(".forEach(") || !notifyBody.Contains("=>")) throw Bad();
        var normalization = One(body, $@",(?<clamp>{Id})\({draft}\),(?<progress>{Id})\({draft}\),{state}={draft},");
        var clamp = Body(source,normalization.Groups["clamp"].Value);
        var quantityLimit = One(clamp, $@"\AObject\.keys\((?<state>{Id})\.res\)\.forEach\((?<key>{Id})=>\{{\k<state>\.res\[\k<key>\]=Math\.min\((?<limit>{Id}|[0-9]+),Math\.max\(0,Math\.floor\(\k<state>\.res\[\k<key>\]\)\)\)\}}\),Object\.keys\(\k<state>\.bag\)\.forEach\((?<item>{Id})=>\{{let (?<count>{Id})=\k<state>\.bag\[\k<item>\]\?\?0;\k<count><=0\?delete \k<state>\.bag\[\k<item>\]:\k<count>>\k<limit>&&\(\k<state>\.bag\[\k<item>\]=\k<limit>\)\}}\)\z").Groups["limit"].Value;
        var parser = One(source, $@"function (?<parse>{Id})\((?<arg>{Id})\)\{{if\(!\k<arg>\)return null;try\{{return (?<normal>{Id})\(JSON\.parse\(\k<arg>\)\)\}}catch\{{return null\}}\}}");
        var normal = Body(source, parser.Groups["normal"].Value);
        var schemaName = One(normal, $@"\Alet {Id}=(?<schema>{Id})\({Id}\);").Groups["schema"].Value;
        var schema = Body(source, schemaName);
        if (!schema.Contains(".version!==1") || !schema.Contains(".heroes") || !schema.Contains(".res") || !schema.Contains(".bag")) throw Bad();
        var items = Regex.Match(schema, $@"if\(!(?<items>{Id})\.some\({Id}=>{Id}\.id==={Id}\)\|\|").Groups["items"].Value;
        var heroes = Regex.Match(schema, $@"!(?<heroes>{Id})\.some\({Id}=>{Id}\.id==={Id}\.id\)").Groups["heroes"].Value;
        var inventory = items.Length > 0 && source.Contains("id:`blood`,name:`妖魂`") && schema.Contains("Object.entries(");
        var characters = heroes.Length > 0 && new[] {"level,1,60)","skillLv,1,50)","ultLv,1,50)",".realm,0,", ".cult,0,"}.All(schema.Contains);
        var realmLimit = Regex.Match(schema, $@"\.realm,0,(?<limit>{Id}|[0-9]+)\)").Groups["limit"].Value;
        var progress = Regex.Match(schema, $@"!(?<range>{Id})\((?<hero>{Id})\.exp,0,(?<limit>{Id}|[0-9]+)\)\|\|!{Id}\(\k<hero>\.realm,0,(?:{Id}|[0-9]+)\)\|\|!\k<range>\(\k<hero>\.cult,0,\k<limit>\)\|\|!\k<range>\(\k<hero>\.bonusHp,0,\k<limit>\)");
        characters &= realmLimit.Length > 0 && progress.Success;
        var total = Regex.Match(source,$@"function (?<sum>{Id})\((?<arg>{Id})\)\{{return\(\k<arg>\.wood\?\?0\)\+\(\k<arg>\.stone\?\?0\)\+\(\k<arg>\.iron\?\?0\)\}}");
        var spend = total.Success ? Regex.Match(source,$@"function (?<spend>{Id})\((?<obj>{Id}),(?<n>{Id})\)\{{if\(!Number\.isFinite\(\k<n>\)\|\|\k<n><0\|\|{total.Groups["sum"].Value}\(\k<obj>\)<\k<n>\)return!1;let {Id}=\k<n>;for\(let {Id} of\[`wood`,`stone`,`iron`\]\)") : Match.Empty;
        var resources = total.Success && spend.Success && source.Contains("res:{copper:1500,wood:100,stone:100,iron:100}") &&
            Regex.Matches(source, $@"function {Id}\({Id}\)\{{Object\.keys\({Id}\.res\)\.forEach").Count == 1;
        if(resources){
            var obj=spend.Groups["obj"].Value;var amount=spend.Groups["n"].Value;
            var spendPattern=$@"\Aif\(!Number\.isFinite\({amount}\)\|\|{amount}<0\|\|{total.Groups["sum"].Value}\({obj}\)<{amount}\)return!1;let (?<remaining>{Id})={amount};for\(let (?<key>{Id}) of\[`wood`,`stone`,`iron`\]\)\{{let (?<part>{Id})=Math\.min\({obj}\[\k<key>\],\k<remaining>\);{obj}\[\k<key>\]-=\k<part>,\k<remaining>-=\k<part>\}}return!0\z";
            resources=Regex.IsMatch(Body(source,spend.Groups["spend"].Value),spendPattern);
        }
        // Missing inventory/character structures disable only that page.
        var index = source.IndexOf(getter.Value, StringComparison.Ordinal) + getter.Value.IndexOf("return", StringComparison.Ordinal);
        return new(entry, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))), getter.Groups["get"].Value, state, change, save,
            parser.Groups["parse"].Value, active, inventory ? items : "null", characters ? heroes : "null", storage, slot, characters ? realmLimit : "0",
            quantityLimit, characters ? progress.Groups["limit"].Value : "0",
            resources?total.Groups["sum"].Value:"null",resources?spend.Groups["spend"].Value:"null",index,resources,inventory,characters);
    }
    private static Match One(string text, string pattern)
    {
        var matches = Regex.Matches(text, pattern);
        if (matches.Count != 1) throw Bad(); return matches[0];
    }
    private static InvalidDataException Bad() => new("当前游戏的状态更新、刷新或保存链路未通过结构校验。");
    internal static string Body(string source, string name)
    {
        var pattern = $@"function {Regex.Escape(name)}\([^)]*\)\{{";
        var match = One(source, pattern); var start = match.Index + match.Length; var depth = 1;
        char quote = '\0'; var escape = false;
        for (var at = start; at < source.Length; at++)
        {
            var ch = source[at];
            if (quote != '\0') { if (escape) escape = false; else if (ch == '\\') escape = true; else if (ch == quote) quote = '\0'; continue; }
            if (ch is '\'' or '"' or '`') { quote = ch; continue; }
            if (ch == '{') depth++;
            else if (ch == '}' && --depth == 0) return source[start..at];
        }
        throw Bad();
    }
}
