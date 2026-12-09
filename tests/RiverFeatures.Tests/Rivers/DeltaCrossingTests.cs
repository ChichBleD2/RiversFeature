using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.20 (-4399,30793): delta arms never cut across another river or a tributary in an X.</summary>
    public class DeltaCrossingTests
    {
        static List<NetNode> River()
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 6; i++) { var end = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = 40, EndSize = 40 }); at = end; }
            return net;
        }

        static double Ocean(P2 q) => q.Z < 300 ? 255 : 0;

        static DeltaOptions Opts() => new DeltaOptions { Chance = 1, MinLength = 200, MaxLength = 200, SpreadDegrees = 45, SmallShare = 0, ShallowShare = 0, BraidedShare = 0, ArmGap = 12 };

        static List<Channel> Plan(List<NetNode> net, Func<List<P2>, float, bool> crosses, int s = 3)
            => RiverNet.CoastDelta(net, RiverNet.Classify(net), 0, 50, Opts(), Ocean, 30, null, salt => RiverNet.Hash01(s, 3, 5, salt),
                out _, out _, out _, crosses: crosses);

        static bool Crosses(Channel c, LakeShapes.Obstacle o)
        {
            // Segment c.End -> c.Start against o.A -> o.B: an X when they intersect.
            static double Cr(P2 a, P2 b, P2 p) => P2.Cross(b - a, p - a);
            return Math.Sign(Cr(c.End, c.Start, o.A)) != Math.Sign(Cr(c.End, c.Start, o.B)) && Math.Sign(Cr(o.A, o.B, c.End)) != Math.Sign(Cr(o.A, o.B, c.Start));
        }

        [Fact]
        public void WithoutTheGuard_AnArmCrossesTheOtherRiver_WithItNoneDoes()
        {
            // Another river runs across the delta fan, parallel to the coast, 80 blocks inland of it.
            var other = new LakeShapes.Obstacle(new P2(4500, 380), new P2(5500, 380), 10, 10);
            var net = River();
            var before = Plan(net, null);
            Assert.Contains(before, c => Crosses(c, other));          // the X the map showed

            var obs = RiverNet.DeltaObstacles(net, RiverNet.Classify(net), 0, new[] { other });
            var after = Plan(net, (pts, size) => RiverNet.CrossesOther(pts, size, obs, pts[0], 8, 40 + 12));
            Assert.DoesNotContain(after, c => Crosses(c, other));
        }

        [Fact]
        public void KeptArms_KeepLandFromAnotherRiverOnOneSide()
        {
            // A river coming in from the side, through the + side of the fan only.
            var other = new LakeShapes.Obstacle(new P2(5600, 650), new P2(5090, 330), 8, 8);
            var net = River();
            var obs = RiverNet.DeltaObstacles(net, RiverNet.Classify(net), 0, new[] { other });
            for (int s = 1; s <= 10; s++)
            {
                var arms = Plan(net, (pts, size) => RiverNet.CrossesOther(pts, size, obs, pts[0], 8, 52), s);
                foreach (var c in arms)
                {
                    Assert.False(Crosses(c, other));
                    var path = new List<P2> { c.End, c.Start };
                    Assert.False(RiverNet.CrossesOther(path, c.Size, new[] { other }, c.End, 8, 0));
                }
            }
        }

        [Fact]
        public void OwnTributary_IsAnObstacle_TheStemIsNot()
        {
            var net = River();
            // A tributary leaving the stem upstream of the apex and running seaward across the fan, parallel to the coast near it.
            net.Add(new NetNode { Start = net[2].End, End = new P2(4900, 420), Parent = 2, StartSize = 12, EndSize = 12 });
            net.Add(new NetNode { Start = new P2(4900, 420), End = new P2(5300, 400), Parent = 6, StartSize = 12, EndSize = 12 });
            var h = RiverNet.Classify(net);
            var obs = RiverNet.DeltaObstacles(net, h, 0, null);
            Assert.NotEmpty(obs);
            Assert.All(obs, o => Assert.True(o.Own));
            Assert.All(obs, o => Assert.True((o.B - o.A).Length <= 16 + 1e-9));
            Assert.Equal(5300, obs[^1].B.X, 6);
            var trib = new LakeShapes.Obstacle(net[7].Start, net[7].End, 12, 12);
            Assert.Contains(Plan(net, null), c => Crosses(c, trib));   // unguarded: an X
            var arms = Plan(net, (pts, size) => RiverNet.CrossesOther(pts, size, obs, pts[0], 8, 52));
            Assert.DoesNotContain(arms, c => Crosses(c, trib));
        }

        [Fact]
        public void OtherRiversOwnEntries_AreDropped()
        {
            var net = River();
            var mine = new LakeShapes.Obstacle(new P2(0, 0), new P2(10, 0), 5, 5, Own: true);
            var theirs = new LakeShapes.Obstacle(new P2(0, 50), new P2(10, 50), 5, 5);
            var obs = RiverNet.DeltaObstacles(net, RiverNet.Classify(net), 0, new[] { mine, theirs });
            Assert.Equal(new[] { theirs }, obs);
        }

        [Fact]
        public void CrossesOther_TrueForAnX_FalseWithLandBetween()
        {
            var o = new[] { new LakeShapes.Obstacle(new P2(0, -100), new P2(0, 100), 6, 6) };
            Assert.True(RiverNet.CrossesOther(new List<P2> { new P2(-100, 0), new P2(100, 0) }, 6, o, new P2(-100, 0), 8, 0));
            Assert.False(RiverNet.CrossesOther(new List<P2> { new P2(30, -100), new P2(30, 100) }, 6, o, new P2(30, -100), 8, 0));
            Assert.True(RiverNet.CrossesOther(new List<P2> { new P2(18, -100), new P2(18, 100) }, 6, o, new P2(18, -100), 8, 0));   // 6 blocks of land < 8
        }
    }
}
