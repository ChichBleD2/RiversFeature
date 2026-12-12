using System;
using RiverFeatures;
using Xunit;

namespace RiverFeatures.Tests
{
    /// <summary>1.1.0-dev.31: the river character bed edge wanders instead of running parallel to the river.</summary>
    public class RiverCharacterBedEdgeTests
    {
        [Fact]
        public void BedReach_StaysInRange_AndWandersAlongTheRiver()
        {
            double lo = double.MaxValue, hi = double.MinValue;
            int changes = 0, prev = int.MinValue;
            for (int x = 0; x < 400; x++)
            {
                double r = RiverCharacterSurface.BedReach(42, x, 77);
                Assert.InRange(r, RiverCharacterSurface.BedSlackMin - 1, RiverCharacterSurface.BedSlack + RiverCharacterSurface.BedSlackExtra);
                lo = Math.Min(lo, r); hi = Math.Max(hi, r);
                int whole = (int)Math.Floor(r);
                if (prev != int.MinValue && whole != prev) changes++;
                prev = whole;
            }
            Assert.True(hi - lo >= 4, "reach only " + lo + ".." + hi);
            Assert.True(changes >= 40, "edge changes only " + changes + " times in 400 blocks");
            Assert.Equal(RiverCharacterSurface.BedReach(42, 5, 9), RiverCharacterSurface.BedReach(42, 5, 9));   // same in every chunk
        }

        [Fact]
        public void StructureMargin_BedOnlyAvoidsTheFootprint_BankKeepsANoisyFewBlocks()
        {
            // 1.1.0-dev.32: the whole keep-out (footprint + RuinMargin 12) left square holes in the river bed.
            bool varies = false; int first = RiverCharacterSurface.StructureMargin(9, 0, 0, false);
            for (int x = 0; x < 300; x += 3)
            {
                Assert.Equal(0, RiverCharacterSurface.StructureMargin(9, x, 40, true));
                int m = RiverCharacterSurface.StructureMargin(9, x, 40, false);
                Assert.InRange(m, 1, 4);
                if (m != first) varies = true;
            }
            Assert.True(varies);
        }

        [Fact]
        public void ProbeNotes_RoundTrip_AndDescribeEveryReason()
        {
            // 1.1.0-dev.33: /rfprobe shows what river character did to a column and why.
            foreach (CharWhy w in Enum.GetValues(typeof(CharWhy)))
            {
                foreach (var k in new RiverFeatures.Rivers.RiverCharacterKind?[] { null, RiverFeatures.Rivers.RiverCharacterKind.Sandy, RiverFeatures.Rivers.RiverCharacterKind.Rocky })
                    Assert.Equal((w, k), CharacterDiag.Unpack(CharacterDiag.Pack(w, k)));
                if (w != CharWhy.None) Assert.NotEqual("no note", CharacterDiag.Describe(w));
            }
            CharacterDiag.Note(-12345, 678, CharWhy.Structure);
            Assert.True(CharacterDiag.TryGet(-12345, 678, out var why, out var kind));
            Assert.Equal(CharWhy.Structure, why); Assert.Null(kind);
            Assert.False(CharacterDiag.TryGet(-12345, 679, out _, out _));
        }

        [Theory]
        [InlineData(0.2)]
        [InlineData(0.45)]
        [InlineData(0.8)]
        public void BedPatches_CoverAboutTheConfiguredShare_InBlobs(double cover)
        {
            // 1.1.0-dev.34: the bed is covered in patches, the rest keeps Rivers' own bed.
            int inside = 0, total = 0, runs = 0; bool prev = false;
            for (int z = 0; z < 600; z += 7)
                for (int x = 0; x < 600; x++)
                {
                    bool p = RiverCharacterSurface.InBedPatch(5, x, z, cover);
                    total++; if (p) inside++;
                    if (p != prev) runs++;
                    prev = p;
                }
            double share = (double)inside / total;
            Assert.True(Math.Abs(share - cover) < 0.1, "cover " + cover + " gave " + share);
            Assert.True(total / (double)runs > 4, "patches too small: " + total / (double)runs);   // blobs, not speckle
            Assert.True(RiverCharacterSurface.InBedPatch(5, 1, 2, 1));
            Assert.False(RiverCharacterSurface.InBedPatch(5, 1, 2, 0));
        }
    }
}
