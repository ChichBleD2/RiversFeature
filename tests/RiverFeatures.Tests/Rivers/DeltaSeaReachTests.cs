using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.14: deltas stop a set distance past the coast (DeltaMaxSeaReach).</summary>
    public class DeltaSeaReachTests
    {
        // A river whose mouth node starts 600 blocks out at sea (z 0) and runs north; the coast is at z 600.
        static List<NetNode> River()
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 8; i++)
            {
                var end = at + new P2(0, 1) * 250;
                net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = 40, EndSize = 38 });
                at = end;
            }
            return net;
        }

        static double Ocean(P2 q) => q.Z < 600 ? 255 : 0;

        [Fact]
        public void Sea_path_runs_from_the_coast_out_to_the_mouth()
        {
            var net = River(); var h = RiverNet.Classify(net);
            var cst = RiverNet.FindCoast(net, h, 0, Ocean, 30);
            Assert.NotNull(cst);
            var sea = RiverNet.SeaPath(net, h, 0, cst.Value.Coast);
            Assert.True(sea.Count >= 2);
            Assert.Equal(cst.Value.Coast, sea[0]);
            Assert.Equal(net[0].Start, sea[sea.Count - 1]);
            Assert.Equal(cst.Value.Coast.Z, RiverNet.PathLength(sea), 6);
            Assert.Equal(cst.Value.Coast.Z - 48, RiverNet.PointAlong(sea, 48).Z, 6);
            var off = RiverNet.PathFrom(sea, 100);
            Assert.Equal(cst.Value.Coast.Z - 100, off[0].Z, 6);
            Assert.Equal(cst.Value.Coast.Z - 100, RiverNet.PathLength(off), 6);
            Assert.Empty(RiverNet.PathFrom(sea, 5000));
        }

        [Fact]
        public void Overshoot_and_taper_never_pass_the_reach()
        {
            Assert.Equal(24, RiverNet.ArmOvershoot(48));
            Assert.Equal(16, RiverNet.ArmOvershoot(16));
            Assert.Equal(8, RiverNet.ArmOvershoot(2));
            Assert.Equal(32, RiverNet.SeaTaper(48));
            Assert.Equal(20, RiverNet.SeaTaper(20));
        }

        [Fact]
        public void Arm_ends_stay_within_the_sea_reach()
        {
            var net = River(); var h = RiverNet.Classify(net);
            foreach (double reach in new[] { 12.0, 48.0 })
            {
                int n = 0;
                for (int s = 0; s < 150; s++)
                {
                    var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 6, MinLength = 120, MaxLength = 260 };
                    var ch = RiverNet.CoastDelta(net, h, 0, 50, o, Ocean, 30, null, salt => RiverNet.Hash01(s, 2, 2, salt), out _, out _, out _, RiverNet.ArmOvershoot(reach));
                    foreach (var c in ch)
                    {
                        n++;
                        // The arm's end lies at most overshoot + one 8-block step past the coast line, measured along the arm.
                        var dir = (c.Start - c.End).Normalized();
                        double pastCoast = (600 - c.Start.Z) / Math.Max(1e-6, -dir.Z);
                        Assert.InRange(pastCoast, 0, RiverNet.ArmOvershoot(reach) + 8 + 1e-6);
                        Assert.True(pastCoast <= reach + 8 + 1e-6, "arm runs past the sea reach");
                    }
                }
                Assert.True(n > 100);
            }
        }

        [Fact]
        public void Sea_clamp_cuts_nothing_past_the_reach_and_tapers_before_it()
        {
            var net = River(); var h = RiverNet.Classify(net);
            var coast = RiverNet.FindCoast(net, h, 0, Ocean, 30).Value.Coast;
            var sea = RiverNet.SeaPath(net, h, 0, coast);
            double reach = 48, size = 40, cutAtSea = 0.1;
            var off = RiverNet.PathFrom(sea, reach + size + DryChannels.DepthClamp.Pad);
            var sc = new DryChannels.DepthClamp { Bank = cutAtSea, Ramp = RiverNet.SeaTaper(reach) };
            for (int k = 0; k + 1 < off.Count; k++) sc.Add(off[k].X, off[k].Z, off[k + 1].X, off[k + 1].Z, size);
            // Past the reach: held to the sea-level cut, also on the stem's banks.
            Assert.Equal(cutAtSea, sc.CapAt(5000, coast.Z - reach - 1, 1, 0), 6);
            Assert.Equal(cutAtSea, sc.CapAt(5000 + 30, coast.Z - 300, 1, 0), 6);
            // Within the first reach - taper blocks: untouched; in between it eases in.
            Assert.True(double.IsPositiveInfinity(sc.CapAt(5000, coast.Z - (reach - RiverNet.SeaTaper(reach)) + 1, 1, 0)));
            double mid = sc.CapAt(5000, coast.Z - (reach - RiverNet.SeaTaper(reach) / 2), 1, 0);
            Assert.True(mid > cutAtSea && !double.IsInfinity(mid));
            Assert.True(double.IsPositiveInfinity(sc.CapAt(5000, coast.Z + 10, 1, 0)), "the land part of the delta is not touched");
        }

        [Fact]
        public void Config_key_is_clamped_and_on_the_settings_page()
        {
            Assert.Equal(48, new HierarchyConfig().DeltaMaxSeaReach);
            var c = new HierarchyConfig { DeltaMaxSeaReach = 5000 };
            c.Sanitize();
            Assert.Equal(400, c.DeltaMaxSeaReach);
            var d = new SettingsDraft(new HierarchyConfig(), new TerrainWatersConfig());
            var row = d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaMaxSeaReach));
            Assert.NotNull(row);
            Assert.Equal(SettingsDraft.DeltaGroup, row.Group);
            Assert.True(row.Meaning.Length < 160, "tooltip kept short");
        }
    }
}
