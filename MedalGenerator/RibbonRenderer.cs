using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace AuroraMedalGenerator
{
    internal sealed class RenderOptions
    {
        public int Width { get; set; } = 110;
        public int Height => HeightFor(Width);
        /// <summary>The weave: fine dark lines across the ribbon, one per pick, as the specification drawings show it.</summary>
        public bool Weave { get; set; } = true;
        /// <summary>Shading for a raised look, as the Real Medals pictures have: a bright top edge, lighter top rows, darker
        /// bottom rows and slightly darker sides.</summary>
        public bool Border { get; set; } = true;

        /// <summary>A regulation ribbon's height for a width: 3/8 inch high to 1-3/8 wide (3:11).</summary>
        public static int HeightFor(int width) => (int)Math.Round(width * 3.0 / 11.0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Draws a ribbon in two layers: the cloth (stripes, diagonal stripes, then the weave at full size), and over it the
    /// metal (frame and devices), each drawn four times larger and scaled down so thin lines stay even.
    /// </summary>
    internal static class RibbonRenderer
    {
        internal const int Supersample = 4;
        /// <summary>The weave: every other pick row darkened, the rows between brightened a little, so a stripe keeps about
        /// its color. Measured from ATM's Real Medals pictures, where a dark row is a little over half as bright as the
        /// rows beside it (Scott asked for that stronger weave; it was 16% darker rows only).</summary>
        internal const double WeaveDark = 0.66, WeaveBright = 1.12;
        /// <summary>The share of the width at each side where the weave's rows are offset by one pick (the edge binders).</summary>
        internal const double EdgeBinder = 5.0 / 218.0;
        /// <summary>A device's outline, in output pixels on a 30 pixel high ribbon.</summary>
        internal const float DeviceOutline = 1.25f;

        /// <summary>
        /// The frame's width on a w by h picture of the ribbon: a kept frame's, scaled and rounded down (the cloth then
        /// reaches under it, never leaving a gap, when the picture is drawn at another size than it was saved at).
        /// </summary>
        public static int FrameFor(Ribbon ribbon, int w, int h)
        {
            if (!ribbon.Frame.HasValue)
                return 0;
            if (ribbon.UsesKept && ribbon.KeptFrame.ofWidth > 0)
                return Math.Max(1, (int)Math.Floor(Math.Min(ribbon.KeptFrame.ofWidth * w, ribbon.KeptFrame.ofHeight * h) + 1e-6));
            return FrameWidth(h);
        }

        /// <summary>A frame's width in pixels: about a sixth of the height, at least 3.</summary>
        public static int FrameWidth(int height) => Math.Max(3, (int)Math.Round(height * DeviceArt.FrameShare));

        /// <summary>The frame and devices alone, on a clear w by h picture (to draw over another picture of a ribbon).</summary>
        public static Bitmap Metal(Ribbon ribbon, int w, int h) =>
            Supersampled(w, h, g => DeviceArt.DrawShapes(g, MetalShapes(ribbon, w, h), DeviceOutline * Supersample * h / 30f));

        public static Bitmap Render(Ribbon ribbon, RenderOptions o)
        {
            int w = o.Width, h = o.Height;
            int t = FrameFor(ribbon, w, h);
            var inner = new Rectangle(t, t, w - 2 * t, h - 2 * t);

            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var cloth = Cloth(ribbon, inner.Width, inner.Height))
            {
                if (o.Weave)
                    ApplyWeave(cloth);
                using (var g = Graphics.FromImage(bmp))
                    g.DrawImage(cloth, inner.X, inner.Y, inner.Width, inner.Height);
            }
            using (var metal = Supersampled(w, h, g => DeviceArt.DrawShapes(g, MetalShapes(ribbon, w, h), DeviceOutline * Supersample * h / 30f)))
            using (var g = Graphics.FromImage(bmp))
                g.DrawImage(metal, 0, 0, w, h);
            if (o.Border)
                ApplyBevel(bmp);
            return bmp;
        }

        /// <summary>
        /// The frame's and devices' shapes on a w by h picture, in its supersampled pixels: those kept in the picture the
        /// ribbon came from, scaled to this size, while they still show its frame and devices; else drawn afresh.
        /// </summary>
        public static List<DeviceShape> MetalShapes(Ribbon ribbon, int w, int h)
        {
            int S = Supersample;
            if (ribbon.UsesKept)
                return ribbon.Kept.Select(k =>
                {
                    var p = (GraphicsPath)k.Path.Clone();
                    using (var m = new Matrix(w * S, 0, 0, h * S, 0, 0))
                        p.Transform(m);
                    return new DeviceShape { Path = p, Metal = k.Metal, Kind = k.Kind, Outline = k.Outline, Colors = k.Colors };
                }).ToList();
            int t = FrameFor(ribbon, w, h);
            var shapes = new List<DeviceShape>();
            if (ribbon.Frame.HasValue)
                shapes.AddRange(DeviceArt.FrameShapes(ribbon.Frame.Value, w * S, h * S, t * S));
            var area = new RectangleF(t * S, t * S, (w - 2 * t) * S, (h - 2 * t) * S);
            shapes.AddRange(DeviceArt.Shapes(ribbon.Devices, area, h * S, ribbon.Frame.HasValue));
            foreach (var s in shapes)
                s.Colors = s.Colors ?? (DeviceArt.Light(s.Metal), DeviceArt.Dark(s.Metal), DeviceArt.Edge(s.Metal));
            return shapes;
        }

        /// <summary>The stripes and any diagonal stripes, at w by h.</summary>
        private static Bitmap Cloth(Ribbon r, int w, int h) => Supersampled(w, h, g =>
        {
            int bw = w * Supersample, bh = h * Supersample;
            bool across = r.Direction == StripeDirection.Horizontal;
            int length = across ? bh : bw;
            double total = r.TotalInches, at = 0;
            foreach (var s in r.Stripes)
            {
                int a = (int)Math.Round(at / total * length);
                at += s.Inches;
                int b = (int)Math.Round(at / total * length);
                if (b > a)
                    using (var brush = new SolidBrush(s.Cable.Color))
                        g.FillRectangle(brush, across ? new Rectangle(0, a, bw, b - a) : new Rectangle(a, 0, b - a, bh));
            }
            foreach (var d in r.Diagonals)
                DrawDiagonal(g, d, bw, bh);
            if (r.Dashes != null)
                DrawDashes(g, r.Dashes, bw, bh);
        }, smooth: false);

        /// <summary>Dashed lines: the columns centered across the ribbon, each column's dashes centered top to bottom.</summary>
        private static void DrawDashes(Graphics g, Dashes d, int bw, int bh)
        {
            double px = bw / StyleData.RibbonInches, py = bh / StyleData.RibbonHeightInches;
            double width = Math.Max(1, d.Width * px), length = d.Length * py, gap = d.Gap * py;
            double top = (bh - (d.Rows * length + (d.Rows - 1) * gap)) / 2;
            using (var brush = new SolidBrush(d.Cable.Color))
                for (int c = 0; c < d.Columns; c++)
                {
                    double x = bw / 2.0 + (c - (d.Columns - 1) / 2.0) * d.Spacing * px - width / 2;
                    for (int k = 0; k < d.Rows; k++)
                    {
                        double y = top + k * (length + gap);
                        int x0 = (int)Math.Round(x), y0 = (int)Math.Round(y);
                        g.FillRectangle(brush, x0, y0, (int)Math.Round(x + width) - x0, (int)Math.Round(y + length) - y0);
                    }
                }
        }

        private static void DrawDiagonal(Graphics g, Diagonal d, int bw, int bh)
        {
            double px = bw / StyleData.RibbonInches; // pixels to an inch
            float x0 = (float)(d.From * px), x1 = (float)(d.To * px);
            float width = (float)(d.Width * px), period = (float)((d.Width + d.Gap) * px);
            if (x1 <= x0 || width <= 0 || period <= 0)
                return;
            var state = g.Save();
            g.SetClip(new RectangleF(x0, 0, x1 - x0, bh));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform((x0 + x1) / 2, bh / 2f);
            g.RotateTransform((float)-d.Angle);
            float reach = (float)Math.Sqrt((double)bw * bw + (double)bh * bh);
            using (var brush = new SolidBrush(d.Cable.Color))
                for (float y = -reach - period / 2; y < reach; y += period)
                    g.FillRectangle(brush, -reach, y, 2 * reach, width);
            g.Restore(state);
        }


        /// <summary>Draws at Supersample times w by h and scales down to w by h.</summary>
        private static Bitmap Supersampled(int w, int h, Action<Graphics> draw, bool smooth = true)
        {
            int bw = Math.Max(1, w * Supersample), bh = Math.Max(1, h * Supersample);
            using (var big = new Bitmap(bw, bh, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(big))
                {
                    g.SmoothingMode = smooth ? SmoothingMode.AntiAlias : SmoothingMode.None;
                    draw(g);
                }
                var small = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var attr = new ImageAttributes())
                    {
                        attr.SetWrapMode(WrapMode.TileFlipXY); // no fringe at the edges
                        g.DrawImage(big, new Rectangle(0, 0, small.Width, small.Height), 0, 0, bw, bh, GraphicsUnit.Pixel, attr);
                    }
                }
                return small;
            }
        }

        // Measured from the Real Medals pictures (150 of them, against each one's middle rows): the lower rows a little
        // darker, a dark grey bottom line, and the outer three columns about 15% darker. Colors keep their saturation:
        // rows scale, not wash. The top is light catching a rounded edge: white blended in, most at the top row and
        // easing out over six (Scott: a smooth fade, not the measured 55% white line, which looked too steep).
        private const double BottomLine = 0.5;
        private static readonly Color BottomGrey = Color.FromArgb(36, 38, 42);
        private static readonly double[] TopFade = { 0.36, 0.33, 0.26, 0.18, 0.09, 0.03 };   // white blended into rows 0-5
        private static readonly double[] BottomRows = { 0.84, 0.88, 0.92, 0.96 };  // the rows above the bottom line
        private static readonly double[] SideColumns = { 0.85, 0.85, 0.85, 0.93, 0.97 };

        /// <summary>The Border option's raised look.</summary>
        private static void ApplyBevel(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            ForEachPixel(bmp, (x, y, c) =>
            {
                double r = c.R, g = c.G, b = c.B;
                int up = h - 2 - y, side = Math.Min(x, w - 1 - x);
                double k = (up >= 0 && up < BottomRows.Length ? BottomRows[up] : 1)
                         * (side < SideColumns.Length ? SideColumns[side] : 1);
                r *= k; g *= k; b *= k;
                if (y < TopFade.Length) { double f = TopFade[y]; r += (255 - r) * f; g += (255 - g) * f; b += (255 - b) * f; }
                if (y == h - 1) { r += (BottomGrey.R - r) * BottomLine; g += (BottomGrey.G - g) * BottomLine; b += (BottomGrey.B - b) * BottomLine; }
                return Color.FromArgb(c.A, Byte(r), Byte(g), Byte(b));
            });
        }

        private static int Byte(double v) => (int)Math.Round(Math.Max(0, Math.Min(255, v)));

        /// <summary>Darkens every other row, one row later across the edge binders, as the weave lies at ribbon size.</summary>
        private static void ApplyWeave(Bitmap bmp)
        {
            int edge = Math.Max(1, (int)Math.Round(bmp.Width * EdgeBinder));
            ForEachPixel(bmp, (x, y, c) =>
            {
                double k = (y + (x < edge || x >= bmp.Width - edge ? 1 : 0)) % 2 == 0 ? WeaveDark : WeaveBright;
                return Color.FromArgb(c.A, Byte(c.R * k), Byte(c.G * k), Byte(c.B * k));
            });
        }

        private static void ForEachPixel(Bitmap bmp, Func<int, int, Color, Color> f)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[data.Stride];
                for (int y = 0; y < bmp.Height; y++)
                {
                    IntPtr p = data.Scan0 + y * data.Stride;
                    System.Runtime.InteropServices.Marshal.Copy(p, row, 0, row.Length);
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int i = x * 4;
                        var c = f(x, y, Color.FromArgb(row[i + 3], row[i + 2], row[i + 1], row[i]));
                        row[i] = c.B; row[i + 1] = c.G; row[i + 2] = c.R; row[i + 3] = c.A;
                    }
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, p, row.Length);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
    }
}
