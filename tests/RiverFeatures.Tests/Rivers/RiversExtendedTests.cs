using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// Rivers Extended compatibility: its estuary extension (EstuaryExtensionPatch.TryExtendMouth) takes every unparented river
    /// node for a river mouth. River Features' oxbows, traces and delta channels are unparented chains, so they are marked as
    /// River Features' own and the extension is skipped for them.
    /// </summary>
    public class RiversExtendedTests
    {
        sealed class FakeNode { }

        [Fact]
        public void Own_nodes_are_skipped_others_are_extended()
        {
            var own = new FakeNode(); var river = new FakeNode(); var mouth = new FakeNode();
            RiverHierarchySystem.MarkOwn(own);
            Assert.True(RiverHierarchySystem.IsOwn(own));
            Assert.False(RiverHierarchySystem.IsOwn(mouth));
            Assert.False(RiverHierarchySystem.IsOwn(null));
            // TryExtendMouth(region, river, node, config): skipped only when an argument is River Features' own node.
            Assert.True(RiverHierarchySystem.ShouldSkipMouth(new object[] { new object(), river, own, new object() }, RiverHierarchySystem.IsOwn));
            Assert.False(RiverHierarchySystem.ShouldSkipMouth(new object[] { new object(), river, mouth, new object() }, RiverHierarchySystem.IsOwn));
            Assert.False(RiverHierarchySystem.ShouldSkipMouth(null, RiverHierarchySystem.IsOwn));
            Assert.False(RiverHierarchySystem.ShouldSkipMouth(new object[] { own }, null));
        }

        [Fact]
        public void The_prefix_leaves_real_mouths_to_Rivers_Extended()
        {
            var own = new FakeNode(); RiverHierarchySystem.MarkOwn(own);
            bool result = true;
            Assert.False(RiverHierarchySystem.RextMouthPrefix(new object[] { null, null, own, null }, ref result));   // skipped
            Assert.False(result);                                                                                     // "not extended"
            result = true;
            Assert.True(RiverHierarchySystem.RextMouthPrefix(new object[] { null, null, new FakeNode(), null }, ref result)); // runs
        }

        [Fact]
        public void Deltas_stay_on_with_Rivers_Extended_by_default()
        {
            // Rivers Extended's estuaries do not replace deltas; only River Features' own mouth fade gives way to them.
            Assert.True(new HierarchyConfig().DeltasWithRiversExtended);
            var off = Newtonsoft.Json.JsonConvert.DeserializeObject<HierarchyConfig>("{ \"DeltasWithRiversExtended\": false }");
            Assert.False(off.DeltasWithRiversExtended);
        }

        [Fact]
        public void The_installed_Rivers_Extended_has_the_patched_method()
        {
            // Checked against the real DLL when the game has unpacked Rivers Extended (skipped otherwise, like the Rivers binding).
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VintagestoryData", "Cache", "unpack");
            if (!Directory.Exists(cache)) return;
            var dll = Directory.GetDirectories(cache, "riversextended*").SelectMany(d => Directory.GetFiles(d, "RiversExtended.dll", SearchOption.AllDirectories)).FirstOrDefault();
            if (dll == null) return;
            using var pe = new PEReader(File.OpenRead(dll));
            var md = pe.GetMetadataReader();
            bool found = md.TypeDefinitions.Select(md.GetTypeDefinition)
                .Where(t => md.GetString(t.Name) == "EstuaryExtensionPatch" && md.GetString(t.Namespace) == "RainRiverPatch")
                .SelectMany(t => t.GetMethods()).Any(m => md.GetString(md.GetMethodDefinition(m).Name) == "TryExtendMouth");
            Assert.True(found, "RainRiverPatch.EstuaryExtensionPatch.TryExtendMouth not found in " + dll);
        }
    }
}
