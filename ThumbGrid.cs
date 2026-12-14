using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AuroraThemeManager
{
    /// <summary>
    /// Scrolling grid of same-size, caption-less thumbnails spread evenly across the width.
    /// Click, Ctrl+click and Shift+click select.
    /// </summary>
    public sealed class ThumbGrid : Control
    {
        /// <summary>Minimum gap between cells; leftover width is shared out evenly. Outlines are drawn in it.</summary>
        internal const int Gap = 3;

        // How far outlines reach outside a cell.
        private const int OutlineWidth = 2;

        private readonly VScrollBar bar = new VScrollBar { Dock = DockStyle.Right };
        private readonly ToolTip tip = new ToolTip();
        private ZoomTip zoomTip;

        /// <summary>
        /// Rows a fixed PackedRowGap apart, the leftover height at the bottom (Scott: Available Medals); the columns are
        /// spread evenly across the width either way. Otherwise the leftover height is shared out evenly between rows.
        /// </summary>
        internal bool Packed;

        /// <summary>The gap between rows (and above the first) when Packed (Scott: about 5 px).</summary>
        internal const int PackedRowGap = 5;

        /// <summary>The tooltip shows the picture at 200% above its text (Scott: Available Medals).</summary>
        internal bool ZoomPreview
        {
            get { return zoomTip != null; }
            set
            {
                if (value == ZoomPreview)
                    return;
                tip.SetToolTip(this, null);
                if (value)
                    zoomTip = new ZoomTip(this);
                else
                {
                    zoomTip.Dispose();
                    zoomTip = null;
                }
            }
        }

        private void ShowTip(int index)
        {
            if (zoomTip != null)
            {
                if (index >= 0)
                    zoomTip.Set(files[index], TipFor(files[index]));
                else
                    zoomTip.Hide();
            }
            else
            {
                if (index < 0)
                    tip.Hide(this);
                tip.SetToolTip(this, index >= 0 ? TipFor(files[index]) : null);
            }
        }

        private List<string> files = new List<string>();
        private Bitmap[] thumbs = new Bitmap[0];
        private readonly HashSet<int> selected = new HashSet<int>();
        private int anchor = -1;

        // Keyboard position: where arrows move from and the far end of a Shift range.
        private int current = -1;
        private int hot = -1;
        private Size cell = new Size(96, 96);

        internal Color SelectedColor = Color.FromArgb(90, 150, 230);
        internal Color HotColor = Color.FromArgb(90, 96, 110);
        internal Color MarkedColor = Color.FromArgb(230, 180, 40);

        /// <summary>Pictures with their own outline (the player default).</summary>
        internal Func<string, bool> IsMarked = f => false;

        internal Func<string, string> TipFor = f => System.IO.Path.GetFileName(f);

        internal event Action SelectionChanged;

        /// <summary>A picture was double-clicked.</summary>
        internal event Action<string> FileDoubleClicked;

        /// <summary>A picture was right-clicked (it is selected first if it wasn't), at this point in the grid.</summary>
        internal event Action<string, Point> FileMenu;

        /// <summary>Data format of a picture dragged out of the grid (its full path).</summary>
        internal const string DragFormat = "AuroraThemeManager.ThumbFile";

        /// <summary>Pictures can be dragged out (as <see cref="DragFormat"/>).</summary>
        internal bool AllowFileDrag;

        private Point dragFrom;
        private int dragIndex = -1;

        public ThumbGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            bar.ValueChanged += (s, e) => Invalidate();
            Controls.Add(bar);
        }

        #region Contents

        /// <summary>Thumbnail size, excluding the gap.</summary>
        internal Size CellSize
        {
            get { return cell; }
            set
            {
                cell = new Size(Math.Max(16, value.Width), Math.Max(16, value.Height));
                UpdateScrollBar();
                Invalidate();
            }
        }

        internal IReadOnlyList<string> Files { get { return files; } }

        /// <summary>
        /// Puts headings over runs of the pictures (Scott: Favorite Medals, Other Medals): each (heading, how many), in the
        /// pictures' order; a null heading has none. Each heading takes a row of its own. Null for none at all.
        /// </summary>
        internal void SetSections(List<KeyValuePair<string, int>> list)
        {
            sections = list;
            layoutColumns = -1;
            UpdateScrollBar();
            Invalidate();
        }

        internal void SetFiles(List<string> list)
        {
            sections = null;
            layoutColumns = -1;
            foreach (Bitmap old in thumbs)
                old?.Dispose();
            files = list ?? new List<string>();
            thumbs = new Bitmap[files.Count];
            selected.Clear();
            anchor = hot = current = -1;
            bar.Value = 0;
            UpdateScrollBar();
            Invalidate();
            SelectionChanged?.Invoke();
        }

        /// <summary>The grid takes ownership of the bitmap.</summary>
        internal void SetThumb(int index, Bitmap thumb)
        {
            if (index < 0 || index >= thumbs.Length)
            {
                thumb?.Dispose();
                return;
            }
            thumbs[index]?.Dispose();
            thumbs[index] = thumb;
            if (IsVisible(index))
                Invalidate(CellBounds(index));
        }

        internal List<string> SelectedFiles
        {
            get { return selected.OrderBy(i => i).Select(i => files[i]).ToList(); }
        }

        /// <summary>Selects by file name and scrolls the last into view.</summary>
        internal void Select(IEnumerable<string> names)
        {
            var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            selected.Clear();
            for (int i = 0; i < files.Count; i++)
                if (wanted.Contains(System.IO.Path.GetFileName(files[i])))
                    selected.Add(i);
            if (selected.Count > 0)
            {
                anchor = current = selected.Max();
                EnsureVisible(anchor);
            }
            Invalidate();
            SelectionChanged?.Invoke();
        }

        /// <summary>Scrolls a picture into view by file name, without selecting it.</summary>
        internal void ShowFile(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;
            int index = files.FindIndex(f => string.Equals(System.IO.Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
                EnsureVisible(index);
            Invalidate();
        }

        #endregion

        #region Layout

        private int Usable { get { return Math.Max(0, ClientSize.Width - bar.Width); } }

        /// <summary>Widest cell that still fits this many columns at the minimum gap.</summary>
        internal int MaxCellWidthFor(int columns)
        {
            int usable = Usable > 0 ? Usable : ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            return Math.Max(16, (usable - (columns + 1) * Gap) / Math.Max(1, columns));
        }
        private int Columns { get { return Math.Max(1, (Usable - Gap) / (cell.Width + Gap)); } }

        /// <summary>Gap between columns and at the sides.</summary>
        private float Spacing
        {
            get
            {
                // Scott: the columns spread evenly across the width, Available Medals' too.
                int columns = Columns;
                return Math.Max(Gap, (Usable - columns * cell.Width) / (float)(columns + 1));
            }
        }

        private float Pitch { get { return cell.Width + Spacing; } }
        private float RowPitch { get { return cell.Height + RowSpacing; } }
        private int Rows { get { EnsureLayout(); return rowStart.Length; } }

        // Rows: each a heading (rowStart -1) or pictures rowStart[r] up to rowEnd[r] (exclusive).
        private List<KeyValuePair<string, int>> sections;
        private int[] rowStart = new int[0], rowEnd = new int[0], rowOfIndex = new int[0];
        private string[] rowHeading = new string[0];
        private int layoutColumns = -1, layoutCount = -1;

        private void EnsureLayout()
        {
            int columns = Columns;
            if (columns == layoutColumns && files.Count == layoutCount)
                return;
            layoutColumns = columns;
            layoutCount = files.Count;
            var starts = new List<int>();
            var ends = new List<int>();
            var headings = new List<string>();
            var rowOf = new int[files.Count];
            var runs = sections ?? new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(null, files.Count) };
            int at = 0;
            foreach (var run in runs)
            {
                int end = Math.Min(files.Count, at + Math.Max(0, run.Value));
                if (run.Key != null)
                {
                    starts.Add(-1);
                    ends.Add(-1);
                    headings.Add(run.Key);
                }
                for (int i = at; i < end; i += columns)
                {
                    for (int k = i; k < Math.Min(end, i + columns); k++)
                        rowOf[k] = starts.Count;
                    starts.Add(i);
                    ends.Add(Math.Min(end, i + columns));
                    headings.Add(null);
                }
                at = end;
            }
            // Any pictures the sections leave out, in plain rows at the end.
            for (int i = at; i < files.Count; i += columns)
            {
                for (int k = i; k < Math.Min(files.Count, i + columns); k++)
                    rowOf[k] = starts.Count;
                starts.Add(i);
                ends.Add(Math.Min(files.Count, i + columns));
                headings.Add(null);
            }
            rowStart = starts.ToArray();
            rowEnd = ends.ToArray();
            rowHeading = headings.ToArray();
            rowOfIndex = rowOf;
        }

        private int RowOf(int index)
        {
            EnsureLayout();
            return index >= 0 && index < rowOfIndex.Length ? rowOfIndex[index] : 0;
        }

        /// <summary>The rows that fit whole at the minimum (or Packed) gap: only these are drawn, so none shows cut off.</summary>
        private int VisibleRows
        {
            get
            {
                int gap = Packed ? PackedRowGap : Gap;
                return Math.Max(1, (ClientSize.Height - gap) / (cell.Height + gap));
            }
        }

        /// <summary>Gap between rows and at the top and bottom: the height the whole rows leave, shared out evenly.</summary>
        private float RowSpacing
        {
            get
            {
                if (Packed)
                    return PackedRowGap;
                int rows = VisibleRows;
                return Math.Max(Gap, (ClientSize.Height - rows * cell.Height) / (float)(rows + 1));
            }
        }

        private Rectangle CellBounds(int index)
        {
            int row = RowOf(index) - bar.Value;
            int column = index - rowStart[RowOf(index)];
            float spacing = Spacing;
            return new Rectangle((int)Math.Round(spacing + column * Pitch), (int)Math.Round(RowSpacing + row * RowPitch), cell.Width, cell.Height);
        }

        private bool IsVisible(int index)
        {
            int row = RowOf(index);
            return row >= bar.Value && row < bar.Value + VisibleRows;
        }

        private int IndexAt(Point point)
        {
            if (point.X >= Usable)
                return -1;
            float spacing = Spacing;
            int column = (int)Math.Floor((point.X - spacing) / Pitch);
            int row = (int)Math.Floor((point.Y - RowSpacing) / RowPitch);
            if (column < 0 || column >= Columns || row < 0 || row >= VisibleRows)
                return -1;
            EnsureLayout();
            int r = row + bar.Value;
            if (r >= rowStart.Length || rowStart[r] < 0)
                return -1;
            int index = rowStart[r] + column;
            return index < rowEnd[r] && CellBounds(index).Contains(point) ? index : -1;
        }

        private void UpdateScrollBar()
        {
            int hidden = Math.Max(0, Rows - VisibleRows);
            bar.Minimum = 0;
            bar.LargeChange = VisibleRows;
            bar.SmallChange = 1;
            bar.Maximum = hidden + VisibleRows - 1;
            bar.Enabled = hidden > 0;
            if (bar.Value > hidden)
                bar.Value = hidden;
        }

        private void EnsureVisible(int index)
        {
            int row = RowOf(index);
            int top = bar.Value;
            // A section's first row brings its heading with it.
            if (row > 0 && rowStart[row - 1] < 0)
                row--;
            if (row < top)
                top = row;
            else if (row >= top + VisibleRows)
                top = row - VisibleRows + 1;
            bar.Value = Math.Max(0, Math.Min(top, Math.Max(0, Rows - VisibleRows)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollBar();
        }

        #endregion

        #region Drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (files.Count == 0)
                return;

            EnsureLayout();
            int lastRow = Math.Min(rowStart.Length, bar.Value + VisibleRows) - 1;   // whole rows only
            for (int row = bar.Value; row <= lastRow; row++)
                if (rowStart[row] < 0)
                    DrawHeading(e.Graphics, rowHeading[row], row - bar.Value);
            int first = files.Count, last = -1;
            for (int row = bar.Value; row <= lastRow; row++)
                if (rowStart[row] >= 0)
                {
                    first = Math.Min(first, rowStart[row]);
                    last = Math.Max(last, rowEnd[row] - 1);
                }
            for (int i = first; i <= last; i++)
            {
                Rectangle r = CellBounds(i);
                // Outlines sit outside the cell, so test the inflated rect or a gap-only repaint wipes them.
                Rectangle withOutline = r;
                withOutline.Inflate(OutlineWidth, OutlineWidth);
                if (!withOutline.IntersectsWith(e.ClipRectangle))
                    continue;

                Bitmap thumb = thumbs[i];
                if (thumb != null)
                    e.Graphics.DrawImage(thumb, r.X + (r.Width - thumb.Width) / 2, r.Y + (r.Height - thumb.Height) / 2, thumb.Width, thumb.Height);

                Color? outline = selected.Contains(i) ? SelectedColor
                    : IsMarked(files[i]) ? MarkedColor
                    : i == hot ? HotColor
                    : (Color?)null;
                if (outline != null)
                {
                    // In the gap, so the picture isn't covered.
                    using (var pen = new Pen(outline.Value, 2f))
                        e.Graphics.DrawRectangle(pen, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
                }
                if (IsMarked(files[i]) && selected.Contains(i))
                {
                    using (var pen = new Pen(MarkedColor, 1f))
                        e.Graphics.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                }
            }
        }

        /// <summary>A heading row (Scott: Favorite Medals, Other Medals): its text in bold, a line to the right of it.</summary>
        private void DrawHeading(Graphics g, string text, int visibleRow)
        {
            float top = RowSpacing + visibleRow * RowPitch;
            var band = new RectangleF(Spacing, top, Math.Max(0, Usable - 2 * Spacing), cell.Height);
            using (var font = new Font(Font, FontStyle.Bold))
            using (var brush = new SolidBrush(ForeColor))
            using (var pen = new Pen(Color.FromArgb(110, ForeColor), 1f))
            {
                SizeF size = g.MeasureString(text, font);
                float y = band.Y + (band.Height - size.Height) / 2f;
                g.DrawString(text, font, brush, band.X, y);
                float lineY = (float)Math.Round(band.Y + band.Height / 2f) + 0.5f;
                float x = band.X + size.Width + 6;
                if (x < band.Right)
                    g.DrawLine(pen, x, lineY, band.Right, lineY);
            }
        }

        #endregion

        #region Mouse

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (AllowFileDrag && dragIndex >= 0 && e.Button == MouseButtons.Left)
            {
                Size slop = SystemInformation.DragSize;
                if (Math.Abs(e.X - dragFrom.X) > slop.Width / 2 || Math.Abs(e.Y - dragFrom.Y) > slop.Height / 2)
                {
                    string file = files[dragIndex];
                    dragIndex = -1;
                    ShowTip(-1);
                    var data = new DataObject();
                    data.SetData(DragFormat, file);
                    DoDragDrop(data, DragDropEffects.Copy);
                    return;
                }
            }
            int index = IndexAt(e.Location);
            if (index == hot)
                return;
            int old = hot;
            hot = index;
            if (old >= 0 && old < files.Count) Invalidate(Inflate(CellBounds(old)));
            if (hot >= 0) Invalidate(Inflate(CellBounds(hot)));
            ShowTip(hot);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hot >= 0 && hot < files.Count)
                Invalidate(Inflate(CellBounds(hot)));
            hot = -1;
            ShowTip(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            // Scott: the tooltip mustn't hide the right-click menu. A press hides it until the mouse moves to another picture.
            ShowTip(-1);
            if (e.Button != MouseButtons.Left)
                return;

            int index = IndexAt(e.Location);
            dragFrom = e.Location;
            dragIndex = index;
            Keys modifiers = ModifierKeys;
            if (index < 0)
            {
                if ((modifiers & (Keys.Control | Keys.Shift)) == 0)
                    selected.Clear();
            }
            else if ((modifiers & Keys.Shift) != 0 && anchor >= 0)
            {
                if ((modifiers & Keys.Control) == 0)
                    selected.Clear();
                for (int i = Math.Min(anchor, index); i <= Math.Max(anchor, index); i++)
                    selected.Add(i);
                current = index;
            }
            else if ((modifiers & Keys.Control) != 0)
            {
                if (!selected.Remove(index))
                    selected.Add(index);
                anchor = current = index;
            }
            else
            {
                selected.Clear();
                selected.Add(index);
                anchor = current = index;
            }
            Invalidate();
            SelectionChanged?.Invoke();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragIndex = -1;
            if (e.Button != MouseButtons.Right || FileMenu == null)
                return;
            int index = IndexAt(e.Location);
            if (index < 0)
                return;
            if (!selected.Contains(index))
            {
                selected.Clear();
                selected.Add(index);
                anchor = current = index;
                Invalidate();
                SelectionChanged?.Invoke();
            }
            FileMenu(files[index], e.Location);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left)
                return;
            int index = IndexAt(e.Location);
            if (index >= 0)
                FileDoubleClicked?.Invoke(files[index]);
        }

        #endregion

        #region Keyboard

        // Keep navigation keys in the grid instead of moving focus.
        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                case Keys.Home:
                case Keys.End:
                case Keys.PageUp:
                case Keys.PageDown:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        /// <summary>Ctrl+A, arrows, Page Up/Down, Home/End; Shift extends from the anchor.</summary>
        /// <summary>
        /// The picture `rows` rows up or down in the same column (Scott: up and down stay in the column). Headings and
        /// rows too short to have that column are passed over; with no such row that way, the nearest one back toward
        /// `from`, else `from` itself.
        /// </summary>
        private int RowStep(int from, int rows)
        {
            EnsureLayout();
            int row = RowOf(from), column = from - rowStart[row], step = Math.Sign(rows);
            Func<int, bool> has = r => rowStart[r] >= 0 && rowStart[r] + column < rowEnd[r];
            int target = Math.Max(0, Math.Min(rowStart.Length - 1, row + rows));
            for (int r = target; r >= 0 && r < rowStart.Length; r += step)
                if (r != row && has(r))
                    return rowStart[r] + column;
            for (int r = target - step; step > 0 ? r > row : r < row; r -= step)
                if (has(r))
                    return rowStart[r] + column;
            return from;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || files.Count == 0)
                return;

            if (e.Control && e.KeyCode == Keys.A)
            {
                selected.Clear();
                for (int i = 0; i < files.Count; i++)
                    selected.Add(i);
                if (anchor < 0) anchor = 0;
                if (current < 0) current = files.Count - 1;
                e.Handled = true;
                e.SuppressKeyPress = true;
                Invalidate();
                SelectionChanged?.Invoke();
                return;
            }

            int from = current >= 0 ? current : anchor;
            int to;
            switch (e.KeyCode)
            {
                case Keys.Left: to = from < 0 ? 0 : from - 1; break;
                case Keys.Right: to = from < 0 ? 0 : from + 1; break;
                case Keys.Up: to = from < 0 ? 0 : RowStep(from, -1); break;
                case Keys.Down: to = from < 0 ? 0 : RowStep(from, 1); break;
                case Keys.PageUp: to = from < 0 ? 0 : RowStep(from, -Math.Max(1, VisibleRows)); break;
                case Keys.PageDown: to = from < 0 ? 0 : RowStep(from, Math.Max(1, VisibleRows)); break;
                case Keys.Home: to = 0; break;
                case Keys.End: to = files.Count - 1; break;
                default: return;
            }
            to = Math.Max(0, Math.Min(files.Count - 1, to));
            e.Handled = true;

            if (e.Shift && anchor >= 0)
            {
                selected.Clear();
                for (int i = Math.Min(anchor, to); i <= Math.Max(anchor, to); i++)
                    selected.Add(i);
            }
            else
            {
                selected.Clear();
                selected.Add(to);
                anchor = to;
            }
            current = to;
            EnsureVisible(to);
            Invalidate();
            SelectionChanged?.Invoke();
        }

        #endregion

        #region Mouse wheel

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int rows = Math.Max(1, SystemInformation.MouseWheelScrollLines / 2);
            int target = bar.Value - Math.Sign(e.Delta) * rows;
            bar.Value = Math.Max(0, Math.Min(target, Math.Max(0, Rows - VisibleRows)));
        }

        private Rectangle Inflate(Rectangle r)
        {
            int grow = (int)Math.Ceiling(Spacing);
            r.Inflate(grow, grow);
            return r;
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Bitmap thumb in thumbs)
                    thumb?.Dispose();
                tip.Dispose();
                zoomTip?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
