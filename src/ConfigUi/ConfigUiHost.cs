using System;
using System.Collections.Generic;
using RiverFeatures.Rivers;
using Vintagestory.API.Server;

namespace RiverFeatures
{
    /// <summary>
    /// What the in-game settings page (ConfigLibBridge) does to the two config files, with no ConfigLib or ImGui types.
    /// River Features' settings live with the server. The page edits them only when the server runs in the same process as the
    /// game client (single player, or the host of a game opened to LAN); a client of a remote server gets a note to use
    /// /riverfeatures or the server's files instead. Saving goes through the same code as the server: ConfigStore (lakes file,
    /// unknown keys kept, applied to new chunks at once like /riverfeatures set) and StoreModConfig (rivers file, read when the
    /// world loads, so its changes apply after the world is loaded again). File writes and the live apply run on the server's
    /// main thread (EnqueueMainThreadTask), never on the client's render thread.
    /// </summary>
    public static class ConfigUiHost
    {
        public const string NewChunksOnly = "Changes only affect newly generated chunks; terrain that already exists is not changed.";
        public const string RiversOnReload = "River network settings (riverfeatures-rivers.json) are read when the world loads: leave and re-enter the world to use them.";

        /// <summary>This mod's server systems run in this process (single player or LAN host).</summary>
        public static bool ServerHere => TerrainWatersSystem.Store != null && RiverHierarchySystem.ServerApi != null;

        /// <summary>
        /// A draft of both files: the rivers file as it is on disk now (migrated and clamped like at server start, unknown keys
        /// kept), the lakes settings as active. Null when the server is not in this process. Never throws.
        /// </summary>
        public static SettingsDraft LoadDraft(out string error)
        {
            error = null;
            try
            {
                var sapi = RiverHierarchySystem.ServerApi;
                var store = TerrainWatersSystem.Store;
                if (sapi == null || store == null) { error = "the world's server is not running in this game"; return null; }
                HierarchyConfig rivers = null;
                try { rivers = sapi.LoadModConfig<HierarchyConfig>(RiverHierarchySystem.ConfigFile); }
                catch (Exception e) { error = RiverHierarchySystem.ConfigFile + " could not be read (" + e.Message + "); the page shows the defaults for it"; }
                rivers ??= new HierarchyConfig();
                rivers.Migrate();
                rivers.Sanitize();
                return new SettingsDraft(rivers, store.Current);
            }
            catch (Exception e) { error = e.Message; return null; }
        }

        /// <summary>
        /// Builds both configs from the draft (clamped like the files) and saves them on the server's main thread. Only the
        /// files whose keys changed are written. <paramref name="done"/> runs on the server thread with a message and what was
        /// stored (null configs when nothing was stored); the page applies that to its draft on its own thread
        /// (SettingsDraft.MarkSaved), so the draft is only read here, on the caller's thread.
        /// </summary>
        public static void Save(SettingsDraft draft, Action<SaveResult> done)
        {
            var sapi = RiverHierarchySystem.ServerApi;
            var store = TerrainWatersSystem.Store;
            if (draft == null || sapi == null || store == null) { done?.Invoke(new SaveResult("Not saved: the world's server is not running in this game.")); return; }
            bool lakesChanged = draft.Changed(SettingsFile.Lakes), riversChanged = draft.Changed(SettingsFile.Rivers);
            if (!lakesChanged && !riversChanged) { done?.Invoke(new SaveResult("Nothing to save.")); return; }
            var notes = new List<string>();
            TerrainWatersConfig lakes;
            HierarchyConfig rivers;
            try { lakes = draft.BuildLakes(notes); rivers = draft.BuildRivers(notes); }
            catch (Exception e) { done?.Invoke(new SaveResult("Not saved: " + e.Message)); return; }

            sapi.Event.EnqueueMainThreadTask(() =>
            {
                var parts = new List<string>();
                try
                {
                    if (riversChanged)
                    {
                        sapi.StoreModConfig(rivers, RiverHierarchySystem.ConfigFile);
                        parts.Add("Saved " + RiverHierarchySystem.ConfigFile + ". " + RiversOnReload);
                    }
                    if (lakesChanged)
                    {
                        store.Replace(lakes, out var msg);
                        string live;
                        try { live = store.ApplyLive?.Invoke(); }
                        catch (Exception e) { live = "could not apply to worldgen (" + e.Message + "); the previous settings stay active for new chunks."; }
                        parts.Add("Saved riverfeatures-lakes.json" + (msg != null ? " (" + msg + ")" : "") + ". " + NewChunksOnly + (string.IsNullOrEmpty(live) ? "" : " " + live));
                    }
                    try { SettingsSheet.Write(sapi.GetOrCreateDataPath("ModConfig"), store.Current, rivers); } catch (Exception) { }
                    if (notes.Count > 0) parts.Add("Adjusted to the valid range: " + string.Join("; ", notes) + ".");
                    try { sapi.Logger.Notification("[RiverFeatures] {0}", "settings saved from the in-game settings page: " + string.Join(" ", parts)); } catch (Exception) { }
                    done?.Invoke(new SaveResult(string.Join(" ", parts), riversChanged ? rivers : null, lakesChanged ? store.Current : null));
                }
                catch (Exception e)
                {
                    parts.Add("Saving failed: " + e.Message);
                    done?.Invoke(new SaveResult(string.Join(" ", parts)));
                }
            }, "riverfeatures-settings");
        }
    }

    /// <summary>Outcome of <see cref="ConfigUiHost.Save"/>: a message for the page and the configs as stored (null = that file was not written).</summary>
    public sealed record SaveResult(string Message, HierarchyConfig Rivers = null, TerrainWatersConfig Lakes = null);
}
