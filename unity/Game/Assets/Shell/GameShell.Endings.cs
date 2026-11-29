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
            Label(panel, card["title"]!.ToString(), "heading");
            Label(panel, card["intro"]!.ToString());
            if (card["choice"]!.ToString().Length > 0) Label(panel, card["choice"]!.ToString());
            foreach (var line in card["history"]!.AsArray()) Label(panel, line!.ToString());
            Button(panel, "advance", Text("ui.dlg.continue"), StartMovie);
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
