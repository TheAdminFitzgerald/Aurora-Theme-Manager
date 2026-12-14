using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// Reads a medal picture (Aurora's Medals folder, ATM's sets, or the generator's own) back into a ribbon, so it can be remixed
    /// and given devices: its stripes across, each matched to the nearest regulation color, and a frame if it has one.
    /// The picture is not kept: the generator draws the ribbon again in its own style. Devices already drawn on the picture are
    /// left out, and diagonal or horizontal stripes are read as vertical ones.
    /// </summary>
    internal static class MedalReader
    {
        /// <summary>The share of a column's sampled pixels darker than its color: the weave's light rows show the color.</summary>
        private const double Light = 0.65;
        /// <summary>A picture this much taller than a ribbon's 3:11 has a frame round it, whatever its band looks like.</summary>
        private const double FramedAspect = 0.36;
        /// <summary>Two columns this far apart (CIE76) are different stripes.</summary>
        private const double StripeBreak = 14;

        /// <summary>
        /// The ribbon in the picture at path; null if no ribbon could be found in it. A picture AMG saved has the ribbon
        /// kept in it (RibbonData), which comes back exactly, as does one named AMG-&lt;seed&gt;.png; any other picture
        /// is read, and gets the seed of what was read.
        /// </summary>
        public static Ribbon Read(string path, StyleData data)
        {
            var kept = RibbonData.ReadFrom(path, data) ?? RibbonCode.FromText(path, data);
            if (kept != null)
                return kept;
            using (var loaded = Image.FromFile(path))
            using (var bmp = new Bitmap(loaded.Width, loaded.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                    g.DrawImage(loaded, 0, 0, loaded.Width, loaded.Height);
                var r = Read(bmp, data);
                return r == null ? null : RibbonCode.Canonical(r, data);
            }
        }

        private static Ribbon Read(Bitmap bmp, StyleData data)
        {
            var px = Pixels(bmp);
            int w = bmp.Width, h = bmp.Height;

            // The ribbon: the opaque part of the picture.
            int left = w, right = -1, top = h, bottom = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[y * w + x].A >= 128)
                    {
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                    }
            if (right - left < 10 || bottom - top < 4)
                return null;
            var box = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);

            // A frame: a picture taller than a ribbon, or a band about a sixth of the height all round (as AMG draws one)
            // that is one metal color along its whole length, unlike the stripes inside it. Gold or silver by its color.
            Metal? frame = null;
            {
                int t = Math.Max(2, (int)Math.Round(box.Height * DeviceArt.FrameShare));
                var inner = Rectangle.Inflate(box, -(t + 1), -(t + 1));
                if (inner.Width >= 10 && inner.Height >= 4 && (box.Height > box.Width * FramedAspect || IsFrame(px, w, box, t, inner)))
                {
                    var band = new List<Color>();
                    for (int y = box.Top; y < box.Top + t; y++)
                        for (int x = box.Left; x < box.Right; x++)
                            band.Add(px[y * w + x]);
                    var c = Median(band);
                    frame = c.R - c.B > 40 ? Metal.Gold : Metal.Silver;
                    box = inner;
                }
            }

            // Each column's color: the median over bands above and below the middle (clear of devices, which sit in the
            // middle), which also evens out the weave's light and dark rows.
            var rows = new List<int>();
            for (int y = box.Top; y < box.Bottom; y++)
            {
                double f = (y - box.Top + 0.5) / box.Height;
                if (f >= 0.15 && f <= 0.35 || f >= 0.65 && f <= 0.85)
                    rows.Add(y);
            }
            // Devices first: they reach into those bands, so they are looked for against rows nearer the edges, clear of
            // them; and the columns they cover take their stripe colors from those rows too.
            var edgeRows = Enumerable.Range(box.Top, box.Height)
                .Where(y => { double f = (y - box.Top + 0.5) / box.Height; return f >= 0.08 && f <= 0.2 || f >= 0.8 && f <= 0.92; }).ToList();
            var covered = new bool[box.Width];
            var devices = FindDevices(px, w, box, edgeRows, frame.HasValue, covered);

            var columns = new Color[box.Width];
            for (int x = 0; x < box.Width; x++)
                columns[x] = Percentile((covered[x] ? edgeRows : rows).Select(y => px[y * w + box.Left + x]).ToList(), Light);

            // A symmetric ribbon (most are) is read from its left half to the middle and mirrored, so it comes out exactly
            // symmetric and stays so when remixed (Scott); each column is averaged with its mirror first.
            bool symmetric = IsSymmetric(columns);
            int half = (columns.Length + 1) / 2;
            if (symmetric)
                columns = Enumerable.Range(0, half).Select(x => Mix(columns[x], columns[columns.Length - 1 - x])).ToArray();

            // Runs of columns of one color.
            var runs = new List<(int width, List<Color> colors)>();
            foreach (var c in columns)
            {
                if (runs.Count > 0 && Distance(Median(runs[runs.Count - 1].colors), c) < StripeBreak)
                {
                    var last = runs[runs.Count - 1];
                    last.colors.Add(c);
                    runs[runs.Count - 1] = (last.width + 1, last.colors);
                }
                else
                    runs.Add((1, new List<Color> { c }));
            }
            // A column on its own between two stripes is where they blend: it goes to the one it is more like.
            for (int i = 0; i < runs.Count && runs.Count > 1; i++)
            {
                if (runs[i].width > 1) continue;
                var c = runs[i].colors[0];
                int to = i == 0 ? 1 : i == runs.Count - 1 ? i - 1
                    : Distance(Median(runs[i - 1].colors), c) <= Distance(Median(runs[i + 1].colors), c) ? i - 1 : i + 1;
                runs[to] = (runs[to].width + 1, runs[to].colors);
                runs.RemoveAt(i);
                i = Math.Max(-1, i - 2);
            }

            // Mirrored: the run at the middle is the center stripe (both halves of it), the others repeat in reverse.
            if (symmetric)
            {
                int n = runs.Count;
                var last = runs[n - 1];
                runs[n - 1] = (last.width * 2 - (box.Width % 2), last.colors);
                for (int i = n - 2; i >= 0; i--)
                    runs.Add(runs[i]);
            }

            // Each run to the nearest regulation color, and runs that come out the same color joined.
            var r = new Ribbon { Frame = frame };
            foreach (var (width, colors) in runs)
            {
                var cable = Nearest(Median(colors), data.Palette);
                double inches = width * StyleData.RibbonInches / box.Width;
                int n = r.Stripes.Count;
                if (n > 0 && r.Stripes[n - 1].Cable == cable)
                    r.Stripes[n - 1].Inches += inches;
                else
                    r.Stripes.Add(new Stripe(inches, cable));
            }
            if (r.Stripes.Count == 0)
                return null;
            r.Devices.AddRange(devices);
            return r;
        }

        // ---- Devices ------------------------------------------------------------------------------------------------

        /// <summary>A pixel this far (CIE76) from every stripe color sampled in its column is part of a device.</summary>
        private const double DeviceBreak = 24;

        /// <summary>
        /// The devices on the picture, left to right, as AMG devices (so they can be removed or changed): the pixels in the
        /// middle that match none of their column's stripe colors (light or dark weave rows alike), grouped into rows of
        /// devices where the gaps are small; each group matched to the AMG device kind and count (one to four, or one
        /// letter, numeral or Roman numeral) whose drawing covers the same pixels best, and given the nearest metal.
        /// </summary>
        private static List<Device> FindDevices(Color[] px, int w, Rectangle box, List<int> rows, bool framed, bool[] covered)
        {
            var found = new List<Device>();
            int bw = box.Width, bh = box.Height;
            if (bw < 20 || bh < 8 || rows.Count == 0)
                return found;

            // Each column's stripe colors, as sampled above and below the middle.
            var samples = new (double L, double A, double B)[bw][];
            for (int x = 0; x < bw; x++)
                samples[x] = rows.Select(y => Colors.Lab(px[y * w + box.Left + x])).ToArray();

            var mask = new bool[bw, bh];
            int y0 = (int)(bh * 0.12), y1 = (int)Math.Ceiling(bh * 0.88);
            for (int y = y0; y < y1; y++)
                for (int x = 2; x < bw - 2; x++)
                {
                    var (l, a, b) = Colors.Lab(px[(box.Top + y) * w + box.Left + x]);
                    double nearest = double.MaxValue;
                    foreach (var (sl, sa, sb) in samples[x])
                        nearest = Math.Min(nearest, (l - sl) * (l - sl) + (a - sa) * (a - sa) + (b - sb) * (b - sb));
                    mask[x, y] = nearest > DeviceBreak * DeviceBreak;
                }

            // Stripes along the ribbon (horizontal ones) differ from the samples across whole rows: no devices are looked
            // for on such a ribbon.
            for (int y = 0; y < bh; y++)
            {
                int across = 0;
                for (int x = 0; x < bw; x++) if (mask[x, y]) across++;
                if (across > bw / 2) return found;
            }

            // Blobs (8-connected); specks dropped.
            var label = new int[bw, bh];
            var blobs = new List<List<Point>>();
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    if (!mask[x, y] || label[x, y] != 0) continue;
                    var blob = new List<Point>();
                    var stack = new Stack<Point>();
                    stack.Push(new Point(x, y));
                    label[x, y] = blobs.Count + 1;
                    while (stack.Count > 0)
                    {
                        var p = stack.Pop();
                        blob.Add(p);
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = p.X + dx, ny = p.Y + dy;
                                if (nx < 0 || ny < 0 || nx >= bw || ny >= bh || !mask[nx, ny] || label[nx, ny] != 0) continue;
                                label[nx, ny] = blobs.Count + 1;
                                stack.Push(new Point(nx, ny));
                            }
                    }
                    blobs.Add(blob);
                }
            int speck = Math.Max(6, bh * bh / 60);
            blobs = blobs.Where(b => b.Count >= speck && b.Max(p => p.Y) - b.Min(p => p.Y) >= bh / 6).ToList();
            if (blobs.Count == 0)
                return found;

            // Rows of devices: blobs closer than about an eighth of the height are one group (AMG puts devices of one
            // kind almost touching, and different kinds a quarter of the height apart).
            blobs.Sort((p, q) => p.Min(t => t.X).CompareTo(q.Min(t => t.X)));
            var groups = new List<List<List<Point>>>();
            int lastRight = int.MinValue;
            foreach (var blob in blobs)
            {
                int left = blob.Min(p => p.X), right = blob.Max(p => p.X);
                if (groups.Count > 0 && left - lastRight <= Math.Max(2, bh / 5))
                {
                    groups[groups.Count - 1].Add(blob);
                    lastRight = Math.Max(lastRight, right);
                }
                else
                {
                    groups.Add(new List<List<Point>> { blob });
                    lastRight = right;
                }
            }

            // Devices sit in a row across the middle: a spread that isn't centered, or is wider than a row of devices can
            // be, is the ribbon's own pattern (diagonal stripes), not devices.
            int spanLeft = groups[0][0].Min(p => p.X), spanRight = groups[groups.Count - 1].SelectMany(b => b).Max(p => p.X) + 1;
            if (Math.Abs((spanLeft + spanRight) / 2.0 - bw / 2.0) > bw * 0.12 || spanRight - spanLeft > (DeviceArt.MaxSpan + 0.3) * bh)
                return found;

            foreach (var g in groups)
            {
                var all = g.SelectMany(b => b).ToList();
                var metal = MetalOf(all.Select(p => px[(box.Top + p.Y) * w + box.Left + p.X]).ToList());
                var best = Identify(g, bw, bh, metal);
                if (best != null)
                {
                    found.AddRange(PerDeviceMetal(best, all, px, w, box));
                    for (int x = Math.Max(0, all.Min(p => p.X) - 1); x <= Math.Min(bw - 1, all.Max(p => p.X) + 1); x++)
                        covered[x] = true;
                }
            }
            while (found.Count > 0 && !DeviceArt.Fits(found, framed))
                found.RemoveAt(found.Count - 1);
            return found;
        }

        /// <summary>
        /// Each device in a group given the metal of its own pixels (a silver star beside a bronze one): the group's pixels
        /// are shared out by which device's drawn width they fall in.
        /// </summary>
        private static List<Device> PerDeviceMetal(List<Device> devices, List<Point> group, Color[] px, int w, Rectangle box)
        {
            if (devices.Count < 2)
                return devices;
            float left = group.Min(p => p.X), right = group.Max(p => p.X) + 1, step = (right - left) / devices.Count;
            var result = new List<Device>();
            for (int i = 0; i < devices.Count; i++)
            {
                float a = left + i * step, b = a + step;
                var mine = group.Where(p => p.X >= a && p.X < b).Select(p => px[(box.Top + p.Y) * w + box.Left + p.X]).ToList();
                var d = devices[i];
                result.Add(mine.Count == 0 ? d : new Device(d.Kind, MetalOf(mine), d.Number));
            }
            return result;
        }

        /// <summary>The AMG devices whose drawing, centered where the group is, covers the group's pixels best.</summary>
        private static List<Device> Identify(List<List<Point>> blobs, int bw, int bh, Metal metal)
        {
            var group = blobs.SelectMany(b => b).ToList();
            var candidates = new List<List<Device>>();
            // One to four of one kind (devices of one kind may touch and make one blob); each one more costs a little, so
            // a single device isn't split into several.
            int most = DeviceArt.MaxOfOneShape;
            foreach (var kind in new[] { DeviceKind.Star, DeviceKind.OakLeaf, DeviceKind.Arrowhead, DeviceKind.Hourglass, DeviceKind.Cross, DeviceKind.Skull })
                for (int n = 1; n <= most; n++)
                    candidates.Add(Enumerable.Repeat(new Device(kind, metal), n).ToList());
            var texts = new List<List<Device>>();
            for (int c = 0; c < 26; c++) texts.Add(new List<Device> { new Device(DeviceKind.Letter, metal, c) });
            for (int d = 0; d <= 9; d++) texts.Add(new List<Device> { new Device(DeviceKind.Numeral, metal, d) });
            for (int v = 1; v <= Device.MaxFoundRoman; v++) texts.Add(new List<Device> { new Device(DeviceKind.Roman, metal, v) });
            // A single piece can't be several characters.
            candidates.AddRange(texts.Where(t => t[0].Text.Length <= blobs.Count));
            // Several blobs may be letters side by side ("GA"): each read as a letter or numeral on its own.
            if (blobs.Count > 1 && blobs.Count <= 4)
            {
                var word = new List<Device>();
                foreach (var b in blobs)
                {
                    var one = Best(new HashSet<Point>(b), texts, bw, bh, out _);
                    if (one != null) word.AddRange(one);
                }
                if (word.Count == blobs.Count)
                    candidates.Add(word);
            }
            var best0 = Best(new HashSet<Point>(group), candidates, bw, bh, out double score0);
            return score0 >= 0.2 ? best0 : null;
        }

        /// <summary>The candidate whose drawing, centered on the target, overlaps it best, and how well (IoU).</summary>
        private static List<Device> Best(HashSet<Point> target, List<List<Device>> candidates, int bw, int bh, out double bestScore)
        {
            float cx = (target.Min(p => p.X) + target.Max(p => p.X) + 1) / 2f;

            List<Device> best = null;
            bestScore = 0;
            using (var bmp = new Bitmap(bw, bh, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                foreach (var devices in candidates)
                    foreach (float scale in new[] { 0.7f, 0.85f, 1f, 1.2f })
                    {
                        g.Clear(Color.Black);
                        var shapes = DeviceArt.Shapes(devices, new RectangleF(cx - bw, 0, 2 * bw, bh), bh * scale);
                        using (var white = new SolidBrush(Color.White))
                        using (var pen = new Pen(Color.White, Math.Max(1f, RibbonRenderer.DeviceOutline * bh / 30f)))
                            foreach (var s in shapes)
                            {
                                g.FillPath(white, s.Path);
                                g.DrawPath(pen, s.Path);
                                s.Path.Dispose();
                            }
                        double score = Overlap(bmp, target) - ExtraCost * (devices.Count - 1);
                        if (score > bestScore) { bestScore = score; best = devices; }
                    }
            }
            return best;
        }

        /// <summary>What each device past the first costs a candidate's overlap score.</summary>
        private const double ExtraCost = 0.03;

        /// <summary>Intersection over union of the drawn (white) pixels and the target pixels.</summary>
        private static double Overlap(Bitmap bmp, HashSet<Point> target)
        {
            var px = Pixels(bmp);
            int both = 0, drawn = 0;
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].R < 128) continue;
                drawn++;
                if (target.Contains(new Point(i % bmp.Width, i / bmp.Width))) both++;
            }
            int union = drawn + target.Count - both;
            return union == 0 ? 0 : (double)both / union;
        }

        /// <summary>Gold, silver or bronze, whichever a device's lighter pixels (its face, not its outline) are nearest.</summary>
        private static Metal MetalOf(List<Color> colors)
        {
            var face = colors.OrderByDescending(c => c.R + c.G + c.B).Take(Math.Max(1, colors.Count / 2)).ToList();
            var c0 = Median(face);
            return new[] { Metal.Gold, Metal.Silver, Metal.Bronze }
                .OrderBy(m => Distance(c0, Mix(DeviceArt.Light(m), DeviceArt.Dark(m)))).First();
        }

        /// <summary>Whether the columns read the same from either edge: nearly every column close to its mirror.</summary>
        private static bool IsSymmetric(Color[] columns)
        {
            int n = columns.Length, close = 0, pairs = n / 2;
            for (int x = 0; x < pairs; x++)
                if (Distance(columns[x], columns[n - 1 - x]) < 20) close++;
            return pairs > 0 && close >= pairs * 0.9;
        }

        private static Color Mix(Color a, Color b) => Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2);

        private static Color[] Pixels(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var raw = new int[bmp.Width * bmp.Height];
                for (int y = 0; y < bmp.Height; y++)
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, raw, y * bmp.Width, bmp.Width);
                return raw.Select(Color.FromArgb).ToArray();
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        /// <summary>
        /// Whether the band t wide round box is a frame: along the top and bottom, each column's band color stays close to
        /// the band's own color (one metal all along), and in most columns it differs from the stripe just inside.
        /// </summary>
        private static bool IsFrame(Color[] px, int w, Rectangle box, int t, Rectangle inner)
        {
            var band = new List<Color>();
            int differs = 0, total = 0;
            var cols = new List<Color>();
            for (int x = inner.Left; x < inner.Right; x++)
            {
                var edge = new List<Color>();
                for (int k = 0; k < t; k++)
                {
                    edge.Add(px[(box.Top + k) * w + x]);
                    edge.Add(px[(box.Bottom - 1 - k) * w + x]);
                }
                var e = Median(edge);
                cols.Add(e);
                var inside = Median(Enumerable.Range(inner.Top, inner.Height).Select(y => px[y * w + x]).ToList());
                total++;
                if (Distance(e, inside) > 25) differs++;
            }
            var metal = Median(cols);
            double spread = cols.Average(c => Distance(c, metal));
            bool topDiffers = differs >= total * 0.6;
            if (spread < 12 && topDiffers)
                return true;
            // A leafy frame is too uneven for that, and a gold one round a yellow ribbon is like it along the top: then
            // its sides must be the same metal as its top and bottom, and the stripes inside differ from it somewhere.
            var leftSide = new List<Color>();
            var rightSide = new List<Color>();
            var leftIn = new List<Color>();
            var rightIn = new List<Color>();
            for (int y = inner.Top; y < inner.Bottom; y++)
            {
                for (int k = 0; k < t; k++)
                {
                    leftSide.Add(px[y * w + box.Left + k]);
                    rightSide.Add(px[y * w + box.Right - 1 - k]);
                }
                leftIn.Add(px[y * w + inner.Left + 1]);
                rightIn.Add(px[y * w + inner.Right - 2]);
            }
            Color l = Median(leftSide), r = Median(rightSide);
            bool sidesMetal = Distance(l, metal) < 15 && Distance(r, metal) < 15;
            bool sidesDiffer = Distance(l, Median(leftIn)) > 25 || Distance(r, Median(rightIn)) > 25;
            return spread < 22 && sidesMetal && (topDiffers || sidesDiffer);
        }

        private static Color Percentile(List<Color> colors, double p)
        {
            int P(Func<Color, int> part)
            {
                var v = colors.Select(part).OrderBy(x => x).ToList();
                return v[Math.Min(v.Count - 1, (int)Math.Round(p * (v.Count - 1)))];
            }
            return Color.FromArgb(P(c => c.R), P(c => c.G), P(c => c.B));
        }

        private static Color Median(List<Color> colors)
        {
            int M(Func<Color, int> part)
            {
                var v = colors.Select(part).OrderBy(x => x).ToList();
                return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
            }
            return Color.FromArgb(M(c => c.R), M(c => c.G), M(c => c.B));
        }

        private static double Distance(Color a, Color b)
        {
            var (l1, a1, b1) = Colors.Lab(a);
            var (l2, a2, b2) = Colors.Lab(b);
            return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
        }

        private static Cable Nearest(Color c, List<Cable> palette) => palette.OrderBy(p => Distance(p.Color, c)).First();
    }
}
