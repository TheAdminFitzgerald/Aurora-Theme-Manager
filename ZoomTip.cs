using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace AuroraThemeManager
{
    /// <summary>
    /// A tooltip that shows a picture at 200% above its text (Scott: medal previews in Active Medals and Available
    /// Medals). Owner-drawn in the control's colors; the picture is read from its file when the tip opens, at its own size
    /// doubled, pixel for pixel.
    /// </summary>
    internal sealed class ZoomTip : IDisposable
    {
        private const int Zoom = 2, Pad = 6;

        private readonly ToolTip tip = new ToolTip { OwnerDraw = true };
        private readonly Control owner;
        private Bitmap picture;
        private string picturePath, text;

        public ZoomTip(Control owner)
        {
            this.owner = owner;
            tip.Popup += OnPopup;
            tip.Draw += OnDraw;
        }

        /// <summary>Shows the tip for this picture (null: text only) and text; null text and picture hide it.</summary>
        public void Set(string path, string tipText)
        {
            if (path != picturePath)
            {
                picture?.Dispose();
                picture = null;
                picturePath = path;
                try
                {
                    if (path != null && File.Exists(path))
                        using (var stream = new MemoryStream(File.ReadAllBytes(path)))
                        using (Image image = Image.FromStream(stream))
                            picture = new Bitmap(image);
                }
                catch (Exception)
                {
                    picture = null;
                }
            }
            text = tipText ?? "";
            // A tooltip with no text never opens: a picture alone still needs one character.
            tip.SetToolTip(owner, text.Length > 0 ? text : picture != null ? " " : null);
        }

        public void Hide()
        {
            tip.Hide(owner);
            tip.SetToolTip(owner, null);
        }

        private Size TextSize()
        {
            return text.Trim().Length == 0 ? Size.Empty
                : TextRenderer.MeasureText(text, owner.Font, new Size(600, 0), TextFormatFlags.NoPrefix);
        }

        private void OnPopup(object sender, PopupEventArgs e)
        {
            Size t = TextSize();
            Size p = picture != null ? new Size(picture.Width * Zoom, picture.Height * Zoom) : Size.Empty;
            int gap = t.IsEmpty || p.IsEmpty ? 0 : Pad;
            e.ToolTipSize = new Size(Math.Max(t.Width, p.Width) + Pad * 2, t.Height + p.Height + gap + Pad * 2);
        }

        private void OnDraw(object sender, DrawToolTipEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = owner.BackColor, fore = owner.ForeColor;
            using (var fill = new SolidBrush(back))
                g.FillRectangle(fill, e.Bounds);
            using (var pen = new Pen(Color.FromArgb((back.R + fore.R) / 2, (back.G + fore.G) / 2, (back.B + fore.B) / 2)))
                g.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            int y = Pad;
            if (picture != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(picture, new Rectangle(Pad, y, picture.Width * Zoom, picture.Height * Zoom));
                y += picture.Height * Zoom + Pad;
            }
            Size t = TextSize();
            if (!t.IsEmpty)
                TextRenderer.DrawText(g, text, owner.Font, new Rectangle(Pad, y, e.Bounds.Width - Pad * 2, t.Height), fore,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
        }

        public void Dispose()
        {
            tip.Dispose();
            picture?.Dispose();
        }
    }
}
