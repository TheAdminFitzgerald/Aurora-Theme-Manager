using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace AuroraMedalGenerator
{
    /// <summary>Saves ribbons as PNG files (each with the ribbon kept in it).</summary>
    internal static class Exporter
    {
        /// <summary>"Medal-&lt;md5&gt;.png" (Scott): MD5 of the file's bytes, lower-case hex as md5sum prints it.</summary>
        public static string Md5Name(byte[] png)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
                return "Medal-" + string.Concat(md5.ComputeHash(png).Select(b => b.ToString("x2"))) + ".png";
        }

        /// <summary>The ribbon as PNG bytes, with the ribbon kept in it (RibbonData).</summary>
        public static byte[] Bytes(Ribbon r, RenderOptions render)
        {
            using (var bmp = RibbonRenderer.Render(r, render))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return RibbonData.AddTo(ms.ToArray(), r, render.Width, render.Height);
            }
        }

        /// <summary>Writes the PNG in the folder as Medal-&lt;md5&gt;.png (made if missing) and returns its path.</summary>
        public static string SaveNamed(byte[] png, string folder)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Md5Name(png));
            if (!File.Exists(path) || new FileInfo(path).Length != png.Length)
                File.WriteAllBytes(path, png);
            return path;
        }

        /// <summary>Writes each ribbon in the folder as Medal-&lt;md5&gt;.png. Returns the files written.</summary>
        public static List<string> Save(IEnumerable<Ribbon> ribbons, string folder, RenderOptions render)
        {
            return ribbons.Select(r => SaveNamed(Bytes(r, render), folder)).ToList();
        }

        /// <summary>One ribbon to a PNG file, with the ribbon itself kept in it (RibbonData) so Open brings it back exactly.</summary>
        public static void SaveOne(Ribbon r, string path, RenderOptions render)
        {
            File.WriteAllBytes(path, Bytes(r, render));
        }

        /// <summary>The space round and between the ribbons on a contact sheet, across and down (Scott: 3 px).</summary>
        public const int SheetPad = 3;
        /// <summary>A contact sheet's grid (Scott: 3 columns of 10 rows); more ribbons go on more sheets.</summary>
        public const int SheetColumns = 3, SheetRows = 10;

        /// <summary>
        /// Contact sheets (Scott): ribbons in order, SheetColumns by SheetRows, SheetPad px apart, all sheets the same size.
        /// One sheet is written as path; more as path with " 1", " 2", ... before the extension. Returns the files.
        /// </summary>
        public static List<string> SaveSheets(IList<Ribbon> ribbons, string path, RenderOptions render, Color background)
        {
            int cw = render.Width + SheetPad, ch = render.Height + SheetPad, perSheet = SheetColumns * SheetRows;
            int width = SheetPad + SheetColumns * cw, height = SheetPad + SheetRows * ch;
            var written = new List<string>();
            int sheets = (ribbons.Count + perSheet - 1) / perSheet;
            for (int k = 0; k < sheets; k++)
            {
                int first = k * perSheet, n = Math.Min(perSheet, ribbons.Count - first);
                using (var sheet = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(sheet))
                    {
                        g.Clear(background);
                        for (int i = 0; i < n; i++)
                            using (var bmp = RibbonRenderer.Render(ribbons[first + i], render))
                                g.DrawImageUnscaled(bmp, SheetPad + i % SheetColumns * cw, SheetPad + i / SheetColumns * ch);
                    }
                    string file = sheets == 1 ? path
                        : Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + " " + (k + 1) + Path.GetExtension(path));
                    sheet.Save(file, ImageFormat.Png);
                    written.Add(file);
                }
            }
            return written;
        }
    }
}
