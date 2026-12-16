using System.Collections.Generic;
using System.Linq;
using RiverFeatures;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.3.0-dev.3: /rffind river area / width / largest / smallest (RiverNet.MeasureTree, RiverLog size queries).</summary>
    public class RiverSizeTests
    {
        static List<NetNode> Tree() => new List<NetNode>
        {
            // Main stem: 0 -> 1 -> 2 (3 x 200 north), sizes 20/20, 20/10, 10/5 (half-widths).
            new NetNode { Start = new P2(0, 0), End = new P2(0, 200), Parent = -1, StartSize = 20, EndSize = 20 },
            new NetNode { Start = new P2(0, 200), End = new P2(0, 400), Parent = 0, StartSize = 20, EndSize = 10 },
            new NetNode { Start = new P2(0, 400), End = new P2(0, 600), Parent = 1, StartSize = 10, EndSize = 5 },
            // A tributary joining at node 0's end: 100 long, 6/2.
            new NetNode { Start = new P2(0, 200), End = new P2(100, 200), Parent = 0, StartSize = 6, EndSize = 2 },
            // A source lake on the stem and a second river (its own mouth).
            new NetNode { Start = new P2(0, 600), End = new P2(0, 650), Parent = 2, StartSize = 5, EndSize = 60, IsLake = true },
            new NetNode { Start = new P2(5000, 0), End = new P2(5000, 300), Parent = -1, StartSize = 8, EndSize = 1 },
        };

        [Fact]
        public void MeasureTree_SumsLengthTimesMeanWidth_OverTheWholeTree()
        {
            var net = Tree(); var h = RiverNet.Classify(net);
            var t = RiverNet.MeasureTree(net, h, 0).Value;
            // width = StartSize + EndSize on average (sizes are half-widths): 200x40 + 200x30 + 200x15 + 100x8.
            Assert.Equal(200 * 40 + 200 * 30 + 200 * 15 + 100 * 8, t.Area, 6);
            Assert.Equal(40, t.MaxWidth);
            Assert.Equal(1, t.Tributaries);
            Assert.Equal(1, t.Lakes);                       // counted, not in the area
            Assert.Equal(new[] { new P2(0, 0), new P2(0, 200), new P2(0, 400), new P2(0, 600) }, t.StemPoints);
            // The other river is measured on its own.
            var u = RiverNet.MeasureTree(net, h, 5).Value;
            Assert.Equal(300 * 9, u.Area, 6);
            Assert.Equal(0, u.Tributaries);
            Assert.Null(RiverNet.MeasureTree(net, h, 4));   // a lake
            Assert.Null(RiverNet.MeasureTree(net, h, 99));
        }

        [Fact]
        public void MeasureTree_UsesTheCarvedLength_WhenGiven()
        {
            var net = Tree(); var h = RiverNet.Classify(net);
            // Rivers' jittered pieces are 25 % longer than the straight node lines; a bad value falls back to the straight line.
            var t = RiverNet.MeasureTree(net, h, 0, i => i == 3 ? double.NaN : net[i].Length * 1.25).Value;
            Assert.Equal(1.25 * (200 * 40 + 200 * 30 + 200 * 15) + 100 * 8, t.Area, 6);
        }

        static RiverLog.River R(int mx, long area, int width, int[] stem = null, int length = 1000) =>
            new RiverLog.River(mx, 0, mx, 1000, length, 4, 6, area, width, 2, stem);

        [Fact]
        public void SizeRange_ParsesNumbersWithKAndM()
        {
            Assert.True(RiverLog.TryParseSizeRange("250k", null, out var a, out var b, out _)); Assert.Equal(250000, a); Assert.Null(b);
            Assert.True(RiverLog.TryParseSizeRange("2m", "1.5m", out a, out b, out _)); Assert.Equal(1500000, a); Assert.Equal(2000000, b);
            Assert.True(RiverLog.TryParseSizeRange("30", "60", out a, out b, out _)); Assert.Equal(30, a); Assert.Equal(60, b);
            Assert.False(RiverLog.TryParseSizeRange(null, null, out _, out _, out var err)); Assert.NotNull(err);
            Assert.False(RiverLog.TryParseSizeRange("huge", null, out _, out _, out err)); Assert.Contains("huge", err);
            Assert.False(RiverLog.TryParseSizeRange("10k", "-5", out _, out _, out _));
            Assert.Equal(RiverLog.SizeQuery.Area, RiverLog.ParseSizeQuery("Area"));
            Assert.Equal(RiverLog.SizeQuery.Width, RiverLog.ParseSizeQuery("width"));
            Assert.Equal(RiverLog.SizeQuery.Largest, RiverLog.ParseSizeQuery("biggest"));
            Assert.Equal(RiverLog.SizeQuery.Smallest, RiverLog.ParseSizeQuery("smallest"));
            Assert.Null(RiverLog.ParseSizeQuery("8000"));
        }

        [Fact]
        public void FilterSize_KeepsRiversInRange_AndSkipsUnmeasuredOnes()
        {
            var all = new[] { R(0, 100000, 20), R(100, 400000, 50), R(200, 900000, 80), R(300, 0, 0) };
            Assert.Equal(new[] { 100, 200 }, RiverLog.FilterSize(all, RiverLog.SizeQuery.Area, 300000, null).Select(r => r.MouthX));
            Assert.Equal(new[] { 0, 100 }, RiverLog.FilterSize(all, RiverLog.SizeQuery.Area, 0, 400000).Select(r => r.MouthX));
            Assert.Equal(new[] { 100 }, RiverLog.FilterSize(all, RiverLog.SizeQuery.Width, 40, 60).Select(r => r.MouthX));
            Assert.Empty(RiverLog.FilterSize(all, RiverLog.SizeQuery.Area, 2000000, null));
        }

        [Fact]
        public void Nearest_FindsThePointOnTheMainStem_AndTheDirection()
        {
            var r = R(0, 1000, 10, new[] { 0, 0, 0, 1000, 1000, 1000 });
            double d = RiverLog.Nearest(r, 300, 400, out int x, out int z);
            Assert.Equal(300, d, 6); Assert.Equal(0, x); Assert.Equal(400, z);
            Assert.Equal("W", RiverLog.Direction(300, 400, x, z));
            Assert.Equal("N", RiverLog.Direction(0, 100, 0, 0));      // north = -Z
            Assert.Equal("SE", RiverLog.Direction(0, 0, 50, 50));
            // Without a stem: the mouth or the source.
            var bare = R(0, 1000, 10);
            Assert.Equal(100, RiverLog.Nearest(bare, 0, 1100, out x, out z), 6); Assert.Equal(1000, z);
        }

        [Fact]
        public void SizeReply_ListsMatchingRiversNearestFirst_OrByArea()
        {
            var all = new List<RiverLog.River>
            {
                R(100, 100000, 20, new[] { 100, 0, 100, 1000 }),
                R(2000, 400000, 50, new[] { 2000, 0, 2000, 1000 }),
                R(600, 500000, 60, new[] { 600, 0, 600, 1000 }),
                R(90000, 9000000, 200, new[] { 90000, 0, 90000, 1000 }),   // too far without 'all'
            };
            string s = RiverLog.SizeReply(all, RiverLog.SizeQuery.Area, 300000, null, 0, 500, 0, 0);
            Assert.StartsWith("2 rivers within 24000 blocks", s);
            var lines = s.Split('\n');
            Assert.Equal(3, lines.Length);
            Assert.StartsWith("500,000 blocks² (0.5 km²)", lines[1]);         // nearest first: x = 600, then x = 2000
            Assert.Contains("600 blocks E at 600,500", lines[1]);
            Assert.StartsWith("400,000 blocks²", lines[2]);

            string big = RiverLog.SizeReply(all, RiverLog.SizeQuery.Largest, null, null, 0, 500, 0, 0);
            Assert.StartsWith("500,000", big.Split('\n')[1]);
            string everywhere = RiverLog.SizeReply(all, RiverLog.SizeQuery.Largest, null, null, 0, 500, 0, 0, everywhere: true);
            Assert.StartsWith("9,000,000", everywhere.Split('\n')[1]);
            string small = RiverLog.SizeReply(all, RiverLog.SizeQuery.Smallest, null, null, 0, 500, 0, 0);
            Assert.StartsWith("100,000", small.Split('\n')[1]);
            string wide = RiverLog.SizeReply(all, RiverLog.SizeQuery.Width, 55, null, 0, 500, 0, 0);
            Assert.Contains("60 wide", wide);
            Assert.DoesNotContain("50 wide", wide);
            Assert.Contains("No rivers recorded", RiverLog.SizeReply(new List<RiverLog.River>(), RiverLog.SizeQuery.Largest, null, null, 0, 0, 0, 0));
            Assert.Contains("No measured river", RiverLog.SizeReply(new List<RiverLog.River> { R(0, 0, 0) }, RiverLog.SizeQuery.Largest, null, null, 0, 0, 0, 0));
        }
    }
}
