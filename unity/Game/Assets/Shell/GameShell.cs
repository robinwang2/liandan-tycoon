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
        private Texture2D? titleScrim;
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
            bool fit=parent.ClassListContains("left") || parent.ClassListContains("content-panel") && !parent.ClassListContains("sprint-panel");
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
            var button = new Button(Press) { name = id, text = text, enableRichText = false }; parent.Add(button); button.SetEnabled(enabled);
            if (enabled && (group is "option" or "act" or "tab" or "side" or "settings-tab" or "advance" || ScreenId=="title" || ScreenId=="local" && group=="confirm"))
                button.RegisterCallback<PointerEnterEvent>(_=>Cue("hover"));
            if (selected) button.AddToClassList("selected"); if (enabled) Controls.Add(id, Press);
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
        internal string LocalId = "", ActionId = "";
        private Action<VisualElement>? localBody;
        private bool scrollLocal;
        internal void Local(string id, Action<VisualElement> body,bool scroll=true) { LocalId=id; localBody=body; scrollLocal=scroll; ScreenId="local"; Draw(); }
        internal void CloseLocal() { ScreenId="main"; Draw(); }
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
            if(id!=null) Controls.Add(id,Show);
        }
        internal void NewWizard() { Wizard = new Wizard(this); ScreenId = "wizard"; Draw(); }
        internal void Begin(JsonObject setup)
        {
            restoredTurn = false;
            State = GameState.NewGame(Tables, setup, Meta, RandomValue); Tab = "rd"; Side = "board"; Summary = null!;
            heardHints=null; crisis=0; quietTheme=true; lastTip=null; floorOffice=-1; State.BeginEndingJournal(); Store.SaveGame(State); Pump();
        }
        internal void Pump(GameState.Dialog? next = null)
        {
            if(next==null)ActionId="";
            Result = null!;
            if (State.Snapshot["over"] != null)
            {
                Dialog = null; turn = null;
                if (Summary == null) { Summary = Store.SettleOnce(State, Meta); Cue(GoodEnding?"good":"bad"); }
                ScreenId = State.EndingPhase; Draw(); return;
            }
            EnsureCeoTurn();
            if (next == null) turn = new TurnView(State, Tables, s => (s.NextDialog(), null));
            Dialog = next ?? turn!.Original.dialog;
            ConsumeFx();
            if (Dialog != null) { ScreenId = "event"; Cue(Dialog.View["kind"]?.ToString()=="cards"?"card":"open"); }
            else { ScreenId = "main"; PrepareTutorial(); Store.SaveGame(State); }
            Draw();
        }
        private GameState? feedbackOwner;
        private double feedbackMonth;
        private string actionLine="", changeLine="";
        private float changeUntil;
        private string ActionHeadline => feedbackOwner==State && feedbackMonth==Number(State.Snapshot["t"]!) ? actionLine : "";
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
            changeLine=display["chips"] is JsonArray changes
                ? string.Join("   ",changes.Select(c=>c!["name"]+" "+c["v"])) : "";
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
        internal void Title() { ceoTurn?.Dispose(); ceoTurn=null; ceoOwner=null; ScreenId = "title"; State = null!; Summary = null!; Dialog = null; turn = null; Draw(); }
        private void SyncOffice()
        {
            if(!office)return;
            if(ScreenId=="wizard")
                office!.Show(Wizard.Region,1,Wizard.District,Wizard.Track,-1,Wizard.OwnModel?1:0,Array.Empty<string>(),Wizard.OwnModel,
                    outfit:Wizard.Outfit,session:Wizard,animateRacks:false,wizardView:true);
            else if(State==null)
                office!.Show("bay",3,"","",-1,4,TitleRoles,titleView:true,ids:TitleStaffIds,moods:TitleStaffMoods);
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
            office!.SetBackdropDof(ScreenId=="wizard" && effectiveTier>=3);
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
            if(ActionHeadline!="" && changeLine!="" && changeUntil>Time.unscaledTime)
            {
                var notice=Label(Root,changeLine,"change-notice");
                notice.pickingMode=PickingMode.Ignore;
                notice.schedule.Execute(()=>notice.RemoveFromHierarchy()).StartingIn((long)((changeUntil-Time.unscaledTime)*1000));
            }
            if(office)
            {
                stage.RegisterCallback<GeometryChangedEvent>(_=>FrameStage(stage));
                BindSceneInput(surface);
            }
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
            if (ScreenId == "endingMovie")
            {
                DrawMovieControl();
                var slots = Button(Root,"slots",Text("slots.title"),OpenSlots);
                slots.style.position = Position.Absolute; slots.style.left=24; slots.style.bottom=24;
                return;
            }
            bool overHud=ScreenId is "event" or "result";
            if(overHud)
            {
                DrawHud();
                // The veil captures pointer input. Keep keyboard focus inside the dialog
                // without applying disabled colors to the dashboard underneath.
                Root.Query<VisualElement>().ForEach(e=>{e.focusable=false;e.tabIndex=-1;});
                Controls.Clear();
            }
            var overlay = Box(Root, "veil");
            if(overHud)
            {
                overlay.style.position=Position.Absolute;
                overlay.style.top=overlay.style.bottom=overlay.style.left=overlay.style.right=0;
            }
            var panel = Box(overlay, "panel");
            if(overHud) overlay.AddToClassList("hud-veil");
            if (ScreenId is "result" or "event" or "prelude" or "end" or "settings" || ScreenId=="local" && scrollLocal) panel.AddToClassList("content-panel");
            else panel.AddToClassList("scroll-panel");
            if(ScreenId=="event" && ActionId=="sprint") panel.AddToClassList("sprint-panel");
            bool settings=ScreenId is "event" or "result" or "end";
            bool saves=ScreenId is "event" or "result" or "local" or "prelude" or "end" or "focus-prompt" or "ceo-wait";
            if(settings || saves)
            {
                var tools=Box(overlay,"corner-tools");
                if(settings && !panel.ClassListContains("sprint-panel")) IconButton(tools,"settings","settings",Text("ui.set.h"),OpenSettings);
                if(saves && overHud) Button(overlay,"slots",Text("slots.title"),OpenSlots).AddToClassList("save-corner");
                else if(saves) IconButton(tools,"slots","safe",Text("slots.title"),OpenSlots);
            }
            if(ScreenId=="menu") Button(panel,"slots",Text("slots.title"),OpenSlots);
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
                    Button(panel,"back",Text("ui.back"),CloseLocal);
                    break;
                case "event": case "result": EventPanel.Draw(this, panel); break;
                case "prelude": DrawEndingPrelude(panel); break;
                case "end": EndingPanel.Draw(this, panel); break;
                case "meta":
                    Label(panel, Text("ui.meta.shop") + " · " + Text("ui.points", ("点数", Meta["points"]!)), "heading");
                    var shop = Scroll(panel);
                    foreach (var item in DisplayTables.Definition("META_SHOP").AsArray())
                    {
                        var row = item!; var id = row["id"]!.ToString(); bool owned = Meta["own"]![id] != null;
                        bool locked = row["need"] != null && Meta["own"]![row["need"]!.ToString()] == null;
                        Button(shop, "buy:" + id, row["name"] + " · " + (owned ? Text("ui.meta.owned") : locked ? Text("ui.meta.needPrev") : Text("ui.meta.cost", ("点数", row["cost"]!))), () => { Store.Buy(Meta, row); Draw(); }, !owned && !locked && Number(Meta["points"]!) >= Number(row["cost"]!));
                    }
                    foreach (var group in new[]{("ends","ENDINGS"),("ach","ACHIEVEMENTS")})
                    {
                        var catalogue = DisplayTables.Definition(group.Item2).AsObject(); var known = Meta[group.Item1]!.AsObject();
                        Label(shop, Text("ui.meta."+group.Item1)+"   "+known.Count+" / "+catalogue.Count,"heading");
                        foreach (var entry in catalogue.Where(pair=>known.ContainsKey(pair.Key))) Label(shop,entry.Value!["name"]+"   "+(group.Item1=="ends"?Text("ui.meta.endCount",("次数",known[entry.Key]!)):entry.Value["desc"]?.ToString()));
                    }
                    Button(panel, "back", Text("ui.back"), ()=>Page(metaReturn)); break;
                default:
                    Root.Clear(); DrawTitle(); break;
            }
        }
        internal string metaReturn = "menu";
    }
}
