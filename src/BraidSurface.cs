using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Vintagestory.API.Common;

namespace RiverFeatures
{
    /// <summary>One braided reach as the chunk pass sees it: its channels (the stem reach and every side channel) in WORLD coordinates.</summary>
    public sealed class BraidZone
    {
        /// <summary>Segments with the channel they belong to (0 = the stem reach, 1.. = side channels) and the half-width.</summary>
        public readonly List<(int ch, double ax, double az, double bx, double bz, double half)> Segments = new List<(int, double, double, double, double, double)>();
        public int Channels;
        public double MinX = double.MaxValue, MinZ = double.MaxValue, MaxX = double.MinValue, MaxZ = double.MinValue;

        /// <summary>Adds one channel's polyline (world coordinates) with its half-width; returns its channel number.</summary>
        public int AddChannel(IReadOnlyList<(double x, double z)> pts, double half)
        {
            int ch = Channels++;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var (ax, az) = pts[k]; var (bx, bz) = pts[k + 1];
                Segments.Add((ch, ax, az, bx, bz, half));
                MinX = Math.Min(MinX, Math.Min(ax, bx) - half - 2); MaxX = Math.Max(MaxX, Math.Max(ax, bx) + half + 2);
                MinZ = Math.Min(MinZ, Math.Min(az, bz) - half - 2); MaxZ = Math.Max(MaxZ, Math.Max(az, bz) + half + 2);
            }
            return ch;
        }

        /// <summary>1.1.0-dev.16: one channel whose half-width varies along it (one value per point; a segment takes the wider end).</summary>
        public int AddChannel(IReadOnlyList<(double x, double z)> pts, IReadOnlyList<double> halves)
        {
            int ch = Channels++;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var (ax, az) = pts[k]; var (bx, bz) = pts[k + 1];
                double half = Math.Max(halves[Math.Min(k, halves.Count - 1)], halves[Math.Min(k + 1, halves.Count - 1)]);
                Segments.Add((ch, ax, az, bx, bz, half));
                MinX = Math.Min(MinX, Math.Min(ax, bx) - half - 2); MaxX = Math.Max(MaxX, Math.Max(ax, bx) + half + 2);
                MinZ = Math.Min(MinZ, Math.Min(az, bz) - half - 2); MaxZ = Math.Max(MaxZ, Math.Max(az, bz) + half + 2);
            }
            return ch;
        }

        /// <summary>
        /// Whether (x, z) lies on land BETWEEN two channels of this braid: the two nearest distinct channels are on opposite sides
        /// of it (directions to their nearest centre-line points at more than about 100 degrees apart) and it is outside both.
        /// <paramref name="edge"/> = blocks to the nearer channel's edge (NaN when not between).
        /// </summary>
        public bool Between(double x, double z, out double edge)
        {
            edge = double.NaN;
            int c1 = -1, c2 = -1;
            double d1 = double.PositiveInfinity, d2 = double.PositiveInfinity, e1 = 0, e2 = 0;
            double v1x = 0, v1z = 0, v2x = 0, v2z = 0;
            // Nearest point of each channel, then the best two channels.
            var bestPerCh = new (double d, double e, double vx, double vz)[Channels];
            for (int k = 0; k < Channels; k++) bestPerCh[k] = (double.PositiveInfinity, 0, 0, 0);
            foreach (var s in Segments)
            {
                double dx = s.bx - s.ax, dz = s.bz - s.az, l2 = dx * dx + dz * dz;
                double t = l2 < 1e-9 ? 0 : Math.Clamp(((x - s.ax) * dx + (z - s.az) * dz) / l2, 0, 1);
                double px = s.ax + dx * t - x, pz = s.az + dz * t - z;
                double d = Math.Sqrt(px * px + pz * pz);
                if (d < bestPerCh[s.ch].d) bestPerCh[s.ch] = (d, d - s.half, px, pz);
            }
            for (int k = 0; k < Channels; k++)
            {
                var b = bestPerCh[k];
                if (double.IsInfinity(b.d)) continue;
                if (b.e < d1) { c2 = c1; d2 = d1; e2 = e1; v2x = v1x; v2z = v1z; c1 = k; d1 = b.e; e1 = b.e; v1x = b.vx; v1z = b.vz; }
                else if (b.e < d2) { c2 = k; d2 = b.e; e2 = b.e; v2x = b.vx; v2z = b.vz; }
            }
            if (c1 < 0 || c2 < 0 || e1 < 0 || e2 < 0) return false;
            double l1 = Math.Sqrt(v1x * v1x + v1z * v1z), l2b = Math.Sqrt(v2x * v2x + v2z * v2z);
            if (l1 < 1e-9 || l2b < 1e-9) return false;
            double cos = (v1x * v2x + v1z * v2z) / (l1 * l2b);
            if (cos > -0.2) return false;
            edge = e1;
            return true;
        }
    }

    /// <summary>Braided reaches of the regions Rivers has built this session (re-registered when a region is rebuilt, like DeltaZones).</summary>
    public static class BraidZones
    {
        static readonly ConcurrentDictionary<(long, long), BraidZone> zones = new ConcurrentDictionary<(long, long), BraidZone>();

        public static void Add(double keyX, double keyZ, BraidZone z) => zones[((long)Math.Round(keyX), (long)Math.Round(keyZ))] = z;

        public static void Clear() => zones.Clear();

        public static int Count => zones.Count;

        public static List<BraidZone> Near(double minX, double minZ, double maxX, double maxZ)
        {
            List<BraidZone> list = null;
            foreach (var z in zones.Values)
                if (z.MaxX >= minX && z.MinX <= maxX && z.MaxZ >= minZ && z.MinZ <= maxZ) (list ??= new List<BraidZone>()).Add(z);
            return list;
        }
    }

    /// <summary>
    /// 1.1 (BraidsEnabled): gravel bars in braided reaches. Per own column on land between two channels of a braid, whose top
    /// is at most one block above the water (sea level - 1 .. sea + 1) and is soil, sand or gravel: the top block becomes
    /// gravel of the local rock, or sand within 1.5 blocks of a channel edge; some gravel tops above the water get very short
    /// or short grass (Plant). Heights are never changed. Columns already used
    /// by lakes, swamps or delta banks, near structures, or holding water are left alone; the columns it changes are kept
    /// from swamps.
    /// </summary>
    public static class BraidSurface
    {
        public enum Surface { None, Sand, Gravel }

        /// <summary>The pure per-column rule: edge = blocks to the nearer channel edge (NaN = not between channels), h = ground height.</summary>
        public static Surface Decide(double edge, int h, int sea)
        {
            if (double.IsNaN(edge) || edge < 0 || h < sea - 1 || h > sea + 1) return Surface.None;
            return edge <= 1.5 ? Surface.Sand : Surface.Gravel;
        }

        /// <summary>
        /// 1.1.0-dev.11: whether a bar column gets a low plant (very short or short grass): gravel bar tops above the water
        /// (h &gt;= sea; the water stands at sea - 1), at least 3 blocks from the nearer channel edge, about 30% of them by hash.
        /// Sand at the water's edge and wet columns stay bare. Pure.
        /// </summary>
        public static bool Plant(Surface s, double edge, int h, int sea, double hash)
            => s == Surface.Gravel && h >= sea && edge >= 3 && hash < 0.3;

        public static void Apply(ChunkCtx c)
        {
            if (BraidZones.Count == 0 || c.Blocks == null) return;
            const int N = ChunkCtx.Size;
            var near = BraidZones.Near(c.BaseX, c.BaseZ, c.BaseX + N - 1, c.BaseZ + N - 1);
            if (near == null) return;
            int sea = c.Cfg.SeaLevel;
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int i = z * N + x;
                    if (c.Touched[i] || c.NearLake[i] || c.Excl.NearStructure[i] || c.Excl.WaterTopAt(x, z) >= 0) continue;
                    int h = c.Heights.Raw(x, z);
                    int wx = c.BaseX + x, wz = c.BaseZ + z;
                    double edge = double.NaN;
                    foreach (var zn in near)
                        if (zn.Between(wx + 0.5, wz + 0.5, out double e) && (double.IsNaN(edge) || e < edge)) edge = e;
                    if (double.IsNaN(edge)) continue;
                    // Diagnostics: bar columns left alone because the ground is outside sea - 1 .. sea + 1.
                    if (h > sea + 1) { c.Stats.BraidTooHigh++; continue; }
                    if (h < sea - 1) { c.Stats.BraidTooLow++; continue; }
                    var surf = Decide(edge, h, sea);
                    if (surf == Surface.None) continue;
                    Block top;
                    try { top = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h, wz), BlockLayersAccess.Solid); } catch (Exception) { continue; }
                    var mat = top?.BlockMaterial ?? EnumBlockMaterial.Air;
                    if (mat != EnumBlockMaterial.Soil && mat != EnumBlockMaterial.Sand && mat != EnumBlockMaterial.Gravel) continue;
                    string rock = LakePass.RockBelow(c, wx, h, wz);
                    string r = string.IsNullOrEmpty(rock) ? "granite" : rock;
                    int id = surf == Surface.Sand ? First(c.Blocks, "sand-" + r, "sand-granite") : First(c.Blocks, "gravel-" + r, "gravel-granite");
                    if (id <= 0) continue;
                    c.ClearPlantAt(wx, h + 1, wz);
                    c.Set(wx, h, wz, id);
                    c.Touched[i] = true;
                    c.Stats.BraidColumns++;
                    if (Plant(surf, edge, h, sea, WaterRules.Hash01(c.Seed, wx, wz, 83)))
                    {
                        int pid = First(c.Blocks, WaterRules.Hash01(c.Seed, wx, wz, 84) < 0.6 ? "tallgrass-veryshort-free" : "tallgrass-short-free", "tallgrass-veryshort-free", "tallgrass-short-free");
                        if (pid > 0) { c.Set(wx, h + 1, wz, pid); c.Stats.BraidPlants++; }
                    }
                }
        }

        static int First(BlockCodes b, params string[] codes)
        {
            foreach (var code in codes) { int id = b.IdOf(code, false); if (id > 0) return id; }
            return 0;
        }
    }
}
