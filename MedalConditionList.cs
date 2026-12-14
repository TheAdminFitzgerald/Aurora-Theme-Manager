using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AuroraThemeManager
{
    /// <summary>
    /// Medal conditions under group headings, each with its medal's ribbon, name and condition.
    /// Click, Ctrl+Click and Shift+Click select; Ctrl+A selects all; Esc clears.  Ribbons dragged from a
    /// <see cref="ThumbGrid"/> can be dropped on a row.
    /// </summary>
    public sealed class MedalConditionList : Control
    {
        internal static readonly Size RibbonSize = new Size(105, 30);
        private const int Pad = 4;

        private readonly VScrollBar bar = new VScrollBar { Dock = DockStyle.Right, TabStop = false };
        private readonly ZoomTip tip;

        // Headings (Condition null) and rows, in the order shown.
        private sealed class Line
        {
            public string Group;
            /// <summary>The sub-heading it is under (or is, when Condition is null), or null.</summary>
            public string Subgroup;
            public MedalCondition Condition;
        }

        private readonly List<Line> lines = new List<Line>();
        private List<MedalCondition> items = new List<MedalCondition>();
        private Func<int, MedalAward> awardOf = id => null;

        private readonly HashSet<int> selected = new HashSet<int>();
        private int anchorId = -1, currentId = -1;
        private int hot = -1, dropTarget = -1;
        private int rowHeight = 36, headingHeight = 22;
        private int lastDragScroll;

        /// <summary>A medal row's height: the list is sized in whole rows so none shows cut off.</summary>
        internal int RowHeight { get { return rowHeight; } }

        /// <summary>Changes when the row height does (the font changed).</summary>
        internal event EventHandler RowHeightChanged;

        // Ribbons by full path, read on first paint.
        private readonly Dictionary<string, Bitmap> ribbons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        internal Color HotColor = Color.FromArgb(90, 150, 230);
        internal Color SelectionColor = Color.FromArgb(255, 200, 60);
        internal Color ProblemColor = Color.FromArgb(230, 70, 60);

        /// <summary>Folder holding the ribbons.</summary>
        internal string RibbonFolder = "";

        /// <summary>Ribbons that need attention (missing, or a placeholder), by full path.</summary>
        internal Func<string, bool> IsProblem = path => !File.Exists(path);

        internal event Action SelectionChanged;

        /// <summary>Scrolls a medal into view, without selecting it (as Available Medals shows a selected medal's ribbon).</summary>
        internal void ShowCondition(MedalCondition c)
        {
            if (c != null)
                EnsureVisible(IndexOf(c.Id));
            Invalidate();
        }

        /// <summary>A row was right-clicked.</summary>
        internal event Action<MedalCondition, Point> RowMenu;

        /// <summary>A heading was right-clicked.</summary>
        internal event Action<string, List<MedalCondition>, Point> HeadingMenu;

        /// <summary>A ribbon (full path) was dropped on a row.</summary>
        internal event Action<MedalCondition, string> RibbonDropped;

        /// <summary>A row was double-clicked.</summary>
        internal event Action<MedalCondition> RowDoubleClicked;

        public MedalConditionList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            bar.ValueChanged += (s, e) => Invalidate();
            Controls.Add(bar);
            tip = new ZoomTip(this);
            AllowDrop = true;
        }

        #region Contents

        internal void SetItems(List<MedalCondition> list, Func<int, MedalAward> awards)
        {
            items = list ?? new List<MedalCondition>();
            awardOf = awards ?? (id => null);
            selected.IntersectWith(items.Select(c => c.Id));
            lines.Clear();
            foreach (IGrouping<string, MedalCondition> group in items.GroupBy(c => c.Group))
            {
                lines.Add(new Line { Group = group.Key });
                string sub = null;
                foreach (MedalCondition c in group)
                {
                    if (c.Subgroup != null && c.Subgroup != sub)
                        lines.Add(new Line { Group = group.Key, Subgroup = c.Subgroup });
                    sub = c.Subgroup;
                    lines.Add(new Line { Group = group.Key, Subgroup = c.Subgroup, Condition = c });
                }
            }
            Measure();
            Invalidate();
        }

        /// <summary>Redraws after medals change.</summary>
        internal void RefreshMedals()
        {
            Invalidate();
        }

        /// <summary>Forgets the ribbons read so far, after the folder changes.</summary>
        internal void ReloadRibbons()
        {
            foreach (Bitmap b in ribbons.Values)
                b?.Dispose();
            ribbons.Clear();
            Invalidate();
        }

        private Bitmap RibbonFor(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
                return null;
            string path = Path.Combine(RibbonFolder, fileName);
            Bitmap ribbon;
            if (ribbons.TryGetValue(path, out ribbon))
                return ribbon;
            ribbon = null;
            try
            {
                if (File.Exists(path))
                {
                    using (var stream = new MemoryStream(File.ReadAllBytes(path)))
                    using (Image image = Image.FromStream(stream))
                    {
                        ribbon = new Bitmap(RibbonSize.Width, RibbonSize.Height);
                        using (Graphics g = Graphics.FromImage(ribbon))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(image, new Rectangle(Point.Empty, RibbonSize));
                        }
                    }
                }
            }
            catch
            {
                ribbon = null;
            }
            ribbons[path] = ribbon;
            return ribbon;
        }

        #endregion

        #region Layout

        private void Measure()
        {
            int text = TextRenderer.MeasureText("Ag", Font).Height;
            int before = rowHeight;
            rowHeight = Math.Max(RibbonSize.Height + 6, text * 2 + 6);
            headingHeight = text + 8;
            UpdateScrollBar();
            if (rowHeight != before)
                RowHeightChanged?.Invoke(this, EventArgs.Empty);
        }

        private int LineHeight(Line line)
        {
            return line.Condition == null ? headingHeight : rowHeight;
        }

        private int ContentHeight
        {
            get { return lines.Sum(l => LineHeight(l)); }
        }

        private int Usable { get { return Math.Max(0, ClientSize.Width - (bar.Visible ? bar.Width : 0)); } }

        // The list scrolls a whole line at a time: the scroll bar's value is the first line shown, and a line that
        // doesn't fit at the bottom isn't drawn, so no medal shows cut off.
        private int First { get { return Math.Min(bar.Value, Math.Max(0, lines.Count - 1)); } }

        private Rectangle LineBounds(int index)
        {
            int first = First, y = 0;
            for (int i = first; i < index; i++)
                y += LineHeight(lines[i]);
            for (int i = index; i < first; i++)
                y -= LineHeight(lines[i]);
            return new Rectangle(0, y, Usable, LineHeight(lines[index]));
        }

        private int LineAt(Point point)
        {
            if (point.X >= Usable)
                return -1;
            int y = 0;
            for (int i = First; i < lines.Count; i++)
            {
                int h = LineHeight(lines[i]);
                if (y + h > ClientSize.Height)
                    break;   // not drawn
                if (point.Y >= y && point.Y < y + h)
                    return i;
                y += h;
            }
            return -1;
        }

        private void UpdateScrollBar()
        {
            int height = ClientSize.Height;
            // The last first line: the one from which every remaining line fits.
            int last = lines.Count, used = 0;
            while (last > 0 && used + LineHeight(lines[last - 1]) <= height)
                used += LineHeight(lines[--last]);
            int maxFirst = Math.Min(last, Math.Max(0, lines.Count - 1));
            // A page: the lines that fit from the top.
            int page = 0;
            used = 0;
            while (page < lines.Count && used + LineHeight(lines[page]) <= height)
                used += LineHeight(lines[page++]);
            page = Math.Max(1, page);
            bar.Minimum = 0;
            bar.SmallChange = 1;
            bar.LargeChange = page;
            bar.Maximum = maxFirst + page - 1;
            bar.Enabled = maxFirst > 0;
            if (bar.Value > maxFirst)
                bar.Value = maxFirst;
        }

        private void EnsureVisible(int index)
        {
            if (index < 0)
                return;
            int max = MaxFirst;
            int first = First;
            if (index < first)
                first = index;
            else
            {
                // Move down a line at a time until the line fits.
                int y = 0;
                for (int i = first; i <= index; i++)
                    y += LineHeight(lines[i]);
                while (y > ClientSize.Height && first < index)
                    y -= LineHeight(lines[first++]);
            }
            bar.Value = Math.Max(0, Math.Min(max, first));
        }

        private int MaxFirst
        {
            get { return Math.Max(0, bar.Maximum - bar.LargeChange + 1); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollBar();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Measure();
            Invalidate();
        }

        #endregion

        #region Drawing

        private static Color Blend(Color a, Color b, float amount)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount),
                (int)(a.B + (b.B - a.B) * amount));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Color dim = Blend(ForeColor, BackColor, 0.45f);
            Color rule = Blend(ForeColor, BackColor, 0.7f);
            int y = 0;
            int width = Usable;
            using (var bold = new Font(Font, FontStyle.Bold))
            {
                for (int i = First; i < lines.Count; i++)
                {
                    Line line = lines[i];
                    int h = LineHeight(line);
                    var r = new Rectangle(0, y, width, h);
                    y += h;
                    if (r.Bottom > ClientSize.Height)
                        break;   // only whole lines
                    if (r.Bottom < e.ClipRectangle.Top || r.Top > e.ClipRectangle.Bottom)
                        continue;

                    if (line.Condition == null && line.Subgroup != null)
                    {
                        // A sub-heading: indented, in the dim color, over a short rule.
                        int indent = Pad * 4;
                        TextRenderer.DrawText(g, line.Subgroup, bold, new Rectangle(indent, r.Y + 2, width - indent - Pad, h - 4), dim,
                            TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        using (var pen = new Pen(Blend(ForeColor, BackColor, 0.82f)))
                            g.DrawLine(pen, indent, r.Bottom - 1, width - Pad, r.Bottom - 1);
                        continue;
                    }
                    if (line.Condition == null)
                    {
                        TextRenderer.DrawText(g, line.Group, bold, new Rectangle(Pad, r.Y + 2, width - Pad * 2, h - 4), ForeColor,
                            TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        using (var pen = new Pen(rule))
                            g.DrawLine(pen, Pad, r.Bottom - 1, width - Pad, r.Bottom - 1);
                        continue;
                    }

                    MedalCondition c = line.Condition;
                    MedalAward award = awardOf(c.Id);
                    bool isSelected = selected.Contains(c.Id);
                    if (isSelected)
                    {
                        using (var fill = new SolidBrush(Blend(BackColor, SelectionColor, 0.15f)))
                            g.FillRectangle(fill, r);
                    }

                    var ribbonRect = new Rectangle(Pad + 2, r.Y + (h - RibbonSize.Height) / 2, RibbonSize.Width, RibbonSize.Height);
                    string file = award != null ? award.FileName : null;
                    Bitmap ribbon = RibbonFor(file);
                    if (ribbon != null)
                        g.DrawImage(ribbon, ribbonRect);
                    else
                    {
                        using (var pen = new Pen(dim) { DashStyle = DashStyle.Dot })
                            g.DrawRectangle(pen, ribbonRect.X, ribbonRect.Y, ribbonRect.Width - 1, ribbonRect.Height - 1);
                    }
                    if (!string.IsNullOrEmpty(file) && IsProblem(Path.Combine(RibbonFolder, file)))
                    {
                        using (var pen = new Pen(ProblemColor, 2))
                            g.DrawRectangle(pen, ribbonRect.X - 1, ribbonRect.Y - 1, ribbonRect.Width + 1, ribbonRect.Height + 1);
                    }

                    int textX = ribbonRect.Right + Pad * 2;
                    int textW = Math.Max(0, width - textX - Pad);
                    int half = h / 2;
                    string name = award != null ? award.Name : c.Description;
                    if (award != null && award.Abbreviation.Length > 0)
                        name += "  (" + award.Abbreviation + ")";
                    TextRenderer.DrawText(g, name, Font, new Rectangle(textX, r.Y + 1, textW, half - 1), ForeColor,
                        TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, c.Description, Font, new Rectangle(textX, r.Y + half, textW, half - 1), dim,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                    Color? outline = i == dropTarget ? HotColor
                        : isSelected ? SelectionColor
                        : i == hot ? HotColor
                        : (Color?)null;
                    if (outline != null)
                    {
                        using (var pen = new Pen(outline.Value, isSelected || i == dropTarget ? 2 : 1))
                            g.DrawRectangle(pen, 1, r.Y + 1, width - 3, h - 3);
                    }
                }
            }
        }

        #endregion

        #region Selection

        /// <summary>The selected conditions, in the order shown.</summary>
        internal List<MedalCondition> SelectedConditions
        {
            get { return lines.Where(l => l.Condition != null && selected.Contains(l.Condition.Id)).Select(l => l.Condition).ToList(); }
        }

        /// <summary>The medals in the order shown.</summary>
        internal IEnumerable<MedalCondition> ShownConditions
        {
            get { return lines.Where(l => l.Condition != null).Select(l => l.Condition); }
        }

        internal bool IsSelected(MedalCondition c)
        {
            return selected.Contains(c.Id);
        }

        /// <summary>Replaces the selection with these conditions (or adds them).</summary>
        internal void Select(IEnumerable<MedalCondition> conditions, bool add)
        {
            if (!add)
                selected.Clear();
            foreach (MedalCondition c in conditions)
            {
                selected.Add(c.Id);
                currentId = anchorId = c.Id;
            }
            SelectionDone();
        }

        internal void ClearSelection()
        {
            if (selected.Count == 0)
                return;
            selected.Clear();
            anchorId = currentId = -1;
            SelectionDone();
        }

        private void SelectionDone()
        {
            Invalidate();
            SelectionChanged?.Invoke();
        }

        private int IndexOf(int conditionId)
        {
            return lines.FindIndex(l => l.Condition != null && l.Condition.Id == conditionId);
        }

        private void ClickSelect(MedalCondition c, bool ctrl, bool shift)
        {
            int from = IndexOf(anchorId);
            if (shift && from >= 0)
            {
                int to = IndexOf(c.Id);
                if (!ctrl)
                    selected.Clear();
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                    if (lines[i].Condition != null)
                        selected.Add(lines[i].Condition.Id);
            }
            else if (ctrl)
            {
                if (!selected.Remove(c.Id))
                    selected.Add(c.Id);
                anchorId = c.Id;
            }
            else
            {
                selected.Clear();
                selected.Add(c.Id);
                anchorId = c.Id;
            }
            currentId = c.Id;
            SelectionDone();
        }

        /// <summary>A heading's rows: its whole group, or for a sub-heading only the rows under it.</summary>
        private List<MedalCondition> HeadingRows(Line heading)
        {
            return lines.Where(l => l.Condition != null && l.Group == heading.Group
                && (heading.Subgroup == null || l.Subgroup == heading.Subgroup)).Select(l => l.Condition).ToList();
        }

        #endregion

        #region Mouse and keyboard

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            // Scott: the tooltip mustn't hide the right-click menu. A press hides it until the mouse moves to another row.
            tip.Hide();
            int index = LineAt(e.Location);
            bool ctrl = (ModifierKeys & Keys.Control) != 0, shift = (ModifierKeys & Keys.Shift) != 0;
            if (index < 0)
            {
                if (e.Button == MouseButtons.Left && !ctrl && !shift)
                    ClearSelection();
                return;
            }
            Line line = lines[index];
            if (line.Condition == null)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (!ctrl)
                        selected.Clear();
                    foreach (MedalCondition c in HeadingRows(line))
                        selected.Add(c.Id);
                    SelectionDone();
                }
                return;
            }
            if (e.Button == MouseButtons.Left)
                ClickSelect(line.Condition, ctrl, shift);
            else if (e.Button == MouseButtons.Right && !selected.Contains(line.Condition.Id))
                ClickSelect(line.Condition, false, false);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Right)
                return;
            int index = LineAt(e.Location);
            if (index < 0)
                return;
            Line line = lines[index];
            if (line.Condition == null)
                HeadingMenu?.Invoke(line.Subgroup ?? line.Group, HeadingRows(line), e.Location);
            else
                RowMenu?.Invoke(line.Condition, e.Location);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int index = LineAt(e.Location);
            if (e.Button == MouseButtons.Left && index >= 0 && lines[index].Condition != null)
                RowDoubleClicked?.Invoke(lines[index].Condition);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHot(LineAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHot(-1);
        }

        private void SetHot(int index)
        {
            if (index >= 0 && lines[index].Condition == null)
                index = -1;
            if (index == hot)
                return;
            hot = index;
            Invalidate();
            if (hot < 0)
            {
                tip.Hide();
                return;
            }
            // The medal's ribbon at 200% over its text (Scott).
            MedalAward award = awardOf(lines[hot].Condition.Id);
            string file = award != null && award.FileName.Length > 0 ? Path.Combine(RibbonFolder, award.FileName) : null;
            tip.Set(file, TipFor(lines[hot].Condition));
        }

        private string TipFor(MedalCondition c)
        {
            MedalAward a = awardOf(c.Id);
            if (a == null)
                return c.Description;
            string tipText = a.Name + (a.Abbreviation.Length > 0 ? " (" + a.Abbreviation + ")" : "")
                + "\nAwarded for: " + c.Description
                + "\nPoints: " + a.Points + (a.Multiple ? ", can be awarded more than once" : "")
                + "\nRibbon: " + (a.FileName.Length > 0 ? a.FileName : "none");
            if (a.FileName.Length > 0)
            {
                string path = Path.Combine(RibbonFolder, a.FileName);
                if (!File.Exists(path))
                    tipText += " (missing: Aurora can't import this medal)";
                else if (IsProblem(path))
                    tipText += " (placeholder)";
            }
            return tipText;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.A && e.Control)
            {
                Select(items, false);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                ClearSelection();
                e.Handled = true;
                return;
            }
            List<int> rows = Enumerable.Range(0, lines.Count).Where(i => lines[i].Condition != null).ToList();
            if (rows.Count == 0)
                return;
            int at = rows.IndexOf(IndexOf(currentId));
            int page = Math.Max(1, ClientSize.Height / rowHeight);
            int to;
            switch (e.KeyCode)
            {
                case Keys.Up: to = at < 0 ? 0 : at - 1; break;
                case Keys.Down: to = at < 0 ? 0 : at + 1; break;
                case Keys.PageUp: to = at < 0 ? 0 : at - page; break;
                case Keys.PageDown: to = at < 0 ? 0 : at + page; break;
                case Keys.Home: to = 0; break;
                case Keys.End: to = rows.Count - 1; break;
                default: return;
            }
            to = Math.Max(0, Math.Min(rows.Count - 1, to));
            e.Handled = true;
            ClickSelect(lines[rows[to]].Condition, false, e.Shift);
            EnsureVisible(rows[to]);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!bar.Enabled || e.Delta == 0)
                return;
            int step = Math.Max(1, SystemInformation.MouseWheelScrollLines / 2);
            bar.Value = Math.Max(0, Math.Min(MaxFirst, bar.Value - Math.Sign(e.Delta) * step));
        }

        #endregion

        #region Drag and drop

        private int DropIndex(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(ThumbGrid.DragFormat))
                return -1;
            int index = LineAt(PointToClient(new Point(e.X, e.Y)));
            return index >= 0 && lines[index].Condition != null ? index : -1;
        }

        private void SetDropTarget(int index)
        {
            if (index == dropTarget)
                return;
            dropTarget = index;
            Invalidate();
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            int index = DropIndex(e);
            e.Effect = index >= 0 ? DragDropEffects.Copy : DragDropEffects.None;
            SetDropTarget(index);
            // Scroll when dragging near the top or bottom edge.
            Point at = PointToClient(new Point(e.X, e.Y));
            // A line at a time, at most every 150 ms (drag-over events come constantly).
            if (unchecked(Environment.TickCount - lastDragScroll) < 150)
                return;
            if (at.Y < rowHeight / 2 && bar.Value > 0)
                bar.Value--;
            else if (at.Y > ClientSize.Height - rowHeight / 2 && bar.Value < MaxFirst)
                bar.Value++;
            else
                return;
            lastDragScroll = Environment.TickCount;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            SetDropTarget(-1);
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            int index = DropIndex(e);
            SetDropTarget(-1);
            if (index < 0)
                return;
            string file = e.Data.GetData(ThumbGrid.DragFormat) as string;
            if (!string.IsNullOrEmpty(file))
                RibbonDropped?.Invoke(lines[index].Condition, file);
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Bitmap b in ribbons.Values)
                    b?.Dispose();
                ribbons.Clear();
                tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
