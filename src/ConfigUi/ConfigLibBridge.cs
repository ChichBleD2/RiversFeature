using System;
using System.Linq;
using System.Threading;
using Vintagestory.API.Client;
#if CONFIGLIB
using ConfigLib;
using ImGuiNET;
#endif

namespace RiverFeatures
{
    /// <summary>
    /// The River Features page in ConfigLib's settings window, drawn with ImGui through ConfigLib's
    /// RegisterCustomConfig(domain, Func&lt;string, ControlButtons, ControlButtons&gt;) (read from configlib 1.13.2): ConfigLib
    /// calls the delegate every frame while the page is open, passes the menu buttons pressed (Save, Restore, Defaults), and the
    /// returned value says which of those buttons to show. The files keep their format: everything is read and written by the
    /// mod's own code (SettingsDraft, ConfigUiHost), never by ConfigLib, so no YAML file is created and the JSON keys, unknown
    /// keys and ConfigVersion are kept. Compiled only when the build found configlib.dll and ImGui.NET.dll (CONFIGLIB).
    /// </summary>
    public static class ConfigLibBridge
    {
#if CONFIGLIB
        static ICoreClientAPI capi;
        static SettingsDraft draft;
        static string status, loadError;
        static SaveResult pending;
        static bool saving;

        public static bool Register(ICoreClientAPI api)
        {
            capi = api;
            var system = api.ModLoader.GetModSystem<ConfigLibModSystem>();
            if (system == null) return false;
            system.RegisterCustomConfig("riverfeatures", (Func<string, ControlButtons, ControlButtons>)Draw);
            // Re-read the files every time the window opens, so hand edits and /riverfeatures changes made meanwhile show up.
            system.ConfigWindowOpened += () => { draft = null; status = null; };
            return true;
        }

        static ControlButtons Draw(string id, ControlButtons pressed)
        {
            var none = new ControlButtons(false);
            try
            {
                if (!capi.IsSinglePlayer || !ConfigUiHost.ServerHere)
                {
                    Wrapped("River Features settings belong to the server and are edited where the server runs: in single player, "
                        + "or on the server with /riverfeatures show | set | reload (riverfeatures-lakes.json) and by editing "
                        + "ModConfig/riverfeatures-rivers.json there (read when the world loads).");
                    return none;
                }

                var done = Interlocked.Exchange(ref pending, null);
                if (done != null)
                {
                    saving = false;
                    status = done.Message;
                    if (draft != null && (done.Rivers != null || done.Lakes != null)) draft.MarkSaved(done.Rivers, done.Lakes, sentSnapshot);
                }
                if (draft == null)
                {
                    draft = ConfigUiHost.LoadDraft(out loadError);
                    if (draft == null) { Wrapped("Could not read the River Features settings: " + loadError); return none; }
                }

                if (pressed.Save && !saving) StartSave();
                if (pressed.Restore) { draft = ConfigUiHost.LoadDraft(out loadError); status = "Settings read again from the files."; if (draft == null) return none; }
                if (pressed.Defaults) { draft.ToDefaults(); status = "Every setting is set to its default. Press Save to keep that."; }

                Header();
                foreach (var file in new[] { SettingsFile.Rivers, SettingsFile.Lakes })
                {
                    string title = file == SettingsFile.Rivers
                        ? "River network (riverfeatures-rivers.json), used after the world is loaded again"
                        : "Terrain pass (riverfeatures-lakes.json), used for new chunks right after Save";
                    if (!ImGui.CollapsingHeader(title + "##rf-" + file)) continue;
                    foreach (var group in draft.Rows.Where(r => r.File == file).GroupBy(r => r.Group))
                    {
                        ImGui.Spacing();
                        ImGui.TextDisabled(group.Key);
                        ImGui.Separator();
                        foreach (var row in group) DrawRow(row);
                        if (group.Key == SettingsDraft.DeltaGroup) Wrapped(draft.DeltaSplitText());
                    }
                }
            }
            catch (Exception e)
            {
                Wrapped("River Features settings page error: " + e.Message);
            }
            var shown = new ControlButtons(false) { Save = true, Restore = true, Defaults = true };
            return shown;
        }

        static System.Collections.Generic.Dictionary<(SettingsFile, string), object> sentSnapshot;

        static void StartSave()
        {
            if (!draft.HasChanges) { status = "Nothing to save."; return; }
            saving = true;
            status = "Saving...";
            sentSnapshot = draft.Snapshot();
            ConfigUiHost.Save(draft, r => Volatile.Write(ref pending, r));
        }

        static void Header()
        {
            Wrapped("Save writes the River Features config files. " + ConfigUiHost.NewChunksOnly + " " + ConfigUiHost.RiversOnReload
                + " A world-creation setting other than 'Default' still overrides its key in that world. Hover a setting for its range and meaning.");
            if (draft.HasChanges) ImGui.TextColored(new System.Numerics.Vector4(1f, 0.8f, 0.3f, 1f), "Unsaved changes.");
            if (!string.IsNullOrEmpty(status)) Wrapped(status);
            if (!string.IsNullOrEmpty(loadError)) Wrapped(loadError);
            ImGui.Separator();
        }

        static void DrawRow(SettingRow row)
        {
            string label = row.Name + "##rf-" + row.File + "-" + row.Name;
            var t = row.Type;
            if (t == typeof(bool))
            {
                bool v = row.Value is bool b && b;
                if (ImGui.Checkbox(label, ref v)) row.Value = v;
            }
            else if (t == typeof(int))
            {
                int v = row.Value is int i ? i : 0;
                if (ImGui.InputInt(label, ref v)) row.Value = v;
            }
            else if (t == typeof(double) || t == typeof(float))
            {
                double v = Convert.ToDouble(row.Value ?? 0.0, System.Globalization.CultureInfo.InvariantCulture);
                if (ImGui.InputDouble(label, ref v, 0.0, 0.0, "%.4g"))
                    row.Value = t == typeof(float) ? (object)(float)v : v;
            }
            else if (t == typeof(string[]))
            {
                string v = SettingsDraft.JoinList(row.Value as string[]);
                if (ImGui.InputText(label, ref v, 2048)) row.Value = SettingsDraft.SplitList(v);
            }
            if (ImGui.IsItemHovered())
                Tooltip(row.Name + "  (" + row.Range + ", default " + SettingsDraft.Text(row.Default) + ")\n" + row.Meaning);
            if (row.Changed) { ImGui.SameLine(); ImGui.TextDisabled("*"); }
        }

        /// <summary>
        /// Hover text, wrapped at about 32 em. A single-line SetTooltip as wide as the longest descriptions (MaxRiverLengthBlocks,
        /// about 600 characters) runs past the game window; VSImGui has multi-viewport support, so ImGui then opens the tooltip
        /// as a separate OS window, and a fullscreen game loses focus and goes to the tray. Wrapped, it stays inside the game
        /// window. TextUnformatted: the text is not a printf format.
        /// </summary>
        static void Tooltip(string text)
        {
            if (!ImGui.BeginTooltip()) return;
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * TooltipWidthEm);
            ImGui.TextUnformatted(text ?? "");
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }

        /// <summary>Tooltip wrap width in font heights (about 420 px at the default 13 px font).</summary>
        public const float TooltipWidthEm = 32f;

        /// <summary>Wrapped text that is shown as it is (ImGui.TextWrapped would read a % in a message as a printf format).</summary>
        static void Wrapped(string text)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(text ?? "");
            ImGui.PopTextWrapPos();
        }
#else
        public static bool Register(ICoreClientAPI api) => false;
#endif
    }
}
