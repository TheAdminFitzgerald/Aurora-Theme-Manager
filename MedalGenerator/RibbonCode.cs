using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// A ribbon's seed: the whole ribbon (stripes and their colors, symmetry, diagonal stripes, frame and devices) packed
    /// into a short code, so any version of AMG on any machine rebuilds exactly the same medal from it alone (Scott). It
    /// does not depend on the generator: generated, remixed and opened ribbons all get one, and editing the devices
    /// gives a new one.
    ///
    /// The format must never change in a way that alters how existing codes decode. To extend it, add a new format
    /// number and keep decoding the old ones. Bits, most significant first, then Crockford base 32 (no I, L, O or U;
    /// case and those look-alikes are forgiven on input), so it is safe in file names on Windows:
    ///   format 3 bits (1) | horizontal 1 | symmetric 1 [odd 1]
    ///   colors: count-1 4 bits, each 7 bits (index in Screens; 127 = escape followed by 24 bits RGB)
    ///   stripes: count-1 8 bits (only the first half, to the middle, if symmetric), width bits-1 4 bits,
    ///            each stripe: width in units (the ribbon's width is the sum of them), color slot
    ///   diagonal 1 [color slot, width 9 bits and gap 9 bits in 1/320 inch, angle+128 8 bits,
    ///            on stripe 1 [stripe 6 bits] or 0 [from 12 bits, to 12 bits in 1/3200 of the ribbon]]
    ///   format 3 only: dashed lines: color slot, columns-1 4 bits, width and spacing 9 bits each in 1/320 inch,
    ///            rows-1 2 bits, length and gap 9 bits each in 1/320 inch
    ///   frame 2 bits (0 none, 1 gold, 2 silver, 3 bronze)
    ///   devices: count 4 bits, each kind 3 bits, metal 2 bits, then letter 5 / numeral 4 / Roman 5 bits;
    ///            kind 7 is for devices added later: a further kind number 8 bits (Later), metal 2 bits, data length
    ///            5 bits and that many bits of data, so an older AMG can step over a device it doesn't know
    ///   check 10 bits (CRC of the above)
    /// </summary>
    internal static class RibbonCode
    {
        /// <summary>Format 1: no diagonal stripes or one set. Format 2 (diagonals in several stripes): the same, but
        /// the diagonal part is a count (3 bits) and that many diagonals, each as in format 1 after its presence bit.
        /// Seeds with at most one diagonal are written in format 1, so they are what they always were. Format 3 (Scott's
        /// dashed lines): format 2 with the dashes after the diagonals; only a ribbon with dashes is written in it.</summary>
        private const int Format = 1, FormatManyDiagonals = 2, FormatDashes = 3;
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        /// <summary>The screen colors a code names by number. Append only: never reorder or remove one.</summary>
        private static readonly int[] Screens =
        {
            0x000000, 0x001489, 0x00205B, 0x00263A, 0x002D72, 0x003DA5, 0x003E51, 0x004B87, 0x006F62, 0x0072CE,
            0x007A33, 0x00843D, 0x0092BC, 0x009A44, 0x00C1D5, 0x012169, 0x041E42, 0x0C2340, 0x115740, 0x215732,
            0x284734, 0x43B02A, 0x4A7729, 0x4E5B31, 0x54585A, 0x572932, 0x5B7F95, 0x5F259F, 0x603D20, 0x64A70B,
            0x68D2DF, 0x695B24, 0x6F263D, 0x73381D, 0x7A9A01, 0x7BAFD4, 0x7C878E, 0x862633, 0x88DBDF, 0x8B6F4E,
            0x92ACA0, 0x963821, 0x981D97, 0x9ADBE8, 0x9EA2A2, 0xA3C7D2, 0xA4D65E, 0xA50050, 0xA8A9AD, 0xB0AA7E,
            0xB7C9D3, 0xB86125, 0xB9975B, 0xBA0C2F, 0xBFB800, 0xC5E86C, 0xD50032, 0xDDCBA4, 0xE2B41E, 0xE35205,
            0xE4002B, 0xF2C75C, 0xFA4616, 0xFBDD40, 0xFC4C02, 0xFDD26E, 0xFDDA24, 0xFF585D, 0xFF9E1B, 0xFFC658,
            0xFFC72C, 0xFFCD00, 0xFFD100, 0xFFFFFF,
        };
        private const int Escape = 127;

        // Fixed numbers for the enums, so renaming or reordering them never changes a code.
        private static readonly DeviceKind[] Kinds =
            { DeviceKind.Star, DeviceKind.OakLeaf, DeviceKind.Letter, DeviceKind.Arrowhead, DeviceKind.Hourglass, DeviceKind.Numeral, DeviceKind.Roman };
        private static readonly Metal[] Metals = { Metal.Gold, Metal.Silver, Metal.Bronze };
        /// <summary>Kind 7 then a number from this list: devices added after the first seven. Append only.
        /// A new device's own data (a letter, a count) goes in its data bits.</summary>
        private static readonly DeviceKind[] Later = { DeviceKind.Cross, DeviceKind.Skull, DeviceKind.Numeral, DeviceKind.Roman, DeviceKind.Symbol };
        // Numerals over 9 and Roman numerals over 31 (Scott: typed in, several digits as one device) don't fit their first
        // form's bits: they are written as later devices 2 and 3, the value in the data bits.
        private const int LaterKind = 7;

        // ---- Encoding --------------------------------------------------------------------------------------------------

        public static string Encode(Ribbon r)
        {
            var w = new BitWriter();
            var diagonals = r.Diagonals.Take(7).ToList();
            bool dashed = r.Dashes != null;
            bool many = diagonals.Count > 1 || dashed;
            w.Write(dashed ? FormatDashes : many ? FormatManyDiagonals : Format, 3);
            w.Write(r.Direction == StripeDirection.Horizontal ? 1 : 0, 1);

            var units = Units(r.Stripes.Select(s => s.Inches).ToList());
            var colors = new List<int>();
            int Slot(Cable c)
            {
                int rgb = c.Color.ToArgb() & 0xFFFFFF, i = colors.IndexOf(rgb);
                if (i < 0) { colors.Add(rgb); i = colors.Count - 1; }
                return i;
            }
            var slots = r.Stripes.Select(s => Slot(s.Cable)).ToList();
            var diagonalSlots = diagonals.Select(d => Slot(d.Cable)).ToList();
            int dashSlot = dashed ? Slot(r.Dashes.Cable) : 0;

            int n = units.Count;
            bool symmetric = n > 1 && Enumerable.Range(0, n / 2).All(i => units[i] == units[n - 1 - i] && slots[i] == slots[n - 1 - i]);
            w.Write(symmetric ? 1 : 0, 1);
            int written = n;
            if (symmetric)
            {
                w.Write(n % 2, 1);
                written = (n + 1) / 2;
            }

            w.Write(colors.Count - 1, 4);
            foreach (int rgb in colors)
            {
                int i = Array.IndexOf(Screens, rgb);
                if (i >= 0)
                    w.Write(i, 7);
                else
                {
                    w.Write(Escape, 7);
                    w.Write(rgb, 24);
                }
            }

            int slotBits = Bits(colors.Count - 1);
            int widthBits = Bits(units.Take(written).Max());
            w.Write(written - 1, 8);
            w.Write(widthBits - 1, 4);
            for (int i = 0; i < written; i++)
            {
                w.Write(units[i], widthBits);
                w.Write(slots[i], slotBits);
            }

            if (many)
                w.Write(diagonals.Count, 3);
            else
                w.Write(diagonals.Count, 1);
            for (int k = 0; k < diagonals.Count; k++)
            {
                var d = diagonals[k];
                w.Write(diagonalSlots[k], slotBits);
                w.Write(Clamp((int)Math.Round(d.Width * 320), 0, 511), 9);
                w.Write(Clamp((int)Math.Round(d.Gap * 320), 0, 511), 9);
                w.Write(Clamp((int)Math.Round(d.Angle) + 128, 0, 255), 8);
                int on = StripeUnder(units, d.From, d.To);
                w.Write(on >= 0 ? 1 : 0, 1);
                if (on >= 0)
                    w.Write(on, 6);
                else
                {
                    w.Write(Clamp((int)Math.Round(d.From / StyleData.RibbonInches * 3200), 0, 4095), 12);
                    w.Write(Clamp((int)Math.Round(d.To / StyleData.RibbonInches * 3200), 0, 4095), 12);
                }
            }

            if (dashed)
            {
                var d = r.Dashes;
                w.Write(dashSlot, slotBits);
                w.Write(Clamp(d.Columns - 1, 0, 15), 4);
                w.Write(Clamp((int)Math.Round(d.Width * 320), 0, 511), 9);
                w.Write(Clamp((int)Math.Round(d.Spacing * 320), 0, 511), 9);
                w.Write(Clamp(d.Rows - 1, 0, 3), 2);
                w.Write(Clamp((int)Math.Round(d.Length * 320), 0, 511), 9);
                w.Write(Clamp((int)Math.Round(d.Gap * 320), 0, 511), 9);
            }

            w.Write(r.Frame.HasValue ? 1 + Array.IndexOf(Metals, r.Frame.Value) : 0, 2);

            var devices = r.Devices.Take(15).ToList();
            w.Write(devices.Count, 4);
            foreach (var d in devices)
            {
                bool big = (d.Kind == DeviceKind.Numeral && d.Number > 9) || (d.Kind == DeviceKind.Roman && d.Number > 31);
                int laterIndex = d.Kind == DeviceKind.Numeral || d.Kind == DeviceKind.Roman ? (big ? Array.IndexOf(Later, d.Kind) : -1)
                    : Array.IndexOf(Later, d.Kind);
                if (laterIndex >= 0)
                {
                    // A device added after the first seven: kind 7, its number in Later, metal, its value's bits.
                    int bitsNeeded = 0;
                    for (int v = d.Number; v > 0; v >>= 1) bitsNeeded++;
                    w.Write(LaterKind, 3);
                    w.Write(laterIndex, 8);
                    w.Write(Array.IndexOf(Metals, d.Metal), 2);
                    w.Write(bitsNeeded, 5);
                    w.Write(d.Number, bitsNeeded);
                    continue;
                }
                if (d.Kind == DeviceKind.Unknown)
                {
                    // A device from a newer AMG, written back as it came.
                    w.Write(LaterKind, 3);
                    w.Write(Clamp(d.Number, 0, 255), 8);
                    w.Write(Array.IndexOf(Metals, d.Metal), 2);
                    w.Write(d.PayloadBits, 5);
                    w.Write(d.Payload, d.PayloadBits);
                    continue;
                }
                w.Write(Array.IndexOf(Kinds, d.Kind), 3);
                w.Write(Array.IndexOf(Metals, d.Metal), 2);
                switch (d.Kind)
                {
                    case DeviceKind.Letter: w.Write(Clamp(d.Number, 0, 25), 5); break;
                    case DeviceKind.Numeral: w.Write(Clamp(d.Number, 0, 9), 4); break;
                    case DeviceKind.Roman: w.Write(Clamp(d.Number, 1, 31), 5); break;
                }
            }

            w.Write(Check(w.Bits), 10);
            return w.ToText();
        }

        /// <summary>
        /// The stripe widths as whole units of the ribbon's width: the fewest units (up to 1023) that hold every stripe
        /// exactly (44 for the 1/32-inch grid, the pixel count for a picture read), else 440 units, rounded.
        /// </summary>
        private static List<int> Units(List<double> inches)
        {
            double total = inches.Sum();
            var share = inches.Select(x => x / total).ToList();
            for (int n = 1; n <= 1023; n++)
                if (share.All(f => Math.Abs(f * n - Math.Round(f * n)) < 1e-6 && Math.Round(f * n) >= 1))
                    return share.Select(f => (int)Math.Round(f * n)).ToList();
            return share.Select(f => Math.Max(1, (int)Math.Round(f * 440))).ToList();
        }

        /// <summary>The stripe that spans from..to on the ribbon, or -1.</summary>
        private static int StripeUnder(List<int> units, double from, double to)
        {
            double unit = StyleData.RibbonInches / units.Sum(), at = 0;
            for (int i = 0; i < units.Count && i < 64; i++)
            {
                double next = at + units[i] * unit;
                if (Math.Abs(at - from) < 1e-6 && Math.Abs(next - to) < 1e-6)
                    return i;
                at = next;
            }
            return -1;
        }

        // ---- Decoding --------------------------------------------------------------------------------------------------

        /// <summary>The ribbon a seed stands for; null if it isn't one (mistyped, or from a newer AMG).</summary>
        public static Ribbon Decode(string code, StyleData data)
        {
            try
            {
                var bits = FromText(code);
                if (bits == null)
                    return null;
                var rd = new BitReader(bits);
                int format = rd.Read(3);
                if (format != Format && format != FormatManyDiagonals && format != FormatDashes)
                    return null;
                var r = new Ribbon { Direction = rd.Read(1) == 1 ? StripeDirection.Horizontal : StripeDirection.Vertical };
                bool symmetric = rd.Read(1) == 1, odd = symmetric && rd.Read(1) == 1;

                int colorCount = rd.Read(4) + 1;
                var cables = new List<Cable>();
                for (int i = 0; i < colorCount; i++)
                {
                    int index = rd.Read(7);
                    int rgb = index == Escape ? rd.Read(24) : index < Screens.Length ? Screens[index] : -1;
                    if (rgb < 0)
                        return null;
                    cables.Add(CableFor(Color.FromArgb(255, Color.FromArgb(rgb)), data));
                }

                int slotBits = Bits(colorCount - 1);
                int written = rd.Read(8) + 1, widthBits = rd.Read(4) + 1;
                var units = new List<int>();
                var slots = new List<int>();
                for (int i = 0; i < written; i++)
                {
                    units.Add(rd.Read(widthBits));
                    slots.Add(rd.Read(slotBits));
                }
                if (units.Any(u => u == 0) || slots.Any(s => s >= colorCount))
                    return null;
                if (symmetric)
                    for (int i = written - (odd ? 2 : 1); i >= 0; i--)
                    {
                        units.Add(units[i]);
                        slots.Add(slots[i]);
                    }
                double unit = StyleData.RibbonInches / units.Sum();
                for (int i = 0; i < units.Count; i++)
                    r.Stripes.Add(new Stripe(units[i] * unit, cables[slots[i]]));

                int diagonalCount = format == Format ? rd.Read(1) : rd.Read(3);
                for (int k = 0; k < diagonalCount; k++)
                {
                    int slot = rd.Read(slotBits);
                    var d = new Diagonal { Cable = cables[Math.Min(slot, colorCount - 1)], Width = rd.Read(9) / 320.0, Gap = rd.Read(9) / 320.0, Angle = rd.Read(8) - 128 };
                    if (rd.Read(1) == 1)
                    {
                        int on = rd.Read(6);
                        if (on >= units.Count)
                            return null;
                        d.From = units.Take(on).Sum() * unit;
                        d.To = units.Take(on + 1).Sum() * unit;
                    }
                    else
                    {
                        d.From = rd.Read(12) / 3200.0 * StyleData.RibbonInches;
                        d.To = rd.Read(12) / 3200.0 * StyleData.RibbonInches;
                    }
                    r.Diagonals.Add(d);
                }

                if (format == FormatDashes)
                {
                    int slot = rd.Read(slotBits);
                    if (slot >= colorCount)
                        return null;
                    r.Dashes = new Dashes
                    {
                        Cable = cables[slot], Columns = rd.Read(4) + 1, Width = rd.Read(9) / 320.0, Spacing = rd.Read(9) / 320.0,
                        Rows = rd.Read(2) + 1, Length = rd.Read(9) / 320.0, Gap = rd.Read(9) / 320.0,
                    };
                }

                int frame = rd.Read(2);
                if (frame > 0)
                    r.Frame = Metals[frame - 1];

                int deviceCount = rd.Read(4);
                for (int i = 0; i < deviceCount; i++)
                {
                    int kind = rd.Read(3);
                    if (kind == LaterKind)
                    {
                        int later = rd.Read(8), laterMetal = rd.Read(2), dataBits = rd.Read(5), data2 = rd.Read(dataBits);
                        if (laterMetal >= Metals.Length)
                            return null;
                        if (later < Later.Length)
                            r.Devices.Add(new Device(Later[later], Metals[laterMetal], dataBits > 0 ? data2 : 0));
                        else   // from a newer version: kept as an unknown device, drawn only from a picture's kept shapes
                            r.Devices.Add(new Device(Metals[laterMetal], later, data2, dataBits));
                        continue;
                    }
                    int metal = rd.Read(2);
                    if (kind >= Kinds.Length || metal >= Metals.Length)
                        return null;
                    var k = Kinds[kind];
                    int number = k == DeviceKind.Letter ? rd.Read(5) : k == DeviceKind.Numeral ? rd.Read(4) : k == DeviceKind.Roman ? rd.Read(5) : 0;
                    r.Devices.Add(new Device(k, Metals[metal], number));
                }

                int payload = rd.Position;
                int check = rd.Read(10);
                if (check != Check(bits.Take(payload)) || bits.Count - rd.Position >= 5 || bits.Skip(rd.Position).Any(b => b))
                    return null;
                return r;
            }
            catch (Exception)
            {
                return null;   // ran out of bits: not a seed
            }
        }

        /// <summary>
        /// The ribbon as its seed rebuilds it (stripe widths and colors exactly as the seed holds them), keeping the
        /// generator's number and copy number. Every new ribbon goes through this, so what is shown is what the seed gives.
        /// </summary>
        public static Ribbon Canonical(Ribbon r, StyleData data)
        {
            var c = Decode(Encode(r), data);
            if (c == null)
                return r;
            c.Seed = r.Seed;
            c.Copy = r.Copy;
            c.Kept = r.Kept;   // a picture's kept frame and devices stay with it (through a remix too)
            c.KeptFor = r.KeptFor;
            c.KeptFrame = r.KeptFrame;
            c.Base = r.Base;
            c.Source = r.Source;
            return c;
        }

        /// <summary>A seed found in text: the whole text, or a file name such as AMG-&lt;seed&gt;.png.</summary>
        public static Ribbon FromText(string text, StyleData data)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            // The name part of a path or file name, by hand: Path's methods throw on characters a path can't hold (", <,
            // >, |), and this reads any clipboard text (Scott saw right-click fail on one).
            string t = text.Trim();
            t = t.Substring(Math.Max(t.LastIndexOf('/'), t.LastIndexOf('\\')) + 1);
            if (t.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                t = t.Substring(0, t.Length - 4);
            if (t.StartsWith("AMG-", StringComparison.OrdinalIgnoreCase))
                t = t.Substring(4);
            return Decode(t, data);
        }

        /// <summary>The palette's cable with this screen color, or a cable made for it.</summary>
        private static Cable CableFor(Color color, StyleData data) =>
            data.Palette.FirstOrDefault(p => p.Color.ToArgb() == color.ToArgb())
            ?? new Cable { Id = "", Name = ColorTranslator.ToHtml(color), Color = color };

        // ---- Bits --------------------------------------------------------------------------------------------------------

        private static int Bits(int max)
        {
            int b = 1;
            while ((1 << b) <= max) b++;
            return b;
        }

        private static int Clamp(int v, int lo, int hi) => Math.Max(lo, Math.Min(hi, v));

        /// <summary>A 10-bit CRC (polynomial 0x233) of the bits, so a mistyped seed is refused, not misread.</summary>
        private static int Check(IEnumerable<bool> bits)
        {
            int crc = 0x3FF;
            foreach (bool b in bits)
            {
                bool top = ((crc >> 9) & 1) == 1;
                crc = (crc << 1) & 0x3FF;
                if (top ^ b)
                    crc ^= 0x233;
            }
            return crc;
        }

        private static List<bool> FromText(string code)
        {
            var bits = new List<bool>();
            foreach (char ch in code.Trim().ToUpperInvariant())
            {
                char c = ch == 'O' ? '0' : ch == 'I' || ch == 'L' ? '1' : ch;
                int v = Alphabet.IndexOf(c);
                if (v < 0)
                    return null;
                for (int k = 4; k >= 0; k--)
                    bits.Add(((v >> k) & 1) == 1);
            }
            return bits.Count == 0 ? null : bits;
        }

        private sealed class BitWriter
        {
            public List<bool> Bits { get; } = new List<bool>();

            public void Write(int value, int count)
            {
                for (int k = count - 1; k >= 0; k--)
                    Bits.Add(((value >> k) & 1) == 1);
            }

            public string ToText()
            {
                var sb = new StringBuilder();
                for (int i = 0; i < Bits.Count; i += 5)
                {
                    int v = 0;
                    for (int k = 0; k < 5; k++)
                        v = (v << 1) | (i + k < Bits.Count && Bits[i + k] ? 1 : 0);
                    sb.Append(Alphabet[v]);
                }
                return sb.ToString();
            }
        }

        private sealed class BitReader
        {
            private readonly List<bool> bits;
            public BitReader(List<bool> bits) { this.bits = bits; }
            public int Position { get; private set; }

            public int Read(int count)
            {
                if (Position + count > bits.Count)
                    throw new FormatException();
                int v = 0;
                for (int k = 0; k < count; k++)
                    v = (v << 1) | (bits[Position++] ? 1 : 0);
                return v;
            }
        }
    }
}
