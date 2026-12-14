using System;
using System.Collections.Generic;
using System.Linq;

namespace AuroraMedalGenerator
{
    internal sealed class GeneratorOptions
    {
        /// <summary>Some ribbons get devices: stars, oak leaf clusters, letters, numerals, arrowheads, hourglasses.</summary>
        public bool Devices { get; set; }
        /// <summary>Some ribbons get a gold or silver frame.</summary>
        public bool Frames { get; set; }
        /// <summary>Every ribbon mirror-symmetric (as 92% of the specification ribbons are).</summary>
        public bool SymmetricOnly { get; set; }
        /// <summary>Some ribbons get diagonal stripes (Scott: an option of its own).</summary>
        public bool Diagonals { get; set; } = true;
        /// <summary>Some ribbons have horizontal stripes (Scott: an option of its own).</summary>
        public bool Horizontals { get; set; } = true;
        /// <summary>Some ribbons are one color with dashed lines (Scott's pictures; an option of its own).</summary>
        public bool Dashes { get; set; } = true;

        public override string ToString() => string.Join(" ", new[]
        {
            Devices ? "devices" : null, Frames ? "frames" : null, SymmetricOnly ? "symmetric" : null,
        }.Where(s => s != null));
    }

    /// <summary>
    /// Random ribbons in the style of the US specification ribbons: the stripe count, center width, stripe widths (on
    /// their 1/32 inch grid) and number of colors drawn in proportion to how often the real ribbons use them. A ribbon
    /// depends only on its seed and the options.
    /// </summary>
    internal sealed class Generator
    {
        private const double MinPaletteDistance = 110;   // the colors of one ribbon
        /// <summary>The share of ribbons that are asymmetric when that is allowed (Scott: 4 to 6%, the rest symmetric).</summary>
        private const double AsymmetricShare = 0.05;
        /// <summary>The share of ribbons that are one color with dashed lines when that is allowed.</summary>
        private const double DashedShare = 0.03;
        private const double PatternShare = 0.5;
        private const double DeviceShare = 0.35, FrameShare = 0.2, DiagonalShare = 0.09, HorizontalShare = 0.015;

        private readonly StyleData data;
        private readonly double[] paletteWeights, fieldWeights;
        private readonly double wideShare, thinShare;
        private readonly List<(double inches, int slot)[]> symmetricPatterns;
        private readonly Dictionary<int, Table> stripesByColors;
        private readonly Table stripeCounts, colorCounts, centerUnits, widthUnits;

        public Generator(StyleData data)
        {
            this.data = data;
            // Each color comes up as often as the specification ribbons use it: white, blues, scarlet and yellow most;
            // browns and beiges seldom (Scott: use them very sparingly).
            paletteWeights = data.Palette.Select(c => (double)c.Uses).ToArray();
            // A ribbon's field (its main color) comes up as often as each color is the field of a real ribbon: white is
            // in many ribbons, but mostly as thin stripes, so it is seldom the field.
            fieldWeights = data.Palette.Select(c => c.Field + 0.25).ToArray();
            wideShare = (double)data.Palette.Sum(c => c.Wide) / data.Palette.Sum(c => c.Uses);
            thinShare = (double)data.Palette.Sum(c => c.Thin) / data.Palette.Sum(c => c.Uses);
            stripeCounts = new Table(data.StripeCounts.Where(kv => kv.Key >= 3 && kv.Key <= 19));
            colorCounts = new Table(data.ColorCounts.Where(kv => kv.Key >= 2 && kv.Key <= 7));
            centerUnits = new Table(data.CenterUnits);
            widthUnits = new Table(data.WidthUnits);
            stripesByColors = data.StripesByColors.ToDictionary(kv => kv.Key, kv => new Table(kv.Value));
            symmetricPatterns = data.Patterns.Where(p => p.Select(s => s.slot).SequenceEqual(p.Reverse().Select(s => s.slot))
                && p.Select(s => s.inches).SequenceEqual(p.Reverse().Select(s => s.inches))).ToList();
        }

        public Ribbon Generate(int seed, GeneratorOptions o)
        {
            var rng = new Random(seed);
            // What it will have, decided first, so turning one option on doesn't change the rest of the ribbon.
            double ph = rng.NextDouble(), pd = rng.NextDouble(), pf = rng.NextDouble(), pv = rng.NextDouble();
            int frameMetal = rng.Next(10), deviceSeed = rng.Next(), diagonalSeed = rng.Next();
            // Asymmetric or not, from a stream of its own, so allowing it changes only the ribbons it picks (Scott: 4 to 6%
            // asymmetric, the rest symmetric). Only these are asymmetric: every other layout is mirrored. An asymmetric
            // ribbon is only one of the plain layouts Scott showed (`Asymmetric`): no horizontal or diagonal lines.
            bool asymmetric = !o.SymmetricOnly && new Random(unchecked(seed * 31 + 7)).NextDouble() < AsymmetricShare;
            // Dashed lines likewise from a stream of their own: a dashed ribbon is one color with nothing else woven in.
            bool dashed = o.Dashes && !asymmetric && new Random(unchecked(seed * 131 + 17)).NextDouble() < DashedShare;
            bool horizontal = o.Horizontals && ph < HorizontalShare && !asymmetric && !dashed;
            bool diagonal = o.Diagonals && pd < DiagonalShare && !horizontal && !asymmetric && !dashed;
            bool frame = o.Frames && pf < FrameShare;
            bool devices = o.Devices && pv < DeviceShare;

            // About half the ribbons take a specification ribbon's stripe layout in new colors, drawn from a stream of its own.
            var prng = new Random(unchecked(seed * 1103515245 + 12345));
            double pp = prng.NextDouble();
            int layout = prng.Next();
            var patternRng = new Random(prng.Next());
            var layouts = symmetricPatterns;
            bool pattern = !horizontal && !asymmetric && pp < PatternShare && layouts.Count > 0;

            // How many colors a made-up ribbon has, drawn once, as often as the specification ribbons have each number, and
            // kept while it is retried (re-drawing it on each retry favored two colors, the easiest to make work).
            int wanted = colorCounts.Pick(rng);

            Ribbon r = null;
            for (int attempt = 0; r == null && attempt < 200; attempt++)
            {
                int colors = attempt < 120 ? wanted : Math.Max(2, wanted - 1 - (attempt - 120) / 20);
                // A layout whose colors can't be found apart enough in 100 tries gives way to a made-up ribbon.
                r = dashed ? Dashed(rng)
                  : asymmetric ? Asymmetric(rng)
                  : horizontal ? Bands(rng)
                  : pattern && attempt < 100 ? FromPattern(patternRng, layouts, layout % layouts.Count)
                  : Procedural(rng, colors);
                if (r != null && !NeighborsDistinct(r))
                    r = null;   // two stripes side by side too alike to see apart: try again
            }
            r = r ?? Fallback(rng);
            r.Merge();
            r.Seed = seed;
            if (diagonal)
                AddDiagonal(new Random(diagonalSeed), r);
            if (frame)
                r.Frame = frameMetal < 8 ? Metal.Gold : Metal.Silver;
            if (devices)
                AddDevices(new Random(deviceSeed), r);
            return RibbonCode.Canonical(r, data);   // exactly what its seed rebuilds
        }

        /// <summary>
        /// The same ribbon in new colors (Scott's "remix"): every stripe keeps its width and place, stripes that shared a
        /// color still share one, and the diagonal stripes, frame and devices stay. The colors are drawn by the usual rules
        /// (the color covering the most width by how often each color is a ribbon's field) and must stand apart where
        /// they touch. Null if no such colors were found.
        /// </summary>
        public Ribbon Remix(Ribbon source, Random rng)
        {
            // The ribbon's colors ("slots"), the one covering the most width first, then the diagonal's if it is another.
            var slots = source.Stripes.GroupBy(s => s.Cable).OrderByDescending(g => g.Sum(s => s.Inches)).Select(g => g.Key).ToList();
            foreach (var d in source.Diagonals)
                if (!slots.Contains(d.Cable))
                    slots.Add(d.Cable);
            if (source.Dashes != null && !slots.Contains(source.Dashes.Cable))
                slots.Add(source.Dashes.Cable);
            int n = slots.Count;
            if (n > data.Palette.Count)
                return null;

            // Which slots touch: side by side in the stripes, and the diagonal's with the stripe it crosses.
            var touch = new bool[n, n];
            void Touch(Cable a, Cable b)
            {
                int x = slots.IndexOf(a), y = slots.IndexOf(b);
                if (x != y) touch[x, y] = touch[y, x] = true;
            }
            for (int i = 1; i < source.Stripes.Count; i++)
                Touch(source.Stripes[i - 1].Cable, source.Stripes[i].Cable);
            foreach (var d in source.Diagonals)
            {
                var crossed = StripeAt(source, (d.From + d.To) / 2);
                if (crossed != null)
                    Touch(d.Cable, crossed.Cable);
            }
            if (source.Dashes != null)
                foreach (var st in source.Stripes)
                    Touch(source.Dashes.Cable, st.Cable);

            // Colors picked a slot at a time, each one drawn by the usual weights (the first by how often a color is a
            // ribbon's field) among those that stand apart from the touching slots' colors and differ enough from all
            // the others, backing up when a slot has none. That difference is eased if no set can be found.
            bool field = source.Direction == StripeDirection.Vertical;
            var chosen = new int[n];
            double apart = MinPaletteDistance;
            for (int ease = 0; ease < 12; ease++, apart *= 0.85)
            {
                int budget = 4000;
                if (Assign(0) && !Enumerable.Range(0, n).All(k => data.Palette[chosen[k]] == slots[k]))
                    return Build();
                bool Assign(int k)
                {
                    if (k == n) return true;
                    var weights = k == 0 && field ? fieldWeights : paletteWeights;
                    // A weighted random order of the colors (Efraimidis-Spirakis keys).
                    var order = Enumerable.Range(0, data.Palette.Count)
                        .Where(c => weights[c] > 0)
                        .OrderBy(c => -Math.Log(1 - rng.NextDouble()) / weights[c]);
                    foreach (int c in order)
                    {
                        if (--budget < 0) return false;
                        var color = data.Palette[c].Color;
                        bool fits = true;
                        for (int j = 0; j < k && fits; j++)
                        {
                            var other = data.Palette[chosen[j]].Color;
                            fits = chosen[j] != c && (touch[k, j] ? Colors.Distinct(color, other) : Colors.Distance(color, other) >= apart);
                        }
                        if (!fits) continue;
                        chosen[k] = c;
                        if (Assign(k + 1)) return true;
                    }
                    return false;
                }
            }
            return null;

            Ribbon Build()
            {
                Cable New(Cable old) => data.Palette[chosen[slots.IndexOf(old)]];
                var r = source.Clone();
                for (int i = 0; i < r.Stripes.Count; i++)
                    r.Stripes[i] = new Stripe(r.Stripes[i].Inches, New(source.Stripes[i].Cable));
                r.Diagonals.Clear();
                foreach (var d in source.Diagonals)
                    r.Diagonals.Add(new Diagonal { Cable = New(d.Cable), Width = d.Width, Gap = d.Gap, Angle = d.Angle, From = d.From, To = d.To });
                if (source.Dashes != null)
                {
                    var x = source.Dashes;
                    r.Dashes = new Dashes { Cable = New(x.Cable), Columns = x.Columns, Width = x.Width, Spacing = x.Spacing, Rows = x.Rows, Length = x.Length, Gap = x.Gap };
                }
                return RibbonCode.Canonical(r, data);
            }
        }

        /// <summary>The stripe at a place on the ribbon, in inches from its left edge (the one diagonal stripes there cross).</summary>
        private static Stripe StripeAt(Ribbon r, double x)
        {
            double scale = StyleData.RibbonInches / r.TotalInches, at = 0;
            foreach (var s in r.Stripes)
            {
                double next = at + s.Inches * scale;
                if (at <= x && next >= x) return s;
                at = next;
            }
            return null;
        }

        // ---- Vertical stripes --------------------------------------------------------------------------------------

        /// <summary>
        /// An asymmetric ribbon. Scott: asymmetric means the COLORS, never the widths, so the stripe widths always mirror
        /// (in 1/32 inch of the 44): two equal halves (22, 22), equal fields either side of a thin center (20, 4, 20),
        /// three equal stripes (15, 14, 15), or equal fields either side of two equal thin stripes (18, 4, 4, 18). Every
        /// stripe is a different color, each from a different family, so the colors never mirror. At most 4 stripes (Scott:
        /// more and the asymmetry looks like a mistake).
        /// </summary>
        private Ribbon Asymmetric(Random rng)
        {
            List<int> widths;
            double kind = rng.NextDouble();
            if (kind < 0.25)
            {
                widths = new List<int> { 22, 22 };                             // two equal halves
            }
            else if (kind < 0.45)
            {
                // Scott: three equal-width stripes, each a different color (44 thirty-seconds: 15, 14, 15).
                widths = new List<int> { 15, 14, 15 };
            }
            else if (kind < 0.7)
            {
                // Scott: three stripes, each a different color: equal fields either side of a thin center.
                int center = 4 + 2 * rng.Next(2);                              // 4 or 6
                int field = (StyleData.Units - center) / 2;
                widths = new List<int> { field, center, field };
            }
            else
            {
                // Equal fields either side of two equal thin stripes.
                int thin = 4 + rng.Next(2);                                    // 4 or 5
                int field = StyleData.Units / 2 - thin;                        // 18 or 17
                widths = new List<int> { field, thin, thin, field };
            }
            // Every color from a different family and well apart from the others (Scott), the first by how often each
            // color is a ribbon's field.
            var palette = new List<Cable>();
            for (int tries = 0; palette.Count < widths.Count && tries < 400; tries++)
            {
                var c = data.Palette[Weighted(rng, palette.Count == 0 ? fieldWeights : paletteWeights)];
                if (palette.All(x => Colors.Family(x.Color) != Colors.Family(c.Color)
                                     && Colors.Distance(x.Color, c.Color) >= MinPaletteDistance))
                    palette.Add(c);
            }
            if (palette.Count < widths.Count)
                return null;
            // The left field takes the color picked as the field; the others go in a random order.
            var order = new List<Cable> { palette[0] };
            order.AddRange(palette.Skip(1).OrderBy(c => rng.Next()));
            var r = new Ribbon();
            for (int i = 0; i < widths.Count; i++)
                r.Stripes.Add(new Stripe(widths[i] / 32.0, order[i]));
            return r;
        }

        /// <summary>
        /// One color with dashed lines of another (Scott's pictures: white on blue, three columns; light on red, four
        /// columns further apart): 2 to 5 columns 3/16 to 3/8 inch apart, centered, each of 1 to 3 dashes.
        /// </summary>
        private Ribbon Dashed(Random rng)
        {
            var two = PickColors(rng, 2, MinPaletteDistance);
            if (two == null || !Colors.Distinct(two[0].Color, two[1].Color))
                return null;
            int columns = new[] { 2, 3, 3, 3, 4, 4, 5 }[rng.Next(7)];
            int width = 2 + rng.Next(2);                                   // 2 or 3 sixty-fourths
            int spacing = 12 + 2 * rng.Next(7);                            // 12 to 24 sixty-fourths (3/16 to 3/8 inch)
            while (spacing > 12 && (columns - 1) * spacing + width > 88 - 8)
                spacing -= 2;                                              // within the ribbon, 1/16 inch clear at each side
            if ((columns - 1) * spacing + width > 88 - 8)
                return null;
            int rows = new[] { 1, 2, 2, 2, 3 }[rng.Next(5)];
            // In 1/64 inch of the 24 high: the dashes and gaps, leaving at least 3/64 above and below.
            int length = rows == 1 ? 8 + 2 * rng.Next(3) : rows == 2 ? 6 : 4;
            int gap = rows == 1 ? 0 : rows == 2 ? 4 + rng.Next(3) : 3;
            var r = new Ribbon();
            r.Stripes.Add(new Stripe(StyleData.RibbonInches, two[0]));
            r.Dashes = new Dashes
            {
                Cable = two[1], Columns = columns, Width = width / 64.0, Spacing = spacing / 64.0,
                Rows = rows, Length = length / 64.0, Gap = gap / 64.0,
            };
            return r;
        }

        private Ribbon Procedural(Random rng, int colors)
        {
            // A stripe count (odd: a center and its mirrored sides) as the specification ribbons with that many colors
            // have, and a center width.
            int count = (stripesByColors.TryGetValue(colors, out var counts) ? counts : stripeCounts).Pick(rng);
            int center = centerUnits.Pick(rng);
            int side = (StyleData.Units - center) / 2;
            int sideStripes = (count - 1) / 2;
            if (sideStripes > side || sideStripes + 1 < colors)
                return null;

            var palette = PickColors(rng, colors, MinPaletteDistance);
            if (palette == null)
                return null;

            var left = Side(rng, side, sideStripes);
            if (left == null)
                return null;
            var right = left;

            // Colors: the widest stripe (or the center) is the field; thin ones are accents. No neighbors alike.
            var leftColors = Paint(rng, left, palette, null);
            if (leftColors == null)
                return null;
            int beside = leftColors[leftColors.Count - 1];
            int centerColor = PickIndex(rng, palette.Count, i => i != beside && Colors.Distinct(palette[i].Color, palette[beside].Color), i => center >= 8 ? (i == 0 ? 3.0 : 1.0) : (i == 0 ? 0.3 : 1.0));
            if (centerColor < 0)
                return null;
            var rightColors = leftColors;
            if (rightColors == null)
                return null;
            if (leftColors.Concat(rightColors).Append(centerColor).Distinct().Count() < palette.Count)
                return null; // a color left unused: try again

            var r = new Ribbon();
            for (int i = 0; i < left.Count; i++)
                r.Stripes.Add(new Stripe(left[i] / 32.0, palette[leftColors[i]]));
            r.Stripes.Add(new Stripe(center / 32.0, palette[centerColor]));
            for (int i = right.Count - 1; i >= 0; i--)
                r.Stripes.Add(new Stripe(right[i] / 32.0, palette[rightColors[i]]));
            return r;
        }

        /// <summary>
        /// A specification ribbon's stripe layout in new colors: its color slots filled by the usual rules (slot 0, the
        /// color covering the most width, by how often each color is a ribbon's field).
        /// </summary>
        private Ribbon FromPattern(Random rng, List<(double inches, int slot)[]> layouts, int index)
        {
            var p = layouts[index];
            int slots = p.Max(s => s.slot) + 1;
            var palette = PickColors(rng, slots, MinPaletteDistance);
            if (palette == null)
                return null;
            var r = new Ribbon();
            foreach (var (inches, slot) in p)
                r.Stripes.Add(new Stripe(inches, palette[slot]));
            return r;
        }

        /// <summary>The widths of one side, edge to center, in 1/32 inch: `stripes` of them adding up to `units`.</summary>
        private List<int> Side(Random rng, int units, int stripes)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var w = new List<int>();
                bool edge = stripes >= 3 && rng.NextDouble() < 0.6;
                if (edge) w.Add(1);
                while (w.Count < stripes)
                    w.Add(widthUnits.Pick(rng));
                int diff = units - w.Sum();
                // The field (the widest stripe that isn't the edge) takes up what's left over.
                int field = Enumerable.Range(edge ? 1 : 0, w.Count - (edge ? 1 : 0)).OrderByDescending(i => w[i]).First();
                w[field] += diff;
                if (w[field] >= 1)
                    return w;
            }
            return null;
        }

        /// <summary>How much more (or less) than the average color this one is used for a stripe this wide (1/32 inch):
        /// white is mostly thin stripes, the blues often wide ones.</summary>
        private double Suits(Cable c, int w) =>
            w >= 6 ? (c.Wide + 1.0) / (c.Uses + 2.0) / wideShare :
            w <= 2 ? (c.Thin + 1.0) / (c.Uses + 2.0) / thinShare : 1.0;

        /// <summary>A color index for each stripe of one side, edge to center: wide stripes favor the field (index 0).</summary>
        private List<int> Paint(Random rng, List<int> widths, List<Cable> palette, int? centerColor)
        {
            var colors = new List<int>();
            var used = new HashSet<int>();
            for (int i = 0; i < widths.Count; i++)
            {
                int prev = i > 0 ? colors[i - 1] : -1;
                bool last = i == widths.Count - 1;
                int w = widths[i];
                // Never beside a color too like it; colors not used yet are favored, so every color gets a stripe.
                bool Fits(int k) => prev < 0 || k != prev && Colors.Distinct(palette[k].Color, palette[prev].Color);
                bool BesideCenter(int k) => !last || !centerColor.HasValue ||
                    k != centerColor.Value && Colors.Distinct(palette[k].Color, palette[centerColor.Value].Color);
                int c = PickIndex(rng, palette.Count,
                    k => Fits(k) && BesideCenter(k),
                    k => (k == 0 ? (w >= 6 ? 4.0 : w >= 3 ? 1.5 : 0.3) : (w <= 2 ? 1.5 : 1.0)) * Suits(palette[k], w) * (used.Contains(k) ? 1.0 : 2.5));
                if (c < 0)
                    return null;
                colors.Add(c);
                used.Add(c);
            }
            return colors;
        }

        // ---- Horizontal stripes ------------------------------------------------------------------------------------

        /// <summary>Whether the stripes read the same from either end (widths and colors).</summary>
        private static bool Mirrored(Ribbon r)
        {
            for (int i = 0, j = r.Stripes.Count - 1; i < j; i++, j--)
                if (Math.Abs(r.Stripes[i].Inches - r.Stripes[j].Inches) > 1e-9 || r.Stripes[i].Cable != r.Stripes[j].Cable)
                    return false;
            return true;
        }

        /// <summary>
        /// Stripes along the ribbon, top to bottom, in 1/64 inch (3/8 inch is 24): three bands of three colors (as the
        /// Navy Presidential Unit Citation's), or a symmetric field with edges and a center line.
        /// </summary>
        private Ribbon Bands(Random rng)
        {
            var r = new Ribbon { Direction = StripeDirection.Horizontal };
            int colors = rng.NextDouble() < 0.6 ? 2 : 3;
            var palette = PickColors(rng, colors, MinPaletteDistance);
            if (palette == null) return null;
            // Edge, field, center: the edges 2-4, the center 2-6, the field the rest.
            int edge = 2 + rng.Next(3), mid = 2 + 2 * rng.Next(3), field = (24 - mid) / 2 - edge;
            var edgeColor = palette[1 % colors];
            var midColor = palette[colors - 1];
            r.Stripes.Add(new Stripe(edge / 64.0, edgeColor));
            r.Stripes.Add(new Stripe(field / 64.0, palette[0]));
            r.Stripes.Add(new Stripe(mid / 64.0, colors == 2 && rng.NextDouble() < 0.5 ? palette[0] : midColor));
            r.Stripes.Add(new Stripe(field / 64.0, palette[0]));
            r.Stripes.Add(new Stripe(edge / 64.0, edgeColor));
            return r;
        }

        // ---- Diagonal stripes, frames and devices ------------------------------------------------------------------

        /// <summary>A center stripe must be at least this wide (inches) to carry diagonal stripes.</summary>
        public const double DiagonalMinWidth = 7.0 / 16.0;
        /// <summary>The thin edge of the diagonals' color at each side of the stripe they cross.</summary>
        public const double DiagonalEdge = 1.0 / 32.0;
        /// <summary>How many diagonal ribbons are diagonal all across.</summary>
        private const double DiagonalWholeShare = 0.10;
        /// <summary>The narrowest stripe beside the middle that diagonals go in.</summary>
        public const double DiagonalSideMinWidth = 1.0 / 4.0;

        /// <summary>
        /// The whole ribbon diagonal (Scott): the ribbon's main color as the field, diagonals of a color standing apart
        /// from it all across, between thin edges of their own color at both ends (they never stop against a thick
        /// stripe). One slant all across counts as symmetric (Scott). Mirrored, it is a chevron: the halves slant opposite
        /// ways, rising toward the middle, either side of a thin center stripe of the diagonals' color. False if no color
        /// stands apart from the field.
        /// </summary>
        private bool WholeDiagonal(Random rng, Ribbon r, bool mirrored)
        {
            var field = r.Stripes.GroupBy(s => s.Cable).OrderByDescending(g => g.Sum(s => s.Inches)).First().Key;
            var own = r.Stripes.Select(s => s.Cable).Distinct().Where(c => Colors.Distinct(c.Color, field.Color)).ToList();
            var cable = own.Count > 0 && rng.NextDouble() < 0.6 ? own[rng.Next(own.Count)] : null;
            for (int tries = 0; cable == null && tries < 100; tries++)
            {
                var c = data.Palette[Weighted(rng, paletteWeights)];
                if (Colors.Distinct(c.Color, field.Color)) cable = c;
            }
            if (cable == null)
                return false;
            int width = 1 + rng.Next(3), gap = 2 + rng.Next(3);
            double angle = rng.NextDouble() < 0.5 ? 45 : 60;
            if (rng.NextDouble() < 0.5) angle = -angle;
            // In 1/32 inch: the ribbon is 44 units, edges 1, a chevron's center stripe 2.
            double u = 1.0 / 32, all = StyleData.RibbonInches;
            r.Stripes.Clear();
            r.Diagonals.Clear();
            r.Stripes.Add(new Stripe(u, cable));
            if (mirrored)
            {
                r.Stripes.Add(new Stripe(20 * u, field));
                r.Stripes.Add(new Stripe(2 * u, cable));
                r.Stripes.Add(new Stripe(20 * u, field));
                r.Diagonals.Add(new Diagonal { Cable = cable, Width = width / 32.0, Gap = gap / 32.0, Angle = angle, From = u, To = 21 * u });
                r.Diagonals.Add(new Diagonal { Cable = cable, Width = width / 32.0, Gap = gap / 32.0, Angle = -angle, From = 23 * u, To = all - u });
            }
            else
            {
                r.Stripes.Add(new Stripe(all - 2 * u, field));
                r.Diagonals.Add(new Diagonal { Cable = cable, Width = width / 32.0, Gap = gap / 32.0, Angle = angle, From = u, To = all - u });
            }
            r.Stripes.Add(new Stripe(u, cable));
            return true;
        }

        /// <summary>
        /// Diagonal stripes inside the middle stripe, when it is one wide color (at least 7/16 inch), and/or inside wide
        /// stripes beside it (at least 1/4 inch, Scott), never across another stripe. On a symmetric ribbon the stripes
        /// beside the middle come as a mirrored pair with mirrored slants (Scott): diagonals rising toward the middle on
        /// the left rise toward it on the right too. Each stripe they cross gets a thin edge of their color at each side,
        /// and they run between those edges (Scott: they never stop against a thick stripe). A ribbon without a stripe
        /// wide enough gets none.
        /// </summary>
        private void AddDiagonal(Random rng, Ribbon r)
        {
            // Now and then the whole ribbon is diagonal (Scott), a chevron or one slant; one slant all across counts as
            // symmetric (Scott), so Symmetric only allows both.
            double wholeRoll = rng.NextDouble();
            bool chevronRoll = rng.NextDouble() < 0.5;
            if (wholeRoll < DiagonalWholeShare && WholeDiagonal(rng, r, chevronRoll))
                return;
            int n = r.Stripes.Count;
            double scale = StyleData.RibbonInches / r.TotalInches, half = StyleData.RibbonInches / 2;
            var from = new double[n];
            var to = new double[n];
            double at = 0;
            int mid = -1;
            for (int i = 0; i < n; i++)
            {
                from[i] = at;
                to[i] = at += r.Stripes[i].Inches * scale;
                if (mid < 0 && from[i] <= half && to[i] >= half) mid = i;
            }
            if (mid < 0)
                return;
            bool symmetric = Enumerable.Range(0, n / 2).All(i => r.Stripes[i].Cable == r.Stripes[n - 1 - i].Cable
                && Math.Abs(r.Stripes[i].Inches - r.Stripes[n - 1 - i].Inches) < 1e-9);
            bool middleFits = to[mid] - from[mid] >= DiagonalMinWidth - 1e-9;
            // Stripes beside the middle wide enough, not at the ribbon's edge, not next to the middle (their edges would
            // run into the middle's), left of the middle (their mirror goes with them) on a symmetric ribbon.
            var sides = Enumerable.Range(1, Math.Max(0, n - 2))
                .Where(i => i != mid && Math.Abs(i - mid) > 1 && to[i] - from[i] >= DiagonalSideMinWidth - 1e-9 && (!symmetric || i < mid))
                .ToList();

            // Where: the middle, stripes beside it, or both (the dice are rolled whatever is possible).
            double where = rng.NextDouble();
            int sidePick = rng.Next(1 << 20);
            bool useMiddle = middleFits && (sides.Count == 0 || where < 0.75);
            bool useSides = sides.Count > 0 && (!middleFits || where >= 0.5);
            // A symmetric ribbon never has both (Scott): the middle's diagonals slant one way, so with a mirrored pair
            // beside it the ribbon would not be symmetric. The same roll picks one of the two.
            if (symmetric && useMiddle && useSides)
            {
                if (where < 0.625) useSides = false;
                else useMiddle = false;
            }
            var regions = new List<int>();
            if (useMiddle)
                regions.Add(mid);
            int sideLeft = -1;
            if (useSides)
            {
                sideLeft = sides[sidePick % sides.Count];
                regions.Add(sideLeft);
                if (symmetric)
                    regions.Add(n - 1 - sideLeft);
            }
            if (regions.Count == 0)
                return;

            // The diagonals' color stands out from each stripe they cross and the stripes beside it: it also edges
            // those stripes, and must not run into a neighbor of its own color.
            bool Stands(Cable c) => regions.All(i => Colors.Distinct(c.Color, r.Stripes[i].Cable.Color)
                && (i == 0 || Colors.Distinct(c.Color, r.Stripes[i - 1].Cable.Color))
                && (i + 1 >= n || Colors.Distinct(c.Color, r.Stripes[i + 1].Cable.Color)));
            // One of the ribbon's own colors, most often.
            var own = r.Stripes.Select(s => s.Cable).Distinct().Where(Stands).ToList();
            var cable = own.Count > 0 && rng.NextDouble() < 0.6 ? own[rng.Next(own.Count)] : null;
            for (int tries = 0; cable == null && tries < 100; tries++)
            {
                var c = data.Palette[Weighted(rng, paletteWeights)];
                if (Stands(c)) cable = c;
            }
            if (cable == null)
                return;
            int width = 1 + rng.Next(3), gap = 2 + rng.Next(3);
            double angle = rng.NextDouble() < 0.5 ? 45 : 60;
            if (rng.NextDouble() < 0.5) angle = -angle;   // up to the right, or down to the right
            double sideAngle = rng.NextDouble() < 0.5 ? 45 : 60;
            if (rng.NextDouble() < 0.5) sideAngle = -sideAngle;

            // Right to left, so carving the edges never moves a stripe still to come.
            double edge = DiagonalEdge / scale;
            foreach (int i in regions.OrderByDescending(i => i))
            {
                var crossed = r.Stripes[i];
                r.Stripes[i] = new Stripe(crossed.Inches - 2 * edge, crossed.Cable);
                r.Stripes.Insert(i + 1, new Stripe(edge, cable));
                r.Stripes.Insert(i, new Stripe(edge, cable));
                // The right one of a mirrored pair slants the mirror way: rising toward the middle on both sides.
                double a = i == mid ? angle : symmetric && i > mid ? -sideAngle : sideAngle;
                r.Diagonals.Insert(0, new Diagonal { Cable = cable, Width = width / 32.0, Gap = gap / 32.0, Angle = a, From = from[i] + DiagonalEdge, To = to[i] - DiagonalEdge });
            }
        }

        private static void AddDevices(Random rng, Ribbon r)
        {
            double x = rng.NextDouble();
            void Count(LevelScheme s, int min, int max) => r.Devices.AddRange(Levels.For(s, min + rng.Next(max - min + 1)));
            if (x < 0.25) Count(LevelScheme.SilverGoldStars, 1, 5);
            else if (x < 0.40) Count(LevelScheme.BronzeSilverStars, 1, 6);
            else if (x < 0.60) Count(LevelScheme.BronzeSilverOakLeaves, 1, 5);
            else if (x < 0.67) Count(LevelScheme.Numerals, 2, 9);
            else if (x < 0.79)
            {
                r.Devices.Add(Device.Letter('V', rng.NextDouble() < 0.8 ? Metal.Bronze : Metal.Gold));
                if (rng.NextDouble() < 0.4) Count(LevelScheme.BronzeSilverOakLeaves, 1, 2);
            }
            else if (x < 0.85) r.Devices.Add(Device.Letter('C', Metal.Bronze));
            else if (x < 0.89) r.Devices.Add(Device.Letter('R', Metal.Bronze));
            else if (x < 0.95)
            {
                r.Devices.Add(new Device(DeviceKind.Arrowhead, Metal.Bronze));
                if (rng.NextDouble() < 0.5) Count(LevelScheme.BronzeSilverStars, 1, 3);
            }
            else r.Devices.Add(new Device(DeviceKind.Hourglass, rng.NextDouble() < 0.6 ? Metal.Bronze : Metal.Silver));
            while (r.Devices.Count > 0 && !DeviceArt.Fits(r.Devices, r.Frame.HasValue))
                r.Devices.RemoveAt(r.Devices.Count - 1);
        }

        /// <summary>Whether every two stripes side by side are easy to tell apart (a color beside itself merges).</summary>
        private static bool NeighborsDistinct(Ribbon r)
        {
            for (int i = 1; i < r.Stripes.Count; i++)
            {
                var a = r.Stripes[i - 1].Cable.Color;
                var b = r.Stripes[i].Cable.Color;
                if (a.ToArgb() != b.ToArgb() && !Colors.Distinct(a, b))
                    return false;
            }
            return true;
        }

        // ---- Shared ------------------------------------------------------------------------------------------------

        /// <summary>`n` palette colors, each at least `minDistance` from the others; null if they couldn't be found.</summary>
        private List<Cable> PickColors(Random rng, int n, double minDistance, bool field = true)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                var chosen = new List<Cable>();
                for (int tries = 0; chosen.Count < n && tries < 200; tries++)
                {
                    var c = data.Palette[Weighted(rng, field && chosen.Count == 0 ? fieldWeights : paletteWeights)];
                    if (chosen.All(x => Colors.Distance(x.Color, c.Color) >= minDistance))
                        chosen.Add(c);
                }
                if (chosen.Count == n)
                    return chosen;
                minDistance *= 0.9;
            }
            return null;
        }

        private Ribbon Fallback(Random rng)
        {
            var a = data.Palette[rng.Next(data.Palette.Count)];
            var b = data.Palette.OrderByDescending(c => Colors.Visibility(c.Color, a.Color)).First();
            var r = new Ribbon();
            foreach (var (w, c) in new[] { (4, 0), (14, 1), (8, 0), (14, 1), (4, 0) })
                r.Stripes.Add(new Stripe(w / 32.0, c == 0 ? a : b));
            return r;
        }

        /// <summary>Values and how often each occurs, to draw from in proportion.</summary>
        private sealed class Table
        {
            private readonly int[] keys;
            private readonly double[] weights;
            public Table(IEnumerable<KeyValuePair<int, int>> counts)
            {
                var sorted = counts.OrderBy(kv => kv.Key).ToArray();
                keys = sorted.Select(kv => kv.Key).ToArray();
                weights = sorted.Select(kv => (double)kv.Value).ToArray();
            }
            public int Pick(Random rng) => keys[Weighted(rng, weights)];
        }

        private static int Weighted(Random rng, double[] weights)
        {
            double x = rng.NextDouble() * weights.Sum();
            for (int i = 0; i < weights.Length; i++)
            {
                x -= weights[i];
                if (x < 0) return i;
            }
            return weights.Length - 1;
        }

        /// <summary>A random index below n among those allowed, by weight; -1 if none is allowed.</summary>
        private static int PickIndex(Random rng, int n, Func<int, bool> allowed, Func<int, double> weight)
        {
            var w = Enumerable.Range(0, n).Select(i => allowed(i) ? weight(i) : 0).ToArray();
            return w.Sum() <= 0 ? -1 : Weighted(rng, w);
        }
    }
}
