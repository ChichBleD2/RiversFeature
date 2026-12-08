using System;
using System.Collections.Generic;
using RiverFeatures.Rivers;
using Xunit;
using Rock = RiverFeatures.Rivers.RapidRocks.Rock;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>Rapids, Layer C: scattered rocks placed after the channel, never in it (RapidRocks.Place).</summary>
    public class RapidRocksTests
    {
        static IEnumerable<(int len, int half, long seed, double target)> Cases()
        {
            foreach (int len in new[] { 24, 40, 64, 96 })
                foreach (int half in new[] { 6, 9, 14, 20, 25 })
                    for (long seed = 1; seed <= 8; seed++)
                        yield return (len, half, seed, 0.30 + 0.10 * ((seed * 37) % 11) / 10.0);
        }

        static Rock[,] Place(int len, int half, long seed, double target, Func<int, double> centre = null, int bias = 0)
            => RapidRocks.Place(len, half, seed, target, centre, bias, RapidCorridor.LaneHalf(half), Math.Min(12, len / 3.0), Math.Min(12, len / 3.0));

        static double Share(Rock[,] g)
        {
            int rocks = 0;
            foreach (var r in g) if (r != Rock.None) rocks++;
            return rocks / (double)g.Length;
        }

        [Fact]
        public void Coverage_StaysAtMost45Percent_AndIsRealOnWideRivers()
        {
            foreach (var (len, half, seed, target) in Cases())
            {
                double share = Share(Place(len, half, seed, target));
                Assert.True(share <= 0.45, $"coverage {share:0.00} at len {len}, half {half}, seed {seed}");
                if (half >= 14 && len >= 40) Assert.True(share >= 0.2, $"coverage {share:0.00} at len {len}, half {half}, seed {seed}");
            }
        }

        /// <summary>Worst case: density forced to the maximum still leaves the whole lane and its margin open in every row.</summary>
        [Fact]
        public void MaximumDensity_NeverTouchesTheChannel()
        {
            foreach (var (len, half, seed, _) in Cases())
                foreach (int bias in new[] { -1, 0, 1 })
                {
                    double lane = RapidCorridor.LaneHalf(half);
                    Func<int, double> centre = row => bias * Math.Max(0, half - lane - 4) * Math.Sin(row / 9.0) * 0.5;
                    var g = RapidRocks.Place(len, half, seed, 1.0, centre, bias, lane, 0, 0);
                    for (int a = 0; a < len; a++)
                    {
                        int run = 0, best = 0;
                        for (int s = 0; s < g.GetLength(1); s++)
                        {
                            if (RapidRocks.RockFree(s - half, centre(a), lane)) Assert.Equal(Rock.None, g[a, s]);
                            run = g[a, s] == Rock.None ? run + 1 : 0;
                            best = Math.Max(best, run);
                        }
                        Assert.True(best >= Math.Max(5, 2 * (int)Math.Floor(lane) + 1), $"row {a}: clear run {best}, lane half {lane}");
                    }
                    Assert.True(Share(g) <= 0.6 + 1e-9);
                }
        }

        [Fact]
        public void NarrowRiver_KeepsTheChannel_AndSkipsRocks()
        {
            foreach (int half in new[] { 0, 2, 4, 5 })
                foreach (var r in RapidRocks.Place(40, half, 3, 1.0, null, 0, RapidCorridor.LaneHalf(half), 0, 0)) Assert.Equal(Rock.None, r);
            Assert.True(Share(RapidRocks.Place(40, 6, 3, 1.0, null, 0, RapidCorridor.LaneHalf(6), 0, 0)) > 0);
        }

        [Fact]
        public void Ends_FadeInFromZero()
        {
            Assert.Equal(0, RapidRocks.Fade(0, 40, 10, 10));
            Assert.Equal(0, RapidRocks.Fade(39, 40, 10, 10));
            Assert.Equal(1, RapidRocks.Fade(20, 40, 10, 10));
            for (int a = 0; a < 10; a++) Assert.True(RapidRocks.Fade(a + 1, 40, 10, 10) >= RapidRocks.Fade(a, 40, 10, 10));
            int early = 0, late = 0;
            foreach (var (len, half, seed, target) in Cases())
            {
                if (half < 9 || len < 40) continue;
                var g = Place(len, half, seed, target);
                for (int s = 0; s < g.GetLength(1); s++)
                {
                    Assert.Equal(Rock.None, g[0, s]);
                    Assert.Equal(Rock.None, g[len - 1, s]);
                    for (int a = 1; a <= 4; a++) if (g[a, s] != Rock.None) early++;
                    for (int a = 8; a <= 11; a++) if (g[a, s] != Rock.None) late++;
                }
            }
            Assert.True(early < late, $"early {early}, late {late}");
        }

        [Fact]
        public void Boulders_AreSmallAndApart()
        {
            foreach (var (len, half, seed, target) in Cases())
            {
                var g = Place(len, half, seed, target);
                int L = g.GetLength(0), W = g.GetLength(1);
                var seen = new bool[L, W];
                for (int a = 0; a < L; a++)
                    for (int s = 0; s < W; s++)
                    {
                        if (g[a, s] != Rock.Boulder || seen[a, s]) continue;
                        int size = 0;
                        var st = new Stack<(int, int)>();
                        st.Push((a, s)); seen[a, s] = true;
                        while (st.Count > 0)
                        {
                            var (ca, cs) = st.Pop(); size++;
                            for (int da = -1; da <= 1; da++)
                                for (int ds = -1; ds <= 1; ds++)
                                {
                                    int na = ca + da, ns = cs + ds;
                                    if (na < 0 || ns < 0 || na >= L || ns >= W || seen[na, ns] || g[na, ns] != Rock.Boulder) continue;
                                    seen[na, ns] = true; st.Push((na, ns));
                                }
                        }
                        Assert.InRange(size, 1, RapidRocks.MaxBoulder);
                    }
            }
        }

        [Fact]
        public void HasBothBouldersAndBars()
        {
            var g = Place(64, 14, 5, 0.35);
            int b = 0, bar = 0;
            foreach (var r in g) { if (r == Rock.Boulder) b++; if (r == Rock.Bar) bar++; }
            Assert.True(b > 0 && bar > 0);
        }

        [Fact]
        public void Place_IsDeterministic_AndSeedDependent()
        {
            var a = Place(48, 12, 42, 0.35);
            var b = Place(48, 12, 42, 0.35);
            var c = Place(48, 12, 43, 0.35);
            bool same = true, differ = false;
            for (int i = 0; i < 48; i++)
                for (int s = 0; s < 25; s++)
                {
                    if (a[i, s] != b[i, s]) same = false;
                    if (a[i, s] != c[i, s]) differ = true;
                }
            Assert.True(same);
            Assert.True(differ);
        }

        [Fact]
        public void EmptyGrid_IsSafe()
        {
            Assert.Empty(RapidRocks.Place(0, 6, 1, 0.35));
            Assert.Empty(RapidRocks.Place(-3, 6, 1, 0.35));
        }
    }
}
