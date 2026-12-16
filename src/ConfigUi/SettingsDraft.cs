using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RiverFeatures.Rivers;

namespace RiverFeatures
{
    /// <summary>Which River Features config file a setting belongs to.</summary>
    public enum SettingsFile { Rivers, Lakes }

    /// <summary>One editable setting of the in-game settings page: its key, type, default and the reference sheet's range and meaning.</summary>
    public sealed class SettingRow
    {
        public SettingsFile File { get; init; }
        public string Name { get; init; }
        public Type Type { get; init; }
        public string Group { get; init; }
        public string Range { get; init; }
        public string Meaning { get; init; }
        public object Default { get; init; }
        /// <summary>The value being edited (not clamped yet: clamping happens when the draft is built into a config).</summary>
        public object Value { get; set; }
        /// <summary>The value in the file when the draft was loaded or last saved.</summary>
        public object Saved { get; set; }

        public bool Changed => !SettingsDraft.Same(Value, Saved);
        public bool IsDefault => SettingsDraft.Same(Value, Default);
    }

    /// <summary>
    /// The model behind the optional ConfigLib page (ConfigLibBridge), with no ConfigLib, ImGui or game types so it is unit
    /// tested. It lists every key of riverfeatures-rivers.json and riverfeatures-lakes.json from the config classes by reflection
    /// (the same source as ConfigEdit and SettingsSheet, so a new key shows up here by construction), holds the edited values,
    /// and builds them back into configs through the SAME parse and clamp rules as loading the files: TerrainWatersConfig.Parse
    /// for the lakes file, HierarchyConfig.Sanitize for the rivers file. Keys that do nothing are not shown, and keys the mod
    /// does not know (UnknownKeys, the lakes file's unknown keys) and ConfigVersion pass through unchanged.
    /// </summary>
    public sealed class SettingsDraft
    {
        /// <summary>Keys that are listed in the files but have no effect, or must not be edited: not shown on the page.</summary>
        public static readonly HashSet<string> HiddenRivers = new HashSet<string> { nameof(HierarchyConfig.ConfigVersion) };
        public static readonly HashSet<string> HiddenLakes = new HashSet<string> { nameof(TerrainWatersConfig.RiverSpawnChance), nameof(TerrainWatersConfig.RiverLakeChance) };

        readonly HierarchyConfig riversBase;
        readonly TerrainWatersConfig lakesBase;

        public List<SettingRow> Rows { get; } = new List<SettingRow>();

        /// <param name="rivers">The rivers config as loaded from the file (ConfigVersion and UnknownKeys are carried over on save).</param>
        /// <param name="lakes">The active lakes config.</param>
        public SettingsDraft(HierarchyConfig rivers, TerrainWatersConfig lakes)
        {
            riversBase = rivers ?? new HierarchyConfig();
            lakesBase = lakes ?? new TerrainWatersConfig();
            Add(SettingsFile.Rivers, riversBase, new HierarchyConfig(), SettingsSheet.Rivers, HiddenRivers);
            Add(SettingsFile.Lakes, lakesBase, new TerrainWatersConfig(), SettingsSheet.Lakes, HiddenLakes);
        }

        static IEnumerable<FieldInfo> Fields(Type t) => t.GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(f => !f.IsDefined(typeof(Newtonsoft.Json.JsonExtensionDataAttribute)));

        void Add(SettingsFile file, object cur, object def, Dictionary<string, SettingsSheet.Entry> sheet, HashSet<string> hidden)
        {
            foreach (var f in Fields(cur.GetType()))
            {
                if (hidden.Contains(f.Name) || !Editable(f.FieldType)) continue;
                sheet.TryGetValue(f.Name, out var e);
                var v = Copy(f.GetValue(cur));
                Rows.Add(new SettingRow
                {
                    File = file, Name = f.Name, Type = f.FieldType, Range = e.Range ?? "", Meaning = e.Meaning ?? "",
                    Group = file == SettingsFile.Rivers ? RiversGroup(f.Name) : LakesGroup(f.Name),
                    Default = Copy(f.GetValue(def)), Value = v, Saved = Copy(v),
                });
            }
        }

        static bool Editable(Type t) => t == typeof(bool) || t == typeof(int) || t == typeof(double) || t == typeof(float) || t == typeof(string[]);

        static object Copy(object v) => v is string[] a ? (string[])a.Clone() : v;

        public static bool Same(object a, object b)
        {
            if (a is string[] x && b is string[] y) return x.SequenceEqual(y);
            return Equals(a, b);
        }

        public SettingRow Row(SettingsFile file, string name) => Rows.FirstOrDefault(r => r.File == file && r.Name == name);

        public bool HasChanges => Rows.Any(r => r.Changed);
        public bool Changed(SettingsFile file) => Rows.Any(r => r.File == file && r.Changed);

        /// <summary>Every row back to its default (not saved).</summary>
        public void ToDefaults() { foreach (var r in Rows) r.Value = Copy(r.Default); }

        /// <summary>Every row back to the value it had when loaded or last saved.</summary>
        public void Revert() { foreach (var r in Rows) r.Value = Copy(r.Saved); }

        /// <summary>The values being edited now, to pass to <see cref="MarkSaved"/> when a save started with them completes.</summary>
        public Dictionary<(SettingsFile, string), object> Snapshot() => Rows.ToDictionary(r => (r.File, r.Name), r => Copy(r.Value));

        /// <summary>
        /// Records what a save actually stored (clamped values): Saved becomes the stored value, and a row still holding the
        /// value that was sent (<paramref name="sent"/>, from <see cref="Snapshot"/>) shows the stored one; a row edited again
        /// while the save ran keeps the newer edit. A null config leaves that file's rows alone.
        /// </summary>
        public void MarkSaved(HierarchyConfig rivers, TerrainWatersConfig lakes, Dictionary<(SettingsFile, string), object> sent)
        {
            foreach (var r in Rows)
            {
                object src = r.File == SettingsFile.Rivers ? (object)rivers : lakes;
                var f = src?.GetType().GetField(r.Name);
                if (f == null) continue;
                var stored = Copy(f.GetValue(src));
                if (sent == null || (sent.TryGetValue((r.File, r.Name), out var v) && Same(v, r.Value))) r.Value = Copy(stored);
                r.Saved = stored;
            }
        }

        /// <summary>
        /// The lakes config the rows describe, through TerrainWatersConfig.Parse (clamping and type rules of the file), plus the
        /// clamping notes. Unchanged fields keep their loaded values.
        /// </summary>
        public TerrainWatersConfig BuildLakes(List<string> notes)
        {
            var o = JObject.FromObject(lakesBase);
            foreach (var r in Rows.Where(r => r.File == SettingsFile.Lakes)) o[r.Name] = Token(r.Value);
            return TerrainWatersConfig.Parse(o.ToString(), s => notes?.Add(s));
        }

        /// <summary>
        /// The rivers config the rows describe: the loaded config (ConfigVersion and unknown keys included) with the rows applied,
        /// then HierarchyConfig.Sanitize. Each value Sanitize changed is named in <paramref name="notes"/>.
        /// </summary>
        public HierarchyConfig BuildRivers(List<string> notes)
        {
            var o = JObject.FromObject(riversBase);
            var rows = Rows.Where(r => r.File == SettingsFile.Rivers).ToList();
            foreach (var r in rows) o[r.Name] = Token(r.Value);
            var cfg = o.ToObject<HierarchyConfig>();
            cfg.Sanitize();
            if (notes != null)
                foreach (var r in rows)
                {
                    var now = typeof(HierarchyConfig).GetField(r.Name).GetValue(cfg);
                    if (!Same(now, r.Value)) notes.Add(r.Name + " " + ConfigEdit.Format(r.Value) + " is out of range; stored " + ConfigEdit.Format(now));
                }
            return cfg;
        }

        static JToken Token(object v) => v switch
        {
            null => JValue.CreateNull(),
            string[] a => new JArray(a.Cast<object>().ToArray()),
            float f => new JValue((double)(decimal)f), // 0.6f -> 0.6, not 0.60000002384
            _ => new JValue(v),
        };

        /// <summary>A list value as one editable line ("a, b, c") and back.</summary>
        public static string JoinList(string[] a) => a == null ? "" : string.Join(", ", a);
        public static string[] SplitList(string s) => (s ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();

        public const string DeltaGroup = "Deltas and river mouths";

        /// <summary>The delta type split the edited weights give, as the planner uses it (HierarchyConfig.DeltaTypeShares), e.g. "small 33%, shallow 33%, carving 33%".</summary>
        public string DeltaSplitText()
        {
            double W(string n) => Row(SettingsFile.Rivers, n)?.Value is double d ? d : 0;
            var c = new HierarchyConfig { DeltaSmallShare = W(nameof(HierarchyConfig.DeltaSmallShare)), DeltaShallowShare = W(nameof(HierarchyConfig.DeltaShallowShare)), DeltaCarvingShare = W(nameof(HierarchyConfig.DeltaCarvingShare)),
                DeltaBraidedShare = W(nameof(HierarchyConfig.DeltaBraidedShare)), BraidsEnabled = Row(SettingsFile.Rivers, nameof(HierarchyConfig.BraidsEnabled))?.Value is bool b && b };
            var (s, h, k, br) = c.DeltaKindShares();
            return "Delta type split with these weights: small " + Pct(s) + ", shallow " + Pct(h) + ", carving " + Pct(k) + (c.BraidsEnabled ? ", braided " + Pct(br) : "") + ".";
        }

        static string Pct(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary>Section of a rivers-file key on the page (by name, so new keys of a known family land in the right place).</summary>
        public static string RiversGroup(string name)
        {
            if (name == "Enabled" || name.StartsWith("MaxRiver") || name == "MaxNodesPerRiver" || name == "CoastClearance") return "River network";
            if (name.StartsWith("Tributary") || name == "BranchMinSpacing") return "Tributaries";
            if (name.Contains("SourceLake") || name == "LakeRiverClearance") return "Source lakes";
            if (name.StartsWith("HeadwaterLake")) return "Headwater lakes";
            if (name.StartsWith("Delta") || name.StartsWith("ShallowDelta") || name.StartsWith("Mouth") || name == "ClimateInfluence") return DeltaGroup;
            if (name.StartsWith("Oxbow") || name.StartsWith("Trace") || name == "DryOxbowShare") return "Oxbows and traces";
            if (name.StartsWith("Dry")) return "Dry rivers";
            if (name.StartsWith("Headwater") || name == "TerrainNoiseShare") return "Headwaters and terrain estimate";
            if (name.StartsWith("Braid") || name.StartsWith("Rapid") || name.StartsWith("Fan") || name.StartsWith("RiverCharacter")) return "Experimental (1.1)";
            return "Other";
        }

        public static string LakesGroup(string name)
        {
            if (name.StartsWith("Swamp")) return "Swamps";
            if (name.StartsWith("Lake") || name == "PlainLakes") return "Plain lakes (deferred)";
            return "Terrain pass";
        }

        /// <summary>The value as text, for invariant formatting in messages and tests.</summary>
        public static string Text(object v) => v is float f ? f.ToString("R", CultureInfo.InvariantCulture) : ConfigEdit.Format(v);
    }
}
