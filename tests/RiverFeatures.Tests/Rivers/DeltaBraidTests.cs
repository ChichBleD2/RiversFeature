using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.11: braids on delta reaches (Braids.PlanOnDeltaLine), pure planner, and their config keys.</summary>
    public class DeltaBraidTests
    {
        const float Size = 12f;
        static readonly List<(P2 a, P2 b, float size)> None = new List<(P2, P2, float)>();

        /// <summary>A straight arm, sea end at (0, 0), running +Z for <paramref name="len"/> blocks, points every 32 blocks.</summary>
        static List<P2> Arm(double len = 420)
        {
            var l = new List<P2>();
            for (double s = 0; s < len; s += 32) l.Add(new P2(0, s));
            l.Add(new P2(0, len));
            return l;
        }

        /// <summary>A carved (jittered) arm: the straight arm with every inner point pushed sideways by a few blocks.</summary>
        static List<P2> Carved(double len = 420)
        {
            var l = Arm(len);
            for (int k = 1; k + 1 < l.Count; k++) l[k] = l[k] + new P2(k % 2 == 0 ? 3.5 : -2.5, 0);
            return l;
        }

        static Func<int, double> Rnd(long seed) => salt => RiverNet.Hash01(seed, 3, 5, salt);

        static DeltaBraidOptions Sure() => new DeltaBraidOptions { Chance = 1 };

        static BraidReach Plan(List<P2> line, long seed, out DeltaBraidStats.Reason reason, DeltaBraidOptions o = null, float size = Size,
            List<(P2 a, P2 b, float size)> others = null, Func<List<P2>, bool> ground = null, Func<List<P2>, float, double> clear = null,
            double seaKeep = 48, double apexKeep = 48, Func<IReadOnlyList<P2>, double, double> slope = null)
            => Braids.PlanOnDeltaLine(line, size, seaKeep, apexKeep, o ?? Sure(), others ?? None, ground, clear, Rnd(seed), out reason, slope);

        static List<BraidReach> Many(List<P2> line, Func<long, BraidReach> plan)
        {
            var list = new List<BraidReach>();
            for (long seed = 1; seed <= 30; seed++) { var b = plan(seed); if (b != null) list.Add(b); }
            return list;
        }

        [Fact]
        public void LongArm_GetsABraid_WithOneOrTwoSideChannels()
        {
            var all = Many(Arm(), s => Plan(Arm(), s, out _));
            Assert.NotEmpty(all);
            foreach (var b in all)
            {
                Assert.InRange(b.Channels.Count, 1, 2);
                Assert.Equal(b.Count - 1, b.Channels.Count);
                Assert.True(b.SubSize >= new DeltaBraidOptions().MinSubSize);
            }
        }

        [Fact]
        public void SideChannels_StartAndEnd_OnTheCarvedLine()
        {
            var line = Carved();
            var all = Many(line, s => Plan(line, s, out _));
            Assert.NotEmpty(all);
            foreach (var b in all)
            {
                Assert.True(Braids.DistToPolyline(b.Reach[0], line) < 1e-6);
                Assert.True(Braids.DistToPolyline(b.Reach[^1], line) < 1e-6);
                foreach (var ch in b.Channels)
                {
                    Assert.Equal(b.Reach[0], ch[0]);
                    Assert.Equal(b.Reach[^1], ch[^1]);
                }
                // The reach itself follows the carved line: every reach point lies on it.
                foreach (var p in b.Reach) Assert.True(Braids.DistToPolyline(p, line) < 1e-6);
            }
        }

        [Fact]
        public void Reach_KeepsClearOfTheSeaEndAndTheApex()
        {
            var line = Arm();
            foreach (var b in Many(line, s => Plan(line, s, out _, seaKeep: 60, apexKeep: 80)))
            {
                Assert.True(b.Reach[0].Z >= 60 - 1e-6);
                Assert.True(b.Reach[^1].Z <= 420 - 80 + 1e-6);
            }
        }

        [Fact]
        public void LandGaps_Hold_BetweenTheArmAndSideChannels_AndBetweenSideChannels()
        {
            var line = Arm();
            var o = Sure();
            int checkedBraids = 0;
            foreach (var b in Many(line, s => Plan(line, s, out _)))
            {
                double gap = b.SubSize + o.GapMargin, ramp = o.EndZone * 2 * Size;
                foreach (var ch in b.Channels)
                    foreach (var p in Braids.Dense(ch, 4))
                    {
                        if ((p - b.Reach[0]).Length < ramp || (p - b.Reach[^1]).Length < ramp) continue;
                        Assert.True(Braids.DistToPolyline(p, line) - Size - b.SubSize >= gap - 1e-6);
                        foreach (var other in b.Channels)
                            if (!ReferenceEquals(other, ch)) Assert.True(Braids.DistToPolyline(p, other) - 2 * b.SubSize >= gap - 1e-6);
                    }
                checkedBraids++;
            }
            Assert.True(checkedBraids > 0);
        }

        [Fact]
        public void NeighbourArmOnOneSide_PutsTheSideChannelsOnTheOtherSide()
        {
            // Another arm 50 blocks to +X along the whole reach: no room there, plenty on -X.
            var line = Arm();
            var others = new List<(P2 a, P2 b, float size)> { (new P2(50, -50), new P2(50, 500), 10f) };
            var o = Sure();
            var all = Many(line, s => Plan(line, s, out _, others: others));
            Assert.NotEmpty(all);
            foreach (var b in all)
                foreach (var ch in b.Channels)
                    foreach (var p in Braids.Dense(ch, 4))
                    {
                        if (Braids.DistToPolyline(p, line) <= Size) continue;   // still inside the arm
                        Assert.True(Math.Abs(p.X - 50) - 10 - b.SubSize >= o.Clearance - 1e-6);
                        Assert.True(p.X < 1e-6);
                    }
        }

        [Fact]
        public void ArmsCloseOnBothSides_GetNoBraid()
        {
            var line = Arm();
            var others = new List<(P2 a, P2 b, float size)> { (new P2(45, -50), new P2(45, 500), 10f), (new P2(-45, -50), new P2(-45, 500), 10f) };
            for (long seed = 1; seed <= 10; seed++)
            {
                Assert.Null(Plan(line, seed, out var reason, others: others));
                Assert.Equal(DeltaBraidStats.Reason.OtherGap, reason);
            }
        }

        [Fact]
        public void HighOrSeaGround_GetsNoBraid()
        {
            Assert.Null(Plan(Arm(), 1, out var reason, ground: pts => false));
            Assert.Equal(DeltaBraidStats.Reason.Ground, reason);
        }

        [Fact]
        public void OtherRiversTooClose_GetNoBraid()
        {
            Assert.Null(Plan(Arm(), 1, out var reason, clear: (pts, s) => 3));
            Assert.Equal(DeltaBraidStats.Reason.Clearance, reason);
        }

        [Fact]
        public void ShortArm_NarrowArm_AndChanceZero_AreRejected()
        {
            Assert.Null(Plan(Arm(150), 1, out var r1));
            Assert.Equal(DeltaBraidStats.Reason.Short, r1);
            Assert.Null(Plan(Arm(), 1, out var r2, size: 3f));
            Assert.Equal(DeltaBraidStats.Reason.Narrow, r2);
            Assert.Null(Plan(Arm(), 1, out var r3, o: new DeltaBraidOptions { Chance = 0 }));
            Assert.Equal(DeltaBraidStats.Reason.Chance, r3);
        }

        [Fact]
        public void Plan_IsDeterministic()
        {
            var line = Carved();
            for (long seed = 1; seed <= 10; seed++)
            {
                var a = Plan(line, seed, out var ra); var b = Plan(line, seed, out var rb);
                Assert.Equal(ra, rb);
                Assert.Equal(a == null, b == null);
                if (a == null) continue;
                Assert.Equal(a.Reach, b.Reach);
                for (int j = 0; j < a.Channels.Count; j++) Assert.Equal(a.Channels[j], b.Channels[j]);
            }
        }

        [Fact]
        public void SideChannelBedCap_LeavesWater_SoChannelsStayConnected()
        {
            // Rivers keeps water at sea - 1; the side channel's bed must sit below it (1 or 2 blocks of water), never at it.
            foreach (int boost in new[] { 0, 8, 12 })
                foreach (int aboveSea in new[] { 146, 256, 400 })
                    foreach (int depth in new[] { 1, 2 })
                    {
                        int sea = 110;
                        int bed = Rapids.BedTop(Rapids.BedCap(boost, aboveSea, depth), sea, boost, aboveSea);
                        Assert.Equal(sea - 1 - depth, bed);
                    }
        }

        [Fact]
        public void SteepReach_GetsNoBraid()
        {
            for (long seed = 1; seed <= 10; seed++)
            {
                Assert.Null(Plan(Arm(), seed, out var reason, slope: (pts, e) => 0.2));
                Assert.Equal(DeltaBraidStats.Reason.Slope, reason);
            }
        }

        [Fact]
        public void FlatCentre_ButSteepOnBothSides_HasNoRoom()
        {
            // The centre line (edge 0) is flat, every offset room line is steep.
            Assert.Null(Plan(Arm(), 1, out var reason, slope: (pts, e) => e > 0 ? 0.3 : 0));
            Assert.Equal(DeltaBraidStats.Reason.Room, reason);
        }

        [Fact]
        public void SteepOnOneSide_PutsSideChannelsOnTheFlatSide()
        {
            // Ground rises on +X (left of travel along +Z is -X, so +X is the -1 side): only flat lines at X < 0 count.
            var line = Arm();
            double Slope(IReadOnlyList<P2> pts, double e) => e > 0 && pts.Average(p => p.X) > 1 ? 0.3 : 0;
            var all = Many(line, s => Plan(line, s, out _, slope: Slope));
            Assert.NotEmpty(all);
            foreach (var b in all)
                foreach (var ch in b.Channels)
                    foreach (var p in ch) Assert.True(p.X < 1e-6);
        }

        [Fact]
        public void FlatDelta_StillGetsBraids()
        {
            Assert.NotEmpty(Many(Arm(), s => Plan(Arm(), s, out _, slope: (pts, e) => 0.01)));
        }

        [Fact]
        public void BarPlants_OnlyOnGravelAboveTheWater_AwayFromTheEdge()
        {
            const int sea = 110;
            Assert.True(BraidSurface.Plant(BraidSurface.Surface.Gravel, 4, sea, sea, 0.1));
            Assert.False(BraidSurface.Plant(BraidSurface.Surface.Gravel, 4, sea - 1, sea, 0.1));   // at the water level
            Assert.False(BraidSurface.Plant(BraidSurface.Surface.Gravel, 2, sea + 1, sea, 0.1));   // near the channel
            Assert.False(BraidSurface.Plant(BraidSurface.Surface.Sand, 4, sea, sea, 0.1));
            Assert.False(BraidSurface.Plant(BraidSurface.Surface.Gravel, 4, sea, sea, 0.9));      // by hash
        }

        [Fact]
        public void Stats_CountByReason()
        {
            var s = new DeltaBraidStats();
            s.Add(DeltaBraidStats.Reason.Short); s.Add(DeltaBraidStats.Reason.Short); s.Add(DeltaBraidStats.Reason.Placed);
            Assert.Equal(2, s[DeltaBraidStats.Reason.Short]);
            Assert.Contains("Short 2", s.ToString());
            Assert.Contains("Placed 1", s.ToString());
            s.Clear();
            Assert.Equal("none", s.ToString());
        }

        [Fact]
        public void ConfigKeys_ReachThePlanner_AndAreClamped()
        {
            var d = new HierarchyConfig();
            Assert.Equal(0.5, d.BraidDeltaChance);
            Assert.Equal(2, d.BraidMaxPerDelta);
            Assert.False(d.BraidMainStem);
            Assert.Equal(0.04, d.BraidDeltaMaxSlope);
            Assert.Equal(0.04, d.DeltaBraids().MaxSlope);
            var o = new HierarchyConfig { BraidDeltaChance = 0.8, BraidMaxPerDelta = 3, DeltaArmGap = 20 }.DeltaBraids();
            Assert.Equal(0.8, o.Chance);
            Assert.Equal(3, o.MaxPerDelta);
            Assert.Equal(20, o.Clearance);
            var c = new HierarchyConfig { BraidDeltaChance = double.NaN, BraidMaxPerDelta = 50 };
            c.Sanitize();
            Assert.Equal(0.5, c.BraidDeltaChance);
            Assert.Equal(9, c.BraidMaxPerDelta);
        }

        [Fact]
        public void ConfigKeys_AreWritten_AndOldFilesGetDefaults()
        {
            var o = JObject.Parse(JsonConvert.SerializeObject(new HierarchyConfig()));
            foreach (var key in new[] { "BraidDeltaChance", "BraidMaxPerDelta", "BraidMainStem" }) Assert.NotNull(o[key]);
            var old = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":12,\"BraidsEnabled\":true}");
            old.Sanitize();
            Assert.True(old.BraidsEnabled);
            Assert.Equal(0.5, old.BraidDeltaChance);
            Assert.False(old.BraidMainStem);
        }
    }
}
