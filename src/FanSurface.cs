using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Vintagestory.API.Common;

namespace RiverFeatures
{
    /// <summary>One alluvial fan as the chunk pass sees it, in WORLD coordinates: apex, downstream direction, radius and half-angle.</summary>
    public sealed class FanZone
    {
        public double Ax, Az, Fx, Fz, Radius, HalfAngle;
        public double MinX, MinZ, MaxX, MaxZ;

        public FanZone(double ax, double az, double fx, double fz, double radius, double halfAngleDeg)
        {
            double l = Math.Sqrt(fx * fx + fz * fz);
            Ax = ax; Az = az; Fx = l > 1e-9 ? fx / l : 1; Fz = l > 1e-9 ? fz / l : 0;
            Radius = Math.Max(1, radius); HalfAngle = Math.Clamp(halfAngleDeg, 5, 90);
            double r = Radius * FanSurface.MaxRim + 2;
            MinX = ax - r; MaxX = ax + r; MinZ = az - r; MaxZ = az + r;
        }
    }

    /// <summary>Fans of the regions Rivers has built this session (re-registered when a region is rebuilt, like RapidZones).</summary>
    public static class FanZones
    {
        static readonly ConcurrentDictionary<(long, long), FanZone> zones = new ConcurrentDictionary<(long, long), FanZone>();

        public static void Add(FanZone z) => zones[((long)Math.Round(z.Ax), (long)Math.Round(z.Az))] = z;

        public static void Clear() => zones.Clear();

        public static int Count => zones.Count;

        public static List<FanZone> Near(double minX, double minZ, double maxX, double maxZ)
        {
            List<FanZone> list = null;
            foreach (var z in zones.Values)
                if (z.MaxX >= minX && z.MinX <= maxX && z.MaxZ >= minZ && z.MinZ <= maxZ) (list ??= new List<FanZone>()).Add(z);
            return list;
        }
    }

    /// <summary>
    /// 1.1 (FansEnabled): the look of an alluvial fan. On DRY land columns inside the fan's cone (around the downstream
    /// direction, out to a noisy rim, not a circle), the top block becomes gravel of the local rock near the apex, then sand,
    /// then the ground is left as it is; in the upper third a sparse scatter of loose boulders and stones. Block codes are the
    /// game's own ("gravel-{rock}", "sand-{rock}", "looseboulders-{rock}-free", "loosestones-{rock}-free"); a code the game
    /// does not have is skipped. Water columns, columns near structures or lakes and columns already edited are left alone,
    /// heights are never changed, and every decision is a pure function of the world column, so chunk borders match.
    /// (The optional low mound of the plan is not done: heights stay Rivers' and the landform's.)
    /// </summary>
    public static class FanSurface
    {
        public enum Surface { None, Gravel, Sand }
        public enum Loose { None, Boulders, Stones }

        /// <summary>Largest rim factor (the rim wanders between 0.75 and MaxRim times the radius).</summary>
        public const double MaxRim = 1.1;

        /// <summary>Rim factor in the direction <paramref name="angleDeg"/>: smooth value noise over the angle, 0.75..MaxRim.</summary>
        public static double Rim(FanZone z, long seed, double angleDeg) => 0.75 + (MaxRim - 0.75) * Wobble(z, seed, (angleDeg + 180) / 15.0, 141);

        /// <summary>Smooth value noise in [0, 1) along <paramref name="f"/> (one lattice step per unit), per fan.</summary>
        static double Wobble(FanZone z, long seed, double f, int salt)
        {
            int i = (int)Math.Floor(f);
            double t = f - i; t = t * t * (3 - 2 * t);
            long kx = (long)Math.Round(z.Ax), kz = (long)Math.Round(z.Az);
            double a = WaterRules.Hash01(seed, (int)kx + i, (int)kz, salt), b = WaterRules.Hash01(seed, (int)kx + i + 1, (int)kz, salt);
            return a + (b - a) * t;
        }

        /// <summary>
        /// The cone at world column (wx, wz): its distance share from the apex (0 at the apex, 1 at the rim; NaN outside the
        /// cone) and the surface it gets. Pure.
        /// </summary>
        public static Surface Decide(FanZone z, long seed, int wx, int wz, out double share)
        {
            share = double.NaN;
            double dx = wx + 0.5 - z.Ax, dz = wz + 0.5 - z.Az, d = Math.Sqrt(dx * dx + dz * dz);
            if (d < 1e-9) { share = 0; return Surface.Gravel; }
            double cos = (dx * z.Fx + dz * z.Fz) / d, sin = (dz * z.Fx - dx * z.Fz) / d;
            double ang = Math.Atan2(sin, cos) * 180 / Math.PI;
            double edgeNoise = WaterRules.Hash01(seed, wx, wz, 143);
            // The cone's sides wander too (0.8..1 of the half-angle along the distance), so the edge is not a clean wedge.
            if (d > 4 && Math.Abs(ang) > z.HalfAngle * (0.8 + 0.2 * Wobble(z, seed, d / 12.0 + (ang > 0 ? 0 : 50), 145))) return Surface.None;
            share = d / (z.Radius * Rim(z, seed, ang));
            double s = share + 0.08 * (edgeNoise - 0.5);
            if (s < 0.35) return Surface.Gravel;
            if (s < 0.75) return Surface.Sand;
            return Surface.None;
        }

        /// <summary>Loose rock on a cone column: only in the upper third, sparse (hl = hash 0..1).</summary>
        public static Loose DecideLoose(double share, double hl)
        {
            if (double.IsNaN(share) || share > 0.33) return Loose.None;
            if (hl < 0.03) return Loose.Boulders;
            if (hl < 0.10) return Loose.Stones;
            return Loose.None;
        }

        public static void Apply(ChunkCtx c)
        {
            if (FanZones.Count == 0 || c.Blocks == null) return;
            const int N = ChunkCtx.Size;
            var near = FanZones.Near(c.BaseX, c.BaseZ, c.BaseX + N - 1, c.BaseZ + N - 1);
            if (near == null) return;
            int sea = c.Cfg.SeaLevel;
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int i = z * N + x;
                    if (c.Touched[i] || c.NearLake[i] || c.Excl.NearStructure[i] || c.Excl.WaterTopAt(x, z) >= 0) continue;
                    int h = c.Heights.Raw(x, z);
                    if (h < sea) continue;                                     // dry land only, never a wet channel
                    int wx = c.BaseX + x, wz = c.BaseZ + z;
                    foreach (var zone in near)
                    {
                        var surf = Decide(zone, c.Seed, wx, wz, out double share);
                        if (surf == Surface.None) continue;
                        Block top;
                        try { top = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h, wz), BlockLayersAccess.Solid); } catch (Exception) { break; }
                        var mat = top?.BlockMaterial ?? EnumBlockMaterial.Air;
                        if (mat != EnumBlockMaterial.Soil && mat != EnumBlockMaterial.Sand && mat != EnumBlockMaterial.Gravel) break;
                        string rock = LakePass.RockBelow(c, wx, h, wz);
                        if (string.IsNullOrEmpty(rock)) rock = "granite";
                        int id = surf == Surface.Gravel ? First(c.Blocks, "gravel-" + rock, "gravel-granite") : First(c.Blocks, "sand-" + rock, "sand-granite");
                        if (id <= 0) break;
                        c.ClearPlantAt(wx, h + 1, wz);
                        c.Set(wx, h, wz, id);
                        var loose = DecideLoose(share, WaterRules.Hash01(c.Seed, wx, wz, 147));
                        if (loose != Loose.None)
                        {
                            Block above;
                            try { above = c.Ba.GetBlock(new Vintagestory.API.MathTools.BlockPos(wx, h + 1, wz), BlockLayersAccess.Solid); } catch (Exception) { above = null; }
                            bool free = above == null || above.BlockId == 0 || PlantLayerLoose(above);
                            int lid = loose == Loose.Boulders ? First(c.Blocks, "looseboulders-" + rock + "-free") : First(c.Blocks, "loosestones-" + rock + "-free");
                            if (free && lid > 0) c.Set(wx, h + 1, wz, lid);
                        }
                        c.Touched[i] = true;
                        c.Stats.FanColumns++;
                        break;
                    }
                }
        }

        static bool PlantLayerLoose(Block b) => PlantLayer.IsLoose(b.BlockId, b.BlockMaterial == EnumBlockMaterial.Plant, b.Replaceable);

        static int First(BlockCodes b, params string[] codes)
        {
            foreach (var code in codes) { int id = b.IdOf(code, false); if (id > 0) return id; }
            return 0;
        }
    }
}
