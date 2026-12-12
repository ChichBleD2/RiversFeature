using System;
using System.Collections.Generic;
using System.Linq;
using OpenTK.Mathematics;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1: rapids (Rapids.Plan, the band depth cap, the surface rules).</summary>
    public class RapidTests
    {
        static List<NetNode> Stem(int count, double len = 250, float size = 14)
        {
            var net = new List<NetNode>();
            var at = new P2(1000, 1000);
            for (int i = 0; i < count; i++)
            {
                var end = at + new P2(0, len);
                net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = size, EndSize = size });
                at = end;
            }
            return net;
        }

        static Func<int, int, double> Rnd(long seed) => (i, salt) => RiverNet.Hash01(seed, i, 3, salt);

        static List<Rapid> Plan(List<NetNode> net, Func<int, double> slope = null, RapidOptions o = null, long seed = 1,
            IReadOnlyList<P2> keep = null, Func<int, bool> exclude = null)
            => Rapids.Plan(net, RiverNet.Classify(net), o ?? new RapidOptions { Chance = 1 }, slope ?? (i => 0.2), keep, exclude, Rnd(seed));

        [Fact]
        public void SteepBanks_GiveRapids_UpToTheCap()
        {
            var r = Plan(Stem(12));
            Assert.InRange(r.Count, 1, 3);
        }

        [Fact]
        public void Plan_IsDeterministic()
        {
            Assert.Equal(Plan(Stem(12), seed: 9), Plan(Stem(12), seed: 9));
        }

        [Fact]
        public void Bands_AndRamps_InBounds_InsideTheirNode()
        {
            var net = Stem(12);
            var o = new RapidOptions { Chance = 1 };
            for (long seed = 1; seed <= 30; seed++)
                foreach (var r in Plan(net, o: o, seed: seed))
                {
                    Assert.InRange(r.BandTo - r.BandFrom, o.BandMin, o.BandMax);
                    Assert.InRange(r.RampIn, o.RampMin, o.RampMax);
                    Assert.InRange(r.RampOut, o.RampMin, o.RampMax);
                    Assert.True(r.BandFrom - r.RampIn >= 0);
                    Assert.True(r.BandTo + r.RampOut <= net[r.Node].Length);
                }
        }

        [Fact]
        public void Rapids_KeepClear_OfMouth_Confluences_Features_AndEachOther()
        {
            var net = Stem(12);
            int stem = net.Count;
            net.Add(new NetNode { Start = net[5].End, End = net[5].End + new P2(300, 0), Parent = 5, StartSize = 8, EndSize = 8 });
            var keep = new List<P2> { new P2(1000, 2500) };
            var o = new RapidOptions { Chance = 1, MaxPerRiver = 10 };
            for (long seed = 1; seed <= 20; seed++)
            {
                var r = Plan(net, o: o, seed: seed, keep: keep);
                foreach (var a in r)
                {
                    Assert.True(RiverNet.DistToSegment(net[0].Start, a.A, a.B) >= o.KeepClear - 1e-6);
                    Assert.True(RiverNet.DistToSegment(net[5].End, a.A, a.B) >= o.KeepClear - 1e-6);
                    Assert.True(RiverNet.DistToSegment(keep[0], a.A, a.B) >= o.KeepClear - 1e-6);
                    foreach (var b in r) if (!b.Equals(a)) Assert.True(RiverNet.DistToSegment(b.Mid, a.A, a.B) >= o.KeepClear - 1e-6);
                }
            }
        }

        [Fact]
        public void GentleOrUnknownGround_GivesNoRapids()
        {
            Assert.Empty(Plan(Stem(12), slope: i => 0.01));
            Assert.Empty(Plan(Stem(12), slope: i => double.NaN));
            Assert.Empty(Plan(Stem(12), slope: i => 5));   // beyond MaxSlope
        }

        [Fact]
        public void Narrow_Excluded_OrDisabled_GivesNoRapids()
        {
            Assert.Empty(Plan(Stem(12, size: 4)));
            Assert.Empty(Plan(Stem(12), exclude: i => true));
            Assert.Empty(Plan(Stem(12), o: new RapidOptions { Chance = 0 }));
            Assert.Empty(Plan(Stem(12), o: new RapidOptions { Chance = 1, MaxPerRiver = 0 }));
        }

        [Fact]
        public void BandCap_IsFlatInTheBand_AndRisesAtMostOneBlockPerBlock()
        {
            const int above = 146;
            double cap = 10.0 / above, rIn = Rapids.RisePerBlock(8, above), rOut = Rapids.RisePerBlock(16, above);
            Assert.Equal(cap, Rapids.BandCap(50, 40, 80, cap, rIn, rOut), 12);
            for (double s = 0; s < 120; s += 1)
            {
                double step = Math.Abs(Rapids.BandCap(s + 1, 40, 80, cap, rIn, rOut) - Rapids.BandCap(s, 40, 80, cap, rIn, rOut)) * above;
                Assert.True(step <= 1 + 1e-9);
            }
            Assert.Equal(cap + 4.0 / above, Rapids.BandCap(32, 40, 80, cap, rIn, rOut), 12);    // ramps rise half a block per block
            Assert.Equal(cap + 8.0 / above, Rapids.BandCap(96, 40, 80, cap, rIn, rOut), 12);    // 16-block ramp: half as steep
        }

        [Fact]
        public void DryChannels_BandInfo_FollowsTheNodeAxis()
        {
            var info = new DryChannels.Info { Band = true, Cap = 0.1, Start = new Vector2d(0, 0), End = new Vector2d(0, 200), BandFrom = 50, BandTo = 90, RateIn = 0.01, RateOut = 0.02 };
            Assert.Equal(0.1, DryChannels.CapAt(info, new Vector2d(5, 70)), 12);
            Assert.Equal(0.1 + 10 * 0.01, DryChannels.CapAt(info, new Vector2d(-3, 40)), 12);
            Assert.Equal(0.1 + 10 * 0.02, DryChannels.CapAt(info, new Vector2d(0, 100)), 12);
        }

        [Fact]
        public void Surface_CrackedRockInTheBand_LooseRockSparselyOnTheBanks()
        {
            var z = new RapidZone(0, 0, 0, 100, 10, 70, 8);   // ramps 0..10 and 70..100
            Assert.Equal(10, z.RocksFrom, 9);
            Assert.Equal(70, z.RocksTo, 9);
            var g = new RapidRocks.Rock[60, 17];                    // rows from along 10 (band only), centre column 8
            g[30, 11] = RapidRocks.Rock.Bar;                        // along 40, 3 to the left
            g[30, 5] = RapidRocks.Rock.Boulder;                     // along 40, 3 to the right
            g[0, 11] = RapidRocks.Rock.Bar;
            Assert.Equal(RapidSurface.Bed.Cracked, RapidSurface.DecideBed(40, 3, z, g, 0.1));
            Assert.Equal(RapidSurface.Bed.Gravel, RapidSurface.DecideBed(40, 3, z, g, 0.9));
            Assert.Equal(RapidSurface.Bed.Boulder, RapidSurface.DecideBed(40, -3, z, g, 0.1));
            Assert.Equal(RapidSurface.Bed.None, RapidSurface.DecideBed(40, 0, z, g, 0.1));    // the open lane
            Assert.Equal(RapidSurface.Bed.None, RapidSurface.DecideBed(40, 20, z, g, 0.1));   // outside the channel
            Assert.Equal(RapidSurface.Bed.None, RapidSurface.DecideBed(-5, 3, z, g, 0.1));    // before the ramp
            Assert.Equal(RapidSurface.Bed.None, RapidSurface.DecideBed(95, 3, z, g, 0.1));    // the upstream ramp: no rocks outside the band
            Assert.Equal(RapidSurface.Bed.Cracked, RapidSurface.DecideBed(10.5, 3, z, g, 0.1));
            Assert.Equal(RapidSurface.Bed.None, RapidSurface.DecideBed(8, 3, z, g, 0.1));     // the downstream ramp
            // Boulders: up to the water surface (top block 137), one may poke out; too deep water gets none.
            Assert.Equal(137, RapidSurface.BoulderTop(135, 137, 0.9));
            Assert.Equal(138, RapidSurface.BoulderTop(135, 137, 0.1));
            Assert.Equal(-1, RapidSurface.BoulderTop(133, 137, 0.1));
            Assert.Equal(-1, RapidSurface.BoulderTop(137, 137, 0.1));
            Assert.Equal(RapidSurface.Loose.Boulders, RapidSurface.DecideLoose(40, 10, z, 111, 110, 0.01));
            Assert.Equal(RapidSurface.Loose.Stones, RapidSurface.DecideLoose(40, 10, z, 111, 110, 0.1));
            Assert.Equal(RapidSurface.Loose.None, RapidSurface.DecideLoose(40, 10, z, 111, 110, 0.5));
            Assert.Equal(RapidSurface.Loose.None, RapidSurface.DecideLoose(40, 20, z, 111, 110, 0.01));   // too far from the water
            Assert.Equal(RapidSurface.Loose.None, RapidSurface.DecideLoose(40, 10, z, 130, 110, 0.01));   // high bank
        }
    }
}
