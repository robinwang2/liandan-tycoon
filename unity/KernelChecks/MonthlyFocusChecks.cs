using System.IO;
using System.Text.Json.Nodes;
using Liandan.Kernel;

namespace Liandan.Verification
{
    public static class MonthlyFocusChecks
    {
        public static int Run(Tables tables, string file, TextWriter log)
        {
            int samples = 0, cards = 0;
            foreach (string line in File.ReadLines(file)) {
                var sample = JsonNode.Parse(line)!;
                var state = new GameState(sample["state"]!.AsObject(), tables);
                foreach (var step in sample["sequence"]!.AsArray()) {
                    string before = state.ToSnapshotJson();
                    var focus = state.MonthlyFocus();
                    if (!JsonNode.DeepEquals(focus, step!["card"]) || before != state.ToSnapshotJson())
                        throw new InvalidDataException($"Focus sample {samples}, expected {step["card"]}, got {focus}");
                    if (focus != null) { state.FinishFocus(step["mark"]!.ToString()); cards++; }
                }
                samples++;
            }
            log.WriteLine($"Monthly focus: {samples} states, {cards} ranked cards and all empty states match JS.");
            return 0;
        }
    }
}
