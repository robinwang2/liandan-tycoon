using System.Text.Json.Nodes;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        private bool FocusVisible => (bool?)State.Snapshot["tut"]?["on"] == true || Pref("monthlyFocus",1) != 0;

        private JsonArray VisibleAdvice()
        {
            var result = new JsonArray();
            if (FocusVisible && View.MonthlyFocus() is JsonObject card) result.Add(card);
            return result;
        }

        private void DismissFocusTip()
        {
            State.DismissTutorial();
            if ((bool?)State.Snapshot["tut"]?["on"] == false && Pref("focusAsked",0) == 0)
                State.Snapshot["tut"]!["focusPrompt"] = true;
            Store.SaveGame(State);
            Draw();
        }

        private void DrawFocusPrompt(VisualElement panel)
        {
            Label(panel, Text("focus.setting"), "heading");
            Label(panel, Text("focus.ask"));
            void Answer(int enabled)
            {
                SetPref("monthlyFocus", enabled);
                SetPref("focusAsked", 1);
                State.Snapshot["tut"]!.AsObject().Remove("focusPrompt");
                Store.SaveGame(State);
                Page("main");
            }
            Button(panel,"focus:keep",Text("focus.keep"),()=>Answer(1));
            Button(panel,"focus:off",Text("focus.off"),()=>Answer(0));
        }

        private bool briefingExpanded;

        private void DrawBriefing(VisualElement parent)
        {
            if(!FocusVisible && State.TutorialTip==null && theme=="default") return;
            var card=Box(parent,"tutorial");
            var h=Advice.Count>0?Advice[0]:null;
            if(FocusVisible)
            {
                var head=Box(card,"briefing-head");
                var toggle=Button(head,"focus:expand",(briefingExpanded?"▾  ":"▸  ")+Text("focus.heading")
                    +(h==null?"":"  ·  "+h["title"]),()=>{briefingExpanded=!briefingExpanded;Draw();});
                toggle.AddToClassList("briefing-toggle");
                if(h!=null) FocusActions(head,h);
            }
            if(!briefingExpanded && State.TutorialTip==null && theme=="default") return;
            card.EnableInClassList("briefing-open",briefingExpanded || State.TutorialTip!=null);
            card.EnableInClassList("briefing-with-tip",State.TutorialTip!=null);
            var details=Scroll(card);
            details.AddToClassList("briefing-details");
            if(briefingExpanded && FocusVisible)
                Label(details,h?["text"]?.ToString()??Text((bool?)State.Snapshot["tut"]?["on"]==true?"focus.mentorEmpty":"focus.empty"));
            DrawTutorial(details);
            if (State.TutorialTip != null) Button(card,"tip",Text("ui.tutor.ok"),DismissFocusTip);
        }

        private void FocusActions(VisualElement buttons,JsonNode h)
        {
            string id = h["id"]!.ToString();
            Button(buttons,"hint:"+id,Text("focus.go"),()=>LocateFocus(h));
            Button(buttons,"mute:"+id,Text("focus.ignore"),()=>{
                State.FinishFocus(id);
                Store.SaveGame(State);
                Draw();
            });
        }

        private void LocateFocus(JsonNode card)
        {
            string target = card["target"]!.ToString();
            Tab = card["go"]?["ltab"]?.ToString() ?? Tab;
            Side = card["go"]?["rtab"]?.ToString() ?? Side;
            Draw();
            if (target.StartsWith("hire:")) Controls["recruit"]();
            if (target.StartsWith("gpu:")) Controls["gpu"]();
            if (target.StartsWith("pol:")) {
                var pieces = target.Split(':');
                Controls["policy:" + pieces[1]]();
                target = "pol:" + pieces[2];
            }
            var button = Root.Q<Button>(target);
            if (button == null) return;
            button.Focus();
            button.schedule.Execute(()=>button.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(button));
            button.AddToClassList("highlight");
            for (int i = 1; i <= 5; i++) {
                bool on = i % 2 == 0;
                button.schedule.Execute(()=>button.EnableInClassList("highlight",on)).StartingIn(i * 240);
            }
        }

        private void RecordSpentFocus(double before, string target)
        {
            if (Number(State.Snapshot["ap"]!) < before) State.FinishFocus(target);
        }
    }
}
