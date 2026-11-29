using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Liandan.Kernel.Js;

namespace Liandan.Kernel
{
    public sealed partial class GameStore
    {
        public const string SaveKey = "ldt_save_v1", MetaKey = "ldt_meta_v1";
        private readonly string directory;
        private readonly Tables tables;
        public GameStore(string directory, Tables tables) { this.directory = directory; this.tables = tables; }
        private string PathOf(string key) => Path.Combine(directory, key + ".json");
        private JsonObject? Read(string key)
        {
            var path = PathOf(key);
            try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null; }
            catch (JsonException) { return null; }
        }
        private void Write(string key, string json)
        {
            Directory.CreateDirectory(directory);
            string path = PathOf(key), temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public JsonObject LoadMeta()
        {
            var meta = Obj(("points", 0), ("own", new JsonObject()), ("ach", new JsonObject()), ("ends", new JsonObject()), ("runs", 0), ("best", 0));
            foreach (var pair in Read(MetaKey).Entries()) meta[pair.Key] = pair.Value?.DeepClone();
            return meta;
        }
        public void SaveMeta(JsonObject meta) => Write(MetaKey, meta.ToJsonString());
        public GameState? LoadGame() => Inspect(0).State;
        public bool AutoPaused { get; private set; }
        void WriteAuto(GameState state)
        {
            var current = Inspect(0);
            AutoPaused = !current.Writable;
            if (current.Writable) WriteSlot(0, state, current);
        }
        public void SaveGame(GameState state)
        {
            try { WriteAuto(state); }
            catch (IOException) { AutoPaused = true; }
            catch (UnauthorizedAccessException) { AutoPaused = true; }
        }
        // A shop purchase or egg discovery in another player window must also
        // preserve receipts credited since that window last read the wallet.
        public T UpdateMeta<T>(JsonObject meta, Func<JsonObject, T> edit)
        {
            using var gate = new System.Threading.Mutex(false, "LiandanEndingSettlement");
            try { gate.WaitOne(); } catch (System.Threading.AbandonedMutexException) { }
            try
            {
                var current = LoadMeta();
                var result = edit(current);
                SaveMeta(current);
                foreach (var pair in current) meta[pair.Key] = pair.Value?.DeepClone();
                return result;
            }
            finally { gate.ReleaseMutex(); }
        }
        public JsonObject SettleOnce(GameState state, JsonObject meta) => UpdateMeta(meta, current =>
        {
            if (!state.Snapshot.On("settled"))
            {
                state.PrepareSettlement(current);
                try { WriteAuto(state); }
                catch { state.Snapshot.Remove("settled"); throw; }
            }
            return state.Settle(current);
        });
        public void FinishEnding(GameState state)
        {
            state.Snapshot["endingComplete"] = true;
            SaveGame(state);
        }
        public void ClearSave() => File.Delete(PathOf(SaveKey));
        public bool Buy(JsonObject meta, JsonNode item) => UpdateMeta(meta, current =>
        {
            var own = current["own"]!; string id = item.Str("id");
            if (own.On(id) || current.N("points") < item.N("cost") || item.On("need") && !own.On(item.Str("need"))) return false;
            own[id] = 1; current["points"] = current.N("points") - item.N("cost"); return true;
        });
    }

    public sealed partial class GameState
    {
        internal static GameState? Restore(JsonObject? data, Tables tables)
        {
            if (data == null || data.N("v") != 1 || (data.On("over") && !data.On("settled")) || !(data["co"] is JsonObject company)) return null;
            var state = new GameState(data, tables);
            state.InitDiplomacy();
            data["projects"] ??= new JsonArray(); data["chains"] ??= new JsonObject(); data["quotaAdd"] ??= 0;
            company["office"] = Clamp((int)company.N("office"), 1, state.MaxOffice);
            if (data["ideoAt"] == null && !data.On("ideo")) data["ideoAt"] = Math.Max(state.t + 2, 30);
            var mult = (JsonArray)state.D("OLD_QUOTA_MULT");
            int stage = (int)state.stage;
            data["quotaEarn"] ??= Math.Max(0, state.quotaBase * (stage >= 0 && stage < mult.Count ? (double)mult[stage]! : 1) - state.QuotaFloor);
            return state;
        }
        // 对拍快照保留特殊数，磁盘存档则遵循浏览器 JSON.stringify 的省略与 null 规则。
        public string SaveJson(JsonArray? special = null)
        {
            var root = JsonNode.Parse(ToSnapshotJson())!;
            var path = new System.Collections.Generic.List<string>();
            JsonNode? Clean(JsonNode? node)
            {
                if (node is JsonObject obj)
                {
                    if (obj.On("$js"))
                    {
                        special?.Add(new JsonArray(path.Append(obj.Str("$js")).Select(k => (JsonNode)k).ToArray()));
                        return obj.Str("$js") == "-0" ? (JsonNode)0 : null;
                    }
                    var copy = new JsonObject();
                    foreach (var pair in obj)
                    {
                        path.Add(pair.Key);
                        var value = Clean(pair.Value);
                        if (!(pair.Value is JsonObject marker && marker.Str("$js") == "undefined")) copy[pair.Key] = value;
                        path.RemoveAt(path.Count-1);
                    }
                    return copy;
                }
                if (node is JsonArray list)
                {
                    var copy = new JsonArray();
                    for (int i=0; i<list.Count; i++) { path.Add(i.ToString()); copy.Add(Clean(list[i])); path.RemoveAt(path.Count-1); }
                    return copy;
                }
                return node?.DeepClone();
            }
            return Clean(root)!.ToJsonString();
        }
        public string Currency(double value, bool sign = false) => Money(value, sign);
        public static string DisplayFixed(double value, int digits) => Fixed(value, digits);
        public double MonthlySalary(JsonNode person) => person.N("salary") * Mod("salaryMult");
        public double Severance(JsonNode person) => P("fire.payMonths") * person.N("salary") * Mod("salaryMult");
        public string MonthHeading() => Tx("ui.top.when", ("日期", DateText(t)), ("月", t), ("总", P("MONTHS")), ("地区", D("REGIONS")[Region].Str("name")), ("办公室", (tables.English ? " · " : "") + OfficeName()));
        public string EndingText() => FormatNews(D("ENDINGS")[Snapshot["over"].Str("id")].Str("text")).Replace("{pay}", Money(Snapshot["over"].N("pay")));
        internal JsonNode PrepareSettlement(JsonObject meta)
        {
            string run = (Snapshot["runId"] ??= Guid.NewGuid().ToString()).ToString();
            if (Snapshot["settled"] is JsonObject saved) return saved;
            if (meta["receipts"]?[run] is JsonObject credited) return Snapshot["settled"] = credited.DeepClone();
            var over = Snapshot["over"]!; string id = over.Str("id"); var ending = D("ENDINGS")[id]!;
            double score = RoundJs(ending.N("base") + JsMath.Log10(Math.Max(10, over.N("val") * equity / 100)) * P("score.valK") + Math.Min(t, P("MONTHS")) / P("score.monthDiv") + List("perks").Count - exposed / P("score.exposedDiv") + (id == "acquired" ? P("score.acquired") : 0));
            var ach = meta["ach"]!; var ends = meta["ends"]!; bool fresh = !ends.On(id);
            var unlocked = new JsonArray();
            foreach (var item in List("ach")) { var key = item!.ToString(); if (!ach.On(key)) unlocked.Add(key); }
            if (ends.AsObject().Count + (fresh ? 1 : 0) >= P("ach.allend") && !ach.On("allend")) unlocked.Add("allend");
            double points = Math.Max(1, RoundJs(score / P("meta.pointDiv"))) + unlocked.Count * P("meta.achPoints") + (fresh ? P("meta.endPoints") : 0);
            return Snapshot["settled"] = Obj(("score", score), ("points", points), ("newAch", unlocked), ("newEnd", fresh));
        }
        public JsonObject Settle(JsonObject meta)
        {
            var receipt = PrepareSettlement(meta);
            string run = Snapshot.Str("runId"), id = Snapshot["over"].Str("id");
            var receipts = meta["receipts"] ??= new JsonObject();
            if (receipts[run] == null)
            {
                receipts[run] = receipt.DeepClone();
                meta["ends"]![id] = meta["ends"].N(id) + 1;
                foreach (var key in receipt["newAch"]!.AsArray()) meta["ach"]![key!.ToString()] = 1;
                meta["points"] = meta.N("points") + receipt.N("points");
                meta["runs"] = meta.N("runs") + 1;
                meta["best"] = Math.Max(meta.N("best"), receipt.N("score"));
            }
            var summary = receipt.DeepClone().AsObject();
            summary["ending"] = D("ENDINGS")[id]!.DeepClone(); summary["text"] = EndingText();
            return summary;
        }
    }
}
