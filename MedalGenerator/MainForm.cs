using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace AuroraMedalGenerator
{
    internal sealed class MainForm : Form
    {
        public const int MinWidth = 100, MaxWidth = 120;
        public const int MaxCount = 2000;   // Scott: at most 2,000 ribbons

        private readonly Settings settings = Settings.Load();
        private readonly Generator generator = new Generator(StyleData.Instance);
        /// <summary>Gives each new ribbon its seed (each ribbon keeps its own, for its file name and to make it again).</summary>
        private readonly Random master = new Random();

        private readonly NumericUpDown countBox = new NumericUpDown { Minimum = 1, Maximum = MaxCount, Width = 58, ThousandsSeparator = true };
        private readonly NumericUpDown widthBox = new NumericUpDown { Minimum = MinWidth, Maximum = MaxWidth, Width = 50 };
        private readonly Label heightLabel = new Label { AutoSize = true, Margin = new Padding(0, 7, 4, 0) };
        private FlowLayoutPanel bar;
        private readonly CheckBox weaveBox = new CheckBox { Text = "Weave", AutoSize = true };
        private readonly CheckBox borderBox = new CheckBox { Text = "Border", AutoSize = true };
        private readonly CheckBox symmetricBox = new CheckBox { Text = "Symmetric", AutoSize = true };
        private readonly TileGrid grid = new TileGrid { Dock = DockStyle.Fill };
        private bool loading;

        /// <summary>Puts picture files in ATM's Available Medals (Aurora's Medals folder), named as ATM names them; returns the names given.</summary>
        private readonly Func<List<string>, List<string>> addToAvailable;

        /// <summary>The generator inside ATM (Scott): `addToAvailable` imports pictures into Aurora's Medals folder.</summary>
        public MainForm(Func<List<string>, List<string>> addToAvailable = null)
        {
            this.addToAvailable = addToAvailable;
            Text = Program.AppName;
            // A fixed size, the same as ATM's window (866 x 704 inside the frame), as Scott asked.
            ClientSize = new Size(866, 704);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.DesignBackground;
            ForeColor = Theme.DesignText;
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("AuroraThemeManager.Resources.Icons.aurora-4x-icon.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch (ArgumentException) { }


            Button B(string text) => new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 23), FlatStyle = FlatStyle.Flat, BackColor = Theme.DesignButton, ForeColor = Theme.DesignText, UseVisualStyleBackColor = false };
            var generate = B("Generate");
            var open = B("Open");
            var unlock = B("Deselect All");
            var saveLocked = B("Save Selected");
            var saveAll = B("Save All");
            generate.Click += (s, e) => Reroll();
            open.Click += (s, e) => OpenMedals();
            unlock.Click += (s, e) => { foreach (var t in grid.Tiles) t.Locked = false; grid.Invalidate(); };
            saveLocked.Click += (s, e) => Save(grid.Tiles.Where(t => t.Locked).Select(t => t.Ribbon).ToList(), "selected");
            saveAll.Click += (s, e) => Save(grid.Tiles.Select(t => t.Ribbon).ToList(), "all");

            var tip = new ToolTip();
            tip.SetToolTip(generate, "New ribbons in every unselected place");
            tip.SetToolTip(open, "Open medal pictures (Aurora's Medals folder or any ribbon PNG) to remix");
            tip.SetToolTip(countBox, "How many ribbons to make");
            tip.SetToolTip(widthBox, "Picture width in pixels; the height keeps a regulation ribbon's 3:11 shape");
            tip.SetToolTip(weaveBox, "Fine dark lines across the ribbon, as its weave shows");
            tip.SetToolTip(borderBox, "Raised look: bright top edge, darker bottom and sides");
            tip.SetToolTip(symmetricBox, "Every ribbon the same from both edges");

            Control L(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(6, 7, 2, 0) };
            bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4, 6, 4, 4) };
            bar.Controls.AddRange(new Control[]
            {
                generate, L("Count"), countBox, L("Width"), widthBox, heightLabel,
                weaveBox, borderBox, symmetricBox, open, unlock, saveLocked, saveAll,
            });
            foreach (Control c in bar.Controls)
                if (c is CheckBox) c.Margin = new Padding(4, 5, 0, 0);

            // The ribbons in a panel: a one-pixel outline in the border color, with a margin round it.
            var frame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            frame.Controls.Add(grid);
            var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 2, 8, 8) };
            holder.Controls.Add(frame);
            Controls.Add(holder);
            Controls.Add(bar);
            Theme.Apply(this);
            frame.BackColor = Theme.Border;

            grid.Render = r => RibbonRenderer.Render(r, CurrentRender());
            grid.TileClick += OnTileClick;
            grid.TileDoubleClick += (s, e) => Remix(grid.Tiles[e.Index]);   // Scott: double-click remixes

            loading = true;
            countBox.Value = Math.Max(1, Math.Min(MaxCount, settings.Count));
            countBox.Maximum = MaxCount;
            widthBox.Value = Math.Max(MinWidth, Math.Min(MaxWidth, settings.Width));
            weaveBox.Checked = settings.Weave;
            borderBox.Checked = settings.Border;
            symmetricBox.Checked = settings.SymmetricOnly;
            loading = false;

            countBox.ValueChanged += (s, e) => Recount();
            widthBox.ValueChanged += (s, e) => Restyle();
            weaveBox.CheckedChanged += (s, e) => Restyle();
            borderBox.CheckedChanged += (s, e) => Restyle();
            foreach (var box in new[] { symmetricBox })
                box.CheckedChanged += (s, e) => SaveSettings();

            UpdateSizeLabel();
            RestoreLocked();
            ImportSaved();
            Reroll();

            // The locked ribbons are written to the settings whenever they change (Scott), checked a little after any
            // change rather than at each of the many places a ribbon or its lock can change; and once more on closing.
            var keep = new Timer { Interval = 1000 };
            keep.Tick += (s, e) => KeepLocked();
            keep.Start();
            FormClosing += (s, e) =>
            {
                if (!OfferToAvailable()) { e.Cancel = true; return; }
                keep.Stop();
                KeepLocked();
            };
        }

        private RenderOptions CurrentRender() => new RenderOptions { Width = (int)widthBox.Value, Weave = weaveBox.Checked, Border = borderBox.Checked };

        private GeneratorOptions CurrentOptions() => new GeneratorOptions
        {
            // Devices and frames are put on by hand (right-click), not at random.
            SymmetricOnly = symmetricBox.Checked,
        };


        /// <summary>New ribbons in every unlocked place, and places added or taken away to match Count.</summary>
        private void Reroll()
        {
            Say(null);
            var o = CurrentOptions();
            using (new WaitCursor(this))
            {
                Fit((int)countBox.Value);
                foreach (var t in grid.Tiles)
                    if (!t.Locked)
                    {
                        t.Ribbon = generator.Generate(master.Next(), o);
                        t.History.Clear();   // a new ribbon: Undo goes back to here and no further
                    }
                // The locked ribbons to the front, in their order (copies stay after their ribbon), the new ones after (Scott).
                var ordered = grid.Tiles.Where(t => t.Locked).Concat(grid.Tiles.Where(t => !t.Locked)).ToList();
                grid.Tiles.Clear();
                grid.Tiles.AddRange(ordered);
            }
            AfterChange();
        }

        private void Recount()
        {
            if (loading) return;
            using (new WaitCursor(this))
                Fit((int)countBox.Value);
            AfterChange();
        }

        /// <summary>The locked ribbons as the settings keep them (Settings.Locked).</summary>
        private string LockedText() => string.Join(" ", grid.Tiles.Where(t => t.Locked).Select(t =>
            RibbonCode.Encode(t.Ribbon) + "/" + t.Ribbon.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "/" + t.Ribbon.Copy.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        /// <summary>Writes the locked ribbons to the settings if they changed since last written.</summary>
        private void KeepLocked()
        {
            string text = LockedText();
            if (text == settings.Locked)
                return;
            settings.Locked = text;
            SaveSettings();
        }

        /// <summary>The ribbons locked when the generator last closed, back at the front of the grid, locked (Scott).</summary>
        private void RestoreLocked()
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var item in (settings.Locked ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = item.Split('/');
                Ribbon r;
                try { r = RibbonCode.FromText(parts[0], StyleData.Instance); }
                catch (Exception) { r = null; }
                if (r == null)
                    continue;   // a seed this AMG can't read is skipped
                r.Seed = parts.Length > 1 && int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, ci, out int g) ? g : master.Next();
                r.Copy = parts.Length > 2 && int.TryParse(parts[2], System.Globalization.NumberStyles.Integer, ci, out int c) ? c : 0;
                grid.Tiles.Add(new Tile { Ribbon = r, Locked = true });
            }
            if (grid.Tiles.Count > countBox.Value)
            {
                loading = true;
                countBox.Value = grid.Tiles.Count;
                loading = false;
            }
        }

        /// <summary>
        /// The ribbons saved in ATM\Extra Graphics\Medals (top level only), selected, after any restored (Scott: they come
        /// in automatically, however many). A ribbon already in the grid (the same seed) is not added twice.
        /// </summary>
        private void ImportSaved()
        {
            string folder = Program.MedalsDirectory;
            if (!Directory.Exists(folder))
                return;
            var have = new HashSet<string>(grid.Tiles.Select(t => RibbonCode.Encode(t.Ribbon)));
            foreach (var file in Directory.GetFiles(folder, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                Ribbon r = null;
                try { r = MedalReader.Read(file, StyleData.Instance); }
                catch (Exception) { }
                if (r == null || !have.Add(RibbonCode.Encode(r)))
                    continue;
                if (r.Seed == 0)
                    r.Seed = master.Next();
                grid.Tiles.Add(new Tile { Ribbon = r, Locked = true });
            }
            UpdateLimit();
            if (grid.Tiles.Count > countBox.Value)
            {
                loading = true;
                countBox.Value = grid.Tiles.Count;
                loading = false;
            }
        }

        /// <summary>
        /// On closing (Scott): offers to add the selected ribbons to ATM's Available Medals. Yes puts each in Aurora's
        /// Medals folder under ATM's own naming, with the ribbon kept in it (its seed and devices), skipping any already
        /// there; No closes without; Cancel stays open. False to stay open.
        /// </summary>
        private bool OfferToAvailable()
        {
            var chosen = grid.Tiles.Where(t => t.Locked).Select(t => t.Ribbon).ToList();
            if (addToAvailable == null || chosen.Count == 0)
                return true;
            var answer = MessageBox.Show(this, $"Add the {chosen.Count:N0} selected medal" + (chosen.Count == 1 ? "" : "s")
                + " to ATM's Available Medals?\n\nMedals already there are not added again.", Program.AppName,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel)
                return false;
            if (answer == DialogResult.No)
                return true;
            string temp = Path.Combine(Path.GetTempPath(), "ATM Medal Generator " + Guid.NewGuid().ToString("N"));
            try
            {
                List<string> added;
                int distinct = chosen.Select(r => RibbonCode.Encode(r)).Distinct().Count();
                using (new WaitCursor(this))
                {
                    // What Aurora's Medals folder holds already, by seed (pictures AMG made keep theirs).
                    var there = new HashSet<string>();
                    string medals = Path.Combine(Program.ToolDirectory, "Medals");
                    if (Directory.Exists(medals))
                        foreach (var f in Directory.GetFiles(medals, "*.png"))
                        {
                            try { var k = RibbonData.ReadFrom(f, StyleData.Instance); if (k != null) there.Add(RibbonCode.Encode(k)); }
                            catch (Exception) { }
                        }
                    var fresh = chosen.Where(r => there.Add(RibbonCode.Encode(r))).ToList();
                    var files = Exporter.Save(fresh, temp, CurrentRender());
                    added = files.Count > 0 ? addToAvailable(files) : new List<string>();
                }
                if (distinct > added.Count)
                    MessageBox.Show(this, $"Added {added.Count:N0} medals to Available Medals; {distinct - added.Count:N0} were there already"
                        + " or could not be added.", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
            catch (Exception ex)
            {
                Error("Could not add the medals to Available Medals", ex);
                return false;
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception) { }
            }
        }

        /// <summary>Adds (new ribbons) or removes (from the end, unlocked first) places until there are `count`.</summary>
        private void Fit(int count)
        {
            var tiles = grid.Tiles;
            if (tiles.Count > count)
            {
                // Unlocked ribbons go first, from the end; locked ones only if that isn't enough.
                for (int i = tiles.Count - 1; i >= 0 && tiles.Count > count; i--)
                    if (!tiles[i].Locked) { tiles[i].Dispose(); tiles.RemoveAt(i); }
                while (tiles.Count > count) { tiles[tiles.Count - 1].Dispose(); tiles.RemoveAt(tiles.Count - 1); }
            }
            var o = CurrentOptions();
            while (tiles.Count < count)
                tiles.Add(new Tile { Ribbon = generator.Generate(master.Next(), o) });
        }

        /// <summary>The same ribbons at another size or style.</summary>
        private void Restyle()
        {
            if (loading) return;
            UpdateSizeLabel();
            foreach (var t in grid.Tiles) t.Forget();
            AfterChange();
        }

        /// <summary>
        /// The most ribbons: 2,000 (Scott), or as many as are selected when that is more (Scott: every saved medal comes in
        /// selected, even past 2,000).
        /// </summary>
        private int Limit => Math.Max(MaxCount, grid.Tiles.Count(t => t.Locked));

        /// <summary>Count's maximum follows the limit.</summary>
        private void UpdateLimit()
        {
            bool was = loading;
            loading = true;
            countBox.Maximum = Math.Max(Limit, grid.Tiles.Count);
            loading = was;
        }

        private void AfterChange()
        {
            UpdateLimit();
            var r = CurrentRender();
            grid.TileSize = new Size(r.Width, r.Height);
            grid.Relayout();
            grid.ShowTip();
           
            SaveSettings();
        }

        private void UpdateSizeLabel() => heightLabel.Text = "x " + RenderOptions.HeightFor((int)widthBox.Value);

        /// <summary>A short message after the title (what was saved), until the next one.</summary>
        private void Say(string message) => Text = Program.AppName + (string.IsNullOrEmpty(message) ? "" : " - " + message);

        private void SaveSettings()
        {
            if (loading) return;
            settings.Count = (int)countBox.Value;
            settings.Width = (int)widthBox.Value;
            settings.Weave = weaveBox.Checked;
            settings.Border = borderBox.Checked;
            settings.SymmetricOnly = symmetricBox.Checked;
            settings.Save();
        }

        private void OnTileClick(object sender, TileEventArgs e)
        {
            var tile = grid.Tiles[e.Index];
            if (e.Button != MouseButtons.Right)
                return;

            // Remix and Re-roll first; every device choice (adding, removing, the frame, copies with devices) in Devices.
            var menu = new ContextMenuStrip();
            menu.Items.Add("Remix (New Colors)", null, (s, a) => Remix(tile));
            menu.Items.Add("Re-roll This One", null, (s, a) =>
            {
                Remember(tile, "Re-roll");
                tile.Ribbon = generator.Generate(master.Next(), CurrentOptions());
                tile.Locked = false;
                grid.Invalidate();
                grid.ShowTip();
            });
            // Steps back one change at a time, back to the ribbon as it was generated, opened or pasted (Scott).
            var undo = menu.Items.Add(tile.History.Count > 0 ? "Undo " + tile.History[tile.History.Count - 1].What : "Undo", null, (s, a) => Undo(tile));
            undo.Enabled = tile.History.Count > 0;
            // An exact copy, after it, both locked (Scott): to try devices on one and keep the other.
            menu.Items.Add("Duplicate", null, (s, a) => Duplicate(tile));   // always offered (Scott): the copy takes an unlocked ribbon's place
            menu.Items.Add(new ToolStripSeparator());

            // Devices are added in ATM's Active Medals now (Scott), not here.
            menu.Items.Add(tile.Locked ? "Deselect" : "Select", null, (s, a) => { tile.Locked = !tile.Locked; grid.Invalidate(); });
            menu.Items.Add(new ToolStripSeparator());
            // The seed is the whole ribbon: any AMG rebuilds it from the seed alone (Paste Seed, Ctrl+V, or a file named AMG-<seed>.png).
            menu.Items.Add("Copy Seed", null, (s, a) => { try { Clipboard.SetText(RibbonCode.Encode(tile.Ribbon)); } catch (Exception) { } });
            var paste = menu.Items.Add("Paste Seed", null, (s, a) => PasteSeeds());
            paste.Enabled = SeedsInClipboard().Count > 0;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Copy Image", null, (s, a) =>
            {
                using (var bmp = RibbonRenderer.Render(tile.Ribbon, CurrentRender()))
                    Clipboard.SetImage(bmp);
            });
            menu.Items.Add("Save As...", null, (s, a) => SaveAs(tile.Ribbon));
            menu.Items.Add("Save Contact Sheets...", null, (s, a) => SaveSheets());
            Theme.Apply(menu, Font);
            menu.Closed += (s, a) => BeginInvoke(new Action(menu.Dispose));
            if (Form.ActiveForm != this)
                Activate();   // an inactive window spends the first click on a menu item on activating
            menu.Show(grid, e.Location);
        }

        /// <summary>
        /// The Devices menu (Scott): the device first, then its metal; each click adds one device at the end of the row, on
        /// its own (a gold star, a letter, then another gold star). Letters... and Numeral... open a box to type them in
        /// (letters a device each, a numeral one device, in figures or Roman numerals). Frame, by metal, goes round it all.
        /// `add` takes the devices to add.
        /// </summary>
        /// <summary>The most of one device the Devices menu adds at once.</summary>
        private const int MaxAtOnce = 5;

        internal static ToolStripMenuItem DeviceMenu(string title, Ribbon ribbon, Action<List<Device>> add, Action<Metal> frame)
        {
            var menu = new ToolStripMenuItem(title);
            var metals = new[] { Metal.Bronze, Metal.Silver, Metal.Gold };
            // Scott: each item shows its device: the type in gold (or its first metal), then each metal.
            void Pictured(ToolStripMenuItem parent)
            {
                if (parent.DropDown is ToolStripDropDownMenu dropDown)
                    dropDown.ImageScalingSize = DeviceArt.MenuPictureSize;
            }
            Pictured(menu);
            foreach (var (kind, label, allowed) in Device.Types)
            {
                // Text and Roman numerals are typed in; other devices come one to five at a time (Scott).
                bool typed = kind == DeviceKind.Letter || kind == DeviceKind.Roman;
                bool roman = kind == DeviceKind.Roman;
                Metal shown = allowed.Contains(Metal.Gold) ? Metal.Gold : allowed[0];
                var type = new ToolStripMenuItem(typed ? label + "..." : label,
                    DeviceArt.MenuPicture(new Device(kind, shown, roman ? 1 : 0)));
                Pictured(type);
                foreach (var metal in metals.Where(allowed.Contains))
                {
                    var m = metal;
                    var probe = new Device(kind, metal, roman ? 1 : 0);
                    var item = new ToolStripMenuItem(metal.ToString(), DeviceArt.MenuPicture(probe));
                    if (typed)
                        item.Click += (s, a) =>
                        {
                            var devices = DevicePrompt.Ask(Form.ActiveForm, m, roman, list =>
                            {
                                var row = ribbon.Devices.Concat(list).ToList();
                                return DeviceArt.Fits(row, ribbon.Frame.HasValue) ? DeviceArt.TextScale(row, ribbon.Frame.HasValue) : 0f;
                            });
                            if (devices != null)
                                add(devices);
                        };
                    else
                        for (int n = 1; n <= MaxAtOnce; n++)
                        {
                            int count = n;
                            var many = new ToolStripMenuItem(n == 1 ? "Add 1" : "Add " + n, null,
                                (s, a) => add(Enumerable.Range(0, count).Select(_ => probe).ToList()));
                            many.Enabled = ribbon.CanAdd(probe, n);
                            item.DropDownItems.Add(many);
                        }
                    item.Enabled = ribbon.CanAdd(probe, 1);
                    type.DropDownItems.Add(item);
                }
                type.Enabled = type.DropDownItems.Cast<ToolStripItem>().Any(i => i.Enabled);
                menu.DropDownItems.Add(type);
            }
            // A frame round the whole ribbon (one at a time: picking another metal changes it).
            var frameMenu = new ToolStripMenuItem("Frame", DeviceArt.FramePicture(Metal.Gold));
            Pictured(frameMenu);
            foreach (var metal in metals)
            {
                var m = metal;
                var item = (ToolStripMenuItem)frameMenu.DropDownItems.Add(metal.ToString(), DeviceArt.FramePicture(metal), (s, a) => frame(m));
                item.Checked = ribbon.Frame == m;
                item.Enabled = ribbon.Frame != m && ribbon.CanFrame;
            }
            frameMenu.Enabled = frameMenu.DropDownItems.Cast<ToolStripItem>().Any(i => i.Enabled);
            menu.DropDownItems.Add(frameMenu);
            menu.Enabled = menu.DropDownItems.Cast<ToolStripItem>().Any(i => i.Enabled);
            // The pictures go with the menu.
            var pictures = new List<Image>();
            void Collect(ToolStripMenuItem item)
            {
                if (item.Image != null) pictures.Add(item.Image);
                foreach (var child in item.DropDownItems.OfType<ToolStripMenuItem>()) Collect(child);
            }
            Collect(menu);
            menu.Disposed += (s, a) => { foreach (var p in pictures) p.Dispose(); };
            return menu;
        }

        /// <summary>
        /// An exact copy of the ribbon (Duplicate, Scott): the ribbon and the copy are both locked, the copy takes the place
        /// of an unlocked ribbon (the last one; Count grows only if every ribbon is locked), and the locked ribbons move to
        /// the front, in order, the copy right after its ribbon and the copies of it already made.
        /// </summary>
        private void Duplicate(Tile tile)
        {
            var tiles = grid.Tiles;
            int lastUnlocked = tiles.FindLastIndex(t => !t.Locked && t != tile);
            if (lastUnlocked < 0 && tiles.Count >= Limit)
            {
                Say($"all {tiles.Count:N0} ribbons are selected: deselect one to make room for the copy");
                return;
            }
            int seed = tile.Ribbon.Seed, at = tiles.IndexOf(tile);
            while (at + 1 < tiles.Count && tiles[at + 1].Ribbon.Seed == seed && tiles[at + 1].Ribbon.Copy > 0)
                at++;
            var copy = tile.Ribbon.Clone();
            copy.Copy = tiles.Where(t => t.Ribbon.Seed == seed).Max(t => t.Ribbon.Copy) + 1;
            tile.Locked = true;
            tiles.Insert(at + 1, new Tile { Ribbon = copy, Locked = true });
            if (lastUnlocked >= 0)
            {
                int gone = lastUnlocked > at ? lastUnlocked + 1 : lastUnlocked;   // past the inserted copy
                tiles[gone].Dispose();
                tiles.RemoveAt(gone);
            }
            var ordered = tiles.Where(t => t.Locked).Concat(tiles.Where(t => !t.Locked)).ToList();
            tiles.Clear();
            tiles.AddRange(ordered);
            if (tiles.Count != countBox.Value)
            {
                loading = true;
                countBox.Value = tiles.Count;
                loading = false;
            }
            AfterChange();
        }

        /// <summary>
        /// Opens medal pictures and puts their ribbons, read back into stripes (MedalReader), at the start of the grid,
        /// locked so Generate keeps them, ready to remix and add devices to. Count grows to hold them (up to MaxCount).
        /// </summary>
        private void OpenMedals()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Open medal pictures",
                Filter = "Pictures (*.png;*.bmp;*.gif;*.jpg)|*.png;*.bmp;*.gif;*.jpg;*.jpeg|All files (*.*)|*.*",
                Multiselect = true,
                AutoUpgradeEnabled = false,   // the classic dialog: the Vista one is very slow to open under Wine
            })
            {
                string medals = Path.Combine(Program.ToolDirectory, "Medals");
                dlg.InitialDirectory = Directory.Exists(settings.OpenFolder) ? settings.OpenFolder : Directory.Exists(medals) ? medals : Program.ToolDirectory;
                bool ok = dlg.ShowDialog(this) == DialogResult.OK;
                // Take the focus back from the dialog: left inactive (as Wine can leave it), the window spends the first
                // click on a right-click menu item on activating, and Remix had to be picked twice.
                Activate();
                grid.Focus();
                if (!ok) return;
                settings.OpenFolder = Path.GetDirectoryName(dlg.FileNames[0]);

                var opened = new List<Tile>();
                int failed = 0, room = int.MaxValue;   // opened pictures are selected, and the selected may pass 2,000 (Scott)
                using (new WaitCursor(this))
                    foreach (var file in dlg.FileNames.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    {
                        if (opened.Count >= room) break;
                        Ribbon r = null;
                        try { r = MedalReader.Read(file, StyleData.Instance); }
                        catch (Exception) { }
                        if (r == null) { failed++; continue; }
                        if (r.Seed == 0)
                            r.Seed = master.Next();   // a picture read from scratch; one AMG saved keeps its seed (and file name)
                        opened.Add(new Tile { Ribbon = r, Locked = true });
                    }
                InsertFirst(opened);
                int skipped = dlg.FileNames.Length - opened.Count - failed;
                Say($"opened {opened.Count:N0}" + (failed > 0 ? $", {failed:N0} with no ribbon found" : "")
                    + (skipped > 0 ? $", {skipped:N0} left out (at most {MaxCount:N0} ribbons)" : ""));
            }
        }

        /// <summary>New locked ribbons at the front of the grid; unlocked ones make room from the end past MaxCount.</summary>
        private void InsertFirst(List<Tile> added)
        {
            var tiles = grid.Tiles;
            tiles.InsertRange(0, added);
            for (int i = tiles.Count - 1; i >= 0 && tiles.Count > Limit; i--)
                if (!tiles[i].Locked) { tiles[i].Dispose(); tiles.RemoveAt(i); }
            loading = true;
            UpdateLimit();
            countBox.Value = Math.Max(countBox.Minimum, Math.Min(countBox.Maximum, tiles.Count));
            loading = false;
            AfterChange();
        }

        /// <summary>The seeds in the clipboard's text (separated by spaces, commas or lines; file names AMG-&lt;seed&gt;.png too).</summary>
        private static List<Ribbon> SeedsInClipboard()
        {
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
            catch (Exception) { }
            if (string.IsNullOrWhiteSpace(text))
                return new List<Ribbon>();
            var found = new List<Ribbon>();
            foreach (var t in text.Split(new[] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                // Whatever is in the clipboard, a word that isn't a seed is only skipped: it must never break the menu.
                try { var r = RibbonCode.FromText(t, StyleData.Instance); if (r != null) found.Add(r); }
                catch (Exception) { }
            }
            return found;
        }

        /// <summary>Adds the ribbons whose seeds are in the clipboard, locked, at the front (Scott: rebuild a medal from its seed alone).</summary>
        private void PasteSeeds()
        {
            var ribbons = SeedsInClipboard();
            if (ribbons.Count == 0) { Say("no seed in the clipboard"); return; }
            int room = int.MaxValue;
            var added = ribbons.Take(room).Select(r => { r.Seed = master.Next(); return new Tile { Ribbon = r, Locked = true }; }).ToList();
            InsertFirst(added);
            Say($"added {added.Count:N0} from seed" + (added.Count == 1 ? "" : "s") + (ribbons.Count > added.Count ? $", {ribbons.Count - added.Count:N0} left out (at most {MaxCount:N0} ribbons)" : ""));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) && !countBox.Focused && !widthBox.Focused)
            {
                PasteSeeds();
                return true;
            }
            if (keyData == (Keys.Control | Keys.A) && !countBox.Focused && !widthBox.Focused)
            {
                foreach (var t in grid.Tiles) t.Locked = true;   // Scott: Ctrl+A selects every ribbon
                grid.Invalidate();
                grid.ShowTip();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// New colors for the ribbon (right-click Remix, or double-click). Tried again with fresh dice until it succeeds
        /// (Scott). Only a ribbon with more colors than the palette has can never succeed, so the tries stop after a while
        /// for that. It gets a new seed, so its file name is its own. Undo brings the old colors back.
        /// </summary>
        private void Remix(Tile tile)
        {
            Ribbon r = null;
            using (new WaitCursor(this))
                for (int attempt = 0; r == null && attempt < 1000; attempt++)
                    r = generator.Remix(tile.Ribbon, new Random(master.Next()));
            if (r == null) { Say("that ribbon has more colors than can be given new ones"); return; }
            Remember(tile, "Remix");
            r.Seed = master.Next();
            r.Copy = 0;
            tile.Ribbon = r;
            grid.Invalidate();
            grid.ShowTip();
        }

        /// <summary>Keeps the ribbon as it is now, before a change, for Undo.</summary>
        private static void Remember(Tile tile, string what) => tile.History.Add((tile.Ribbon.Clone(), tile.Locked, what));

        /// <summary>A change to the ribbon's devices or frame, which Undo can take back.</summary>
        private void Edit(Tile tile, string what, Action<Ribbon> change)
        {
            Remember(tile, what);
            change(tile.Ribbon);
            Changed(tile);
        }

        /// <summary>The ribbon as it was before its last change (and locked or not as it was then).</summary>
        private void Undo(Tile tile)
        {
            if (tile.History.Count == 0)
                return;
            var last = tile.History[tile.History.Count - 1];
            tile.History.RemoveAt(tile.History.Count - 1);
            tile.Ribbon = last.Ribbon;
            tile.Locked = last.Locked;
            grid.Invalidate();
            grid.ShowTip();
        }

        /// <summary>A ribbon's devices changed: draw it again.</summary>
        private void Changed(Tile tile)
        {
            tile.Forget();
            grid.Invalidate();
            grid.ShowTip();
        }

        /// <summary>Every ribbon in the grid on contact sheets (Exporter.SaveSheets), as many as it takes.</summary>
        private void SaveSheets()
        {
            var ribbons = grid.Tiles.Select(t => t.Ribbon).ToList();
            using (var dlg = new SaveFileDialog { Title = $"Save {ribbons.Count:N0} ribbons on contact sheets", Filter = "PNG picture (*.png)|*.png", FileName = "AMG Contact Sheet.png" })
            {
                dlg.InitialDirectory = Directory.Exists(Program.MedalsDirectory) ? Program.MedalsDirectory : Program.DataDirectory;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                settings.SaveFolder = Path.GetDirectoryName(dlg.FileName);
                SaveSettings();
                try
                {
                    List<string> files;
                    using (new WaitCursor(this))
                        files = Exporter.SaveSheets(ribbons, dlg.FileName, CurrentRender(), Theme.Background);
                    Say(files.Count == 1 ? $"saved a contact sheet of {ribbons.Count:N0} ribbons as {Path.GetFileName(files[0])}"
                        : $"saved {files.Count} contact sheets of {ribbons.Count:N0} ribbons in {settings.SaveFolder}");
                }
                catch (Exception ex) { Error("Could not save the contact sheets", ex); }
            }
        }

        private void SaveAs(Ribbon r)
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "PNG image (*.png)|*.png",
                AddExtension = true,
                AutoUpgradeEnabled = false,   // the classic dialog: the Vista one is very slow to open under Wine (Scott)
            })
            {
                dlg.InitialDirectory = Directory.Exists(Program.MedalsDirectory) ? Program.MedalsDirectory : Program.DataDirectory;
                // Scott: Medal-<md5 of the file>.png (the seed is kept inside the PNG).
                dlg.FileName = Exporter.Md5Name(Exporter.Bytes(r, CurrentRender()));
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string file = dlg.FileName;
                    if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        file += ".png";
                    Exporter.SaveOne(r, file, CurrentRender());
                    Say("saved " + file);
                }
                catch (Exception ex) { Error("Could not save " + dlg.FileName, ex); }
            }
        }

        private void Save(List<Ribbon> ribbons, string which)
        {
            if (ribbons.Count == 0)
            {
                MessageBox.Show(this, "No ribbons are selected. Click a ribbon to select it.", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // Always into ATM\Extra Graphics\Medals (Scott), named Medal-<md5 of the file>.png (Scott), with the ribbon
            // kept in each; the same picture saved again has the same name.
            string folder = Program.MedalsDirectory;
            try
            {
                int done = 0;
                using (new WaitCursor(this))
                {
                    foreach (var chunk in Chunks(ribbons, 250))
                    {
                        Exporter.Save(chunk, folder, CurrentRender());
                        done += chunk.Count;
                        Say($"saving... {done:N0} of {ribbons.Count:N0}");
                        Application.DoEvents();
                    }
                }
                Say($"saved {done:N0} {which} ribbons in {folder}");
            }
            catch (Exception ex) { Error("Could not save the ribbons in " + folder, ex); }
        }

        private static IEnumerable<List<T>> Chunks<T>(List<T> list, int size)
        {
            for (int i = 0; i < list.Count; i += size)
                yield return list.GetRange(i, Math.Min(size, list.Count - i));
        }

        private void Error(string what, Exception ex) =>
            MessageBox.Show(this, what + ".\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);

        private sealed class WaitCursor : IDisposable
        {
            private readonly Control c;
            public WaitCursor(Control c) { this.c = c; c.Cursor = Cursors.WaitCursor; }
            public void Dispose() => c.Cursor = Cursors.Default;
        }
    }
}
