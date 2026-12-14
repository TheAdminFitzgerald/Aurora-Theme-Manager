using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AuroraMedalGenerator
{
    /// <summary>One ribbon in the grid: the ribbon, its picture (drawn when first shown), and whether it is kept.</summary>
    internal sealed class Tile : IDisposable
    {
        private Ribbon ribbon;
        public Ribbon Ribbon { get => ribbon; set { ribbon = value; Forget(); } }
        public Bitmap Image { get; set; }
        public bool Locked { get; set; }
        /// <summary>
        /// What it was before each change made to it (remix, re-roll, devices, frame), newest last, all the way back to when
        /// it was generated, opened or pasted (Scott): Undo steps back through them. Generate starts it afresh.
        /// </summary>
        public List<(Ribbon Ribbon, bool Locked, string What)> History { get; } = new List<(Ribbon, bool, string)>();
        /// <summary>Drops the picture, to be drawn again (the size or style changed).</summary>
        public void Forget() { Image?.Dispose(); Image = null; }
        public void Dispose() => Forget();
    }

    /// <summary>
    /// A grid of ribbons at their real size (100%), scrolled a whole row at a time and showing only whole rows, as ATM's
    /// thumbnail grids do: the space the whole rows and columns leave is shared out evenly as gaps. Pictures are drawn
    /// only as tiles come into view, so the grid holds any number of ribbons. Click toggles a ribbon's lock; right-click
    /// opens its menu; hovering shows it at 200%.
    /// </summary>
    internal sealed class TileGrid : Control
    {
        private const int Gap = 12, Pad = 4;
        /// <summary>The hovered ribbon is shown this many times larger, just below it.</summary>
        private const int HoverZoom = 2;
        // The theme's colors: the window background, a locked ribbon in the highlight color, the hovered one in the border color.
        private static Color Back => Theme.Background;
        private static Color LockColor => Theme.Highlight;
        private static Color HoverColor => Theme.Border;

        private readonly VScrollBar bar = new VScrollBar { Dock = DockStyle.Right };
        private int hover = -1;
        /// <summary>Where Shift-click and Ctrl+arrows start from: the last ribbon clicked or reached by the keys.</summary>
        private int anchor = -1;
        // A left press: where, on which ribbon, and whether it has become a drag (a band selecting what it touches).
        private Point down;
        private int downIndex = -1;
        private bool pressed, dragging;
        private Rectangle band;

        public List<Tile> Tiles { get; } = new List<Tile>();
        public Size TileSize { get; set; } = new Size(110, 30);
        /// <summary>Draws a ribbon's picture at TileSize.</summary>
        public Func<Ribbon, Bitmap> Render { get; set; }

        /// <summary>A tile was right-clicked, for its menu (left clicks select, here in the grid).</summary>
        public event EventHandler<TileEventArgs> TileClick;
        /// <summary>A tile was double-clicked (its two clicks toggle its selection and back).</summary>
        public event EventHandler<TileEventArgs> TileDoubleClick;

        public TileGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Back;
            bar.ValueChanged += (s, e) => HoverAtCursor();
            Controls.Add(bar);
        }

        private int Usable => Math.Max(1, ClientSize.Width - bar.Width);   // the bar is always there (disabled when all fits)
        private int Columns => Math.Max(1, (Usable - Gap) / (TileSize.Width + Gap));
        private int Rows => (Tiles.Count + Columns - 1) / Columns;
        /// <summary>The rows that fit whole at the minimum gap: only these are drawn, so none shows cut off.</summary>
        private int VisibleRows => Math.Max(1, (ClientSize.Height - Gap) / (TileSize.Height + Gap));
        private float Spacing => Math.Max(Gap, (Usable - Columns * TileSize.Width) / (float)(Columns + 1));
        private float RowSpacing => Math.Max(Gap, (ClientSize.Height - VisibleRows * TileSize.Height) / (float)(VisibleRows + 1));

        /// <summary>Call after the tiles or their size change.</summary>
        public void Relayout()
        {
            int hidden = Math.Max(0, Rows - VisibleRows);
            bar.Minimum = 0;
            bar.SmallChange = 1;
            bar.LargeChange = VisibleRows;
            bar.Maximum = hidden + VisibleRows - 1;
            bar.Enabled = hidden > 0;
            if (bar.Value > hidden) bar.Value = hidden;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        private Rectangle TileBounds(int i)
        {
            int row = i / Columns - bar.Value, col = i % Columns;
            return new Rectangle((int)Math.Round(Spacing + col * (TileSize.Width + Spacing)),
                (int)Math.Round(RowSpacing + row * (TileSize.Height + RowSpacing)), TileSize.Width, TileSize.Height);
        }

        private bool InView(int i)
        {
            int row = i / Columns;
            return row >= bar.Value && row < bar.Value + VisibleRows;
        }

        public int TileAt(Point p)
        {
            if (p.X >= Usable) return -1;
            int col = (int)Math.Floor((p.X - Spacing / 2) / (TileSize.Width + Spacing));
            int row = (int)Math.Floor((p.Y - RowSpacing / 2) / (TileSize.Height + RowSpacing));
            if (col < 0 || col >= Columns || row < 0 || row >= VisibleRows) return -1;
            int i = (row + bar.Value) * Columns + col;
            if (i >= Tiles.Count) return -1;
            var r = TileBounds(i);
            r.Inflate(Pad, Pad);
            return r.Contains(p) ? i : -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Back);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            int first = bar.Value * Columns, last = Math.Min(Tiles.Count, (bar.Value + VisibleRows) * Columns) - 1;   // whole rows only
            for (int i = first; i <= last; i++)
            {
                var r = TileBounds(i);
                var t = Tiles[i];
                if (t.Image == null && Render != null)
                    t.Image = Render(t.Ribbon);
                if (t.Image != null)
                    g.DrawImage(t.Image, r);
                if (t.Locked || i == hover)
                {
                    var o = Rectangle.Inflate(r, Pad - 1, Pad - 1);
                    using (var pen = new Pen(t.Locked ? LockColor : HoverColor, t.Locked ? 3 : 1))
                        g.DrawRectangle(pen, o);
                }
                if (i == anchor && Focused)
                {
                    var o = Rectangle.Inflate(r, Pad + 1, Pad + 1);
                    using (var pen = new Pen(HoverColor) { DashStyle = DashStyle.Dot })
                        g.DrawRectangle(pen, o);
                }
            }
            if (dragging)
            {
                using (var fill = new SolidBrush(Color.FromArgb(40, LockColor)))
                    g.FillRectangle(fill, band);
                using (var pen = new Pen(LockColor))
                    g.DrawRectangle(pen, band);
            }
            else
                DrawZoom(g);
        }

        /// <summary>
        /// The hovered ribbon at 200%, pixel for pixel, in a box below it (above it near the bottom), with "Selected" under
        /// the picture when it is locked (Scott: no other text).
        /// </summary>
        private void DrawZoom(Graphics g)
        {
            if (hover < 0 || hover >= Tiles.Count || !InView(hover) || Tiles[hover].Image == null)
                return;
            var t = Tiles[hover];
            string text = t.Locked ? "Selected" : "";
            Size pic = new Size(t.Image.Width * HoverZoom, t.Image.Height * HoverZoom);
            Size words = text.Length > 0 ? TextRenderer.MeasureText(g, text, Font) : Size.Empty;
            const int m = 6;
            int bw = Math.Max(pic.Width, words.Width) + 2 * m;
            int bh = pic.Height + 2 * m + (text.Length > 0 ? words.Height + m / 2 : 0);
            var tile = TileBounds(hover);
            int x = Math.Max(2, Math.Min(tile.X + (tile.Width - bw) / 2, Usable - bw - 2));
            int y = tile.Bottom + Pad + 2;
            if (y + bh > ClientSize.Height - 2)
                y = Math.Max(2, tile.Top - Pad - 2 - bh);
            var box = new Rectangle(x, y, bw, bh);
            using (var back = new SolidBrush(Back))
                g.FillRectangle(back, box);
            using (var pen = new Pen(HoverColor))
                g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
            g.DrawImage(t.Image, new Rectangle(x + (bw - pic.Width) / 2, y + m, pic.Width, pic.Height));
            if (text.Length > 0)
                TextRenderer.DrawText(g, text, Font, new Point(x + m, y + m + pic.Height + m / 2), ForeColor, TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int rows = Math.Max(1, SystemInformation.MouseWheelScrollLines / 2);
            bar.Value = Math.Max(0, Math.Min(bar.Value - Math.Sign(e.Delta) * rows, Math.Max(0, Rows - VisibleRows)));
        }

        // After scrolling, the ribbon under the cursor has changed: redraw.
        private void HoverAtCursor()
        {
            var p = PointToClient(Cursor.Position);
            hover = ClientRectangle.Contains(p) ? TileAt(p) : -1;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressed && (e.Button & MouseButtons.Left) != 0)
            {
                if (!dragging && (Math.Abs(e.X - down.X) > 4 || Math.Abs(e.Y - down.Y) > 4))
                    dragging = true;
                if (dragging)
                {
                    band = Rectangle.FromLTRB(Math.Min(down.X, e.X), Math.Min(down.Y, e.Y), Math.Max(down.X, e.X), Math.Max(down.Y, e.Y));
                    Invalidate();
                    return;
                }
            }
            int i = TileAt(e.Location);
            if (i == hover) return;
            hover = i;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1;
            Invalidate();
        }

        /// <summary>Selecting changed (a click, Shift-click, a drag or the keys).</summary>
        public event EventHandler SelectionChanged;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int i = TileAt(e.Location);
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                dragging = false;
                down = e.Location;
                downIndex = i;
                return;
            }
            if (i >= 0)
                TileClick?.Invoke(this, new TileEventArgs(i, e.Button, e.Location));
        }

        /// <summary>
        /// Left button up (Scott): a click toggles the ribbon; Shift-click selects every ribbon from the last one clicked to
        /// this one; a drag selects every ribbon the band touches. Selecting only adds: nothing is dropped but by a click
        /// on it (or Deselect All).
        /// </summary>
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !pressed)
                return;
            pressed = false;
            if (dragging)
            {
                dragging = false;
                int first = bar.Value * Columns, last = Math.Min(Tiles.Count, (bar.Value + VisibleRows) * Columns) - 1;
                for (int i = first; i <= last; i++)
                    if (TileBounds(i).IntersectsWith(band))
                    {
                        Tiles[i].Locked = true;
                        anchor = i;
                    }
                Invalidate();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                return;
            }
            int at = TileAt(e.Location);
            if (at < 0 || at != downIndex)
                return;
            if ((ModifierKeys & Keys.Shift) != 0 && anchor >= 0 && anchor < Tiles.Count)
                for (int i = Math.Min(anchor, at); i <= Math.Max(anchor, at); i++)
                    Tiles[i].Locked = true;
            else
                Tiles[at].Locked = !Tiles[at].Locked;
            anchor = at;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
            }
            return base.IsInputKey(keyData);
        }

        /// <summary>
        /// The arrows move the dotted outline from ribbon to ribbon; with Ctrl (or Shift) held they select each ribbon
        /// reached (Scott); Space toggles the outlined one.
        /// </summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Tiles.Count == 0)
                return;
            int step = 0;
            switch (e.KeyCode)
            {
                case Keys.Left: step = -1; break;
                case Keys.Right: step = 1; break;
                case Keys.Up: step = -Columns; break;
                case Keys.Down: step = Columns; break;
                case Keys.Space:
                    if (anchor >= 0 && anchor < Tiles.Count)
                    {
                        Tiles[anchor].Locked = !Tiles[anchor].Locked;
                        Invalidate();
                        SelectionChanged?.Invoke(this, EventArgs.Empty);
                    }
                    e.Handled = true;
                    return;
                default: return;
            }
            e.Handled = true;
            bool select = e.Control || e.Shift;
            int from = anchor >= 0 && anchor < Tiles.Count ? anchor : 0;
            int to = anchor < 0 ? 0 : Math.Max(0, Math.Min(Tiles.Count - 1, from + step));
            if (select)
            {
                Tiles[from].Locked = true;
                Tiles[to].Locked = true;
            }
            anchor = to;
            ScrollTo(to);
            Invalidate();
            if (select)
                SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Scrolls so the ribbon is in view.</summary>
        private void ScrollTo(int i)
        {
            int row = i / Columns;
            if (row < bar.Value)
                bar.Value = row;
            else if (row >= bar.Value + VisibleRows)
                bar.Value = Math.Min(Math.Max(0, Rows - VisibleRows), row - VisibleRows + 1);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i = TileAt(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left)
                TileDoubleClick?.Invoke(this, new TileEventArgs(i, e.Button, e.Location));
        }

        /// <summary>Redraws the hovered ribbon's zoom box (call after the ribbon changes).</summary>
        public void ShowTip()
        {
            if (hover >= Tiles.Count) hover = -1;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                foreach (var t in Tiles) t.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class TileEventArgs : EventArgs
    {
        public TileEventArgs(int index, MouseButtons button, Point location) { Index = index; Button = button; Location = location; }
        public int Index { get; }
        public MouseButtons Button { get; }
        public Point Location { get; }
    }
}
