using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO.Compression;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// The ribbon itself, kept in the PNG files the generator saves, so Open brings it back exactly (stripes, diagonal stripes,
    /// frame and devices) instead of reading the picture. It goes in a standard PNG text chunk (tEXt, keyword "AMG")
    /// holding JSON; Aurora and picture viewers pass over it, and ATM's Add Image copies a PNG unchanged, so it keeps it.
    /// </summary>
    internal static class RibbonData
    {
        private const string Keyword = "AMG";
        private const int Version = 2;
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        // ---- The ribbon as JSON ------------------------------------------------------------------------------------

        /// <summary>
        /// Version 2: the seed ("code", the whole ribbon: stripes, colors, diagonal, frame and devices) and the frame's and
        /// devices' shapes as drawn ("metal"), each with its colors and a path in shares of the picture's width and height,
        /// so any AMG draws them as they were, whatever the file is named. Version 1 files (stripes written out) still read.
        /// </summary>
        public static string ToJson(Ribbon r, int width, int height)
        {
            int S = RibbonRenderer.Supersample;
            var metal = RibbonRenderer.MetalShapes(r, width, height).Select(s =>
            {
                var pts = s.Path.PathPoints;
                var types = s.Path.PathTypes;
                var c = s.Colors ?? (DeviceArt.Light(s.Metal), DeviceArt.Dark(s.Metal), DeviceArt.Edge(s.Metal));
                var shape = new Dictionary<string, object>
                {
                    ["k"] = s.Kind == ShapeKind.Line ? "line" : s.Kind == ShapeKind.Fill ? "fill" : s.Kind == ShapeKind.Rim ? "rim" : "face",
                    ["m"] = s.Metal.ToString(),
                    ["o"] = Math.Round(s.Outline, 3),
                    ["c"] = new[] { Hex(c.light), Hex(c.dark), Hex(c.edge) },
                    ["f"] = s.Path.FillMode == FillMode.Winding ? 1 : 0,
                    ["t"] = types.Select(t => (int)t).ToArray(),
                    // x and y in 1/100000 of the picture's width and height.
                    ["p"] = pts.SelectMany(p => new[] { (int)Math.Round(p.X / (width * S) * 100000), (int)Math.Round(p.Y / (height * S) * 100000) }).ToArray(),
                };
                s.Path.Dispose();
                return shape;
            }).ToArray();
            var o = new Dictionary<string, object>
            {
                ["v"] = Version,
                ["code"] = RibbonCode.Encode(r),
                ["group"] = r.Seed,   // the generator's number, which keeps copies made with other devices together
                ["metal"] = metal,
            };
            // A medal decorated over a picture AMG didn't make: that picture, so the devices can be changed again (ATM).
            if (r.Base != null)
                o["base"] = Convert.ToBase64String(r.Base);
            if (!string.IsNullOrEmpty(r.Source))
                o["source"] = r.Source;
            if (r.Frame.HasValue)
            {
                // The frame's width in shares of the picture, so the cloth fits it when drawn at another size.
                int t = RibbonRenderer.FrameFor(r, width, height);
                o["frame"] = new[] { Math.Round((double)t / width, 6), Math.Round((double)t / height, 6) };
            }
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o);
        }

        /// <summary>The kept shapes in a JSON "metal" list, in shares of the picture (as RibbonRenderer.MetalShapes scales them).</summary>
        private static List<DeviceShape> KeptShapes(object list)
        {
            var shapes = new List<DeviceShape>();
            foreach (Dictionary<string, object> s in (object[])list)
            {
                var c = ((object[])s["c"]).Select(x => ColorTranslator.FromHtml((string)x)).ToArray();
                var t = ((object[])s["t"]).Select(x => (byte)Convert.ToInt32(x, CultureInfo.InvariantCulture)).ToArray();
                var p = ((object[])s["p"]).Select(x => Convert.ToInt32(x, CultureInfo.InvariantCulture) / 100000f).ToArray();
                var pts = Enumerable.Range(0, p.Length / 2).Select(i => new PointF(p[2 * i], p[2 * i + 1])).ToArray();
                if (pts.Length != t.Length || pts.Length == 0)
                    continue;
                Enum.TryParse(s["m"] as string, out Metal metal);
                shapes.Add(new DeviceShape
                {
                    Path = new GraphicsPath(pts, t, Convert.ToInt32(s["f"], CultureInfo.InvariantCulture) == 1 ? FillMode.Winding : FillMode.Alternate),
                    Metal = metal,
                    Kind = KindOf(s["k"] as string),
                    Outline = Convert.ToSingle(s["o"], CultureInfo.InvariantCulture),
                    Colors = (c[0], c[1], c[2]),
                });
            }
            return shapes;
        }

        /// <summary>The ribbon described by the JSON; null if it can't be read.</summary>
        public static Ribbon FromJson(string json, StyleData data)
        {
            try
            {
                // DeserializeObject gives arrays as object[] (Deserialize<T> would give ArrayLists).
                if (!(new JavaScriptSerializer().DeserializeObject(json) is Dictionary<string, object> o))
                    return null;
                if (o.TryGetValue("code", out var code) && RibbonCode.Decode(code as string, data) is Ribbon coded)
                {
                    coded.Seed = o.TryGetValue("group", out var sd) || o.TryGetValue("seed", out sd) ? Convert.ToInt32(sd, CultureInfo.InvariantCulture) : 0;
                    if (o.TryGetValue("metal", out var metal) && metal is object[])
                    {
                        coded.Kept = KeptShapes(metal);
                        coded.KeptFor = coded.MetalSignature();
                        if (o.TryGetValue("frame", out var fr) && fr is object[] fw && fw.Length == 2)
                            coded.KeptFrame = (Convert.ToDouble(fw[0], CultureInfo.InvariantCulture), Convert.ToDouble(fw[1], CultureInfo.InvariantCulture));
                    }
                    if (o.TryGetValue("base", out var b) && b is string b64)
                    {
                        try { coded.Base = Convert.FromBase64String(b64); }
                        catch (FormatException) { }
                    }
                    if (o.TryGetValue("source", out var src))
                        coded.Source = src as string;
                    return coded;
                }
                double D(object v) => Convert.ToDouble(v, CultureInfo.InvariantCulture);
                var r = new Ribbon
                {
                    Seed = Convert.ToInt32(o["seed"], CultureInfo.InvariantCulture),
                    Copy = o.TryGetValue("copy", out var c) ? Convert.ToInt32(c, CultureInfo.InvariantCulture) : 0,
                    Direction = (o.TryGetValue("direction", out var dir) ? dir as string : null) == "horizontal" ? StripeDirection.Horizontal : StripeDirection.Vertical,
                };
                foreach (object[] s in (object[])o["stripes"])
                    r.Stripes.Add(new Stripe(D(s[0]), CableFor(s[1] as string, s.Length > 2 ? s[2] as string : null, data)));
                if (r.Stripes.Count == 0)
                    return null;
                if (o.TryGetValue("diagonal", out var dv) && dv is Dictionary<string, object> d)
                    r.Diagonals.Add(new Diagonal
                    {
                        Cable = CableFor(d["cable"] as string, d.TryGetValue("color", out var col) ? col as string : null, data),
                        Width = D(d["width"]), Gap = D(d["gap"]), Angle = D(d["angle"]), From = D(d["from"]), To = D(d["to"]),
                    });
                if (o.TryGetValue("frame", out var f) && Enum.TryParse(f as string, out Metal frame))
                    r.Frame = frame;
                if (o.TryGetValue("devices", out var dl) && dl is object[] devices)
                    foreach (object[] e in devices)
                        if (Enum.TryParse(e[0] as string, out DeviceKind kind) && Enum.TryParse(e[1] as string, out Metal metal))
                            r.Devices.Add(new Device(kind, metal, Convert.ToInt32(e[2], CultureInfo.InvariantCulture)));
                return r;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The palette's cable with that id, else the one with that screen color, else the nearest to it.</summary>
        private static Cable CableFor(string id, string hex, StyleData data)
        {
            var byId = data.Palette.FirstOrDefault(p => p.Id == id);
            if (byId != null)
                return byId;
            if (hex != null && hex.Length == 7 && int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            {
                var color = Color.FromArgb(255, Color.FromArgb(rgb));
                return data.Palette.FirstOrDefault(p => p.Color.ToArgb() == color.ToArgb())
                    ?? data.Palette.OrderBy(p => Colors.Visibility(p.Color, color)).First();
            }
            return data.Palette[0];
        }

        private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        // ---- PNG text chunks ---------------------------------------------------------------------------------------

        /// <summary>
        /// The PNG (a width by height picture of r) with a zTXt chunk (compressed text) holding the ribbon added before its
        /// end, replacing an AMG chunk it had.
        /// </summary>
        public static byte[] AddTo(byte[] png, Ribbon r, int width, int height)
        {
            var key = Encoding.ASCII.GetBytes(Keyword + "\0");
            var packed = Zlib(Encoding.UTF8.GetBytes(ToJson(r, width, height)));
            var body = key.Concat(new byte[] { 0 }).Concat(packed).ToArray();   // 0: deflate
            using (var output = new MemoryStream())
            {
                output.Write(Signature, 0, Signature.Length);
                foreach (var (type, chunk) in Chunks(png))
                {
                    if ((type == "tEXt" || type == "zTXt") && IsOurs(chunk))
                        continue;
                    if (type == "IEND")
                        WriteChunk(output, "zTXt", body);
                    WriteChunk(output, type, chunk);
                }
                return output.ToArray();
            }
        }

        private static byte[] Zlib(byte[] data)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);
                using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true))
                    z.Write(data, 0, data.Length);
                uint a = 1, b = 0;
                foreach (byte x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
                uint adler = (b << 16) | a;
                ms.WriteByte((byte)(adler >> 24)); ms.WriteByte((byte)(adler >> 16)); ms.WriteByte((byte)(adler >> 8)); ms.WriteByte((byte)adler);
                return ms.ToArray();
            }
        }

        private static byte[] Unzlib(byte[] data, int offset)
        {
            using (var input = new MemoryStream(data, offset + 2, data.Length - offset - 2))
            using (var z = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                z.CopyTo(output);
                return output.ToArray();
            }
        }

        /// <summary>The ribbon kept in a PNG file AMG saved; null if the file has none (or isn't a PNG).</summary>
        public static Ribbon ReadFrom(string path, StyleData data)
        {
            byte[] png;
            try { png = File.ReadAllBytes(path); }
            catch (Exception) { return null; }
            if (png.Length < 8 || !png.Take(8).SequenceEqual(Signature))
                return null;
            foreach (var (type, body) in Chunks(png))
            {
                if (type == "tEXt" && IsOurs(body))
                    return FromJson(Encoding.ASCII.GetString(body, Keyword.Length + 1, body.Length - Keyword.Length - 1), data);
                if (type == "zTXt" && IsOurs(body) && body.Length > Keyword.Length + 4)
                {
                    try { return FromJson(Encoding.UTF8.GetString(Unzlib(body, Keyword.Length + 2)), data); }
                    catch (Exception) { return null; }
                }
            }
            return null;
        }

        private static bool IsOurs(byte[] body) =>
            body.Length > Keyword.Length && body[Keyword.Length] == 0 && Encoding.ASCII.GetString(body, 0, Keyword.Length) == Keyword;

        private static IEnumerable<(string type, byte[] body)> Chunks(byte[] png)
        {
            int at = 8;
            while (at + 8 <= png.Length)
            {
                int length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
                if (length < 0 || at + 12 + length > png.Length)
                    yield break;
                string type = Encoding.ASCII.GetString(png, at + 4, 4);
                var body = new byte[length];
                Array.Copy(png, at + 8, body, 0, length);
                yield return (type, body);
                at += 12 + length;
                if (type == "IEND")
                    yield break;
            }
        }

        private static void WriteChunk(Stream s, string type, byte[] body)
        {
            var typeBytes = Encoding.ASCII.GetBytes(type);
            void Int(uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
            Int((uint)body.Length);
            s.Write(typeBytes, 0, 4);
            s.Write(body, 0, body.Length);
            Int(Crc(typeBytes.Concat(body)));
        }

        private static uint[] crcTable;

        private static uint Crc(IEnumerable<byte> bytes)
        {
            if (crcTable == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in bytes)
                crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        private static ShapeKind KindOf(string k) =>
            k == "line" ? ShapeKind.Line : k == "fill" ? ShapeKind.Fill : k == "rim" ? ShapeKind.Rim : ShapeKind.Face;
    }
}
