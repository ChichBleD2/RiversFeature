using System;
using System.Collections.Generic;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// 1.1.0-dev.15: deltas find the real shoreline (estimated water depth) instead of Rivers' ocean-zone edge
    /// (oceanThreshold, 30 blocks of submerged land), which lies far out past the shore.
    /// </summary>
    public class DeltaShoreTests
    {
        // A river whose mouth node starts 1200 blocks out (z 0) and runs north. The sea deepens steadily seaward of the
        // shoreline at z 900: 1 block of submerged land per 10 blocks out, the land standing 4 blocks above the sea.
        static List<NetNode> River()
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 10; i++)
            {
                var end = at + new P2(0, 1) * 250;
                net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = 40, EndSize = 38 });
                at = end;
            }
            return net;
        }

        const double ShoreZ = 900, Rise = 4;
        static double Submerged(P2 q) => Math.Max(0, Rise + (ShoreZ - q.Z) / 10);   // 0 inland, Rise at the shore
        static double Water(P2 q) => RiverNet.ShoreWater(Submerged(q), Rise);            // depth: 0 at the shore
        // The old test: Rivers' 30 blocks of submerged land, about 260 blocks out from this shore.
        static double OldMap(P2 q) => Submerged(q) / 0.33333;

        [Fact]
        public void Ocean_map_units_follow_Rivers_own_measure()
        {
            Assert.Equal(30, RiverNet.SubmergedBlocks(90, 256), 2);
            Assert.Equal(30, RiverNet.SubmergedBlocks(90, 320), 2);   // 320 / 256 = 1 (integer division, as in Rivers)
            Assert.Equal(60, RiverNet.SubmergedBlocks(90, 512), 2);
            Assert.Equal(30, RiverNet.SubmergedBlocks(RiverNet.OceanMapThreshold(30, 320), 320), 3);
            Assert.Equal(0, RiverNet.SubmergedBlocks(double.NaN, 256));
            Assert.Equal(2, RiverNet.ShoreWater(6, 4));
            Assert.Equal(6, RiverNet.ShoreWater(6, -3));   // ground below the sea is not a negative rise
        }

        [Fact]
        public void Coast_is_the_shoreline_not_the_ocean_zone_edge()
        {
            var net = River(); var h = RiverNet.Classify(net);
            var shore = RiverNet.FindCoast(net, h, 0, Water, 2);
            var old = RiverNet.FindCoast(net, h, 0, OldMap, RiverNet.OceanMapThreshold(30, 256));
            Assert.NotNull(shore); Assert.NotNull(old);
            Assert.InRange(shore.Value.Coast.Z, ShoreZ - 20 - 8, ShoreZ);       // 2 blocks deep is 20 blocks out
            Assert.True(ShoreZ - old.Value.Coast.Z > 200, "the old coast lay far out at sea: " + old.Value.Coast.Z);
        }

        [Fact]
        public void Arms_end_just_past_the_shoreline()
        {
            var net = River(); var h = RiverNet.Classify(net);
            int n = 0;
            for (int s = 0; s < 120; s++)
            {
                var o = new DeltaOptions { Chance = 1, MinBranches = 2, MaxBranches = 6, MinLength = 120, MaxLength = 260 };
                var ch = RiverNet.CoastDelta(net, h, 0, 50, o, Water, 2, null, salt => RiverNet.Hash01(s, 3, 1, salt), out P2 apex, out _, out _, RiverNet.ArmOvershoot(48));
                foreach (var c in ch)
                {
                    n++;
                    Assert.True(apex.Z > ShoreZ - 20, "the apex lies inland of the shore");
                    // Where the arm meets 2 blocks of water, plus the overshoot and one sample step, measured along the arm.
                    var dir = (c.Start - c.End).Normalized();
                    double pastShore = (ShoreZ - c.Start.Z) / Math.Max(1e-6, -dir.Z);
                    Assert.True(pastShore <= 20 / Math.Max(1e-6, -dir.Z) + RiverNet.ArmOvershoot(48) + 8 + 1e-6, "arm runs out to sea: " + pastShore);
                    Assert.True(Water(c.Start) < 10, "arm end in deep water: " + Water(c.Start));
                }
            }
            Assert.True(n > 80, "arms placed: " + n);
        }

        [Fact]
        public void Shore_depth_key_is_clamped_and_on_the_settings_page()
        {
            Assert.Equal(2, new HierarchyConfig().DeltaShoreDepth);
            var c = new HierarchyConfig { DeltaShoreDepth = 99 };
            c.Sanitize();
            Assert.Equal(30, c.DeltaShoreDepth);
            var row = new SettingsDraft(new HierarchyConfig(), new TerrainWatersConfig()).Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaShoreDepth));
            Assert.NotNull(row);
            Assert.Equal(SettingsDraft.DeltaGroup, row.Group);
            Assert.True(row.Meaning.Length < 160);
        }
    }
}
