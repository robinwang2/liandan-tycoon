using System;
using System.Collections;
using System.Text.Json.Nodes;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        string EndId => State.Snapshot["over"]!["id"]!.ToString();
        JsonNode EndingSpec => DisplayTables.Definition("ENDINGS")[EndId]!;
        void DrawEndingPrelude(VisualElement panel)
        {
            var card = View.EndingCard();
            panel.AddToClassList("endc-prelude");
            var scroll = Scroll(panel);
            scroll.AddToClassList("endc-scroll");
            var body = Box(scroll, "endc-body");
            double month = Math.Min(Number(State.Snapshot["t"]!), Tables.Parameter("MONTHS"));
            Label(body, Language.CompanyName(State) + " · " + View.DateText(month), "endc-sub");
            var heading = Label(body, card["title"]!.ToString(), "heading");
            heading.AddToClassList("endc-title");
            var introBox = Box(body, "etext");
            Label(introBox, card["intro"]!.ToString(), "etext-copy");
            if (card["choice"]!.ToString().Length > 0) Label(body, card["choice"]!.ToString(), "endc-choice");
            var history = Box(body, "endc-history");
            foreach (var line in card["history"]!.AsArray()) Label(history, "• " + line!.ToString(), "endc-history-item");
            var actions = Box(panel, "endc-actions");
            var langBtn = Button(actions, "language", Language.English ? "中" : "EN", () => SetLanguage(!Language.English));
            langBtn.AddToClassList("wizard-lang-btn");
            var cont = Button(actions, "advance", Text("ui.dlg.continue"), StartMovie);
            cont.AddToClassList("endc-primary");
        }
        void StartMovie()
        {
            ScreenId = "endingMovie";
            Draw();
            string co = Language.CompanyName(State);
            string? acquirer = State.Snapshot["endingJournal"]?["acquirer"]?.ToString()
                ?? State.Snapshot["over"]?["acquirer"]?.ToString();
            office!.BeginEnding(EndId, (float)Number(EndingSpec["seconds"]!), co, acquirer);
            StartCoroutine(WaitForMovie());
        }
        IEnumerator WaitForMovie()
        {
            while (ScreenId == "endingMovie" && !office!.EndingFinished) yield return null;
            if (ScreenId == "endingMovie") FinishMovie();
        }
        void DrawMovieControl()
        {
            var skip = Button(Root, "advance", EndingSpec["skipLabel"]!.ToString(), FinishMovie);
            skip.style.position = Position.Absolute; skip.style.right = 24; skip.style.bottom = 24;
        }
        void FinishMovie()
        {
            office!.StopEnding();
            Store.FinishEnding(State);
            ScreenId = State.EndingPhase; Draw();
        }
    }
}
