using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using OpenTK.Mathematics;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// Dry channels (flight test 7): dry rivers (wadis) and dry oxbows. They are ordinary Rivers nodes, so Rivers lays out,
    /// carves and gravels them like any channel, but their carving depth is capped: Rivers carves a channel column from
    /// (sea + heightBoost - depth) up (read from IL, RiversApi.ShouldBeCarved / NewGenTerra), with depth = bankFactor x
    /// (map height - sea) and water only below sea level. Capping bankFactor at (heightBoost - DryFloorAboveSea) / (map height -
    /// sea) keeps the channel floor DryFloorAboveSea blocks above the sea: a dry, gravelled channel, never water. A dry river's
    /// mouth node also fades its depth to 0 over its downstream 60%, so the wadi runs out into nowhere instead of reaching the
    /// sea. Postfixes on RiverGenerator.SampleSelf / SampleConnector cap only the bank factor this node added.
    /// </summary>
    public static class DryChannels
    {
        /// <summary>One capped node. Cap: its own bank-factor cap (NaN = the dry cap); shallow deltas use a cap a few blocks below the sea.</summary>
        public sealed class Info
        {
            public bool FadeDownstream, RelaxUpstream, Groove; public Vector2d Start, End; public double Cap = double.NaN;
            /// <summary>Flight test 16: riffles along a relaxing stretch: amplitude (0..0.35 of the rise), waves along it, phase (radians).</summary>
            public double Amp, Waves = 1, Phase;
            /// <summary>Flight test 16b: this node's own groove depth (bank-factor units); NaN = no groove.</summary>
            public double GrooveBank = double.NaN;
            /// <summary>
            /// Flight test 17: where this node's Start lies along a relaxing stretch, as a fraction of the stretch
            /// (path distance past its start / its length). With one Info per node, Start..End along that node, the rise
            /// follows the river's path instead of one straight line (a bending river stayed shallow for kilometres).
            /// </summary>
            public double T0;
            /// <summary>
            /// 1.1 rapids: a band profile along Start..End (the node's axis, blocks past Start): Cap inside BandFrom..BandTo,
            /// rising by RateIn (downstream) / RateOut (upstream) bank-factor units per block outside it (Rapids.BandCap).
            /// </summary>
            public bool Band; public double BandFrom, BandTo, RateIn, RateOut;
            /// <summary>
            /// 1.1 rapids, lateral flow: the groove follows this corridor instead of the channel centre. CorridorFrom: where the
            /// rapid's A lies along Start..End (blocks); BankPerBlock: bank-factor units per block of depth.
            /// </summary>
            public RapidCorridor Corridor; public double CorridorFrom, BankPerBlock;
            /// <summary>1.1 rapids: the carved centre line (Rivers-local); when set, along and across come from it (band and groove alike).</summary>
            public RapidPath Path;
            /// <summary>1.1.0-dev.12: delta depth clamps this node is near (a target max depth inside each delta's footprint).</summary>
            public List<DepthClamp> Clamps;
        }

        /// <summary>
        /// 1.1.0-dev.12: a delta's depth clamp. Rivers combines the banks of overlapping nodes as max(own, incoming), so a
        /// column is as deep as its deepest node: where a tributary, a trace pocket or the full-width stem crossed a delta
        /// whose arms are capped shallow, that node carved a pit into the delta plain. Every node near a delta gets this clamp:
        /// inside the footprint (capsules around the arms and the stem from the apex to the mouth, radius = width + Pad) its
        /// own bank is held to <see cref="Bank"/> (the deepest the delta's own channels go), eased off over Ramp blocks outside.
        /// A target depth, not an extra cut: it never deepens anything. Rivers-local coordinates.
        /// </summary>
        public sealed class DepthClamp
        {
            public const double Pad = 8, DefaultRamp = 48;
            readonly List<(Vector2d a, Vector2d b, double r)> segs = new List<(Vector2d, Vector2d, double)>();
            double minX = double.PositiveInfinity, minZ = double.PositiveInfinity, maxX = double.NegativeInfinity, maxZ = double.NegativeInfinity;
            /// <summary>Clamp bank factor; NaN = the full bank of MaxSize (Rivers' own formula, read from the generator).</summary>
            public double Bank = double.NaN;
            public float MaxSize;
            public double Ramp = DefaultRamp;

            public int Count => segs.Count;

            public void Add(double ax, double az, double bx, double bz, double halfWidth)
            {
                double r = Math.Max(0, halfWidth) + Pad;
                segs.Add((new Vector2d(ax, az), new Vector2d(bx, bz), r));
                minX = Math.Min(minX, Math.Min(ax, bx) - r); maxX = Math.Max(maxX, Math.Max(ax, bx) + r);
                minZ = Math.Min(minZ, Math.Min(az, bz) - r); maxZ = Math.Max(maxZ, Math.Max(az, bz) + r);
            }

            /// <summary>Whether the segment a..b (half-width w) comes within the footprint plus its ramp (bounding boxes).</summary>
            public bool Near(double ax, double az, double bx, double bz, double w)
            {
                double m = Ramp + w;
                return Math.Max(ax, bx) + m >= minX && Math.Min(ax, bx) - m <= maxX && Math.Max(az, bz) + m >= minZ && Math.Min(az, bz) - m <= maxZ;
            }

            /// <summary>Distance (blocks) from p to the footprint's edge: 0 or less inside. Pure.</summary>
            public double Outside(double x, double z)
            {
                if (x < minX - Ramp || x > maxX + Ramp || z < minZ - Ramp || z > maxZ + Ramp) return double.PositiveInfinity;
                double best = double.PositiveInfinity;
                foreach (var (a, b, r) in segs)
                {
                    double abx = b.X - a.X, abz = b.Y - a.Y, l2 = abx * abx + abz * abz;
                    double t = l2 < 1e-9 ? 0 : Math.Clamp(((x - a.X) * abx + (z - a.Y) * abz) / l2, 0, 1);
                    double dx = x - (a.X + abx * t), dz = z - (a.Y + abz * t);
                    best = Math.Min(best, Math.Sqrt(dx * dx + dz * dz) - r);
                }
                return best;
            }

            /// <summary>The bank cap at (x, z) from this clamp: +infinity where it does not reach.</summary>
            public double CapAt(double x, double z, double rDepth, double bDepth)
            {
                double bank = !double.IsNaN(Bank) ? Bank : Math.Max(Math.Sqrt(Math.Max(0, MaxSize)) * rDepth, bDepth);
                return bank > 0 ? ClampCap(bank, Outside(x, z), Ramp) : double.PositiveInfinity;
            }
        }

        /// <summary>
        /// 1.1.0-dev.12: a depth clamp's cap at <paramref name="outside"/> blocks past the footprint: <paramref name="bank"/>
        /// inside, rising smoothly (bank / (1 - smoothstep)) to no cap at <paramref name="ramp"/> blocks out. Pure.
        /// </summary>
        public static double ClampCap(double bank, double outside, double ramp)
        {
            if (outside <= 0) return bank;
            if (!(ramp > 0) || outside >= ramp) return double.PositiveInfinity;
            double t = outside / ramp, s = t * t * (3 - 2 * t);
            return s >= 1 ? double.PositiveInfinity : bank / (1 - s);
        }

        /// <summary>
        /// 1.1.0-dev.12: adds <paramref name="clamp"/> to the node: to its own Info (beside any clamp already there), or to
        /// a new Info that caps nothing else (Cap = +infinity) when the node has none.
        /// </summary>
        public static void AddClamp(object node, DepthClamp clamp)
        {
            if (node == null || clamp == null) return;
            if (nodes.TryGetValue(node, out var info))
            {
                // Infos are shared by a chain's nodes: the list is replaced, never changed in place (other threads may read it).
                var list = info.Clamps == null ? new List<DepthClamp>() : new List<DepthClamp>(info.Clamps);
                if (list.Contains(clamp)) return;
                list.Add(clamp);
                info.Clamps = list;
                return;
            }
            Register(node, new Info { Cap = double.PositiveInfinity, Clamps = new List<DepthClamp> { clamp } });
        }

        /// <summary>Whether a node already has a depth cap registered (dry, delta, mouth fade, braid, rapid).</summary>
        public static bool Has(object node) => node != null && nodes.TryGetValue(node, out _);

        static double riverDepth = double.NaN, baseDepth = double.NaN;

        /// <summary>
        /// Groove depth at a column. Rivers' own bank profile (IL, SampleSelf / SampleConnector) is an ellipse,
        /// bank = max(sqrt(size) x riverDepth, baseDepth) x sqrt(1 - (d / size)^2), so the column's distance d from the
        /// channel's centre line follows from the uncapped bank value. A narrow round-bottomed groove (half-width 1.5 to 3.5
        /// blocks) runs along that centre line, deepest (the node's Info.GrooveBank) in the middle.
        /// </summary>
        public static double GrooveAt(double bank, double size, double rDepth, double bDepth, double grooveBank)
        {
            if (grooveBank <= 0 || size <= 0) return 0;
            double full = Math.Max(Math.Sqrt(size) * rDepth, bDepth);
            if (!(full > 0)) return 0;
            double q = Math.Clamp(bank / full, 0, 1);
            double d = size * Math.Sqrt(1 - q * q);
            double w = Math.Clamp(size * 0.22, 1.5, 3.5);
            if (d >= w) return 0;
            double u = d / w;
            return grooveBank * Math.Sqrt(1 - u * u);
        }

        static void ReadDepths(object generator)
        {
            if (!double.IsNaN(riverDepth) || generator == null) return;
            try
            {
                var t = generator.GetType();
                var fr = t.GetField("riverDepth", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var fb = t.GetField("baseDepth", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                double r = fr != null ? Convert.ToDouble(fr.GetValue(generator)) : 0, b = fb != null ? Convert.ToDouble(fb.GetValue(generator)) : 0;
                baseDepth = b; riverDepth = r;
            }
            catch (Exception) { baseDepth = 0; riverDepth = 0; }
        }

        static readonly ConditionalWeakTable<object, Info> nodes = new ConditionalWeakTable<object, Info>();
        static int count;
        static Func<object, object> segNode;
        public static double Cap = double.NaN;   // bank factor cap, set when the world generator starts

        public static void Bind(FieldInfo segmentNode)
        {
            var p = Expression.Parameter(typeof(object));
            segNode = Expression.Lambda<Func<object, object>>(
                Expression.Convert(Expression.Field(Expression.Convert(p, segmentNode.DeclaringType), segmentNode), typeof(object)), p).Compile();
        }

        public static void Register(object node, Info info)
        {
            if (node == null) return;
            nodes.AddOrUpdate(node, info);
            Interlocked.Increment(ref count);
        }

        /// <summary>Depth cap at a point: Cap, faded to 0 toward a dry river's mouth (smoothstep over the downstream 60%).</summary>
        public static double CapAt(Info info, Vector2d p)
        {
            double cap = double.IsNaN(info.Cap) ? Cap : info.Cap;
            if (info.Band)
            {
                double along;
                if (info.Path != null) along = info.Path.Project(p.X, p.Y).along;
                else
                {
                    var ax = info.End - info.Start;
                    double len = Math.Sqrt(ax.X * ax.X + ax.Y * ax.Y);
                    along = len < 1e-9 ? 0 : ((p.X - info.Start.X) * ax.X + (p.Y - info.Start.Y) * ax.Y) / len;
                }
                return Rapids.BandCap(along, info.BandFrom, info.BandTo, cap, info.RateIn, info.RateOut);
            }
            if (!info.FadeDownstream && !info.RelaxUpstream) return cap;
            var ab = info.End - info.Start;
            double l2 = ab.X * ab.X + ab.Y * ab.Y;
            double t = l2 < 1e-9 ? 1 : Math.Clamp(info.T0 + ((p.X - info.Start.X) * ab.X + (p.Y - info.Start.Y) * ab.Y) / l2 / 0.6, 0, 1);
            double s = t * t * (3 - 2 * t);
            // Flight test 16: riffles, so the rise is not one even ramp. The wobble is zero at both ends (s(1 - s) x 4), so the
            // stretch still starts at the cap and ends at full depth.
            if (info.Amp > 0)
                s = Math.Clamp(s + Math.Min(0.35, info.Amp) * Math.Sin(2 * Math.PI * info.Waves * t + info.Phase) * s * (1 - s) * 4, 0, 1);
            // RelaxUpstream (shallow delta mouth): the cap holds at the downstream end and lifts over the node, so the river bed
            // rises gently into the flat delta instead of stepping up at the node boundary.
            return info.RelaxUpstream ? cap + (1.0 - cap) * s : cap * s;
        }

        /// <summary>Groove of a rapid's corridor at a point (bank-factor units): the point in the rapid's frame (along from A, signed side).</summary>
        public static double CorridorGroove(Info info, Vector2d p)
        {
            if (info.Corridor == null) return 0;
            if (info.Path != null)
            {
                var (s, d) = info.Path.Project(p.X, p.Y);
                return info.Corridor.GrooveAt(s - info.CorridorFrom, d) * info.BankPerBlock;
            }
            var ax = info.End - info.Start;
            double len = Math.Sqrt(ax.X * ax.X + ax.Y * ax.Y);
            if (len < 1e-9 || info.Corridor == null) return 0;
            double ux = ax.X / len, uz = ax.Y / len, px = p.X - info.Start.X, pz = p.Y - info.Start.Y;
            double along = px * ux + pz * uz - info.CorridorFrom, side = ux * pz - uz * px;
            return info.Corridor.GrooveAt(along, side) * info.BankPerBlock;
        }

        static void Apply<T>(object generator, object segment, object incoming, object point, object size, ref T result)
        {
            if (count == 0 || segNode == null || segment == null) return;
            var node = segNode(segment);
            if (node == null || !nodes.TryGetValue(node, out var info)) return;
            double before = incoming is T inc ? Acc<T>.Bank(inc) : 0;
            double after = Acc<T>.Bank(result);
            if (after <= before) return;
            double cap = point is Vector2d v ? CapAt(info, v) : info.Band ? double.NaN : (double.IsNaN(info.Cap) ? Cap : info.Cap);
            if (double.IsNaN(cap)) return;
            if (info.Corridor != null && point is Vector2d pc)
                cap += CorridorGroove(info, pc);
            double gb = double.IsNaN(info.GrooveBank) ? 0 : info.GrooveBank;
            if (info.Groove && gb > 0 && size is float sz)
            {
                ReadDepths(generator);
                cap += GrooveAt(after, sz, riverDepth, baseDepth, gb);
            }
            var clamps = info.Clamps;
            if (clamps != null && point is Vector2d cp)
            {
                ReadDepths(generator);
                foreach (var dc in clamps) cap = Math.Min(cap, dc.CapAt(cp.X, cp.Y, riverDepth, baseDepth));
            }
            if (cap >= after) return;
            Acc<T>.SetBank(ref result, Math.Max(before, Math.Min(after, cap)));
        }

        // SampleSelf(segment, riverSample, point, riverSize, ref closestLine)
        public static void SelfPostfix<T>(object __instance, object[] __args, ref T __result) => Apply(__instance, __args[0], __args[1], __args[2], __args[3], ref __result);
        // SampleConnector(segment, connector, projection, riverSample, point, riverSize, ref closestLine)
        public static void ConnectorPostfix<T>(object __instance, object[] __args, ref T __result) => Apply(__instance, __args[0], __args[3], __args[4], __args[5], ref __result);

        /// <summary>Compiled field access for RiverSample (a struct only known at run time).</summary>
        public static class Acc<T>
        {
            public delegate void Setter(ref T s, double v);
            public static Func<T, double> Bank;
            public static Setter SetBank;

            public static void Init(FieldInfo bank)
            {
                var p = Expression.Parameter(typeof(T));
                Bank = Expression.Lambda<Func<T, double>>(Expression.Field(p, bank), p).Compile();
                var r = Expression.Parameter(typeof(T).MakeByRefType());
                var val = Expression.Parameter(typeof(double));
                SetBank = Expression.Lambda<Setter>(Expression.Assign(Expression.Field(r, bank), val), r, val).Compile();
            }
        }
    }
}
