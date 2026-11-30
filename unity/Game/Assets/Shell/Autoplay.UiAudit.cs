using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Liandan.Ceo;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        internal Vector2Int AuditSize { get; }
        private Camera auditCamera = null!;
        private PanelSettings auditPanel = null!;
        private RenderTexture sceneTarget = null!, uiTarget = null!;
        private RenderTexture? previousSceneTarget, previousUiTarget;
        private bool previousClear;
        private Color previousClearValue;
        private Material composite = null!;

        internal void BindAuditTargets(Camera camera, PanelSettings panel)
        {
            auditCamera = camera;
            auditPanel = panel;
            previousSceneTarget = camera.targetTexture;
            previousUiTarget = panel.targetTexture;
            previousClear = panel.clearColor;
            previousClearValue = panel.colorClearValue;
            RenderTexture Target(string name)
            {
                var texture = new RenderTexture(AuditSize.x, AuditSize.y, 24, RenderTextureFormat.ARGB32) { name = name };
                if (!texture.Create() || texture.width != AuditSize.x || texture.height != AuditSize.y)
                {
                    UnityEngine.Object.Destroy(texture);
                    throw new InvalidOperationException($"Cannot allocate {name} at {AuditSize}");
                }
                return texture;
            }
            sceneTarget = Target("Audit office");
            uiTarget = Target("Audit panel");
            composite = new Material(GameShell.Required<Shader>("AuditComposite"));
            composite.SetTexture("_PanelTex", uiTarget);
            camera.targetTexture = sceneTarget;
            panel.clearColor = true;
            panel.colorClearValue = Color.clear;
            panel.targetTexture = uiTarget;
        }

        internal void ReleaseAuditTargets()
        {
            if (auditCamera) auditCamera.targetTexture = previousSceneTarget;
            if (auditPanel)
            {
                auditPanel.targetTexture = previousUiTarget;
                auditPanel.clearColor = previousClear;
                auditPanel.colorClearValue = previousClearValue;
            }
            UnityEngine.Object.Destroy(sceneTarget);
            UnityEngine.Object.Destroy(uiTarget);
            UnityEngine.Object.Destroy(composite);
        }

        // At end of frame both producers have finished, regardless of their render order.
        private void SaveAuditPng(string name)
        {
            var active = RenderTexture.active;
            bool writeSrgb = GL.sRGBWrite;
            var merged = RenderTexture.GetTemporary(AuditSize.x, AuditSize.y, 0, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(AuditSize.x, AuditSize.y, TextureFormat.RGB24, false);
            try
            {
                GL.sRGBWrite = merged.sRGB;
                Graphics.Blit(sceneTarget, merged, composite);
                RenderTexture.active = merged;
                pixels.ReadPixels(new Rect(0, 0, merged.width, merged.height), 0, 0, false);
                if (name == "main") CheckRenderedHud(pixels);
                File.WriteAllBytes(Path.Combine(shots, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                GL.sRGBWrite = writeSrgb;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(merged);
                UnityEngine.Object.Destroy(pixels);
            }
        }

        private void CheckRenderedHud(Texture2D frame)
        {
            var root = game.Root.worldBound;
            Color Sample(float x, float y) => frame.GetPixel(
                Mathf.Clamp((int)((x-root.xMin) * frame.width / root.width), 0, frame.width-1),
                Mathf.Clamp(frame.height-1-(int)((y-root.yMin) * frame.height / root.height), 0, frame.height-1));
            var bar = game.Root.Q(className:"bar");
            var next=bar.Q<Button>("month");
            var expected=next.resolvedStyle.backgroundColor;
            int painted=0;
            for(int y=1;y<5;y++) for(int x=1;x<9;x++)
            {
                var r=next.worldBound;
                var pixel=Sample(r.x+r.width*x/9,r.y+r.height*y/5);
                if(Mathf.Max(Mathf.Abs(pixel.r-expected.r),Mathf.Abs(pixel.g-expected.g),Mathf.Abs(pixel.b-expected.b))<.08f) painted++;
            }
            if(painted<8) throw new InvalidOperationException($"Offscreen HUD primary button missing from {AuditSize}");

            var stage = game.Root.Q(className:"stage").worldBound;
            float darkest = 1, brightest = 0;
            for (int row = 1; row < 8; row++)
                for (int column = 1; column < 12; column++)
                {
                    float light = Sample(stage.xMin + stage.width * column / 12, stage.yMin + stage.height * row / 8).grayscale;
                    darkest = Mathf.Min(darkest, light);
                    brightest = Mathf.Max(brightest, light);
                }
            if (brightest-darkest < .1f)
                throw new InvalidOperationException($"Office viewport is blank in {AuditSize} capture");
        }

        // Only the screenshot player uses this provider. Keep the normal mock's decisions,
        // agreement schema and settlement, with sample dialogue in the capture language.
        internal ICeoProvider MockProvider() => new AuditProvider(game);
        private sealed class AuditProvider : ICeoProvider
        {
            private readonly GameShell shell;
            private readonly MockCeoProvider mock=new MockCeoProvider();
            internal AuditProvider(GameShell shell) { this.shell=shell; }
            public async Task<string> Send(string operation,JsonObject context,CancellationToken token)
            {
                string raw=await mock.Send(operation,context,token);
                if(operation!="talk" && operation!="judge") return raw;
                var reply=JsonNode.Parse(raw)!;
                if(operation=="judge")
                {
                    reply["summary"]=shell.UiCopy("auditSummary");
                    reply["memory"]![0]!["text"]=shell.UiCopy("auditMemory");
                }
                else
                {
                    bool offer=context["message"]?.ToString()==shell.UiCopy("auditAsk");
                    reply["reply"]=shell.UiCopy(offer?"auditOffer":"auditChatReply");
                    if(!offer) reply["offer"]=null;
                }
                return reply.ToJsonString();
            }
        }

        private void AuditShot(string name,string screen)
        {
            if(game.ScreenId!=screen || game.Language.English!=auditEnglish)
                throw new InvalidOperationException($"Expected {name} on {screen}, found {game.ScreenId}");
            var root=game.Root;
            var reference = (Vector2)AuditSize / GameShell.UiZoom(AuditSize);
            void Inside(Rect item, Rect container, string control, bool scrollsVertically = false)
            {
                if (!(item.width > 0 && item.height > 0 && item.xMin >= container.xMin - 1 && item.xMax <= container.xMax + 1 &&
                      (scrollsVertically || item.yMin >= container.yMin - 1 && item.yMax <= container.yMax + 1)))
                    throw new InvalidOperationException($"{name}: {control} {item} outside {container}");
            }
            // Render target pixels and logical panel units diverge above the web zoom cap.
            if (Mathf.Abs(root.layout.width - reference.x) > 1 || Mathf.Abs(root.layout.height - reference.y) > 1)
                throw new InvalidOperationException($"{name}: {AuditSize} target has logical layout {root.layout}, expected {reference}");
            var panel=root.Q(className:"panel");
            if (panel != null) Inside(panel.worldBound, root.worldBound, "modal");
            foreach (var scroll in root.Query<ScrollView>().ToList())
                Inside(scroll.contentViewport.worldBound, scroll.parent.worldBound, "scroll viewport");
            foreach(var button in root.Query<Button>().ToList())
            {
                if(button.worldBound.width<=0) continue;
                var scroll = button.GetFirstAncestorOfType<ScrollView>();
                if (scroll != null && scroll.contentContainer.Contains(button))
                {
                    Inside(button.worldBound, scroll.contentViewport.worldBound, button.name, scrollsVertically: true);
                    continue;
                }
                var bounds=panel!=null && panel.Contains(button)?panel.worldBound:root.worldBound;
                Inside(button.worldBound,bounds,button.name);
            }
            var bar=root.Q(className:"bar");
            var hud=root.Q(className:"body");
            var sprint=root.Q(className:"sprint-panel");
            var title=root.Q(className:"title-screen");
            var wizard=root.Q(className:"wizard-panel");
            foreach(var text in root.Query<TextElement>().ToList())
            {
                bool compact=bar?.Contains(text)==true || hud?.Contains(text)==true || sprint?.Contains(text)==true || title?.Contains(text)==true || wizard?.Contains(text)==true || text.ClassListContains("save-corner");
                if(text.worldBound.width>0 && text.worldBound.height>0 && !string.IsNullOrWhiteSpace(text.text) && text.resolvedStyle.fontSize<(compact?10:13))
                    throw new InvalidOperationException($"{name}: font below the layout minimum for {text.text}");
            }
            if(screen=="main")
            {
                CheckHudLayout();
                if(root.Q(className:"left").layout.width<300 || root.Q(className:"stage").layout.height<root.Q(className:"body").layout.height*.5f)
                    throw new InvalidOperationException("HUD has too little room for the actions or office");
            }
            if(name=="negotiation")
            {
                var send=root.Q<Button>("send:openbi");
                var input=root.Q<TextField>("ceo-input");
                foreach(var field in new VisualElement[]{send,input})
                    if(field.GetFirstAncestorOfType<ScrollView>()!=null || !root.worldBound.Contains(field.worldBound.min) ||
                       !root.worldBound.Contains(field.worldBound.max) || field.worldBound.Overlaps(root.Q<Button>("back").worldBound))
                        throw new InvalidOperationException("Negotiation composer is clipped or overlaps Back");
            }
            if (name=="tutorial-focus")
            {
                var tip = root.Q<Button>("tip");
                var card = root.Q(className:"tutorial");
                var details = card.Q<ScrollView>();
                Inside(tip.worldBound,card.worldBound,"tutorial acknowledgement");
                if (tip.parent != card || details.worldBound.yMax > tip.worldBound.yMin + 1)
                    throw new InvalidOperationException($"{name}: tutorial text overlaps the acknowledgement");
            }
            if (screen=="wizard")
            {
                var form = root.Q<ScrollView>(className:"wizard-options");
                var preview = root.Q(className:"wizard-preview").worldBound;
                if (Mathf.Abs(form.worldBound.yMin-preview.yMin)>1 || Mathf.Abs(form.worldBound.yMax-preview.yMax)>1 ||
                    Mathf.Abs(form.contentContainer[0].worldBound.yMin-form.contentViewport.worldBound.yMin)>8)
                    throw new InvalidOperationException($"{name}: wizard columns or first field misaligned");
                var steps = root.Q(className:"wizard-steps");
                var stepItems = steps?.Query(className:"wizard-step").ToList();
                if (steps == null || stepItems == null || stepItems.Count != 5)
                    throw new InvalidOperationException($"{name}: wizard steps header missing");
                float stepY = stepItems[0].worldBound.yMin;
                Rect previousStep = Rect.zero;
                foreach (var item in stepItems)
                {
                    Inside(item.worldBound, steps.worldBound, "wizard-step");
                    if (Mathf.Abs(item.worldBound.yMin - stepY) > 1 || (previousStep.width > 0 && previousStep.xMax > item.worldBound.xMin + 1))
                        throw new InvalidOperationException($"{name}: wizard step wrapped or overlapped");
                    previousStep = item.worldBound;
                }
                var previewImage = root.Q<Image>(className:"wizard-avatar-image");
                if (previewImage == null || previewImage.image == null || previewImage.worldBound.width <= 0 || previewImage.worldBound.height <= 0)
                    throw new InvalidOperationException($"{name}: wizard 3D founder preview missing");
                foreach (var field in form.contentContainer.Query<VisualElement>(className:"unity-base-field").ToList())
                    if (field.worldBound.width > 0) Inside(field.worldBound, form.contentViewport.worldBound, string.IsNullOrEmpty(field.name) ? field.GetType().Name : field.name, scrollsVertically: true);
                var foot = root.Q(className:"wizard-foot");
                if (foot == null) throw new InvalidOperationException($"{name}: wizard footer missing");
                var footBtns = foot.Query<Button>().ToList();
                Rect previousFoot = Rect.zero;
                foreach (var btn in footBtns)
                {
                    Inside(btn.worldBound, foot.worldBound, btn.name);
                    if (previousFoot.width > 0 && previousFoot.xMax > btn.worldBound.xMin + 1)
                        throw new InvalidOperationException($"{name}: wizard footer button overlapped: {btn.name}");
                    previousFoot = btn.worldBound;
                }
            }
            if (screen=="settings")
            {
                var tabs = root.Q(className:"settings-tabs");
                if (tabs == null || tabs.childCount != 3)
                    throw new InvalidOperationException($"{name}: settings tabs missing");
                float tabY = tabs[0].worldBound.yMin;
                Rect previousTab = Rect.zero;
                foreach (var tab in tabs.Children())
                {
                    Inside(tab.worldBound, tabs.worldBound, tab.name);
                    if (Mathf.Abs(tab.worldBound.yMin - tabY) > 1 || (previousTab.width > 0 && previousTab.xMax > tab.worldBound.xMin + 1))
                        throw new InvalidOperationException($"{name}: settings tab wrapped or overlapped: {tab.name}");
                    previousTab = tab.worldBound;
                }
                if (panel == null || panel.worldBound.height > root.worldBound.height * 0.90f)
                    throw new InvalidOperationException($"{name}: settings panel height {panel?.worldBound.height} exceeds 90% of {root.worldBound.height}");
                var scroll = panel.Q<ScrollView>();
                foreach (var field in scroll.contentContainer.Query<VisualElement>(className:"unity-base-field").ToList())
                    if (field.worldBound.width > 0) Inside(field.worldBound, scroll.contentViewport.worldBound, string.IsNullOrEmpty(field.name) ? field.GetType().Name : field.name, scrollsVertically: true);
                if (name == "settings-game" && (root.Q<Button>("lang:zh") == null || root.Q<Button>("lang:en") == null))
                    throw new InvalidOperationException($"{name}: missing language controls");
                if (name == "settings-graphics" && (root.Q<Button>("display:0") == null || root.Q<Button>("display:1") == null ||
                    root.Q<Button>("display:2") == null || root.Q<DropdownField>("resolution") == null))
                    throw new InvalidOperationException($"{name}: missing display mode or resolution controls");
                if (name == "settings-audio" && root.Query<SliderInt>().ToList().Count < 4)
                    throw new InvalidOperationException($"{name}: missing audio sliders");
            }
            if(name=="report" && root.Query<Label>().ToList().Any(l=>l.text.Contains("month-1/openbi/")))
                throw new InvalidOperationException("Monthly report exposed a ledger identifier");
            SaveAuditPng(name);
        }

        private void AdvanceAudit()
        {
            switch(game.ScreenId)
            {
                case "event": Click(game.Controls.Keys.FirstOrDefault(k=>k.StartsWith("option:"))??"close"); break;
                case "result": case "prelude": case "endingMovie": Click("advance"); break;
                case "main": Click("month"); break;
                case "ceo-wait": break;
                default: throw new InvalidOperationException("Unexpected audit screen: "+game.ScreenId);
            }
        }
        private IEnumerator AuditOrbit()
        {
            var office=auditCamera.GetComponent<Office>();
            office.AuditTrafficLoop();
            float bias=QualitySettings.lodBias;
            var failures=new System.Collections.Generic.List<string>();
            try
            {
                QualitySettings.lodBias=.3f;
                foreach(float z in new[]{.5f,2.2f})foreach(float a in new[]{-1.25f,0f,1.25f})
                {
                    office.OrbitZoom(a,z);
                    yield return null;
                    yield return null;
                    failures.AddRange(office.AuditView($"zoom={z} orbit={a}"));
                }
            }
            finally {QualitySettings.lodBias=bias;office.OrbitZoom(0,1);}
            if(failures.Count!=0)throw new InvalidOperationException(string.Join("\n",failures));
        }

        // Exercise the same slot-return path that failed on the 1080p Chinese audit.
        // Stable content must keep its viewport and wrapping width across later layout passes.
        private IEnumerator CheckSettledLayout(string page)
        {
            yield return null;
            yield return null;
            var scrolls=game.Root.Query<ScrollView>().ToList();
            var viewports=scrolls.Select(s=>s.contentViewport.worldBound).ToArray();
            var contents=scrolls.Select(s=>s.contentContainer.worldBound.size).ToArray();
            for(int frame=0;frame<3;frame++)
            {
                yield return null;
                for(int i=0;i<scrolls.Count;i++)
                {
                    var rect=scrolls[i].contentViewport.worldBound;
                    if((rect.position-viewports[i].position).sqrMagnitude>1 ||
                       (rect.size-viewports[i].size).sqrMagnitude>1 ||
                       (scrolls[i].contentContainer.worldBound.size-contents[i]).sqrMagnitude>1)
                        throw new InvalidOperationException($"{page}: scroll layout continued changing after settling");
                }
            }
        }

        private IEnumerator AuditScreens()
        {
            game.SetLanguage(auditEnglish);
            yield return null;
            AuditShot("title","title"); Click("menu"); Click("settings");
            yield return null;
            AuditShot("settings-game","settings");
            Click("settings-tab:graphics");
            yield return null;
            AuditShot("settings-graphics","settings");
            Click("settings-tab:audio");
            yield return null;
            AuditShot("settings-audio","settings");
            Click("back"); Click("new");
            Click("region:sz");
            for(int step=1;step<=5;step++)
            {
                // This selectable background supplies enough starting users for a term sheet.
                if(step==3) Click("bg:influencer");
                yield return null;
                AuditShot("wizard-"+step,"wizard");
                game.Wizard.Tutorial=false;
                Click("forward");
            }
            yield return null;
            AuditShot("event","event"); Click("slots"); Click("save:1");
            yield return null;
            AuditShot("slots","slots"); Click("back");
            var settled=CheckSettledLayout("slot return");
            while(settled.MoveNext()) yield return settled.Current;
            while(game.ScreenId!="main") { AdvanceAudit(); yield return null; }
            settled=CheckSettledLayout("first dashboard");
            while(settled.MoveNext()) yield return settled.Current;
            AuditShot("main","main");
            var sweep=AuditOrbit(); while(sweep.MoveNext())yield return sweep.Current;
            Click("focus:expand"); yield return null;
            Click("focus:expand"); yield return null;
            AuditShot("monthly-focus","main");
            foreach(var side in new[]{"board","diplomacy","chain","team","safe","perks","fin","log"})
            {
                Click(side=="fin"?"tab:ideo":"tab:rd");
                Click("side:"+side);
                yield return null;
                AuditShot("side-"+side,"main");
            }
            Click("side:diplomacy"); Click("diplomacy:open"); yield return null;
            AuditShot("diplomacy","local");
            Click("close"); yield return null;
            game.OpenDiplomacyLlmDemo("openbi"); yield return null;
            AuditShot("diplomacy-llm","local");
            Click("close"); yield return null;

            Click("tab:team"); yield return null;
            var candWho = game.Controls.Keys.FirstOrDefault(k => k.StartsWith("who:"));
            if (candWho != null) { Click(candWho); yield return null; }
            AuditShot("candidates","main");
            if (candWho != null) Click(candWho);

            // Start-of-tutorial fixture uses a detached snapshot so its unlocks stay local.
            var original=game.State;
            var tutorial=new GameState(original.Snapshot.DeepClone().AsObject(),game.Tables);
            tutorial.Snapshot["tut"]=new JsonObject {["on"]=true,["open"]=new JsonObject(),["queue"]=new JsonArray(),
                ["dirt0"]=tutorial.Snapshot["dirt"]!.AsArray().Count};
            tutorial.Snapshot.Remove("focus");
            game.State=tutorial; game.Draw(); yield return null;
            AuditShot("tutorial-focus","main");
            game.State=original; game.Draw();

            Click("tab:cap"); Click("act:raise"); yield return null;
            AuditShot("financing","event"); Click("close");
            Click("tab:rd"); Click("act:code"); yield return null;
            if(game.Root.Q(className:"change-notice")==null)throw new InvalidOperationException("Missing action feedback");
            AuditShot("action-feedback","main");
            Click("side:board"); Click("ceo:openbi"); Click("talk:openbi");
            for(int i=0;i<3;i++)
            {
                game.Root.Q<TextField>("ceo-input").value=game.UiCopy(i==0?"auditAsk":i==1?"auditChat":"auditLater");
                Click("send:openbi");
                do { yield return null; } while(!game.CeoReady("openbi"));
                if(i==0) Click("accept:0");
            }
            AuditShot("negotiation","local"); Click("back"); Click("month");
            do { yield return null; if(game.ScreenId!="main") AdvanceAudit(); } while(game.ScreenId!="main");
            Click("side:log"); Click("ceo-report"); yield return null;
            AuditShot("report","local"); Click("back");
            while(game.ScreenId!="end") { AdvanceAudit(); yield return null; }
            AuditShot("ending","end");

            // Exercise the panel's actual focus ring and Button submit path after capture.
            Click("title"); yield return null;
            game.Root.Q<Button>("new").Focus();
            foreach(var direction in new[]{NavigationMoveEvent.Direction.Down,NavigationMoveEvent.Direction.Next})
            {
                var before=game.Root.focusController.focusedElement as Button;
                if(before==null) throw new InvalidOperationException("Navigation lost button focus");
                using(var move=NavigationMoveEvent.GetPooled(direction))
                { move.target=before; before.SendEvent(move); }
                yield return null;
                if(!(game.Root.focusController.focusedElement is Button after) || before==after)
                    throw new InvalidOperationException("Focus did not move: "+direction);
            }
            var menu=game.Root.Q<Button>("menu"); menu.Focus();
            using(var submit=NavigationSubmitEvent.GetPooled())
            { submit.target=menu; menu.SendEvent(submit); }
            yield return null;
            if(game.ScreenId!="menu") throw new InvalidOperationException("Navigation submit did not open menu");
            using(var cancel=NavigationCancelEvent.GetPooled())
            { cancel.target=game.Root; game.Root.SendEvent(cancel); }
            yield return null;
            if(game.ScreenId!="title") throw new InvalidOperationException("Navigation cancel did not return to title");
        }
    }
}
