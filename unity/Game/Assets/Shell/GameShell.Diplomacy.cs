using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Ceo;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        internal string DipTarget = "openbi";
        internal string DipBottomTab = "pacts";
        internal string DipTerm = "compact";
        internal int DipDuration = 8;
        internal string DipBlockMethod = "gpu";
        internal bool DipMemoryOpen;
        internal string DipHoveredNode = "";
        internal string DipTalkDraft = "";
        internal bool DipLlmDemoMode;
        private GameState? dipDemoRestore;

        internal bool IsCeoConnected(string id) =>
            ceoTurn?.HasProvider(id) == true || (State?.CurrentCeoMonth?["ceos"]?[id]?["connected"] is System.Text.Json.Nodes.JsonValue connected && connected.TryGetValue<bool>(out var isConnected) && isConnected);

        internal bool IsCeoThinking(string id) => ceoTurn?.IsSpeaking(id) == true;

        internal bool HasAnyLlmActivity()
        {
            if (State?.Snapshot["ceoMonths"] is JsonObject months && months.Count > 0) return true;
            if (State?.Snapshot["rivals"] is JsonArray rivals)
                return rivals.Any(r => IsCeoConnected(r!["id"]!.ToString()));
            return false;
        }

        internal void CloseDiplomacy()
        {
            if (dipDemoRestore != null)
            {
                State = dipDemoRestore;
                dipDemoRestore = null;
                DipLlmDemoMode = false;
            }
            DipHoveredNode = "";
            DipTalkDraft = "";
            CloseLocal();
        }

        public void OpenDiplomacy(string? target = null, string? bottomTab = null)
        {
            if (State == null) return;
            if (!DipLlmDemoMode) EnsureCeoTurn();
            if (!string.IsNullOrEmpty(target)) DipTarget = target!;
            else if (string.IsNullOrEmpty(DipTarget) || (DipTarget != "player" && State.Snapshot["rivals"]!.AsArray().All(r => r!["id"]!.ToString() != DipTarget)))
                DipTarget = State.Snapshot["rivals"]!.AsArray()[0]!["id"]!.ToString();
            if (!string.IsNullOrEmpty(bottomTab)) DipBottomTab = bottomTab!;
            DipDuration = Mathf.Clamp(DipDuration, State.TreatyDurations.min, State.TreatyDurations.max);
            DipHoveredNode = "";
            Local("diplomacy", DrawDiplomacyModal, scroll: false, footerBack: false);
        }

        // Offline screenshot / UI audit hook: opens the LLM diplomacy view with recorded fake dialogue (zero network requests).
        public void OpenDiplomacyLlmDemo(string rivalId = "openbi")
        {
            if (State == null) return;
            dipDemoRestore ??= State;
            var snap = State.Snapshot.DeepClone().AsObject();
            int currentMonth = Math.Max(6, (int)Number(snap["t"]!));
            snap["t"] = currentMonth;
            if (snap["diplomacy"] is JsonObject dip)
            {
                dip["playerMonth"] = 0;
                if (dip["pacts"] is JsonArray pacts && pacts.Count == 0)
                {
                    pacts.Add(new JsonObject
                    {
                        ["members"] = new JsonArray("player", "misan"),
                        ["term"] = "compact",
                        ["until"] = currentMonth + 5,
                    });
                }
            }
            if (snap["rivals"] is JsonArray rivals)
            {
                foreach (var r in rivals)
                {
                    string rid = r!["id"]!.ToString();
                    if (rid == rivalId) { r["rel"] = 18; r["trust"] = 32; r["signed"] = true; }
                    else if (rid == "misan") { r["rel"] = 22; r["trust"] = 36; r["signed"] = true; }
                    else if (rid == "xai") { r["rel"] = -48; r["trust"] = -25; }
                }
            }
            bool en = Language.English;
            var memory = (snap["ceoMemory"] ??= new JsonObject()).AsObject();
            memory[rivalId] = new JsonObject
            {
                ["relationships"] = new JsonObject
                {
                    ["player"] = new JsonObject
                    {
                        ["rel"] = 18,
                        ["trust"] = 32,
                        ["grudge"] = en ? "Called out pricing at launch" : "发布会上暗讽过定价策略",
                        ["favor"] = en ? "Shared benchmark dataset" : "曾共享过评测基准集",
                    },
                },
                ["entries"] = new JsonArray(
                    new JsonObject { ["month"] = Math.Max(1, currentMonth - 2), ["target"] = "player", ["tag"] = "favor", ["text"] = en ? "Shared evaluation dataset before launch." : "上次新品前共享过评测数据集。" },
                    new JsonObject { ["month"] = Math.Max(1, currentMonth - 1), ["target"] = "player", ["tag"] = "grudge", ["text"] = en ? "Undermined API pricing in press interview." : "媒体专访里质疑了我方 API 定价。" },
                    new JsonObject { ["month"] = Math.Max(1, currentMonth - 1), ["target"] = "player", ["tag"] = "event", ["text"] = en ? "Discussed spare GPU cluster lease for next quarter." : "探讨过下季度闲置算力集群租用。" }
                ),
            };
            string mKey = currentMonth.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string prevKey = (currentMonth - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var ceos = new JsonObject();
            foreach (var r in snap["rivals"]!.AsArray())
            {
                string rid = r!["id"]!.ToString();
                bool connected = rid == rivalId || rid == "misan";
                var talks = new JsonArray();
                if (rid == rivalId)
                {
                    talks.Add(new JsonObject
                    {
                        ["id"] = $"month-{mKey}/{rivalId}/1",
                        ["player"] = en ? "Could we lease 16 GPUs at 85% market rate for 4 months?" : "能不能按市价 85% 租用 16 张卡，签 4 个月？",
                        ["reply"] = en ? "Deal — 16 GPUs at 85% rate works for our spare racks." : "可以，闲置机柜正好空着，按 85% 市价给你留 16 张卡。",
                        ["hidden"] = false,
                        ["accepted"] = false,
                        ["offer"] = new JsonObject { ["kind"] = "lease", ["value"] = 85, ["months"] = 4, ["quantity"] = 16 },
                    });
                    talks.Add(new JsonObject
                    {
                        ["id"] = $"month-{mKey}/{rivalId}/2",
                        ["player"] = en ? "Also let's co-brand next quarter's developer summit." : "另外下季度开发者大会咱们也可以顺便互推一下生态。",
                        ["reply"] = en ? "Sounds good in principle — let's revisit closer to the summit." : "原则上没问题，临近大会再看具体安排。",
                        ["hidden"] = false,
                        ["accepted"] = false,
                        ["status"] = "empty",
                    });
                }
                ceos[rid] = new JsonObject { ["connected"] = connected, ["talks"] = talks };
            }
            var prevCeos = new JsonObject
            {
                [rivalId] = new JsonObject
                {
                    ["connected"] = true,
                    ["decision"] = "external",
                    ["action"] = "open",
                    ["talks"] = new JsonArray(
                        new JsonObject
                        {
                            ["id"] = $"month-{prevKey}/{rivalId}/1",
                            ["player"] = en ? "Let's co-host a launch event this month." : "本月联合办一场模型发布会，互涨热度。",
                            ["reply"] = en ? "Agreed, joint PR benefits both teams." : "同意，联合公关对双方都有好处。",
                            ["hidden"] = false,
                            ["accepted"] = true,
                            ["offer"] = new JsonObject { ["kind"] = "pr", ["value"] = 2, ["months"] = 1, ["quantity"] = 1 },
                        },
                        new JsonObject
                        {
                            ["id"] = $"month-{prevKey}/{rivalId}/2",
                            ["player"] = en ? "Remember to keep our truce next month." : "下个月继续保持互不挖人。",
                            ["reply"] = en ? "We won't poach during the truce." : "放心，停挖期内不会动手。",
                            ["hidden"] = false,
                            ["accepted"] = true,
                            ["offer"] = new JsonObject { ["kind"] = "truce", ["value"] = 0, ["months"] = 3, ["quantity"] = 1 },
                        }
                    ),
                },
            };
            var ceoMonths = (snap["ceoMonths"] ??= new JsonObject()).AsObject();
            ceoMonths[prevKey] = new JsonObject
            {
                ["month"] = currentMonth - 1,
                ["ceos"] = prevCeos,
                ["receipt"] = "month-" + prevKey,
                ["summary"] = en ? "Joint PR settled smoothly; truce breach flagged on poaching." : "联合公关顺利履约；停挖约定因越线挖角被判违约。",
                ["report"] = new JsonArray(
                    new JsonObject { ["status"] = "applied", ["ref"] = $"month-{prevKey}/{rivalId}/1", ["reason"] = "无违约证据", ["terms"] = new JsonObject { ["kind"] = "pr", ["value"] = 2, ["months"] = 1, ["quantity"] = 1 } },
                    new JsonObject { ["status"] = "breach", ["ref"] = $"month-{prevKey}/{rivalId}/2", ["reason"] = en ? "Poaching occurred during active truce." : "停挖期内发生挖角行为。" }
                ),
            };
            ceoMonths[mKey] = new JsonObject { ["month"] = currentMonth, ["ceos"] = ceos, ["playerActions"] = new JsonArray() };
            State = new GameState(snap, Tables);
            DipLlmDemoMode = true;
            DipMemoryOpen = true;
            DipBottomTab = "talks";
            OpenDiplomacy(rivalId, "talks");
        }

        private string DipWhyText(string? code, double dipStart) => code switch
        {
            "over" => Language.Tr("对局已结束"),
            "notStarted" => Language.Tr("需至{日期}开启外交").Replace("{日期}", View.DateText(dipStart)),
            "usedThisMonth" => Language.Tr("本月外交行动已用完"),
            "hostile" => Language.Tr("敌对时拒绝谈判"),
            "noConsent" => Language.Tr("对方好感或信任不足"),
            "brokenTrust" => Language.Tr("对方曾失信或信任已破产"),
            "playerLowOpinion" => Language.Tr("我方对其评价过低"),
            "alreadyInPact" => Language.Tr("我方已有生效盟约"),
            "targetInPact" => Language.Tr("对方已有盟约"),
            "notLeader" => Language.Tr("需向盟主发起申请"),
            "blockadingYou" => Language.Tr("对方正在封锁我方"),
            "pactFull" => Language.Tr("盟约成员已达上限"),
            "notApproved" => Language.Tr("尚未获盟约成员同意"),
            "alliesDisapprove" => Language.Tr("盟友尚未全部认可"),
            "needAlly" => Language.Tr("需要盟友 ≥ 1"),
            "isAlly" => Language.Tr("对方为当前盟友"),
            "noEmbargoClause" => Language.Tr("当前盟约未含共同封锁条款"),
            "alreadyBlockading" => Language.Tr("盟约已有封锁目标"),
            "allyTrustLow" => Language.Tr("与盟友信任尚未达标"),
            "insufficientVotes" => Language.Tr("盟约投票赞成票不足"),
            "notBlockading" => Language.Tr("对方当前未封锁我方"),
            "noCash" => Language.Tr("资金不足"),
            "noEquity" => Language.Tr("股权不足"),
            "guarded" => Language.Tr("已在防护期内"),
            "waitRival" => Language.Tr("等待对方回应报价"),
            "waitNextMonth" => Language.Tr("下月才可继续出价"),
            "maxRounds" => Language.Tr("已达最大出价轮次"),
            "noPact" => Language.Tr("当前未加入盟约"),
            "noBlockade" => Language.Tr("当前未发起封锁"),
            _ => "",
        };

        private string DipOpinionSentence(string code) => code switch
        {
            "hostile" => Language.Tr("关系敌对，拒绝一切善意接触。"),
            "allied" => Language.Tr("当前盟友，彼此保持合作互信。"),
            "brokenTrust" => Language.Tr("曾有失信记录，信任恢复前不会再签约。"),
            "open" => Language.Tr("态度开放，愿意商谈结盟或停火。"),
            _ => Language.Tr("对你仍有戒心，需提高好感或信任才愿签约。"),
        };

        private string DipStatusLabel(string status) => View.DiplomacyText(status switch
        {
            "allied" => "allied",
            "hostile" => "hostile",
            _ => "neutral",
        });

        private static string DipRichSigned(double value)
        {
            int v = (int)Math.Round(value);
            string s = v > 0 ? "+" + v : v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return RichMarks.Wrap(s, v > 0 ? (bool?)true : v < 0 ? (bool?)false : (bool?)null);
        }

        private static Color DipEdgeColor(string status) => status switch
        {
            "allied" => new Color(0.373f, 0.827f, 0.604f, 1f),
            "hostile" => new Color(1f, 0.478f, 0.447f, 1f),
            _ => new Color(0.482f, 0.529f, 0.612f, 1f),
        };

        private void DrawDiplomacyModal(VisualElement panel)
        {
            var ov = View.DiplomacyOverview();
            var graph = View.DiplomacyGraph();
            int month = (int)Number(View.Snapshot["t"]!);
            double dipStart = Number(ov["dipStart"]!);
            int actionLeft = (int)Number(ov["actionLeft"]!);
            bool unlocked = (bool)ov["unlocked"]!;

            // Top bar
            var head = Box(panel, "dip-head");
            var titleBox = Box(head, "dip-title-row");
            Picture(titleBox, "icon-board", 20, 20);
            Label(titleBox, View.DiplomacyText("diplomacy"), "dip-title");
            string quotaText = !unlocked && month < dipStart
                ? Language.Tr("{日期}开启外交").Replace("{日期}", View.DateText(dipStart))
                : Language.Tr("本月可用外交行动") + $" {actionLeft}/1";
            var quota = Label(head, quotaText, "dip-quota");
            if (actionLeft > 0) quota.AddToClassList("on");

            bool selectedLlm = DipTarget != "player" && IsCeoConnected(DipTarget);
            if (selectedLlm)
            {
                var talksCount = State.CurrentCeoMonth?["ceos"]?[DipTarget]?["talks"]?.AsArray().Count ?? 0;
                int maxRounds = State.CeoLimit("rounds");
                var roundBadge = Label(head, Text("ceo.rounds", ("次数", talksCount), ("上限", maxRounds)), "dip-quota");
                roundBadge.AddToClassList("dip-rounds-badge");
            }

            var spacer = Box(head, "dip-head-spacer");
            spacer.pickingMode = PickingMode.Ignore;
            var langBtn = Button(head, "modal-language", Language.English ? "中文" : "EN", () => SetLanguage(!Language.English));
            langBtn.AddToClassList("pdx-lang");
            var closeBtn = Button(head, "close", "✕", CloseDiplomacy);
            closeBtn.AddToClassList("pdx-close");
            closeBtn.tooltip = Text("ui.back");

            // Middle main split
            var main = Box(panel, "dip-main");
            DrawDiplomacyGraph(main, graph);
            var detailPane = Scroll(main);
            detailPane.AddToClassList("dip-detail-pane");
            if (selectedLlm) DrawDiplomacyLlmPanel(detailPane, DipTarget);
            else DrawDiplomacyDetail(detailPane, DipTarget);

            // Bottom section
            DrawDiplomacyBottom(panel);
        }

        private void DrawDiplomacyGraph(VisualElement parent, JsonObject graph)
        {
            var pane = Box(parent, "dip-graph-pane");
            var wrap = Box(pane, "dip-graph-wrap");
            var nodes = graph["nodes"]!.AsArray();
            var edges = graph["edges"]!.AsArray();

            var rivals = nodes.Where(n => !(bool)n!["isPlayer"]!).ToArray();
            Vector2 NodePos(string id, float w, float h)
            {
                float cx = w * 0.5f, cy = h * 0.5f;
                if (id == "player") return new Vector2(cx, cy);
                int idx = Array.FindIndex(rivals, r => r!["id"]!.ToString() == id);
                if (idx < 0) return new Vector2(cx, cy);
                float rad = (-90f + idx * 60f) * Mathf.Deg2Rad;
                float rx = w * 0.34f, ry = h * 0.34f;
                return new Vector2(cx + rx * Mathf.Cos(rad), cy + ry * Mathf.Sin(rad));
            }

            var canvas = new VisualElement { pickingMode = PickingMode.Ignore };
            canvas.AddToClassList("dip-edge-canvas");
            wrap.Add(canvas);
            canvas.generateVisualContent += ctx =>
            {
                var rect = canvas.contentRect;
                if (rect.width <= 1 || rect.height <= 1) return;
                var pen = ctx.painter2D;
                Vector2 center = new Vector2(rect.width * 0.5f, rect.height * 0.5f);
                foreach (var edge in edges)
                {
                    string a = edge!["a"]!.ToString(), b = edge["b"]!.ToString();
                    string status = edge["status"]!.ToString();
                    bool dashed = (bool)edge["dashed"]!;
                    float trVal = (float)Number(edge["trust"]!);
                    bool hi = DipHoveredNode != "" && (a == DipHoveredNode || b == DipHoveredNode);
                    float alpha = DipHoveredNode == "" ? 0.85f : (hi ? 1f : 0.18f);
                    Color col = DipEdgeColor(status);
                    col.a = alpha;
                    float width = 1.6f + Mathf.Clamp01((trVal + 30f) / 130f) * 3.8f + (hi ? 1.2f : 0f);
                    pen.strokeColor = col;
                    pen.lineWidth = width;
                    pen.lineCap = LineCap.Round;
                    Vector2 p1 = NodePos(a, rect.width, rect.height);
                    Vector2 p2 = NodePos(b, rect.width, rect.height);
                    if (!dashed)
                    {
                        pen.BeginPath();
                        pen.MoveTo(p1);
                        pen.LineTo(p2);
                        pen.Stroke();
                    }
                    else
                    {
                        Vector2 d = p2 - p1;
                        float len = d.magnitude;
                        if (len < 1f) continue;
                        float distCenter = Mathf.Abs((center.x - p1.x) * d.y - (center.y - p1.y) * d.x) / len;
                        Vector2 ctrl = (p1 + p2) * 0.5f;
                        if (distCenter < 44f)
                        {
                            Vector2 normal = new Vector2(-d.y / len, d.x / len);
                            ctrl += normal * 56f;
                        }
                        DrawDashedCurve(pen, p1, ctrl, p2, 7f, 5f);
                    }
                }
            };

            var nodeViews = new List<(string id, VisualElement el)>();
            const float nodeW = 128f, nodeH = 52f;
            foreach (var n in nodes)
            {
                string id = n!["id"]!.ToString();
                bool isPlayer = (bool)n["isPlayer"]!;
                string status = n["status"]!.ToString();
                bool hostile = (bool)n["hostile"]!;
                bool blockaded = (bool)n["blockaded"]!;
                bool llm = !isPlayer && IsCeoConnected(id);
                string title = (llm ? "✨ " : "") + n["name"]!.ToString();
                var btn = Button(wrap, "dip-node:" + id, "", () => { DipTarget = id; Draw(); });
                btn.AddToClassList("dip-node");
                btn.AddToClassList(isPlayer ? "me" : status);
                if (DipTarget == id) btn.AddToClassList("on");
                btn.style.width = nodeW;
                btn.style.height = nodeH;
                Label(btn, title, "dip-node-name").pickingMode = PickingMode.Ignore;
                var meta = Box(btn, "dip-node-meta");
                meta.pickingMode = PickingMode.Ignore;
                string badgeText = isPlayer ? Language.Tr("我方") : DipStatusLabel(status);
                var pill = Label(meta, badgeText, "dip-pill");
                pill.AddToClassList(isPlayer ? "me" : status);
                pill.pickingMode = PickingMode.Ignore;
                if (hostile) Label(meta, "☠", "dip-ni-hostile").pickingMode = PickingMode.Ignore;
                if (blockaded) Label(meta, "🚫", "dip-ni-block").pickingMode = PickingMode.Ignore;

                btn.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (DipHoveredNode == id) return;
                    DipHoveredNode = id;
                    canvas.MarkDirtyRepaint();
                });
                btn.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    if (DipHoveredNode != id) return;
                    DipHoveredNode = "";
                    canvas.MarkDirtyRepaint();
                });
                nodeViews.Add((id, btn));
            }

            void PositionNodes(float w, float h)
            {
                if (w <= 1 || h <= 1) return;
                foreach (var (id, el) in nodeViews)
                {
                    Vector2 p = NodePos(id, w, h);
                    el.style.left = Mathf.Clamp(p.x - nodeW * 0.5f, 2f, Mathf.Max(2f, w - nodeW - 2f));
                    el.style.top = Mathf.Clamp(p.y - nodeH * 0.5f, 2f, Mathf.Max(2f, h - nodeH - 2f));
                }
            }
            PositionNodes(446f, 326f);
            wrap.RegisterCallback<GeometryChangedEvent>(_ => PositionNodes(wrap.contentRect.width, wrap.contentRect.height));

            var legend = Box(pane, "dip-legend");
            void LegendItem(string colorCls, bool dashed, string label)
            {
                var item = Box(legend, "dip-legend-item");
                var swatch = Box(item, "dip-legend-line");
                swatch.AddToClassList(colorCls);
                if (dashed) swatch.AddToClassList("dash");
                Label(item, label, "dip-legend-text");
            }
            LegendItem("good", false, View.DiplomacyText("allied"));
            LegendItem("mid", false, View.DiplomacyText("neutral"));
            LegendItem("bad", false, View.DiplomacyText("hostile"));
            LegendItem("mid", true, Language.Tr("对手间关系"));
            Label(legend, Language.Tr("线宽＝信任"), "dip-legend-text");
        }

        private static void DrawDashedCurve(Painter2D pen, Vector2 p0, Vector2 ctrl, Vector2 p1, float dashLen, float gapLen)
        {
            const int steps = 28;
            Vector2 prev = p0;
            bool draw = true;
            float remaining = dashLen;
            pen.BeginPath();
            pen.MoveTo(p0);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1f - t;
                Vector2 next = u * u * p0 + 2f * u * t * ctrl + t * t * p1;
                Vector2 cur = prev;
                float seg = Vector2.Distance(cur, next);
                while (seg > 0.001f)
                {
                    if (seg <= remaining)
                    {
                        if (draw) pen.LineTo(next);
                        else pen.MoveTo(next);
                        remaining -= seg;
                        seg = 0f;
                    }
                    else
                    {
                        Vector2 mid = Vector2.Lerp(cur, next, remaining / seg);
                        if (draw) pen.LineTo(mid);
                        else pen.MoveTo(mid);
                        cur = mid;
                        seg -= remaining;
                        draw = !draw;
                        remaining = draw ? dashLen : gapLen;
                    }
                }
                prev = next;
            }
            pen.Stroke();
        }

        private void ExecuteDipAction(string actionId)
        {
            if (DipLlmDemoMode) return;
            int month = (int)Number(State.Snapshot["t"]!);
            if (State.ExecuteDiplomacy("player", actionId, month))
            {
                Store.SaveGame(State);
                Cue("click");
                Draw();
            }
        }

        private void DrawDipActionCard(VisualElement grid, string id, string title, string sub, double cost, string? actionId, string whyText, Action<VisualElement>? extra = null, bool danger = false)
        {
            bool off = !string.IsNullOrEmpty(whyText) || string.IsNullOrEmpty(actionId);
            var card = Box(grid, "dip-act-card");
            if (off) card.AddToClassList("off");
            if (danger) card.AddToClassList("danger");
            var head = Box(card, "dip-act-head");
            Label(head, title, "dip-act-title");
            if (cost > 0) Label(head, View.Currency(cost), "dip-card-cost");
            if (!string.IsNullOrEmpty(sub)) Label(card, sub, "dip-act-sub");
            extra?.Invoke(card);
            if (off) Label(card, whyText, "dip-act-why");
            var btn = Button(card, "dip-exec:" + id, off ? Language.Tr("暂不可用") : Language.Tr("执行"), () => { if (!string.IsNullOrEmpty(actionId)) ExecuteDipAction(actionId!); }, !off);
            btn.AddToClassList("btn-sm");
            if (!off) btn.AddToClassList("dip-exec-go");
        }

        private void DrawDiplomacyDetail(VisualElement pane, string targetId)
        {
            var st = View.DiplomacyTargetState(targetId, DipDuration, DipTerm, DipBlockMethod);
            if (st == null) return;
            double dipStart = Number(st["dipStart"]!);
            if ((bool)st["isPlayer"]!)
            {
                var head = Box(pane, "dip-detail-head");
                var info = Box(head, "dip-head-info");
                var titleRow = Box(info, "dip-head-title");
                Label(titleRow, st["name"]!.ToString(), "dip-detail-name");
                var badge = Label(titleRow, Language.Tr("我方"), "dip-pill");
                badge.AddToClassList("me");
                var p = st["pact"] as JsonObject;
                if (p != null)
                {
                    string members = string.Join(" / ", p["members"]!.AsArray().Select(m => m!["name"]!.ToString()));
                    Label(info, Language.Tr("当前盟约：{成员} · 至{日期}").Replace("{成员}", members).Replace("{日期}", View.DateText(Number(p["until"]!))), "dip-meta-line");
                }
                else Label(info, Language.Tr("当前未加入任何盟约"), "dip-meta-line");
                Label(info, $"{View.DiplomacyText("res")} +{Number(st["talentRes"]!)} · {View.DiplomacyText("biz")} +{Number(st["talentBiz"]!)}", "dip-meta-line");

                Label(pane, Language.Tr("可用外交行动"), "dip-section-h");
                var grid = Box(pane, "dip-actions-grid");
                if (p != null)
                {
                    string leaveWhy = DipWhyText((string?)st["leaveWhy"], dipStart);
                    DrawDipActionCard(grid, "leave", Language.Tr("退出当前盟约"),
                        p["targetName"] != null ? Language.Tr("封锁期间退出将构成背刺") : p["clausesText"]!.ToString(),
                        0, (string?)st["leaveId"], leaveWhy, null, p["targetName"] != null);
                    if (st["tradeId"] != null)
                    {
                        DrawDipActionCard(grid, "trade", Language.Tr("私下与{目标}交易").Replace("{目标}", p["targetName"]!.ToString()),
                            Language.Tr("出卖封锁盟约换取资金（构成背刺）"), 0, (string?)st["tradeId"], DipWhyText((string?)st["tradeWhy"], dipStart), null, true);
                    }
                }
                var guards = st["guards"]!.AsArray();
                if (guards.Count == 0 && p == null)
                {
                    Label(pane, Language.Tr("暂无可防守的关键人物"), "empty-copy");
                    return;
                }
                foreach (var g in guards)
                {
                    string person = g!["person"]!.ToString();
                    string pname = g["name"]!.ToString();
                    string sub = g["guardedUntil"] != null
                        ? Language.Tr("防护至{日期}").Replace("{日期}", View.DateText(Number(g["guardedUntil"]!)))
                        : Language.Tr("可防挖角并终止针对此人的竞价");
                    DrawDipActionCard(grid, "train:" + person, Language.Tr("培养留任 · {人选}").Replace("{人选}", pname), sub,
                        Number(g["trainCost"]!), g["trainId"]!.ToString(), DipWhyText((string?)g["trainWhy"], dipStart));
                    DrawDipActionCard(grid, "equity:" + person, Language.Tr("股权激励 · {人选}").Replace("{人选}", pname),
                        $"{sub} · -{Number(g["equityPct"]!)}%", 0, g["equityId"]!.ToString(), DipWhyText((string?)g["equityWhy"], dipStart));
                }
                return;
            }

            string id = st["id"]!.ToString();
            string status = st["status"]!.ToString();
            double rel = Number(st["rel"]!), trVal = Number(st["trust"]!);
            var dHead = Box(pane, "dip-detail-head");
            Avatar(dHead, Look.Of(id, "biz"), 60);
            var dInfo = Box(dHead, "dip-head-info");
            var dTitle = Box(dInfo, "dip-head-title");
            Label(dTitle, st["name"]!.ToString(), "dip-detail-name");
            var sPill = Label(dTitle, DipStatusLabel(status), "dip-pill");
            sPill.AddToClassList(status);
            if ((bool)st["blockaded"]!)
            {
                var bPill = Label(dTitle, Language.Tr("被封锁"), "dip-pill");
                bPill.AddToClassList("hostile");
            }
            Label(dInfo, $"{st["boss"]} · {st["style"]} · #{Number(st["rank"]!)} ({GameState.DisplayFixed(Number(st["bench"]!), 1)})", "dip-meta-line");
            var ceoRow = View.Leaderboard(true).FirstOrDefault(row => row?["ceo"]?["id"]?.ToString() == id)?["ceo"];
            if (ceoRow?["recent"] != null) Label(dInfo, ceoRow["recent"]!.ToString(), "dip-meta-line");

            var meters = Box(pane, "dip-meters");
            void DrawMeter(string label, double value, bool isTrust)
            {
                var row = Box(meters, "dip-meter-row");
                Label(row, label, "dip-meter-key");
                var track = Box(row, "meter");
                var fill = Box(track, "fill");
                fill.style.width = Length.Percent((float)Math.Max(0, Math.Min(100, (value + 100) * 0.5)));
                fill.style.backgroundColor = isTrust
                    ? (value >= 30 ? new Color(0.373f, 0.827f, 0.604f, 1f) : value < 0 ? new Color(1f, 0.478f, 0.447f, 1f) : new Color(0.949f, 0.769f, 0.427f, 1f))
                    : (value >= 0 ? new Color(0.373f, 0.827f, 0.604f, 1f) : new Color(1f, 0.478f, 0.447f, 1f));
                Label(row, DipRichSigned(value), "dip-mv");
            }
            DrawMeter(Language.Tr("好感"), rel, false);
            DrawMeter(Language.Tr("信任"), trVal, true);

            var opBox = Box(pane, "dip-opinion-box");
            Label(opBox, $"{Text("ceo.opinion")}：{DipOpinionSentence(st["opinionCode"]!.ToString())}", "dip-opinion-text");
            if ((bool)st["invited"]!)
            {
                var invPill = Label(opBox, Language.Tr("已向你发出盟约邀请"), "dip-pill");
                invPill.AddToClassList("allied");
            }
            if (st["otherPact"] is JsonObject op)
            {
                string members = string.Join(" / ", op["members"]!.AsArray().Select(m => m!.ToString()));
                Label(opBox, Language.Tr("所属盟约：{成员} · 至{日期}").Replace("{成员}", members).Replace("{日期}", View.DateText(Number(op["until"]!))), "dip-meta-line");
            }

            Label(pane, Language.Tr("可用外交行动"), "dip-section-h");
            var actGrid = Box(pane, "dip-actions-grid");

            var pa = st["pactAction"]!;
            string pKind = pa["kind"]!.ToString();
            string pWhy = DipWhyText((string?)pa["why"], dipStart);
            if (pKind == "accept")
                DrawDipActionCard(actGrid, "accept", Language.Tr("接受盟约邀请"), Language.Tr("接受对方发来的盟约提案"), Number(pa["cost"]!), pa["id"]!.ToString(), pWhy);
            else if (pKind == "leave")
                DrawDipActionCard(actGrid, "leave", Language.Tr("退出盟约"), (bool?)pa["betrays"] == true ? Language.Tr("封锁期间退出将构成背刺") : Language.Tr("和平退出当前盟约"), Number(pa["cost"]!), pa["id"]!.ToString(), pWhy, null, (bool?)pa["betrays"] == true);
            else if (pKind == "approve")
                DrawDipActionCard(actGrid, "approve", Language.Tr("同意接纳加入"), Language.Tr("同意对方加入我方所在盟约"), Number(pa["cost"]!), pa["id"]!.ToString(), pWhy);
            else if (pKind == "join")
                DrawDipActionCard(actGrid, "join", Language.Tr("申请加入盟约"), (st["otherPact"]?["clausesText"]?.ToString()) ?? "", Number(pa["cost"]!), pa["id"]!.ToString(), pWhy);
            else
            {
                var treaties = View.TreatyOptions();
                var treatyIds = treaties.Select(t => t!["id"]!.ToString()).ToList();
                var treatyLabels = treaties.Select(t => t!["label"]!.ToString()).ToList();
                int termIdx = Math.Max(0, treatyIds.IndexOf(DipTerm));
                var dur = View.TreatyDurations;
                var monthOpts = Enumerable.Range(dur.min, dur.max - dur.min + 1).Select(m => m + Language.Tr("个月")).ToList();
                int durIdx = Mathf.Clamp(DipDuration - dur.min, 0, monthOpts.Count - 1);
                DrawDipActionCard(actGrid, "ally", Language.Tr("提议结盟"), Language.Tr("缔结双边盟约并建立长期互信"), Number(pa["cost"]!), pa["id"]!.ToString(), pWhy, card =>
                {
                    var row = Box(card, "dip-inline-ctrls");
                    var termField = new DropdownField(treatyLabels, termIdx) { name = "dip-term" };
                    termField.AddToClassList("dip-select-sm");
                    termField.RegisterValueChangedCallback(e => { int i = treatyLabels.IndexOf(e.newValue); if (i >= 0) { DipTerm = treatyIds[i]; Draw(); } });
                    var durField = new DropdownField(monthOpts, durIdx) { name = "dip-duration" };
                    durField.AddToClassList("dip-select-dur");
                    durField.RegisterValueChangedCallback(e => { int i = monthOpts.IndexOf(e.newValue); if (i >= 0) { DipDuration = dur.min + i; Draw(); } });
                    row.Add(termField);
                    row.Add(durField);
                });
            }

            var ba = st["blockAction"]!;
            if (ba["kind"]!.ToString() == "trade")
            {
                DrawDipActionCard(actGrid, "trade", Language.Tr("私下交易"), Language.Tr("背刺盟友并向封锁目标换取收益"), Number(ba["cost"]!), ba["id"]!.ToString(), DipWhyText((string?)ba["why"], dipStart), null, true);
            }
            else
            {
                DrawDipActionCard(actGrid, "block", Language.Tr("发起封锁"), View.DiplomacyText(DipBlockMethod), Number(ba["cost"]!), ba["id"]!.ToString(), DipWhyText((string?)ba["why"], dipStart), card =>
                {
                    var pills = Box(card, "dip-method-pills");
                    foreach (var (mId, mName) in new[] { ("gpu", Language.Tr("算力")), ("eco", Language.Tr("生态")), ("press", Language.Tr("舆论")) })
                    {
                        var pillBtn = Button(pills, "dip-method:" + mId, mName, () => { DipBlockMethod = mId; Draw(); }, true, DipBlockMethod == mId);
                        pillBtn.AddToClassList("dip-mpill");
                    }
                });
            }

            var na = st["negotiateAction"]!;
            DrawDipActionCard(actGrid, "negotiate", Language.Tr("商谈解除封锁"), Language.Tr("与对方盟主沟通以平和解除封锁"), Number(na["cost"]!), na["id"]!.ToString(), DipWhyText((string?)na["why"], dipStart));

            var ra = st["reportAction"]!;
            DrawDipActionCard(actGrid, "report", Language.Tr("举报垄断"), Language.Tr("向监管举报对方封锁联盟并施压"), Number(ra["cost"]!), ra["id"]!.ToString(), DipWhyText((string?)ra["why"], dipStart));

            if (st["bribeAction"] is JsonObject bri)
                DrawDipActionCard(actGrid, "bribe", Language.Tr("出价策反"), Language.Tr("收买该成员脱离对我方的封锁"), Number(bri["cost"]!), bri["id"]!.ToString(), DipWhyText((string?)bri["why"], dipStart));

            foreach (var po in st["poachActions"]!.AsArray())
            {
                string kind = po!["kind"]!.ToString();
                string person = po["person"]!.ToString();
                string pName = po["personName"]!.ToString();
                string title = kind == "poach" ? Language.Tr("挖角 · {人选}").Replace("{人选}", pName)
                    : kind == "counter" ? Language.Tr("反报价 · {人选}").Replace("{人选}", pName)
                    : Language.Tr("追加报价 · {人选}").Replace("{人选}", pName);
                bool willBetray = (bool?)po["willBetray"] == true;
                string sub = kind == "poach"
                    ? (willBetray ? Language.Tr("挖角当前盟友将立刻构成背刺") : Language.Tr("挖走核心高管可提升我方能力"))
                    : Language.Tr("第 {回合}/{上限} 轮竞价").Replace("{回合}", po["round"]!.ToString()).Replace("{上限}", po["maxRounds"]!.ToString());
                DrawDipActionCard(actGrid, kind + ":" + person, title, sub, Number(po["cost"]!), po["id"]!.ToString(), DipWhyText((string?)po["why"], dipStart), null, willBetray);
            }
        }

        private string DescribeTermsWithLimits(JsonNode terms, JsonObject limits)
        {
            string baseDesc = DescribeTerms(terms);
            string kind = terms["kind"]!.ToString();
            if (limits[kind] is not JsonObject lim) return baseDesc;
            string minVal = lim["min"]!.ToString(), maxVal = lim["max"]!.ToString();
            string minM = lim["minMonths"]!.ToString(), maxM = lim["months"]!.ToString();
            string minQ = lim["minQuantity"]!.ToString(), maxQ = lim["quantity"]!.ToString();
            string detail = Language.Tr("数值 {值}（{下限}~{上限}）· 期限 {月}月（{最短}~{最长}）· 数量 {量}（{最少}~{最多}）")
                .Replace("{值}", terms["value"]!.ToString()).Replace("{下限}", minVal).Replace("{上限}", maxVal)
                .Replace("{月}", terms["months"]!.ToString()).Replace("{最短}", minM).Replace("{最长}", maxM)
                .Replace("{量}", terms["quantity"]!.ToString()).Replace("{最少}", minQ).Replace("{最多}", maxQ);
            return baseDesc + "\n" + detail;
        }

        private void AcceptLlmOffer(string id, int index)
        {
            bool ok = DipLlmDemoMode ? State.AcceptOffer(id, index) : ceoTurn?.Accept(id, index) == true;
            if (ok)
            {
                if (!DipLlmDemoMode) Store.SaveGame(State);
                Draw();
            }
        }

        private void SendLlmTalk(string id, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var talks = State.CurrentCeoMonth?["ceos"]?[id]?["talks"] as JsonArray;
            int max = State.CeoLimit("rounds");
            if (talks == null || talks.Count >= max) return;
            if (DipLlmDemoMode)
            {
                string clean = State.FictionText(text.Trim());
                talks.Add(new JsonObject
                {
                    ["id"] = State.RulingId + "/" + id + "/" + (talks.Count + 1),
                    ["player"] = clean,
                    ["reply"] = Language.English
                        ? "Understood. Let's keep that on the record for this month's review."
                        : "明白，这段提议我会记入本月谈判记录，月末再看最终落地。",
                    ["hidden"] = false,
                    ["accepted"] = false,
                    ["status"] = "empty",
                });
                DipTalkDraft = "";
                Draw();
                return;
            }
            if (ceoTurn == null || !ceoTurn.CanTalk(id)) return;
            var session = ceoTurn;
            var task = session.Talk(id, text, TimeSpan.FromSeconds(WaitSeconds));
            DipTalkDraft = "";
            Store.SaveGame(State);
            Draw();
            WaitAndRefreshTalk(session, task);
        }

        private async void WaitAndRefreshTalk(CeoTurn session, System.Threading.Tasks.Task<bool> task)
        {
            if (await task && ceoTurn == session && !DipLlmDemoMode) Store.SaveGame(State);
            if (this && ScreenId == "local" && LocalId == "diplomacy") Draw();
        }

        private void DrawDiplomacyLlmPanel(VisualElement pane, string id)
        {
            string query = !string.IsNullOrWhiteSpace(DipTalkDraft) ? DipTalkDraft
                : (State.CurrentCeoMonth?["ceos"]?[id]?["talks"]?.AsArray().LastOrDefault()?["player"]?.ToString() ?? "");
            var ctx = View.CeoContext(id, "player", query);
            var talks = ctx["talks"] as JsonArray ?? new JsonArray();
            var memories = ctx["memories"] as JsonArray ?? new JsonArray();
            var limits = ctx["limits"] as JsonObject ?? new JsonObject();
            int maxRounds = State.CeoLimit("rounds");
            bool thinking = IsCeoThinking(id);

            var targetState = View.DiplomacyTargetState(id);
            double rel = targetState != null ? Number(targetState["rel"]!) : Number(ctx["attitude"]!);
            double trVal = targetState != null ? Number(targetState["trust"]!) : Number(ctx["trust"]!);
            string rankLine = targetState != null
                ? $"{ctx["boss"]} · {ctx["persona"]} · #{Number(targetState["rank"]!)} ({GameState.DisplayFixed(Number(targetState["bench"]!), 1)})"
                : $"{ctx["boss"]} · {ctx["persona"]}";

            // Top CEO header
            var head = Box(pane, "dip-detail-head");
            Avatar(head, Look.Of(id, "biz"), 56);
            var info = Box(head, "dip-head-info");
            var titleRow = Box(info, "dip-head-title");
            Label(titleRow, "✨ " + ctx["company"]!.ToString(), "dip-detail-name");
            var llmBadge = Label(titleRow, Language.Tr("大模型接管"), "dip-pill");
            llmBadge.AddToClassList("allied");
            if (thinking)
            {
                var thinkBadge = Label(titleRow, Language.Tr("思考中…"), "dip-pill");
                thinkBadge.AddToClassList("me");
            }
            Label(info, rankLine, "dip-meta-line");

            // 4 Metrics: 好感 / 信任 / 记仇 / 人情
            var playerRel = ctx["relationships"]?["player"];
            string grudge = (string?)playerRel?["grudge"] ?? "";
            string favor = (string?)playerRel?["favor"] ?? "";
            var moodGrid = Box(pane, "dip-llm-stats");
            void StatPill(string label, string value, string cls)
            {
                var cell = Box(moodGrid, "dip-llm-stat");
                Label(cell, label, "dip-llm-stat-k");
                var v = Label(cell, value, "dip-llm-stat-v");
                if (cls != "") v.AddToClassList(cls);
            }
            StatPill(Language.Tr("好感"), DipRichSigned(rel), "");
            StatPill(Language.Tr("信任"), DipRichSigned(trVal), "");
            StatPill(Language.Tr("记仇"), string.IsNullOrEmpty(grudge) ? Language.Tr("无") : grudge, string.IsNullOrEmpty(grudge) ? "" : "bad");
            StatPill(Language.Tr("人情"), string.IsNullOrEmpty(favor) ? Language.Tr("无") : favor, string.IsNullOrEmpty(favor) ? "" : "good");

            // Collapsible RAG memories: 他记得的事
            var memBox = Box(pane, "dip-rag-box");
            string togglePrefix = DipMemoryOpen ? "▼ " : "▶ ";
            var memBtn = Button(memBox, "dip-mem-toggle", togglePrefix + Language.Tr("他记得的事") + $" ({memories.Count})", () =>
            {
                DipMemoryOpen = !DipMemoryOpen;
                Draw();
            });
            memBtn.AddToClassList("dip-rag-toggle");
            if (DipMemoryOpen)
            {
                var memList = Box(memBox, "dip-rag-list");
                if (memories.Count == 0)
                {
                    Label(memList, Language.Tr("暂无检索到的相关记忆"), "dip-act-sub");
                }
                else
                {
                    foreach (var m in memories)
                    {
                        var row = Box(memList, "dip-rag-item");
                        string tag = m!["tag"]?.ToString() switch
                        {
                            "grudge" => Language.Tr("记仇"),
                            "favor" => Language.Tr("人情"),
                            "summary" => Language.Tr("摘要"),
                            _ => Language.Tr("事件"),
                        };
                        int memMonth = Math.Max(1, (int)Number(m["month"]!));
                        Label(row, $"{View.DateText(memMonth)} · {tag}", "dip-rag-meta");
                        Label(row, m["text"]!.ToString(), "dip-rag-text");
                    }
                }
            }

            // Chat bubbles
            var chatBox = Box(pane, "dip-chat-box");
            if (talks.Count == 0)
            {
                Label(chatBox, Language.Tr("本月尚未开始谈判，可在下方选择快捷提议或输入内容。"), "dip-act-sub");
            }
            else
            {
                for (int i = 0; i < talks.Count; i++)
                {
                    var talk = talks[i]!;
                    var pBubble = Box(chatBox, "dip-bubble");
                    pBubble.AddToClassList("dip-bubble-player");
                    Label(pBubble, talk["player"]!.ToString(), "dip-bubble-text");

                    var cBubble = Box(chatBox, "dip-bubble");
                    cBubble.AddToClassList("dip-bubble-ceo");
                    bool isPendingReply = thinking && i == talks.Count - 1 && string.IsNullOrEmpty(talk["reply"]?.ToString());
                    if ((bool?)talk["hidden"] == true)
                    {
                        Label(cBubble, Language.Tr("（已隐藏一条回复）"), "dip-act-sub");
                    }
                    else if (isPendingReply)
                    {
                        Label(cBubble, Language.Tr("思考中…"), "dip-bubble-text");
                    }
                    else
                    {
                        string reply = talk["reply"]?.ToString() ?? "";
                        Label(cBubble, reply != "" ? reply : Ai("net"), "dip-bubble-text");
                        bool hasValidOffer = State.ValidTerms(talk["offer"]);
                        string tagText = hasValidOffer
                            ? ((bool?)talk["accepted"] == true ? Ai("accepted") : talk["status"]?.ToString() == "rejected" ? Ai("rejected") : Language.Tr("待签条款"))
                            : Language.Tr("空谈，只写进月报");
                        var tag = Label(cBubble, tagText, "dip-bubble-tag");
                        if (hasValidOffer && (bool?)talk["accepted"] == true) tag.AddToClassList("good");
                        else if (!hasValidOffer) tag.AddToClassList("dip-empty-tag");
                    }
                }
            }

            // Pending proposal card
            var propCard = Box(pane, "dip-proposal-card");
            Label(propCard, Language.Tr("待签提案"), "dip-proposal-title");
            int listedProposals = 0;
            for (int i = 0; i < talks.Count; i++)
            {
                int idx = i;
                var talk = talks[i]!;
                bool isPendingReply = thinking && i == talks.Count - 1 && string.IsNullOrEmpty(talk["reply"]?.ToString());
                if (isPendingReply) continue;
                listedProposals++;
                var item = Box(propCard, "dip-proposal-item");
                if (State.ValidTerms(talk["offer"]))
                {
                    var offer = talk["offer"]!;
                    Label(item, DescribeTermsWithLimits(offer, limits), "dip-proposal-terms");
                    bool accepted = (bool?)talk["accepted"] == true;
                    bool declined = talk["status"]?.ToString() == "rejected";
                    bool canAct = !accepted && !declined && (DipLlmDemoMode || ceoTurn?.CanTalk(id) == true);
                    var btnRow = Box(item, "dip-proposal-btns");
                    if (accepted)
                    {
                        Label(btnRow, Ai("accepted"), "dip-pill-good");
                    }
                    else if (declined)
                    {
                        Label(btnRow, Ai("rejected"), "dip-pill-bad");
                    }
                    else
                    {
                        var accBtn = Button(btnRow, "dip-accept:" + idx, Language.Tr("签约"), () => AcceptLlmOffer(id, idx), canAct);
                        accBtn.AddToClassList("btn-sm");
                        accBtn.AddToClassList("dip-exec-go");
                        var cntBtn = Button(btnRow, "dip-counter:" + idx, Language.Tr("还价"), () =>
                        {
                            DipTalkDraft = Language.Tr("关于{条款}，我希望再调整一下条件：").Replace("{条款}", TermTitle(offer));
                            Draw();
                        }, canAct && talks.Count < maxRounds);
                        cntBtn.AddToClassList("btn-sm");
                        var rejBtn = Button(btnRow, "dip-decline:" + idx, Language.Tr("拒绝"), () =>
                        {
                            var liveTalk = State.CurrentCeoMonth?["ceos"]?[id]?["talks"]?[idx];
                            if (liveTalk != null) liveTalk["status"] = "rejected";
                            if (!DipLlmDemoMode) Store.SaveGame(State);
                            Draw();
                        }, canAct);
                        rejBtn.AddToClassList("btn-sm");
                    }
                }
                else
                {
                    string snippet = talk["player"]!.ToString();
                    if (snippet.Length > 34) snippet = snippet.Substring(0, 34) + "…";
                    Label(item, snippet, "dip-act-sub");
                    Label(item, Language.Tr("空谈，只写进月报"), "dip-empty-badge");
                }
            }
            if (listedProposals == 0)
            {
                Label(propCard, Language.Tr("暂无待签条款，对话中达成白名单条款后会在此汇总。"), "dip-act-sub");
            }

            // Quick proposal tags
            var quickRow = Box(pane, "dip-quick-row");
            string otherTarget = View.Snapshot["rivals"]!.AsArray()
                .Select(r => new { id = r!["id"]!.ToString(), name = r["name"]!.ToString(), bench = Number(r["bench"]!) })
                .Where(r => r.id != id)
                .OrderByDescending(r => r.bench)
                .FirstOrDefault()?.name ?? "xAI";
            void QuickChip(string key, string label, string prompt)
            {
                var qBtn = Button(quickRow, "dip-quick:" + key, label, () => { DipTalkDraft = prompt; Draw(); }, !thinking && talks.Count < maxRounds);
                qBtn.AddToClassList("dip-quick-chip");
            }
            QuickChip("ally", Language.Tr("提议结盟"), Language.Tr("我们签一份互不挖人与算力租用协议怎么样？"));
            QuickChip("block", Language.Tr("拉他封锁某家"), Language.Tr("我们联手对 {目标} 发起封锁如何？").Replace("{目标}", otherTarget));
            QuickChip("bribe", Language.Tr("开出反水价"), Language.Tr("如果站到我方这边，我们可以给算力折扣和联合公关支持。"));
            QuickChip("chat", Language.Tr("闲聊"), Language.Tr("最近产品和模型训练进展怎么样？今天先聊聊近况。"));

            // Input + Send composer
            var composer = Box(pane, "dip-composer");
            var input = new TextField { name = "dip-ceo-input", maxLength = State.CeoLimit("message"), value = DipTalkDraft };
            input.AddToClassList("dip-input");
            input.RegisterValueChangedCallback(e => DipTalkDraft = e.newValue);
            composer.Add(input);
            bool canSend = !thinking && talks.Count < maxRounds && (DipLlmDemoMode || ceoTurn?.CanTalk(id) == true);
            var sendBtn = Button(composer, "dip-send:" + id, thinking ? Language.Tr("思考中…") : Ai("send"), () => SendLlmTalk(id, input.value), canSend);
            sendBtn.AddToClassList("dip-send-btn");
            if (canSend) sendBtn.AddToClassList("dip-exec-go");
        }

        private void DrawDiplomacyBottom(VisualElement panel)
        {
            var bot = View.DiplomacyBottomData();
            var pacts = bot["pacts"]!.AsArray();
            var blockades = bot["blockades"]!.AsArray();
            var bids = bot["bids"]!.AsArray();
            var people = bot["people"]!.AsArray();
            bool showTalks = HasAnyLlmActivity();
            if (!showTalks && DipBottomTab == "talks") DipBottomTab = "pacts";

            int talkRecordCount = 0;
            if (showTalks && View.Snapshot["ceoMonths"] is JsonObject ceoMonthsCount)
                foreach (var m in ceoMonthsCount)
                    if (m.Value?["ceos"] is JsonObject cMap)
                        foreach (var c in cMap)
                            talkRecordCount += c.Value?["talks"]?.AsArray().Count ?? 0;

            var bottom = Box(panel, "dip-bottom");
            var tabRow = Box(bottom, "dip-btabs");
            void BottomTab(string id, string label, int count)
            {
                var btn = Button(tabRow, "dip-btab:" + id, $"{label} ({count})", () => { DipBottomTab = id; Draw(); }, true, DipBottomTab == id);
                btn.AddToClassList("dip-btab");
            }
            BottomTab("pacts", Language.Tr("盟约"), pacts.Count);
            BottomTab("blockades", Language.Tr("封锁"), blockades.Count);
            BottomTab("bids", Language.Tr("挖角报价"), bids.Count);
            if (showTalks) BottomTab("talks", Language.Tr("谈判记录"), talkRecordCount);

            var list = Scroll(bottom);
            list.AddToClassList("dip-blist");
            if (DipBottomTab == "pacts")
            {
                if (pacts.Count == 0) Label(list, Language.Tr("暂无生效盟约"), "empty-copy");
                foreach (var p in pacts)
                {
                    var row = Box(list, "dip-brow");
                    string members = string.Join(" / ", p!["members"]!.AsArray().Select(m => m!.ToString()));
                    string info = p["clausesText"]!.ToString();
                    if (p["votes"] != null) info += " · " + View.DiplomacyText("ballot").Replace("{同意}", p["votes"]!.ToString()).Replace("{总数}", p["voters"]!.ToString());
                    if (p["targetName"] != null) info += $" · {p["methodName"]} → {p["targetName"]}";
                    Label(row, members, "dip-brow-b");
                    Label(row, info, "dip-brow-s");
                    Label(row, Language.Tr("至 {日期}").Replace("{日期}", View.DateText(Number(p["until"]!))), "dip-bdate");
                }
            }
            else if (DipBottomTab == "blockades")
            {
                if (blockades.Count == 0) Label(list, Language.Tr("当前无进行中的封锁"), "empty-copy");
                foreach (var b in blockades)
                {
                    var row = Box(list, "dip-brow");
                    string initiators = string.Join(" / ", b!["initiators"]!.AsArray().Select(m => m!.ToString()));
                    Label(row, $"{initiators} → {b["targetName"]}", "dip-brow-b");
                    Label(row, $"{b["methodName"]} · " + Language.Tr("强度 {强度}").Replace("{强度}", b["power"]!.ToString()), "dip-brow-s");
                    Label(row, Language.Tr("每成员 {金额}/月").Replace("{金额}", View.Currency(Number(b["monthlyCost"]!))), "dip-bdate");
                }
            }
            else if (DipBottomTab == "bids")
            {
                if (bids.Count == 0) Label(list, Language.Tr("当前无进行中的挖角竞价"), "empty-copy");
                foreach (var b in bids)
                {
                    var row = Box(list, "dip-brow");
                    Label(row, $"{b!["personName"]}（{b["toName"]}）", "dip-brow-b");
                    string detail = Language.Tr("第 {回合}/{上限} 轮 · 最高 {金额}（{公司}） · 待 {下家} 回应")
                        .Replace("{回合}", b["round"]!.ToString()).Replace("{上限}", b["maxRounds"]!.ToString())
                        .Replace("{金额}", View.Currency(Number(b["price"]!))).Replace("{公司}", b["highName"]!.ToString())
                        .Replace("{下家}", b["nextName"]!.ToString());
                    Label(row, detail, "dip-brow-s");
                    if ((bool)b["canRespond"]! && !DipLlmDemoMode)
                    {
                        string label = ((bool)b["isCounter"]! ? Language.Tr("反报价") : Language.Tr("追加报价")) + " " + View.Currency(Number(b["nextAmount"]!));
                        var btn = Button(row, "dip-bid:" + b["person"], label, () => ExecuteDipAction(b["actionId"]!.ToString()));
                        btn.AddToClassList("btn-sm");
                        btn.AddToClassList("dip-exec-go");
                    }
                }
                if (people.Count > 0)
                    Label(list, string.Join(" · ", people.Select(p => $"{p!["personName"]} → {p["ownerName"]}")), "dip-people-note");
            }
            else
            {
                if (View.Snapshot["ceoMonths"] is not JsonObject months || talkRecordCount == 0)
                {
                    Label(list, Language.Tr("暂无谈判记录"), "empty-copy");
                    return;
                }
                foreach (var mPair in months.Reverse())
                {
                    if (mPair.Value is not JsonObject mObj || mObj["ceos"] is not JsonObject cMap) continue;
                    int mNum = (int)Number(mObj["month"]!);
                    string dateTitle = View.DateText(Math.Max(1, mNum));
                    bool settled = mObj["receipt"] != null;
                    var reports = mObj["report"] as JsonArray;
                    string? judgeSummary = (string?)mObj["summary"];
                    foreach (var cPair in cMap)
                    {
                        var talks = cPair.Value?["talks"] as JsonArray;
                        if (talks == null || talks.Count == 0) continue;
                        string companyName = View.CompanyDisplayName(cPair.Key);
                        foreach (var talk in talks)
                        {
                            string tId = talk!["id"]!.ToString();
                            var reportLine = reports?.FirstOrDefault(r => r?["ref"]?.ToString() == tId);
                            string statusCode = reportLine?["status"]?.ToString()
                                ?? (settled ? ((bool?)talk["accepted"] == true ? "applied" : "empty") : "pending");
                            string verdictText = statusCode switch
                            {
                                "applied" => Language.Tr("已履约"),
                                "breach" => Language.Tr("违约"),
                                "pending" => Language.Tr("待月末裁定"),
                                _ => Language.Tr("空谈"),
                            };
                            string topic = State.ValidTerms(talk["offer"]) ? TermTitle(talk["offer"]!) : Ai("talk");
                            string reason = (string?)reportLine?["reason"] ?? "";
                            if (reason == "无违约证据") reason = "";
                            var row = Box(list, "dip-brow");
                            Label(row, $"{dateTitle} · {companyName} · {topic}", "dip-brow-b");
                            string snippet = talk["player"]!.ToString();
                            if (snippet.Length > 36) snippet = snippet.Substring(0, 36) + "…";
                            string summaryText = snippet + (!string.IsNullOrEmpty(reason) ? " · " + reason : !string.IsNullOrEmpty(judgeSummary) ? " · " + judgeSummary : "");
                            Label(row, summaryText, "dip-brow-s");
                            var vBadge = Label(row, verdictText, "dip-bdate");
                            if (statusCode == "applied") vBadge.AddToClassList("good");
                            else if (statusCode == "breach") vBadge.AddToClassList("bad");
                        }
                    }
                }
            }
        }
    }
}
