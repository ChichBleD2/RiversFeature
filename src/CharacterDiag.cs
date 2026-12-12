using System;
using System.Collections.Concurrent;
using System.Text;
using RiverFeatures.Rivers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RiverFeatures
{
    /// <summary>Why the river character pass did or did not change a column (CharacterDiag).</summary>
    public enum CharWhy : byte
    {
        None = 0, Bed, Bank, OtherFeature, NearLake, BedBeyondReach, Structure, NotNatural, NoBlockCode, WaterOnGround,
        NoBankWidth, OutsideBankStrip, BankTooHighOrLow, OpenBelow, ReadFailed, OutsidePatch
    }

    /// <summary>
    /// 1.1.0-dev.33, for /rfprobe: the river character pass notes, for every column within reach of a character zone in
    /// chunks generated this session, what it did there and why (CharWhy) with the reach's class (sandy / mixed / rocky).
    /// /rfprobe shows the note of each probed column. Session memory only, capped at MaxNotes columns. Read-only.
    /// </summary>
    public static class CharacterDiag
    {
        public const int MaxNotes = 3_000_000;
        static readonly ConcurrentDictionary<long, ushort> notes = new ConcurrentDictionary<long, ushort>();

        static long Key(int wx, int wz) => ((long)wx << 32) | (uint)wz;

        /// <summary>Packs a note: low byte = reason, high byte = class + 1 (0 = unknown). Pure.</summary>
        public static ushort Pack(CharWhy why, RiverCharacterKind? kind) => (ushort)((byte)why | ((kind.HasValue ? (int)kind.Value + 1 : 0) << 8));

        public static (CharWhy Why, RiverCharacterKind? Kind) Unpack(ushort v)
        {
            int k = v >> 8;
            return ((CharWhy)(v & 0xFF), k == 0 ? null : (RiverCharacterKind)(k - 1));
        }

        public static void Note(int wx, int wz, CharWhy why, RiverCharacterKind? kind = null)
        {
            if (notes.Count >= MaxNotes) return;
            notes[Key(wx, wz)] = Pack(why, kind);
        }

        public static bool TryGet(int wx, int wz, out CharWhy why, out RiverCharacterKind? kind)
        {
            why = CharWhy.None; kind = null;
            if (!notes.TryGetValue(Key(wx, wz), out var v)) return false;
            (why, kind) = Unpack(v);
            return true;
        }

        public static void Clear() => notes.Clear();

        public static string Describe(CharWhy why) => why switch
        {
            CharWhy.Bed => "bed changed",
            CharWhy.Bank => "bank changed",
            CharWhy.OtherFeature => "skipped: another feature already shaped it (delta, braid, rapid, fan or lake)",
            CharWhy.NearLake => "skipped: next to a lake",
            CharWhy.BedBeyondReach => "skipped: bed beyond the noisy reach past the channel edge",
            CharWhy.Structure => "skipped: structure footprint (or its bank margin)",
            CharWhy.NotNatural => "skipped: top block is not natural ground",
            CharWhy.NoBlockCode => "skipped: no block for this rock",
            CharWhy.WaterOnGround => "skipped: water stands on this ground (not a bed)",
            CharWhy.NoBankWidth => "skipped: bank strip width 0 here",
            CharWhy.OutsideBankStrip => "skipped: dry, outside the bank strip",
            CharWhy.BankTooHighOrLow => "skipped: bank too high or low above the water",
            CharWhy.OpenBelow => "skipped: open block below (sand would fall)",
            CharWhy.ReadFailed => "skipped: block read failed",
            CharWhy.OutsidePatch => "left as Rivers' bed: between the character patches (RiverCharacterBedCover)",
            _ => "no note",
        };
    }
}
