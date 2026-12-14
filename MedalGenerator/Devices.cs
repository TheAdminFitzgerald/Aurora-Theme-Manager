using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace AuroraMedalGenerator
{
    internal enum Metal { Gold, Silver, Bronze }

    /// <summary>The devices worn on US ribbons.</summary>
    internal enum DeviceKind
    {
        Star,       // service star: bronze, silver (five bronze), gold
        OakLeaf,    // oak leaf cluster: bronze, silver (five bronze)
        Letter,     // letter devices: "V" valor, "C" combat, "R" remote, and any other
        Arrowhead,  // assault landing or parachute jump
        Hourglass,  // reserve service
        Numeral,    // award numeral (Air Medal)
        Roman,      // Roman numeral
        Cross,      // cross pattée ("Maltese cross", Scott's picture); in a seed as a later device (RibbonCode.Later)
        Skull,      // skull and crossbones (Scott); a later device too
        Symbol,     // a punctuation mark or symbol, typed in with Text (Scott); Number is its character; a later device
        Unknown,    // a device from a newer version (in a seed): drawn only from the shapes kept in its picture
    }

    internal sealed class Device
    {
        public Device(DeviceKind kind, Metal metal, int number = 0) { Kind = kind; Metal = metal; Number = number; }

        /// <summary>A device this version doesn't know, from a newer one's seed: its kind's number there, and its own data.</summary>
        public Device(Metal metal, int newerKind, int payload, int payloadBits) : this(DeviceKind.Unknown, metal, newerKind)
        {
            Payload = payload;
            PayloadBits = payloadBits;
        }

        /// <summary>An unknown device's data, kept so its seed is written back unchanged.</summary>
        public int Payload { get; }
        public int PayloadBits { get; }
        public DeviceKind Kind { get; }
        public Metal Metal { get; }
        /// <summary>A numeral's value (0 to MaxNumber: several digits are one device, Scott), a Roman numeral's value (1 to
        /// MaxRoman), or a letter's place in the alphabet (0 for A to 25 for Z).</summary>
        public int Number { get; }

        /// <summary>The same device: kind, metal and (for letters and numerals) character.</summary>
        public bool Same(Device o) => o != null && o.Kind == Kind && o.Metal == Metal && o.Number == Number && o.Payload == Payload;

        /// <summary>Letters, numerals and Roman numerals are put on one at a time, to spell; other devices by number.</summary>
        public bool IsText => Kind == DeviceKind.Letter || Kind == DeviceKind.Numeral || Kind == DeviceKind.Roman || Kind == DeviceKind.Symbol;

        public static Device Letter(char c, Metal metal) => new Device(DeviceKind.Letter, metal, char.ToUpperInvariant(c) - 'A');
        /// <summary>The largest Roman numeral (written with I, V, X, L, C, D, M); the ribbon's width limits it sooner.</summary>
        public const int MaxRoman = 3999;
        /// <summary>The largest numeral; the ribbon's width limits it sooner.</summary>
        public const int MaxNumber = 99999;
        /// <summary>The Roman numerals the device finder (Open) looks for.</summary>
        public const int MaxFoundRoman = 20;

        /// <summary>What a letter, numeral or Roman numeral device reads.</summary>
        public string Text =>
            Kind == DeviceKind.Letter ? ((char)('A' + Number)).ToString() :
            Kind == DeviceKind.Symbol ? ((char)Number).ToString() :
            Kind == DeviceKind.Roman ? ToRoman(Number) : Number.ToString();

        public static string ToRoman(int n)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (v, r) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"),
                (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
                for (; n >= v; n -= v) sb.Append(r);
            return sb.ToString();
        }

        public string Name
        {
            get
            {
                string metal = Metal.ToString().ToLowerInvariant();
                switch (Kind)
                {
                    case DeviceKind.Star: return metal + " star";
                    case DeviceKind.OakLeaf: return metal + " oak leaf cluster";
                    case DeviceKind.Letter: case DeviceKind.Symbol: return metal + " \"" + Text + "\" device";
                    case DeviceKind.Roman: return metal + " Roman numeral " + Text;
                    case DeviceKind.Arrowhead: return metal + " arrowhead";
                    case DeviceKind.Hourglass: return metal + " hourglass";
                    case DeviceKind.Numeral: return metal + " numeral " + Number;
                    case DeviceKind.Cross: return metal + " Maltese cross";
                    case DeviceKind.Skull: return metal + " skull and crossbones";
                    default: return Kind.ToString();
                }
            }
        }

        private static readonly Metal[] AllMetals = { Metal.Bronze, Metal.Silver, Metal.Gold };

        /// <summary>The devices on the Devices menu, and the metals each comes in.</summary>
        public static readonly (DeviceKind kind, string label, Metal[] metals)[] Types =
        {
            (DeviceKind.Star, "Star", AllMetals),
            (DeviceKind.OakLeaf, "Oak leaf cluster", AllMetals),
            (DeviceKind.Letter, "Text", AllMetals),            // Scott: letters, numbers and symbols, typed in
            (DeviceKind.Roman, "Roman numerals", AllMetals),
            (DeviceKind.Arrowhead, "Arrowhead", AllMetals),
            (DeviceKind.Hourglass, "Hourglass", AllMetals),
            (DeviceKind.Cross, "Maltese cross", AllMetals),
            (DeviceKind.Skull, "Skull and crossbones", AllMetals),
        };
    }

    /// <summary>How random devices count up: one small device per award, a bigger one for several (as real devices are worn).</summary>
    internal enum LevelScheme { SilverGoldStars, BronzeSilverStars, BronzeSilverOakLeaves, Numerals }

    internal static class Levels
    {
        /// <summary>The devices that show a number of awards: the bigger devices first.</summary>
        public static List<Device> For(LevelScheme s, int level)
        {
            var d = new List<Device>();
            if (level <= 0)
                return d;
            switch (s)
            {
                case LevelScheme.SilverGoldStars:
                    Add(d, level / 4, DeviceKind.Star, Metal.Gold);
                    Add(d, level % 4, DeviceKind.Star, Metal.Silver);
                    break;
                case LevelScheme.BronzeSilverStars:
                    Add(d, level / 5, DeviceKind.Star, Metal.Silver);
                    Add(d, level % 5, DeviceKind.Star, Metal.Bronze);
                    break;
                case LevelScheme.BronzeSilverOakLeaves:
                    Add(d, level / 5, DeviceKind.OakLeaf, Metal.Silver);
                    Add(d, level % 5, DeviceKind.OakLeaf, Metal.Bronze);
                    break;
                case LevelScheme.Numerals:
                    d.Add(new Device(DeviceKind.Numeral, Metal.Bronze, level % 10));
                    break;
            }
            return d;
        }

        private static void Add(List<Device> d, int n, DeviceKind kind, Metal metal)
        {
            for (int i = 0; i < n; i++) d.Add(new Device(kind, metal));
        }
    }

    internal enum ShapeKind
    {
        Face,    // a metal face with an outline
        Line,    // a line on a face: an oak leaf's veins, an acorn's cup
        Fill,    // a flat fill in its light color, no outline: a star's facets
        Rim,     // an outline only, over the fills: a faceted star's edge
    }

    /// <summary>One shape of a device.</summary>
    internal sealed class DeviceShape
    {
        public GraphicsPath Path { get; set; }
        public Metal Metal { get; set; }
        public ShapeKind Kind { get; set; }
        /// <summary>Its outline's width as a share of the usual (the frame's leaves are finer).</summary>
        public float Outline { get; set; } = 1;
        /// <summary>Its colors (face light to dark, and edge), when kept in a picture; else the metal's.</summary>
        public (Color light, Color dark, Color edge)? Colors { get; set; }
    }

    /// <summary>
    /// Draws devices at their real size on the ribbon (sizes as shares of its 3/8 inch height), never scaled to fit:
    /// metal faces shaded light to dark, with an outline a shade of the metal. The shapes are plain paths, so the same
    /// ones go into a PNG or an SVG.
    /// </summary>
    internal static class DeviceArt
    {
        private static readonly Dictionary<Metal, (Color light, Color dark, Color edge)> Metals = new Dictionary<Metal, (Color, Color, Color)>
        {
            [Metal.Gold] = (Color.FromArgb(0xF0, 0xD6, 0x78), Color.FromArgb(0xA8, 0x82, 0x22), Color.FromArgb(0x5A, 0x42, 0x10)),
            [Metal.Silver] = (Color.FromArgb(0xEE, 0xEE, 0xEE), Color.FromArgb(0xAE, 0xAE, 0xAE), Color.FromArgb(0x4E, 0x4E, 0x4E)),
            [Metal.Bronze] = (Color.FromArgb(0xC9, 0x80, 0x56), Color.FromArgb(0x8C, 0x4B, 0x2C), Color.FromArgb(0x48, 0x2A, 0x1C)),
        };

        public static Color Light(Metal m) => Metals[m].light;
        public static Color Dark(Metal m) => Metals[m].dark;
        public static Color Edge(Metal m) => Metals[m].edge;

        /// <summary>A line on a device (veins) is this share of the outline's width.</summary>
        public const float LineShare = 0.6f;
        /// <summary>No more than this many devices of one shape, whatever their metal.</summary>
        public const int MaxOfOneShape = 4;
        /// <summary>The space between devices of different kinds, and the most the row may span, as shares of the
        /// ribbon's height (it is 3.67 heights wide; a frame takes a little of that).</summary>
        private const float Gap = 0.25f;
        internal const float MaxSpan = 3.4f;
        /// <summary>A ribbon's width as a share of its height (1-3/8 by 3/8 inch).</summary>
        internal const float RibbonShare = 11f / 3f;
        /// <summary>The room kept clear at each end of a row with a numeral of several characters, as a share of the height.</summary>
        internal const float TextPad = 0.3f;
        /// <summary>The smallest a numeral is shrunk to fit (Scott: too-wide numbers and Roman numerals shrink to fit),
        /// as a share of its usual size: any smaller and it can't be read on a ribbon.</summary>
        internal const float MinTextScale = 0.6f;

        private static bool IsLongNumeral(Device d) => (d.Kind == DeviceKind.Numeral || d.Kind == DeviceKind.Roman) && d.Text.Length > 1;

        /// <summary>
        /// How much the row's numerals of several characters are shrunk so the row fits (1: not at all): the room the row
        /// may take (TextPad clear at each end, inside any frame) less everything else in it, over the numerals' width.
        /// Below MinTextScale the row doesn't fit.
        /// </summary>
        public static float TextScale(IList<Device> devices, bool framed)
        {
            if (!devices.Any(IsLongNumeral))
                return 1f;
            float limit = Math.Min(MaxSpan, RibbonShare - 2 * TextPad) - (framed ? 2 * FrameShare : 0);
            float numerals = devices.Where(IsLongNumeral).Sum(Width);
            float rest = Span(devices) - numerals;
            return numerals <= 0 ? 1f : Math.Min(1f, (limit - rest) / numerals);
        }

        /// <summary>The space between two devices side by side: devices of one kind sit close, but never overlap.</summary>
        private const float SameGap = 0.04f;

        private static float Between(Device a, Device b) => a.Kind == b.Kind ? SameGap : Gap;

        /// <summary>A device's width as a share of the ribbon's height.</summary>
        private static float Width(Device d)
        {
            switch (d.Kind)
            {
                case DeviceKind.Star: return 0.52f;
                case DeviceKind.OakLeaf: return 0.64f;
                case DeviceKind.Arrowhead: return 0.42f;
                case DeviceKind.Hourglass: return 0.4f;
                case DeviceKind.Cross: return 0.56f;
                case DeviceKind.Skull: return 0.62f;
                case DeviceKind.Letter: case DeviceKind.Numeral: case DeviceKind.Roman: case DeviceKind.Symbol: return TextWidth(d.Text);
                default: return 0.5f;
            }
        }

        private static float Span(IEnumerable<Device> devices)
        {
            var list = devices.ToList();
            float span = list.Sum(Width);
            for (int i = 1; i < list.Count; i++) span += Between(list[i - 1], list[i]);
            return span;
        }

        /// <summary>
        /// Whether a row of devices fits on one ribbon (Scott: a numeral of several digits is one device, and must fit in one
        /// row with room either side): at most four of one shape (letters count one each), and the row's width within
        /// MaxSpan of the ribbon's 11/3 of its height (a little over an eighth of the height spare at each end), less a
        /// frame's width at each side.
        /// </summary>
        public static bool Fits(IEnumerable<Device> devices, bool framed)
        {
            var list = devices.ToList();
            if (!list.GroupBy(d => d.Kind).All(g => g.Count() <= MaxOfOneShape))
                return false;
            // A numeral of several characters (Scott): clear room either side, TextPad of the height inside the ribbon or
            // frame, shrinking the numeral to fit if need be (not below MinTextScale).
            if (list.Any(IsLongNumeral))
                return TextScale(list, framed) >= MinTextScale;
            return Span(list) <= MaxSpan - (framed ? 2 * FrameShare : 0);
        }

        /// <summary>Whether `count` more of a device fit on a ribbon that has `devices`.</summary>
        public static bool Fits(IEnumerable<Device> devices, bool framed, Device more, int count) => Fits(devices.Concat(Enumerable.Repeat(more, count)), framed);

        // ---- Frame ---------------------------------------------------------------------------------------------------

        /// <summary>A frame's width as a share of the ribbon's height.</summary>
        public const float FrameShare = 0.16f;

        // ---- Menu pictures (Scott: the Devices menu shows each device) -----------------------------------------------

        /// <summary>The size of a Devices menu picture.</summary>
        public static readonly Size MenuPictureSize = new Size(34, 22);

        /// <summary>A device on its own, as large as fits a menu picture, on a clear background.</summary>
        public static Bitmap MenuPicture(Device d)
        {
            const float h = 120;   // drawn large, then fitted
            var shapes = Shapes(new List<Device> { d }, new RectangleF(0, 0, 4 * h, h), h);
            return Fitted(shapes, 0.9f);
        }

        /// <summary>A frame in a metal, ribbon-shaped, as a menu picture.</summary>
        public static Bitmap FramePicture(Metal metal)
        {
            float w = 110, h = RenderOptions.HeightFor(110);
            return Fitted(FrameShapes(metal, w, h, Math.Max(2f, h * FrameShare)), 1f);
        }

        /// <summary>The shapes scaled to fill a menu picture (keeping their shape), drawn supersampled; disposes of them.</summary>
        private static Bitmap Fitted(List<DeviceShape> shapes, float fill)
        {
            const int S = 4;
            Size size = MenuPictureSize;
            RectangleF bounds = RectangleF.Empty;
            foreach (var s in shapes)
            {
                RectangleF b = s.Path.GetBounds();
                bounds = bounds.IsEmpty ? b : RectangleF.Union(bounds, b);
            }
            var result = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return result;
            float scale = Math.Min((size.Width - 2) * S * fill / bounds.Width, (size.Height - 2) * S * fill / bounds.Height);
            using (var m = new Matrix())
            {
                m.Translate(size.Width * S / 2f, size.Height * S / 2f);
                m.Scale(scale, scale);
                m.Translate(-(bounds.X + bounds.Width / 2), -(bounds.Y + bounds.Height / 2));
                foreach (var s in shapes)
                    s.Path.Transform(m);
            }
            using (var big = new Bitmap(size.Width * S, size.Height * S, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(big))
                {
                    g.Clear(Color.Transparent);
                    DrawShapes(g, shapes, 1.1f * S);
                }
                using (var g = Graphics.FromImage(result))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(big, new Rectangle(0, 0, size.Width, size.Height));
                }
            }
            return result;
        }

        /// <summary>
        /// A metal frame, as on unit awards: a band of raised leaves running clockwise round the ribbon, and a dark line
        /// where it meets the cloth. `t` is the band's width; w by h the whole picture.
        /// </summary>
        public static List<DeviceShape> FrameShapes(Metal metal, float w, float h, float t)
        {
            var shapes = new List<DeviceShape>();
            var ring = new GraphicsPath(FillMode.Alternate);
            ring.AddRectangle(new RectangleF(0, 0, w, h));
            ring.AddRectangle(new RectangleF(t, t, w - 2 * t, h - 2 * t));
            shapes.Add(new DeviceShape { Path = ring, Metal = metal, Kind = ShapeKind.Face, Outline = 0.7f });

            // Leaves along the middle of each side, left to right along the top, then down, back and up: each tipped out
            // and in by turns, as a laurel band.
            float c = t / 2, len = t * 0.85f, wid = t * 0.4f, step = t * 0.8f;
            var sides = new[]
            {
                (x0: c, y0: c, x1: w - c, y1: c),
                (x0: w - c, y0: c, x1: w - c, y1: h - c),
                (x0: w - c, y0: h - c, x1: c, y1: h - c),
                (x0: c, y0: h - c, x1: c, y1: c),
            };
            int k = 0;
            foreach (var (x0, y0, x1, y1) in sides)
            {
                float dx = x1 - x0, dy = y1 - y0, length = (float)Math.Sqrt(dx * dx + dy * dy);
                if (length <= 0) continue;
                float ux = dx / length, uy = dy / length;
                int n = Math.Max(1, (int)Math.Floor(length / step));
                float gap = length / n;
                for (int i = 0; i < n; i++, k++)
                {
                    float side = k % 2 == 0 ? 1 : -1;   // tipped outward, then inward
                    float px = x0 + ux * gap * (i + 0.5f) - uy * side * t * 0.1f;
                    float py = y0 + uy * gap * (i + 0.5f) + ux * side * t * 0.1f;
                    double a = Math.Atan2(uy, ux) + side * 38 * Math.PI / 180;
                    shapes.Add(new DeviceShape { Path = Leaf(px, py, len, wid, a), Metal = metal, Kind = ShapeKind.Face, Outline = 0.28f });
                }
            }

            var line = new GraphicsPath();
            line.AddRectangle(new RectangleF(t, t, w - 2 * t, h - 2 * t));
            shapes.Add(new DeviceShape { Path = line, Metal = metal, Kind = ShapeKind.Line, Outline = 1.4f });
            return shapes;
        }

        /// <summary>A pointed leaf `len` long and `wid` wide, centered on (cx, cy), pointing along angle `a`.</summary>
        private static GraphicsPath Leaf(float cx, float cy, float len, float wid, double a)
        {
            float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
            PointF P(float u, float v) => new PointF(cx + u * ca - v * sa, cy + u * sa + v * ca);
            float l = len / 2, b = wid * 0.68f;
            var p = new GraphicsPath();
            p.AddBezier(P(-l, 0), P(-l * 0.4f, -b), P(l * 0.4f, -b), P(l, 0));
            p.AddBezier(P(l, 0), P(l * 0.4f, b), P(-l * 0.4f, b), P(-l, 0));
            p.CloseFigure();
            return p;
        }

        /// <summary>The devices' shapes in a row, centered in `area`, sized to a ribbon `ribbonHeight` high.</summary>
        public static List<DeviceShape> Shapes(IList<Device> devices, RectangleF area, float ribbonHeight, bool framed = false)
        {
            var shapes = new List<DeviceShape>();
            if (devices.Count == 0)
                return shapes;
            float h = ribbonHeight;
            // Numerals too wide for the row are drawn smaller, around the same middle line.
            float scale = Math.Max(MinTextScale, TextScale(devices, framed));
            float W(Device d) => Width(d) * (IsLongNumeral(d) ? scale : 1f);
            float span = devices.Sum(W);
            for (int i = 1; i < devices.Count; i++) span += Between(devices[i - 1], devices[i]);
            float x = area.X + area.Width / 2 - span * h / 2, cy = area.Y + area.Height / 2;
            for (int i = 0; i < devices.Count; i++)
            {
                var d = devices[i];
                float w = W(d) * h;
                if (IsLongNumeral(d) && scale < 1f)
                    shapes.Add(new DeviceShape { Path = Text(d.Text, x + w / 2, cy, h * scale), Metal = d.Metal, Kind = ShapeKind.Face });
                else
                    shapes.AddRange(Build(d, x + w / 2, cy, h));
                x += w + (i + 1 < devices.Count ? Between(d, devices[i + 1]) * h : 0);
            }
            return shapes;
        }

        /// <summary>Draws the devices on a ribbon picture; `outline` is the outline's width in its pixels.</summary>
        public static void Draw(Graphics g, IList<Device> devices, RectangleF area, float ribbonHeight, float outline) =>
            DrawShapes(g, Shapes(devices, area, ribbonHeight), outline);

        /// <summary>Draws device shapes (and disposes of them); `outline` is the outline's width in pixels.</summary>
        public static void DrawShapes(Graphics g, IEnumerable<DeviceShape> shapes, float baseOutline)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var s in shapes)
            {
                float outline = baseOutline * s.Outline;
                var (light, dark, edge) = s.Colors ?? Metals[s.Metal];
                var b = s.Path.GetBounds();
                switch (s.Kind)
                {
                    case ShapeKind.Line:
                        using (var pen = new Pen(Color.FromArgb(230, edge), outline * LineShare) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawPath(pen, s.Path);
                        break;
                    case ShapeKind.Fill:
                        using (var brush = new SolidBrush(light))
                            g.FillPath(brush, s.Path);
                        break;
                    case ShapeKind.Rim:
                        using (var pen = new Pen(edge, outline) { LineJoin = LineJoin.Round })
                            g.DrawPath(pen, s.Path);
                        break;
                    default:
                        if (b.Width > 0 && b.Height > 0)
                            using (var brush = new LinearGradientBrush(new RectangleF(b.X - 1, b.Y - 1, b.Width + 2, b.Height + 2), light, dark, 55f))
                            using (var pen = new Pen(edge, outline) { LineJoin = LineJoin.Round })
                            {
                                g.FillPath(brush, s.Path);
                                g.DrawPath(pen, s.Path);
                            }
                        break;
                }
                s.Path.Dispose();
            }
        }

        /// <summary>A device's shapes, back to front, centered on (cx, cy), on a ribbon h high.</summary>
        private static IEnumerable<DeviceShape> Build(Device d, float cx, float cy, float h)
        {
            DeviceShape Face(GraphicsPath p) => new DeviceShape { Path = p, Metal = d.Metal, Kind = ShapeKind.Face };
            switch (d.Kind)
            {
                case DeviceKind.Star: return FacetedStar(d.Metal, cx, cy + h * 0.015f, h * 0.27f);
                case DeviceKind.OakLeaf:
                    return OakLeaf(cx, cy, h * 0.64f, h * 0.55f)
                        .Select(t => new DeviceShape { Path = t.Item1, Metal = d.Metal, Kind = t.Item2 ? ShapeKind.Line : ShapeKind.Face });
                case DeviceKind.Arrowhead: return new[] { Face(Polygon(cx, cy, h * 0.42f, h * 0.58f, (0f, -0.5f), (0.5f, 0.5f), (0f, 0.22f), (-0.5f, 0.5f))) };
                case DeviceKind.Hourglass: return Hourglass(d.Metal, cx, cy, h * 0.38f, h * 0.62f);
                case DeviceKind.Cross: return new[] { Face(Cross(cx, cy, h * 0.56f)) };
                case DeviceKind.Skull: return SkullAndCrossbones(d.Metal, cx, cy, h * 0.66f);
                case DeviceKind.Letter:
                case DeviceKind.Numeral:
                case DeviceKind.Roman:
                case DeviceKind.Symbol:
                    return new[] { Face(Text(d.Text, cx, cy, h)) };
                default: return new DeviceShape[0];
            }
        }

        /// <summary>
        /// A struck star as in Scott's picture: each point ridged from the tip to the raised center, so every point is two
        /// flat facets, lit from the upper left (bright facing it, dark facing away), under a dark rim. A flat star in the
        /// middle tone goes first, so no ribbon shows through the seams between facets.
        /// </summary>
        private static IEnumerable<DeviceShape> FacetedStar(Metal metal, float cx, float cy, float r)
        {
            var (light, dark, edge) = Metals[metal];
            Color Mix(Color a, Color b, double t) => Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
            Color shadow = Mix(dark, edge, 0.35), shine = Mix(light, Color.White, 0.5);
            Color Tone(double t) => t < 0.5 ? Mix(shadow, dark, t * 2) : Mix(dark, shine, (t - 0.5) * 2);
            DeviceShape Flat(GraphicsPath p, Color c) => new DeviceShape { Path = p, Metal = metal, Kind = ShapeKind.Fill, Colors = (c, c, edge) };

            var shapes = new List<DeviceShape> { Flat(Star(cx, cy, r), Tone(0.5)) };
            var tip = new PointF[5];
            var inner = new PointF[5];
            for (int k = 0; k < 5; k++)
            {
                double a = (-90 + 72 * k) * Math.PI / 180, b = (-90 + 72 * k + 36) * Math.PI / 180;
                tip[k] = new PointF(cx + (float)(r * Math.Cos(a)), cy + (float)(r * Math.Sin(a)));
                inner[k] = new PointF(cx + (float)(0.4 * r * Math.Cos(b)), cy + (float)(0.4 * r * Math.Sin(b)));
            }
            // The center stands 0.35 r above the rim; light from the upper left and in front.
            double lx = -0.5, ly = -0.7, lz = 0.9, ll = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= ll; ly /= ll; lz /= ll;
            double height = 0.35 * r;
            void Facet(PointF p, PointF q)
            {
                // The facet (center, p, q): its normal from the two edges out of the raised center.
                double ax = p.X - cx, ay = p.Y - cy, az = -height, bx = q.X - cx, by = q.Y - cy, bz = -height;
                double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
                if (nz < 0) { nx = -nx; ny = -ny; nz = -nz; }
                double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz), lit = (nx * lx + ny * ly + nz * lz) / nl;
                var path = new GraphicsPath();
                path.AddPolygon(new[] { new PointF(cx, cy), p, q });
                shapes.Add(Flat(path, Tone(Math.Max(0, Math.Min(1, (lit - 0.45) / 0.5)))));
            }
            for (int k = 0; k < 5; k++)
            {
                Facet(tip[k], inner[k]);                 // the point's right half
                Facet(inner[(k + 4) % 5], tip[k]);       // its left half
            }
            shapes.Add(new DeviceShape { Path = Star(cx, cy, r), Metal = metal, Kind = ShapeKind.Rim, Outline = 0.7f });   // a fine rim, as in the picture
            return shapes;
        }

        /// <summary>
        /// The hourglass as in Scott's picture, w by h around (cx, cy): darker glass between two turned posts, the bold X
        /// of the sand over it, and a plate across the top and the bottom, each part outlined.
        /// </summary>
        private static IEnumerable<DeviceShape> Hourglass(Metal metal, float cx, float cy, float w, float h)
        {
            var (light, dark, edge) = Metals[metal];
            Color Mix(Color a, Color b, double t) => Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
            // Finer outlines than a flat device's, so the parts still read at a ribbon's size.
            DeviceShape Part(GraphicsPath p, float outline, (Color, Color, Color)? colors = null) =>
                new DeviceShape { Path = p, Metal = metal, Kind = ShapeKind.Face, Outline = outline, Colors = colors };
            GraphicsPath P(params (float x, float y)[] pts) => Polygon(cx, cy, w, h, pts);
            const float plate = 0.39f;   // the plates' inner edges, up and down

            var shapes = new List<DeviceShape>
            {
                // The glass, between the posts: the metal's dark tones.
                Part(P((-0.36f, -plate), (0.36f, -plate), (0.36f, plate), (-0.36f, plate)), 0.5f, (Mix(dark, edge, 0.15), Mix(dark, edge, 0.45), edge)),
            };
            // The posts: turned, swelling a little at each end and in the middle.
            foreach (float side in new[] { -1f, 1f })
            {
                float o = 0.47f, i = 0.37f, s = 0.04f;
                var pts = new List<(float, float)>
                {
                    (o, -plate), (i - s, -plate), (i - s, -0.33f), (i, -0.25f), (i, -0.08f), (i - s, 0f), (i, 0.08f), (i, 0.25f), (i - s, 0.33f), (i - s, plate),
                    (o, plate), (o + 0.01f, 0.3f), (o - 0.02f, 0.15f), (o + 0.01f, 0f), (o - 0.02f, -0.15f), (o + 0.01f, -0.3f),
                };
                shapes.Add(Part(P(pts.Select(t => (side * t.Item1, t.Item2)).ToArray()), 0.6f));
            }
            // The X: two bold bars, each u wide across, from the glass's top corners to the opposite bottom ones, as one
            // outline. Where the bars' inner edges cross: above and below the middle, and either side of it.
            const float c = 0.34f, u = 0.18f;
            float t = (c - u) / (2 * c - u), notch = -plate + t * 2 * plate, waist = u / 2;
            shapes.Add(Part(P((-c, -plate), (-c + u, -plate), (0f, notch), (c - u, -plate), (c, -plate), (waist, 0f),
                (c, plate), (c - u, plate), (0f, -notch), (-c + u, plate), (-c, plate), (-waist, 0f)), 0.55f));
            // The plates, last, over the posts' and the X's ends.
            shapes.Add(Part(P((-0.5f, -0.5f), (0.5f, -0.5f), (0.5f, -plate), (-0.5f, -plate)), 0.7f));
            shapes.Add(Part(P((-0.5f, plate), (0.5f, plate), (0.5f, 0.5f), (-0.5f, 0.5f)), 0.7f));
            return shapes;
        }

        private static GraphicsPath Star(float cx, float cy, float r)
        {
            var pts = new PointF[10];
            for (int k = 0; k < 10; k++)
            {
                double rad = k % 2 == 0 ? r : r * 0.4, a = (-90 + 36 * k) * Math.PI / 180;
                pts[k] = new PointF(cx + (float)(rad * Math.Cos(a)), cy + (float)(rad * Math.Sin(a)));
            }
            var p = new GraphicsPath();
            p.AddPolygon(pts);
            return p;
        }

        /// <summary>
        /// A cross pattée (the "Maltese cross" of Scott's picture), size across: four arms with straight outer ends, each
        /// end about 57% of the width, their sides curving in to a narrow waist (about 12% of the width) at the middle.
        /// Each side is a quadratic curve leaving the end at 45 degrees and reaching the waist nearly straight, as in the picture.
        /// </summary>
        private static GraphicsPath Cross(float cx, float cy, float size)
        {
            const float end = 0.286f, waist = 0.058f;          // half the arm's end, half the waist (of the width)
            const float bendAlong = 0.296f, bendAcross = 0.082f; // the curve's control point
            var p = new GraphicsPath();
            PointF At(float x, float y) => new PointF(cx + x * size, cy + y * size);
            void Curve(PointF a, PointF c, PointF b)
            {
                // A quadratic curve as a cubic one.
                p.AddBezier(a, new PointF(a.X + 2f / 3 * (c.X - a.X), a.Y + 2f / 3 * (c.Y - a.Y)),
                    new PointF(b.X + 2f / 3 * (c.X - b.X), b.Y + 2f / 3 * (c.Y - b.Y)), b);
            }
            // Clockwise from the top arm's left corner; (dx, dy) turns each quarter by 90 degrees.
            var turns = new[] { (1f, 0f, 0f, 1f), (0f, -1f, 1f, 0f), (-1f, 0f, 0f, -1f), (0f, 1f, -1f, 0f) };
            foreach (var (a, b, c, d) in turns)
            {
                PointF T(float x, float y) => At(a * x + b * y, c * x + d * y);
                p.AddLine(T(-end, -0.5f), T(end, -0.5f));                              // the arm's end
                Curve(T(end, -0.5f), T(bendAcross, -bendAlong), T(waist, -waist));     // its right side, in to the waist
                Curve(T(waist, -waist), T(bendAlong, -bendAcross), T(0.5f, -end));     // the next arm's left side, out
            }
            p.CloseFigure();
            return p;
        }

        /// <summary>
        /// A skull and crossbones (Scott), size across: two bones with knobbed ends crossed behind a skull (a round cranium
        /// over a narrower jaw) with dark eye sockets, a nose and teeth. Each part's outline is drawn first and its fill over
        /// it, so the parts join into one shape with one outline round it; the bones a shade darker than the skull.
        /// </summary>
        private static IEnumerable<DeviceShape> SkullAndCrossbones(Metal metal, float cx, float cy, float size)
        {
            var (light, dark, edge) = Metals[metal];
            Color Mix(Color a, Color b, double t) => Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
            PointF At(float x, float y) => new PointF(cx + x * size, cy + y * size);
            void Ellipse(GraphicsPath p, float x, float y, float rx, float ry) =>
                p.AddEllipse(cx + (x - rx) * size, cy + (y - ry) * size, 2 * rx * size, 2 * ry * size);
            DeviceShape Rim(GraphicsPath p) => new DeviceShape { Path = p, Metal = metal, Kind = ShapeKind.Rim, Outline = 1.6f };
            DeviceShape Fill(GraphicsPath p, Color c) => new DeviceShape { Path = p, Metal = metal, Kind = ShapeKind.Fill, Colors = (c, c, edge) };
            GraphicsPath Copy(GraphicsPath p) => (GraphicsPath)p.Clone();

            var shapes = new List<DeviceShape>();
            // The bones: from the upper corners, beside the skull, crossing under it to the lower corners.
            foreach (float side in new[] { -1f, 1f })
            {
                var bone = new GraphicsPath(FillMode.Winding);
                float x0 = -0.44f * side, y0 = -0.14f, x1 = 0.44f * side, y1 = 0.44f;
                float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy);
                float ux = dx / len, uy = dy / len, px = -uy, py = ux;   // along, across
                const float shaft = 0.045f, knob = 0.062f, spread = 0.05f;
                bone.AddPolygon(new[] { At(x0 + px * shaft, y0 + py * shaft), At(x1 + px * shaft, y1 + py * shaft),
                    At(x1 - px * shaft, y1 - py * shaft), At(x0 - px * shaft, y0 - py * shaft) });
                foreach (var (ex, ey) in new[] { (x0, y0), (x1, y1) })
                    foreach (float k in new[] { -1f, 1f })
                        Ellipse(bone, ex + px * spread * k, ey + py * spread * k, knob, knob);
                shapes.Add(Rim(Copy(bone)));
                shapes.Add(Fill(bone, Mix(light, dark, 0.45)));
            }
            // The skull: cranium and jaw as one, outline first.
            var skull = new GraphicsPath(FillMode.Winding);
            Ellipse(skull, 0f, -0.17f, 0.27f, 0.25f);
            skull.AddPolygon(new[] { At(-0.16f, -0.02f), At(0.16f, -0.02f), At(0.14f, 0.2f), At(-0.14f, 0.2f) });
            shapes.Add(Rim(Copy(skull)));
            shapes.Add(Fill(skull, Mix(light, dark, 0.15)));
            // The eye sockets and nose, dark.
            Color hollow = Mix(dark, edge, 0.6);
            var eyes = new GraphicsPath(FillMode.Winding);
            Ellipse(eyes, -0.1f, -0.13f, 0.075f, 0.07f);
            Ellipse(eyes, 0.1f, -0.13f, 0.075f, 0.07f);
            eyes.AddPolygon(new[] { At(0f, -0.05f), At(0.04f, 0.04f), At(-0.04f, 0.04f) });
            shapes.Add(Fill(eyes, hollow));
            // The teeth: a line across the jaw and two between.
            var teeth = new GraphicsPath();
            teeth.AddLine(At(-0.12f, 0.11f), At(0.12f, 0.11f));
            teeth.StartFigure();
            teeth.AddLine(At(-0.045f, 0.07f), At(-0.045f, 0.19f));
            teeth.StartFigure();
            teeth.AddLine(At(0.045f, 0.07f), At(0.045f, 0.19f));
            shapes.Add(new DeviceShape { Path = teeth, Metal = metal, Kind = ShapeKind.Line, Outline = 0.8f });
            return shapes;
        }

        /// <summary>A polygon given in a unit box (-0.5 to 0.5), scaled to w by h around (cx, cy).</summary>
        private static GraphicsPath Polygon(float cx, float cy, float w, float h, params (float x, float y)[] pts)
        {
            var p = new GraphicsPath();
            p.AddPolygon(pts.Select(t => new PointF(cx + t.x * w, cy + t.y * h)).ToArray());
            return p;
        }

        // ---- Oak leaf cluster ----------------------------------------------------------------------------------------

        /// <summary>
        /// An oak leaf cluster as it is struck: one broad lobed leaf rising to the right, its veins raised on it, three
        /// acorns at its base and a stem running off to the lower left. Built along a level axis (base at the left), then
        /// turned 30 degrees and fitted to the box.
        /// </summary>
        private static IEnumerable<(GraphicsPath, bool)> OakLeaf(float cx, float cy, float boxW, float boxH)
        {
            var parts = new List<(GraphicsPath, bool)>();

            // The leaf: an oval broad at the tip and narrow at the base, its edge waved into rounded lobes.
            const double cx0 = 0.08, a = 0.42, b = 0.34;
            double Taper(double c) => 0.5 + 0.5 * (1 + c) / 2;            // c = cos t: 0.5 at the base, 1 at the tip
            double Half(double x)                                         // the blade's half width at x, before lobing
            {
                double u = Math.Max(-1, Math.Min(1, (x - cx0) / a));
                return b * Math.Sqrt(1 - u * u) * Taper(u);
            }
            const int n = 160;
            var blade = new (double, double)[n];
            for (int i = 0; i < n; i++)
            {
                double t = 2 * Math.PI * i / n, c = Math.Cos(t), sn = Math.Sin(t);
                double lobe = 0.9 + 0.14 * Math.Abs(Math.Cos(5 * t));   // rounded lobes, notched between
                blade[i] = (cx0 + a * c * lobe, b * sn * Taper(c) * lobe);
            }

            // The stem: a thin sprig from the base to the lower left.
            parts.Add((Poly((-0.30, -0.025), (-0.60, 0.10), (-0.66, 0.15), (-0.63, 0.16), (-0.30, 0.035)), false));
            parts.Add((Poly(blade), false));

            // Veins: the midrib, and side veins sweeping out toward the lobes, kept inside the leaf.
            parts.Add((Curve((-0.30, 0.0), (-0.05, -0.01), (0.18, -0.02), (0.40, -0.04)), true));
            foreach (double x in new[] { -0.17, -0.03, 0.11, 0.25 })
            {
                double ex = x + 0.13, reach = 0.68 * Half(ex);
                parts.Add((Curve((x, -0.01), (x + 0.04, -0.05), (ex - 0.03, -reach * 0.85), (ex, -reach)), true));
                parts.Add((Curve((x, 0.005), (x + 0.04, 0.045), (ex - 0.03, reach * 0.85), (ex, reach)), true));
            }

            // Three acorns over the base, fanned out to the left, each with the line of its cup.
            foreach (var (x, y, angle) in new[] { (-0.36, -0.15, 215.0), (-0.44, 0.0, 180.0), (-0.36, 0.14, 145.0) })
            {
                parts.Add((Ellipse(x, y, 0.095, 0.066, angle), false));
                double ang = angle * Math.PI / 180, ca = Math.Cos(ang), sa = Math.Sin(ang);
                // The cup's rim: across the acorn, a little behind its middle, toward the leaf.
                double rx = x - ca * 0.025, ry = y - sa * 0.025;
                parts.Add((Line((rx - sa * 0.06, ry + ca * 0.06), (rx + sa * 0.06, ry - ca * 0.06)), true));
            }

            // Turn it to rise 30 degrees to the right, then fit it to the box.
            using (var turn = new Matrix())
            {
                turn.Rotate(-30f);
                foreach (var (p, _) in parts) p.Transform(turn);
            }
            RectangleF all = parts.Where(x => !x.Item2).Select(x => x.Item1.GetBounds()).Aggregate(RectangleF.Union);
            float k = Math.Min(boxW / all.Width, boxH / all.Height);
            using (var fit = new Matrix())
            {
                fit.Translate(cx, cy);
                fit.Scale(k, k);
                fit.Translate(-(all.X + all.Width / 2), -(all.Y + all.Height / 2));
                foreach (var (p, _) in parts) p.Transform(fit);
            }
            return parts;
        }

        private static GraphicsPath Poly(params (double x, double y)[] pts)
        {
            var p = new GraphicsPath();
            p.AddPolygon(pts.Select(t => new PointF((float)t.x, (float)t.y)).ToArray());
            return p;
        }

        private static GraphicsPath Ellipse(double x, double y, double rx, double ry, double angle)
        {
            var p = new GraphicsPath();
            p.AddEllipse((float)(x - rx), (float)(y - ry), (float)(2 * rx), (float)(2 * ry));
            using (var m = new Matrix())
            {
                m.RotateAt((float)angle, new PointF((float)x, (float)y));
                p.Transform(m);
            }
            return p;
        }

        private static GraphicsPath Line((double x, double y) a, (double x, double y) b)
        {
            var p = new GraphicsPath();
            p.AddLine((float)a.x, (float)a.y, (float)b.x, (float)b.y);
            return p;
        }

        private static GraphicsPath Curve((double x, double y) a, (double x, double y) b, (double x, double y) c, (double x, double y) d)
        {
            var p = new GraphicsPath();
            p.AddBezier((float)a.x, (float)a.y, (float)b.x, (float)b.y, (float)c.x, (float)c.y, (float)d.x, (float)d.y);
            return p;
        }

        // ---- Letters and numerals ------------------------------------------------------------------------------------

        /// <summary>A capital's height as a share of the ribbon's height.</summary>
        private const float CapHeight = 0.56f;

        private static TrueType font;
        /// <summary>
        /// Courier Prime Bold, a blocky slab-serif monospace (SIL Open Font License; Resources/CourierPrime-OFL.txt),
        /// built into the exe and read outline by outline, so devices look the same everywhere.
        /// </summary>
        private static TrueType Font => font ?? (font = TrueType.FromResource("AuroraMedalGenerator.Resources.CourierPrime-Bold.ttf"));

        /// <summary>The space between the letters of a Roman numeral, at an em size of 100, so their serifs don't run
        /// together at ribbon size.</summary>
        private const float Tracking = 5;

        /// <summary>The text's outline at an em size of 100, letter by letter with a small space between.</summary>
        private static GraphicsPath RawText(string text)
        {
            var p = new GraphicsPath(FillMode.Winding);
            float x = 0;
            foreach (char c in text)
                using (var one = Font.Outline(c, 100))
                {
                    var b = one.GetBounds();
                    using (var m = new Matrix()) { m.Translate(x - b.X, 0); one.Transform(m); }
                    p.AddPath(one, false);
                    x += b.Width + Tracking;
                }
            return p;
        }

        private static RectangleF? capBox;
        /// <summary>Where a capital H sits at an em size of 100: its top and bottom are the cap line and baseline.</summary>
        private static RectangleF CapBox
        {
            get
            {
                if (capBox == null)
                    using (var h = RawText("H")) capBox = h.GetBounds();
                return capBox.Value;
            }
        }

        private static readonly Dictionary<string, float> textWidths = new Dictionary<string, float>();
        /// <summary>The text's width as a share of the ribbon's height.</summary>
        private static float TextWidth(string text)
        {
            if (!textWidths.TryGetValue(text, out float w))
                using (var p = RawText(text))
                    textWidths[text] = w = p.GetBounds().Width * CapHeight / CapBox.Height;
            return w;
        }

        /// <summary>Text in Courier Prime Bold, capitals CapHeight of a ribbon h high, centered on (cx, cy) on the
        /// capitals' middle (so a Q's tail hangs below, as it should).</summary>
        private static GraphicsPath Text(string text, float cx, float cy, float h)
        {
            var p = RawText(text);
            var b = p.GetBounds();
            var cap = CapBox;
            float k = CapHeight * h / cap.Height;
            using (var m = new Matrix())
            {
                m.Translate(cx, cy);
                m.Scale(k, k);
                m.Translate(-(b.X + b.Width / 2), -(cap.Y + cap.Height / 2));
                p.Transform(m);
            }
            return p;
        }
    }
}
