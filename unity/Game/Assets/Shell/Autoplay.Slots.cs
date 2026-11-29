using System;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEngine;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        int slotStep;
        JsonNode? savedEvent, afterChoice;
        string chosen = "";
        void CompareSlot(JsonNode expected)
        {
            if (!JsonNode.DeepEquals(JsonNode.Parse(game.State.ToSnapshotJson()), expected))
                throw new InvalidOperationException("Slot restore changed state or PRNG");
        }
        bool TickSlots()
        {
            if (game.ScreenId=="title") { Click("new"); return false; }
            if (game.ScreenId=="wizard") { game.Wizard.Tutorial=false; Click("forward"); return false; }
            switch (slotStep++)
            {
                case 0:
                    if (game.ScreenId!="event") throw new InvalidOperationException("Expected first event");
                    savedEvent=JsonNode.Parse(game.State.ToSnapshotJson());
                    chosen=game.Controls.Keys.First(k=>k.StartsWith("option:"));
                    Click("slots"); Click("save:1"); break;
                case 1:
                    if ((game.Store.Inspect(1).Info["thumbnail"]?.ToString().Length ?? 0) < 100)
                        throw new InvalidOperationException("Missing office thumbnail");
                    Shot("save-slots-zh"); game.SetLanguage(true); break;
                case 2: Shot("save-slots-en"); Click("save:1"); break;
                case 3: Shot("save-overwrite"); Click("confirm"); Click("delete:1"); break;
                case 4: Shot("save-delete"); Click("back"); game.SetLanguage(false); Click("back"); Click(chosen);
                    afterChoice=JsonNode.Parse(game.State.ToSnapshotJson());
                    if(game.ScreenId=="main") Click("menu");
                    Click("slots"); Click("load:1"); break;
                case 5:
                    CompareSlot(savedEvent!);
                    if (game.ScreenId!="event") throw new InvalidOperationException("Event not restored");
                    Shot("save-restored-event"); Click(chosen); CompareSlot(afterChoice!);
                    Debug.Log("Liandan slot round trip OK: pending event, RNG, next choice.");
                    return true;
            }
            return false;
        }
    }
}
