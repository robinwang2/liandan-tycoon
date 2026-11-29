using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace Liandan.Kernel
{
    public sealed class SaveSlot
    {
        public string Status { get; internal set; } = "empty";
        public string? Raw { get; internal set; }
        public JsonObject Info { get; internal set; } = new JsonObject();
        public GameState? State { get; internal set; }
        public bool Writable => Status == "empty" || Status == "ready";
    }

    public sealed partial class GameStore
    {
        public int ManualSlots => (int)tables.Parameter("save.manualSlots");
        public Func<string?>? Thumbnail { get; set; }
        public string Edition { get; set; } = "full";
        string SlotKey(int id) => id < 0 || id > ManualSlots ? throw new ArgumentOutOfRangeException(nameof(id))
            : id == 0 ? SaveKey : "ldt_slot_" + id;

        // Same ordered JSON value checksum as save-slots.js.
        static string Checksum(JsonNode root)
        {
            uint hash = 2166136261;
            void Unit(int value) => hash = unchecked((hash ^ (uint)value) * 16777619);
            void StringValue(string s) { Unit(s.Length); foreach (char c in s) Unit(c); }
            void Walk(JsonNode? v)
            {
                switch (v)
                {
                    case null: Unit(0); break;
                    case JsonArray list:
                        Unit(5); Unit(list.Count); foreach (var item in list) Walk(item); break;
                    case JsonObject obj:
                        Unit(6); Unit(obj.Count);
                        foreach (var p in obj.OrderBy(p => p.Key,StringComparer.Ordinal)) { StringValue(p.Key); Walk(p.Value); }
                        break;
                    default:
                        var kind = v.GetValueKind();
                        if (kind == JsonValueKind.String) { Unit(3); StringValue(v.GetValue<string>()); }
                        else if (kind == JsonValueKind.Number)
                        {
                            Unit(4);
                            double n = v.AsValue().TryGetValue<int>(out int integer) ? integer : v.GetValue<double>();
                            long bits = BitConverter.DoubleToInt64Bits(n == 0 ? 0 : n);
                            for (int i=0;i<8;i++) Unit((int)((bits >> (8*i)) & 255));
                        }
                        else Unit(kind == JsonValueKind.True ? 1 : 2);
                        break;
                }
            }
            Walk(root);
            return hash.ToString("x8");
        }

        bool Playable(JsonObject s)
        {
            bool Group<T>(string keys) where T : JsonNode => keys.Split(' ').All(k => s[k] is T);
            var co = s["co"];
            return Group<JsonObject>("co founder policies flags seen cd last streak stats") &&
                Group<JsonArray>("staff cands dirt perks feats temp rivals sched q fxq log hist ach") &&
                "staff cands rivals q dirt temp sched".Split(' ').All(k => s[k]!.AsArray().All(x => x is JsonObject)) &&
                "t rs cash equity ap stage users E gpu quotaBase uid quality hype rep morale reg bubble fake gpuBase raiseBoost exposed exposedCrime apiIdx".Split(' ').All(k => s[k] is JsonValue v && v.TryGetValue<double>(out double n) && double.IsFinite(n)) &&
                s["t"]!.GetValue<int>() >= 1 && s["rs"]!.GetValue<double>() % 1 == 0 &&
                s["stage"]!.GetValue<int>() >= 0 && s["stage"]!.GetValue<int>() < tables.Definitions["STAGES"]!.AsArray().Count &&
                s["staff"]!.AsArray().Concat(s["cands"]!.AsArray()).All(p => tables.Definitions["ROLES"]![p.Str("role")] != null && p!["salary"]!.GetValueKind()==JsonValueKind.Number) &&
                (s["projects"] == null || s["projects"] is JsonArray projects && projects.All(x => x is JsonObject)) &&
                (s["chains"] == null || s["chains"] is JsonObject) && (s["focus"] == null || s["focus"]!["seen"] is JsonObject) &&
                (s["tut"] == null || s["tut"]!["open"] is JsonObject && s["tut"]!["queue"] is JsonArray) &&
                (s["ownModel"] is JsonValue owns && owns.TryGetValue<bool>(out _)) && (s["model"] == null || s["model"] is JsonObject) &&
                s["rivals"]!.AsArray().Count > 0 && s["rivals"]!.AsArray().All(r => r!["id"]!.GetValue<string>() != null) &&
                co!["name"] is JsonValue name && name.TryGetValue<string>(out _) &&
                tables.Definitions["REGIONS"]![co.Str("region")] != null && tables.Definitions["TRACKS"]![co.Str("track")] != null &&
                tables.Definitions["ROUTES"]![co.Str("route")] != null && s["founder"]!["traits"] is JsonArray && s["founder"]!["attrs"] is JsonObject &&
                (!s.On("over") || s["settled"] is JsonObject && tables.Definitions["ENDINGS"]![s["over"].Str("id")] != null);
        }
        public SaveSlot Decode(string raw)
        {
            var slot = new SaveSlot { Raw = raw, Status = "corrupt" };
            try
            {
                var data = JsonNode.Parse(raw)!.AsObject();
                int version = data["v"]!.GetValue<int>();
                if (version != 1) { slot.Status = version > 1 ? "future" : "old"; return slot; }
                if (data["_slot"] != null) slot.Info = data["_slot"]!.AsObject();
                if (slot.Info.ContainsKey("checksum"))
                {
                    string expected = slot.Info["checksum"]!.GetValue<string>();
                    slot.Info.Remove("checksum");
                    if (expected != Checksum(data)) return slot;
                }
                data.Remove("_slot");
                if (slot.Info["special"] is JsonArray paths)
                    foreach (var entry in paths)
                    {
                        var parts = entry!.AsArray().Select(k => k!.GetValue<string>()).ToArray();
                        if (parts.Length < 2 || parts.Any(k => k is "__proto__" or "constructor" or "prototype")) return slot;
                        JsonNode target = data;
                        foreach (var k in parts.Take(parts.Length-2)) target = (target is JsonArray ? target[int.Parse(k)] : target[k])!;
                        var key = parts[^2];
                        JsonNode marker = parts[^1] switch
                        {
                            "undefined" => Js.Undefined, "-0" => -0.0, "NaN" => double.NaN,
                            "Infinity" => double.PositiveInfinity, "-Infinity" => double.NegativeInfinity,
                            _ => throw new InvalidDataException()
                        };
                        if (target is JsonArray) target[int.Parse(key)] = marker; else target[key] = marker;
                    }
                if (!Playable(data)) return slot;
                if (slot.Info["notice"] is JsonNode notice && (notice is not JsonObject ||
                    notice["chips"] != null && (notice["chips"] is not JsonArray chips || chips.Any(c=>c is not JsonObject)))) return slot;
                if (slot.Info["resume"] is JsonNode resume &&
                    (!Playable(resume["before"]!.AsObject()) || resume["action"]!.GetValue<string>() == null ||
                     resume["choices"]!.AsArray().Any(i => i!.GetValue<int>() < 0))) return slot;
                var state = GameState.Restore(data, tables);
                if (state == null) return slot;
                state.SaveSource = slot.Info["source"]?.GetValue<string>() ?? "full";
                slot.State = state; slot.Status = "ready";
            }
            catch (Exception) { /* Invalid JSON, truncated or ill-typed records stay on disk. */ }
            return slot;
        }
        public SaveSlot Inspect(int id)
        {
            var path = PathOf(SlotKey(id));
            try { return Decode(File.ReadAllText(path)); }
            catch (FileNotFoundException) { return new SaveSlot(); }
            catch (DirectoryNotFoundException) { return new SaveSlot(); }
            catch (IOException) { return new SaveSlot { Status = "io" }; }
            catch (UnauthorizedAccessException) { return new SaveSlot { Status = "io" }; }
        }
        void Change(int id, SaveSlot previous, bool deleting, Action<string> write)
        {
            using var gate = new Mutex(false, "LiandanSlotWrite");
            try { gate.WaitOne(); } catch (AbandonedMutexException) { }
            try
            {
                var key = SlotKey(id);
                string? raw;
                try { raw = File.ReadAllText(PathOf(key)); }
                catch (FileNotFoundException) { raw = null; }
                catch (DirectoryNotFoundException) { raw = null; }
                if (raw != previous.Raw || previous.Status == "io" || (!deleting && !previous.Writable))
                    throw new IOException("Slot changed or protected");
                write(key);
            }
            finally { gate.ReleaseMutex(); }
        }
        public void WriteSlot(int id, GameState state, SaveSlot previous, JsonObject? resume = null, JsonObject? notice = null)
        {
            var special = new JsonArray();
            var data = JsonNode.Parse(state.SaveJson(special))!.AsObject();
            var info = new JsonObject { ["source"] = state.SaveSource ?? Edition, ["savedAt"] = DateTimeOffset.UtcNow.ToString("O") };
            if (special.Count > 0) info["special"] = special;
            string? image = Thumbnail?.Invoke();
            if (image != null) info["thumbnail"] = image;
            if (resume != null) info["resume"] = resume.DeepClone();
            if (notice != null) info["notice"] = notice.DeepClone();
            data["_slot"] = info;
            info["checksum"] = Checksum(data);
            Change(id, previous, false, key => Write(key, data.ToJsonString()));
        }
        public void ImportSlot(int id, SaveSlot imported, SaveSlot previous)
        {
            if (imported.State == null) throw new InvalidDataException(imported.Status);
            Change(id,previous,false,key => Write(key,imported.Raw!));
        }
        public void DeleteSlot(int id, SaveSlot previous) => Change(id, previous, true, key => File.Delete(PathOf(key)));
    }
    public sealed partial class GameState
    {
        public string? SaveSource { get; set; }
    }
}
