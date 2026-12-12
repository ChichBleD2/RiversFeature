using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Vintagestory.API.Common;

namespace RiverFeatures
{
    /// <summary>
    /// One rapid as the chunk pass sees it, in WORLD coordinates. Positions in it come from <see cref="Path"/> (the centre line
    /// Rivers carves, RapidPath; the same projection Layer B uses for the bed) when set, else from the straight axis A -&gt; B:
    /// blocks along from A (the downstream ramp start), signed blocks across (positive to the left).
    /// </summary>
    public sealed class RapidZone
    {
        public double Ax, Az, Bx, Bz;
        /// <summary>The shallow band itself, blocks along from A; outside it are the ramps.</summary>
        public double BandFrom, BandTo;
        /// <summary>The channel's half-width (Rivers' size).</summary>
        public double Half;
        /// <summary>Lateral flow: the main corridor across the rapid (null = centred).</summary>
        public RiverFeatures.Rivers.RapidCorridor Corridor;
        /// <summary>The carved centre line (world coordinates) and where A lies along it; null = the straight axis.</summary>
        public RiverFeatures.Rivers.RapidPath Path;
        public double PathFrom;
        /// <summary>Length from A to B (ramps and band).</summary>
        public double Length;
        public double MinX, MinZ, MaxX, MaxZ;

        public RapidZone(double ax, double az, double bx, double bz, double bandFrom, double bandTo, double half, RiverFeatures.Rivers.RapidCorridor corridor = null,
            RiverFeatures.Rivers.RapidPath path = null, double pathFrom = 0, double length = double.NaN)
        {
            Corridor = corridor; Path = path; PathFrom = pathFrom;
            Ax = ax; Az = az; Bx = bx; Bz = bz; BandFrom = bandFrom; BandTo = bandTo; Half = half;
            Length = double.IsNaN(length) ? Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)) : length;
            double r = half + RapidSurface.BankReach + 4;
            MinX = Math.Min(ax, bx) - r; MaxX = Math.Max(ax, bx) + r;
            MinZ = Math.Min(az, bz) - r; MaxZ = Math.Max(az, bz) + r;
            if (path != null)
                for (double s = pathFrom; s <= pathFrom + Length + 4; s += 4)
                {
                    var p = path.PointAtAlong(Math.Min(s, pathFrom + Length));
                    MinX = Math.Min(MinX, p.X - r); MaxX = Math.Max(MaxX, p.X + r);
                    MinZ = Math.Min(MinZ, p.Z - r); MaxZ = Math.Max(MaxZ, p.Z + r);
                }
        }

        /// <summary>(x, z) in the rapid's frame: blocks along from A (may be outside 0..Length) and signed blocks across (left positive).</summary>
        public (double along, double side) FrameSigned(double x, double z)
        {
            if (Path != null)
            {
                var (s, d) = Path.Project(x, z);
                return (s - PathFrom, d);
            }
            double dx = Bx - Ax, dz = Bz - Az, len = Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-9) return (0, 0);
            double ux = dx / len, uz = dz / len, px = x - Ax, pz = z - Az;
            return (px * ux + pz * uz, -px * uz + pz * ux);
        }

        /// <summary>(x, z) in the rapid's frame with the unsigned distance across, and the rapid's length.</summary>
        public (double along, double side, double length) Frame(double x, double z)
        {
            var (a, s) = FrameSigned(x, z);
            return (a, Math.Abs(s), Length);
        }

        /// <summary>Rows covered by the rock grid: the band only (rocks fade in from 0 at its ends).</summary>
        public double RocksFrom => BandFrom;
        public double RocksTo => BandTo;

        /// <summary>Half-width of the guaranteed open lane.</summary>
        public double LaneHalf => Corridor?.Lane ?? RiverFeatures.Rivers.RapidCorridor.LaneHalf(Half);

        RiverFeatures.Rivers.RapidRocks.Rock[,] rocks;
        readonly object rocksLock = new object();

        /// <summary>The rapid's rock grid (RapidRocks.Place), built once per zone from the world seed and the zone's position.</summary>
        public RiverFeatures.Rivers.RapidRocks.Rock[,] Rocks(long worldSeed)
        {
            lock (rocksLock)
            {
                if (rocks != null) return rocks;
                long ax = (long)Math.Round(Ax), az = (long)Math.Round(Az);
                long seed = worldSeed * 1000003L + ax * 73856093L + az * 19349663L;
                double target = 0.30 + 0.10 * RiverFeatures.Rivers.RiverNet.Hash01(worldSeed, ax, az, 1301);
                double band = RocksTo - RocksFrom;
                int length = Math.Max(1, (int)Math.Ceiling(band));
                var cor = Corridor; double from = RocksFrom;
                double fadeIn = Math.Min(BandFrom, band / 3), fadeOut = Math.Min(Length - BandTo, band / 3);
                rocks = RiverFeatures.Rivers.RapidRocks.Place(length, (int)Math.Ceiling(Half), seed, target,
                    cor == null ? null : row => cor.Centre(from + row + 0.5), cor?.Bias ?? 0, LaneHalf, fadeIn, fadeOut);
                return rocks;
            }
        }
    }

    /// <summary>Rapids of the regions Rivers has built this session (re-registered when a region is rebuilt, like DeltaZones).</summary>
    public static class RapidZones
    {
        static readonly ConcurrentDictionary<(long, long), RapidZone> zones = new ConcurrentDictionary<(long, long), RapidZone>();

        public static void Add(double keyX, double keyZ, RapidZone z) => zones[((long)Math.Round(keyX), (long)Math.Round(keyZ))] = z;

        public static void Clear() => zones.Clear();

        public static int Count => zones.Count;

        public static List<RapidZone> Near(double minX, double minZ, double maxX, double maxZ)
        {
            List<RapidZone> list = null;
            foreach (var z in zones.Values)
                if (z.MaxX >= minX && z.MinX <= maxX && z.MaxZ >= minZ && z.MinZ <= maxZ) (list ??= new List<RapidZone>()).Add(z);
            return list;
        }
    }

    /// <summary>
    /// 1.1 (RapidsEnabled): the look of a rapid. Under water in the band (and half of each ramp), scattered rocks from the
    /// zone's grid (RapidRocks, about a third of the area, never in the open lane along the axis): bars where the bed's top block
    /// becomes cracked rock or gravel of the local rock, and small boulders of cracked rock up to the water surface (one block
    /// may poke out); on the dry banks within
    /// <see cref="BankReach"/> blocks of the channel, a sparse scatter of loose boulders and stones. Block codes are the game's
    /// own (survival blocktypes/stone: crackedrock.json "crackedrock-{rock}" (no cobblestone: a player-made block), gravel.json "gravel-{rock}",
    /// looseboulders.json and loosestones.json "-{rock}-free"); a code the game does not have is skipped. Heights are never
    /// changed and water only where a boulder stands; columns near structures or lakes, or already edited, are left alone.
    /// </summary>
    public static class RapidSurface
    {
        public const double BankReach = 4;
        public enum Bed { None, Cracked, Gravel, Boulder }
        public enum Loose { None, Boulders, Stones }

        /// <summary>
        /// Phase 2.2a: what an underwater column of the rapid gets, from the zone's rock grid (RapidRocks): nothing (most of
        /// it, and always the open lane along the axis), a cracked-rock or gravel bar on the bed (hb = hash 0..1), or a boulder.
        /// <paramref name="side"/> is signed (RapidZone.FrameSigned).
        /// </summary>
        public static Bed DecideBed(double along, double side, RapidZone z, RiverFeatures.Rivers.RapidRocks.Rock[,] grid, double hb)
        {
            if (grid == null) return Bed.None;
            int row = (int)Math.Floor(along - z.RocksFrom);
            int half = (grid.GetLength(1) - 1) / 2;
            int col = (int)Math.Round(side) + half;
            if (row < 0 || row >= grid.GetLength(0) || col < 0 || col >= grid.GetLength(1)) return Bed.None;
            return grid[row, col] switch
            {
                RiverFeatures.Rivers.RapidRocks.Rock.Boulder => Bed.Boulder,
                RiverFeatures.Rivers.RapidRocks.Rock.Bar => hb < 0.6 ? Bed.Cracked : Bed.Gravel,
                _ => Bed.None,
            };
        }

        /// <summary>
        /// Top block of a boulder on a bed at <paramref name="h"/> under water whose top block is <paramref name="waterTop"/>:
        /// the water surface, or one above it when hp &lt; 0.5 (at most one block pokes out). -1 when the water is deeper than
        /// RapidRocks.MaxBoulder blocks (a pillar, not a boulder: the column gets a bar instead).
        /// </summary>
        public static int BoulderTop(int h, int waterTop, double hp)
        {
            if (h >= waterTop || waterTop - h > RiverFeatures.Rivers.RapidRocks.MaxBoulder) return -1;
            return waterTop + (hp < 0.5 ? 1 : 0);
        }

        /// <summary>Loose rock on a dry bank column: within BankReach of the channel edge, along the band, sparse (hl = hash 0..1).</summary>
        public static Loose DecideLoose(double along, double side, RapidZone z, int h, int sea, double hl)
        {
            double edge = side - z.Half;
            if (along < z.BandFrom || along > z.BandTo || edge < -1 || edge > BankReach || h < sea - 1 || h > sea + 6) return Loose.None;
            if (hl < 0.04) return Loose.Boulders;
            if (hl < 0.14) return Loose.Stones;
            return Loose.None;
        }

        public static void Apply(ChunkCtx c)
        {
            if (RapidZones.Count == 0 || c.Blocks == null) return;
            const int N = ChunkCtx.Size;
            var near = RapidZones.Near(c.BaseX, c.BaseZ, c.BaseX + N - 1, c.BaseZ + N - 1);
            if (near == null) return;
            int sea = c.Cfg.SeaLevel;
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int i = z * N + x;
                    if (c.Touched[i] || c.NearLake[i] || c.Excl.NearStructure[i]) continue;
                    int h = c.Heights.Raw(x, z);
                    if (h < 1) continue;
                    int wx = c.BaseX + x, wz = c.BaseZ + z;
                    int waterTop = c.Excl.WaterTopAt(x, z);
                    foreach (var zone in near)
                    {
                        var (along, side, _) = zone.Frame(wx + 0.5, wz + 0.5);
                        if (waterTop >= 0)
                        {
                            if (h >= waterTop) break;
                            if (along < zone.RocksFrom - 1 || along > zone.RocksTo + 1 || side > zone.Half + 2) continue;
                            var (_, signed) = zone.FrameSigned(wx + 0.5, wz + 0.5);
                            var bed = DecideBed(along, signed, zone, zone.Rocks(c.Seed), WaterRules.Hash01(c.Seed, wx, wz, 131));
                            if (bed == Bed.None) break;
                            if (!LooseTop(c, wx, h, wz)) break;
                            string rock = Rock(c, wx, h, wz);
                            int top = bed == Bed.Boulder ? BoulderTop(h, waterTop, WaterRules.Hash01(c.Seed, wx, wz, 137)) : -1;
                            if (bed == Bed.Boulder && top < 0) bed = Bed.Cracked;
                            int id = bed == Bed.Gravel ? First(c.Blocks, "gravel-" + rock, "gravel-granite")
                                : bed == Bed.Boulder ? First(c.Blocks, "crackedrock-" + rock, "crackedrock-granite")
                                : First(c.Blocks, "crackedrock-" + rock, "crackedrock-granite", "gravel-" + rock, "gravel-granite");
                            if (id <= 0) break;
                            c.Set(wx, h, wz, id);
                            if (bed == Bed.Boulder)
                            {
                                // The boulder fills the water above the bed up to the surface (Commit clears the fluid layer
                                // under a solid block) and pokes one block out only where that block is open air.
                                for (int y = h + 1; y <= Math.Min(top, waterTop); y++) c.Set(wx, y, wz, id);
                                if (top > waterTop)
                                {
                                    Block over;
                                    try { over = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, top, wz), BlockLayersAccess.Solid); } catch (Exception) { over = null; }
                                    if (over != null && over.BlockId == 0) c.Set(wx, top, wz, id);
                                }
                            }
                            c.Touched[i] = true;
                            c.Stats.RapidColumns++;
                            break;
                        }
                        else
                        {
                            var loose = DecideLoose(along, side, zone, h, sea, WaterRules.Hash01(c.Seed, wx, wz, 133));
                            if (loose == Loose.None) continue;
                            if (!LooseTop(c, wx, h, wz)) break;
                            Block above;
                            try { above = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h + 1, wz), BlockLayersAccess.Solid); } catch (Exception) { break; }
                            bool free = above == null || above.BlockId == 0 || c.ClearPlantAt(wx, h + 1, wz);
                            if (!free) break;
                            string rock = Rock(c, wx, h, wz);
                            int id = loose == Loose.Boulders ? First(c.Blocks, "looseboulders-" + rock + "-free") : First(c.Blocks, "loosestones-" + rock + "-free");
                            if (id <= 0) break;
                            c.Set(wx, h + 1, wz, id);
                            c.Touched[i] = true;
                            c.Stats.RapidColumns++;
                            break;
                        }
                    }
                }
        }

        /// <summary>The column's top is natural loose ground or stone (not wood, metal, ice, a placed block...).</summary>
        static bool LooseTop(ChunkCtx c, int wx, int h, int wz)
        {
            Block top;
            try { top = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h, wz), BlockLayersAccess.Solid); } catch (Exception) { return false; }
            var mat = top?.BlockMaterial ?? EnumBlockMaterial.Air;
            return mat == EnumBlockMaterial.Soil || mat == EnumBlockMaterial.Sand || mat == EnumBlockMaterial.Gravel || mat == EnumBlockMaterial.Stone;
        }

        static string Rock(ChunkCtx c, int wx, int h, int wz)
        {
            string rock = LakePass.RockBelow(c, wx, h, wz);
            return string.IsNullOrEmpty(rock) ? "granite" : rock;
        }

        static int First(BlockCodes b, params string[] codes)
        {
            foreach (var code in codes) { int id = b.IdOf(code, false); if (id > 0) return id; }
            return 0;
        }
    }
}
