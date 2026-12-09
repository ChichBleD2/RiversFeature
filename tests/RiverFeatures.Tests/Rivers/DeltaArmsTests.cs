using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1 delta arms: arms split from the apex to both sides, keep land between them, never meet again; balanced widths.</summary>
    public class DeltaArmsTests
    {
        // A wide river whose mouth node starts out at sea (z 0) and runs north; the coast is at z 300.
        static List<NetNode> River(Func<int, P2> dir = null)
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 8; i++)
            {
                var end = at + (dir?.Invoke(i) ?? new P2(0, 1)) * 250;
                net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = 40, EndSize = 38 });
                at = end;
            }
            return net;
        }

        static double Ocean(P2 q) => q.Z < 300 ? 255 : 0;

        static double MinDist(IReadOnlyList<P2> a, IReadOnlyList<P2> b, P2 apex, double from)
        {
            double best = double.MaxValue;
            foreach (var p in a)
            {
                if ((p - apex).Length < from) continue;
                for (int k = 0; k + 1 < b.Count; k++) best = Math.Min(best, RiverNet.DistToSegment(p, b[k], b[k + 1]));
            }
            return best;
        }

        static IEnumerable<(List<Channel> ch, P2 apex, float stem, DeltaOptions o)> Deltas(int seeds, double scaleLo = 0.6, double scaleHi = 1.6)
        {
            var net = River(); var h = RiverNet.Classify(net);
            for (int s = 0; s < seeds; s++)
            {
                var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 6, MinLength = 120, MaxLength = 260, SmallShare = 0.334, ShallowShare = 0.333, ArmGap = 16 };
                double scale = scaleLo + RiverNet.Hash01(s, 3, 3, 1) * (scaleHi - scaleLo);
                var ch = RiverNet.CoastDelta(net, h, 0, 50, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 5, 5, salt), out P2 apex, out _, out float stem, 24, scale, RiverNet.Hash01(s, 6, 6, 1));
                if (ch.Count > 0) yield return (ch, apex, stem, o);
            }
        }

        [Fact]
        public void Arms_leave_the_apex_on_both_sides_at_a_real_angle()
        {
            int both = 0, n = 0;
            foreach (var (ch, apex, _, _) in Deltas(300))
            {
                n++;
                var stemDir = new P2(0, -1);
                foreach (var c in ch)
                {
                    Assert.True((c.End - apex).Length < 1e-6, "every arm forks at the apex");
                    Assert.True(c.Start.Z < 300, "every arm has its own mouth in the sea");
                    var d = (c.Start - c.End).Normalized();
                    double ang = Math.Acos(Math.Clamp(P2.Dot(d, stemDir), -1, 1)) * 180 / Math.PI;
                    Assert.InRange(ang, RiverNet.MinStemDegrees - 1e-6, RiverNet.MaxArmDegrees + 1e-6);
                }
                if (ch.Any(c => c.Start.X < 5000) && ch.Any(c => c.Start.X > 5000)) both++;
            }
            Assert.True(n > 100, "deltas made: " + n);
            Assert.True(both > n / 2, $"arms on both sides in {both} of {n}");
        }

        [Fact]
        public void Arms_keep_land_between_them_and_never_meet_again()
        {
            foreach (var (ch, apex, stem, o) in Deltas(300))
            {
                double apexDist = apex.Z - 300;
                double clearAt = RiverNet.ArmClearance(apexDist) + 8;   // the apex sits on an 8-block step
                var stemLine = new List<P2> { new P2(5000, 0), apex + new P2(0, 1000) };
                for (int i = 0; i < ch.Count; i++)
                {
                    var a = new List<P2>();
                    for (double t = 0; t <= 1.0001; t += 0.02) a.Add(ch[i].End + (ch[i].Start - ch[i].End) * t);
                    Assert.True(MinDist(a, stemLine, apex, clearAt) >= ch[i].Size + stem + o.ArmGap - 1e-6, "arm against the stem");
                    for (int j = 0; j < ch.Count; j++)
                    {
                        if (j == i) continue;
                        var b = new List<P2> { ch[j].End, ch[j].Start };
                        Assert.True(MinDist(a, b, apex, clearAt) >= ch[i].Size + ch[j].Size + o.ArmGap - 1e-6, "arms too close");
                        // Moving away from the apex the gap only grows: no arm meets another again.
                        double last = -1;
                        foreach (var p in a)
                        {
                            double d = RiverNet.DistToSegment(p, ch[j].End, ch[j].Start);
                            if ((p - apex).Length > 1 && last >= 0) Assert.True(d >= last - 1e-6 || d >= ch[i].Size + ch[j].Size + o.ArmGap, "arms converge");
                            last = d;
                        }
                    }
                }
            }
        }

        [Fact]
        public void Stem_past_the_apex_is_one_balanced_arm()
        {
            Assert.Equal(40f / (float)Math.Sqrt(4), RiverNet.DeltaStemSize(40, 10, 4, 8), 3);   // mouth / sqrt(channels)
            Assert.Equal(20f * 1.15f, RiverNet.DeltaStemSize(40, 20, 4, 8), 3);                  // never thinner than an arm
            Assert.Equal(40f, RiverNet.DeltaStemSize(40, 39, 2, 8), 3);                          // never wider than the mouth
            Assert.Equal(24f, RiverNet.DeltaStemSize(40, 12, 2, 8), 3);                          // nor than two arms
            foreach (var (ch, _, stem, _) in Deltas(200))
            {
                Assert.True(stem < 40, "the stem narrows");
                Assert.True(stem >= ch[0].Size, "and stays the main arm");
                Assert.True(stem <= 2.0 * ch[0].Size + 1e-3, $"balanced: stem {stem}, arm {ch[0].Size}");
            }
        }

        [Fact]
        public void An_arm_is_dropped_where_the_stem_bends_into_it()
        {
            // The river bends east just inland of the coast: the stem's real course runs where an east arm would go.
            var bent = River(i => i == 1 ? new P2(-0.55, 0.835).Normalized() : new P2(0, 1));
            var straight = River();
            var o = new DeltaOptions { Chance = 1, MinBranches = 4, MaxBranches = 4, MinLength = 260, MaxLength = 260, SpreadDegrees = 45 };
            for (int s = 0; s < 60; s++)
            {
                var ch = RiverNet.CoastDelta(bent, RiverNet.Classify(bent), 0, 50, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 8, 8, salt), out P2 apex, out _, out float stem);
                var line = RiverNet.StemLine(bent, RiverNet.Classify(bent), 0);
                foreach (var c in ch)
                {
                    double sin = Math.Abs(P2.Cross((c.Start - c.End).Normalized(), (line[0] - apex).Normalized()));
                    Assert.True(RiverNet.PathClear(new List<P2> { c.End, c.Start }, c.Size, line, stem, apex, o.ArmGap, sin), "arm runs into the bending stem");
                }
            }
            Assert.NotEmpty(RiverNet.CoastDelta(straight, RiverNet.Classify(straight), 0, 50, o, Ocean, 30, null, s => 0.4));
        }

        [Fact]
        public void Side_angles_keep_their_spacing_and_limit()
        {
            for (int s = 0; s < 200; s++)
            {
                int n = 1 + s % 5;
                var a = RiverNet.SideAngles(n, 22, 18, 30 + s % 40, b => RiverNet.Hash01(s, b, 1, 2));
                Assert.InRange(a.Count, 1, n);
                Assert.True(a[0] >= 22 - 1e-9);
                for (int k = 0; k < a.Count; k++) Assert.True(a[k] <= RiverNet.MaxArmDegrees + 1e-9);
                for (int k = 1; k < a.Count; k++) Assert.True(a[k] - a[k - 1] >= 18 - 1e-9, "arms on one side too close");
            }
            Assert.Equal(2, RiverNet.SideAngles(5, 22, 30, 45, _ => 0.5).Count);   // 22, 52: a third would pass the limit
            Assert.Empty(RiverNet.SideAngles(3, 70, 18, 45, _ => 0.5));             // no room beside the stem
        }

        [Fact]
        public void Meandering_arms_stay_clear_of_each_other_and_the_stem()
        {
            var net = River(); var h = RiverNet.Classify(net);
            var line = RiverNet.StemLine(net, h, 0);
            int bent = 0, total = 0;
            for (int s = 0; s < 150; s++)
            {
                var o = new DeltaOptions { Chance = 1, MinBranches = 4, MaxBranches = 6, MinLength = 200, MaxLength = 260, ArmGap = 16 };
                var ch = RiverNet.CoastDelta(net, h, 0, 50, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 9, 1, salt), out P2 apex, out _, out float stem, 24, 1.3, 0.8);
                if (ch.Count == 0) continue;
                var stemDir = (net[0].Start - apex).Normalized();
                var paths = RiverNet.ArmPaths(ch, line, stem, apex, stemDir, o.ArmGap, ci => salt => RiverNet.Hash01(s, ci, 7, salt), null);
                Assert.Equal(ch.Count, paths.Count);
                for (int i = 0; i < ch.Count; i++)
                {
                    total++;
                    if (paths[i].Count > 2) bent++;
                    Assert.Equal(ch[i].End, paths[i][0]); Assert.Equal(ch[i].Start, paths[i][^1]);
                    var di = (ch[i].Start - ch[i].End).Normalized();
                    Assert.True(RiverNet.PathClear(paths[i], ch[i].Size, line, stem, apex, o.ArmGap, Math.Abs(P2.Cross(di, stemDir))));
                    for (int j = 0; j < ch.Count; j++)
                    {
                        if (j == i) continue;
                        var dj = (ch[j].Start - ch[j].End).Normalized();
                        Assert.True(RiverNet.PathClear(paths[i], ch[i].Size, paths[j], ch[j].Size, apex, o.ArmGap, Math.Abs(P2.Cross(di, dj))), "meanders meet");
                    }
                }
            }
            Assert.True(bent > total / 3, $"most arms still meander: {bent} of {total}");
        }

        [Fact]
        public void Narrow_stem_covers_the_nodes_below_the_apex()
        {
            var net = River(); var h = RiverNet.Classify(net);
            var apex = new P2(5000, 600);   // in node 2 (500..750)
            var r = RiverNet.NarrowStem(net, h, 0, apex, 22);
            Assert.Equal(new[] { 0, 1, 2 }, r.Select(x => x.node).ToArray());
            Assert.Equal((22f, 22f), (r[0].start, r[0].end));
            Assert.Equal((22f, 22f), (r[1].start, r[1].end));
            Assert.Equal((22f, 38f), (r[2].start, r[2].end));   // the apex node widens back to the river above
            Assert.Empty(RiverNet.NarrowStem(net, h, 0, apex, 60));   // never wider
        }
    }
}
