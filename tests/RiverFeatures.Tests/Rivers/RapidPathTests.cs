using System;
using System.Collections.Generic;
using OpenTK.Mathematics;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// Rapids, channel first: the rapid follows the centre line Rivers carves (RapidPath: its jittered segments), for the bed
    /// (Layer B, DryChannels) and the rocks (Layer C, RapidZone / RapidSurface) alike.
    /// </summary>
    public class RapidPathTests
    {
        /// <summary>A node like Rivers builds it: 3 segments, inner points pushed sideways by up to 40 blocks.</summary>
        static List<P2> Jittered(long seed, double len = 250)
        {
            var s = new P2(100, 100); var e = new P2(100 + len * 0.6, 100 + len * 0.8);
            var dir = (e - s).Normalized(); var perp = new P2(-dir.Z, dir.X);
            var pts = new List<P2> { s };
            for (int i = 1; i < 3; i++)
                pts.Add(s + (e - s) * (i / 3.0) + perp * (-40 + 80 * RiverNet.Hash01(seed, i, 7, 1)));
            pts.Add(e);
            return pts;
        }

        [Fact]
        public void StraightPath_MatchesTheAxis_LeftIsPositive()
        {
            var p = new RapidPath(new List<P2> { new P2(0, 0), new P2(0, 100) });
            var (a, s) = p.Project(-5, 40);
            Assert.Equal(40, a, 9);
            Assert.Equal(5, s, 9);
            Assert.Equal(-5, p.Project(5, 40).side, 9);
        }

        [Fact]
        public void Side_FollowsTheBends_AndIsContinuousAcrossJoins()
        {
            for (long seed = 1; seed <= 20; seed++)
            {
                var pts = Jittered(seed);
                var p = new RapidPath(pts);
                // On the carved line itself the side is 0, wherever the line bends.
                for (int i = 0; i < pts.Count - 1; i++)
                    for (double t = 0; t <= 1; t += 0.1)
                        Assert.Equal(0, p.Side(pts[i].X + (pts[i + 1].X - pts[i].X) * t, pts[i].Z + (pts[i + 1].Z - pts[i].Z) * t), 6);
                // Neighbouring columns never differ by more than one block across, along a whole field around the path.
                for (int x = 60; x <= 320; x += 1)
                    for (int z = 60; z <= 340; z += 1)
                    {
                        double s0 = p.Side(x + 0.5, z + 0.5);
                        if (Math.Abs(s0) > 40) continue;
                        Assert.True(Math.Abs(p.Side(x + 1.5, z + 0.5) - s0) <= 1 + 1e-9, $"seed {seed} at {x},{z}");
                        Assert.True(Math.Abs(p.Side(x + 0.5, z + 1.5) - s0) <= 1 + 1e-9, $"seed {seed} at {x},{z}");
                    }
            }
        }

        [Fact]
        public void OffsetPath_GivesTheSameFrame_InWorldCoordinates()
        {
            var local = new RapidPath(Jittered(3));
            var world = local.Offset(new P2(32768, -65536));
            var (a0, s0) = local.Project(150.5, 180.5);
            var (a1, s1) = world.Project(150.5 + 32768, 180.5 - 65536);
            Assert.Equal(a0, a1, 6);
            Assert.Equal(s0, s1, 6);
        }

        static (RapidZone zone, RapidCorridor cor) Zone(long seed, double half, RapidPath path)
        {
            double aAlong = 60, rin = 12, band = 56, rout = 12;
            var cor = RapidCorridor.Make(half, rin, rin + band, 2, RiverNet.Hash01(seed, 1, 2, 3), RiverNet.Hash01(seed, 4, 5, 6), 0.4);
            var a = path.PointAtAlong(aAlong); var b = path.PointAtAlong(aAlong + rin + band + rout);
            return (new RapidZone(a.X, a.Z, b.X, b.Z, rin, rin + band, half, cor, path, aAlong, rin + band + rout), cor);
        }

        /// <summary>The lane in the WORLD: no rock lands in it, whatever chunk asks, on a bending river and at maximum density.</summary>
        [Fact]
        public void World_LaneColumns_NeverGetRocks()
        {
            for (long seed = 1; seed <= 12; seed++)
                foreach (double half in new[] { 8.0, 14, 22 })
                {
                    var path = new RapidPath(Jittered(seed));
                    var (zone, cor) = Zone(seed, half, path);
                    var grid = zone.Rocks(seed);
                    int laneCols = 0, rocks = 0;
                    for (int x = (int)zone.MinX; x <= (int)zone.MaxX; x++)
                        for (int z = (int)zone.MinZ; z <= (int)zone.MaxZ; z++)
                        {
                            var (along, side) = zone.FrameSigned(x + 0.5, z + 0.5);
                            if (along < zone.BandFrom || along > zone.BandTo || Math.Abs(side) > half) continue;
                            var bed = RapidSurface.DecideBed(along, side, zone, grid, 0.5);
                            if (bed != RapidSurface.Bed.None) rocks++;
                            if (Math.Abs(side - cor.Centre(along)) <= cor.Lane)
                            {
                                laneCols++;
                                Assert.Equal(RapidSurface.Bed.None, bed);
                            }
                        }
                    Assert.True(laneCols > 0);
                    if (half >= 14) Assert.True(rocks > 0);
                }
        }

        /// <summary>Two chunk passes (two zone objects, as after a region rebuild) give every column the same answer.</summary>
        [Fact]
        public void SameColumn_SameAnswer_WhicheverChunkAsks()
        {
            var path = new RapidPath(Jittered(5));
            var (z1, _) = Zone(5, 14, path);
            var (z2, _) = Zone(5, 14, path.Offset(new P2(0, 0)));
            var g1 = z1.Rocks(77); var g2 = z2.Rocks(77);
            for (int x = (int)z1.MinX; x <= (int)z1.MaxX; x++)
                foreach (int z in new[] { 159, 160, 191, 192 })            // columns on both sides of chunk borders
                {
                    var f1 = z1.FrameSigned(x + 0.5, z + 0.5); var f2 = z2.FrameSigned(x + 0.5, z + 0.5);
                    Assert.Equal(f1, f2);
                    Assert.Equal(RapidSurface.DecideBed(f1.along, f1.side, z1, g1, 0.3), RapidSurface.DecideBed(f2.along, f2.side, z2, g2, 0.3));
                }
        }

        /// <summary>
        /// Layer B in world columns around a bending river: the bed (band cap + corridor groove, Rivers' arithmetic) stays
        /// under the water and no two neighbouring columns differ by more than one block, through ramps, band and the
        /// stretches past the ramps where the cap rises back to Rivers' own depth.
        /// </summary>
        [Fact]
        public void World_Bed_StaysUnderWater_AndHasNoStepOverOneBlock()
        {
            const int sea = 138, boost = 8, above = 182;
            for (long seed = 1; seed <= 10; seed++)
                foreach (double half in new[] { 8.0, 14, 22 })
                {
                    var pts = Jittered(seed);
                    var path = new RapidPath(pts);
                    double aAlong = 60, rin = 12, band = 56, rout = 12;
                    var cor = RapidCorridor.Make(half, rin, rin + band, 2, RiverNet.Hash01(seed, 1, 2, 3), RiverNet.Hash01(seed, 4, 5, 6), 0.4);
                    var info = new DryChannels.Info
                    {
                        Band = true, Cap = Rapids.BedCap(boost, above, 1), Path = path, Corridor = cor, CorridorFrom = aAlong, BankPerBlock = 1.0 / above,
                        Start = new Vector2d(pts[0].X, pts[0].Z), End = new Vector2d(pts[^1].X, pts[^1].Z),
                        BandFrom = aAlong + rin, BandTo = aAlong + rin + band,
                        RateIn = Rapids.RisePerBlock(rin, above), RateOut = Rapids.RisePerBlock(rout, above),
                    };
                    // Rivers' own depth in mid-channel (well above the cap): the capped value is what decides the bed.
                    double rivers = 30.0 / above;
                    int Top(int x, int z)
                    {
                        var p = new Vector2d(x + 0.5, z + 0.5);
                        double cap = DryChannels.CapAt(info, p) + DryChannels.CorridorGroove(info, p);
                        return Rapids.BedTop(Math.Min(rivers, cap), sea, boost, above);
                    }
                    for (int x = 60; x <= 320; x++)
                        for (int z = 60; z <= 340; z++)
                        {
                            if (Math.Abs(path.Side(x + 0.5, z + 0.5)) > half) continue;
                            int t = Top(x, z);
                            Assert.True(t <= sea - 2, $"bed {t} at {x},{z}");
                            Assert.InRange(Math.Abs(t - Top(x + 1, z)), 0, 1);
                            Assert.InRange(Math.Abs(t - Top(x, z + 1)), 0, 1);
                        }
                }
        }

        [Fact]
        public void Plan_KeepsTheEndMargin_SoTheBedMeetsTheRiverInsideTheNode()
        {
            var o = new RapidOptions { Chance = 1 };
            var net = new List<NetNode>();
            var at = new P2(1000, 1000);
            for (int i = 0; i < 12; i++) { var e = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = e, Parent = i - 1, StartSize = 14, EndSize = 14 }); at = e; }
            for (long seed = 1; seed <= 30; seed++)
                foreach (var r in Rapids.Plan(net, RiverNet.Classify(net), o, i => 0.2, null, null, (i, salt) => RiverNet.Hash01(seed, i, 3, salt)))
                {
                    double a = r.BandFrom - r.RampIn, b = r.BandTo + r.RampOut;
                    Assert.True(a >= o.EndMargin - 1e-9);
                    Assert.True(b <= net[r.Node].Length - o.EndMargin + 1e-9);
                    // Past the ramps the cap rises at MaxRise until Rivers' depth (up to ~28 blocks at size 50, cap ~10).
                    Assert.True((o.EndMargin + r.RampIn) * Rapids.MaxRise >= 18 || r.RampIn > 16);
                }
        }
    }
}
