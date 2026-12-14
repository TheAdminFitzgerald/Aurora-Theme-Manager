using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// Devices added to a medal's own picture, in ATM's Active Medals (Scott). A ribbon AMG made (its seed kept in the
    /// picture) is drawn again whole with the devices. Any other picture keeps its own pixels: the frame and devices are
    /// drawn over the opaque box of the picture as it was before any devices (kept in the copy as "base"), so they can be
    /// changed or taken off again later. Every copy keeps the ribbon (seed, devices, base, source name) in its metadata.
    /// </summary>
    internal static class Decorator
    {
        /// <summary>The ribbon of a medal picture as Active Medals edits it; null if no ribbon can be found in it.</summary>
        public static Ribbon Read(string path)
        {
            var data = StyleData.Instance;
            var kept = RibbonData.ReadFrom(path, data);
            if (kept != null)
            {
                if (kept.Base == null && string.IsNullOrEmpty(kept.Source))
                    kept.Source = Path.GetFileName(path);
                return kept;
            }
            // A picture the generator didn't make: read for its seed; its own pixels are the base, with no devices added yet.
            var r = MedalReader.Read(path, data);
            if (r == null)
                return null;
            r.Devices.Clear();
            r.Frame = null;
            r.Kept = null;
            r.Base = File.ReadAllBytes(path);
            r.Source = Path.GetFileName(path);
            return RibbonCode.Canonical(r, data);
        }

        /// <summary>
        /// The whole ribbon of a medal picture, devices and frame included, to remix or re-roll: an AMG ribbon as kept; any
        /// other picture (or one decorated over another picture) read from its pixels. Null if no ribbon is found.
        /// </summary>
        public static Ribbon ReadWhole(string path)
        {
            var data = StyleData.Instance;
            var kept = RibbonData.ReadFrom(path, data);
            if (kept != null && kept.Base == null)
                return kept;
            var r = MedalReader.Read(path, data);
            if (r == null)
                return null;
            r.Kept = null;
            r.Base = null;
            r.Source = null;
            return RibbonCode.Canonical(r, data);
        }

        /// <summary>The picture of the decorated ribbon, as PNG bytes with the ribbon kept in it. Drawn at `width` when whole.</summary>
        public static byte[] Draw(Ribbon r, int width)
        {
            using (var bmp = r.Base != null ? Over(r) : RibbonRenderer.Render(r, new RenderOptions { Width = width, Weave = true, Border = true }))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return RibbonData.AddTo(ms.ToArray(), r, bmp.Width, bmp.Height);
            }
        }

        /// <summary>The base picture with the frame and devices drawn over its opaque box (the ribbon in it).</summary>
        private static Bitmap Over(Ribbon r)
        {
            Bitmap bmp;
            using (var ms = new MemoryStream(r.Base))
            using (var img = Image.FromStream(ms))
            {
                bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                    g.DrawImage(img, 0, 0, img.Width, img.Height);
            }
            var box = OpaqueBox(bmp);
            if (box.Width < 10 || box.Height < 4 || (!r.Frame.HasValue && r.Devices.Count == 0))
                return bmp;
            var plain = r.Clone();
            plain.Kept = null;   // drawn afresh for this box
            using (var metal = RibbonRenderer.Metal(plain, box.Width, box.Height))
            using (var g = Graphics.FromImage(bmp))
                g.DrawImage(metal, box.X, box.Y, box.Width, box.Height);
            return bmp;
        }

        /// <summary>The picture's opaque part: the ribbon (Aurora's pictures are 120 x 50 with the ribbon across the middle).</summary>
        private static Rectangle OpaqueBox(Bitmap bmp)
        {
            int left = bmp.Width, right = -1, top = bmp.Height, bottom = -1;
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                    if (bmp.GetPixel(x, y).A >= 128)
                    {
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                    }
            return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }
    }
}
