using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>River character of a reach (1.1, RiverCharacterEnabled): a sandy bed and banks, a rocky (stony, gravel) one, or a mix of both.</summary>
    public enum RiverCharacterKind { Sandy, Mixed, Rocky }

    /// <summary>Surface material a bed or bank column gets (RiverCharacterSurface). Rock = the local bare rock ("rock-{rock}").</summary>
    public enum CharacterMaterial { None, Sand, Gravel, Cracked, Rock }

    /// <summary>Loose rock on top of a rocky bank column.</summary>
    public enum CharacterLoose { None, Stones, Boulders }

    /// <summary>
    /// 1.1 river character, Layer A and the per-column rules of Layer C. Pure and deterministic (unit tested).
    /// <para>
    /// Layer A (region build): every wet river node gets a rockiness 0..1 (<see cref="Rockiness"/>) from its bank slope and
    /// valley relief on the terrain estimate, its size (small streams are stonier), how close it is to the sources, a per-node
    /// hash and the configured bias. <see cref="Joints"/> averages it with the neighbouring nodes at both ends, so the value
    /// is continuous along the river and never jumps at a node join.
    /// </para>
    /// <para>
    /// Layer C (chunk pass): a column's rockiness is the node's value at its place along the carved centre line
    /// (<see cref="Along"/>), leaned by the local rock (<see cref="RockLean"/>: soft sedimentary rock sandier, hard crystalline
    /// rock stonier) and broad world noise, so the sandy/stony border wanders instead of following the river straight.
    /// <see cref="Bed"/> and <see cref="Bank"/> pick the block; the bank strip is <see cref="BankWidth"/> wide (noisy along
    /// the river) with a dithered outer block (<see cref="InStrip"/>), so the edge blends into the ground around it.
    /// </para>
    /// </summary>
    public static class RiverCharacter
    {
        /// <summary>Below this rockiness a reach is sandy; at or above <see cref="RockyFrom"/> it is rocky; mixed in between.</summary>
        public const double SandyBelow = 0.42, RockyFrom = 0.58;
        /// <summary>Weights of the Layer A terms (they add up to 1; the bias is added on top).</summary>
        public const double SlopeWeight = 0.40, ReliefWeight = 0.20, SizeWeight = 0.15, HeadwaterWeight = 0.15, HashWeight = 0.10;
        /// <summary>Bank slope (mean blocks per block along both banks) from which a reach starts / is fully stony by slope.</summary>
        public const double SlopeLow = 0.01, SlopeHigh = 0.12;
        /// <summary>Valley relief (blocks of ground above the sea beside the river) from which / to which the relief term rises.</summary>
        public const double ReliefLow = 3, ReliefHigh = 40;
        /// <summary>Strength of the broad per-column noise on the rockiness (+- half of this).</summary>
        public const double NoiseAmp = 0.3;
        /// <summary>How far the local rock leans the rockiness.</summary>
        public const double RockLeanAmount = 0.15;

        static double Clamp01(double v) => double.IsNaN(v) ? 0.5 : Math.Clamp(v, 0, 1);

        static double Smooth(double lo, double hi, double v)
        {
            double t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
            return t * t * (3 - 2 * t);
        }

        /// <summary>
        /// Rockiness 0..1 of one river node. <paramref name="bankSlope"/>: mean ground slope along both banks (NaN = unknown,
        /// counted as gentle-ish 0.4); <paramref name="relief"/>: ground height above the sea beside the river (NaN = 0.4);
        /// <paramref name="sizeShare"/>: the node's half-width / Rivers' maxSize; <paramref name="headwater"/>: 0 at the mouth's
        /// upstream reach, 1 at a source; <paramref name="hash"/>: 0..1 per node; <paramref name="bias"/>: -1..1, added.
        /// </summary>
        public static double Rockiness(double bankSlope, double relief, double sizeShare, double headwater, double hash, double bias)
        {
            double s = double.IsNaN(bankSlope) ? 0.4 : Smooth(SlopeLow, SlopeHigh, bankSlope);
            double r = double.IsNaN(relief) ? 0.4 : Smooth(ReliefLow, ReliefHigh, relief);
            double z = 1 - Clamp01(sizeShare);
            double v = SlopeWeight * s + ReliefWeight * r + SizeWeight * z + HeadwaterWeight * Clamp01(headwater) + HashWeight * Clamp01(hash)
                + (double.IsNaN(bias) ? 0 : bias);
            return Math.Clamp(v, 0, 1);
        }

        public static RiverCharacterKind Classify(double rockiness) =>
            rockiness < SandyBelow ? RiverCharacterKind.Sandy : rockiness >= RockyFrom ? RiverCharacterKind.Rocky : RiverCharacterKind.Mixed;

        /// <summary>
        /// Node values to the values at each node's two ends: Start (downstream) is the mean with the parent, End (upstream) the
        /// mean with the main child (Hierarchy.MainChild); an end without such a neighbour (or a NaN one) keeps the node's own
        /// value. Neighbouring nodes then meet at the same value where they join on the main stem.
        /// </summary>
        public static (double start, double end)[] Joints(IReadOnlyList<NetNode> net, Hierarchy h, double[] value)
        {
            var r = new (double, double)[net.Count];
            for (int i = 0; i < net.Count; i++)
            {
                double v = value[i];
                if (double.IsNaN(v)) { r[i] = (double.NaN, double.NaN); continue; }
                int p = net[i].Parent;
                double s = p >= 0 && p < value.Length && !double.IsNaN(value[p]) ? (v + value[p]) * 0.5 : v;
                int c = h?.MainChild != null && i < h.MainChild.Length ? h.MainChild[i] : -1;
                double e = c >= 0 && c < value.Length && !double.IsNaN(value[c]) ? (v + value[c]) * 0.5 : v;
                r[i] = (s, e);
            }
            return r;
        }

        /// <summary>Headwater term per node: 1 - upstream length / the longest upstream length of the river (0 at the mouth, near 1 at sources).</summary>
        public static double Headwater(Hierarchy h, int i)
        {
            if (h?.Upstream == null || i < 0 || i >= h.Upstream.Length) return 0.5;
            double max = 0;
            foreach (var u in h.Upstream) if (u > max) max = u;
            return max <= 1e-9 ? 0.5 : Math.Clamp(1 - h.Upstream[i] / max, 0, 1);
        }

        /// <summary>The rockiness at fraction <paramref name="t"/> (0 = Start, 1 = End) along a node, plus the local lean and noise, clamped.</summary>
        public static double Along(double start, double end, double t, double rockLean, double noise01)
        {
            t = Math.Clamp(double.IsNaN(t) ? 0.5 : t, 0, 1);
            double v = start + (end - start) * t + rockLean + NoiseAmp * (Clamp01(noise01) - 0.5);
            return Math.Clamp(v, 0, 1);
        }

        static readonly HashSet<string> SoftRocks = new HashSet<string>(StringComparer.Ordinal)
            { "sandstone", "claystone", "shale", "chalk", "limestone", "conglomerate" };
        static readonly HashSet<string> HardRocks = new HashSet<string>(StringComparer.Ordinal)
            { "granite", "basalt", "andesite", "peridotite", "kimberlite", "slate", "phyllite" };

        /// <summary>
        /// How the local rock (the name in "rock-{name}", WaterRules.RockOf) leans the rockiness: soft sedimentary rock
        /// weathers to sand (-), hard igneous and metamorphic rock to gravel and stones (+), any other (or unknown) rock 0.
        /// Names that do not exist in the game simply never match.
        /// </summary>
        public static double RockLean(string rock)
        {
            if (string.IsNullOrEmpty(rock)) return 0;
            if (SoftRocks.Contains(rock)) return -RockLeanAmount;
            if (HardRocks.Contains(rock)) return RockLeanAmount;
            return 0;
        }

        /// <summary>Bank strip width at a column: the configured width scaled by noise (0.6..1.4) and wider on sandy reaches (1.25 at r = 0, 0.75 at r = 1).</summary>
        public static double BankWidth(double baseWidth, double noise01, double rockiness)
        {
            if (!(baseWidth > 0)) return 0;
            return baseWidth * (0.6 + 0.8 * Clamp01(noise01)) * (1.25 - 0.5 * Clamp01(rockiness));
        }

        /// <summary>
        /// Whether a dry column <paramref name="dist"/> blocks from the nearest water column is in the bank strip: always up to
        /// width - 1, never past width, and in the last block with chance (width - dist) by <paramref name="hash01"/>, so the
        /// outer edge is ragged, not a line.
        /// </summary>
        public static bool InStrip(double dist, double width, double hash01)
        {
            if (double.IsNaN(dist) || dist <= 0 || !(width > 0) || dist > width) return false;
            if (dist <= width - 1) return true;
            return hash01 < width - dist;
        }

        /// <summary>Highest bank ground above the water level that still gets the bank material (sandy shores are lower, stony ones reach a bit higher).</summary>
        public static int BankMaxRise(double rockiness) => rockiness >= RockyFrom ? 3 : 2;

        /// <summary>Bed block under the water: sandy = sand (a few gravel patches), mixed = sand and gravel patches, rocky = gravel with patches of cracked rock (no cobblestone: it is a player-made block). <paramref name="fine01"/> = small-scale noise.</summary>
        public static CharacterMaterial Bed(double rockiness, double fine01)
        {
            switch (Classify(rockiness))
            {
                case RiverCharacterKind.Sandy: return fine01 > 0.85 ? CharacterMaterial.Gravel : CharacterMaterial.Sand;
                case RiverCharacterKind.Mixed: return fine01 < 0.5 ? CharacterMaterial.Sand : CharacterMaterial.Gravel;
                default: return fine01 > 0.7 ? CharacterMaterial.Cracked : CharacterMaterial.Gravel;
            }
        }

        /// <summary>Bank block: sandy = sand; mixed = sand at the water (1.5 blocks), sand and gravel patches beyond; rocky = gravel with patches of bare rock.</summary>
        public static CharacterMaterial Bank(double rockiness, double distToWater, double fine01)
        {
            switch (Classify(rockiness))
            {
                case RiverCharacterKind.Sandy: return CharacterMaterial.Sand;
                case RiverCharacterKind.Mixed: return distToWater <= 1.5 || fine01 < 0.5 ? CharacterMaterial.Sand : CharacterMaterial.Gravel;
                default: return fine01 > 0.75 ? CharacterMaterial.Rock : CharacterMaterial.Gravel;
            }
        }

        /// <summary>Sparse loose rock on rocky bank columns only (2% boulders, 5% stones).</summary>
        public static CharacterLoose Loose(double rockiness, double hash01)
        {
            if (Classify(rockiness) != RiverCharacterKind.Rocky) return CharacterLoose.None;
            if (hash01 < 0.02) return CharacterLoose.Boulders;
            if (hash01 < 0.07) return CharacterLoose.Stones;
            return CharacterLoose.None;
        }

        /// <summary>
        /// Block codes for a material on rock <paramref name="rock"/>, most wanted first, with granite fallbacks (codes verified
        /// in the game: sand-{rock}, gravel-{rock}, crackedrock-{rock} (survival blocktypes/stone/crackedrock.json); rock-{rock} is the block the rock name was read from). No cobblestone: it is a
        /// player-made block (1.1.0-dev.30).
        /// </summary>
        public static string[] Codes(CharacterMaterial m, string rock)
        {
            string r = string.IsNullOrEmpty(rock) ? "granite" : rock;
            switch (m)
            {
                case CharacterMaterial.Sand: return new[] { "sand-" + r, "sand-granite" };
                case CharacterMaterial.Gravel: return new[] { "gravel-" + r, "gravel-granite" };
                case CharacterMaterial.Cracked: return new[] { "crackedrock-" + r, "crackedrock-granite", "gravel-" + r, "gravel-granite" };
                case CharacterMaterial.Rock: return new[] { "rock-" + r, "gravel-" + r, "gravel-granite" };
                default: return Array.Empty<string>();
            }
        }
    }

    /// <summary>
    /// One river node as the chunk pass sees it: its carved centre line (RiversAdapter.Polyline) in WORLD coordinates, from
    /// Start (downstream) to End (upstream), with the half-width and rockiness at both ends.
    /// </summary>
    public sealed class CharacterZone
    {
        readonly P2[] pts;
        readonly double[] cum;
        public readonly double StartSize, EndSize, RockStart, RockEnd;
        public readonly double MinX, MinZ, MaxX, MaxZ;
        public double Length => cum[^1];

        public CharacterZone(IReadOnlyList<P2> worldPoints, double startSize, double endSize, double rockStart, double rockEnd, double reach)
        {
            if (worldPoints == null || worldPoints.Count < 2) throw new ArgumentException("a zone needs at least two points");
            var list = new List<P2> { worldPoints[0] };
            for (int i = 1; i < worldPoints.Count; i++) if ((worldPoints[i] - list[^1]).Length > 1e-6) list.Add(worldPoints[i]);
            if (list.Count < 2) list.Add(list[0] + new P2(0, 1e-3));
            pts = list.ToArray();
            cum = new double[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).Length;
            StartSize = startSize; EndSize = endSize; RockStart = rockStart; RockEnd = rockEnd;
            double r = Math.Max(startSize, endSize) + Math.Max(0, reach);
            double minX = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxZ = double.MinValue;
            foreach (var p in pts) { minX = Math.Min(minX, p.X); minZ = Math.Min(minZ, p.Z); maxX = Math.Max(maxX, p.X); maxZ = Math.Max(maxZ, p.Z); }
            MinX = minX - r; MinZ = minZ - r; MaxX = maxX + r; MaxZ = maxZ + r;
        }

        public IReadOnlyList<P2> Points => pts;

        /// <summary>
        /// Distance from (x, z) to the carved centre line (clamped to the line: nothing past its ends) and where along it the
        /// nearest point lies, as a fraction 0 (Start) .. 1 (End).
        /// </summary>
        public (double dist, double t) Nearest(double x, double z)
        {
            double best = double.MaxValue, bestAlong = 0;
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                double dx = b.X - a.X, dz = b.Z - a.Z, l2 = dx * dx + dz * dz;
                double t = l2 < 1e-12 ? 0 : Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / l2, 0, 1);
                double px = a.X + dx * t - x, pz = a.Z + dz * t - z;
                double d = Math.Sqrt(px * px + pz * pz);
                if (d < best) { best = d; bestAlong = cum[i] + Math.Sqrt(l2) * t; }
            }
            double len = Length;
            return (best, len > 1e-9 ? bestAlong / len : 0);
        }

        /// <summary>Half-width at fraction t.</summary>
        public double HalfAt(double t) => StartSize + (EndSize - StartSize) * Math.Clamp(t, 0, 1);

        /// <summary>Blocks from (x, z) to the channel edge (centre-line distance - half-width; negative inside) and the fraction along.</summary>
        public (double edge, double t) Edge(double x, double z)
        {
            var (d, t) = Nearest(x, z);
            return (d - HalfAt(t), t);
        }
    }
}
