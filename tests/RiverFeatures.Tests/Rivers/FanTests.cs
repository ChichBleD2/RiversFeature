using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1: alluvial fans (Fans.FindApex / Distributaries / Plan, FanSurface cone, config keys).</summary>
    public class FanTests
    {
        /// <summary>Ground rising upstream (+Z) from <paramref name="breakZ"/> at <paramref name="up"/> blocks per block, flat below it.</summary>
        static Func<P2, double> Break(double breakZ, double up = 0.12, double down = 0) =>
            p => p.Z < breakZ ? 140 + (p.Z - breakZ) * down : 140 + (p.Z - breakZ) * up;

        static List<P2> Line(double len = 400) => new List<P2> { new P2(0, 0), new P2(0, len) };   // downstream end first

        [Fact]
        public void Apex_IsAtTheSlopeBreak_FlowingDownstream()
        {
            var o = new FanOptions();
            Assert.True(Fans.FindApex(Line(), o, Break(200), out var apex, out var flow, out double up, out double down, out _));
            Assert.InRange(apex.Z, 200 - o.Step - 1e-9, 200 + o.Step + 1e-9);
            Assert.Equal(0, apex.X, 9);
            Assert.Equal(-1, flow.Z, 9);
            Assert.True(up >= o.MinUpSlope && down <= o.MaxDownSlope);
        }

        [Fact]
        public void NoApex_WithoutASlopeBreak()
        {
            var o = new FanOptions();
            Assert.False(Fans.FindApex(Line(), o, p => 140, out _, out _, out _, out _, out string why));
            Assert.Equal("up", why);                                            // flat everywhere
            Assert.False(Fans.FindApex(Line(), o, p => 140 + p.Z * 0.1, out _, out _, out _, out _, out why));
            Assert.Equal("down", why);                                          // steep everywhere: no plain below
            Assert.False(Fans.FindApex(Line(), o, p => double.NaN, out _, out _, out _, out _, out why));
            Assert.Equal("terrain", why);
            Assert.False(Fans.FindApex(Line(120), o, Break(60), out _, out _, out _, out _, out why));
            Assert.Equal("short", why);
        }

        [Fact]
        public void Apex_FollowsTheCarvedPath()
        {
            // A bent path: the break lies on its second leg, off the straight start-end line.
            var path = new List<P2> { new P2(0, 0), new P2(40, 150), new P2(0, 400) };
            Assert.True(Fans.FindApex(path, new FanOptions(), Break(250), out var apex, out _, out _, out _, out _));
            double dist = double.MaxValue;
            for (int i = 0; i < path.Count - 1; i++) dist = Math.Min(dist, RiverNet.DistToSegment(apex, path[i], path[i + 1]));
            Assert.True(dist < 1e-6);
            Assert.True(apex.X > 5);
        }

        [Fact]
        public void Distributaries_SpreadWithinTheAngles_NeverAlongTheStream()
        {
            var o = new FanOptions();
            var apex = new P2(500, 500); var flow = new P2(0, -1);
            for (int count = o.MinChannels; count <= o.MaxChannels; count++)
                foreach (double spread in new[] { o.MinSpread, o.MaxSpread })
                {
                    var ch = Fans.Distributaries(apex, flow, count, spread, 120, o, s => RiverNet.Hash01(9, count, (long)spread, s));
                    Assert.Equal(count, ch.Count);
                    var angles = new List<double>();
                    foreach (var c in ch)
                    {
                        Assert.Equal(apex, c[0]);
                        var d = c[^1] - apex;
                        Assert.InRange(d.Length, 120 * 0.8 * 0.85, 120 * 1.1);
                        double ang = Math.Atan2(d.X * flow.Z - d.Z * flow.X, d.X * flow.X + d.Z * flow.Z) * 180 / Math.PI;
                        Assert.InRange(Math.Abs(ang), o.MinAngle - 6, spread + 6);
                        angles.Add(ang);
                    }
                    angles.Sort();
                    for (int k = 1; k < angles.Count; k++) Assert.True(angles[k] - angles[k - 1] >= 10, $"count {count}: {string.Join(",", angles)}");
                }
        }

        static (List<NetNode> net, Hierarchy h) River()
        {
            // Main stem (size 20) of 4 nodes with a small tributary (size 6, 2 nodes) off node 1's upstream end.
            var net = new List<NetNode>();
            var at = new P2(1000, 1000);
            for (int i = 0; i < 4; i++) { var e = at + new P2(0, 400); net.Add(new NetNode { Start = at, End = e, Parent = i - 1, StartSize = 20, EndSize = 20 }); at = e; }
            var j = net[1].End;
            net.Add(new NetNode { Start = j, End = j + new P2(400, 0), Parent = 1, StartSize = 6, EndSize = 6 });
            net.Add(new NetNode { Start = j + new P2(400, 0), End = j + new P2(800, 0), Parent = 4, StartSize = 6, EndSize = 6 });
            return (net, RiverNet.Classify(net));
        }

        static Func<int, int, double> Rnd(long seed) => (i, salt) => RiverNet.Hash01(seed, i, 5, salt);

        /// <summary>Ground rising to the east (+X) from x = 2000: a break on the tributary tip (node 5, x 1400..1800, break at 1600).</summary>
        static double EastBreak(P2 p) => p.X < 1600 ? 140 : 140 + (p.X - 1600) * 0.1;

        [Fact]
        public void Plan_PutsFansOnTipsAtSlopeBreaks_AndCountsEveryReason()
        {
            var (net, h) = River();
            var stats = new FanStats();
            var fans = Fans.Plan(net, h, new bool[net.Count], new FanOptions { Chance = 1 }, null, EastBreak, null, null, Rnd(1), stats);
            Assert.Single(fans);
            Assert.Equal(5, fans[0].Node);
            Assert.InRange(fans[0].Apex.X, 1590, 1610);
            Assert.True(fans[0].Flow.X < -0.99);                               // downstream = back toward the stem
            Assert.InRange(fans[0].Channels.Count, 2, 4);
            Assert.Equal(stats.Nodes, stats.NotCandidate + stats.NoTerrain + stats.NoSlopeBreak + stats.UpTooFlat + stats.DownTooSteep
                + stats.NearFeature + stats.Chance + stats.Clearance + stats.Planned);
            Assert.Equal(1, stats.Planned);
            Assert.Equal(5, stats.NotCandidate);                               // the stem nodes are too wide, node 4 is not a tip
            Assert.Contains("planned 1", stats.Report());
        }

        [Fact]
        public void Plan_DryRiversAreCandidatesOnlyWhenAllowed_WideStreamsNever()
        {
            var (net, h) = River();
            var dry = new bool[net.Count]; dry[4] = true;
            var stats = new FanStats();
            Fans.Plan(net, h, dry, new FanOptions { Chance = 1, FromDryRivers = true }, null, p => 140, null, null, Rnd(1), stats);
            Assert.Equal(4, stats.NotCandidate);                               // stem nodes (wide) only
            Assert.Equal(2, stats.UpTooFlat);
        }

        [Fact]
        public void Plan_RejectsDryRivers_ByDefault()
        {
            var (net, h) = River();
            var dry = new bool[net.Count]; dry[4] = dry[5] = true;              // the tip (which has a slope break) is dry
            var stats = new FanStats();
            Assert.False(new FanOptions().FromDryRivers);
            Assert.False(new HierarchyConfig().FanFromDryRivers);
            Assert.Empty(Fans.Plan(net, h, dry, new FanOptions { Chance = 1 }, null, EastBreak, null, null, Rnd(1), stats));
            Assert.Equal(6, stats.NotCandidate);
            Assert.Equal(0, stats.Planned);
            // The same tip with water gets its fan.
            Assert.Single(Fans.Plan(net, h, new bool[net.Count], new FanOptions { Chance = 1 }, null, EastBreak, null, null, Rnd(1)));
        }

        [Fact]
        public void Disabled_PlansNothing_LooksAtNothing_AndRegistersNoZone()
        {
            var (net, h) = River();
            var cfg = new HierarchyConfig();
            Assert.False(cfg.FansEnabled);                                     // off by default
            var old = new HierarchyConfig { ConfigVersion = 10 };
            old.Migrate();
            Assert.False(old.FansEnabled);                                     // an upgrade never turns fans on
            var o = cfg.Fans();
            Assert.False(o.Enabled);
            var stats = new FanStats();
            int called = 0;
            var fans = Fans.Plan(net, h, null, o, i => { called++; return null; }, p => { called++; return EastBreak(p); }, null,
                (c, s, a) => { called++; return 100; }, (i, salt) => { called++; return 0; }, stats);
            Assert.Empty(fans);
            Assert.Equal(0, called);
            Assert.Equal(0, stats.Nodes);
            FanZones.Clear();
            Assert.Equal(0, FanZones.Count);
            Assert.Null(FanZones.Near(-1e6, -1e6, 1e6, 1e6));                 // the chunk pass would find nothing to lay
        }

        [Fact]
        public void Plan_RespectsKeepClear_Chance_AndClearance()
        {
            var (net, h) = River();
            var s1 = new FanStats();
            Assert.Empty(Fans.Plan(net, h, null, new FanOptions { Chance = 1 }, null, EastBreak, new List<P2> { new P2(1600, 1800) }, null, Rnd(1), s1));
            Assert.Equal(1, s1.NearFeature);
            var s2 = new FanStats();
            Assert.Empty(Fans.Plan(net, h, null, new FanOptions { Chance = 1e-9 }, null, EastBreak, null, null, Rnd(1), s2));
            Assert.Equal(1, s2.Chance);
            var s3 = new FanStats();
            Assert.Empty(Fans.Plan(net, h, null, new FanOptions { Chance = 1 }, null, EastBreak, null, (c, size, apex) => 0, Rnd(1), s3));
            Assert.Equal(1, s3.Clearance);
            // The clearance check never sees the join with the stream itself.
            var s4 = new FanStats();
            var seen = new List<List<P2>>();
            Fans.Plan(net, h, null, new FanOptions { Chance = 1 }, null, EastBreak, null, (c, size, apex) => { seen.Add(c); return 100; }, Rnd(1), s4);
            Assert.NotEmpty(seen);
            foreach (var c in seen) Assert.All(c, p => Assert.True((p - new P2(1600, 1800)).Length >= 6 + 2 + 12 - 10.01));
        }

        [Fact]
        public void Plan_IsDeterministic()
        {
            var (net, h) = River();
            var a = Fans.Plan(net, h, null, new FanOptions { Chance = 1 }, null, EastBreak, null, null, Rnd(4));
            var b = Fans.Plan(net, h, null, new FanOptions { Chance = 1 }, null, EastBreak, null, null, Rnd(4));
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Equal(a[i].Apex, b[i].Apex);
                Assert.Equal(a[i].Channels.Count, b[i].Channels.Count);
                for (int k = 0; k < a[i].Channels.Count; k++) Assert.Equal(a[i].Channels[k], b[i].Channels[k]);
            }
        }

        [Fact]
        public void Cone_GradesFromGravelToSand_OnlyDownstream_WithANoisyRim()
        {
            var z = new FanZone(1000, 1000, 0, -1, 150, 45);
            const long seed = 12345;
            int gravel = 0, sand = 0;
            for (int d = 1; d < 200; d++)
            {
                var s = FanSurface.Decide(z, seed, 1000, 1000 - d, out double share);
                if (d < 30) Assert.Equal(FanSurface.Surface.Gravel, s);
                if (d > 170) Assert.Equal(FanSurface.Surface.None, s);
                if (s == FanSurface.Surface.Gravel) { gravel++; Assert.True(sand == 0, "gravel after sand along one ray"); }
                if (s == FanSurface.Surface.Sand) sand++;
            }
            Assert.True(gravel > 0 && sand > 0);
            Assert.Equal(FanSurface.Surface.None, FanSurface.Decide(z, seed, 1000, 1040, out _));    // upstream of the apex
            Assert.Equal(FanSurface.Surface.None, FanSurface.Decide(z, seed, 1100, 1000, out _));    // straight across
            var rims = new HashSet<double>();
            for (int a = -40; a <= 40; a += 10) rims.Add(Math.Round(FanSurface.Rim(z, seed, a), 3));
            Assert.True(rims.Count > 3, "the rim is not a circle");
        }

        [Fact]
        public void Cone_IsAPureFunctionOfTheColumn()
        {
            var z1 = new FanZone(2000.4, 3000.2, 0.6, -0.8, 120, 40);
            var z2 = new FanZone(2000.4, 3000.2, 0.6, -0.8, 120, 40);   // another chunk's copy (region rebuilt)
            for (int x = 1950; x < 2150; x += 3)
                foreach (int zz in new[] { 2880, 2911, 2912, 2943, 2944 })     // both sides of chunk borders
                {
                    var a = FanSurface.Decide(z1, 7, x, zz, out double sa);
                    var b = FanSurface.Decide(z2, 7, x, zz, out double sb);
                    Assert.Equal(a, b);
                    Assert.Equal(sa, sb);
                }
        }

        [Fact]
        public void LooseRock_OnlyInTheUpperThird()
        {
            Assert.Equal(FanSurface.Loose.Boulders, FanSurface.DecideLoose(0.2, 0.01));
            Assert.Equal(FanSurface.Loose.Stones, FanSurface.DecideLoose(0.2, 0.05));
            Assert.Equal(FanSurface.Loose.None, FanSurface.DecideLoose(0.2, 0.5));
            Assert.Equal(FanSurface.Loose.None, FanSurface.DecideLoose(0.5, 0.01));
            Assert.Equal(FanSurface.Loose.None, FanSurface.DecideLoose(double.NaN, 0.01));
        }

        [Fact]
        public void Config_KeysMapToOptions_AndAreClamped()
        {
            var c = new HierarchyConfig { FanChance = 0.3, FanMinUpSlope = 0.1, FanMaxDownSlope = 0.01, FanKeepClear = 90, FanMaxStreamSize = 10 };
            var o = c.Fans();
            Assert.Equal(0.3, o.Chance); Assert.Equal(0.1, o.MinUpSlope); Assert.Equal(0.01, o.MaxDownSlope); Assert.Equal(90, o.KeepClear); Assert.Equal(10f, o.MaxStreamSize);
            var bad = new HierarchyConfig { FanChance = 7, FanMinUpSlope = double.NaN, FanKeepClear = -5, FanMaxStreamSize = 500 };
            bad.Sanitize();
            Assert.Equal(1, bad.FanChance); Assert.Equal(0.06, bad.FanMinUpSlope); Assert.Equal(0, bad.FanKeepClear); Assert.Equal(50, bad.FanMaxStreamSize);
            var old = new HierarchyConfig { ConfigVersion = 10 };
            Assert.True(old.Migrate());
            Assert.Equal(HierarchyConfig.CurrentVersion, old.ConfigVersion);
            Assert.Equal(0.5, old.FanChance);
            Assert.False(old.FansEnabled);
        }

        [Fact]
        public void Rffind_FindsFansByTheUsualSpellings()
        {
            Assert.Equal("fan", FeatureLog.Normalize("fans"));
            Assert.Equal("fan", FeatureLog.Normalize("alluvial-fan"));
            Assert.True(FeatureLog.Matches("fan", "fan"));
        }
    }
}
