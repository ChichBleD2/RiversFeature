using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.3.0-dev.1: headwater lakes (HeadwaterLakes) placed on the river in SizesPostfix, after Rivers sized it and before
    /// Rivers rolls its own source lakes and indexes the segments for carving: everything happens in memory on Rivers' node
    /// model. A placed lake is a Rivers lake node (built as RiverRegion.AddLake builds one) reshaped by LakeShapes, the tip
    /// widened to minSize / 2 where it meets the lake (as AddLake does) and its end flag cleared, so Rivers adds no second lake
    /// there. A second outlet is an extra chain of nodes (RiversAdapter.AddChain, as braids are) from the lake's flank back to
    /// the river further down. Source tips left without any lake are logged as "source-tip" when the region is finished.
    /// </summary>
    public partial class RiverHierarchySystem
    {
        static long statHwLakes, statHwDual, statHwTips;
        static readonly long[] statHwOutcome = new long[Enum.GetValues(typeof(HeadwaterLakeOutcome)).Length];
        static readonly long[] statHwArm = new long[Enum.GetValues(typeof(ArmOutcome)).Length];
        static volatile bool headwaterLakesOff;

        static void ResetHeadwaterLakes()
        {
            statHwLakes = statHwDual = statHwTips = 0;
            Array.Clear(statHwOutcome, 0, statHwOutcome.Length); Array.Clear(statHwArm, 0, statHwArm.Length);
            headwaterLakesOff = false;
        }

        static string HeadwaterLakesReport() =>
            "1.3 headwater lakes this session: " + statHwLakes + " lakes (" + statHwDual + " with a second outlet) at " + statHwTips + " source tips"
            + (headwaterLakesOff ? "; switched off after an error (see above)" : "")
            + "; tips by outcome: " + string.Join(", ", Enum.GetValues(typeof(HeadwaterLakeOutcome)).Cast<HeadwaterLakeOutcome>().Select(o => o + " " + Interlocked.Read(ref statHwOutcome[(int)o])))
            + "; second outlets by outcome: " + string.Join(", ", Enum.GetValues(typeof(ArmOutcome)).Cast<ArmOutcome>().Select(o => o + " " + Interlocked.Read(ref statHwArm[(int)o])))
            + ". Chance = roll missed (Rivers' own lakeChance still applies), Capped = HeadwaterLakesPerRiver, NoRoom = no lake shape keeps LakeRiverClearance from other channels,"
            + " Unknown = no terrain estimate there, Sea = rim in the sea, OpenRim = rim not above the water all round, TooHigh = banks above HeadwaterLakeMaxRise,"
            + " Steep = rim steeper than HeadwaterLakeMaxRimSlope, Outside = too close to the Rivers region edge.";

        // ---------------------------------------------------------------- source tips without a lake (/rffind source-tip)

        readonly record struct PendingTip(object Node, double X, double Z, string Kind);

        /// <summary>Per region being built on this thread: source tips that have no lake yet (Rivers may still add one).</summary>
        [ThreadStatic] static Dictionary<object, List<PendingTip>> pendingTips;

        static void AddPendingTip(object region, PendingTip t)
        {
            if (region == null || repeatBuild) return;
            pendingTips ??= new Dictionary<object, List<PendingTip>>(ReferenceEqualityComparer.Instance);
            if (!pendingTips.TryGetValue(region, out var list)) pendingTips[region] = list = new List<PendingTip>();
            list.Add(t);
        }

        /// <summary>Rivers added a source lake to <paramref name="tip"/> (LakePostfix): it is not a plain tip.</summary>
        static void DropPendingTip(object region, object tip)
        {
            if (region == null || pendingTips == null || !pendingTips.TryGetValue(region, out var list)) return;
            list.RemoveAll(t => ReferenceEquals(t.Node, tip));
        }

        /// <summary>The region is finished (ZonesFinalizer): log its plain source tips, or forget them after a failed or repeat build.</summary>
        static void FlushPendingTips(object region, bool log)
        {
            if (region == null || pendingTips == null || !pendingTips.Remove(region, out var list)) return;
            if (!log) return;
            foreach (var t in list) FeatureLog.Add(t.X, t.Z, t.Kind);
        }

        // ---------------------------------------------------------------- placement

        /// <summary>
        /// Headwater lakes on this river's source tips (see the class summary). <paramref name="extras"/> receives the lakes'
        /// and arms' pieces (later features keep clear of them); <paramref name="trimmedTips"/> are tips left by trimming
        /// (logged as source-tip-trimmed when they get no lake). Isolated: a failure switches only headwater lakes off.
        /// </summary>
        static void AddHeadwaterLakes(object river, IList nodes, List<NetNode> net, bool[] dry, TerrainModel model, GameTerrain gt, P2 origin,
            float riversMax, object loaded, Func<P2, bool> inside, List<LakeShapes.Obstacle> extras, ICollection<object> trimmedTips)
        {
            if (headwaterLakesOff || double.IsNaN(origin.X)) return;
            try
            {
                var o = cfg.HeadwaterLakes();
                var tips = HeadwaterLakes.Tips(net, dry);
                float minSize = 14f;
                try { if (rv.CfgMinSize != null && loaded != null) minSize = Convert.ToSingle(rv.CfgMinSize.GetValue(loaded)); } catch (Exception) { }
                Func<P2, double> shore = gt != null && gt.HasOcean ? ShoreDepth(gt, model, origin) : null;
                var tipNodes = tips.Select(i => nodes[i]).ToList();   // before any node is appended
                int placed = 0;
                for (int t = 0; t < tips.Count; t++)
                {
                    int i = tips[t];
                    var tip = tipNodes[t];
                    if (!(bool)rv.NodeEndFlag.GetValue(tip)) continue;   // not a source for Rivers either (dry tips are skipped above)
                    CountOnce(ref statHwTips);
                    var pl = rv.Polyline(tip);
                    var start = pl[^1];
                    var outcome = o.Chance <= 0 ? HeadwaterLakeOutcome.Chance
                        : placed >= o.MaxPerRiver ? HeadwaterLakeOutcome.Capped
                        : TryHeadwaterLake(river, nodes, net, i, tip, pl, o, minSize, model, shore, origin, riversMax, inside, extras);
                    CountOnce(ref statHwOutcome[(int)outcome]);
                    if (outcome == HeadwaterLakeOutcome.Placed) { placed++; continue; }
                    AddPendingTip(currentRegion, new PendingTip(tip, origin.X + start.X, origin.Z + start.Z,
                        trimmedTips != null && trimmedTips.Contains(tip) ? "source-tip-trimmed" : "source-tip"));
                }
            }
            catch (Exception e)
            {
                headwaterLakesOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "headwater lakes failed and are off for the rest of the session (everything else keeps working): " + e);
            }
        }

        static HeadwaterLakeOutcome TryHeadwaterLake(object river, IList nodes, List<NetNode> net, int i, object tip, List<P2> pl, HeadwaterLakeOptions o,
            float minSize, TerrainModel model, Func<P2, double> shore, P2 origin, float riversMax, Func<P2, bool> inside, List<LakeShapes.Obstacle> extras)
        {
            var start = pl[^1];
            double Rnd(int salt) => RiverNet.Hash01(seed, (long)start.X, (long)start.Z, 1600 + salt);
            if (Rnd(0) >= o.Chance) return HeadwaterLakeOutcome.Chance;
            if (model == null || currentRegion == null) return HeadwaterLakeOutcome.Unknown;

            // The lake leaves the tip along its LAST carved piece (Rivers' AddLake uses the node's straight chord).
            var dir = HeadwaterLakes.SourceDir(pl);
            float s0 = HeadwaterLakes.TipSizeAtLake(net[i].StartSize, net[i].EndSize, minSize);
            float e = o.MinSize + (o.MaxSize - o.MinSize) * (float)Rnd(1);
            double join = s0 + 24;
            var obstacles = rv.ObstaclesNear(currentRegion, river, null, start, LakeShapes.MaxReach + 80, riversMax);
            obstacles.AddRange(extras);
            var (plan, how) = LakeShapes.Fit(start, dir, s0, e, salt => Rnd(100 + salt), obstacles, o.Clearance, join);
            if (how == LakeShapes.FitResult.Dropped || plan == null || plan.Count == 0) return HeadwaterLakeOutcome.NoRoom;

            // Site: a closed basin on low ground (Rivers' water is always at sea level).
            var rim = HeadwaterLakes.Rim(plan, o.RimMargin, start, join);
            HeadwaterLakes.Ground Ground(P2 q)
            {
                bool known = model.At(origin.X + q.X, origin.Z + q.Z, o.RimMargin, out double lo, out double hi);
                return new HeadwaterLakes.Ground(known, lo, hi, shore?.Invoke(q) ?? 0);
            }
            var site = HeadwaterLakes.CheckSite(rim, Ground, model.SeaLevel, o);
            if (site != HeadwaterLakeOutcome.Placed) return site;
            foreach (var p in plan)
                if (!inside(p.A) || !inside(p.B)) return HeadwaterLakeOutcome.Outside;
            // 1.3.0-dev.2: CoastClearance of land between the lake and the open sea (the rim test above only looks RimMargin out).
            if (shore != null)
                foreach (var p in plan)
                    if (!CoastGuard.InlandOk(new List<P2> { p.A, p.B }, Math.Max(p.SizeA, p.SizeB), cfg.CoastClearance, shore, o.ShoreDepth))
                    { CountCoast(CoastStat.HeadwaterLake); return HeadwaterLakeOutcome.Coast; }

            // Second outlet (planned before anything is committed).
            OutletArm arm = null;
            if (o.DualChance > 0 && Rnd(2) < o.DualChance)
            {
                var chain = HeadwaterLakes.DownstreamChain(net, i);
                var polys = chain.Select(k => k == i ? pl : rv.Polyline(nodes[k])).ToList();
                var sizes = chain.Select(k => k == i ? (net[k].StartSize, s0) : (net[k].StartSize, net[k].EndSize)).ToList();
                var (main, mainSizes) = HeadwaterLakes.MainPath(polys, sizes);
                var skip = new HashSet<object>(chain.Select(k => nodes[k]), ReferenceEqualityComparer.Instance);
                var crossObs = rv.ObstaclesNear(currentRegion, river, null, start, o.ArmMaxLength + LakeShapes.MaxReach + 200, riversMax, skip: skip);
                crossObs.AddRange(extras);
                Func<List<P2>, float, bool> crosses = (pts, size) => RiverNet.CrossesOther(pts, size, crossObs, pts[0], o.ArmGap, 0);
                Func<List<P2>, bool> groundOk = pts => (shore == null || BraidNet.Dense(pts, 8).All(q => shore(q) < o.ShoreDepth))
                    && !TooHigh(pts, model, origin, o.MaxRise);
                // 1.3.0-dev.2: the arm stays CoastClearance off the open sea and rejoins the river above its coast.
                Func<List<P2>, float, bool> coastOk = (pts, size) => CoastGuard.InlandOk(pts, size, cfg.CoastClearance, shore, o.ShoreDepth);
                double rejoinLimit = CoastGuard.RiverReachesSea(main, mainSizes, cfg.CoastClearance, shore, o.ShoreDepth);
                arm = HeadwaterLakes.PlanArm(plan, start, main, mainSizes, s0, o, salt => Rnd(200 + salt), crosses, groundOk, inside, out var why,
                    null, coastOk, rejoinLimit);
                if (why == ArmOutcome.Coast) CountCoast(CoastStat.SecondOutlet);
                CountOnce(ref statHwArm[(int)why]);
            }

            // Commit: the lake (Rivers' own structure, then reshaped), then the arm.
            var lake = rv.AddSourceLake(river, tip, plan[0].B, s0, plan[0].SizeB, seed);
            if (lake == null) return HeadwaterLakeOutcome.NoRoom;
            net[i].EndSize = s0;
            rv.ReshapeLake(river, lake, plan, seed);
            foreach (var p in plan) extras.Add(new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB));
            if (arm != null)
            {
                float speed = 0.25f;
                try { speed = Convert.ToSingle(rv.NodeSpeed.GetValue(tip)); } catch (Exception) { }
                rv.AddChain(river, arm.Points, arm.Size, seed, Math.Max(0.1f, speed));
                for (int k = 0; k + 1 < arm.Points.Count; k++) extras.Add(new LakeShapes.Obstacle(arm.Points[k], arm.Points[k + 1], arm.Size, arm.Size));
                CountOnce(ref statHwDual);
            }
            CountOnce(ref statHwLakes);
            var shape = LakeShapes.Classify(plan);
            var c = HeadwaterLakes.Centre(plan);
            LogOnce(origin.X + c.X, origin.Z + c.Z, "lake-headwater-" + (arm != null ? "dual-" : "") + shape.ToString().ToLowerInvariant());
            return HeadwaterLakeOutcome.Placed;
        }
    }
}
