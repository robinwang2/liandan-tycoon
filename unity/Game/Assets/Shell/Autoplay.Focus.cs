using System;
using System.Collections;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        // Runs on an isolated save and autoplay preferences before the normal theme screenshots.
        private IEnumerator FocusFixtures()
        {
            var original = game.State;
            var copy = new GameState(original.Snapshot.DeepClone().AsObject(),game.Tables);
            var s = copy.Snapshot;
            s["t"] = 1; s["ap"] = 1; s["quality"] = 10; s["cash"] = 100000;
            s["tut"] = new JsonObject { ["on"]=true, ["open"]=new JsonObject(), ["queue"]=new JsonArray(), ["dirt0"]=s["dirt"]!.AsArray().Count };
            s.Remove("focus");
            game.State = copy;
            game.Draw();
            yield return null;
            Shot("focus-tutorial");
            string before = copy.ToSnapshotJson();
            Click("hint:code");
            if (before != copy.ToSnapshotJson() || !game.Root.Q<Button>("act:code").ClassListContains("highlight"))
                throw new InvalidOperationException("Focus navigation changed the save or missed the action");
            yield return null;
            Shot("focus-target");
            Click("mute:code");
            if (game.Advice.Count != 0) throw new InvalidOperationException("Dismissed focus is still visible");
            yield return null;
            Shot("focus-empty");

            s["tut"]!["open"]!["done"] = 1;
            s["tut"]!["queue"] = new JsonArray("done");
            game.Draw();
            Click("tip");
            yield return null;
            Shot("focus-reminder-prompt");
            Click("focus:off");
            Click("menu");
            Click("settings");
            var toggle = game.Root.Query<Toggle>().ToList().Single(t => t.label == game.Text("focus.setting"));
            if (toggle.value) throw new InvalidOperationException("Reminders should be off");
            toggle.value = true;
            Click("back");
            game.State = original;
            game.ScreenId = "main";
            game.Draw();
            yield return null;
        }
    }
}
