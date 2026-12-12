using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RiverFeatures.Rivers;
using Vintagestory.API.Common;

namespace RiverFeatures
{
    /// <summary>
    /// River character zones (one per wet river node) of the regions Rivers has built this session, in a spatial hash of
    /// 256-block cells. A rebuilt region re-registers its nodes under the same key (the node's world start and end), which
    /// replaces the old zone, like DeltaZones. Thread safe.
    /// </summary>
    public static class CharacterZones
    {
        const int Cell = 256;
        static readonly ConcurrentDictionary<(int, int), ConcurrentDictionary<(long, long, long, long), CharacterZone>> cells =
            new ConcurrentDictionary<(int, int), ConcurrentDictionary<(long, long, long, long), CharacterZone>>();
        static readonly ConcurrentDictionary<(long, long, long, long), byte> keys = new ConcurrentDictionary<(long, long, long, long), byte>();

        static int Fl(double v) => (int)Math.Floor(v / Cell);

        public static void Add(CharacterZone z)
        {
            var p = z.Points;
            var key = ((long)Math.Round(p[0].X), (long)Math.Round(p[0].Z), (long)Math.Round(p[^1].X), (long)Math.Round(p[^1].Z));
            for (int cx = Fl(z.MinX); cx <= Fl(z.MaxX); cx++)
                for (int cz = Fl(z.MinZ); cz <= Fl(z.MaxZ); cz++)
                    cells.GetOrAdd((cx, cz), _ => new ConcurrentDictionary<(long, long, long, long), CharacterZone>())[key] = z;
            keys[key] = 0;
        }

        public static void Clear() { cells.Clear(); keys.Clear(); }

        public static bool Empty => keys.IsEmpty;
        /// <summary>Distinct nodes registered this session.</summary>
        public static int Count => keys.Count;

        public static List<CharacterZone> Near(double minX, double minZ, double maxX, double maxZ)
        {
            List<CharacterZone> list = null;
            HashSet<CharacterZone> seen = null;
            for (int cx = Fl(minX); cx <= Fl(maxX); cx++)
                for (int cz = Fl(minZ); cz <= Fl(maxZ); cz++)
                {
                    if (!cells.TryGetValue((cx, cz), out var bucket)) continue;
                    foreach (var z in bucket.Values)
                    {
                        if (z.MaxX < minX || z.MinX > maxX || z.MaxZ < minZ || z.MinZ > maxZ) continue;
                        if ((seen ??= new HashSet<CharacterZone>()).Add(z)) (list ??= new List<CharacterZone>()).Add(z);
                    }
                }
            return list;
        }
    }

    /// <summary>
    /// 1.1 (RiverCharacterEnabled), Layer C: the exposed surface of sandy and rocky river reaches. Under the water of a river
    /// node, the bed's top block becomes sand, gravel or cracked rock of the local rock; on dry ground beside it, a bank strip
    /// (RiverCharacterBankWidth, varied along the river by noise, with a ragged outer block) measured from the nearest water
    /// column gets sand, gravel or bare rock, two blocks deep where the block below is loose ground, with its plant cleared,
    /// and on rocky reaches sparse loose stones and boulders. The material follows the node's rockiness (RiverCharacter,
    /// Layer A) at the column's place along the carved centre line, leaned by the local rock and broad noise.
    /// <para>
    /// Only the top of the ground changes (heights never), and only natural ground (soil, sand, gravel or a "rock-*"
    /// block); the block is placed as the column's top, so later passes (vegetation) plant on it rather than cover it, and
    /// no soil or grass is left over it. Bank columns rise at most 2 (sandy) or 3 (rocky) blocks above the water. Columns
    /// already edited (lakes, delta banks, braid bars, rapids, fans), near lakes or structures are left alone, and the ones
    /// changed here are kept from swamps.
    /// </para>
    /// </summary>
    public static class RiverCharacterSurface
    {
        /// <summary>Most blocks past a node's half-width that a bed column (under water) still belongs to the node.</summary>
        /// <summary>1.1.0-dev.31: the bed reach past the half-width wanders between BedSlackMin and BedSlack + BedSlackExtra (see BedReach).</summary>
        public const double BedSlackMin = 2, BedSlackExtra = 6;
        public const double BedSlack = 4;
        /// <summary>Extra blocks past the bank strip that a zone is looked at for (Rivers' real water edge is not exactly the half-width).</summary>
        public const double ZoneSlack = 8;

        public static void Apply(ChunkCtx c, double baseWidth, double bedCover = 1)
        {
            if (CharacterZones.Empty || c.Blocks == null) return;
            const int N = ChunkCtx.Size;
            double maxW = RiverCharacter.BankWidth(baseWidth, 1, 0);
            double reach = maxW + ZoneSlack;
            var near = CharacterZones.Near(c.BaseX - reach, c.BaseZ - reach, c.BaseX + N - 1 + reach, c.BaseZ + N - 1 + reach);
            if (near == null) return;
            int search = Math.Min((int)Math.Ceiling(maxW), ColumnExclusions.WideRadius - 1);
            // 1.1.0-dev.29: river water at sea level (most Rivers rivers) is not in the exclusion scan (it skips columns at or
            // below sea level as ocean), so read it here: without this the bed of a sea-level river was never found.
            int sea = c.Cfg.SeaLevel, span = N + 2 * search;
            var levels = new int[span * span];
            for (int k = 0; k < levels.Length; k++) levels[k] = int.MinValue;
            int LevelAt(int lx, int lz)
            {
                int ix = lx + search, iz = lz + search;
                bool cache = ix >= 0 && iz >= 0 && ix < span && iz < span;
                if (cache && levels[iz * span + ix] != int.MinValue) return levels[iz * span + ix];
                int wx0 = c.BaseX + lx, wz0 = c.BaseZ + lz;
                int v = WaterLevel(c.Excl.WaterTopAt(lx, lz), c.Heights.Raw(lx, lz), sea, y =>
                {
                    try
                    {
                        if (c.Ba.GetChunkAtBlockPos(wx0, y, wz0) == null) return false;
                        return ColumnExclusions.IsWater(c.Ba.GetBlock(wx0, y, wz0, BlockLayersAccess.Fluid));
                    }
                    catch (Exception) { return false; }
                });
                if (cache) levels[iz * span + ix] = v;
                return v;
            }
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int i = z * N + x;
                    int h = c.Heights.Raw(x, z);
                    if (h < 2) continue;
                    int wx = c.BaseX + x, wz = c.BaseZ + z;
                    double px = wx + 0.5, pz = wz + 0.5;
                    // The node whose channel edge is nearest.
                    CharacterZone zone = null; double edge = double.MaxValue, t = 0;
                    foreach (var zn in near)
                    {
                        if (px < zn.MinX || px > zn.MaxX || pz < zn.MinZ || pz > zn.MaxZ) continue;
                        var (e, tt) = zn.Edge(px, pz);
                        if (e < edge) { edge = e; t = tt; zone = zn; }
                    }
                    if (zone == null || edge > reach) continue;
                    // 1.1.0-dev.33: every decision from here on is noted for /rfchar (CharacterDiag).
                    if (c.Touched[i]) { CharacterDiag.Note(wx, wz, CharWhy.OtherFeature); continue; }
                    if (c.NearLake[i]) { CharacterDiag.Note(wx, wz, CharWhy.NearLake); continue; }

                    int waterTop = LevelAt(x, z);
                    bool bed = waterTop >= 0 && h < waterTop;
                    if (bed && edge > BedReach(c.Seed, wx, wz)) { CharacterDiag.Note(wx, wz, CharWhy.BedBeyondReach); continue; }
                    if (bed && !InBedPatch(c.Seed, wx, wz, bedCover)) { CharacterDiag.Note(wx, wz, CharWhy.OutsidePatch); continue; }
                    if (c.Excl.NearStructure[i] && (bed ? c.Excl.NearStoryAt(wx, wz, 0) : c.Excl.NearStructureAt(wx, wz, StructureMargin(c.Seed, wx, wz, false)))) { CharacterDiag.Note(wx, wz, CharWhy.Structure); continue; }

                    Block top;
                    try { top = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h, wz), BlockLayersAccess.Solid); } catch (Exception) { CharacterDiag.Note(wx, wz, CharWhy.ReadFailed); continue; }
                    if (!Natural(top)) { CharacterDiag.Note(wx, wz, CharWhy.NotNatural); continue; }
                    string rock = LakePass.RockBelow(c, wx, h, wz);
                    double r = RiverCharacter.Along(zone.RockStart, zone.RockEnd, t, RiverCharacter.RockLean(rock),
                        WaterRules.ValueNoise(c.Seed, wx / 40.0, wz / 40.0, 1701));
                    double fine = WaterRules.ValueNoise(c.Seed, wx / 5.0, wz / 5.0, 1703);
                    var kind = RiverCharacter.Classify(r);

                    if (bed)
                    {
                        var m = RiverCharacter.Bed(r, fine);
                        int id = First(c.Blocks, RiverCharacter.Codes(m, rock));
                        if (id <= 0) { CharacterDiag.Note(wx, wz, CharWhy.NoBlockCode, kind); continue; }
                        if (top.BlockId != id) c.Set(wx, h, wz, id);
                        c.Touched[i] = true;
                        c.Stats.CharacterBed++;
                        CharacterDiag.Note(wx, wz, CharWhy.Bed, kind);
                        continue;
                    }
                    if (waterTop >= 0) { CharacterDiag.Note(wx, wz, CharWhy.WaterOnGround, kind); continue; }   // water standing on top of the ground (h >= water top): leave it

                    // Dry bank: distance to the nearest water column, and that water's level.
                    double w = RiverCharacter.BankWidth(baseWidth, WaterRules.ValueNoise(c.Seed, wx / 14.0, wz / 14.0, 1705), r);
                    if (!(w > 0)) { CharacterDiag.Note(wx, wz, CharWhy.NoBankWidth, kind); continue; }
                    int lim = Math.Min(search, (int)Math.Ceiling(w));
                    double dist = double.MaxValue; int level = -1;
                    for (int dz = -lim; dz <= lim; dz++)
                        for (int dx = -lim; dx <= lim; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            double d = Math.Sqrt(dx * dx + dz * dz);
                            if (d >= dist || d > w) continue;
                            int wt = LevelAt(x + dx, z + dz);
                            if (wt < 0) continue;
                            dist = d; level = wt;
                        }
                    if (level < 0 || !RiverCharacter.InStrip(dist, w, WaterRules.Hash01(c.Seed, wx, wz, 1707))) { CharacterDiag.Note(wx, wz, CharWhy.OutsideBankStrip, kind); continue; }
                    if (h < level - 1 || h > level + RiverCharacter.BankMaxRise(r)) { CharacterDiag.Note(wx, wz, CharWhy.BankTooHighOrLow, kind); continue; }

                    var bm = RiverCharacter.Bank(r, dist, fine);
                    int bid = First(c.Blocks, RiverCharacter.Codes(bm, rock));
                    if (bid <= 0) { CharacterDiag.Note(wx, wz, CharWhy.NoBlockCode, kind); continue; }
                    // Sand and gravel fall: never over an open block.
                    Block below;
                    try { below = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h - 1, wz), BlockLayersAccess.Solid); } catch (Exception) { CharacterDiag.Note(wx, wz, CharWhy.ReadFailed, kind); continue; }
                    if (below == null || below.BlockId == 0) { CharacterDiag.Note(wx, wz, CharWhy.OpenBelow, kind); continue; }
                    bool cleared = c.ClearPlantAt(wx, h + 1, wz);
                    if (top.BlockId != bid) c.Set(wx, h, wz, bid);
                    // Two blocks deep where the block below is soil, so the bank is not a one-block veneer over dirt.
                    if (below.BlockMaterial == EnumBlockMaterial.Soil && bm != CharacterMaterial.Rock) c.Set(wx, h - 1, wz, bid);
                    var loose = RiverCharacter.Loose(r, WaterRules.Hash01(c.Seed, wx, wz, 1709));
                    if (loose != CharacterLoose.None)
                    {
                        Block above;
                        try { above = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h + 1, wz), BlockLayersAccess.Solid); } catch (Exception) { above = null; }
                        if (cleared || (above != null && above.BlockId == 0))
                        {
                            string rk = string.IsNullOrEmpty(rock) ? "granite" : rock;
                            int lid = loose == CharacterLoose.Boulders ? First(c.Blocks, "looseboulders-" + rk + "-free", "looseboulders-granite-free")
                                : First(c.Blocks, "loosestones-" + rk + "-free", "loosestones-granite-free");
                            if (lid > 0) c.Set(wx, h + 1, wz, lid);
                        }
                    }
                    c.Touched[i] = true;
                    c.Stats.CharacterBank++;
                    CharacterDiag.Note(wx, wz, CharWhy.Bank, kind);
                }
        }

        /// <summary>
        /// 1.1.0-dev.34: whether world column (wx, wz) of a river bed lies in a character patch. About <paramref name="cover"/> of the
        /// bed, in organic blobs a few to a dozen blocks across (world noise at two wavelengths, so every chunk agrees); the rest
        /// keeps Rivers' own bed. cover &gt;= 1: the whole bed; cover &lt;= 0: none. Pure.
        /// </summary>
        public static bool InBedPatch(long seed, int wx, int wz, double cover)
        {
            if (double.IsNaN(cover) || cover <= 0) return false;
            if (cover >= 1) return true;
            double n = 0.7 * WaterRules.ValueNoise(seed, wx / 11.0, wz / 11.0, 1721) + 0.3 * WaterRules.ValueNoise(seed, wx / 4.0, wz / 4.0, 1722);
            return n >= PatchThreshold(cover);
        }

        /// <summary>Noise level above which a bed column is in a patch, so that about cover of the bed is (the noise sum is not
        /// uniform: it gathers around 0.5, so the share is mapped through a flattened line, measured in the tests). Pure.</summary>
        public static double PatchThreshold(double cover)
        {
            double c = Math.Clamp(cover, 0, 1);
            double u = 1 - c;
            return 0.5 + (u - 0.5) * 0.6;
        }

        /// <summary>
        /// 1.1.0-dev.32 (-319,-447 and -526,-1857: rectangles of untouched bed across the river): the pass skipped every column
        /// in a structure keep-out, the footprint plus RuinMargin (12) on every side, and the game lists many small structures
        /// near rivers, so each left a square hole in the bed. Only the top block of natural ground changes here, so the bed
        /// keeps clear of the footprint itself only, and the bank of the footprint plus a noisy 1..4 blocks. Pure.
        /// </summary>
        public static int StructureMargin(long seed, int wx, int wz, bool bed)
        {
            if (bed) return 0;
            return 1 + (int)Math.Floor(3.999 * Math.Clamp(WaterRules.ValueNoise(seed, wx / 7.0, wz / 7.0, 1715), 0, 1));
        }

        /// <summary>
        /// 1.1.0-dev.31 (-1497,2938: the bed material ended in long straight lines): how far past the node's half-width the bed
        /// material still reaches at world column (wx, wz). Was a fixed BedSlack (4), so the border with Rivers' own bed ran
        /// parallel to the river's centre line; now world noise (two wavelengths) moves it between BedSlackMin and
        /// BedSlack + BedSlackExtra, and a per-column hash frays it by up to one block. Same for every chunk. Pure.
        /// </summary>
        public static double BedReach(long seed, int wx, int wz)
        {
            double n = 0.65 * WaterRules.ValueNoise(seed, wx / 13.0, wz / 13.0, 1711) + 0.35 * WaterRules.ValueNoise(seed, wx / 5.0, wz / 5.0, 1712);
            double reach = BedSlackMin + (BedSlack + BedSlackExtra - BedSlackMin) * Math.Clamp(n, 0, 1);
            return reach - WaterRules.Hash01(seed, wx, wz, 1713);
        }

        /// <summary>
        /// 1.1.0-dev.29: the water level a column is under, for the character pass: the exclusion scan's river water top when it
        /// has one; else, for ground at or below sea level (h &lt;= sea), the highest of sea and sea - 1 that holds water (Rivers
        /// places river water at sea level, and the exclusion scan leaves those columns to the ocean rule); else -1. Pure.
        /// </summary>
        public static int WaterLevel(int scanned, int h, int sea, System.Func<int, bool> isWaterAt)
        {
            if (scanned >= 0) return scanned;
            if (h < 0 || h > sea || isWaterAt == null) return -1;
            for (int y = sea; y >= sea - 1 && y > h; y--)
                if (isWaterAt(y)) return y;
            return -1;
        }

        /// <summary>Natural ground the surface may replace: soil, sand, gravel, or the bare rock of the strata ("rock-*").</summary>
        static bool Natural(Block top)
        {
            if (top == null || top.BlockId == 0) return false;
            var mat = top.BlockMaterial;
            if (mat == EnumBlockMaterial.Soil || mat == EnumBlockMaterial.Sand || mat == EnumBlockMaterial.Gravel) return true;
            return mat == EnumBlockMaterial.Stone && WaterRules.RockOf(top.Code?.Path) != null;
        }

        static int First(BlockCodes b, params string[] codes)
        {
            foreach (var code in codes) { int id = b.IdOf(code, false); if (id > 0) return id; }
            return 0;
        }
    }
}
