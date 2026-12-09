using System;
using System.Reflection;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1.0-dev.19: where River Features reads the world's map layers (landforms, ocean, climate) from.
    ///
    /// Vanilla: the game's GenMaps mod system holds them. With Watersheds (Algernon, 7.0.6, read from its IL), the game's
    /// GenMaps.StartServerSide is skipped (GenMapsStartServerSidePatch) and the layers live in Watersheds' own mod system,
    /// Watersheds.WorldGen.GenMapsReplacement.WatershedsGenMaps, whose public fields carry the same names and are built with
    /// the game's own builders (GenMaps.GetLandformMapGen / GetOceanMapGen), so their values mean the same. For Rivers,
    /// Watersheds also copies its ocean layer back into the game's GenMaps (RiversCompatibility.ShareOceanMap: oceanGen and
    /// noiseSizeOcean, nothing else). Before 1.1.0-dev.19 River Features read only the game's GenMaps, found no landform layer
    /// there under Watersheds, and so bound no terrain estimate and planned no deltas at all.
    ///
    /// Each layer is now taken from the game's GenMaps when it is set there (the very layer Rivers uses), and from Watersheds'
    /// otherwise. Pure apart from <see cref="Read"/>, which only reads public fields.
    /// </summary>
    public static class WorldMaps
    {
        public const string WatershedsMapsType = "Watersheds.WorldGen.GenMapsReplacement.WatershedsGenMaps";

        /// <summary>One map layer (a MapLayerBase, kept as object so the choice is testable) and its cells per region.</summary>
        public readonly record struct Layer(object Gen, int Size, string From)
        {
            public bool Ok => Gen != null && Size > 0;
        }

        /// <summary>The layers of one source (the game's GenMaps or Watersheds' replacement).</summary>
        public readonly record struct Set(Layer Landforms, Layer Ocean, Layer Climate);

        /// <summary>The layers River Features uses: each from <paramref name="game"/> when set there, else from <paramref name="watersheds"/>.</summary>
        public static Set Choose(Set? game, Set? watersheds)
        {
            static Layer Pick(Layer? a, Layer? b) => a is { Ok: true } x ? x : b is { Ok: true } y ? y : default;
            return new Set(Pick(game?.Landforms, watersheds?.Landforms), Pick(game?.Ocean, watersheds?.Ocean), Pick(game?.Climate, watersheds?.Climate));
        }

        /// <summary>Short text for the log: which source each layer came from.</summary>
        public static string Describe(Set s)
        {
            static string D(Layer l) => l.Ok ? l.From : "none";
            return "landforms " + D(s.Landforms) + ", ocean " + D(s.Ocean) + ", climate " + D(s.Climate);
        }

        /// <summary>
        /// Whether a failed bind should be tried again on a later Rivers region: only when a map layer was not there yet (a mod
        /// that builds its maps late, or Watersheds sharing its ocean layer after River Features first looked), and only
        /// <see cref="MaxBindAttempts"/> times, so a world that really has no maps costs nothing after that.
        /// </summary>
        public static bool RetryBind(bool ok, bool mapsMissing, int attempts) => !ok && mapsMissing && attempts < MaxBindAttempts;

        public const int MaxBindAttempts = 8;

        /// <summary>The startup log line for a world with Watersheds; <paramref name="withRiversExtended"/> adds that the two do not work together.</summary>
        public static string SetupNote(bool withRiversExtended) => withRiversExtended
            ? "Watersheds and Rivers Extended are both enabled. They do not work together; "
              + "test River Features with one of them at a time. River Features reads the map layers from Watersheds where the game's are unset."
            : "Watersheds is enabled: River Features reads the landform, ocean and climate layers from the game's maps where set and from Watersheds' "
              + "otherwise (see the world maps line). Rivers' river network, and with it the River Features changes to it, is carved by Watersheds' terrain pass.";

        /// <summary>Reads the public map fields of a GenMaps-like object (the game's GenMaps or Watersheds' replacement); null when absent.</summary>
        public static Set? Read(object maps, string from)
        {
            if (maps == null) return null;
            var t = maps.GetType();
            object F(string n) { try { return t.GetField(n, BindingFlags.Public | BindingFlags.Instance)?.GetValue(maps); } catch (Exception) { return null; } }
            Layer L(string gen, string size) => new Layer(F(gen), F(size) is int i ? i : 0, from);
            return new Set(L("landformsGen", "noiseSizeLandform"), L("oceanGen", "noiseSizeOcean"), L("climateGen", "noiseSizeClimate"));
        }
    }
}
