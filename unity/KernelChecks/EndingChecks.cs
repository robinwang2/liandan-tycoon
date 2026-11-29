using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;

namespace Liandan.Verification
{
    public static class EndingChecks
    {
        // Each fixture is a real JS bot ending, interrupted after the run receipt
        // reached disk. Resume with the production store and compare both views.
        public static int Run(string directory,string englishFile,TextWriter output)
        {
            var language=new ShellLanguage("src/data/tables",englishFile);
            int count=0;
            foreach(var path in Directory.GetDirectories(directory))
            {
                var expected=JsonNode.Parse(File.ReadAllText(Path.Combine(path,"expected.json")))!;
                var store=new GameStore(path,language.Source);
                var state=store.LoadGame()??throw new InvalidDataException("Missing ending save");
                var meta=store.LoadMeta();
                store.SettleOnce(state,meta);
                void Check(JsonNode actual,JsonNode want,string what)
                {
                    if(!JsonNode.DeepEquals(actual,want))throw new InvalidDataException(Path.GetFileName(path)+" "+what+"\n"+actual+"\n"+want);
                }
                var spec=expected["setup"]!;
                var bot=new Bot(language.Source,language.Source.GetActionRows().Select(r=>r!["id"]!.ToString()).ToHashSet(),
                    new MatchSpec(spec["region"]!.ToString(),spec["route"]!.ToString(),spec["track"]!.ToString(),spec["style"]!.ToString(),(int)spec["seed"]!),
                    (_,__)=>{},spec["mode"]?.ToString());
                bot.State.BeginEndingJournal(); bot.Drain();
                for(int month=0;bot.State.Snapshot["over"]==null && month<80;month++)bot.PlayMonth();
                Check(bot.State.Snapshot["endingJournal"]!,state.Snapshot["endingJournal"]!,"live C# journal");
                if(bot.State.EndingPhase!="prelude")throw new InvalidDataException("Missing event card");
                // Fail the actual second file replacement; the player's run file
                // must already contain the receipt and remain independently recoverable.
                string interrupted=Path.Combine(path,"interrupted");
                var failing=new GameStore(interrupted,language.Source);
                string walletPath=Path.Combine(interrupted,GameStore.MetaKey+".json");
                Directory.CreateDirectory(walletPath);
                bot.State.Snapshot["runId"]=state.Snapshot["runId"]!.ToString();
                bool failed=false;
                try { failing.SettleOnce(bot.State,failing.LoadMeta()); }
                catch(IOException) { failed=true; }
                catch(UnauthorizedAccessException) { failed=true; }
                if(!failed || failing.LoadGame()?.Snapshot["settled"]==null)throw new InvalidDataException("Missing durable receipt after failed credit");
                Directory.Delete(walletPath);
                failing.SettleOnce(failing.LoadGame()!,failing.LoadMeta());
                Check(failing.LoadMeta(),expected["meta"]!,"native interrupted credit");
                foreach(bool en in new[]{false,true})
                {
                    language.English=en;
                    Check(language.View(state).EndingCard(),expected[en?"en":"zh"]!,"ending card");
                }
                Check(meta,expected["meta"]!,"recovery");
                // Leaving the card/movie re-enters the prelude. Both skip and the
                // final frame save the same completion flag and reopen the summary.
                foreach(bool completed in new[]{false,true,true})
                {
                    if(completed)store.FinishEnding(state);
                    state=store.LoadGame()!;meta=store.LoadMeta();
                    var summary=store.SettleOnce(state,meta);
                    Check(summary,expected["summary"]!,"summary");
                    Check(store.LoadMeta(),expected["meta"]!,"replayed credit");
                    if(state.EndingPhase != (completed?"end":"prelude"))throw new InvalidDataException("Lost presentation phase");
                }
                count++;
            }
            if(count!=15)throw new InvalidDataException("Expected fifteen ending fixtures, got "+count);
            output.WriteLine("15 real ending saves (all 13 endings, batch 1 + batch 2 + batch 3): bilingual cards, interrupted credit, resume, completion and replay agree.");
            return 0;
        }
    }
}
