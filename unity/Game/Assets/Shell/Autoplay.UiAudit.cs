using System;
using System.Collections;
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
            var panel=root.Q(className:"panel");
            foreach(var button in root.Query<Button>().ToList())
            {
                if(button.GetFirstAncestorOfType<ScrollView>()!=null || button.worldBound.width<=0) continue;
                var bounds=panel!=null && panel.Contains(button)?panel.worldBound:root.worldBound;
                var rect=button.worldBound;
                if(rect.xMin<bounds.xMin-1 || rect.yMin<bounds.yMin-1 || rect.xMax>bounds.xMax+1 || rect.yMax>bounds.yMax+1)
                    throw new InvalidOperationException($"{name}: clipped control {button.name} {rect} in {bounds}");
            }
            foreach(var text in root.Query<TextElement>().ToList())
                if(text.worldBound.width>0 && text.worldBound.height>0 && !string.IsNullOrWhiteSpace(text.text) && text.resolvedStyle.fontSize<13)
                    throw new InvalidOperationException($"{name}: font below 13 for {text.text}");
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
            if(name=="report" && root.Query<Label>().ToList().Any(l=>l.text.Contains("month-1/openbi/")))
                throw new InvalidOperationException("Monthly report exposed a ledger identifier");
            Shot(name);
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
        private IEnumerator AuditScreens()
        {
            game.SetLanguage(auditEnglish);
            yield return null;
            AuditShot("title","title"); Click("menu"); Click("settings");
            yield return null;
            AuditShot("settings","settings"); Click("back"); Click("new");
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
            while(game.ScreenId!="main") { AdvanceAudit(); yield return null; }
            AuditShot("main","main");
            Click("focus:expand"); yield return null;
            AuditShot("monthly-focus","main"); Click("focus:expand");
            foreach(var side in new[]{"board","chain","team","safe","perks","fin","log"})
            {
                Click(side=="fin"?"tab:ideo":"tab:rd");
                Click("side:"+side);
                yield return null;
                AuditShot("side-"+side,"main");
            }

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
            AuditShot("result","result"); Click("advance");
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
