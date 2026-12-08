using System.Collections.Generic;
using RiverFeatures.Rivers;
using Xunit;
using Rock = RiverFeatures.Rivers.RapidRocks.Rock;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>Phase 2.2a: scattered rocks instead of a cross-river barrier (RapidRocks.Place).</summary>
    public class RapidRocksTests
    {
        static IEnumerable<(int len, int half, long seed, double target)> Cases()
        {
            foreach (int len in new[] { 24, 40, 64, 96 })
                foreach (int half in new[] { 6, 9, 14, 20, 25 })
                    for (long seed = 1; seed <= 8; seed++)
                        yield return (len, half, seed, 0.30 + 0.10 * ((seed * 37) % 11) / 10.0);
        }

        [Fact]
        public void Coverage_IsWithin25To45Percent()
        {
            foreach (var (len, half, seed, target) in Cases())
            {
                var g = RapidRocks.Place(len, half, seed, target);
                int rocks = 0;
                foreach (var r in g) if (r != Rock.None) rocks++;
                double share = rocks / (double)g.Length;
                Assert.True(share >= 0.25 && share <= 0.45, $"coverage {share:0.00} at len {len}, half {half}, seed {seed}");
            }
        }

        [Fact]
        public void EveryCrossSection_KeepsAnOpenLaneAtLeast3Wide()
        {
            foreach (var (len, half, seed, target) in Cases())
            {
                var g = RapidRocks.Place(len, half, seed, target);
                for (int a = 0; a < len; a++)
                {
                    for (int s = half - RapidRocks.LaneHalf; s <= half + RapidRocks.LaneHalf; s++)
                        Assert.Equal(Rock.None, g[a, s]);
                    int run = 0, best = 0;
                    for (int s = 0; s < g.GetLength(1); s++)
                    {
                        run = g[a, s] == Rock.Boulder ? 0 : run + 1;
                        if (run > best) best = run;
                    }
                    Assert.True(best >= 3, $"row {a}: widest open run {best}");
                }
            }
        }

        [Fact]
        public void Boulders_AreSmallAndApart()
        {
            foreach (var (len, half, seed, target) in Cases())
            {
                var g = RapidRocks.Place(len, half, seed, target);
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
        public void HasBothBoulderAndBars()
        {
            var g = RapidRocks.Place(64, 14, 5, 0.35);
            int b = 0, bar = 0;
            foreach (var r in g) { if (r == Rock.Boulder) b++; if (r == Rock.Bar) bar++; }
            Assert.True(b > 0 && bar > 0);
        }

        [Fact]
        public void Place_IsDeterministic_AndSeedDependent()
        {
            var a = RapidRocks.Place(48, 12, 42, 0.35);
            var b = RapidRocks.Place(48, 12, 42, 0.35);
            var c = RapidRocks.Place(48, 12, 43, 0.35);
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
        public void EmptyOrTinyGrids_AreSafe()
        {
            Assert.Equal(0, RapidRocks.Place(0, 6, 1, 0.35).Length);
            var g = RapidRocks.Place(10, 2, 1, 0.35);   // all lane: nothing placed
            foreach (var r in g) Assert.Equal(Rock.None, r);
        }
    }
}
