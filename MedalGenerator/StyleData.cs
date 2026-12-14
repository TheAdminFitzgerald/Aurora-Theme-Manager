using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

namespace AuroraMedalGenerator
{
    /// <summary>A ribbon color: a MIL-DTL-11589 cable and its screen value.</summary>
    internal sealed class Cable
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Color Color { get; set; }
        /// <summary>How many stripes of this color the specification ribbons have (all cables of one screen value together).</summary>
        public int Uses { get; set; }
        /// <summary>How many specification ribbons it is the field of (covers the most width).</summary>
        public int Field { get; set; }
        /// <summary>How many of its stripes are wide (3/16 inch or more) and thin (1/16 inch or less).</summary>
        public int Wide { get; set; }
        public int Thin { get; set; }

        public double Luminance => Colors.Luminance(Color);
        public override string ToString() => Name;
    }

    /// <summary>
    /// The ribbon colors (Resources/colors.json) and how often the specification ribbons use each stripe width, center
    /// width, stripe count and number of colors (Resources/style.json): what the generator draws from.
    /// </summary>
    internal sealed class StyleData
    {
        /// <summary>A regulation ribbon: 1-3/8 inch wide, 3/8 inch high.</summary>
        public const double RibbonInches = 11.0 / 8.0;
        public const double RibbonHeightInches = 3.0 / 8.0;
        /// <summary>The grid the sheets give widths on: 1/32 inch. A ribbon is 44 of them across.</summary>
        public const int Units = 44;

        /// <summary>
        /// The stripe layouts of the specification ribbons, without names or colors: each stripe's width in inches and its
        /// color slot (0 the color covering the most width, then 1, 2...).
        /// </summary>
        public List<(double inches, int slot)[]> Patterns { get; } = new List<(double, int)[]>();

        /// <summary>One cable per screen value (cables of one value share it: Scarlet, Cardinal Red and Old Glory Red).</summary>
        public List<Cable> Palette { get; } = new List<Cable>();
        /// <summary>Stripe widths in 1/32 inch, edges left out.</summary>
        public Dictionary<int, int> WidthUnits { get; private set; }
        /// <summary>Center stripe widths of the symmetric ribbons, in 1/32 inch.</summary>
        public Dictionary<int, int> CenterUnits { get; private set; }
        /// <summary>Stripe counts of the symmetric ribbons with each number of colors.</summary>
        public Dictionary<int, Dictionary<int, int>> StripesByColors { get; private set; }
        /// <summary>Stripe counts of the symmetric ribbons.</summary>
        public Dictionary<int, int> StripeCounts { get; private set; }
        /// <summary>Distinct colors per ribbon.</summary>
        public Dictionary<int, int> ColorCounts { get; private set; }

        private static StyleData instance;
        public static StyleData Instance => instance ?? (instance = Load());

        private static StyleData Load()
        {
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var colors = (Dictionary<string, object>)json.DeserializeObject(ReadResource("colors.json"));
            var style = (Dictionary<string, object>)json.DeserializeObject(ReadResource("style.json"));
            var data = new StyleData();

            // One palette entry per screen value: the most used cable's name, all their uses together.
            var cables = new List<Cable>();
            foreach (var kv in (Dictionary<string, object>)colors["cables"])
            {
                var c = (Dictionary<string, object>)kv.Value;
                cables.Add(new Cable
                {
                    Id = kv.Key,
                    Name = (string)c["name"],
                    Color = ColorTranslator.FromHtml((string)c["screen"]),
                    Uses = c.TryGetValue("uses", out var u) ? Convert.ToInt32(u, CultureInfo.InvariantCulture) : 1,
                    Field = c.TryGetValue("field", out var f) ? Convert.ToInt32(f, CultureInfo.InvariantCulture) : 0,
                    Wide = c.TryGetValue("wide", out var wd) ? Convert.ToInt32(wd, CultureInfo.InvariantCulture) : 0,
                    Thin = c.TryGetValue("thin", out var th) ? Convert.ToInt32(th, CultureInfo.InvariantCulture) : 0,
                });
            }
            foreach (var g in cables.GroupBy(c => c.Color.ToArgb()))
            {
                var top = g.OrderByDescending(c => c.Uses).First();
                data.Palette.Add(new Cable
                {
                    Id = top.Id, Name = top.Name, Color = top.Color,
                    Uses = g.Sum(c => c.Uses), Field = g.Sum(c => c.Field), Wide = g.Sum(c => c.Wide), Thin = g.Sum(c => c.Thin),
                });
            }
            data.Palette.Sort((a, b) => b.Uses.CompareTo(a.Uses));

            Dictionary<int, int> Table(string key) => ((Dictionary<string, object>)style[key])
                .ToDictionary(kv => int.Parse(kv.Key, CultureInfo.InvariantCulture), kv => Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture));
            data.WidthUnits = Table("widths");
            data.CenterUnits = Table("centers");
            data.StripeCounts = Table("stripeCounts");
            data.ColorCounts = Table("colorCounts");
            data.StripesByColors = ((Dictionary<string, object>)style["stripesByColors"]).ToDictionary(
                kv => int.Parse(kv.Key, CultureInfo.InvariantCulture),
                kv => ((Dictionary<string, object>)kv.Value).ToDictionary(x => int.Parse(x.Key, CultureInfo.InvariantCulture), x => Convert.ToInt32(x.Value, CultureInfo.InvariantCulture)));

            var patterns = (Dictionary<string, object>)json.DeserializeObject(ReadResource("patterns.json"));
            foreach (object[] p in (object[])patterns["patterns"])
                data.Patterns.Add(p.Cast<object[]>()
                    .Select(s => (Fraction((string)s[0]), Convert.ToInt32(s[1], CultureInfo.InvariantCulture))).ToArray());
            return data;
        }

        /// <summary>"3/32", "1/4" or "1": inches.</summary>
        private static double Fraction(string s)
        {
            var parts = s.Split('/');
            double n = double.Parse(parts[0], CultureInfo.InvariantCulture);
            return parts.Length == 2 ? n / double.Parse(parts[1], CultureInfo.InvariantCulture) : n;
        }

        internal static string ReadResource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AuroraMedalGenerator.Resources." + name))
            {
                if (stream == null)
                    throw new InvalidOperationException("Missing embedded resource " + name);
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
        }
    }

    internal static class Colors
    {
        /// <summary>Relative luminance, 0 (black) to 1 (white).</summary>
        public static double Luminance(Color c)
        {
            double Lin(int v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        }

        /// <summary>CIE L*a*b* (D65): lightness 0-100 and two color axes.</summary>
        public static (double L, double A, double B) Lab(Color c)
        {
            double Lin(int v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            double r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
            double X = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047, Y = 0.2126 * r + 0.7152 * g + 0.0722 * b, Z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883;
            double F(double t) => t > 0.008856 ? Math.Pow(t, 1 / 3.0) : 7.787 * t + 16 / 116.0;
            double fx = F(X), fy = F(Y), fz = F(Z);
            return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
        }

        /// <summary>
        /// How easily two colors side by side tell apart: their color difference (CIE76) plus extra weight on lightness,
        /// since a ribbon's thin stripes and weave blur hue more than light and dark. Scarlet beside green scores 116 and
        /// red beside black 143; golden yellow beside chamois scores 31, navy beside black 50, purple beside navy 89.
        /// </summary>
        public static double Visibility(Color a, Color b)
        {
            var (l1, a1, b1) = Lab(a);
            var (l2, a2, b2) = Lab(b);
            double dl = Math.Abs(l1 - l2), de = Math.Sqrt(dl * dl + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
            return de + 1.5 * dl;
        }

        /// <summary>Stripes side by side must score at least this.</summary>
        public const double MinVisibility = 110;

        public static bool Distinct(Color a, Color b) => Visibility(a, b) >= MinVisibility;

        /// <summary>
        /// The color's family: black, grey or white for colors with little tint, else red, orange, brown, yellow, green,
        /// teal, blue or purple by hue. Navy and light blue are both blue, crimson and maroon both red. An asymmetric
        /// ribbon takes each color from a different family (Scott: each significantly different from the others).
        /// </summary>
        public static string Family(Color c)
        {
            var (l, a, b) = Lab(c);
            double chroma = Math.Sqrt(a * a + b * b);
            if (chroma < 15)                 // faint tints (Brittany Blue, Silver Gray) count as grey or white
                return l < 30 ? "black" : l > 82 ? "white" : "grey";
            double h = Math.Atan2(b, a) * 180 / Math.PI;
            if (h < 0) h += 360;
            if (h >= 345 || h < 35) return "red";
            if (h < 75) return l < 50 ? "brown" : "orange";
            if (h < 105) return l < 50 ? "brown" : "yellow";
            if (h < 170) return "green";
            if (h < 225) return "teal";
            if (h < 308) return "blue";      // Old Glory and Ultramarine Blue (296-303) are blues; Purple starts at 312
            return "purple";
        }

        /// <summary>A rough perceptual distance between two colors ("redmean"), 0 to about 765.</summary>
        public static double Distance(Color a, Color b)
        {
            double r = (a.R + b.R) / 2.0, dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
            return Math.Sqrt((2 + r / 256) * dr * dr + 4 * dg * dg + (2 + (255 - r) / 256) * db * db);
        }
    }
}
