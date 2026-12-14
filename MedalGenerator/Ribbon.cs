using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuroraMedalGenerator
{
    internal sealed class Stripe
    {
        public Stripe(double inches, Cable cable) { Inches = inches; Cable = cable; }
        public double Inches { get; set; }
        public Cable Cable { get; }
    }

    internal enum StripeDirection { Vertical, Horizontal }

    /// <summary>Diagonal stripes woven across part of the ribbon, rising to the right (as on the Air Force Combat Action Medal).</summary>
    internal sealed class Diagonal
    {
        public Cable Cable { get; set; }
        /// <summary>Stripe width and the gap between stripes, in inches across the stripe.</summary>
        public double Width { get; set; }
        public double Gap { get; set; }
        /// <summary>Degrees from the horizontal: positive rises to the right, negative falls to the right.</summary>
        public double Angle { get; set; }
        /// <summary>The part of the ribbon they cover, in inches from its left edge.</summary>
        public double From { get; set; }
        public double To { get; set; }
    }

    /// <summary>
    /// Dashed lines (Scott's pictures): columns of short dashes of one color, evenly spaced and centered on the ribbon,
    /// each column a line broken into `Rows` dashes with gaps between them, the whole centered top to bottom.
    /// </summary>
    internal sealed class Dashes
    {
        public Cable Cable { get; set; }
        public int Columns { get; set; }
        /// <summary>A dash's width, and the distance from one column's middle to the next, in inches.</summary>
        public double Width { get; set; }
        public double Spacing { get; set; }
        public int Rows { get; set; }
        /// <summary>A dash's length and the gap between two dashes of a column, in inches (the ribbon is 3/8 high).</summary>
        public double Length { get; set; }
        public double Gap { get; set; }
    }

    /// <summary>A generated ribbon: its stripes left to right (or top to bottom), and what is woven or pinned on it.</summary>
    internal sealed class Ribbon
    {
        public List<Stripe> Stripes { get; } = new List<Stripe>();
        public StripeDirection Direction { get; set; }
        /// <summary>Diagonal stripes, each set inside one stripe (the middle one, or stripes beside it).</summary>
        public List<Diagonal> Diagonals { get; } = new List<Diagonal>();
        /// <summary>Dashed lines over the stripes, or null.</summary>
        public Dashes Dashes { get; set; }
        /// <summary>A metal frame around the ribbon (as unit awards have), or none.</summary>
        public Metal? Frame { get; set; }
        /// <summary>Its devices, left to right as seen.</summary>
        public List<Device> Devices { get; } = new List<Device>();
        /// <summary>0 for a generated ribbon; 1, 2... for copies made from it with other devices (its file is AMG-&lt;seed&gt;-&lt;copy&gt;).</summary>
        public int Copy { get; set; }
        /// <summary>The seed this ribbon was generated from: the same seed and options give the same ribbon.</summary>
        public int Seed { get; set; }

        /// <summary>
        /// The frame and devices as they were drawn, kept in the picture they came from (RibbonData). Drawn (scaled) only
        /// when it has a device this AMG doesn't know, and only while the frame and devices are still those (KeptFor).
        /// </summary>
        public List<DeviceShape> Kept { get; set; }
        public string KeptFor { get; set; }
        /// <summary>The kept frame's width as shares of the picture's width and height (0 without a frame).</summary>
        public (double ofWidth, double ofHeight) KeptFrame { get; set; }

        /// <summary>
        /// For a medal decorated in ATM's Active Medals whose picture AMG did not make (Scott): the picture as it was
        /// before any devices (PNG bytes), which the frame and devices are drawn over; null when the ribbon is drawn whole.
        /// </summary>
        public byte[] Base { get; set; }
        /// <summary>The file name the undecorated picture had, for the decorated copies' names.</summary>
        public string Source { get; set; }

        /// <summary>The frame and devices, as text: whether the kept shapes still show them.</summary>
        public string MetalSignature() =>
            (Frame.HasValue ? Frame.Value.ToString() : "-") + "|" + string.Join(",", Devices.Select(d => $"{d.Kind}.{d.Metal}.{d.Number}.{d.Payload}"));

        /// <summary>
        /// Whether the kept shapes are drawn: only for a device this AMG doesn't know (from a newer one). Known devices and
        /// the frame are always drawn afresh at the width being drawn (Scott: a 100 px picture opened at 120 px gets its
        /// devices drawn for 120 px, not the saved ones scaled).
        /// </summary>
        public bool UsesKept => Kept != null && KeptFor == MetalSignature() && Devices.Any(d => d.Kind == DeviceKind.Unknown);

        public double TotalInches => Stripes.Sum(s => s.Inches);
        /// <summary>The length its stripes divide: the width, or for horizontal stripes the height.</summary>
        private double Span => Direction == StripeDirection.Horizontal ? StyleData.RibbonHeightInches : StyleData.RibbonInches;

        /// <summary>Neighboring stripes of one color as one.</summary>
        public void Merge()
        {
            for (int i = Stripes.Count - 1; i > 0; i--)
                if (Stripes[i].Cable == Stripes[i - 1].Cable)
                {
                    Stripes[i - 1].Inches += Stripes[i].Inches;
                    Stripes.RemoveAt(i);
                }
        }

        /// <summary>Whether `count` more of a device fit on it (four at most of one shape, the row within the ribbon).</summary>
        public bool CanAdd(Device d, int count) => DeviceArt.Fits(Devices, Frame.HasValue, d, count);

        /// <summary>How many of this very device it has.</summary>
        public int CountOf(Device d) => Devices.Count(x => x.Same(d));

        /// <summary>Whether it could have exactly `count` of a device (letters and numerals: one more of it).</summary>
        public bool CanPut(Device d, int count) => d.IsText
            ? CanAdd(d, 1)
            : DeviceArt.Fits(Devices.Where(x => !x.Same(d)), Frame.HasValue, d, count);

        /// <summary>
        /// Gives it exactly `count` of a device, not `count` more: one bronze oak leaf cluster, then "2" of them, makes
        /// two. New ones go beside those it has. A letter or numeral is added, one at a time, to spell.
        /// </summary>
        public void Put(Device d, int count)
        {
            if (d.IsText)
            {
                if (CanAdd(d, 1)) Devices.Add(d);
                return;
            }
            if (!CanPut(d, count))
                return;
            int have = CountOf(d);
            for (; have > count; have--)
                Devices.RemoveAt(Devices.FindLastIndex(x => x.Same(d)));
            int at = Devices.FindLastIndex(x => x.Same(d));
            for (; have < count; have++)
                Devices.Insert(at < 0 ? Devices.Count : ++at, d);
        }

        /// <summary>Whether its devices still fit with a frame on.</summary>
        public bool CanFrame => DeviceArt.Fits(Devices, true);

        public Ribbon Clone()
        {
            var r = new Ribbon { Direction = Direction, Dashes = Dashes, Frame = Frame, Copy = Copy, Seed = Seed, Kept = Kept, KeptFor = KeptFor, KeptFrame = KeptFrame, Base = Base, Source = Source };
            r.Stripes.AddRange(Stripes.Select(s => new Stripe(s.Inches, s.Cable)));
            r.Devices.AddRange(Devices);
            r.Diagonals.AddRange(Diagonals);
            return r;
        }
    }
}
