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
    /// node, the bed's top block becomes sand, gravel or cobblestone of the local rock; on dry ground beside it, a bank strip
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
        public const double BedSlack = 4;
        /// <summary>Extra blocks past the bank strip that a zone is looked at for (Rivers' real water edge is not exactly the half-width).</summary>
        public const double ZoneSlack = 8;

        public static void Apply(ChunkCtx c, double baseWidth)
        {
            if (CharacterZones.Empty || c.Blocks == null) return;
            const int N = ChunkCtx.Size;
            double maxW = RiverCharacter.BankWidth(baseWidth, 1, 0);
            double reach = maxW + ZoneSlack;
            var near = CharacterZones.Near(c.BaseX - reach, c.BaseZ - reach, c.BaseX + N - 1 + reach, c.BaseZ + N - 1 + reach);
            if (near == null) return;
            int search = Math.Min((int)Math.Ceiling(maxW), ColumnExclusions.WideRadius - 1);
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int i = z * N + x;
                    if (c.Touched[i] || c.NearLake[i] || c.Excl.NearStructure[i]) continue;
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

                    int waterTop = c.Excl.WaterTopAt(x, z);
                    bool bed = waterTop >= 0 && h < waterTop;
                    if (bed && edge > BedSlack) continue;

                    Block top;
                    try { top = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h, wz), BlockLayersAccess.Solid); } catch (Exception) { continue; }
                    if (!Natural(top)) continue;
                    string rock = LakePass.RockBelow(c, wx, h, wz);
                    double r = RiverCharacter.Along(zone.RockStart, zone.RockEnd, t, RiverCharacter.RockLean(rock),
                        WaterRules.ValueNoise(c.Seed, wx / 40.0, wz / 40.0, 1701));
                    double fine = WaterRules.ValueNoise(c.Seed, wx / 5.0, wz / 5.0, 1703);

                    if (bed)
                    {
                        var m = RiverCharacter.Bed(r, fine);
                        int id = First(c.Blocks, RiverCharacter.Codes(m, rock));
                        if (id <= 0) continue;
                        if (top.BlockId != id) c.Set(wx, h, wz, id);
                        c.Touched[i] = true;
                        c.Stats.CharacterBed++;
                        continue;
                    }
                    if (waterTop >= 0) continue;   // water standing on top of the ground (h >= water top): leave it

                    // Dry bank: distance to the nearest water column, and that water's level.
                    double w = RiverCharacter.BankWidth(baseWidth, WaterRules.ValueNoise(c.Seed, wx / 14.0, wz / 14.0, 1705), r);
                    if (!(w > 0)) continue;
                    int lim = Math.Min(search, (int)Math.Ceiling(w));
                    double dist = double.MaxValue; int level = -1;
                    for (int dz = -lim; dz <= lim; dz++)
                        for (int dx = -lim; dx <= lim; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            double d = Math.Sqrt(dx * dx + dz * dz);
                            if (d >= dist || d > w) continue;
                            int wt = c.Excl.WaterTopAt(x + dx, z + dz);
                            if (wt < 0) continue;
                            dist = d; level = wt;
                        }
                    if (level < 0 || !RiverCharacter.InStrip(dist, w, WaterRules.Hash01(c.Seed, wx, wz, 1707))) continue;
                    if (h < level - 1 || h > level + RiverCharacter.BankMaxRise(r)) continue;

                    var bm = RiverCharacter.Bank(r, dist, fine);
                    int bid = First(c.Blocks, RiverCharacter.Codes(bm, rock));
                    if (bid <= 0) continue;
                    // Sand and gravel fall: never over an open block.
                    Block below;
                    try { below = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h - 1, wz), BlockLayersAccess.Solid); } catch (Exception) { continue; }
                    if (below == null || below.BlockId == 0) continue;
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
                }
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
