using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json.Nodes;

namespace Liandan.Kernel
{
    // Replay presentation on the pre-command snapshot. Only Original owns live callbacks.
    public sealed class TurnView
    {
        public delegate (GameState.Dialog? dialog, JsonObject? result) Command(GameState state);
        private readonly GameState before;
        private readonly Command command;
        private readonly List<int> choices = new List<int>();
        public (GameState.Dialog? dialog, JsonObject? result) Original { get; private set; }
        private (GameState.Dialog? dialog, JsonObject? result)? translated;
        public TurnView(GameState state, Tables source, Command command)
        {
            before = new GameState(state.Snapshot.DeepClone().AsObject(), source);
            this.command = command;
            Original = command(state);
        }
        public JsonObject Checkpoint(string action) => new JsonObject
        {
            ["before"] = JsonNode.Parse(before.ToSnapshotJson()),
            ["action"] = action,
            ["choices"] = new JsonArray(choices.Select(i => (JsonNode)i).ToArray())
        };
        public static TurnView Restore(GameState saved, Tables tables, JsonNode checkpoint, out GameState state)
        {
            var action = checkpoint["action"]!.GetValue<string>();
            state = new GameState(checkpoint["before"]!.DeepClone().AsObject(), tables) { SaveSource = saved.SaveSource };
            var view = new TurnView(state, tables, s =>
            {
                if (action == "") return (s.NextDialog(), null);
                var result = s.Perform(action, out var d);
                return (d, result);
            });
            foreach (var choice in checkpoint["choices"]!.AsArray()) view.Choose(state, (int)choice!);
            if (view.Original.dialog == null || state.Snapshot.N("rs") != saved.Snapshot.N("rs"))
                throw new InvalidDataException("Invalid dialog checkpoint");
            foreach (var key in state.Snapshot.Select(p => p.Key).Except(saved.Snapshot.Select(p => p.Key)).ToArray())
                state.Snapshot.Remove(key);
            foreach (var p in saved.Snapshot)
                if (!state.Snapshot.ContainsKey(p.Key) || !JsonNode.DeepEquals(state.Snapshot[p.Key], p.Value)) state.Snapshot[p.Key] = p.Value?.DeepClone();
            return view;
        }
        public void Choose(GameState state, int index)
        {
            var current = Original.dialog!;
            var result = state.Choose(current, index);
            Original = (current.Next ?? current, result);
            choices.Add(index);
            translated = null;
        }
        public (GameState.Dialog? dialog, JsonObject? result) Read(ShellLanguage language)
        {
            if (!language.English) return Original;
            if (translated.HasValue) return translated.Value;
            var copy = language.View(before);
            var view = command(copy);
            foreach (int index in choices)
            {
                var current = view.dialog!;
                var result = copy.Choose(current, index);
                view = (current.Next ?? current, result);
            }
            translated = view;
            return view;
        }
    }
}
