using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.16: per-mouth delta outcomes (shutdown diagnostics) and the Braided delta's apex fallback.</summary>
    public class DeltaOutcomeTests
    {
        static List<NetNode> River(float size = 40)
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 6; i++) { var end = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = size, EndSize = size }); at = end; }
            return net;
        }

        static double Ocean(P2 q) => q.Z < 300 ? 255 : 0;

        static List<DeltaOutcome> Run(DeltaOptions o, System.Func<List<P2>, bool> tooHigh = null, float size = 40, double u = 0.4)
        {
            var net = River(size); var why = new List<DeltaOutcome>();
            RiverNet.CoastDelta(net, RiverNet.Classify(net), 0, 50, o, Ocean, 30, tooHigh, s => u, out _, out _, out _, 24, 1, 0.5, why.Add);
            return why;
        }

        [Fact]
        public void PlacedDelta_ReportsPlanned()
            => Assert.Equal(DeltaOutcome.Planned, Run(new DeltaOptions { Chance = 1, MinBranches = 3, MaxBranches = 3, MinLength = 200, MaxLength = 200 }).Last());

        [Fact]
        public void MissedRoll_ReportsChance()
            => Assert.Equal(new[] { DeltaOutcome.Chance }, Run(new DeltaOptions { Chance = 0.1 }, u: 0.9));

        [Fact]
        public void NarrowMouth_ReportsTooNarrow()
            => Assert.Equal(new[] { DeltaOutcome.TooNarrow }, Run(new DeltaOptions { Chance = 1, MinRiverSize = 30 }, size: 20));

        [Fact]
        public void HighGround_ReportsEveryArm_ThenNoArmFits()
        {
            var why = Run(new DeltaOptions { Chance = 1, MinBranches = 3, MaxBranches = 3, MinLength = 200, MaxLength = 200 }, pts => true);
            Assert.Contains(DeltaOutcome.ArmTooHigh, why);
            Assert.Equal(DeltaOutcome.NoArmFits, why.Last());
        }

        [Fact]
        public void BraidedDelta_FallsBackToTheUsualApex_WhenHighGroundBlocksIt()
        {
            // Every rnd is 0.4: with only the braided share the roll is Braided. Ground above z 500 counts as too high, so the
            // apex at 1.6 x 200 = 320 blocks inland fails and the usual 200 fits.
            var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 2, MinLength = 200, MaxLength = 200, SmallShare = 0, ShallowShare = 0, BraidedShare = 1 };
            var why = Run(o, pts => pts.Any(p => p.Z > 560));
            Assert.Contains(DeltaOutcome.BraidedRetry, why);
            Assert.Equal(DeltaOutcome.Planned, why.Last());
        }
    }
}
