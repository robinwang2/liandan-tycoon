using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;

namespace Liandan.Verification
{
    public static class SaveSlotChecks
    {
        static void Same(GameState a, GameState b, string where)
        {
            if (!JsonNode.DeepEquals(JsonNode.Parse(a.ToSnapshotJson()),JsonNode.Parse(b.ToSnapshotJson())))
                throw new InvalidDataException(where);
        }
        public static int Run(Tables tables, GameStore input, GameStore output, string directory)
        {
            var actions = tables.GetActionRows().Select(a => a!["id"]!.ToString()).ToHashSet();
            foreach (var sample in JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"slots.json")))!.AsArray())
            {
                int id = (int)sample!["slot"]!, start = (int)sample["month"]!, months = (int)sample["steps"]!;
                var parts = sample["key"]!.ToString().Split('/','#');
                var spec = new MatchSpec(parts[0],parts[1],parts[2],parts[3],int.Parse(parts[4]));
                Bot NewBot() => new Bot(tables,actions,spec,(_,__)=>{});
                var direct = NewBot(); var resumed = NewBot();
                direct.Drain(); resumed.Drain();
                for (int month=1; month<=start+months; month++)
                {
                    if (month==start)
                    {
                        var incoming = input.Inspect(id);
                        if (incoming.Info.Str("source")!="trial") throw new InvalidDataException("trial source");
                        resumed.State = incoming.State!;
                    }
                    Same(direct.State,resumed.State,spec.Key+" month "+month);
                    if (month>=start)
                    {
                        output.WriteSlot(id,resumed.State,output.Inspect(id));
                        resumed.State = output.Inspect(id).State!;
                        Same(direct.State,resumed.State,"disk "+spec.Key+" month "+month);
                    }
                    if (month<start+months) { direct.PlayMonth(); resumed.PlayMonth(); }
                }
            }
            var eventSlot = input.Inspect(4);
            output.ImportSlot(4,eventSlot,output.Inspect(4));
            if (output.Inspect(4).Raw != eventSlot.Raw) throw new InvalidDataException("import changed bytes");
            var turn = TurnView.Restore(eventSlot.State!,tables,eventSlot.Info["resume"]!,out var eventState);
            Same(eventSlot.State!,eventState,"pending event");
            output.WriteSlot(4,eventState,output.Inspect(4),turn.Checkpoint(""));
            turn.Choose(eventState,0);
            output.WriteSlot(5,eventState,output.Inspect(5));
            foreach (var pair in new[]{(6,"corrupt"),(7,"old"),(8,"future")})
            {
                var bad = input.Inspect(pair.Item1);
                if (bad.Status!=pair.Item2) throw new InvalidDataException("classification "+bad.Status);
                try { input.WriteSlot(pair.Item1,eventState,bad); throw new InvalidOperationException("replaced damaged save"); }
                catch(IOException) { }
                if (input.Inspect(pair.Item1).Raw!=bad.Raw) throw new InvalidDataException("original file changed");
                input.DeleteSlot(pair.Item1,bad);
                if (input.Inspect(pair.Item1).Status!="empty") throw new InvalidDataException("delete");
            }
            Console.WriteLine("C# seeded uninterrupted vs repeated disk restores, pending choice, protected versions and deletion passed.");
            return 0;
        }
    }
}
