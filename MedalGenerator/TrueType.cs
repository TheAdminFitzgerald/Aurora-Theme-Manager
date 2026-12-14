using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// Reads glyph outlines straight from a TrueType file (cmap format 4, glyf, simple and composite glyphs), so device
    /// lettering never depends on the system's font handling (Mono's GDI+ can't draw from a private font).
    /// </summary>
    internal sealed class TrueType
    {
        private readonly byte[] data;
        private readonly Dictionary<string, int> tables = new Dictionary<string, int>();
        private readonly bool longLoca;
        private readonly Dictionary<char, int> glyphIds = new Dictionary<char, int>();

        public int UnitsPerEm { get; }

        public TrueType(byte[] data)
        {
            this.data = data;
            int n = U16(4);
            for (int i = 0; i < n; i++)
            {
                int rec = 12 + 16 * i;
                tables[System.Text.Encoding.ASCII.GetString(data, rec, 4)] = (int)U32(rec + 8);
            }
            int head = tables["head"];
            UnitsPerEm = U16(head + 18);
            longLoca = S16(head + 50) != 0;
            ReadCmap();
        }

        public static TrueType FromResource(string name)
        {
            using (var s = typeof(TrueType).Assembly.GetManifestResourceStream(name))
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return new TrueType(ms.ToArray());
            }
        }

        /// <summary>A character's outline at an em size of `em`, y down, its baseline at y = 0.</summary>
        public GraphicsPath Outline(char c, float em)
        {
            var p = new GraphicsPath(FillMode.Winding);
            if (glyphIds.TryGetValue(c, out int id))
                AddGlyph(p, id, em / UnitsPerEm, 0, 0, 0);
            return p;
        }

        private void ReadCmap()
        {
            int cmap = tables["cmap"], n = U16(cmap + 2);
            for (int i = 0; i < n; i++)
            {
                int platform = U16(cmap + 4 + 8 * i), encoding = U16(cmap + 6 + 8 * i);
                int sub = cmap + (int)U32(cmap + 8 + 8 * i);
                if (U16(sub) != 4 || !(platform == 3 && encoding == 1 || platform == 0))
                    continue;
                int segs = U16(sub + 6) / 2;
                int ends = sub + 14, starts = ends + 2 * segs + 2, deltas = starts + 2 * segs, offsets = deltas + 2 * segs;
                for (int s = 0; s < segs; s++)
                {
                    int end = U16(ends + 2 * s), start = U16(starts + 2 * s), delta = S16(deltas + 2 * s), ro = U16(offsets + 2 * s);
                    for (int code = start; code <= end && code < 0xFFFF; code++)
                    {
                        if (code > 0x7E) break;   // device lettering needs only ASCII
                        int g;
                        if (ro == 0) g = (code + delta) & 0xFFFF;
                        else
                        {
                            int at = offsets + 2 * s + ro + 2 * (code - start);
                            g = U16(at);
                            if (g != 0) g = (g + delta) & 0xFFFF;
                        }
                        if (g != 0) glyphIds[(char)code] = g;
                    }
                }
                return;
            }
        }

        private int GlyphOffset(int id, out int length)
        {
            int loca = tables["loca"];
            int a = longLoca ? (int)U32(loca + 4 * id) : 2 * U16(loca + 2 * id);
            int b = longLoca ? (int)U32(loca + 4 * id + 4) : 2 * U16(loca + 2 * id + 2);
            length = b - a;
            return tables["glyf"] + a;
        }

        private void AddGlyph(GraphicsPath p, int id, float k, float dx, float dy, int depth)
        {
            int g = GlyphOffset(id, out int length);
            if (length <= 0 || depth > 8)
                return;
            int contours = S16(g);
            if (contours >= 0) AddSimple(p, g, contours, k, dx, dy);
            else AddComposite(p, g, k, dx, dy, depth);
        }

        private void AddSimple(GraphicsPath path, int g, int contours, float k, float dx, float dy)
        {
            var ends = new int[contours];
            for (int i = 0; i < contours; i++) ends[i] = U16(g + 10 + 2 * i);
            int points = contours == 0 ? 0 : ends[contours - 1] + 1;
            int at = g + 10 + 2 * contours;
            at += 2 + U16(at);   // skip the instructions

            var flags = new byte[points];
            for (int i = 0; i < points;)
            {
                byte f = data[at++];
                flags[i++] = f;
                if ((f & 8) != 0)
                    for (int r = data[at++]; r > 0; r--) flags[i++] = f;
            }
            var xs = new int[points];
            var ys = new int[points];
            int v = 0;
            for (int i = 0; i < points; i++)
            {
                byte f = flags[i];
                if ((f & 2) != 0) { int d = data[at++]; v += (f & 16) != 0 ? d : -d; }
                else if ((f & 16) == 0) { v += S16(at); at += 2; }
                xs[i] = v;
            }
            v = 0;
            for (int i = 0; i < points; i++)
            {
                byte f = flags[i];
                if ((f & 4) != 0) { int d = data[at++]; v += (f & 32) != 0 ? d : -d; }
                else if ((f & 32) == 0) { v += S16(at); at += 2; }
                ys[i] = v;
            }

            PointF P(int i) => new PointF(dx + xs[i] * k, dy - ys[i] * k);
            int first = 0;
            foreach (int last in ends)
            {
                int n = last - first + 1;
                if (n >= 2)
                {
                    // The contour from an on-curve point round to it again: q[0] = q[n] = that point.
                    int s = 0;
                    while (s < n && (flags[first + s] & 1) == 0) s++;
                    if (s < n)
                    {
                        var q = new PointF[n + 1];
                        var on = new bool[n + 1];
                        for (int j = 0; j <= n; j++)
                        {
                            int i = first + (s + j) % n;
                            q[j] = P(i);
                            on[j] = (flags[i] & 1) != 0;
                        }
                        path.StartFigure();
                        var cur = q[0];
                        for (int j = 1; j <= n; j++)
                        {
                            if (on[j]) { path.AddLine(cur, q[j]); cur = q[j]; continue; }
                            var ctrl = q[j];
                            PointF to;
                            if (on[j + 1]) { to = q[j + 1]; j++; }
                            else to = new PointF((ctrl.X + q[j + 1].X) / 2, (ctrl.Y + q[j + 1].Y) / 2);
                            // A quadratic curve as a cubic one.
                            var c1 = new PointF(cur.X + 2f / 3 * (ctrl.X - cur.X), cur.Y + 2f / 3 * (ctrl.Y - cur.Y));
                            var c2 = new PointF(to.X + 2f / 3 * (ctrl.X - to.X), to.Y + 2f / 3 * (ctrl.Y - to.Y));
                            path.AddBezier(cur, c1, c2, to);
                            cur = to;
                        }
                        path.CloseFigure();
                    }
                }
                first = last + 1;
            }
        }

        private void AddComposite(GraphicsPath p, int g, float k, float dx, float dy, int depth)
        {
            int at = g + 10;
            while (true)
            {
                int flags = U16(at), id = U16(at + 2);
                at += 4;
                int ox, oy;
                if ((flags & 1) != 0) { ox = S16(at); oy = S16(at + 2); at += 4; }
                else { ox = (sbyte)data[at]; oy = (sbyte)data[at + 1]; at += 2; }
                if ((flags & 8) != 0) at += 2;          // a scale: not used by these glyphs
                else if ((flags & 0x40) != 0) at += 4;
                else if ((flags & 0x80) != 0) at += 8;
                AddGlyph(p, id, k, dx + ox * k, dy - oy * k, depth + 1);
                if ((flags & 0x20) == 0) break;
            }
        }

        private int U16(int at) => (data[at] << 8) | data[at + 1];
        private int S16(int at) => (short)U16(at);
        private uint U32(int at) => (uint)((data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3]);
    }
}
