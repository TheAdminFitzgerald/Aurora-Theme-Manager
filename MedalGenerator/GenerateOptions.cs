using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// The Medal Generator's options (Scott: in place of its own window): count, width and what ribbons may have, with a
    /// live 2 by 3 preview. Kept in Medal Generator.config. Ask returns true if Generate was clicked.
    /// </summary>
    internal static class GenerateOptions
    {
        public const int MaxCount = 500;
        private const int PreviewColumns = 2, PreviewRows = 3, PreviewGap = 6, CellWidth = 120;

        public static bool Ask(IWin32Window owner, Settings settings)
        {
            Action keep;
            using (Form form = Create(settings, out keep))
            {
                if (form.ShowDialog(owner) != DialogResult.OK)
                    return false;
                keep();
                return true;
            }
        }

        /// <summary>Whether the stripes read the same from either end (widths and colors).</summary>
        private static bool Mirrored(Ribbon r)
        {
            for (int i = 0, j = r.Stripes.Count - 1; i < j; i++, j--)
                if (Math.Abs(r.Stripes[i].Inches - r.Stripes[j].Inches) > 1e-6 || r.Stripes[i].Cable != r.Stripes[j].Cable)
                    return false;
            return true;
        }

        /// <summary>
        /// One place in the preview: its ribbon with everything allowed, and what that ribbon has. Shown as it is while the
        /// options allow it; otherwise the same seed made with the options as set, so changing an option changes only the
        /// ribbons it affects (Scott), and changing it back brings them back.
        /// </summary>
        private sealed class Slot
        {
            public int Seed;
            public Ribbon Full;
            public bool Horizontal, Diagonal, Asymmetric, Dashed;

            public bool Allowed(GeneratorOptions o) =>
                (!Horizontal || o.Horizontals) && (!Diagonal || o.Diagonals) && (!Asymmetric || !o.SymmetricOnly)
                && (!Dashed || o.Dashes);
        }

        /// <summary>The window, not shown; `keep` saves its choices into the settings.</summary>
        internal static Form Create(Settings settings, out Action keep)
        {
            var form = new Form
            {
                Text = "Medal Generator",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Theme.DesignBackground,
                ForeColor = Theme.DesignText,
            };
            Label Caption(string text, int y) => new Label
            {
                Text = text, AutoSize = true, Location = new Point(12, y + 3), BackColor = Theme.DesignBackground, ForeColor = Theme.DesignText,
            };
            NumericUpDown Spinner(int y, int min, int max, int value) => new NumericUpDown
            {
                Location = new Point(130, y), Width = 70, Minimum = min, Maximum = max,
                Value = Math.Max(min, Math.Min(max, value)), BackColor = Theme.DesignButton, ForeColor = Theme.DesignText,
            };
            CheckBox Box(string text, int y, bool on) => new CheckBox
            {
                Text = text, AutoSize = true, Location = new Point(12, y), Checked = on, BackColor = Theme.DesignBackground, ForeColor = Theme.DesignText,
            };

            var count = Spinner(12, 1, MaxCount, settings.Count);
            var width = Spinner(42, 100, 120, settings.Width);
            var height = new Label { AutoSize = true, Location = new Point(206, 45), BackColor = Theme.DesignBackground, ForeColor = Theme.DesignText };
            void ShowHeight() => height.Text = "x " + RenderOptions.HeightFor((int)width.Value) + " pixels";
            width.ValueChanged += (s, e) => ShowHeight();
            ShowHeight();
            var asymmetric = Box("Allow asymmetrical ribbons", 78, !settings.SymmetricOnly);
            var diagonals = Box("Allow diagonal lines", 102, settings.Diagonals);
            var horizontals = Box("Allow horizontal lines", 126, settings.Horizontals);
            var dashes = Box("Allow dashed lines", 150, settings.Dashes);
            var weave = Box("Show ribbon weave", 174, settings.Weave);
            var effect = Box("3D effect", 198, settings.Border);

            // The preview, to the right of the checkboxes (Scott): 2 by 3, each ribbon centred in a 120-wide cell.
            int cellHeight = RenderOptions.HeightFor(CellWidth);
            var preview = new PictureBox
            {
                Location = new Point(224, 78),
                Size = new Size(PreviewColumns * CellWidth + (PreviewColumns + 1) * PreviewGap, PreviewRows * cellHeight + (PreviewRows + 1) * PreviewGap),
                BackColor = Color.FromArgb(24, 24, 24),
                Cursor = Cursors.Hand,
            };
            int buttonsY = Math.Max(effect.Bottom, preview.Bottom) + 14;
            var ok = new Button
            {
                Text = "Generate", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, Size = new Size(80, 26),
                Location = new Point(preview.Right - 166, buttonsY), BackColor = Theme.DesignButton, ForeColor = Theme.DesignText,
            };
            var cancel = new Button
            {
                Text = "Cancel", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, Size = new Size(80, 26),
                Location = new Point(preview.Right - 80, buttonsY), BackColor = Theme.DesignButton, ForeColor = Theme.DesignText,
            };
            form.ClientSize = new Size(preview.Right + 12, buttonsY + 26 + 12);
            var tips = new ToolTip();
            tips.SetToolTip(preview, "Ribbons as these options make them. Click for others.");

            var data = StyleData.Instance;
            var generator = new Generator(data);
            var dice = new Random();
            var everything = new GeneratorOptions { Horizontals = true, Diagonals = true, SymmetricOnly = false, Dashes = true };
            var slots = new Slot[PreviewColumns * PreviewRows];
            Slot MakeSlot(int seed)
            {
                var full = generator.Generate(seed, everything);
                return new Slot
                {
                    Seed = seed, Full = full, Horizontal = full.Direction == StripeDirection.Horizontal,
                    Diagonal = full.Diagonals.Count > 0, Asymmetric = full.Direction == StripeDirection.Vertical && !Mirrored(full),
                    Dashed = full.Dashes != null,
                };
            }
            Slot Find(Func<Slot, bool> wanted)
            {
                for (int tries = 0; tries < 20000; tries++)
                {
                    var slot = MakeSlot(dice.Next());
                    if (wanted(slot))
                        return slot;
                }
                return MakeSlot(dice.Next());
            }
            // Scott: one with horizontal lines, one with diagonal lines, one asymmetrical and one with dashed lines, each in
            // a random place; the rest plain, so an option changes only its own ribbon.
            void NewSlots()
            {
                var places = Enumerable.Range(0, slots.Length).OrderBy(k => dice.Next()).ToArray();
                slots[places[0]] = Find(s => s.Horizontal);
                slots[places[1]] = Find(s => s.Diagonal && !s.Asymmetric);
                slots[places[2]] = Find(s => s.Asymmetric && !s.Diagonal);
                slots[places[3]] = Find(s => s.Dashed);
                for (int k = 4; k < places.Length; k++)
                    slots[places[k]] = Find(s => !s.Horizontal && !s.Diagonal && !s.Asymmetric && !s.Dashed);
            }
            // A ribbon the options don't allow is made again from its seed with only the options that concern it changed,
            // so turning another option on or off leaves it as it is; if that comes out asymmetric where it may not be, all
            // the options as set.
            Ribbon Replacement(Slot slot, GeneratorOptions set)
            {
                var o = new GeneratorOptions
                {
                    Horizontals = set.Horizontals, Diagonals = set.Diagonals, SymmetricOnly = slot.Asymmetric && set.SymmetricOnly,
                    Dashes = set.Dashes,
                };
                Ribbon r = generator.Generate(slot.Seed, o);
                if (set.SymmetricOnly && r.Direction == StripeDirection.Vertical && !Mirrored(r))
                    r = generator.Generate(slot.Seed, set);
                return r;
            }
            void Draw()
            {
                var options = new GeneratorOptions
                {
                    SymmetricOnly = !asymmetric.Checked, Diagonals = diagonals.Checked, Horizontals = horizontals.Checked,
                    Dashes = dashes.Checked,
                };
                var render = new RenderOptions { Width = (int)width.Value, Weave = weave.Checked, Border = effect.Checked };
                var bmp = new Bitmap(preview.Width, preview.Height);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(preview.BackColor);
                    for (int k = 0; k < slots.Length; k++)
                    {
                        Slot slot = slots[k];
                        Ribbon ribbon = slot.Allowed(options) ? slot.Full : Replacement(slot, options);
                        using (var picture = RibbonRenderer.Render(ribbon, render))
                        {
                            int col = k % PreviewColumns, row = k / PreviewColumns;
                            int x = PreviewGap + col * (CellWidth + PreviewGap) + (CellWidth - picture.Width) / 2;
                            int y = PreviewGap + row * (cellHeight + PreviewGap) + (cellHeight - picture.Height) / 2;
                            g.DrawImage(picture, x, y, picture.Width, picture.Height);
                        }
                    }
                }
                var old = preview.Image;
                preview.Image = bmp;
                old?.Dispose();
            }
            NewSlots();
            Draw();
            foreach (var box in new[] { asymmetric, diagonals, horizontals, dashes, weave, effect })
                box.CheckedChanged += (s, e) => Draw();
            width.ValueChanged += (s, e) => Draw();   // the same ribbons, drawn at the new width
            preview.Click += (s, e) => { NewSlots(); Draw(); };
            form.Disposed += (s, e) => { preview.Image?.Dispose(); tips.Dispose(); };

            form.Controls.AddRange(new Control[]
            {
                Caption("Medals to create", 12), count, Caption("Width (pixels)", 42), width, height,
                asymmetric, diagonals, horizontals, dashes, weave, effect, preview, ok, cancel,
            });
            form.AcceptButton = ok;
            form.CancelButton = cancel;
            Theme.Apply(form);
            keep = () =>
            {
                settings.Count = (int)count.Value;
                settings.Width = (int)width.Value;
                settings.SymmetricOnly = !asymmetric.Checked;
                settings.Diagonals = diagonals.Checked;
                settings.Horizontals = horizontals.Checked;
                settings.Dashes = dashes.Checked;
                settings.Weave = weave.Checked;
                settings.Border = effect.Checked;
                settings.Save();
            };
            return form;
        }
    }
}
