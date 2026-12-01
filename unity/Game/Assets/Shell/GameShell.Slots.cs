using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        string slotReturn = "", slotMessage = "";
        Action? slotConfirmation;
        string confirmText = "", exchangePath = "";
        readonly List<Texture2D> slotImages = new List<Texture2D>();

        // Render the office camera alone so paused dialogs never obscure the company.
        string? CaptureSlotThumbnail()
        {
            if (!office || !office!.SceneCamera) return null;
            var camera = office.SceneCamera;
            var previous = camera.targetTexture;
            var rect = camera.rect;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(160, 90, 24);
            var texture = new Texture2D(160, 90, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target; camera.rect = new Rect(0,0,1,1);
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,160,90),0,0);
                texture.Apply();
                return Convert.ToBase64String(texture.EncodeToJPG(65));
            }
            finally
            {
                camera.targetTexture = previous; camera.rect = rect; RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target); Destroy(texture);
            }
        }
        void ClearSlotImages()
        {
            foreach (var texture in slotImages) Destroy(texture);
            slotImages.Clear();
        }
        internal void OpenSlots()
        {
            slotReturn = ScreenId;
            if (slotReturn == "endingMovie") office!.StopEnding();
            slotConfirmation = null; slotMessage = ""; Page("slots");
        }
        void CloseSlots()
        {
            if (slotConfirmation != null) { slotConfirmation = null; Draw(); }
            else if (slotReturn == "endingMovie") StartMovie();
            else Page(slotReturn);
        }
        string SlotLabel(int id) => id == 0 ? Text("slots.auto") : Text("slots.manual",("号",id));
        void SlotAction(Action action)
        {
            slotConfirmation = null;
            try { action(); }
            catch (Exception) { slotMessage = Text("slots.io"); }
            if (ScreenId == "slots") Draw();
        }
        void ConfirmSlot(int id, string message, Action action)
        {
            confirmText = Text(message,("槽",SlotLabel(id))); slotConfirmation = action; Draw();
        }
        void DrawSlots(VisualElement panel)
        {
            if (slotConfirmation is Action confirm)
            {
                panel.AddToClassList("pdx-panel");
                panel.AddToClassList("pdx-compact");
                DrawPdxLocal(panel, "sys", Text("slots.title"), confirmText, new[] {
                    ("confirm", Text("slots.ok"), (string?)null, (Action)(() => SlotAction(confirm)), true),
                    ("back", Text("ui.back"), (string?)null, (Action)CloseSlots, true),
                }, true, "back", CloseSlots);
                return;
            }
            var header = Box(panel, "settings-header");
            Label(header, Text("slots.title"), "heading");
            if (slotMessage != "") Label(panel, slotMessage, "slot-status");
            if (Store.AutoPaused) Label(panel, Text("slots.protected"), "slot-status bad");
            var path = new TextField(Text("slots.path")) { value = exchangePath };
            path.AddToClassList("slot-path-field");
            path.RegisterValueChangedCallback(change => exchangePath = change.newValue.Trim());
            panel.Add(path);
            var list = Scroll(panel);
            list.AddToClassList("slot-list");
            for (int index = 0; index <= Store.ManualSlots; index++) DrawSlot(list, index);
            var footer = Box(panel, "modal-footer");
            Button(footer, "back", Text("ui.back"), CloseSlots).AddToClassList("modal-back-btn");
        }
        void DrawSlot(VisualElement list, int id)
        {
            var slot = Store.Inspect(id);
            var card = Box(list, "slot-entry-card");
            Label(card, SlotLabel(id), "slot-title");
            var header = Box(card, "slot-header");
            var thumbnail = Box(header, "slot-photo");
            var info = Box(header, "slot-info");
            bool valid = slot.State != null;
            if (slot.State is GameState save)
            {
                try
                {
                    if (slot.Info["savedAt"] == null) Label(info, Text("slots.legacy"), "slot-meta");
                    var view = Language.View(save);
                    Label(info, Language.CompanyName(save), "slot-co");
                    Label(info, view.MonthHeading(), "slot-meta");
                    Label(info, Text("slots.details", ("现金", view.Currency(Number(save.Snapshot["cash"]!))),
                        ("估值", view.Currency(view.Valuation())), ("档", save.Company.Office)), "slot-meta");
                    Label(info, DateTimeOffset.TryParse(slot.Info["savedAt"]?.ToString(), out var date)
                        ? date.LocalDateTime.ToString("g", CultureInfo.GetCultureInfo(Language.English ? "en-US" : "zh-CN")) : Text("slots.unknown"), "slot-meta");
                    if (slot.Info["thumbnail"]?.ToString() is string jpeg && jpeg.Length <= 65536)
                    {
                        var bytes = Convert.FromBase64String(jpeg);
                        if (bytes.Length > 3 && bytes[0] == 255 && bytes[1] == 216)
                        {
                            var texture = new Texture2D(2, 2); slotImages.Add(texture);
                            if (texture.LoadImage(bytes)) thumbnail.Add(new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, style = { width = 96, height = 54 } });
                        }
                    }
                    else
                    {
                        var co = save.Snapshot["co"]!;
                        string mark = co["logo"]?.ToString() ?? BrandData[save.Company.Region]![0]!["id"]!.ToString();
                        Picture(thumbnail, "logo-" + mark + "-" + (co["brand"]?.ToString() ?? "#ff6b4a").TrimStart('#'), 48, 48);
                    }
                }
                catch (Exception) { valid = false; Label(info, Text("slots.corrupt"), "slot-meta"); }
            }
            else
            {
                Label(info, Text("slots." + slot.Status), "slot-meta");
                Picture(thumbnail, "icon-safe", 24, 24);
            }
            var row = Box(card, "row");
            if (valid) Button(row, "load:" + id, Text("slots.load"), () => LoadSlot(slot)).AddToClassList("btn-sm");
            if (id > 0 && State != null && (valid || slot.Status == "empty"))
            {
                void Save()
                {
                    JsonObject? checkpoint = null;
                    if ((slotReturn == "event" || slotReturn == "result") && turn?.Original.dialog != null)
                    {
                        checkpoint = turn.Checkpoint(ActionId);
                        checkpoint["phase"] = slotReturn;
                    }
                    Store.WriteSlot(id, State, slot, checkpoint, slotReturn == "result" && checkpoint == null ? Result : null); slotMessage = Text("slots.saved");
                }
                Button(row, "save:" + id, Text("slots.save"), () => { if (valid) ConfirmSlot(id, "slots.overwrite", Save); else SlotAction(Save); }).AddToClassList("btn-sm");
            }
            if (valid) Button(row, "export:" + id, Text("slots.export"), () => SlotAction(() => {
                using var stream = new FileStream(exchangePath, FileMode.CreateNew, FileAccess.Write);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                writer.Write(slot.Raw);
                slotMessage = Text("slots.saved");
            })).AddToClassList("btn-sm");
            if (id > 0 && (valid || slot.Status == "empty"))
                Button(row, "import:" + id, Text("slots.import"), () => SlotAction(() => {
                    var imported = Store.Decode(File.ReadAllText(exchangePath));
                    if (imported.State == null) { slotMessage = Text("slots." + imported.Status); return; }
                    void Import() { Store.ImportSlot(id, imported, slot); slotMessage = Text("slots.saved"); }
                    if (valid) ConfirmSlot(id, "slots.overwrite", Import); else Import();
                })).AddToClassList("btn-sm");
            if (slot.Raw != null)
                Button(row, "delete:" + id, Text("slots.delete"), () => ConfirmSlot(id, "slots.remove", () => Store.DeleteSlot(id, slot))).AddToClassList("btn-sm");
        }
        void LoadSlot(SaveSlot slot)
        {
            try
            {
                var saved = slot.State!;
                if (slot.Info["savedAt"]==null && saved.Snapshot["endingJournal"]==null) saved.BeginEndingJournal();
                if (slot.Info["notice"] is JsonObject notice)
                {
                    PrepareResume(saved); EnsureCeoTurn();
                    Dialog = null; turn = null; Result = notice; Page("result"); return;
                }
                if (slot.Info["resume"] is not JsonNode resume) { Resume(saved); return; }
                var restored = TurnView.Restore(saved, Tables, resume, out var liveState);
                PrepareResume(liveState); EnsureCeoTurn();
                turn = restored; Dialog = turn.Original.dialog;
                ActionId = resume["action"]!.ToString(); Result = turn.Original.result!;
                Page(resume["phase"]?.ToString()=="result" ? "result" : "event");
            }
            catch (Exception) { slotMessage = Text("slots.corrupt"); Page("slots"); }
        }
    }
}
