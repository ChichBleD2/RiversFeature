using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.3.0-dev.2: open-sea protection (CoastGuard) for headwater lakes, second outlets, braids, oxbows, traces and delta arms.</summary>
    public class CoastGuardTests
    {
        const double Depth = 2;   // DeltaShoreDepth

        /// <summary>Sea (5 blocks of water) where <paramref name="sea"/> holds, else land <paramref name="rise"/> blocks above the sea.</summary>
        static Func<P2, double> Shore(Func<P2, bool> sea, double rise = 10) => q => sea(q) ? 5 : -rise;

        static List<P2> Line(P2 a, P2 b, double step = 20)
        {
            var pts = new List<P2>();
            double len = (b - a).Length; int n = Math.Max(1, (int)Math.Ceiling(len / step));
            for (int i = 0; i <= n; i++) pts.Add(a + (b - a) * (i / (double)n));
            return pts;
        }

        // ---------- the sea test ----------

        [Fact]
        public void FirstSea_FindsTheFirstPointWhoseBandReachesTheSea()
        {
            var shore = Shore(q => q.Z >= 100);
            var line = Line(new P2(0, -200), new P2(0, 200));
            // Centre line: the sea starts at z = 100, 300 blocks along.
            Assert.InRange(CoastGuard.FirstSeaOnLine(line, shore, Depth), 300 - CoastGuard.Step, 300 + 1e-6);
            // A band of 40 blocks reaches it about 40 blocks earlier.
            Assert.InRange(CoastGuard.FirstSea(line, 40, shore, Depth), 260 - CoastGuard.Step, 260 + 1e-6);
            // A line parallel to the coast, 60 blocks inland: land for a 40-block band, sea for an 80-block one.
            var along = Line(new P2(-300, 40), new P2(300, 40));
            Assert.True(CoastGuard.OnLand(along, 40, shore, Depth));
            Assert.False(CoastGuard.OnLand(along, 80, shore, Depth));
        }

        [Fact]
        public void NoOceanMap_MeansNoSeaTest()
        {
            var line = Line(new P2(0, 0), new P2(0, 500));
            Assert.True(CoastGuard.OnLand(line, 100, null, Depth));
            Assert.True(CoastGuard.InlandOk(line, 10, 24, null, Depth));
            Assert.Equal(CoastGuard.Refusal.None, CoastGuard.DeltaArm(line, 10, 12, null, Depth, new P2(0, 0), 4, 64));
            Assert.True(double.IsPositiveInfinity(CoastGuard.RiverReachesSea(line, null, 24, null, Depth)));
        }

        [Fact]
        public void InlandWaterIsNotSea_OnlyTheOceanMapMarksTheSea()
        {
            // An inland lake or river is land for the ocean map (no submerged land): ShoreWater = 0 - rise < DeltaShoreDepth.
            Assert.True(RiverNet.ShoreWater(0, 0) < Depth);
            Assert.True(RiverNet.ShoreWater(0, 3) < Depth);
            Assert.True(RiverNet.ShoreWater(10, 0) >= Depth);   // open sea: 10 blocks of submerged land, no rise
        }

        [Fact]
        public void InlandChannels_CannotStartInTheSea_RunIntoIt_OrCutACoastalStrip()
        {
            // Starts in the sea.
            var shore = Shore(q => q.Z < 0);
            Assert.False(CoastGuard.InlandOk(Line(new P2(0, -10), new P2(0, 300)), 4, 24, shore, Depth));
            // Runs out into the sea.
            Assert.False(CoastGuard.InlandOk(Line(new P2(0, 300), new P2(0, 20)), 4, 24, shore, Depth));
            // Keeps clear: half-width + clearance of land all along.
            Assert.True(CoastGuard.InlandOk(Line(new P2(0, 300), new P2(0, 40)), 4, 24, shore, Depth));

            // A coastal strip 40 blocks wide between two seas (|x| >= 20 is sea): a channel along it cuts it.
            var strip = Shore(q => Math.Abs(q.X) >= 20);
            var through = Line(new P2(0, 0), new P2(0, 400));
            Assert.False(CoastGuard.InlandOk(through, 4, 24, strip, Depth));
            Assert.False(CoastGuard.InlandOk(through, 4, 0, strip, Depth) && CoastGuard.InlandOk(through, 24, 0, strip, Depth));
            // The same channel on a wide landmass is fine.
            var wide = Shore(q => Math.Abs(q.X) >= 200);
            Assert.True(CoastGuard.InlandOk(through, 4, 24, wide, Depth));
        }

        [Fact]
        public void LandRun_MeasuresClearlyDryGroundBetweenTwoPoints()
        {
            // A promontory 10 blocks high between x = 100 and x = 300.
            Func<P2, double> shore = q => q.X >= 100 && q.X <= 300 ? -10 : 5;
            Assert.InRange(CoastGuard.LandRun(new P2(0, 0), new P2(400, 0), shore, 4), 190, 210);
            // A low beach (1 block above the sea) is not a barrier.
            Func<P2, double> beach = q => q.X >= 100 && q.X <= 300 ? -1 : 5;
            Assert.Equal(0, CoastGuard.LandRun(new P2(0, 0), new P2(400, 0), beach, 4));
        }

        [Fact]
        public void RiverReachesSea_IsWhereTheRiversBandFirstTouchesTheSea()
        {
            var shore = Shore(q => q.Z >= 300);
            var line = Line(new P2(0, 0), new P2(0, 400), 100);
            var sizes = line.Select(_ => 10f).ToList();
            double at = CoastGuard.RiverReachesSea(line, sizes, 24, shore, Depth);
            Assert.InRange(at, 300 - 34 - CoastGuard.Step, 300 - 34 + CoastGuard.Step);
            Assert.True(double.IsPositiveInfinity(CoastGuard.RiverReachesSea(line, sizes, 24, Shore(q => false), Depth)));
        }

        // ---------- delta arms ----------

        [Fact]
        public void DeltaArm_ReachesTheSeaAtItsOwnMouth()
        {
            // A straight, low coast (sea at z < 300, land rising 1 block in 100): arms straight out and oblique are fine.
            Func<P2, double> coast = q => q.Z < 300 ? 5 : -(q.Z - 300) * 0.01;
            var riverCoast = new P2(5000, 300);
            foreach (double deg in new[] { 0.0, 30, 60 })
            {
                var dir = new P2(0, -1).Rotated(deg);
                var apex = new P2(5000, 500);
                var arm = Line(apex, apex + dir * (200 / Math.Cos(deg * Math.PI / 180) + 24), 8);
                Assert.Equal(CoastGuard.Refusal.None, CoastGuard.DeltaArm(arm, 10, 12, coast, Depth, riverCoast, 4, 2 * (10 + 24)));
            }
        }

        [Fact]
        public void DeltaArm_AlongANarrowStripOrBehindAPromontory_IsRefused()
        {
            // The river runs out along a narrow peninsula (40 blocks wide: sea on both sides from z = 0 to z = 700, open sea at z < 0).
            Func<P2, double> spit = q => q.Z < 0 || (q.Z < 700 && Math.Abs(q.X - 5000) >= 20) ? 5 : -10;
            var arm = Line(new P2(5000, 650), new P2(5000, -24), 8);
            Assert.Equal(CoastGuard.Refusal.Early, CoastGuard.DeltaArm(arm, 10, 12, spit, Depth, new P2(5000, 0), 4, 68));

            // The river meets the sea in a bay west of x = 4900; an arm runs east over a high headland to another sea at x >= 5400.
            Func<P2, double> headland = q => (q.X < 4900 && q.Z < 300) || q.X >= 5400 ? 5 : -10;
            var east = Line(new P2(5000, 500), new P2(5424, 380), 8);
            Assert.Equal(CoastGuard.Refusal.OtherSea, CoastGuard.DeltaArm(east, 10, 12, headland, Depth, new P2(4900, 290), 4, 68));
        }

        static List<NetNode> River()
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 6; i++) { var end = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = 40, EndSize = 38 }); at = end; }
            return net;
        }

        static readonly DeltaOptions Opt = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 4, MinLength = 150, MaxLength = 260 };

        static Func<List<P2>, float, P2, bool> Guard(Func<P2, double> shore)
            => (pts, size, riverCoast) => CoastGuard.DeltaArm(pts, size, 12, shore, Depth, riverCoast, 4, 2 * (size + 24)) == CoastGuard.Refusal.None;

        [Fact]
        public void CoastDelta_KeepsItsArmsOnAPlainCoast()
        {
            var net = River(); var h = RiverNet.Classify(net);
            Func<P2, double> coast = q => q.Z < 300 ? 5 : -(q.Z - 300) * 0.01;
            int with = 0, without = 0;
            for (int s = 0; s < 100; s++)
            {
                Func<int, double> rnd = salt => RiverNet.Hash01(s, 21, 22, salt);
                without += RiverNet.CoastDelta(net, h, 0, 50, Opt, coast, Depth, null, rnd, out _, out _, out _, 24).Count;
                with += RiverNet.CoastDelta(net, h, 0, 50, Opt, coast, Depth, null, rnd, out _, out _, out _, 24, coastOk: Guard(coast)).Count;
            }
            Assert.True(without > 0);
            Assert.True(with >= 0.9 * without, with + " of " + without + " arms kept on a plain coast");
        }

        [Fact]
        public void CoastDelta_OnANarrowPeninsula_CutsNoArmThroughItsSides()
        {
            // The river runs north to south down a 200-block peninsula (sea at |x - 5000| >= 100 below z = 1200, open sea at z < 300).
            var net = River(); var h = RiverNet.Classify(net);
            Func<P2, double> spit = q => q.Z < 300 || (q.Z < 1200 && Math.Abs(q.X - 5000) >= 100) ? 5 : -10;
            int unguarded = 0, guarded = 0, refusals = 0;
            for (int s = 0; s < 100; s++)
            {
                Func<int, double> rnd = salt => RiverNet.Hash01(s, 31, 32, salt);
                var raw = RiverNet.CoastDelta(net, h, 0, 50, Opt, spit, Depth, null, rnd, out _, out _, out _, 24);
                unguarded += raw.Count(c => Math.Abs(c.Start.X - 5000) >= 100 && c.Start.Z >= 300);   // out through the side
                var ch = RiverNet.CoastDelta(net, h, 0, 50, Opt, spit, Depth, null, rnd, out _, out _, out _, 24,
                    why: w => { if (w == DeltaOutcome.ArmCoast) refusals++; }, coastOk: Guard(spit));
                guarded += ch.Count(c => Math.Abs(c.Start.X - 5000) >= 100 && c.Start.Z >= 300);
                foreach (var c in ch)
                    Assert.True(CoastGuard.InlandOk(Line(c.End, c.End + (c.Start - c.End) * 0.5, 8), 0, 0, spit, Depth));
            }
            Assert.True(unguarded > 0, "the test must produce side cuts without the guard");
            Assert.Equal(0, guarded);
            Assert.True(refusals > 0);
        }

        // ---------- braids ----------

        [Fact]
        public void Braids_KeepCoastClearanceFromTheSea()
        {
            var line = new List<P2>(); var sizes = new List<float>();
            for (double x = 0; x <= 6000; x += 50) { line.Add(new P2(1000 + x, 1000)); sizes.Add(8); }
            var shore = Shore(q => q.Z < 1000 - 40 && q.X < 4000);   // the sea 40 blocks off the south bank for the first 3000 blocks
            var o = new HierarchyConfig().BraidNet(1);
            o.CoastOk = (pts, size) => CoastGuard.InlandOk(pts, size, 24, shore, Depth);
            var stats = new BraidNetStats();
            var sets = BraidNet.PlanLine(line, sizes, 0, 0, o, null, null, null, (p, e) => 0.0, salt => RiverNet.Hash01(3, 4, 5, salt), r => stats.Add(r));
            Assert.NotEmpty(sets);
            foreach (var b in sets)
                foreach (var c in b.Channels)
                    Assert.True(CoastGuard.InlandOk(c.Points, c.HalfWidths.Max(), 24, shore, Depth));
            Assert.True(stats[BraidNetStats.Reason.Coast] > 0, stats.ToString());

            var none = new HierarchyConfig().BraidNet(1);
            none.CoastOk = (pts, size) => false;
            var st2 = new BraidNetStats();
            Assert.Empty(BraidNet.PlanLine(line, sizes, 0, 0, none, null, null, null, (p, e) => 0.0, salt => RiverNet.Hash01(3, 4, 5, salt), r => st2.Add(r)));
            Assert.True(st2[BraidNetStats.Reason.Coast] > 0);
        }

        // ---------- headwater lakes: second outlets ----------

        static List<P2> Sinuous(P2 from, double length, long seed, double offset = 70)
        {
            var pts = new List<P2> { from };
            double done = 0; int node = 0;
            while (done < length - 1e-9)
            {
                double len = Math.Min(250, length - done);
                var a = from + new P2(0, done); var b = from + new P2(0, done + len);
                for (int i = 1; i <= 5; i++)
                {
                    var p = a + (b - a) * (i / 5.0);
                    if (i < 5) p += new P2(-offset + 2 * offset * RiverNet.Hash01(seed, node, i, 7), 0);
                    pts.Add(p);
                }
                done += len; node++;
            }
            return pts;
        }

        static Func<int, double> Rnd(long seed) => salt => RiverNet.Hash01(seed, 11, 13, salt);

        [Fact]
        public void SecondOutlet_NeverReachesTheSea_AndRejoinsAboveTheRiversCoast()
        {
            var o = new HeadwaterLakeOptions();
            // The sea lies 140 blocks east of the river and below z = 1000 + 560 (the river's mouth).
            var shore = Shore(q => q.X > 1140 || q.Z > 1560);
            int found = 0, coastRefused = 0;
            for (long seed = 1; seed <= 80; seed++)
            {
                var start = new P2(1000, 1000);
                var lake = LakeShapes.Procedural(start, new P2(0, -1), 7, 36, Rnd(seed));
                var main = Sinuous(start, 1400, seed);
                var sizes = BraidNet.ArcOf(main).Select(s => (float)(7 + 7 * s / 1400)).ToList();
                double limit = CoastGuard.RiverReachesSea(main, sizes, 24, shore, Depth);
                Assert.False(double.IsPositiveInfinity(limit));
                var arm = HeadwaterLakes.PlanArm(lake, start, main, sizes, 7, o, Rnd(seed * 31 + 1), null, null, null, out var why,
                    w => { if (w == ArmOutcome.Coast) coastRefused++; },
                    (pts, size) => CoastGuard.InlandOk(pts, size, 24, shore, Depth), limit);
                if (arm == null) continue;
                found++;
                Assert.True(CoastGuard.InlandOk(arm.Points, arm.Size, 24, shore, Depth), "seed " + seed + ": the arm comes within 24 blocks of the sea");
                Assert.True(arm.RejoinAlong < limit, "seed " + seed + ": rejoins at " + arm.RejoinAlong + ", the river reaches the sea band at " + limit);
            }
            Assert.True(found > 0, "some arms still fit on the inland side");
            Assert.True(coastRefused > 0, "the sea side was refused at least once");
        }

        [Fact]
        public void SecondOutlet_WithTheSeaRightBelowTheLake_IsRefusedAsCoast()
        {
            var o = new HeadwaterLakeOptions();
            var start = new P2(1000, 1000);
            var lake = LakeShapes.Procedural(start, new P2(0, -1), 7, 36, Rnd(5));
            var main = Sinuous(start, 1400, 5);
            var sizes = main.Select(_ => 10f).ToList();
            // The river reaches the sea band 100 blocks below the lake, before ArmMinLength (160).
            var arm = HeadwaterLakes.PlanArm(lake, start, main, sizes, 7, o, Rnd(9), null, null, null, out var why, null, null, 100);
            Assert.Null(arm);
            Assert.Equal(ArmOutcome.Coast, why);
            // A guard that refuses everything: no arm, and attempts that got that far are counted as Coast.
            int coast = 0;
            for (long seed = 1; seed <= 30; seed++)
            {
                var m = Sinuous(start, 1400, seed);
                Assert.Null(HeadwaterLakes.PlanArm(lake, start, m, m.Select(_ => 10f).ToList(), 7, o, Rnd(seed), null, null, null, out why,
                    w => { if (w == ArmOutcome.Coast) coast++; }, (p, s) => false));
            }
            Assert.True(coast > 0);
        }

        // ---------- config ----------

        [Fact]
        public void Config_CoastClearance_DefaultsClampsAndUpgrades()
        {
            var c = new HierarchyConfig();
            Assert.Equal(24, c.CoastClearance);
            var bad = new HierarchyConfig { CoastClearance = 999 }; bad.Sanitize();
            Assert.Equal(200, bad.CoastClearance);
            var neg = new HierarchyConfig { CoastClearance = -5 }; neg.Sanitize();
            Assert.Equal(0, neg.CoastClearance);
            var nan = new HierarchyConfig { CoastClearance = double.NaN }; nan.Sanitize();
            Assert.Equal(24, nan.CoastClearance);

            var old = Newtonsoft.Json.JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\": 15, \"HeadwaterLakeChance\": 0.5}");
            Assert.True(old.Migrate());
            Assert.Equal(16, old.ConfigVersion);
            Assert.Equal(HierarchyConfig.CurrentVersion, old.ConfigVersion);
            Assert.Equal(24, old.CoastClearance);
            Assert.Equal(0.5, old.HeadwaterLakeChance);

            Assert.True(SettingsSheet.Rivers.ContainsKey(nameof(HierarchyConfig.CoastClearance)));
            Assert.Equal("River network", SettingsDraft.RiversGroup(nameof(HierarchyConfig.CoastClearance)));
        }
    }
}
