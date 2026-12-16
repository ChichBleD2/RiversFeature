using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.3.0-dev.2: open-sea protection (CoastGuard). Every lake and channel River Features adds keeps CoastClearance of land
    /// between itself and the open sea, so none can start in the sea, run out into it, or cut through a narrow coastal strip
    /// or peninsula; delta arms reach the sea only at their own river's mouth. The sea test is ShoreDepth (ocean map less the
    /// estimated ground rise) against DeltaShoreDepth; without an ocean map there is no sea test (and no deltas).
    /// </summary>
    public partial class RiverHierarchySystem
    {
        /// <summary>What the coast guard turned away (one count per refused placement attempt).</summary>
        enum CoastStat { HeadwaterLake, SecondOutlet, DeltaArmEarly, DeltaArmOtherSea, RiverBraid, DeltaBraid, Oxbow, Trace }

        static readonly long[] statCoast = new long[Enum.GetValues(typeof(CoastStat)).Length];

        /// <summary>Clearly dry ground (blocks above the sea) that marks a promontory between two water bodies.</summary>
        const double CoastBarrierRise = 4;

        static void CountCoast(CoastStat s) { if (!repeatBuild) Interlocked.Increment(ref statCoast[(int)s]); }

        static void ResetCoast() => Array.Clear(statCoast, 0, statCoast.Length);

        static string CoastReport() =>
            "1.3 coast guard this session (CoastClearance " + cfg.CoastClearance + " blocks): attempts turned away from the open sea: "
            + string.Join(", ", Enum.GetValues(typeof(CoastStat)).Cast<CoastStat>().Select(s => s + " " + Interlocked.Read(ref statCoast[(int)s])))
            + ". DeltaArmEarly = the arm ran beside open water before its mouth (a coastal strip or peninsula), DeltaArmOtherSea = it reached"
            + " the sea behind a promontory instead of at its river's mouth; every other count is a lake or channel that would have come"
            + " within CoastClearance of the sea.";

        /// <summary>
        /// The inland guard for a channel or lake of <paramref name="clearance"/> blocks of land plus its half-width, or null
        /// (no check) without a sea test. <paramref name="stat"/> counts refusals.
        /// </summary>
        static Func<List<P2>, float, bool> InlandGuard(Func<P2, double> shore, double clearance, CoastStat stat)
        {
            if (shore == null) return null;
            return (pts, size) =>
            {
                if (CoastGuard.InlandOk(pts, size, clearance, shore, cfg.DeltaShoreDepth)) return true;
                CountCoast(stat);
                return false;
            };
        }

        /// <summary>
        /// The delta arm guard (CoastGuard.DeltaArm): half of CoastClearance plus the arm's half-width of land along the arm
        /// until its mouth (deltas sit on the coast by nature), and no promontory of more than 2 x (half-width + CoastClearance)
        /// blocks of clearly dry land between the river's own coast point and the arm's mouth.
        /// </summary>
        static Func<List<P2>, float, P2, bool> DeltaCoastGuard(Func<P2, double> shore)
        {
            if (shore == null) return null;
            return (pts, size, riverCoast) =>
            {
                var r = CoastGuard.DeltaArm(pts, size, cfg.CoastClearance * 0.5, shore, cfg.DeltaShoreDepth, riverCoast,
                    CoastBarrierRise, 2 * (size + cfg.CoastClearance));
                if (r == CoastGuard.Refusal.None) return true;
                CountCoast(r == CoastGuard.Refusal.Early ? CoastStat.DeltaArmEarly : CoastStat.DeltaArmOtherSea);
                return false;
            };
        }
    }
}
