using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell : MonoBehaviour
    {
        public static readonly Vector2Int UiReferenceResolution = new Vector2Int(1280, 720);
        internal Tables Tables = null!;
        internal ShellLanguage Language = null!;
        internal Tables DisplayTables => Language.DisplayTables;
        internal GameState View = null!;
        private TurnView? turn;
        internal JsonObject? DialogView => turn?.Read(Language).dialog?.View;
        internal JsonObject? ResultView => turn?.Read(Language).result ?? Result;
        // The previous Windows player saved under DefaultCompany/Game.
        internal static string PlayerDataDirectory
        {
            get
            {
                string current = Application.persistentDataPath;
                if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return current;
                string previous = Path.GetFullPath(Path.Combine(current, "..", "Game"));
                return Directory.Exists(previous) && Directory.EnumerateFiles(previous, "ldt_*.json").Any()
                    ? previous : current;
            }
        }
        internal GameStore Store = null!;
        internal JsonObject Meta = null!;
        internal GameState State = null!;
        internal JsonObject Summary = null!, Result = null!;
        internal GameState.Dialog? Dialog;
        internal string ScreenId = "title", Tab = "rd", Side = "fin";
        internal Wizard Wizard = null!;
        internal VisualElement Root = null!;
        internal readonly Dictionary<string, Action> Controls = new Dictionary<string, Action>();
        internal JsonArray Menu = new JsonArray();
        internal JsonArray Advice = new JsonArray();
        internal bool Recommended(string id)=>Advice.Any(row=>row!["act"]?.ToString()==id && row["later"]?.GetValue<bool>()!=true);
        internal Dictionary<string, JsonNode> Rows = null!;
        internal int Seed;
        private Office? office;
        private bool officeRelease;
        private static readonly string[] TitleRoles={"res","eng","eng","ops","biz","legal","res"};
        private static readonly string[] TitleStaffIds={"t0","t1","t2","t3","t4","t5","t6"};
        private static readonly float[] TitleStaffMoods={60,65,70,75,80,85,90};
        private Texture2D? titleScrim, veilTexture, crisisEdgeTexture;
        private Texture2D TitleScrimTexture()
        {
            if (titleScrim != null) return titleScrim;
            const int width = 256;
            var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[width];
            for (int i = 0; i < width; i++)
            {
                float u = i / (float)(width - 1);
                float alpha = u < .28f ? Mathf.Lerp(.82f, .55f, u / .28f)
                    : u < .50f ? Mathf.Lerp(.55f, .12f, (u - .28f) / .22f)
                    : u < .62f ? Mathf.Lerp(.12f, 0f, (u - .50f) / .12f)
                    : 0f;
                pixels[i] = new Color(6f / 255f, 9f / 255f, 14f / 255f, alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return titleScrim = texture;
        }
        private Texture2D VeilTexture()
        {
            if (veilTexture != null) return veilTexture;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float cssY = 1f - y / (float)(size - 1);
                float dy = (cssY - 0.4f) / 0.6f;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float dx = (u - 0.5f) / 0.5f;
                    float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 1.41421356f);
                    pixels[y * size + x] = new Color(0f, 0f, 0f, Mathf.Lerp(0.35f, 0.68f, t));
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return veilTexture = texture;
        }
        private Texture2D CrisisEdgeTexture()
        {
            if (crisisEdgeTexture != null) return crisisEdgeTexture;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                float dy = (v - 0.5f) / 0.68f;
                float edgeY = Mathf.Min(v, 1f - v);
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float dx = (u - 0.5f) / 0.72f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float radial = d <= 0.55f ? 0f
                        : d <= 0.80f ? Mathf.Lerp(0f, 0.30f, (d - 0.55f) / 0.25f)
                        : Mathf.Lerp(0.30f, 0.65f, Mathf.Clamp01((d - 0.80f) / 0.20f));
                    float edgeDist = Mathf.Min(Mathf.Min(u, 1f - u) * 1.7778f, edgeY);
                    float inset = Mathf.Pow(1f - Mathf.Clamp01(edgeDist / 0.16f), 1.45f) * 0.68f;
                    float alpha = (1f - (1f - radial) * (1f - inset)) * 0.68f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return crisisEdgeTexture = texture;
        }
        internal double RandomValue() => GameState.NextRandom(ref Seed);
        internal static double Number(JsonNode value) => double.Parse(value.ToString(), System.Globalization.CultureInfo.InvariantCulture);
        internal string Text(string key, params (string, object)[] vars) => DisplayTables.Text(key, ScreenId == "wizard" ? Wizard.Region == "bay" : State?.Company.Region == "bay", vars);
        private JsonObject uiCopy = null!;
        internal string UiCopy(string key, params object[] values) =>
            string.Format(uiCopy[key]![Language.English ? "en" : "zh"]!.ToString(),values);
        internal static T Required<T>(string name) where T : UnityEngine.Object
        {
            var asset = Resources.Load<T>(name);
            if (!asset) throw new InvalidOperationException($"缺少 Shell 资源 {name} ({typeof(T).Name})，请运行 setup-ui");
            return asset;
        }
        private PanelSettings shellPanel = null!;
        internal static float UiZoom(Vector2Int size) => Mathf.Clamp(Mathf.Min((float)size.x/UiReferenceResolution.x,(float)size.y/UiReferenceResolution.y),.5f,1.3f);
        private void UpdatePanelScale()
        {
            var size=auditDriver?.AuditSize ?? new Vector2Int(Screen.width,Screen.height);
            float zoom=UiZoom(size);
            if(shellPanel.scaleMode!=PanelScaleMode.ConstantPixelSize) shellPanel.scaleMode=PanelScaleMode.ConstantPixelSize;
            if(!Mathf.Approximately(shellPanel.scale,zoom)) shellPanel.scale=zoom;
        }
        private void Start()
        {
            var args = Environment.GetCommandLineArgs(); bool auto = args.Contains("-autoplay");
            try
            {
                if(args.Contains("-art-batch1-ab")){enabled=false;return;}
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
                if (args.Contains("-audiotest") || args.Contains("-audiotest-readback")) { StartAudioTest(args); return; }
                if (args.Contains("-avatar-test")) { Look.SelfTest(); Application.Quit(0); return; }
                string? eggShots = EggTestDirectory(args);
                bool gallery = eggShots != null || args.Contains("-eggs");
                var driver = auto && !gallery ? new Autoplay(this, args) : null;
                auditDriver=driver?.UiAudit==true?driver:null;
                if (!auto) Seed = Environment.TickCount;
                Language = new ShellLanguage(Path.Combine(Application.streamingAssetsPath, "tables"), Path.Combine(Application.streamingAssetsPath, "i18n/en.json"));
                Tables = Language.Source;
                Rows = Tables.GetActionRows().ToDictionary(row => row!["id"]!.ToString(), row => row!);
                var saveDirectory = eggShots == null ? driver?.SaveDirectory ?? PlayerDataDirectory : Path.Combine(eggShots, "save-" + Guid.NewGuid().ToString("N"));
                Store = new GameStore(saveDirectory, Tables) { Thumbnail = CaptureSlotThumbnail };
#if LIANDAN_TRIAL
                Store.Edition = "trial";
#endif
                Meta = Store.LoadMeta();
                if (gallery) CreateEggGallery();
                else if(args.Contains("-art-batch1") || args.Contains("-art-batch2"))
                {
                    Whitebox.Create(false,true);
                    PropBatch.Place(args.Contains("-art-batch2") ? "Batch2" : "Batch1");
                }
                else office=Whitebox.Create().GetComponent<Office>();
                var panel = Required<PanelSettings>("ShellPanel");
                shellPanel=panel;
                UpdatePanelScale();
                if (auditDriver != null) auditDriver.BindAuditTargets(office!.SceneCamera, panel);
                var ui = new GameObject("Shell UI");
                ui.SetActive(false);
                ui.transform.SetParent(transform, false);
                var doc = ui.AddComponent<UIDocument>();
                doc.panelSettings = panel;
                ui.SetActive(true);
                Root = doc.rootVisualElement;
                uiCopy = JsonNode.Parse(Required<TextAsset>("InterfaceText").text)!.AsObject();
                InitNavigation();
                Transition = new ThemeFx(doc);
                SuppressThemeFx = auto;
                captureDirectory=driver?.SlotShots==true || driver?.LanguageShots==true || args.Contains("-ceo-mock") || driver?.Live==true ? null : driver?.Shots;
                InitSettings(auto || eggShots != null, driver?.LanguageShots == true ? driver.SaveDirectory : null);
#if !LIANDAN_TRIAL
                InitCeos(auto,args.Contains("-ceo-mock"),driver?.Live==true?driver:null);
#else
                if(driver?.Live==true) throw new InvalidOperationException("真实接口联调需要完整版播放器");
#endif
                Root.styleSheets.Add(Required<StyleSheet>("Shell")); Root.AddToClassList("shell");
                Root.style.unityFontDefinition = FontDefinition.FromSDFFont(Required<UnityEngine.TextCore.Text.FontAsset>("ShellFont"));
                Draw(); if (eggShots != null) StartCoroutine(RunEggTest(eggShots, saveDirectory));
                if (driver != null) { UnlockSound(); StartCoroutine(driver.Run()); }
            }
            catch (Exception error) { Debug.LogException(error); if (auto || args.Contains("-eggs-test") || args.Contains("-audiotest") || args.Contains("-audiotest-readback") || args.Contains("-avatar-test")) Application.Quit(1); }
        }
        internal static VisualElement Box(VisualElement parent, string style)
        { var box = new VisualElement(); box.AddToClassList(style); parent.Add(box); return box; }
        internal static Label Label(VisualElement parent, string text, string style = "copy")
        {
            // Table rich-text markers [好:+10] [坏:-7] [中:...]: same rule as src/ui/rich.js, see docs/rich-text.md.
            bool rich = RichMarks.Has(text);
            var label = new Label(rich ? RichMarks.ToUnity(text) : text) { enableRichText = rich };
            label.AddToClassList(style); parent.Add(label); return label;
        }
        internal static ScrollView Scroll(VisualElement parent)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            bool fit=parent.ClassListContains("left") || parent.ClassListContains("content-panel") && !parent.ClassListContains("sprint-panel") && !parent.ClassListContains("pdx-wide") && !parent.ClassListContains("settings-panel");
            scroll.style.flexGrow=fit?0:1;
            if(fit)
            {
                // A constant gutter keeps wrapped text at one width when the height cap is reached.
                scroll.verticalScrollerVisibility=ScrollerVisibility.AlwaysVisible;
                scroll.contentContainer.style.flexGrow=0;
                scroll.AddToClassList("fit-scroll");
            }
            parent.Add(scroll);
            return scroll;
        }
        internal Button Button(VisualElement parent, string id, string text, Action click, bool enabled = true, bool selected = false)
        {
            string group=id.Split(':')[0];
            void Press()
            {
                UnlockSound();
                if (group=="close") Cue("choose");
                if (group!="floor") Cue(group switch {
                    "tab" or "side" or "settings-tab"=>"tab","option"=>"choose","month"=>"turn","close"=>"close",
                    "back" when ScreenId=="local"=>"close","confirm" when ScreenId=="local"=>"choose",_=>"click" });
                click();
            }
            bool rich = RichMarks.Has(text);
            var button = new Button(Press) { name = id, text = rich ? RichMarks.ToUnity(text) : text, enableRichText = rich }; parent.Add(button); button.SetEnabled(enabled);
            if (enabled && (group is "option" or "act" or "tab" or "side" or "settings-tab" or "advance" || ScreenId=="title" || ScreenId=="local" && group=="confirm"))
                button.RegisterCallback<PointerEnterEvent>(_=>Cue("hover"));
            if (selected) button.AddToClassList("selected"); if (enabled) Controls[id] = Press;  // a modal may repeat an id the HUD behind it already uses (e.g. "slots"); the topmost wins
            return button;
        }
        internal void IconButton(VisualElement parent,string id,string icon,string caption,Action click,bool selected=false)
        {
            var button=Button(parent,id,caption,click,true,selected);
            Picture(button,"icon-"+icon,20,20);
            button.AddToClassList("tool-button");
            button.tooltip=caption;
            Hover(button,()=>caption);
        }
        internal string LocalId = "", ActionId = "", ActivePersonUid = "";
        private Action<VisualElement>? localBody;
        private bool scrollLocal, localFooterBack = true;
        private string activePersonSide = "left";
        private float activePersonTop = 96f;
        internal void Local(string id, Action<VisualElement> body, bool scroll = true, bool footerBack = true) { LocalId=id; localBody=body; scrollLocal=scroll; localFooterBack=footerBack; ScreenId="local"; Draw(); }
        internal void CloseLocal() { if (dipDemoRestore != null) { State = dipDemoRestore; dipDemoRestore = null; DipLlmDemoMode = false; } ScreenId="main"; Draw(); }
        internal void TogglePersonPopup(string uid, VisualElement? anchor, bool inLeft)
        {
            if (ActivePersonUid == uid) { ActivePersonUid = ""; Draw(); return; }
            ActivePersonUid = uid;
            activePersonSide = inLeft ? "left" : "right";
            if (anchor != null && Root != null && anchor.worldBound.height > 0 && Root.worldBound.height > 0)
            {
                float top = anchor.worldBound.yMin - Root.worldBound.yMin - 30f;
                float maxTop = Mathf.Max(92f, Root.worldBound.height - 300f);
                activePersonTop = Mathf.Round(Mathf.Clamp(top, 92f, maxTop));
            }
            else activePersonTop = 96f;
            Draw();
        }
        internal void DrawPersonPopup()
        {
            if (string.IsNullOrEmpty(ActivePersonUid) || State == null) return;
            var person = State.Snapshot["staff"]!.AsArray().FirstOrDefault(p => p!["uid"]?.ToString() == ActivePersonUid)
                ?? State.Snapshot["cands"]!.AsArray().FirstOrDefault(p => p!["uid"]?.ToString() == ActivePersonUid);
            if (person == null) { ActivePersonUid = ""; return; }
            bool hired = State.Snapshot["staff"]!.AsArray().Any(p => p!["uid"]?.ToString() == ActivePersonUid);
            string roleId = person["role"]!.ToString();
            var role = DisplayTables.Definition("ROLES")[roleId]!;
            int skill = (int)Number(person["skill"]!);
            string salary = View.Currency(View.MonthlySalary(person));
            var pop = Box(Root, "pop-card");
            pop.style.top = activePersonTop;
            if (activePersonSide == "left") pop.style.left = 328f;
            else pop.style.right = 346f;
            var row = Root.Q("who-row:" + ActivePersonUid);
            if (row != null)
            {
                void PlacePop()
                {
                    if (row.panel == null || pop.panel == null || row.worldBound.height <= 0 || Root.worldBound.height <= 0) return;
                    float top = row.worldBound.yMin - Root.worldBound.yMin - 30f;
                    float maxTop = Mathf.Max(92f, Root.worldBound.height - 300f);
                    activePersonTop = Mathf.Round(Mathf.Clamp(top, 92f, maxTop));
                    pop.style.top = activePersonTop;
                }
                if (row.worldBound.height > 0) PlacePop();
                row.RegisterCallback<GeometryChangedEvent>(_ => PlacePop());
            }
            var head = Box(pop, "pop-head");
            Avatar(head, Look.Of(ActivePersonUid, roleId), 76);
            var info = Box(head, "pop-head-info");
            Label(info, person["name"]!.ToString(), "pop-name");
            Label(info, Text("ui.pop.role", ("图标", role["icon"]!), ("岗位", role["name"]!), ("能力", skill)), "pop-role");
            var dots = Box(info, "pop-dots");
            for (int i = 0; i < 10; i++) Box(dots, i < skill ? "pop-dot-on" : "pop-dot");
            Label(pop, Text(hired ? "ui.pop.now" : "ui.pop.would"), "pop-section");
            var impactText = View.StaffImpact(person);
            string? quirk = person["quirk"]?.ToString();
            var lines = impactText.Split('\n').Where(l => !string.IsNullOrEmpty(l)).ToList();
            string? quirkLine = null;
            if (!string.IsNullOrEmpty(quirk) && lines.Count > 0)
            {
                quirkLine = lines[lines.Count - 1];
                lines.RemoveAt(lines.Count - 1);
            }
            foreach (var line in lines) Label(pop, "▲ " + line, "pop-impact");
            if (quirkLine != null) Label(pop, quirkLine, "pop-quirk");
            Label(pop, hired
                ? Text("ui.pop.pay.hired", ("月薪", salary), ("日期", View.DateText(Number(person["since"]!))))
                : Text("ui.pop.pay.cand", ("月薪", salary)), "pop-pay");
        }
        private VisualElement? bubble;
        internal void Hover(VisualElement anchor, Func<string> message, string? id=null, Action<VisualElement>? header=null)
        {
            void Hide() { bubble?.RemoveFromHierarchy(); bubble=null; }
            void Show()
            {
                Hide(); var content=message(); if(content.Length==0)return;
                bubble=Box(Root,"bubble"); bubble.pickingMode=PickingMode.Ignore; header?.Invoke(bubble);
                Label(bubble,content).pickingMode=PickingMode.Ignore;
                var bounds=anchor.worldBound; var origin=Root.worldBound;
                var tip=bubble;
                bool icon=anchor.ClassListContains("tool-button");
                if(icon) tip.AddToClassList("icon-tip");
                void Place(GeometryChangedEvent e)
                {
                    if(e.newRect.width<=0 || e.newRect.height<=0) return;
                    tip.UnregisterCallback<GeometryChangedEvent>(Place);
                    float x=icon ? bounds.center.x-e.newRect.width/2 :
                        bounds.xMax+e.newRect.width+4<origin.xMax ? bounds.xMax+4 : bounds.xMin-e.newRect.width-4;
                    float y=icon ? bounds.yMax+5 : bounds.yMin;
                    tip.style.left=Mathf.Clamp(x-origin.x,0,Mathf.Max(0,origin.width-e.newRect.width));
                    tip.style.top=Mathf.Clamp(y-origin.y,0,Mathf.Max(0,origin.height-e.newRect.height));
                }
                tip.RegisterCallback<GeometryChangedEvent>(Place);
            }
            anchor.RegisterCallback<PointerEnterEvent>(_=>{if(auditDriver==null) Show();}); anchor.RegisterCallback<PointerLeaveEvent>(_=>Hide());
            if(anchor is Button){anchor.RegisterCallback<FocusInEvent>(_=>Show());anchor.RegisterCallback<FocusOutEvent>(_=>Hide());}
            if(id!=null) Controls[id]=Show;
        }
        internal void NewWizard() { Wizard = new Wizard(this); ScreenId = "wizard"; Draw(); }
        internal void Begin(JsonObject setup)
        {
            restoredTurn = false; ActivePersonUid = ""; monthToastText = "";
            State = GameState.NewGame(Tables, setup, Meta, RandomValue); Tab = "rd"; Side = "board"; Summary = null!;
            heardHints=null; crisis=0; quietTheme=true; lastTip=null; floorOffice=-1; State.BeginEndingJournal(); Store.SaveGame(State); Pump();
        }
        internal void Pump(GameState.Dialog? next = null)
        {
            if(next==null)ActionId="";
            Result = null!;
            if (State.Snapshot["over"] != null)
            {
                Dialog = null; turn = null; ActivePersonUid = "";
                if (Summary == null) { Summary = Store.SettleOnce(State, Meta); Cue(GoodEnding?"good":"bad"); }
                ScreenId = State.EndingPhase; Draw(); return;
            }
            EnsureCeoTurn();
            if (next == null) turn = new TurnView(State, Tables, s => (s.NextDialog(), null));
            Dialog = next ?? turn!.Original.dialog;
            ConsumeFx();
            if (Dialog != null) { ScreenId = "event"; ActivePersonUid = ""; Cue(Dialog.View["kind"]?.ToString()=="cards"?"card":"open"); }
            else { ScreenId = "main"; PrepareTutorial(); Store.SaveGame(State); }
            Draw();
        }
        private GameState? feedbackOwner;
        private double feedbackMonth;
        private string actionLine="", changeLine="", monthToastText="";
        private JsonArray? changeChips;
        private float changeUntil, monthToastUntil;
        private string ActionHeadline => feedbackOwner==State && feedbackMonth==Number(State.Snapshot["t"]!) ? actionLine : "";
        internal void ClearVisualTransient()
        {
            if (dipDemoRestore != null) { State = dipDemoRestore; dipDemoRestore = null; }
            DipLlmDemoMode = false;
            DipHoveredNode = "";
            DipTalkDraft = "";
            ActivePersonUid = "";
            monthToastText = "";
            changeLine = "";
            changeChips = null;
            changeUntil = 0;
            monthToastUntil = 0;
        }
        internal void OpenFireDialog(string uid)
        {
            var person = View.Snapshot["staff"]!.AsArray().FirstOrDefault(x => x!["uid"]!.ToString() == uid);
            if (person == null) return;
            Local("fire", parent => DrawPdxLocal(parent, "team",
                Text("ui.fire.title", ("名字", person["name"]!)),
                Text("ui.fire.text", ("月数", Tables.Parameter("fire.payMonths")), ("金额", View.Currency(View.Severance(person)))),
                new[] {
                    ("confirm", Text("ui.fire.ok"), (string?)null, (Action)(() => { Cue("fire"); ActionFeedback(LocalResult(s => s.Fire(uid))!); }), true),
                    ("back", Text("ui.fire.no"), (string?)null, (Action)CloseLocal, true),
                }, true, "back", CloseLocal), scroll: false, footerBack: false);
        }
        internal void TriggerMonthToast()
        {
            if (State == null || State.Snapshot["over"] != null || State.Snapshot["last"] is not JsonObject last) return;
            double endedMonth = Math.Max(1, Number(State.Snapshot["t"]!) - 1);
            var view = Language.View(State);
            string msg = Text("ui.month.toast",
                ("日期", view.DateText(endedMonth)),
                ("收入", view.Currency(Number(last["rev"]!))),
                ("支出", view.Currency(Number(last["cost"]!))),
                ("净", view.Currency(Number(last["net"]!), true)));
            if (State.Snapshot["featDone"] is JsonObject feat && Math.Abs(Number(feat["t"]!) - endedMonth) < 0.1)
            {
                var row = DisplayTables.Feature(feat["id"]!.ToString());
                msg += "\n" + Text("ui.month.feat", ("图标", row["icon"]!), ("功能", row["name"]!));
            }
            monthToastText = msg;
            monthToastUntil = Time.unscaledTime + 5.2f;
        }
        internal void Act(string id)
        {
            double ap = Number(State.Snapshot["ap"]!);
            ActionId=id;
            turn = new TurnView(State, Tables, s => { var r = s.Perform(id, out var d); return (d, r); });
            RecordSpentFocus(ap,"act:"+id);
            var (dialog, result) = turn.Original;
            if (id=="code" && result!=null) Cue("type");
            if (dialog != null || result == null) { Pump(dialog); return; }
            if(id=="raise"){ShowResult(result);return;}
            ActionFeedback(result);
        }
        internal void ActionFeedback(JsonObject result)
        {
            var display=ResultView!;
            feedbackOwner=State; feedbackMonth=Number(State.Snapshot["t"]!);
            actionLine=(display["text"]??display["err"])?.ToString()??"";
            changeChips=display["chips"] as JsonArray;
            changeLine=changeChips!=null
                ? string.Join("   ",changeChips.Select(c=>c!["name"]+" "+c["v"])) : "";
            changeUntil=Time.unscaledTime+2.5f;
            Cue(result["ok"]==null?"toast":(bool)result["ok"]!?"good":"bad");
            if(result["chips"] is JsonArray chips && chips.Any(c=>c!["k"]?.ToString()=="cash" && (bool?)c["good"]==false))Cue("spend");
            Pump();
        }
        internal void Choose(int index)
        {
            double ap = Number(State.Snapshot["ap"]!);
            turn!.Choose(State, index);
            if (ActionId != "") RecordSpentFocus(ap,"act:"+ActionId);
            var result = turn.Original.result;
            if (Dialog!.Next != null) Pump(Dialog.Next); else if (result != null) ShowResult(result,true);
        }
        internal JsonObject? LocalResult(Func<GameState, JsonObject?> action)
        {
            turn = new TurnView(State, Tables, s => (null, action(s)));
            return turn.Original.result;
        }
        internal void ShowResult(JsonObject result,bool choice=false)
        {
            if (State.Snapshot["over"] != null) { Pump(); return; }
            ConsumeFx();
            if (result["ok"]!=null) { if (choice) Cue("stamp"); Cue((bool)result["ok"]!?"good":"bad"); }
            else if (!choice && (result["text"]!=null || result["err"]!=null)) Cue("toast");
            if (result["chips"] is JsonArray chips && chips.Any(c=>c!["k"]?.ToString()=="cash" && (bool?)c["good"]==false)) Cue("spend");
            Result = result; ScreenId = "result"; Draw();
        }
        internal void Title() { ceoTurn?.Dispose(); ceoTurn=null; ceoOwner=null; dipDemoRestore=null; DipLlmDemoMode=false; DipHoveredNode=""; DipTalkDraft=""; ActivePersonUid=""; monthToastText=""; ScreenId = "title"; State = null!; Summary = null!; Dialog = null; turn = null; Draw(); }
        private void SyncOffice()
        {
            if(!office)return;
            if(ScreenId=="wizard")
                office!.Show(Wizard.Region,1,Wizard.District,Wizard.Track,-1,Wizard.OwnModel?1:0,Array.Empty<string>(),Wizard.OwnModel,
                    outfit:Wizard.Outfit,session:Wizard,animateRacks:false,wizardView:true);
            else if(State==null)
                office!.Show("bay",3,"","",-1,4,TitleRoles,titleView:ScreenId!="meta",ids:TitleStaffIds,moods:TitleStaffMoods,wizardView:ScreenId=="meta");
            else
            {
                var snapshot=State.Snapshot;
                int level=(int)State.Company.Office;
                string district=State.Founder.Traits.Select(value=>value!.ToString()).FirstOrDefault(value=>value.StartsWith("d_"))??"";
                bool own=(bool)snapshot["ownModel"]!;
                int racks=own?(int)Math.Ceiling(Math.Log(Number(snapshot["gpu"]!)/8+1,2)):0;
                var members=snapshot["staff"]!.AsArray();
                var roles=members.Select(row=>row!["role"]!.ToString()).ToArray();
                var ids=members.Select(row=>row!["uid"]!.ToString()).ToArray();
                var since=members.Select(row=>row!["since"]==null?1:(int)Number(row!["since"]!)).ToArray();
                var quirks=members.Select(row=>row!["quirk"]?.ToString()??"").ToArray();
                float morale=(float)Number(snapshot["morale"]!);
                var moods=ids.Select(id=>int.TryParse(id.AsSpan(1),out int n)?Mathf.Clamp(morale+n*7%21-10,0,100):morale).ToArray();
                bool fullLoad=snapshot["over"]?["id"]?.ToString() is "agi_good" or "agi_bad";
                float heat=fullLoad ? 1 : own ? Mathf.Clamp01((float)(State.MyCap / Tables.Parameter("AGI_CAP"))) : 0;
                int shownFloor = level==floorOffice ? floor : -1;
                if (ScreenId=="endingMovie") shownFloor = level>=5 && EndId!="giant" && EndId!="agi_good" ? 0 : -1;
                int month=(int)Number(snapshot["t"]!);
                bool nightPolicy=snapshot["policies"]?["work"]?.ToString()=="996";
                bool cashAlert=State.ReadBotValue("runway")<Tables.Parameter("advice.cash.runway") &&
                    Number(State.Revenue()["total"]!)<Number(State.Costs()["total"]!);
                office!.Show(State.Company.Region,level,district,State.Company.Track,shownFloor,racks,roles,own,
                    ids:ids,moods:moods,heat:heat,outfit:snapshot["founder"]?["outfit"]?.ToString()??"turtleneck",session:State,
                    animateRacks:ScreenId!="end" && !SuppressThemeFx && Pref("themefx",1)!=0,
                    endingView:ScreenId=="end",month:month,nightPolicy:nightPolicy,alert:cashAlert,since:since,quirks:quirks);
                if(officeRelease && own)office.PlayRelease();
            }
            officeRelease=false;
            bool modalBackdrop = ScreenId is "event" or "result" or "menu" or "focus-prompt" or "local" or "settings" or "slots" or "prelude" or "end" or "ach" or "ends" or "ai-settings" or "ceo-wait"
                || (ScreenId == "meta" && State != null);
            office!.SetBackdropDof((ScreenId=="wizard" && effectiveTier>=3) || modalBackdrop);
            if(ScreenId!="wizard") office!.HideFounderPreview();
            if(ScreenId!="main" && ScreenId!="title" && ScreenId!="wizard")office!.Viewport(new Rect(0,0,1,1));
        }

        private void FrameTitle(VisualElement card)
        {
            var bounds=card.worldBound;
            var root=Root.worldBound;
            if(card.panel==null || bounds.width<=0 || root.width<=0 || root.height<=0)return;
            float pad=8f/shellPanel.scale;
            float xMin=Mathf.Min(bounds.xMax+pad,root.xMax-160f/shellPanel.scale);
            office!.Viewport(new Rect((xMin-root.x)/root.width,0,Mathf.Max(.2f,(root.xMax-xMin)/root.width),1));
        }

        private void BindSceneInput(VisualElement surface)
        {
            if(!office)return;
            int pointer=-1;
            bool translate=false;
            surface.RegisterCallback<PointerDownEvent>(e=>{
                if(pointer!=-1 || e.button<0 || e.button>2)return;
                pointer=e.pointerId; translate=e.button!=0 || e.shiftKey;
                office!.SetDragging(true);
                surface.CapturePointer(pointer);
            });
            surface.RegisterCallback<PointerMoveEvent>(e=>{
                if(pointer==e.pointerId)office!.Drag(translate?e.deltaPosition:e.deltaPosition*(Screen.height/Root.layout.height),translate,Root.layout.height);
            });
            surface.RegisterCallback<PointerUpEvent>(e=>{if(pointer==e.pointerId)surface.ReleasePointer(pointer);});
            surface.RegisterCallback<PointerCaptureOutEvent>(_=>{pointer=-1;office!.SetDragging(false);});
            surface.RegisterCallback<WheelEvent>(e=>{office!.Wheel(e.delta.y);e.StopPropagation();});
        }

        private void FrameStage(VisualElement stage)
        {
            var bounds=stage.worldBound;
            var root=Root.worldBound;
            if(stage.panel==null || bounds.width<=0 || bounds.height<=0 || root.width<=0 || root.height<=0)return;
            if(stage.parent.ClassListContains("middle"))
            {
                // stage.js keeps the projection full-screen and fits the office between
                // the side panels, top bar and widgets, with an eight-screen-pixel inset.
                float pad=8f/shellPanel.scale;
                var right=Root.Q(className:"right");
                float xMin=Root.Q(className:"left").worldBound.xMax+pad;
                float xMax=right==null?root.xMax-2*pad:right.worldBound.xMin-pad;
                float yMin=Root.Q(className:"bar").worldBound.yMax+pad;
                float yMax=Root.Q(className:"footer").worldBound.yMin-pad;
                if(xMax<=xMin || yMax<=yMin) return;
                bounds=Rect.MinMaxRect(xMin,yMin,xMax,yMax);
            }
            office!.Viewport(new Rect((bounds.x-root.x)/root.width,(root.yMax-bounds.yMax)/root.height,
                bounds.width/root.width,bounds.height/root.height));
        }

        private string lastPage = "";
        private bool navigating;

        private void InitNavigation()
        {
            var panelRoot=Root.panel.visualTree;
            panelRoot.RegisterCallback<PointerDownEvent>(_=>navigating=false,TrickleDown.TrickleDown);
            panelRoot.RegisterCallback<KeyDownEvent>(e=>{
                if(e.keyCode==KeyCode.Tab) navigating=true;
            },TrickleDown.TrickleDown);
            panelRoot.RegisterCallback<NavigationSubmitEvent>(_=>navigating=true,TrickleDown.TrickleDown);
            panelRoot.RegisterCallback<NavigationCancelEvent>(e=>{if(NavigateBack()) e.StopPropagation();});
            panelRoot.RegisterCallback<NavigationMoveEvent>(e=>{
                navigating=true;
                if(Root.focusController.focusedElement==null)
                {
                    FirstButton()?.Focus();
                    e.StopPropagation();
                }
            },TrickleDown.TrickleDown);
            // RuntimePanel's NavigateFocusRing handles the four directions and Tab order.
            // Keep the selected control visible when navigation enters a scrollable pane.
            Root.RegisterCallback<FocusInEvent>(e=>{
                if(navigating && e.target is VisualElement item && item.GetFirstAncestorOfType<ScrollView>() is ScrollView scroll && scroll.contentContainer.Contains(item))
                    scroll.ScrollTo(item);
            });
        }
        private Button? FirstButton()
        {
            string id=ScreenId switch {"title"=>"new","wizard"=>"forward","main"=>"tab:"+Tab,"slots"=>"back","settings"=>pendingDisplay!=null?"display-keep":"settings-tab:"+settingsTab,_=>"option:0"};
            var preferred=Root.Q<Button>(id);
            if(preferred!=null && preferred.enabledInHierarchy && preferred.focusable) return preferred;
            return Root.Query<Button>().ToList().FirstOrDefault(b=>b.enabledInHierarchy && b.focusable);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, EntryPoint="SetWindowTextW", ExactSpelling=true)]
        static extern bool SetWindowText(IntPtr window,string caption);
        string windowCaption="";
        void SyncWindowTitle()
        {
            string caption=Text("ui.title.sub"); if(string.IsNullOrEmpty(caption)) caption=Text("ui.title.name");
            if(caption==windowCaption)return;
            using var process=System.Diagnostics.Process.GetCurrentProcess();
            var handle=process.MainWindowHandle;
            if(handle!=IntPtr.Zero && SetWindowText(handle,caption))windowCaption=caption;
        }
#endif
        internal void Draw()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            SyncWindowTitle();
#endif
            string? focus=(Root.focusController.focusedElement as Button)?.name;
            DrawPage();
            string page=ScreenId switch {
                "main"=>"main/"+Tab+"/"+Side, "local"=>"local/"+LocalId,
                "wizard"=>"wizard/"+Wizard.Step, _=>ScreenId };
            if(navigating)
            {
                var target=string.IsNullOrEmpty(focus)?null:Root.Q<Button>(focus);
                if(target==null || !target.enabledInHierarchy || !target.focusable) target=FirstButton();
                target?.Focus();
            }
            if(page!=lastPage && !SuppressThemeFx && Pref("themefx",1)!=0 && pendingTheme==null && !Transition.Playing)
            {
                var surface=Root.Q(className:"panel") ?? Root.Q(className:"title-screen") ?? Root.Q(className:"body");
                surface?.experimental.animation.Start(0.55f,1f,150,(element,alpha)=>element.style.opacity=alpha);
            }
            lastPage=page;
        }

        private void DrawTitle()
        {
            var surface=Box(Root,"scene-input");
            BindSceneInput(surface);
            var scrim=Box(Root,"title-scrim");
            scrim.pickingMode=PickingMode.Ignore;
            scrim.style.backgroundImage=new StyleBackground(TitleScrimTexture());
            var layer=Box(Root,"title-layer");
            layer.pickingMode=PickingMode.Ignore;
            if(office) layer.RegisterCallback<WheelEvent>(e=>{office!.Wheel(e.delta.y);e.StopPropagation();});
            var card=Box(layer,"title-screen");
            card.pickingMode=PickingMode.Ignore;
            if(office) card.RegisterCallback<GeometryChangedEvent>(_=>FrameTitle(card));
            var title=Label(card,Text("ui.title.name"),"heading");
            title.AddToClassList("title-heading");
            title.pickingMode=PickingMode.Ignore;
            string subText=Text("ui.title.sub");
            if(!string.IsNullOrEmpty(subText))
            {
                var sub=Label(card,subText,"title-sub");
                sub.pickingMode=PickingMode.Ignore;
            }
            var buttons=Box(card,"title-buttons");
            buttons.pickingMode=PickingMode.Ignore;
            Button TitleButton(VisualElement parent,string id,string caption,Action click,params string[] styles)
            {
                var btn=Button(parent,id,caption,click);
                btn.AddToClassList("title-btn");
                foreach(var style in styles) btn.AddToClassList(style);
                return btn;
            }
            TitleButton(buttons,"new",Text("ui.title.new"),NewWizard,"title-primary");
            var autoSlot=Store.Inspect(0); var save=autoSlot.State;
            if(save!=null)
            {
                var resume=TitleButton(buttons,"continue","",()=>LoadSlot(autoSlot),"title-secondary","title-continue","title-multiline");
                Label(resume,Text("ui.title.continue"),"title-btn-main").pickingMode=PickingMode.Ignore;
                var saveView=Language.View(save);
                Label(resume,Language.CompanyName(save)+" · "+saveView.DateText(Number(save.Snapshot["t"]!)),"title-btn-sub").pickingMode=PickingMode.Ignore;
            }
            else if(!autoSlot.Writable)
            {
                var warn=Label(buttons,Text("slots."+autoSlot.Status),"title-warning");
                warn.pickingMode=PickingMode.Ignore;
            }
            TitleButton(buttons,"slots",Text("slots.title"),OpenSlots,"title-secondary");
            var row=Box(buttons,"title-btn-row");
            row.pickingMode=PickingMode.Ignore;
            TitleButton(row,"language",Language.English?"中文":"EN",()=>SetLanguage(!Language.English),"title-secondary","title-lang");
            TitleButton(row,"menu",Language.Tr("菜单"),OpenMenu,"title-secondary");
            var meta=TitleButton(buttons,"meta","",()=>{metaReturn="title";Page("meta");},"title-secondary","title-multiline");
            Label(meta,Text("ui.title.meta"),"title-btn-main").pickingMode=PickingMode.Ignore;
            Label(meta,Text("ui.points",("点数",Meta["points"]!)),"title-btn-sub").pickingMode=PickingMode.Ignore;
            var settings=TitleButton(buttons,"settings",Text("ui.title.settings"),OpenSettings,"title-secondary","title-btn-last");
            Picture(settings,"icon-settings",18,18);
            var fine=Box(card,"title-fine");
            fine.pickingMode=PickingMode.Ignore;
            var fineText=Label(fine,Text("ui.title.fine")+"\n"+Text("ui.title.record",("次数",Meta["runs"]!),("最高分",Meta["best"]!)),"title-fine-text");
            fineText.pickingMode=PickingMode.Ignore;
        }

        private void DrawWizard()
        {
            var surface=Box(Root,"scene-input");
            BindSceneInput(surface);
            var layer=Box(Root,"wizard-layer");
            layer.pickingMode=PickingMode.Ignore;
            var panel=Box(layer,"panel");
            panel.AddToClassList("wizard-panel");
            if(office) panel.RegisterCallback<GeometryChangedEvent>(_=>FrameTitle(panel));
            Wizard.Draw(panel);
            var tools=Box(layer,"corner-tools");
            IconButton(tools,"settings","settings",Text("ui.set.h"),OpenSettings);
        }

        private void DrawHud()
        {
            Advice=VisibleAdvice();
            TrackSoundHints();
            var surface=Box(Root,"scene-input");
            if (!string.IsNullOrEmpty(ActivePersonUid))
                surface.RegisterCallback<PointerDownEvent>(_ => { ActivePersonUid = ""; Draw(); });
            TopBar.Draw(this);
            var body = Box(Root,"body");
            body.pickingMode=PickingMode.Ignore;
            ActionList.Draw(this,Box(body,"left"));
            var middle=Box(body,"middle");
            var stage=Box(middle,"stage");
            stage.pickingMode=middle.pickingMode=PickingMode.Ignore;
            DrawFooter(middle);
            if(ScreenId=="main") DrawBriefing(middle);
            if(Open("team")) SidePanel.Draw(this,Box(body,"right"));
            if(ScreenId=="main") Button(Root,"slots",Text("slots.title"),OpenSlots).AddToClassList("save-corner");
            if(ScreenId=="main") DrawPersonPopup();
            if(ActionHeadline!="" && (changeChips?.Count>0 || changeLine!="") && changeUntil>Time.unscaledTime)
            {
                long ms = Math.Max(100, (long)((changeUntil - Time.unscaledTime) * 1000));
                if (changeChips != null && changeChips.Count > 0)
                {
                    var notice = Box(Root, "change-notice");
                    notice.AddToClassList("change-notice-row");
                    notice.pickingMode = PickingMode.Ignore;
                    foreach (var chip in changeChips)
                    {
                        var pill = Label(notice, chip!["name"] + " " + chip["v"], "chg");
                        pill.pickingMode = PickingMode.Ignore;
                        if (chip["good"] != null) pill.AddToClassList((bool)chip["good"]! ? "chg-good" : "chg-bad");
                    }
                    notice.schedule.Execute(() => notice.RemoveFromHierarchy()).StartingIn(ms);
                }
                else
                {
                    var notice = Label(Root, changeLine, "change-notice");
                    notice.pickingMode = PickingMode.Ignore;
                    notice.schedule.Execute(() => notice.RemoveFromHierarchy()).StartingIn(ms);
                }
            }
            if(ScreenId=="main" && monthToastText!="" && monthToastUntil>Time.unscaledTime)
            {
                long ms = Math.Max(100, (long)((monthToastUntil - Time.unscaledTime) * 1000));
                var toastBtn = Button(Root, "toast:dismiss", "", () => { monthToastText = ""; Draw(); });
                toastBtn.AddToClassList("toast-card");
                Label(toastBtn, monthToastText, "toast-copy").pickingMode = PickingMode.Ignore;
                toastBtn.schedule.Execute(() => { if (toastBtn.panel != null) { monthToastText = ""; toastBtn.RemoveFromHierarchy(); } }).StartingIn(ms);
            }
            if(ScreenId=="main" && State!=null && State.Snapshot["over"]==null)
            {
                int crisisLv=State.AudioCrisis(State.ReadBotValue("runway"));
                if(crisisLv>=1)
                {
                    var edge=Box(Root,"crisis-edge");
                    edge.pickingMode=PickingMode.Ignore;
                    edge.style.backgroundImage=new StyleBackground(CrisisEdgeTexture());
                    var tint=theme switch {
                        "soviet"=>new Color(1f,196f/255f,64f/255f,1f),
                        "rose"=>new Color(1f,40f/255f,64f/255f,1f),
                        "cold"=>new Color(1f,64f/255f,88f/255f,1f),
                        _=>new Color(1f,46f/255f,46f/255f,1f)
                    };
                    edge.style.unityBackgroundImageTintColor=tint;
                    if(crisisLv>=2)
                    {
                        edge.AddToClassList("crisis-edge-lv2");
                        var border=new Color(tint.r,tint.g,tint.b,0.85f*0.85f);
                        edge.style.borderLeftColor=edge.style.borderRightColor=edge.style.borderTopColor=edge.style.borderBottomColor=border;
                    }
                }
            }
            if(office)
            {
                stage.RegisterCallback<GeometryChangedEvent>(_=>FrameStage(stage));
                BindSceneInput(surface);
            }
        }

        internal VisualElement PdxHeader(VisualElement panel, string categoryId, string? chainId, bool closable, string closeId, Action onClose)
        {
            var bar = Box(panel, "pdx-bar");
            var langBtn = Button(bar, "modal-language", Language.English ? "中文" : "EN", () => SetLanguage(!Language.English));
            langBtn.AddToClassList("pdx-lang");
            var categories = DisplayTables.Definition("CAT");
            var cat = (categories[categoryId] ?? categories["sys"])!;
            var tag = Label(bar, cat["name"]!.ToString(), "pdx-tag");
            if (cat["color"] != null && ColorUtility.TryParseHtmlString(cat["color"]!.ToString(), out var c))
                tag.style.borderLeftColor = tag.style.borderRightColor = tag.style.borderTopColor = tag.style.borderBottomColor = c;
            if (!string.IsNullOrEmpty(chainId))
            {
                var info = new Dashboard(this, bar).Chain(chainId!);
                if (info != null) Label(bar, Text("ui.dlg.chain", ("图标", info["icon"]!), ("链", info["title"]!)), "pdx-tag-chain");
            }
            var spacer = Box(bar, "pdx-bar-spacer");
            spacer.pickingMode = PickingMode.Ignore;
            if (closable)
            {
                var x = Button(bar, closeId, "✕", onClose);
                x.AddToClassList("pdx-close");
                x.tooltip = Text("ui.back");
            }
            return bar;
        }

        internal Button PdxOption(VisualElement parent, string id, string title, string? sub, string? badge, string? side, Action click, bool enabled = true, bool primary = false)
        {
            var btn = Button(parent, id, "", click, enabled);
            btn.AddToClassList("pdx-opt");
            if (primary) btn.AddToClassList("pdx-opt-go");
            var left = Box(btn, "pdx-opt-left");
            left.pickingMode = PickingMode.Ignore;
            var titleRow = Box(left, "pdx-opt-title-row");
            titleRow.pickingMode = PickingMode.Ignore;
            if (!string.IsNullOrEmpty(side))
            {
                var sideTag = Label(titleRow, View.SideTag(side!), "pdx-side");
                sideTag.AddToClassList("pdx-side-" + side);
                sideTag.pickingMode = PickingMode.Ignore;
            }
            Label(titleRow, title, "pdx-opt-label").pickingMode = PickingMode.Ignore;
            if (!string.IsNullOrEmpty(sub))
                Label(left, sub!, "pdx-opt-desc").pickingMode = PickingMode.Ignore;
            if (!string.IsNullOrEmpty(badge))
                Label(btn, badge!, "pdx-opt-chk").pickingMode = PickingMode.Ignore;
            return btn;
        }

        internal void DrawPdxLocal(VisualElement panel, string catId, string title, string text, IEnumerable<(string id, string label, string? hint, Action click, bool enabled)> options, bool closable, string closeId, Action onClose)
        {
            PdxHeader(panel, catId, null, closable, closeId, onClose);
            var body = Scroll(panel);
            body.AddToClassList("pdx-scroll");
            var ttl = Label(body, title, "heading");
            ttl.AddToClassList("pdx-title");
            if (!string.IsNullOrEmpty(text)) Label(body, text, "pdx-copy");
            var opts = Box(panel, "pdx-opts");
            foreach (var opt in options)
                PdxOption(opts, opt.id, opt.label, opt.hint, null, null, opt.click, opt.enabled);
        }

        internal void DrawGalPills(VisualElement parent, string groupKey, bool showAll)
        {
            var catalogue = DisplayTables.Definition(groupKey == "ends" ? "ENDINGS" : "ACHIEVEMENTS").AsObject();
            var known = Meta[groupKey]!.AsObject();
            var wrap = Box(parent, "gal-wrap");
            foreach (var pair in catalogue)
            {
                bool unlocked = known.ContainsKey(pair.Key);
                if (!showAll && !unlocked) continue;
                var row = pair.Value!;
                string caption = groupKey == "ends"
                    ? (unlocked ? row["icon"] + " " + row["name"] : Text("ui.meta.unknown"))
                    : ((unlocked ? row["icon"]?.ToString() : "🔒") + " " + row["name"]);
                var pill = Label(wrap, caption, "gal-pill");
                if (unlocked) pill.AddToClassList("got");
                if (groupKey == "ends" && unlocked)
                {
                    string tip = Text("ui.meta.endCount", ("次数", known[pair.Key]!));
                    pill.tooltip = tip;
                    Hover(pill, () => tip);
                }
                else if (groupKey == "ach")
                {
                    string tip = row["desc"]?.ToString() ?? "";
                    pill.tooltip = tip;
                    Hover(pill, () => tip);
                }
            }
        }

        private void DrawMeta()
        {
            if (State == null)
            {
                var surface = Box(Root, "scene-input");
                BindSceneInput(surface);
            }
            else
            {
                DrawHud();
                Root.Query<VisualElement>().ForEach(e => { e.focusable = false; e.tabIndex = -1; });
                Controls.Clear();
            }
            var layer = Box(Root, State == null ? "wizard-layer" : "veil");
            if (State != null)
            {
                layer.style.position = Position.Absolute;
                layer.style.top = layer.style.bottom = layer.style.left = layer.style.right = 0;
                layer.style.backgroundImage = new StyleBackground(VeilTexture());
            }
            else layer.pickingMode = PickingMode.Ignore;
            var panel = Box(layer, "panel");
            panel.AddToClassList("wizard-panel");
            panel.AddToClassList("meta-panel");
            if (State == null && office) panel.RegisterCallback<GeometryChangedEvent>(_ => FrameTitle(panel));

            var steps = Box(panel, "wizard-steps");
            var step = Box(steps, "wizard-step");
            step.AddToClassList("on");
            Box(step, "wizard-step-dot");
            Label(step, Text("ui.meta.h"), "wizard-step-label");
            var spacer = Box(steps, "pdx-bar-spacer");
            spacer.pickingMode = PickingMode.Ignore;
            Label(steps, Text("ui.points", ("点数", Meta["points"]!)), "meta-points");

            var body = Scroll(panel);
            body.AddToClassList("wizard-options");

            void MetaHead(string title, string sub, bool first = false)
            {
                var row = Box(body, "wizard-h2-row");
                if (first) row.AddToClassList("wizard-h2-first");
                Label(row, title, "wizard-h2");
                Label(row, sub, "wizard-h2-sub");
            }

            MetaHead(Text("ui.meta.shop"), Text("ui.meta.shop.tip"), first: true);
            var items = DisplayTables.Definition("META_SHOP").AsArray();
            for (int i = 0; i < items.Count; i += 2)
            {
                var row = Box(body, "wizard-grid-row");
                for (int j = 0; j < 2; j++)
                {
                    if (i + j >= items.Count) { Box(row, "wizard-grid-spacer").AddToClassList("wizard-grid-gap"); continue; }
                    var item = items[i + j]!;
                    var id = item["id"]!.ToString();
                    bool owned = Meta["own"]![id] != null;
                    bool locked = item["need"] != null && Meta["own"]![item["need"]!.ToString()] == null;
                    bool canBuy = !owned && !locked && Number(Meta["points"]!) >= Number(item["cost"]!);
                    var btn = Button(row, "buy:" + id, "", () => { Store.Buy(Meta, item); Draw(); }, canBuy, owned);
                    btn.AddToClassList("wizard-pick");
                    btn.AddToClassList("wizard-pick-sm");
                    if (j > 0) btn.AddToClassList("wizard-grid-gap");
                    if (owned) btn.AddToClassList("meta-owned");
                    Label(btn, item["name"]!.ToString(), "wizard-pick-title").pickingMode = PickingMode.Ignore;
                    string sub = owned ? Text("ui.meta.owned") : locked ? Text("ui.meta.needPrev") : Text("ui.meta.cost", ("点数", item["cost"]!));
                    Label(btn, sub, "wizard-card-desc").pickingMode = PickingMode.Ignore;
                }
            }

            foreach (var group in new[] { ("ends", "ENDINGS", "ui.meta.ends"), ("ach", "ACHIEVEMENTS", "ui.meta.ach") })
            {
                var catalogue = DisplayTables.Definition(group.Item2).AsObject();
                var known = Meta[group.Item1]!.AsObject();
                MetaHead(Text(group.Item3), known.Count + "/" + catalogue.Count);
                DrawGalPills(body, group.Item1, showAll: true);
            }

            var foot = Box(panel, "wizard-foot");
            var langBtn = Button(foot, "language", Language.English ? "中" : "EN", () => SetLanguage(!Language.English));
            langBtn.AddToClassList("wizard-lang-btn");
            var backBtn = Button(foot, "back", Text("ui.back"), () => Page(metaReturn));
            backBtn.AddToClassList("wizard-ghost-btn");
        }

        private void DrawPage()
        {
            ClearSlotImages(); Root.Clear(); Root.EnableInClassList("english", Language.English); bubble=null; Controls.Clear(); ApplyTheme(); SyncSound();
            SyncOffice();
            if (ScreenId == "eggs") { DrawEggGallery(); return; }
            if (State != null && State.Snapshot["over"] == null && ScreenId is "main" or "event" or "result" or "local") PrepareTutorial();
            View = State == null ? null! : Language.View(State);
            if (ScreenId == "main" && (bool?)State?.Snapshot["tut"]?["focusPrompt"] == true) ScreenId = "focus-prompt";
            if (ScreenId == "main")
            {
                DrawHud();
                return;
            }
            if (ScreenId == "title")
            {
                DrawTitle();
                return;
            }
            if (ScreenId == "wizard")
            {
                DrawWizard();
                return;
            }
            if (ScreenId == "meta")
            {
                DrawMeta();
                return;
            }
            if (ScreenId == "endingMovie")
            {
                DrawMovieControl();
                var slots = Button(Root,"slots",Text("slots.title"),OpenSlots);
                slots.style.position = Position.Absolute; slots.style.left=24; slots.style.bottom=24;
                return;
            }
            bool overHud=State!=null && State.Snapshot["over"]==null && ScreenId is "event" or "result" or "menu" or "focus-prompt" or "local" or "settings";
            bool overTopbar=!overHud && State!=null && ScreenId is "prelude" or "end";
            if(overHud)
            {
                DrawHud();
                // The veil captures pointer input. Keep keyboard focus inside the dialog
                // without applying disabled colors to the dashboard underneath.
                Root.Query<VisualElement>().ForEach(e=>{e.focusable=false;e.tabIndex=-1;});
                Controls.Clear();
            }
            else if(overTopbar)
            {
                TopBar.Draw(this);
                Root.Query<VisualElement>().ForEach(e=>{e.focusable=false;e.tabIndex=-1;});
                Controls.Clear();
            }
            var overlay = Box(Root, "veil");
            overlay.style.backgroundImage = new StyleBackground(VeilTexture());
            if(overHud || overTopbar)
            {
                overlay.style.position=Position.Absolute;
                overlay.style.top=overlay.style.bottom=overlay.style.left=overlay.style.right=0;
            }
            var panel = Box(overlay, "panel");
            if(overHud || overTopbar) overlay.AddToClassList("hud-veil");
            bool isDiplomacy = ScreenId == "local" && LocalId == "diplomacy";
            bool cardsDialog = ScreenId == "event" && Dialog?.View["kind"]?.ToString() == "cards";
            bool sprint = ScreenId == "event" && ActionId == "sprint";
            bool pdxLocal = !isDiplomacy && (ScreenId is "menu" or "focus-prompt" || (ScreenId == "local" && !localFooterBack));
            if (isDiplomacy) panel.AddToClassList("dip-modal");
            if (ScreenId is "result" or "event" or "prelude" or "end" || ScreenId=="local" && scrollLocal || pdxLocal) panel.AddToClassList("content-panel");
            else if (!isDiplomacy && ScreenId != "settings") panel.AddToClassList("scroll-panel");
            if(sprint) panel.AddToClassList("sprint-panel");
            if((ScreenId is "event" or "result") && !sprint || pdxLocal) panel.AddToClassList("pdx-panel");
            if(cardsDialog && !sprint) panel.AddToClassList("pdx-wide");
            if(ScreenId is "prelude" or "end") panel.AddToClassList("endc-panel");
            if(ScreenId=="slots") panel.AddToClassList("slots-panel");
            if(ScreenId is "ach" or "ends") panel.AddToClassList("catalogue-panel");
            bool settings=ScreenId is "event" or "result" or "end";
            bool saves=ScreenId is "event" or "result" or "local" or "menu" or "prelude" or "end" or "focus-prompt" or "ceo-wait";
            if(settings || saves)
            {
                bool cornerSave=saves && !(overHud || overTopbar);
                VisualElement? tools=(settings && !panel.ClassListContains("sprint-panel")) || cornerSave ? Box(overlay,"corner-tools") : null;
                if(settings && !panel.ClassListContains("sprint-panel")) IconButton(tools!,"settings","settings",Text("ui.set.h"),OpenSettings);
                if(saves && (overHud || overTopbar)) Button(overlay,"slots",Text("slots.title"),OpenSlots).AddToClassList("save-corner");
                else if(saves) IconButton(tools!,"slots","safe",Text("slots.title"),OpenSlots);
            }
            switch (ScreenId)
            {
                case "focus-prompt": DrawFocusPrompt(panel); break;
                case "slots": DrawSlots(panel); break;
                case "menu": DrawMenu(panel); break;
                case "settings": DrawSettings(panel); break;
                case "ai-settings": DrawAiSettings(panel); break;
                case "ceo-wait": Label(panel,Ai("waiting"),"heading"); break;
                case "ach": AddEggCounter(panel); DrawCatalogue(panel); break;
                case "ends": DrawCatalogue(panel); break;
                case "wizard": Wizard.Draw(panel); break;
                case "local":
                    localBody!(scrollLocal?Scroll(panel):panel);
                    if (localFooterBack)
                    {
                        var localFoot = Box(panel, "modal-footer");
                        Button(localFoot, "back", Text("ui.back"), CloseLocal).AddToClassList("modal-back-btn");
                    }
                    break;
                case "event": case "result": EventPanel.Draw(this, panel); break;
                case "prelude": DrawEndingPrelude(panel); break;
                case "end": EndingPanel.Draw(this, panel); break;
                default:
                    Root.Clear(); DrawTitle(); break;
            }
        }
        internal string metaReturn = "menu";
    }
}
