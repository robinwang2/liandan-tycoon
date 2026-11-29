using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEngine.UIElements;
using Liandan.Kernel;
using static Liandan.Shell.GameShell;

namespace Liandan.Shell
{
    internal sealed class Wizard
    {
        private readonly GameShell game;
        private Dictionary<string, JsonNode> defs = null!;
        private Tables? definitionSource;
        private int autoNames = 7;

        private void RefreshDefinitions()
        {
            if (definitionSource == game.DisplayTables) return;
            definitionSource = game.DisplayTables;
            defs = "ATTRS TRAITS REGIONS ROUTES TRACKS OUTFITS".Split(' ').ToDictionary(key => key, definitionSource.Definition);
        }

        private readonly Dictionary<string, string> picks = new Dictionary<string, string>
        {
            ["region"] = "bay",
            ["route"] = "model",
            ["track"] = "chat",
            ["outfit"] = "turtleneck",
        };
        private readonly Dictionary<string, int> attrs = new Dictionary<string, int>();
        private readonly Dictionary<string, string> names = new Dictionary<string, string>();
        private readonly string[] groups = "edu bg quirk motto cofounder seed district mission".Split(' ');

        internal string Region => picks["region"];
        internal string District => picks.TryGetValue("district", out var district) ? district : "";
        internal string Track => picks["track"];
        internal string Outfit => picks["outfit"];
        internal bool OwnModel => picks["route"] == "model";
        internal int Step;
        internal bool Tutorial;

        private string? logo;
        private string brand = "#ff6b4a";
        private string Logo => logo ?? game.BrandData[Region]![0]!["id"]!.ToString();

        private readonly int baseline, maximum, points;
        private int Left => points - attrs.Values.Sum(value => value - baseline);

        internal Wizard(GameShell game)
        {
            this.game = game;
            RefreshDefinitions();
            int Param(string key) => (int)game.Tables.Parameter(key);
            Tutorial = (int)game.Meta["runs"]! == 0;
            baseline = Param("start.attrBase");
            maximum = Param("start.attrMax");
            points = Param("start.attrPoints") + new[] { "m_point", "m_point2" }.Count(key => game.Meta["own"]![key] != null) * Param("meta.attrPoint");
            foreach (var attr in defs["ATTRS"].AsArray()) attrs[attr!["id"]!.ToString()] = baseline;
            foreach (string group in groups) picks[group] = Eligible(group, Region).First(Unlocked)!["id"]!.ToString();
            foreach (var pair in new[] { ("name", "name"), ("coName", "co"), ("modelName", "model") }) names[pair.Item1] = RandomName(pair.Item2);
        }

        internal void ResetForVisual(int step)
        {
            RefreshDefinitions();
            Step = Math.Clamp(step, 0, 4);
            Tutorial = true;
            picks["region"] = "bay";
            picks["route"] = "model";
            picks["track"] = "chat";
            picks["outfit"] = "turtleneck";
            foreach (var attr in defs["ATTRS"].AsArray()) attrs[attr!["id"]!.ToString()] = baseline;
            foreach (string group in groups) picks[group] = Eligible(group, "bay").First(Unlocked)!["id"]!.ToString();
            logo = null;
            brand = game.BrandData["colors"]![0]!.ToString();
            autoNames = 7;
            foreach (var pair in new[] { ("name", "name"), ("coName", "co"), ("modelName", "model") })
                names[pair.Item1] = game.Tables.Text("ui.rand." + pair.Item2, true).Split('\n')[0];
        }

        private string RandomName(string key)
        {
            var pool = game.Tables.Text("ui.rand." + key, Region == "bay").Split('\n');
            return pool[(int)(game.RandomValue() * pool.Length)];
        }

        private void Reroll(string key, string pool)
        {
            names[key] = RandomName(pool);
            autoNames |= ShellLanguage.NameBit(key);
        }

        private IEnumerable<JsonNode> Eligible(string group, string region) =>
            defs["TRAITS"][group]!.AsArray().Select(node => node!).Where(row => row["region"] == null || row["region"]!.ToString() == region);

        private bool Unlocked(JsonNode row) =>
            row["cost"] == null || (int)row["cost"]! == 0 || game.Meta["own"]!["t_" + row["id"]] != null;

        private JsonNode? FindTrait(string group, string id, string region)
        {
            var list = Eligible(group, region).ToList();
            return list.FirstOrDefault(row => row["id"]!.ToString() == id) ?? list.FirstOrDefault(Unlocked);
        }

        private void Pick(string group, string id)
        {
            picks[group] = id;
            if (group == "region") logo = null;
            if (group == "region")
            {
                foreach (var pair in new[] { ("name", "name"), ("coName", "co") })
                    if ((autoNames & ShellLanguage.NameBit(pair.Item1)) != 0) names[pair.Item1] = RandomName(pair.Item2);
                foreach (string key in groups)
                    if (!Eligible(key, Region).Any(row => row["id"]!.ToString() == picks[key]))
                        picks[key] = Eligible(key, Region).First(Unlocked)["id"]!.ToString();
            }
            game.Draw();
        }

        private (string region, string cur, double baseCash, double cash, double equity, Dictionary<string, int> traitAttrs) ComputePreview(string? hoverGroup = null, string? hoverId = null)
        {
            string activeRegion = hoverGroup == "region" && hoverId != null ? hoverId : Region;
            var regionRow = defs["REGIONS"][activeRegion]!;
            double baseCash = Number(regionRow["cash"]!);
            double cash = baseCash;
            double equity = 100;
            var traitAttrs = new Dictionary<string, int>();
            foreach (var attr in defs["ATTRS"].AsArray()) traitAttrs[attr!["id"]!.ToString()] = 0;

            foreach (string group in groups)
            {
                string id = hoverGroup == group && hoverId != null ? hoverId : picks[group];
                var row = FindTrait(group, id, activeRegion);
                if (row == null) continue;
                if (row["attr"] is JsonObject attrMods)
                {
                    foreach (var pair in attrMods)
                        if (pair.Value != null && traitAttrs.ContainsKey(pair.Key))
                            traitAttrs[pair.Key] += (int)Number(pair.Value);
                }
                if (row["start"] is JsonObject start)
                {
                    if (start["cash"] != null) cash += Number(start["cash"]!);
                    if (start["cashMult"] != null) cash *= Number(start["cashMult"]!);
                    if (start["equity"] != null) equity += Number(start["equity"]!);
                }
            }
            if (game.Meta["own"]?["m_cash"] != null) cash += game.Tables.Parameter("meta.cash");
            return (activeRegion, regionRow["cur"]!.ToString(), baseCash, Math.Round(cash), Math.Round(equity), traitAttrs);
        }

        private string SelectedSummary()
        {
            string id = Step switch
            {
                0 => picks["motto"],
                2 => picks["bg"],
                3 => picks["district"],
                4 => picks["mission"],
                _ => "",
            };
            string group = Step switch
            {
                0 => "motto",
                2 => "bg",
                3 => "district",
                4 => "mission",
                _ => "",
            };
            if (group != "")
            {
                var row = FindTrait(group, id, Region);
                if (row != null) return row["desc"]?.ToString() ?? "";
            }
            return defs["REGIONS"][Region]!["tagline"]!.ToString();
        }

        private string SelectedSummaryTitle()
        {
            string group = Step switch { 0 => "motto", 2 => "bg", 3 => "district", 4 => "mission", _ => "" };
            if (group != "")
            {
                var row = FindTrait(group, picks[group], Region);
                if (row != null) return row["name"]!.ToString();
            }
            return defs["REGIONS"][Region]!["name"]!.ToString();
        }

        internal void Draw(VisualElement panel)
        {
            RefreshDefinitions();
            var steps = game.Text("ui.wiz.steps").Split('\n');

            // Top step indicator strip matching Web .wsteps
            var stepBar = Box(panel, "wizard-steps");
            for (int i = 0; i < steps.Length; i++)
            {
                if (i > 0) Box(stepBar, "wizard-step-line");
                var stepItem = Box(stepBar, "wizard-step");
                if (i == Step) stepItem.AddToClassList("on");
                else if (i < Step) stepItem.AddToClassList("done");
                Box(stepItem, "wizard-step-dot");
                Label(stepItem, (i + 1) + ". " + steps[i], "wizard-step-label");
            }

            var columns = Box(panel, "wizard-columns");

            // Left preview column: live rotating 3D full-body founder + live stats/effects summary
            var preview = Box(columns, "wizard-preview");
            var avatarStage = Box(preview, "wizard-avatar-stage");
            game.FounderPreviewImage(avatarStage, Outfit);
            var founderName = Label(preview, game.Language.DisplayName("name", names["name"], Region, autoNames), "wizard-preview-name");
            var previewSub = Label(preview, "", "wizard-preview-sub");

            var finBox = Box(preview, "wizard-preview-fin");
            var cashRow = Box(finBox, "wizard-stat-row");
            Label(cashRow, game.Text("ui.wiz.card.cash"), "wizard-stat-key");
            var cashValBox = Box(cashRow, "wizard-stat-vals");
            var cashValLabel = Label(cashValBox, "", "wizard-stat-val");
            var cashDeltaLabel = Label(cashValBox, "", "wizard-stat-delta");

            var eqRow = Box(finBox, "wizard-stat-row");
            Label(eqRow, game.Text("ui.top.equity"), "wizard-stat-key");
            var eqValBox = Box(eqRow, "wizard-stat-vals");
            var eqValLabel = Label(eqValBox, "", "wizard-stat-val");
            var eqDeltaLabel = Label(eqValBox, "", "wizard-stat-delta");

            var attrBox = Box(preview, "wizard-preview-attrs");
            var attrValLabels = new Dictionary<string, Label>();
            var attrDeltaLabels = new Dictionary<string, Label>();
            foreach (var attr in defs["ATTRS"].AsArray())
            {
                string id = attr!["id"]!.ToString();
                var row = Box(attrBox, "wizard-stat-row");
                Label(row, attr["icon"] + " " + attr["name"], "wizard-stat-key");
                var valGroup = Box(row, "wizard-stat-vals");
                attrValLabels[id] = Label(valGroup, "", "wizard-stat-val");
                attrDeltaLabels[id] = Label(valGroup, "", "wizard-stat-delta");
            }

            var noteBox = Box(preview, "wizard-preview-note");
            var noteTitle = Label(noteBox, "", "wizard-preview-note-title");
            var noteBody = Label(noteBox, "", "wizard-preview-note-body");

            var basePreview = ComputePreview();

            void SetDelta(Label label, int delta, string suffix = "")
            {
                label.RemoveFromClassList("good");
                label.RemoveFromClassList("bad");
                if (delta == 0)
                {
                    label.text = "";
                    label.style.display = DisplayStyle.None;
                    return;
                }
                label.style.display = DisplayStyle.Flex;
                label.text = (delta > 0 ? "+" : "") + delta + suffix;
                label.AddToClassList(delta > 0 ? "good" : "bad");
            }

            void RefreshPreview(string? hoverGroup = null, string? hoverId = null, string? tipTitle = null, string? tipBody = null)
            {
                bool hovering = hoverGroup != null && hoverId != null;
                var pv = hovering ? ComputePreview(hoverGroup, hoverId) : basePreview;
                string activeRoute = hoverGroup == "route" && hoverId != null ? hoverId : picks["route"];
                string activeTrack = hoverGroup == "track" && hoverId != null ? hoverId : picks["track"];
                previewSub.text = defs["REGIONS"][pv.region]!["name"] + " · " + defs["ROUTES"][activeRoute]!["name"] + " · " + defs["TRACKS"][activeTrack]!["name"];

                cashValLabel.text = game.Text("ui.wiz.card.cashValue", ("币", pv.cur), ("金额", pv.cash));
                int cashDiff = hovering ? (int)(pv.cash - basePreview.cash) : (int)(pv.cash - pv.baseCash);
                SetDelta(cashDeltaLabel, cashDiff);

                eqValLabel.text = pv.equity + "%";
                int eqDiff = hovering ? (int)(pv.equity - basePreview.equity) : (int)(pv.equity - 100);
                SetDelta(eqDeltaLabel, eqDiff, "%");

                foreach (var attr in defs["ATTRS"].AsArray())
                {
                    string id = attr!["id"]!.ToString();
                    int total = attrs[id] + pv.traitAttrs[id];
                    int diff = hovering ? pv.traitAttrs[id] - basePreview.traitAttrs[id] : pv.traitAttrs[id];
                    attrValLabels[id].text = total.ToString();
                    attrValLabels[id].EnableInClassList("wizard-stat-boost", attrs[id] > baseline);
                    SetDelta(attrDeltaLabels[id], diff);
                }

                noteTitle.text = tipTitle ?? SelectedSummaryTitle();
                noteBody.text = tipBody ?? SelectedSummary();
            }

            // Right options column
            var body = Scroll(columns);
            body.AddToClassList("wizard-options");

            void Heading(string title, string? sub = null, bool first = false)
            {
                var row = Box(body, "wizard-h2-row");
                if (first) row.AddToClassList("wizard-h2-first");
                Label(row, title, "wizard-h2");
                if (!string.IsNullOrEmpty(sub)) Label(row, sub!, "wizard-h2-sub");
            }

            void Grid(int cols, IReadOnlyList<Action<VisualElement>> builders)
            {
                for (int i = 0; i < builders.Count; i += cols)
                {
                    var row = Box(body, "wizard-grid-row");
                    int count = Math.Min(cols, builders.Count - i);
                    for (int j = 0; j < count; j++)
                    {
                        int before = row.childCount;
                        builders[i + j](row);
                        if (j > 0 && row.childCount > before) row[row.childCount - 1].AddToClassList("wizard-grid-gap");
                    }
                    for (int j = count; j < cols; j++)
                    {
                        var spacer = Box(row, "wizard-grid-spacer");
                        if (j > 0) spacer.AddToClassList("wizard-grid-gap");
                    }
                }
            }

            void CardHeader(VisualElement button, string title, string icon)
            {
                var head = Box(button, "wizard-pick-head");
                head.pickingMode = PickingMode.Ignore;
                var titleLabel = Label(head, title, "wizard-pick-title");
                titleLabel.pickingMode = PickingMode.Ignore;
                if (!string.IsNullOrEmpty(icon))
                {
                    var iconLabel = Label(head, icon, "wizard-pick-icon");
                    iconLabel.pickingMode = PickingMode.Ignore;
                }
            }

            void BindHover(Button button, string group, string id, string title, string desc, bool available)
            {
                if (!available) return;
                button.RegisterCallback<PointerEnterEvent>(_ => { if (button.panel != null) RefreshPreview(group, id, title, desc); });
                button.RegisterCallback<PointerLeaveEvent>(_ => { if (button.panel != null) RefreshPreview(); });
                button.RegisterCallback<FocusInEvent>(_ => { if (button.panel != null) RefreshPreview(group, id, title, desc); });
                button.RegisterCallback<FocusOutEvent>(_ => { if (button.panel != null) RefreshPreview(); });
            }

            Label? brandCardName = null;

            void Field(VisualElement parent, string key, string textKey, int limit)
            {
                var wrap = Box(parent, "wizard-field-wrap");
                Label(wrap, game.Text(textKey), "wizard-field-label");
                string display = game.Language.DisplayName(key, names[key], Region, autoNames);
                var field = new TextField { maxLength = Math.Max(limit, display.Length), value = display };
                field.AddToClassList("wizard-input");
                field.textEdition.placeholder = game.Text(key == "name" ? "ui.wiz.default.name" : key == "coName" ? "ui.wiz.default.co" : "default.model");
                field.RegisterValueChangedCallback(change =>
                {
                    autoNames &= ~ShellLanguage.NameBit(key);
                    field.maxLength = limit;
                    names[key] = change.newValue.Substring(0, Math.Min(limit, change.newValue.Length));
                    field.SetValueWithoutNotify(names[key]);
                    if (key == "name") founderName.text = names[key];
                    if (key == "coName" && brandCardName != null) brandCardName.text = names[key];
                });
                wrap.Add(field);
            }

            void TraitCards(string group, string heading, int cols = 3, bool first = false)
            {
                Heading(heading, first: first);
                var items = Eligible(group, Region).Select<JsonNode, Action<VisualElement>>(row => parent =>
                {
                    string id = row["id"]!.ToString();
                    string name = row["name"]!.ToString();
                    bool available = Unlocked(row);
                    string desc = available ? row["desc"]?.ToString() ?? "" : game.Text("ui.wiz.locked", ("点数", row["cost"]!));
                    var btn = game.Button(parent, group + ":" + id, "", () => Pick(group, id), available, picks[group] == id);
                    btn.AddToClassList("wizard-pick");
                    btn.AddToClassList("wizard-pick-sm");
                    if (!available) btn.AddToClassList("wizard-pick-locked");
                    CardHeader(btn, name, available ? row["icon"]?.ToString() ?? "" : "🔒");
                    Label(btn, desc, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                    BindHover(btn, group, id, name, desc, available);
                }).ToList();
                Grid(cols, items);
            }

            IEnumerable<JsonNode> Values(string key) => defs[key].AsObject().Select(pair => pair.Value!);

            if (Step == 0)
            {
                Heading(game.Text("ui.wiz.name.h"), first: true);
                var form = Box(body, "wizard-form");
                Field(form, "name", "ui.wiz.name.label", 12);
                var randBtn = game.Button(form, "rand", game.Text("ui.wiz.rand"), () => { Reroll("name", "name"); game.Draw(); });
                randBtn.AddToClassList("wizard-btn-sm");

                Heading(game.Text("ui.wiz.region.h"));
                Grid(2, Values("REGIONS").Select<JsonNode, Action<VisualElement>>(row => parent =>
                {
                    string id = row["id"]!.ToString();
                    string name = row["name"]!.ToString();
                    string tagline = row["tagline"]?.ToString() ?? "";
                    string cashText = game.Text("ui.wiz.region.cash", ("币", row["cur"]!), ("金额", row["cash"]!));
                    var btn = game.Button(parent, "region:" + id, "", () => Pick("region", id), true, picks["region"] == id);
                    btn.AddToClassList("wizard-pick");
                    CardHeader(btn, name, row["icon"]?.ToString() ?? "");
                    Label(btn, tagline, "wizard-pick-em").pickingMode = PickingMode.Ignore;
                    if (row["desc"] is JsonArray lines)
                    {
                        foreach (var item in lines)
                            Label(btn, "• " + item, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                    }
                    Label(btn, cashText, "wizard-pick-cash").pickingMode = PickingMode.Ignore;
                    BindHover(btn, "region", id, name, tagline + "\n" + cashText, true);
                }).ToList());

                Heading(game.Text("ui.wiz.outfit.h"));
                Grid(2, defs["OUTFITS"].AsArray().Select<JsonNode?, Action<VisualElement>>(item => parent =>
                {
                    var row = item!;
                    string id = row["id"]!.ToString();
                    string name = row["name"]!.ToString();
                    string desc = row["desc"]?.ToString() ?? "";
                    var btn = game.Button(parent, "outfit:" + id, "", () => Pick("outfit", id), true, picks["outfit"] == id);
                    btn.AddToClassList("wizard-pick");
                    btn.AddToClassList("wizard-pick-sm");
                    CardHeader(btn, name, row["icon"]?.ToString() ?? "");
                    Label(btn, desc, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                    BindHover(btn, "outfit", id, name, desc, true);
                }).ToList());

                TraitCards("motto", game.Text("ui.wiz.motto.h"), 3);
            }
            else if (Step == 1)
            {
                Heading(game.Text("ui.wiz.attr.h"), game.Text("ui.wiz.attr.left", ("点数", Left), ("起步", baseline), ("最高", maximum)), first: true);
                foreach (var attr in defs["ATTRS"].AsArray())
                {
                    string id = attr!["id"]!.ToString();
                    var line = Box(body, "wizard-attr-row");
                    Label(line, attr["icon"]!.ToString(), "wizard-attr-icon");
                    var info = Box(line, "wizard-attr-info");
                    Label(info, attr["name"]!.ToString(), "wizard-attr-name");
                    Label(info, attr["desc"]!.ToString(), "wizard-card-desc");

                    var stepper = Box(line, "wizard-stepper");
                    var minus = game.Button(stepper, "minus:" + id, "−", () => { attrs[id]--; game.Draw(); }, attrs[id] > baseline);
                    minus.AddToClassList("wizard-step-btn");
                    Label(stepper, attrs[id].ToString(), "wizard-attr-val");
                    var plus = game.Button(stepper, "plus:" + id, "+", () => { attrs[id]++; game.Draw(); }, Left > 0 && attrs[id] < maximum);
                    plus.AddToClassList("wizard-step-btn");

                    var pips = Box(line, "wizard-pips");
                    for (int p = 0; p < maximum; p++)
                        Box(pips, p < attrs[id] ? "wizard-pip-on" : "wizard-pip");
                }
            }
            else if (Step == 2)
            {
                TraitCards("edu", game.Text("ui.wiz.edu.h"), 3, first: true);
                TraitCards("bg", game.Text("ui.wiz.bg.h"), 3);
                TraitCards("quirk", game.Text("ui.wiz.quirk.h"), 3);
            }
            else if (Step == 3)
            {
                Heading(game.Text("ui.wiz.route.h"), first: true);
                Grid(2, Values("ROUTES").Select<JsonNode, Action<VisualElement>>(row => parent =>
                {
                    string id = row["id"]!.ToString();
                    string name = row["name"]!.ToString();
                    string sub = row["sub"]?.ToString() ?? "";
                    var btn = game.Button(parent, "route:" + id, "", () => Pick("route", id), true, picks["route"] == id);
                    btn.AddToClassList("wizard-pick");
                    CardHeader(btn, name, row["icon"]?.ToString() ?? "");
                    Label(btn, sub, "wizard-pick-em").pickingMode = PickingMode.Ignore;
                    if (row["desc"] is JsonArray lines)
                    {
                        foreach (var item in lines)
                            Label(btn, "• " + item, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                    }
                    BindHover(btn, "route", id, name, sub, true);
                }).ToList());

                Heading(game.Text("ui.wiz.track.h"));
                Grid(2, Values("TRACKS").Select<JsonNode, Action<VisualElement>>(row => parent =>
                {
                    string id = row["id"]!.ToString();
                    string name = row["name"]!.ToString();
                    string desc = row["desc"]?.ToString() ?? "";
                    var btn = game.Button(parent, "track:" + id, "", () => Pick("track", id), true, picks["track"] == id);
                    btn.AddToClassList("wizard-pick");
                    btn.AddToClassList("wizard-pick-sm");
                    CardHeader(btn, name, row["icon"]?.ToString() ?? "");
                    Label(btn, desc, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                    BindHover(btn, "track", id, name, desc, true);
                }).ToList());

                TraitCards("cofounder", game.Text("ui.wiz.cofounder.h"), 3);
                TraitCards("seed", game.Text("ui.wiz.seed.h"), 3);
                TraitCards("district", game.Text("ui.wiz.district.h"), 3);
            }
            else
            {
                Heading(game.Text("ui.wiz.co.h"), first: true);
                var form = Box(body, "wizard-form");
                Field(form, "coName", "ui.wiz.co.label", 10);
                Field(form, "modelName", "ui.wiz.model.label", 8);
                var randCo = game.Button(form, "randco", game.Text("ui.wiz.rand"), () => { Reroll("coName", "co"); Reroll("modelName", "model"); game.Draw(); });
                randCo.AddToClassList("wizard-btn-sm");

                Heading(game.Text("ui.wiz.logo.h"), game.Text("ui.wiz.logo.tip"));
                Grid(4, game.BrandData[Region]!.AsArray().Select<JsonNode?, Action<VisualElement>>(item => parent =>
                {
                    var row = item!;
                    string id = row["id"]!.ToString();
                    string name = game.Language.Tr(row["name"]!.ToString());
                    string desc = row["desc"] != null ? game.Language.Tr(row["desc"]!.ToString()) : "";
                    var btn = game.Button(parent, "logo:" + id, "", () => { logo = id; game.Draw(); }, true, Logo == id);
                    btn.AddToClassList("wizard-logo-card");
                    var art = Box(btn, "wizard-logo-art");
                    art.pickingMode = PickingMode.Ignore;
                    game.Picture(art, "logo-" + id + "-" + brand.Substring(1), 40, 40);
                    Label(btn, name, "wizard-logo-name").pickingMode = PickingMode.Ignore;
                    if (!string.IsNullOrEmpty(desc))
                        Label(btn, desc, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                }).ToList());

                Heading(game.Text("ui.wiz.brand.h"));
                var swatches = Box(body, "wizard-swatches");
                foreach (var color in game.BrandData["colors"]!.AsArray())
                {
                    string value = color!.ToString();
                    var btn = game.Button(swatches, "brand:" + value, brand == value ? "✓" : "", () => { brand = value; game.Draw(); }, true, brand == value);
                    btn.AddToClassList("wizard-swatch");
                    if (UnityEngine.ColorUtility.TryParseHtmlString(value, out var tint)) btn.style.backgroundColor = tint;
                }

                TraitCards("mission", game.Text("ui.wiz.mission.h"), 2);

                var card = Box(body, "wizard-brandcard");
                var logoBox = Box(card, "wizard-brand-logo");
                game.Picture(logoBox, "logo-" + Logo + "-" + brand.Substring(1), 52, 52);
                var info = Box(card, "wizard-brand-info");
                brandCardName = Label(info, game.Language.DisplayName("coName", names["coName"], Region, autoNames), "wizard-brand-name");
                var missionRow = FindTrait("mission", picks["mission"], Region);
                Label(info, missionRow?["name"]?.ToString() ?? "", "wizard-card-desc");
                var nums = Box(card, "wizard-brand-nums");
                Label(nums, game.Text("ui.wiz.card.cash"), "wizard-brand-cap");
                Label(nums, game.Text("ui.wiz.card.cashValue", ("币", basePreview.cur), ("金额", basePreview.cash)), "wizard-brand-cash");
                Label(nums, game.Text("ui.wiz.card.equity", ("股权", basePreview.equity)), "wizard-brand-eq");

                var chk = Box(body, "wizard-chkline");
                var toggle = new Toggle(game.Text("ui.wiz.tutorial") + game.Text("ui.wiz.tutorial.desc")) { value = Tutorial };
                toggle.AddToClassList("wizard-toggle");
                toggle.RegisterValueChangedCallback(change => Tutorial = change.newValue);
                chk.Add(toggle);
            }

            RefreshPreview();

            // Footer matching Web .wfoot
            var foot = Box(panel, "wizard-foot");
            var langBtn = game.Button(foot, "language", game.Language.English ? "中" : "EN", () => game.SetLanguage(!game.Language.English));
            langBtn.AddToClassList("wizard-lang-btn");
            var backBtn = game.Button(foot, "back", game.Text(Step == 0 ? "ui.back" : "ui.wiz.prev"), () =>
            {
                if (Step == 0) game.Title();
                else { Step--; game.Draw(); }
            });
            backBtn.AddToClassList("wizard-ghost-btn");
            if (Step == 1 && Left > 0)
                Label(foot, game.Text("ui.wiz.unspent", ("点数", Left)), "wizard-unspent");
            var nextBtn = game.Button(foot, "forward", game.Text(Step == 4 ? "ui.wiz.start" : "ui.wiz.next"), () =>
            {
                if (Step < 4) { Step++; game.Draw(); }
                else Start();
            });
            nextBtn.AddToClassList("wizard-next");
            if (Step == 4) nextBtn.AddToClassList("wizard-go");
        }

        private void Start()
        {
            var setup = new JsonObject { ["tutorial"] = Tutorial, ["logo"] = Logo, ["brand"] = brand };
            var values = new JsonObject();
            foreach (var attr in attrs) values[attr.Key] = attr.Value;
            foreach (var key in new[] { "region", "route", "track", "outfit" }) setup[key] = picks[key];
            foreach (var pair in names)
            {
                string value = pair.Value.Trim();
                if (value.Length == 0)
                {
                    value = game.Language.DefaultName(pair.Key);
                    autoNames |= ShellLanguage.NameBit(pair.Key);
                }
                setup[pair.Key] = value;
            }
            setup["autoNames"] = autoNames;
            setup["attrs"] = values;
            setup["traits"] = new JsonArray(groups.Select(key => (JsonNode)picks[key]).ToArray());
            game.Begin(setup);
        }
    }
}
