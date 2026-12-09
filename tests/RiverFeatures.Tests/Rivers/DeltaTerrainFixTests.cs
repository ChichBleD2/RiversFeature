using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.12: delta depth clamp, seaward arms, narrower-arm retries, delta kind roll, braid hint.</summary>
    public class DeltaTerrainFixTests
    {
        // A river whose mouth node starts out at sea (z 0) and runs north; the coast is at z 300.
        static List<NetNode> River(float size)
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 8; i++)
            {
                var end = at + new P2(0, 1) * 250;
                net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = size, EndSize = size - 2 });
                at = end;
            }
            return net;
        }

        static double Ocean(P2 q) => q.Z < 300 ? 255 : 0;

        [Fact]
        public void Kind_roll_follows_the_shares()
        {
            var o = new DeltaOptions { SmallShare = 0.3, ShallowShare = 0.3 };
            Assert.Equal(DeltaKind.Small, RiverNet.RollKind(o, 0.1));
            Assert.Equal(DeltaKind.Shallow, RiverNet.RollKind(o, 0.45));
            Assert.Equal(DeltaKind.Carving, RiverNet.RollKind(o, 0.9));
        }

        [Fact]
        public void Small_deltas_on_wide_mouths_are_kept_with_narrower_arms()
        {
            var net = River(70); var h = RiverNet.Classify(net);
            int kept = 0, narrow = 0;
            for (int s = 0; s < 200; s++)
            {
                var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 4, MinLength = 120, MaxLength = 260, SmallShare = 1, ShallowShare = 0, ArmGap = 16 };
                var ch = RiverNet.CoastDelta(net, h, 0, 70, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 9, 9, salt), out _, out _, out float stem);
                if (ch.Count == 0) continue;
                kept++;
                float rolled = Math.Max(o.MinBranchSize, 70 * o.WidthShare * 0.7f);
                Assert.All(ch, c => Assert.Equal(DeltaKind.Small, c.Kind));
                Assert.All(ch, c => Assert.True(c.Size >= o.MinBranchSize - 1e-3 && c.Size <= rolled + 1e-3));
                Assert.True(stem >= ch[0].Size, "the stem stays the main arm");
                if (ch[0].Size < rolled - 1e-3) narrow++;
            }
            Assert.True(kept > 20, "small deltas kept on a wide mouth: " + kept);
            Assert.True(narrow > 0, "some fitted only with narrower arms");
        }

        [Fact]
        public void Shallow_deltas_on_wide_mouths_are_kept()
        {
            var net = River(70); var h = RiverNet.Classify(net);
            int kept = 0;
            for (int s = 0; s < 200; s++)
            {
                var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 4, MinLength = 120, MaxLength = 260, SmallShare = 0, ShallowShare = 1, ArmGap = 16 };
                var ch = RiverNet.CoastDelta(net, h, 0, 70, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 11, 11, salt), out _, out _, out _);
                if (ch.Count > 0) { kept++; Assert.All(ch, c => Assert.Equal(DeltaKind.Shallow, c.Kind)); }
            }
            Assert.True(kept > 60, "shallow deltas kept on a wide mouth: " + kept);
        }

        [Fact]
        public void Heads_seaward_rejects_a_piece_across_the_delta()
        {
            var sea = new P2(0, -1);
            Assert.True(RiverNet.HeadsSeaward(new List<P2> { new P2(0, 0), new P2(10, -40), new P2(15, -80) }, new P2(0.2, -1), sea));
            // A piece turning sideways (across the delta) or back inland.
            Assert.False(RiverNet.HeadsSeaward(new List<P2> { new P2(0, 0), new P2(0, -40), new P2(60, -45), new P2(60, -90) }, sea, sea));
            Assert.False(RiverNet.HeadsSeaward(new List<P2> { new P2(0, 0), new P2(0, -40), new P2(5, -20) }, sea, sea));
        }

        [Fact]
        public void Arm_courses_always_head_on_toward_the_sea()
        {
            var net = River(40); var h = RiverNet.Classify(net);
            int checkedArms = 0;
            for (int s = 0; s < 150; s++)
            {
                var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 6, MinLength = 120, MaxLength = 260, ArmGap = 16 };
                var ch = RiverNet.CoastDelta(net, h, 0, 50, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 4, 4, salt), out P2 apex, out _, out float stem);
                if (ch.Count == 0) continue;
                var stemDir = (net[0].Start - apex).Normalized();
                var paths = RiverNet.ArmPaths(ch, RiverNet.StemLine(net, h, 0), stem, apex, stemDir, o.ArmGap, ci => salt => RiverNet.Hash01(s, ci, 7, salt), null);
                for (int i = 0; i < ch.Count; i++)
                {
                    Assert.True(RiverNet.HeadsSeaward(paths[i], (ch[i].Start - ch[i].End).Normalized(), stemDir), "arm cuts across the delta");
                    checkedArms++;
                }
            }
            Assert.True(checkedArms > 100);
        }

        [Fact]
        public void Clamp_cap_holds_inside_and_eases_off_outside()
        {
            Assert.Equal(0.5, DryChannels.ClampCap(0.5, -3, 48));
            Assert.Equal(0.5, DryChannels.ClampCap(0.5, 0, 48));
            double prev = 0.5;
            for (double d = 2; d < 48; d += 2)
            {
                double c = DryChannels.ClampCap(0.5, d, 48);
                Assert.True(c >= prev, "the cap only rises outward");
                prev = c;
            }
            Assert.True(double.IsPositiveInfinity(DryChannels.ClampCap(0.5, 48, 48)));
        }

        [Fact]
        public void Footprint_covers_the_arms_and_stem_and_nothing_far_away()
        {
            var dc = new DryChannels.DepthClamp { Bank = 0.4 };
            dc.Add(0, 0, 0, -200, 10);       // stem from the apex to the mouth
            dc.Add(0, 0, 120, -180, 6);      // an arm
            Assert.True(dc.Outside(0, -100) <= 0);
            Assert.True(dc.Outside(60, -90) <= 0);
            Assert.True(dc.Outside(0 + 10 + DryChannels.DepthClamp.Pad + 20, -100) > 0);
            Assert.True(double.IsPositiveInfinity(dc.Outside(2000, 2000)));
            Assert.Equal(0.4, dc.CapAt(0, -100, 1, 0));
            Assert.True(double.IsPositiveInfinity(dc.CapAt(2000, 2000, 1, 0)));
            Assert.True(dc.Near(-30, -100, -500, -100, 4), "a tributary reaching into the delta");
            Assert.False(dc.Near(-900, 0, -2000, 0, 4));
            // Carving deltas: NaN bank = the full bank of MaxSize (Rivers' own max(sqrt(size) x riverDepth, baseDepth)).
            var carve = new DryChannels.DepthClamp { MaxSize = 16 };
            carve.Add(0, 0, 0, -200, 16);
            Assert.Equal(4 * 0.25, carve.CapAt(0, -100, 0.25, 0.1), 6);
        }

        [Fact]
        public void Rffind_says_why_no_braids_were_found()
        {
            Assert.Contains("BraidsEnabled", FeatureLog.NoHits("braid", false));
            Assert.Contains("OFF", FeatureLog.NoHits("braid", false));
            Assert.DoesNotContain("OFF", FeatureLog.NoHits("braid", true));
            Assert.DoesNotContain("Braids", FeatureLog.NoHits("oxbow", false));
        }
    }
}
