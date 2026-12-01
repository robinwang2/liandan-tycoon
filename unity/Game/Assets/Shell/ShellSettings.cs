using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        private JsonObject prefs=null!,audio=null!;
        internal JsonObject BrandData=null!;
        private string prefPath="",theme="";
        internal ThemeFx Transition = null!;
        internal bool SuppressThemeFx;
#nullable enable
        private string? pendingTheme;
        private Coroutine? themeCapture;
#nullable restore
        private readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        private int effectiveTier,frames;
        private float elapsed,slowTime;
        private Label? fpsLabel, gpuInfoLabel, displayConfirmLabel;
        private string settingsTab = "game";
        private Vector2Int lastObservedScreen;
        private Vector2Int? desiredDisplaySize;
        private FullScreenMode? desiredDisplayMode;
        private float desiredDisplayUntil;
        private sealed class PendingDisplayChange
        {
            public int PrevWidth, PrevHeight, TargetWidth, TargetHeight;
            public FullScreenMode PrevMode, TargetMode;
            public float Deadline;
            public int LastShownSeconds;
        }
        private PendingDisplayChange? pendingDisplay;
        internal event Action<string>? ThemeChanged;
        internal event Action<string,float>? AudioLevelChanged;
        private static string ArtPath(string file)=>Path.Combine(Application.streamingAssetsPath,"shell-art",file);
        internal void Picture(VisualElement parent,string key,int width,int height,string name="") {
            if(!textures.TryGetValue(key,out var texture)) {
                var path=ArtPath(key+(key.StartsWith("art-")?".jpg":".png"));if(!File.Exists(path))return;
                texture=new Texture2D(2,2);if(!texture.LoadImage(File.ReadAllBytes(path),true)){Destroy(texture);throw new IOException("无法解码："+path);}textures[key]=texture;
            }
            var image=new Image {image=texture,name=name,scaleMode=width==0?ScaleMode.ScaleAndCrop:ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore}; image.style.height=height; if(width>0)image.style.width=width;else image.style.flexGrow=1;parent.Add(image);
            if(parent is Button button){
                var caption=new Label(button.text){enableRichText=false,pickingMode=PickingMode.Ignore};
                button.text=string.Empty;button.AddToClassList("icon-button");image.AddToClassList("button-glyph");
                caption.AddToClassList("button-caption");button.Add(caption);
            }
        }
        private void InitSettings(bool autoplay, string? testDirectory) {
            BrandData=JsonNode.Parse(File.ReadAllText(ArtPath("brand.json")))!.AsObject();
            string path = testDirectory != null ? Path.Combine(testDirectory,"ldt_settings.json") :
                autoplay ? "" : Path.Combine(PlayerDataDirectory,"ldt_settings.json");
            LoadAudioSettings(path);
            Language.English = Pref("language", !autoplay && Application.systemLanguage == SystemLanguage.English ? 1 : 0) == 1;
            lastObservedScreen = new Vector2Int(Screen.width, Screen.height);
            if (!autoplay) ApplySavedDisplay();
            InitSound();ApplyGraphics();ApplyVolume();
        }
        private static int DisplayModeToInt(FullScreenMode mode) => mode switch {
            FullScreenMode.ExclusiveFullScreen => 0,
            FullScreenMode.Windowed => 2,
            _ => 1,
        };
        private static FullScreenMode IntToDisplayMode(int value) => value switch {
            0 => FullScreenMode.ExclusiveFullScreen,
            2 => FullScreenMode.Windowed,
            _ => FullScreenMode.FullScreenWindow,
        };
        private string DisplayModeLabel(FullScreenMode mode) => mode switch {
            FullScreenMode.ExclusiveFullScreen => Language.Tr("全屏"),
            FullScreenMode.Windowed => Language.Tr("窗口"),
            _ => Language.Tr("无边框窗口"),
        };
        private Vector2Int CurrentDisplaySize() {
            if (auditDriver != null) return auditDriver.AuditSize;
            if (pendingDisplay != null) return new Vector2Int(pendingDisplay.TargetWidth, pendingDisplay.TargetHeight);
            if (desiredDisplaySize.HasValue && Time.unscaledTime < desiredDisplayUntil) return desiredDisplaySize.Value;
            return new Vector2Int(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
        }
        private FullScreenMode CurrentDisplayMode() {
            if (auditDriver != null) return IntToDisplayMode(Pref("displayMode", 2));
            if (pendingDisplay != null) return pendingDisplay.TargetMode;
            if (desiredDisplayMode.HasValue && Time.unscaledTime < desiredDisplayUntil) return desiredDisplayMode.Value;
            return IntToDisplayMode(DisplayModeToInt(Screen.fullScreenMode));
        }
        private List<Vector2Int> AvailableResolutions(Vector2Int current) {
            var set = new HashSet<Vector2Int>();
            int maxW = current.x, maxH = current.y;
            if (Display.main != null && Display.main.systemWidth > 0 && Display.main.systemHeight > 0) {
                maxW = Mathf.Max(maxW, Display.main.systemWidth);
                maxH = Mathf.Max(maxH, Display.main.systemHeight);
            }
            foreach (var res in Screen.resolutions) {
                if (res.width >= 640 && res.height >= 480) {
                    set.Add(new Vector2Int(res.width, res.height));
                    if (res.width > maxW) maxW = res.width;
                    if (res.height > maxH) maxH = res.height;
                }
            }
            foreach (var preset in new[] {
                new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(1600, 900),
                new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3840, 2160) }) {
                if (preset.x <= maxW && preset.y <= maxH) set.Add(preset);
            }
            if (current.x > 0 && current.y > 0) set.Add(current);
            return set.OrderByDescending(v => v.x).ThenByDescending(v => v.y).ToList();
        }
        private void ApplySavedDisplay() {
            bool hasMode = prefs["displayMode"] != null;
            bool hasRes = prefs["resWidth"] != null && prefs["resHeight"] != null;
            if (!hasMode && !hasRes) return;
            var mode = hasMode ? IntToDisplayMode(Pref("displayMode", DisplayModeToInt(Screen.fullScreenMode))) : Screen.fullScreenMode;
            int w = hasRes ? Pref("resWidth", Screen.width) : Screen.width;
            int h = hasRes ? Pref("resHeight", Screen.height) : Screen.height;
            if (w < 640 || h < 480) { w = Screen.width; h = Screen.height; }
            if (Display.main != null && Display.main.systemWidth > 0 && Display.main.systemHeight > 0 &&
                (w > Display.main.systemWidth || h > Display.main.systemHeight)) {
                w = Display.main.systemWidth;
                h = Display.main.systemHeight;
            }
            ApplyDisplay(w, h, mode);
        }
        private void ApplyDisplay(int width, int height, FullScreenMode mode) {
            if (width < 640 || height < 480) return;
            Screen.SetResolution(width, height, mode);
            desiredDisplaySize = new Vector2Int(width, height);
            desiredDisplayMode = mode;
            desiredDisplayUntil = Time.unscaledTime + 1.5f;
            UpdatePanelScale();
        }
        private void RequestDisplayChange(int width, int height, FullScreenMode mode) {
            if (pendingDisplay != null) return;
            var prevSize = CurrentDisplaySize();
            var prevMode = CurrentDisplayMode();
            if (width == prevSize.x && height == prevSize.y && mode == prevMode) return;
            pendingDisplay = new PendingDisplayChange {
                PrevWidth = prevSize.x, PrevHeight = prevSize.y, PrevMode = prevMode,
                TargetWidth = width, TargetHeight = height, TargetMode = mode,
                Deadline = Time.unscaledTime + 10f, LastShownSeconds = 10,
            };
            ApplyDisplay(width, height, mode);
            Draw();
        }
        private void ConfirmDisplayChange() {
            if (pendingDisplay == null) return;
            var committed = pendingDisplay;
            pendingDisplay = null;
            SetPref("resWidth", committed.TargetWidth);
            SetPref("resHeight", committed.TargetHeight);
            SetPref("displayMode", DisplayModeToInt(committed.TargetMode));
            desiredDisplaySize = new Vector2Int(committed.TargetWidth, committed.TargetHeight);
            desiredDisplayMode = committed.TargetMode;
            desiredDisplayUntil = Time.unscaledTime + 1.5f;
            Draw();
        }
        private void RevertDisplayChange(bool redraw = true) {
            if (pendingDisplay == null) return;
            var reverted = pendingDisplay;
            pendingDisplay = null;
            ApplyDisplay(reverted.PrevWidth, reverted.PrevHeight, reverted.PrevMode);
            if (redraw) Draw();
        }
        private string GpuInfoText() {
            var resolution = CurrentDisplaySize();
            return SystemInfo.graphicsDeviceName + " · " + resolution.x + " × " + resolution.y;
        }
        private void TickDisplayConfirm() {
            var currentScreen = new Vector2Int(Screen.width, Screen.height);
            if (currentScreen != lastObservedScreen) {
                lastObservedScreen = currentScreen;
                UpdatePanelScale();
                if (desiredDisplaySize.HasValue && currentScreen == desiredDisplaySize.Value &&
                    (!desiredDisplayMode.HasValue || Screen.fullScreenMode == desiredDisplayMode.Value)) {
                    desiredDisplaySize = null;
                    desiredDisplayMode = null;
                }
                if (gpuInfoLabel?.panel != null && auditDriver == null)
                    gpuInfoLabel.text = GpuInfoText();
            }
            if (pendingDisplay == null) return;
            float remaining = pendingDisplay.Deadline - Time.unscaledTime;
            if (remaining <= 0f) { RevertDisplayChange(); return; }
            int seconds = Mathf.Clamp(Mathf.CeilToInt(remaining), 1, 10);
            if (seconds != pendingDisplay.LastShownSeconds) {
                pendingDisplay.LastShownSeconds = seconds;
                if (displayConfirmLabel?.panel != null)
                    displayConfirmLabel.text = UiCopy("displayConfirm", seconds);
            }
        }
        private void LoadAudioSettings(string path) {
            audio=JsonNode.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath,"tables/audio.json")))!.AsObject();
            prefPath=path;prefs=new JsonObject();
            if(File.Exists(prefPath)){try{prefs=JsonNode.Parse(File.ReadAllText(prefPath))!.AsObject();}catch(Exception error){Debug.LogWarning("设置读取失败，使用默认值："+error.Message);}}
        }
        private int Pref(string key,int fallback)=>prefs[key] is JsonValue value && value.TryGetValue<int>(out var count)?count:fallback;
        private void SetPref(string key,int value){prefs[key]=value;if(prefPath!=""){Directory.CreateDirectory(Path.GetDirectoryName(prefPath)!);File.WriteAllText(prefPath,prefs.ToJsonString());}}
        private int Volume(string id)=>Pref(id,(int)Math.Round(Number(audio["VOLUMES"]![id]!)*100));
        private void ApplyVolume(){
            bool muted=Pref("mute",0)!=0;
            foreach(var pair in audio["VOLUMES"]!.AsObject()){
                string bus=pair.Key; float value=Volume(bus)/100f;
                SendSound(s=>s.SetVolume(bus,value)); AudioLevelChanged?.Invoke(bus,muted?0:value);
            }
            SendSound(s=>s.SetMuted(muted));
        }
        internal void SetVisualGraphics()
        {
            // Match the web capture's low tier in this test player's in-memory settings.
            prefs["auto"]=0;
            prefs["tier"]=2;
            prefs["scale"]=100;
            prefs["vsync"]=0;
            ApplyGraphics();
        }
        private void ApplyGraphics(int? adaptive=null){effectiveTier=Mathf.Clamp(adaptive??Pref("tier",3),0,6);QualitySettings.SetQualityLevel(Mathf.RoundToInt(effectiveTier*(QualitySettings.names.Length-1)/6f),true);
            bool vsync=Pref("vsync",0)!=0;
            int cap=Pref("cap",-1);QualitySettings.vSyncCount=vsync?1:0;Application.targetFrameRate=vsync?-1:cap<0?(effectiveTier==0?30:-1):cap==0?-1:cap;
            // 使用当前 URP 实例的渲染比例，不改变窗口和 UI 的分辨率。
            var pipeline=GraphicsSettings.currentRenderPipeline; if(pipeline!=null)pipeline.GetType().GetProperty("renderScale")?.SetValue(pipeline,Mathf.Clamp(Pref("scale",100),50,150)/100f);
            office?.SetQualityTier(effectiveTier);
        }
        private void Update(){PumpRecording();if(Root==null)return;UpdatePanelScale();TickDisplayConfirm();CaptureCeo();Transition.Tick();if(Input.anyKeyDown)UnlockSound();if(Time.unscaledTimeAsDouble>=sceneAt)UpdateSoundScene();HandleKeys();elapsed+=Time.unscaledDeltaTime;frames++;if(elapsed<1)return;float fps=frames/elapsed;
            if(fpsLabel?.panel!=null)fpsLabel.text=Mathf.RoundToInt(fps)+" FPS";
            if(ScreenId=="main" && Pref("auto",1)!=0 && fps<23)slowTime+=elapsed;else slowTime=0;
            if(slowTime>=5 && effectiveTier>0){ApplyGraphics(effectiveTier-1);slowTime=0;}frames=0;elapsed=0;
        }
        internal void DrawFps(VisualElement bar){fpsLabel=Pref("fps",0)!=0?Label(bar,"— FPS"):null;}
        private void Page(string page){ScreenId=page;Draw();}
        internal void OpenMenu()=>Page("menu");
        private void PrepareResume(GameState save)
        {
            ceoTurn?.Dispose(); ceoTurn=null; ceoOwner=null; restoredTurn=true; State=save;
            Tab="rd"; Side="board"; floorOffice=-1; lastTip=null; heardHints=null; crisis=0; quietTheme=true; Summary=null!;
        }
        private void Resume(GameState save) { PrepareResume(save); Pump(); }
        private string settingsReturn = "menu";
        internal void OpenSettings() { settingsReturn = ScreenId; settingsTab = "game"; Page("settings"); }
        private void CloseSettings() { if (pendingDisplay != null) RevertDisplayChange(false); Page(settingsReturn); }
        internal void SetLanguage(bool english)
        {
            Language.English = english;
            SetPref("language", english ? 1 : 0);
            Draw();
        }
        private void DrawMenu(VisualElement panel)
        {
            var slot = State == null ? Store.Inspect(0) : null;
            bool muted = Pref("mute", 0) != 0;
            Action close = () => Page(State == null ? "title" : "main");
            var options = State != null
                ? new List<(string id, string label, string? hint, Action click, bool enabled)>
                {
                    ("resume", Text("ui.menu.resume"), null, () => Page("main"), true),
                    ("settings", Text("ui.menu.settings"), null, OpenSettings, true),
                    ("mute", Text(muted ? "ui.menu.unmute" : "ui.menu.mute"), null, () => { SetPref("mute", muted ? 0 : 1); ApplyVolume(); Draw(); }, true),
                    ("title", Text("ui.menu.quit"), null, () => { Store.SaveGame(State); Title(); }, true),
                }
                : new List<(string id, string label, string? hint, Action click, bool enabled)>
                {
                    ("resume", Language.Tr("继续"), null, () => LoadSlot(slot!), slot?.State != null),
                    ("new", Text("ui.title.new"), null, NewWizard, true),
                    ("slots", Text("slots.title"), null, OpenSlots, true),
                    ("settings", Text("ui.set.h"), null, OpenSettings, true),
                    ("mute", Text(muted ? "ui.menu.unmute" : "ui.menu.mute"), null, () => { SetPref("mute", muted ? 0 : 1); ApplyVolume(); Draw(); }, true),
                    ("meta", Text("ui.meta.shop"), null, () => { metaReturn = "menu"; Page("meta"); }, true),
                    ("ach", Text("ui.meta.ach"), null, () => Page("ach"), true),
                    ("ends", Text("ui.meta.ends"), null, () => Page("ends"), true),
                    ("quit", Language.Tr("退出游戏"), null, () => Application.Quit(), true),
                };
            DrawPdxLocal(panel, "sys", Text("ui.menu.icon") + " " + Text("ui.menu.title"), Text("ui.menu.text"), options, true, "close", close);
        }
        private void DrawCatalogue(VisualElement panel)
        {
            var ends = ScreenId == "ends";
            var catalogue = DisplayTables.Definition(ends ? "ENDINGS" : "ACHIEVEMENTS").AsObject();
            var known = Meta[ScreenId]!.AsObject();
            var head = Box(panel, "catalogue-header");
            Label(head, Text("ui.meta." + ScreenId), "heading");
            Label(head, known.Count + " / " + catalogue.Count, "catalogue-count");
            var body = Scroll(panel);
            DrawGalPills(body, ScreenId, showAll: true);
            var foot = Box(panel, "modal-footer");
            Button(foot, "back", Text("ui.back"), OpenMenu).AddToClassList("modal-back-btn");
        }
        private void DrawSettings(VisualElement panel)
        {
            gpuInfoLabel = null;
            displayConfirmLabel = null;
            panel.AddToClassList("settings-panel");

            var header = Box(panel, "settings-header");
            Picture(header, "icon-settings", 22, 22);
            Label(header, Text("ui.set.h"), "heading");

            var tabs = Box(panel, "settings-tabs");
            foreach (var (id, title) in new[] {
                ("game", Language.Tr("游戏")),
                ("graphics", Language.Tr("画面")),
                ("audio", Text("ui.set.sound")),
            })
            {
                string tab = id;
                Button(tabs, "settings-tab:" + tab, title, () => {
                    if (settingsTab == tab) return;
                    settingsTab = tab;
                    Draw();
                }, true, settingsTab == tab);
            }

            var body = Scroll(panel);
            body.AddToClassList("settings-body");

            void TogglePref(VisualElement parent, string key, string title, int fallback, Action? apply = null)
            {
                var field = new Toggle(title) { value = Pref(key, fallback) != 0 };
                parent.Add(field);
                field.RegisterValueChangedCallback(change => {
                    SetPref(key, change.newValue ? 1 : 0);
                    apply?.Invoke();
                });
            }
            void SliderPref(VisualElement parent, string key, string title, int min, int max, int value, Action apply, int step = 1)
            {
                var field = new SliderInt(title, min, max) { value = value, showInputField = true };
                parent.Add(field);
                field.RegisterValueChangedCallback(change => {
                    int next = Mathf.Clamp(Mathf.RoundToInt(change.newValue / (float)step) * step, min, max);
                    field.SetValueWithoutNotify(next);
                    SetPref(key, next);
                    apply();
                });
            }

            if (settingsTab == "game")
            {
                var langCard = Box(body, "settings-card");
                var langRow = Box(langCard, "settings-row");
                Label(langRow, Language.Tr("语言"), "settings-row-label");
                var languages = Box(langRow, "settings-choices");
                Button(languages, "lang:zh", "中文", () => SetLanguage(false), true, !Language.English);
                Button(languages, "lang:en", "English", () => SetLanguage(true), true, Language.English);

#if !LIANDAN_TRIAL
                var aiCard = Box(body, "settings-card");
                var aiRow = Box(aiCard, "settings-row");
                var aiInfo = Box(aiRow, "settings-row-info");
                Label(aiInfo, Ai("settings"), "settings-field-title");
                Label(aiInfo, Language.Tr("配置 API Key、接入地址与对手模型"), "settings-hint");
                Button(aiRow, "ai-settings", Language.Tr("配置"), () => Page("ai-settings")).AddToClassList("settings-action-btn");
#endif

                var playCard = Box(body, "settings-card");
                playCard.AddToClassList("settings-card-last");
                TogglePref(playCard, "monthlyFocus", Text("focus.setting"), 1);
                TogglePref(playCard, "themefx", Text("ui.set.themefx"), 1, ApplyTheme);
            }
            else if (settingsTab == "graphics")
            {
                var currentSize = CurrentDisplaySize();
                var currentMode = CurrentDisplayMode();

                var displayCard = Box(body, "settings-card");
                var modeRow = Box(displayCard, "settings-row");
                Label(modeRow, Language.Tr("显示模式"), "settings-row-label");
                var modes = Box(modeRow, "settings-choices");
                foreach (var (code, mode) in new[] {
                    (0, FullScreenMode.ExclusiveFullScreen),
                    (1, FullScreenMode.FullScreenWindow),
                    (2, FullScreenMode.Windowed),
                })
                {
                    var chosenMode = mode;
                    Button(modes, "display:" + code, DisplayModeLabel(chosenMode),
                        () => RequestDisplayChange(CurrentDisplaySize().x, CurrentDisplaySize().y, chosenMode),
                        true, DisplayModeToInt(currentMode) == code);
                }

                var resolutions = AvailableResolutions(currentSize);
                var resLabels = resolutions.Select(r => r.x + " × " + r.y).ToList();
                int selectedRes = resolutions.FindIndex(r => r == currentSize);
                if (selectedRes < 0) selectedRes = 0;
                var resField = new DropdownField(Language.Tr("分辨率"), resLabels, selectedRes) { name = "resolution" };
                displayCard.Add(resField);
                resField.RegisterValueChangedCallback(_ => {
                    int idx = resField.index;
                    if (idx < 0 || idx >= resolutions.Count) return;
                    var chosen = resolutions[idx];
                    RequestDisplayChange(chosen.x, chosen.y, CurrentDisplayMode());
                });

                TogglePref(displayCard, "vsync", Language.Tr("垂直同步"), 0, () => ApplyGraphics());

                var qualityCard = Box(body, "settings-card");
                Label(qualityCard, Language.Tr("画质预设"), "settings-field-title");
                string[] levels = { "手机", "极简", "流畅", "均衡", "高", "电影", "极致" };
                var tiers = Box(qualityCard, "settings-choices");
                for (int index = 0; index < levels.Length; index++)
                {
                    int tier = index;
                    Button(tiers, "tier:" + tier, Language.Tr(levels[tier]), () => {
                        SetPref("tier", tier); SetPref("auto", 0); ApplyGraphics(); Draw();
                    }, true, tier == effectiveTier);
                }

                SliderPref(qualityCard, "scale", Text("ui.set.scale") + " %", 50, 150, Pref("scale", 100), () => ApplyGraphics(), 10);

                var capRow = Box(qualityCard, "settings-row");
                Label(capRow, Text("ui.set.fps"), "settings-row-label");
                var caps = Box(capRow, "settings-choices");
                foreach (int cap in new[] { -1, 30, 60, 0 })
                    Button(caps, "cap:" + cap, cap == -1 ? Text("ui.set.fps.auto") : cap == 0 ? Text("ui.set.fps.none") : cap.ToString(),
                        () => { SetPref("cap", cap); ApplyGraphics(); Draw(); }, true, Pref("cap", -1) == cap);

                TogglePref(qualityCard, "auto", Text("ui.set.auto"), 1, () => ApplyGraphics());
                TogglePref(qualityCard, "fps", Text("ui.set.showFps"), 0);

                gpuInfoLabel = Label(body, GpuInfoText(), "settings-gpu");
            }
            else
            {
                var audioCard = Box(body, "settings-card");
                audioCard.AddToClassList("settings-card-last");
                foreach (var pair in audio["VOLUMES"]!.AsObject())
                    SliderPref(audioCard, pair.Key, Text("ui.set.vol." + pair.Key) + " %", 0, 100, Volume(pair.Key), ApplyVolume);
                TogglePref(audioCard, "mute", Text("ui.set.mute"), 0, ApplyVolume);
            }

            var footer = Box(panel, "settings-footer");
            Button(footer, "back", Text("ui.set.done"), CloseSettings);

            if (pendingDisplay != null)
            {
                panel.Query<VisualElement>().ForEach(e => { e.focusable = false; e.tabIndex = -1; });
                Controls.Clear();
                var confirmVeil = Box(panel.parent, "settings-confirm-veil");
                var card = Box(confirmVeil, "settings-confirm-card");
                Label(card, Language.Tr("确认显示设置"), "settings-confirm-title");
                int seconds = Mathf.Clamp(Mathf.CeilToInt(pendingDisplay.Deadline - Time.unscaledTime), 1, 10);
                pendingDisplay.LastShownSeconds = seconds;
                displayConfirmLabel = Label(card, UiCopy("displayConfirm", seconds), "settings-confirm-body");
                Label(card, DisplayModeLabel(pendingDisplay.TargetMode) + " · " + pendingDisplay.TargetWidth + " × " + pendingDisplay.TargetHeight, "settings-confirm-meta");
                var actions = Box(card, "settings-confirm-actions");
                Button(actions, "display-revert", Language.Tr("还原"), () => RevertDisplayChange()).AddToClassList("confirm-secondary");
                Button(actions, "display-keep", Language.Tr("保留"), ConfirmDisplayChange).AddToClassList("confirm-primary");
            }
        }
        private void ApplyTheme(){var next=State==null || ScreenId=="wizard" || ScreenId=="title"?"default":ScreenId=="result" && theme!=""?(pendingTheme??theme):State.InterfaceTheme;
            bool effect=!quietTheme;quietTheme=false;
            bool audible=theme!="" && effect && State!=null && AudioPlayPage(ScreenId) && next!="default";
            bool animate=audible && !SuppressThemeFx && Pref("themefx",1)!=0;
            if(!animate || next==theme){
                if(themeCapture!=null){StopCoroutine(themeCapture);themeCapture=null;pendingTheme=null;}
                if(!animate)Transition.Stop();
                if(next!=theme)CommitTheme(next,audible);
                return;
            }
            pendingTheme=next;
            if(themeCapture==null){Transition.Stop();themeCapture=StartCoroutine(CaptureTheme());}
        }
        private IEnumerator CaptureTheme(){
            // Draw 只清子元素，旧主题类留在文档根上，直到这一帧真正画完。
            yield return new WaitForEndOfFrame();
            var next=pendingTheme!;themeCapture=null;pendingTheme=null;
            var shot=ScreenCapture.CaptureScreenshotAsTexture();
            CommitTheme(next,true);SendSound(s=>s.SetFlavor(next));
            if(shot!=null)Transition.Play(FxKind(next),shot);
        }
        private static string FxKind(string name)=>name=="soviet"?"burn":name=="cold"?"frost":"bloom";
        private void CommitTheme(string next,bool audible){
            if(theme!="")Root.RemoveFromClassList("theme-"+theme);
            theme=next;Root.AddToClassList("theme-"+next);ThemeChanged?.Invoke(next);
            if(audible)Cue(next=="cold"?"freeze":FxKind(next));
        }
        private void OnDestroy(){ClearSlotImages();if(titleScrim!=null)Destroy(titleScrim);if(veilTexture!=null)Destroy(veilTexture);if(crisisEdgeTexture!=null)Destroy(crisisEdgeTexture);ceoTurn?.Dispose();ceoTurn=null;Transition?.Stop();auditDriver?.ReleaseAuditTargets();audit?.Dispose();if(soundSource!=null)soundSource.Stop();if(soundClip!=null)Destroy(soundClip);foreach(var texture in textures.Values)Destroy(texture);}
        private bool NavigateBack(){
            if(pendingDisplay!=null){ RevertDisplayChange(); return true; }
            if(Controls.TryGetValue("back",out var back)) back();
            else if(Controls.TryGetValue("close",out var close)) close();
            else if(ScreenId=="main" || ScreenId=="title") OpenMenu();
            else if(ScreenId=="menu") Page(State==null?"title":"main");
            else if(ScreenId=="result" || ScreenId=="endingMovie") Controls["advance"]();
            else if(ScreenId=="end") Title();
            else return false;
            return true;
        }
        private void HandleKeys(){
            if(ScreenId!="main")return;bool up=Input.GetKeyDown(KeyCode.PageUp),down=Input.GetKeyDown(KeyCode.PageDown),all=Input.GetKeyDown(KeyCode.Home);
            if(!(up||down||all) || Tables.Definition("FLOOR_PLANS")[floorOffice.ToString()] is not JsonArray plan)return;
            int next=all?plan.Count:Mathf.Clamp((floor<0?plan.Count:floor)+(up?1:-1),0,plan.Count);MoveFloor(next==plan.Count?-1:next,plan.Count);Draw();}
    }
}
