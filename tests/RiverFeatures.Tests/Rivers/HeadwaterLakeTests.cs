using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OpenTK.Mathematics;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// 1.3.0-dev.1 headwater lakes and their second outlet (HeadwaterLakes): tips, the carved source direction, the site
    /// checks (closed rim, elevation, slope, sea) and every guard of the second outlet arm (separation right after the lake,
    /// angular spread, join angle, crossing other channels, staying out of its own lake, hard caps on points and attempts).
    /// </summary>
    public class HeadwaterLakeTests
    {
        // ---------- helpers ----------

        static NetNode N(double x0, double z0, double x1, double z1, int parent, float s0 = 14, float s1 = 1, bool lake = false)
            => new NetNode { Start = new P2(x0, z0), End = new P2(x1, z1), Parent = parent, StartSize = s0, EndSize = s1, IsLake = lake };

        /// <summary>A sinuous carved line like Rivers builds with segmentsInRiver 5 and segmentOffset 70, lake end first, running +Z.</summary>
        static List<P2> Sinuous(P2 from, double length, long seed, double offset = 70, int perNode = 5, double nodeLen = 250)
        {
            var pts = new List<P2> { from };
            double done = 0; int node = 0;
            while (done < length - 1e-9)
            {
                double len = Math.Min(nodeLen, length - done);
                var a = from + new P2(0, done); var b = from + new P2(0, done + len);
                for (int i = 1; i <= perNode; i++)
                {
                    var p = a + (b - a) * (i / (double)perNode);
                    if (i < perNode) p += new P2(-offset + 2 * offset * RiverNet.Hash01(seed, node, i, 7), 0);
                    pts.Add(p);
                }
                done += len; node++;
            }
            return pts;
        }

        static List<float> Sizes(List<P2> line, float from = 7, float to = 14)
        {
            var arc = BraidNet.ArcOf(line);
            return arc.Select(s => (float)(from + (to - from) * s / Math.Max(1e-9, arc[^1]))).ToList();
        }

        static Func<int, double> Rnd(long seed) => salt => RiverNet.Hash01(seed, 11, 13, salt);

        static List<LakeShapes.Piece> LakeAt(P2 start, long seed, float e = 36) =>
            LakeShapes.Procedural(start, new P2(0, -1), 7, e, Rnd(seed));   // the river runs +Z downstream, so the lake reaches -Z

        static HeadwaterLakes.Ground Flat(P2 _) => new HeadwaterLakes.Ground(true, 114, 116, 0);

        // ---------- tips and lines ----------

        [Fact]
        public void Tips_AreChildlessRiverNodes_NotTheMouthLakesOrDryOnes()
        {
            var net = new List<NetNode>
            {
                N(0, 0, 0, 200, -1, 30, 20),        // 0 mouth
                N(0, 200, 0, 400, 0, 20, 14),       // 1
                N(0, 400, 0, 600, 1),               // 2 tip
                N(0, 400, 100, 600, 1),             // 3 tip, dry
                N(0, 600, 0, 700, -1, 7, 60, true), // 4 lake
                N(0, 200, -100, 400, 0),            // 5 tip
            };
            var dry = new[] { false, false, false, true, false, false };
            Assert.Equal(new[] { 2, 5 }, HeadwaterLakes.Tips(net, dry));
            Assert.Equal(new[] { 2, 3, 5 }, HeadwaterLakes.Tips(net, null));
        }

        [Fact]
        public void DownstreamChain_RunsTipToMouth_AndStopsOnACycle()
        {
            var net = new List<NetNode> { N(0, 0, 0, 1, -1), N(0, 1, 0, 2, 0), N(0, 2, 0, 3, 1) };
            Assert.Equal(new[] { 2, 1, 0 }, HeadwaterLakes.DownstreamChain(net, 2));
            net[0].Parent = 2;   // broken tree: must not loop forever
            Assert.Equal(3, HeadwaterLakes.DownstreamChain(net, 2).Count);
            Assert.Single(HeadwaterLakes.DownstreamChain(net, 2, max: 1));
        }

        [Fact]
        public void MainPath_ReversesEachNodeLakeEndFirst_WithSizes()
        {
            var tip = new List<P2> { new P2(0, 200), new P2(30, 300), new P2(0, 400) };     // Start (downstream) -> End (source)
            var parent = new List<P2> { new P2(0, 0), new P2(-20, 100), new P2(0, 200) };
            var (line, sizes) = HeadwaterLakes.MainPath(new[] { tip, parent }, new[] { (14f, 7f), (20f, 14f) });
            Assert.Equal(new P2(0, 400), line[0]);
            Assert.Equal(new P2(0, 0), line[^1]);
            Assert.Equal(5, line.Count);   // the shared joint (0,200) once
            Assert.Equal(7f, sizes[0], 3);
            Assert.Equal(20f, sizes[^1], 3);
        }

        [Fact]
        public void SourceDir_FollowsTheLastCarvedPiece_NotTheChord()
        {
            // Chord points +Z, but the last sub-segment (as Rivers jitters it with segmentOffset 70) runs east.
            var pl = new List<P2> { new P2(0, 0), new P2(0, 100), new P2(-70, 200), new P2(0, 300) };
            var d = HeadwaterLakes.SourceDir(pl);
            Assert.True(d.X > 0.5, "the lake must leave along the last piece, got " + d);
            Assert.Equal(1, d.Length, 6);
        }

        [Fact]
        public void TipSizeAtLake_WidensRiversOneBlockTip_LikeAddLake()
        {
            Assert.Equal(7f, HeadwaterLakes.TipSizeAtLake(14, 1, 14));     // Rivers' plain source: 14 -> 1, AddLake: minSize / 2
            Assert.Equal(20f, HeadwaterLakes.TipSizeAtLake(28, 20, 14));   // a tip left by trimming keeps its width
            Assert.Equal(4f, HeadwaterLakes.TipSizeAtLake(4, 1, 14));      // never wider than the tip's downstream end
        }

        // ---------- site ----------

        [Fact]
        public void Rim_LeavesTheOutletOpen_AndSkipsPointsInsideTheLake()
        {
            var start = new P2(1000, 1000);
            var lake = LakeAt(start, 3);
            var rim = HeadwaterLakes.Rim(lake, 12, start, 31);
            Assert.NotEmpty(rim);
            foreach (var ring in rim)
                foreach (var q in ring)
                {
                    Assert.True((q - start).Length >= 31, "rim point in the join zone " + q);
                    foreach (var p in lake)
                        Assert.True(LakeShapes.DistToCapsule(q, new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB)) >= 6 - 1e-6);
                }
        }

        [Fact]
        public void CheckSite_FlatLowGround_IsValid()
        {
            var start = new P2(1000, 1000);
            var lake = LakeAt(start, 5);
            var rim = HeadwaterLakes.Rim(lake, 12, start, 31);
            Assert.Equal(HeadwaterLakeOutcome.Placed, HeadwaterLakes.CheckSite(rim, Flat, 110, new HeadwaterLakeOptions()));
        }

        [Fact]
        public void CheckSite_RejectsUnknownSeaOpenRimHighAndSteepSites()
        {
            var start = new P2(1000, 1000);
            var lake = LakeAt(start, 5);
            var rim = HeadwaterLakes.Rim(lake, 12, start, 31);
            var o = new HeadwaterLakeOptions();
            var far = rim.SelectMany(r => r).OrderBy(q => -(q - start).Length).First();   // one rim point, far from the outlet
            HeadwaterLakeOutcome With(Func<P2, HeadwaterLakes.Ground> g) => HeadwaterLakes.CheckSite(rim, g, 110, o);

            Assert.Equal(HeadwaterLakeOutcome.Unknown, With(q => q == far ? default : Flat(q)));
            Assert.Equal(HeadwaterLakeOutcome.Sea, With(q => q == far ? new HeadwaterLakes.Ground(true, 114, 116, 5) : Flat(q)));
            // One dip to the water level is enough to open the basin into a lower valley.
            Assert.Equal(HeadwaterLakeOutcome.OpenRim, With(q => q == far ? new HeadwaterLakes.Ground(true, 110, 116, 0) : Flat(q)));
            Assert.Equal(HeadwaterLakeOutcome.TooHigh, With(q => new HeadwaterLakes.Ground(true, 114, 110 + o.MaxRise + 1, 0)));
            // A rim that climbs 3 blocks every few blocks (steep hillside), all of it low enough.
            Assert.Equal(HeadwaterLakeOutcome.Steep, With(q => new HeadwaterLakes.Ground(true, 112, 112 + ((int)Math.Round(q.X + q.Z) % 2 == 0 ? 0 : 8), 0)));
            Assert.Equal(HeadwaterLakeOutcome.Unknown, HeadwaterLakes.CheckSite(new List<List<P2>>(), Flat, 110, o));
        }

        // ---------- second outlet ----------

        static OutletArm Plan(long seed, HeadwaterLakeOptions o, out ArmOutcome why, Func<List<P2>, float, bool> crosses = null,
            Func<P2, bool> inside = null, double mainLength = 1400, List<int> attempts = null, double offset = 70)
        {
            var start = new P2(1000, 1000);
            var lake = LakeAt(start, seed);
            var main = Sinuous(start, mainLength, seed, offset);
            return HeadwaterLakes.PlanArm(lake, start, main, Sizes(main), 7, o, Rnd(seed * 31 + 1), crosses, null, inside, out why,
                w => attempts?.Add((int)w));
        }

        [Fact]
        public void PlanArm_FindsArmsOnSinuousRivers_AndEveryArmKeepsEveryGuard()
        {
            var o = new HeadwaterLakeOptions();
            int found = 0; var whys = new List<ArmOutcome>();
            for (long seed = 1; seed <= 60; seed++)
            {
                var start = new P2(1000, 1000);
                var lake = LakeAt(start, seed);
                var main = Sinuous(start, 1400, seed);
                var arm = HeadwaterLakes.PlanArm(lake, start, main, Sizes(main), 7, o, Rnd(seed * 31 + 1), null, null, null, out var why);
                if (arm == null) { Assert.NotEqual(ArmOutcome.Placed, why); whys.Add(why); continue; }
                found++;
                Assert.Equal(ArmOutcome.Placed, why);
                var pts = arm.Points;                         // downstream first
                Assert.True(pts.Count <= o.MaxArmPoints);
                Assert.InRange(arm.Spread, o.MinSpread - 10, o.MaxSpread + 10);
                Assert.True(arm.JoinDegrees <= o.JoinMaxDegrees + 1e-6);
                Assert.InRange(arm.RejoinAlong, o.ArmMinLength, o.ArmMaxLength);
                Assert.True(BraidNet.MaxTurn(pts) <= o.MaxTurnDegrees + 1e-6);
                // Downstream end on the river, upstream end in the lake.
                Assert.True(BraidNet.DistToPolyline(pts[0], main) < 1e-6, "the arm must rejoin the river's carved line");
                Assert.Contains(lake, p => LakeShapes.DistToCapsule(pts[^1], new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB)) < 0);
                // No collision or re-merge right after the lake: the first SeparationBlocks keep the full gap.
                var up = pts.AsEnumerable().Reverse().ToList();
                var arc = BraidNet.ArcOf(up);
                // Same main width the planner uses: the widest main point up to the rejoin.
                var sizes = Sizes(main); var mainArc = BraidNet.ArcOf(main); float mainSize = 0;
                for (int k = 0; k < main.Count && mainArc[k] <= arm.RejoinAlong + 1; k++) mainSize = Math.Max(mainSize, sizes[k]);
                double full = arm.Size + mainSize + o.ArmGap;
                for (int k = 0; k < up.Count && arc[k] <= o.SeparationBlocks; k++)
                    Assert.True(BraidNet.DistToPolyline(up[k], main) >= full - 1e-6, "seed " + seed + ": arm within " + full + " of the outlet at " + arc[k]);
                Assert.True(HeadwaterLakes.ClearOfLake(up, arm.Size, lake, o.ArmGap));
            }
            Assert.True(found >= 10, "only " + found + " of 60 lakes got a second outlet; " + string.Join(",", whys.GroupBy(x => x).Select(g => g.Key + " " + g.Count())));
        }

        [Fact]
        public void PlanArm_IsDeterministic()
        {
            var o = new HeadwaterLakeOptions();
            for (long seed = 1; seed <= 10; seed++)
            {
                var a = Plan(seed, o, out var w1); var b = Plan(seed, o, out var w2);
                Assert.Equal(w1, w2);
                Assert.Equal(a == null, b == null);
                if (a != null) Assert.Equal(a.Points, b.Points);
            }
        }

        [Fact]
        public void PlanArm_NeverCrossesAnotherChannel()
        {
            var o = new HeadwaterLakeOptions();
            var tries = new List<int>();
            for (long seed = 1; seed <= 10; seed++)
            {
                tries.Clear();
                var arm = Plan(seed, o, out var why, crosses: (pts, size) => true, attempts: tries);
                Assert.Null(arm);
                Assert.True(tries.Count <= o.MaxAttempts, "attempt cap broken: " + tries.Count);
            }
            // A real obstacle: another river running across the whole valley 300 blocks down, beside the outlet.
            var obstacle = new List<LakeShapes.Obstacle> { new LakeShapes.Obstacle(new P2(700, 1300), new P2(1500, 1300), 10, 10) };
            for (long seed = 1; seed <= 30; seed++)
            {
                var arm = Plan(seed, o, out _, crosses: (pts, size) => RiverNet.CrossesOther(pts, size, obstacle, pts[0], o.ArmGap, 0));
                if (arm == null) continue;
                var pieces = new List<LakeShapes.Piece>();
                for (int k = 0; k + 1 < arm.Points.Count; k++) pieces.Add(new LakeShapes.Piece(arm.Points[k], arm.Points[k + 1], arm.Size, arm.Size, k - 1));
                Assert.True(LakeShapes.Clearance(pieces, obstacle, arm.Points[0], 0) >= o.ArmGap);
            }
        }

        [Fact]
        public void PlanArm_HardCaps_ShortRiverRegionEdgeAndAttempts()
        {
            var o = new HeadwaterLakeOptions();
            Assert.Null(Plan(3, o, out var why, mainLength: 120, offset: 0));   // the river below the lake is shorter than ArmMinLength
            Assert.Equal(ArmOutcome.Short, why);
            var tries = new List<int>();
            Assert.Null(Plan(3, o, out why, inside: p => p.Z < 1100, attempts: tries));   // region edge right below the lake
            Assert.Equal(ArmOutcome.Outside, why);
            Assert.InRange(tries.Count, 1, o.MaxAttempts);
            Assert.Null(HeadwaterLakes.PlanArm(new List<LakeShapes.Piece>(), new P2(0, 0), new List<P2> { new P2(0, 0), new P2(0, 900) },
                new List<float> { 7, 7 }, 7, o, Rnd(1), null, null, null, out why));
            var o2 = new HeadwaterLakeOptions { MaxArmPoints = 8 };
            for (long seed = 1; seed <= 10; seed++)
            {
                var arm = Plan(seed, o2, out _);
                if (arm != null) Assert.True(arm.Points.Count <= 8);
            }
        }

        [Fact]
        public void PlanArm_SpreadStaysWithinLimits()
        {
            var o = new HeadwaterLakeOptions { MinSpread = 50, MaxSpread = 70 };
            for (long seed = 1; seed <= 40; seed++)
            {
                var arm = Plan(seed, o, out _);
                if (arm != null) Assert.InRange(arm.Spread, 40, 80);
            }
        }

        [Fact]
        public void Separated_RejectsArmsAlongsideOrReMergingRightAfterTheLake()
        {
            var main = new List<P2> { new P2(0, 0), new P2(0, 800) };
            var join = new P2(0, 600);
            double sin = Math.Sin(40 * Math.PI / 180);
            // Runs alongside the outlet 20 blocks off: too close everywhere.
            var along = Enumerable.Range(0, 70).Select(k => new P2(20, k * 8.0)).ToList();
            Assert.False(HeadwaterLakes.Separated(along, 5, main, 7, 16, 120, join, sin));
            // Swings out, then comes back to the outlet at 60 blocks: a re-merge right after the lake.
            var remerge = new List<P2> { new P2(40, 0), new P2(60, 30), new P2(5, 60), new P2(60, 200), new P2(0, 600) };
            Assert.False(HeadwaterLakes.Separated(remerge, 5, main, 7, 16, 120, join, sin));
            // Swings well out and comes back only at the join point.
            var good = new List<P2> { new P2(40, 0), new P2(80, 100), new P2(110, 250), new P2(80, 450), new P2(30, 560), new P2(0, 600) };
            Assert.True(HeadwaterLakes.Separated(BraidNet.Dense(good, 8).ToList(), 5, main, 7, 16, 120, join, sin));
        }

        [Fact]
        public void ClearOfLake_RejectsAnArmLoopingBackIntoItsLake()
        {
            var lake = new List<LakeShapes.Piece> { new LakeShapes.Piece(new P2(0, 0), new P2(0, -80), 7, 30, -1) };
            var loop = BraidNet.Dense(new List<P2> { new P2(0, -40), new P2(60, -40), new P2(90, -20), new P2(60, 0), new P2(22, -30) }, 6).ToList();
            Assert.False(HeadwaterLakes.ClearOfLake(loop, 5, lake, 16));
            var away = BraidNet.Dense(new List<P2> { new P2(0, -40), new P2(60, -40), new P2(140, 0), new P2(160, 200) }, 6).ToList();
            Assert.True(HeadwaterLakes.ClearOfLake(away, 5, lake, 16));
        }

        [Fact]
        public void ExitPoint_LeavesTheLakeOnItsFlank()
        {
            var start = new P2(1000, 1000);
            var lake = LakeAt(start, 4);
            var c = HeadwaterLakes.Centre(lake);
            var e = HeadwaterLakes.ExitPoint(lake, c, new P2(1, 0));
            Assert.NotNull(e);
            Assert.True(lake.All(p => LakeShapes.DistToCapsule(e.Value, new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB)) >= 0));
            Assert.Null(HeadwaterLakes.ExitPoint(lake, new P2(5000, 5000), new P2(1, 0)));   // starts outside: no exit
        }

        // ---------- config, settings, /rffind ----------

        [Fact]
        public void Config_DefaultsAreConservative_AndSanitizeKeepsRangesOrdered()
        {
            var c = new HierarchyConfig();
            Assert.True(c.HeadwaterLakesEnabled);
            Assert.Equal(0.3, c.HeadwaterLakeChance);
            Assert.Equal(0.15, c.HeadwaterLakeDualChance);
            var o = c.HeadwaterLakes();
            Assert.Equal(c.LakeRiverClearance, o.Clearance);
            Assert.Equal(c.DeltaShoreDepth, o.ShoreDepth);
            var bad = new HierarchyConfig
            {
                HeadwaterLakeChance = 4, HeadwaterLakeMinSize = 60, HeadwaterLakeMaxSize = 10, HeadwaterLakeArmMinSpread = 120, HeadwaterLakeArmMaxSpread = 20,
                HeadwaterLakeArmMinLength = 900, HeadwaterLakeArmMaxLength = 100, HeadwaterLakesPerRiver = 999, HeadwaterLakeArmGap = double.NaN,
            };
            bad.Sanitize();
            Assert.Equal(1, bad.HeadwaterLakeChance);
            Assert.True(bad.HeadwaterLakeMaxSize >= bad.HeadwaterLakeMinSize);
            Assert.True(bad.HeadwaterLakeArmMaxSpread >= bad.HeadwaterLakeArmMinSpread);
            Assert.True(bad.HeadwaterLakeArmMaxLength >= bad.HeadwaterLakeArmMinLength);
            Assert.Equal(32, bad.HeadwaterLakesPerRiver);
            Assert.Equal(16, bad.HeadwaterLakeArmGap);
            Assert.Equal(0, new HierarchyConfig { HeadwaterLakesEnabled = false }.HeadwaterLakes().Chance);
        }

        [Fact]
        public void Config_Version15FileUpgrade_AddsTheKeysWithDefaults()
        {
            var c = Newtonsoft.Json.JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\": 14, \"SourceLakeChance\": 0.2}");
            Assert.True(c.Migrate());
            Assert.Equal(HierarchyConfig.CurrentVersion, c.ConfigVersion);
            Assert.True(c.HeadwaterLakesEnabled);
            Assert.Equal(0.2, c.SourceLakeChance);
        }

        [Fact]
        public void Settings_EveryHeadwaterLakeKeyHasATooltipAndItsOwnGroup()
        {
            foreach (var f in typeof(HierarchyConfig).GetFields().Where(f => f.Name.StartsWith("HeadwaterLake")))
            {
                Assert.True(SettingsSheet.Rivers.ContainsKey(f.Name), f.Name + " has no settings sheet entry");
                Assert.Equal("Headwater lakes", SettingsDraft.RiversGroup(f.Name));
            }
            Assert.Equal("Headwaters and terrain estimate", SettingsDraft.RiversGroup("HeadwaterMaxRise"));
        }

        [Fact]
        public void RfFind_FindsHeadwaterLakesDualOutletsAndPlainTips()
        {
            Assert.Equal("lake-headwater", FeatureLog.Normalize("headwater"));
            Assert.Equal("lake-headwater", FeatureLog.Normalize("Headwater-Lakes"));
            Assert.Equal("lake-headwater-dual", FeatureLog.Normalize("dual"));
            Assert.Equal("source-tip", FeatureLog.Normalize("tips"));
            Assert.True(FeatureLog.Matches("lake-headwater-dual-lobed", "lake-headwater"));
            Assert.True(FeatureLog.Matches("lake-headwater-dual-lobed", "lake-headwater-dual"));
            Assert.True(FeatureLog.Matches("lake-headwater-oval", "lake"));
            Assert.False(FeatureLog.Matches("lake-headwater-oval", "lake-headwater-dual"));
            Assert.False(FeatureLog.Matches("lake-source-oval", "lake-headwater"));
            Assert.True(FeatureLog.Matches("source-tip-trimmed", "source-tip"));
        }

        // ---------- the lake node through Rivers' own code ----------

        [Fact]
        public void AddSourceLake_BuildsTheLakeAsRiversAddLakeDoes()
        {
            var asm = RiversBindingTests.LoadRiversForTests();
            if (asm == null) return;
            var a = RiversAdapter.TryBind(asm);
            Assert.True(a.Ok, "missing: " + a.Missing);
            if (a.CfgLoaded.GetValue(null) == null) a.CfgLoaded.SetValue(null, Activator.CreateInstance(a.TConfig));
            Assert.NotNull(a.CfgMinSize);

            var river = Activator.CreateInstance(a.TRiver, new object[] { new Vector2d(5000, 5000) });
            var tip = a.AddChannel(river, new P2(5000, 5000), new P2(5000, 5300), 14f, 1f, 77);
            a.NodeEndSize.SetValue(tip, 1f);
            a.NodeEndFlag.SetValue(tip, true);
            var tipSegs = (Array)a.NodeSegments.GetValue(tip);
            var last = tipSegs.GetValue(tipSegs.Length - 1);
            var end = a.EndOf(tip);

            var lake = a.AddSourceLake(river, tip, end + new P2(0, 100), 7f, 40f, 99);
            Assert.NotNull(lake);
            Assert.True((bool)a.NodeIsLake.GetValue(lake));
            Assert.Null(a.NodeParent.GetValue(lake));                       // as AddLake: parentNode null
            Assert.Equal(end, a.StartOf(lake));
            Assert.Equal(0f, (float)a.NodeSpeed.GetValue(lake));
            Assert.False((bool)a.NodeEndFlag.GetValue(lake));               // no Rivers lake roll on the lake
            Assert.False((bool)a.NodeEndFlag.GetValue(tip));                // nor a second lake on the tip
            Assert.Equal(7f, (float)a.NodeEndSize.GetValue(tip));           // no 1-block finger
            var seg = ((Array)a.NodeSegments.GetValue(lake)).GetValue(0);
            Assert.Same(last, a.SegParent.GetValue(seg));
            Assert.True((bool)a.SegParentInvalid.GetValue(seg));
            Assert.False((bool)a.SegParentInvalid.GetValue(last));
            Assert.Contains(seg, ((IList)a.SegChildren.GetValue(last)).Cast<object>());

            // Reshaped like every source lake, keeping the link to the tip.
            var plan = LakeShapes.Procedural(end, new P2(0, 1), 7, 40, Rnd(5));
            int before = a.Nodes(river).Count;
            int added = a.ReshapeLake(river, lake, plan, 5);
            Assert.Equal(plan.Count - 1, added);
            Assert.Equal(before + added, a.Nodes(river).Count);
            var seg0 = ((Array)a.NodeSegments.GetValue(lake)).GetValue(0);
            Assert.Same(last, a.SegParent.GetValue(seg0));
            Assert.Contains(seg0, ((IList)a.SegChildren.GetValue(last)).Cast<object>());
            Assert.DoesNotContain(seg, ((IList)a.SegChildren.GetValue(last)).Cast<object>());

            // A second outlet arm through Rivers' chain builder: downstream end first, every node still water, no lake roll.
            var arm = new List<P2> { new P2(5000, 5050), new P2(5040, 5150), new P2(5060, 5300), new P2(5030, 5380) };
            int armNodes = a.AddChain(river, arm, 5f, 99, 0.25f);
            Assert.Equal(3, armNodes);
            foreach (var n in a.Nodes(river).Cast<object>().Skip(a.Nodes(river).Count - 3))
            {
                Assert.False((bool)a.NodeEndFlag.GetValue(n));
                Assert.False((bool)a.NodeIsLake.GetValue(n));
                Assert.Equal(0.25f, (float)a.NodeSpeed.GetValue(n));
            }
        }

        [Fact]
        public void ObstaclesNear_SkipsTheGivenNodes()
        {
            var asm = RiversBindingTests.LoadRiversForTests();
            if (asm == null) return;
            var a = RiversAdapter.TryBind(asm);
            Assert.True(a.Ok, "missing: " + a.Missing);
            if (a.CfgLoaded.GetValue(null) == null) a.CfgLoaded.SetValue(null, Activator.CreateInstance(a.TConfig));
            var river = Activator.CreateInstance(a.TRiver, new object[] { new Vector2d(5000, 5000) });
            var n1 = a.AddChannel(river, new P2(5000, 5000), new P2(5000, 5300), 14f, 1f, 1);
            var n2 = a.AddChannel(river, new P2(5100, 5000), new P2(5100, 5300), 14f, 1f, 2);
            var all = a.ObstaclesNear(null, river, null, new P2(5050, 5150), 400, 50f);
            var some = a.ObstaclesNear(null, river, null, new P2(5050, 5150), 400, 50f, skip: new HashSet<object>(new[] { n1 }, ReferenceEqualityComparer.Instance));
            Assert.True(all.Count > some.Count);
            Assert.True(some.Count > 0);
        }
    }
}
