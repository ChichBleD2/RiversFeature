using System;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1 rapids, lateral flow: the rapid's main flow corridor (the open lane of Layer C and the deeper groove of Layer B)
    /// leans toward one bank instead of staying in the middle. Coordinates are the rapid's own: <c>along</c> = blocks along
    /// its axis from A (the downstream ramp start), <c>side</c> = signed blocks across it (positive to the left of A -&gt; B,
    /// as RapidZone.FrameSigned and the cross product of the axis with the point).
    /// <para>
    /// The corridor centre is 0 on the ramps, eases out to <see cref="Offset"/> over <see cref="Ease"/> blocks at each end of
    /// the band (smoothstep), with a gentle sway on top, both scaled by the ease so nothing jumps at the band's ends. Its outer
    /// edge (centre + CorridorHalf) always keeps <see cref="Clearance"/> from the channel edge, so the groove
    /// never cuts into a steep bank. The groove is a cosine profile <see cref="GrooveHalf"/> blocks to each side, whose slope
    /// (GrooveDepth x pi / (2 x GrooveHalf)) and the corridor's sideways drift per block along both stay under one block, so
    /// no two neighbouring bed columns differ by more than one block. Pure and deterministic.
    /// </para>
    /// </summary>
    public sealed record RapidCorridor
    {
        /// <summary>
        /// Half-width of the guaranteed open lane: the clear width is max(5, 0.3 x channel width) blocks. No rock is placed in
        /// it or within one column of its edge.
        /// </summary>
        public static double LaneHalf(double half) => Math.Max(2.5, 0.3 * half);

        /// <summary>Half-width of the corridor: the lane, its one-column rock-free margin and the groove all fit inside.</summary>
        public static double CorridorHalf(double half) => Math.Max(GrooveHalf, LaneHalf(half) + 1);
        /// <summary>Half-width of the groove's cosine profile; at depth 2 its steepest slope is 2 x pi / 13 = 0.48 blocks per block.</summary>
        public const double GrooveHalf = 6.5;
        /// <summary>Offset magnitude as a share of the channel half-width (before the clearance clamp).</summary>
        public const double MinShare = 0.25, MaxShare = 0.55;

        public double Half, Lane, Offset, BandFrom, BandTo, Ease, SwayAmp, SwayWave = 64, SwayPhase, GrooveDepth;

        /// <summary>Least distance (blocks) from the corridor's outer edge to the channel edge: max(3, 0.15 x channel width).</summary>
        public static double Clearance(double half) => Math.Max(3, 0.3 * half);

        /// <summary>Largest |centre| that keeps the corridor Clearance from the channel edge (0 on narrow channels).</summary>
        public static double MaxOffset(double half) => Math.Max(0, half - CorridorHalf(half) - Clearance(half));

        /// <summary>
        /// The corridor of a rapid with channel half-width <paramref name="half"/>, band <paramref name="bandFrom"/>..<paramref name="bandTo"/>
        /// (blocks from A), from three hashes in [0, 1): <paramref name="hSide"/> (&lt; 0.5 = left), <paramref name="hShare"/>
        /// (offset share), <paramref name="hSway"/> (sway wave and phase).
        /// </summary>
        public static RapidCorridor Make(double half, double bandFrom, double bandTo, int grooveDepth, double hSide, double hShare, double hSway)
        {
            double band = Math.Max(0, bandTo - bandFrom);
            double ease = Math.Clamp(band * 0.3, 8, 20);
            ease = Math.Min(ease, band * 0.5);
            double max = MaxOffset(half);
            // Drift per block along stays under ~1: smoothstep's steepest slope is 1.5 x offset / ease.
            double mag = Math.Min((MinShare + (MaxShare - MinShare) * hShare) * half, Math.Min(max, ease * 0.5));
            if (!(mag > 0)) mag = 0;
            double sign = hSide < 0.5 ? 1 : -1;
            double sway = Math.Min(1.0, Math.Max(0, max - mag));
            if (ease < 4) { mag = 0; sway = 0; }
            return new RapidCorridor
            {
                Half = half, Lane = LaneHalf(half), Offset = sign * mag, BandFrom = bandFrom, BandTo = bandTo, Ease = Math.Max(ease, 1),
                SwayAmp = sway, SwayWave = 64 + 32 * hSway, SwayPhase = 2 * Math.PI * hSway, GrooveDepth = Math.Max(0, grooveDepth),
            };
        }

        /// <summary>The side the flow leans to: +1 left, -1 right, 0 centred.</summary>
        public int Bias => Offset > 0 ? 1 : Offset < 0 ? -1 : 0;

        /// <summary>0 outside the band, smoothstep up over Ease at its downstream end and down over Ease at its upstream end.</summary>
        public double EaseAt(double along)
        {
            if (along <= BandFrom || along >= BandTo) return 0;
            double t = Math.Min(1, Math.Min(along - BandFrom, BandTo - along) / Ease);
            return t * t * (3 - 2 * t);
        }

        /// <summary>Corridor centre (signed blocks across) at <paramref name="along"/>.</summary>
        public double Centre(double along)
        {
            double e = EaseAt(along);
            if (e <= 0) return 0;
            return e * (Offset + SwayAmp * Math.Sin(2 * Math.PI * along / SwayWave + SwayPhase));
        }

        /// <summary>Extra groove depth (blocks) at a column: GrooveDepth on the corridor centre, cosine down to 0 at GrooveHalf.</summary>
        public double GrooveAt(double along, double side)
        {
            if (GrooveDepth <= 0) return 0;
            double u = Math.Abs(side - Centre(along)) / GrooveHalf;
            if (u >= 1) return 0;
            return GrooveDepth * (0.5 + 0.5 * Math.Cos(Math.PI * u));
        }
    }
}
