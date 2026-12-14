using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AuroraThemeManager
{
    public partial class Settings
    {
        #region Medal awards (Medals tab)

        private ImageTab medalTab;
        private List<MedalCondition> medalConditions = new List<MedalCondition>();
        private HashSet<int> medalConditionIds = new HashSet<int>();
        private MedalSet medals = new MedalSet();
        private MedalSet medalDefaults = new MedalSet();
        private string copiedRibbon;
        /// <summary>The game's medals, while Active Medals are linked to them (Read Medals from Game); else empty.</summary>
        private List<MedalSet.GameMedal> gameMedals = new List<MedalSet.GameMedal>();
        /// <summary>Game ribbon files already OK'd to change though other game medals share them: asked once each (Scott).</summary>
        private readonly HashSet<string> sharedFilesOkd = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether Active Medals are the game's own medals, so a new ribbon swaps picture files (Scott).</summary>
        private bool GameLinked => MedalGameLink.Length > 0;

        private MedalConditionList medalList;
        private TextBox txtMedalName, txtMedalAbbreviation;
        private NumericUpDown numMedalPoints;
        private CheckBox chkMedalMultiple;
        private Button btnMedalReset;
        private Label lblMedalDetails;
        private Panel medalDetails;
        private bool showingMedalDetails;

        /// <summary>
        /// Splits the Medals tab: medal conditions and their details on the left, the ribbons on the
        /// right.  Returns the control to put in the page in place of the grid.
        /// </summary>
        private Control BuildMedalAwards(ImageTab tab)
        {
            medalTab = tab;
            bool fromDatabase;
            medalConditions = MedalSet.LoadConditions(out fromDatabase);
            medalConditionIds = new HashSet<int>(medalConditions.Select(c => c.Id));

            Button import = BarButton("Import CSV...", 100);
            Button export = BarButton("Export CSV...", 100);
            tips.SetToolTip(import, "Load medals from a CSV exported by Aurora's Medals window (or by ATM).");
            tips.SetToolTip(export, "Save the medals as a CSV to load with Import in Aurora's Medals window.");
            import.Click += (s, e) => ImportMedals();
            export.Click += (s, e) => ExportMedals();
            Button fromGame = BarButton("Read Medals from Game", 100);
            tips.SetToolTip(fromGame, "Show your game's medals. A new ribbon for one swaps the two picture files, so the game "
                + "shows it with no database edit or CSV import.");
            fromGame.Click += (s, e) => ReadMedalsFromGame();
            Button genNames = BarButton("Generate Names", 100);
            tips.SetToolTip(genNames, "Give the medals made-up names and abbreviations to suit each, grander for higher steps. "
                + "Asks whether to replace names already set. Export CSV takes them to Aurora.");
            genNames.Click += (s, e) => GenerateMedalNames();

            medalList = new MedalConditionList
            {
                Dock = DockStyle.Fill,
                BackColor = DesignBackground,
                ForeColor = DesignText,
                RibbonFolder = tab.Folder.Directory,
                IsProblem = path => !File.Exists(path) || Placeholders.Is(path),
            };
            medalList.SelectionChanged += MedalSelectionChanged;
            medalList.RibbonDropped += (c, file) =>
            {
                var targets = medalList.IsSelected(c) ? medalList.SelectedConditions : new List<MedalCondition> { c };
                string name = IsFavorite(file) ? CopyFavorite(file) : Path.GetFileName(file);
                if (name != null)
                    SetRibbon(targets, name);
            };
            // Scott: double-clicking a medal gives its ribbon new colors.
            medalList.RowDoubleClicked += c => RedrawRibbons(null, new List<MedalCondition> { c }, "Randomize Colors", RemixRibbon);
            medalList.RowMenu += ShowMedalMenu;
            medalList.HeadingMenu += ShowMedalHeadingMenu;

            medalDetails = BuildMedalDetails();

            // The four buttons along the bottom, under the selected medal's details, sharing the full width.
            // Two rows (Scott): Read Medals from Game and Generate Names, then Import CSV and Export CSV at the bottom.
            var csvBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 2 * import.Height + 3 + 6, ColumnCount = 2, RowCount = 2, BackColor = DesignBackground,
                Padding = new Padding(0, 6, 0, 0), Margin = Padding.Empty,
            };
            csvBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            csvBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            csvBar.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            csvBar.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            import.Dock = export.Dock = fromGame.Dock = genNames.Dock = DockStyle.Fill;
            fromGame.Margin = new Padding(0, 0, 3, 3);
            genNames.Margin = new Padding(3, 0, 0, 3);
            import.Margin = new Padding(0, 0, 3, 0);
            export.Margin = new Padding(3, 0, 0, 0);
            csvBar.Controls.Add(fromGame, 0, 0);
            csvBar.Controls.Add(genNames, 1, 0);
            csvBar.Controls.Add(import, 0, 1);
            csvBar.Controls.Add(export, 1, 1);

            var left = new Panel { Dock = DockStyle.Fill, BackColor = DesignBackground };
            // The list in whole medal rows, so the last one never shows cut off; what is left over goes above the details.
            medalList.Dock = DockStyle.Top;
            void FitList(object sender, EventArgs e)
            {
                int room = left.ClientSize.Height - medalDetails.Height - csvBar.Height;
                int rows = Math.Max(1, room / medalList.RowHeight);
                medalList.Height = rows * medalList.RowHeight;
            }
            left.Resize += FitList;
            medalList.RowHeightChanged += FitList;
            // Docked last-added first: the CSV buttons at the very bottom, the details above them, the list in what is left.
            left.Controls.Add(medalList);
            left.Controls.Add(medalDetails);
            left.Controls.Add(csvBar);

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = DesignBackground,
                SplitterWidth = 6,
                FixedPanel = FixedPanel.Panel1,
                TabStop = false,
            };
            split.Panel1.BackColor = DesignBackground;
            split.Panel2.BackColor = DesignBackground;
            // Each side in its own titled frame, as the Saved Themes group above.
            GroupBox Frame(string title, Control body)
            {
                var box = new GroupBox
                {
                    Text = title, Dock = DockStyle.Fill, ForeColor = Color.White, BackColor = DesignBackground,
                    Padding = new Padding(6, 4, 6, 6),
                };
                body.Dock = DockStyle.Fill;
                box.Controls.Add(body);
                return box;
            }
            split.Panel1.Controls.Add(Frame("Active Medals", left));
            split.Panel2.Controls.Add(Frame("Available Medals", tab.Grid));
            // Size once the page has a real width; SplitContainer throws on limits wider than itself.
            bool sized = false;
            split.SizeChanged += (s, e) =>
            {
                if (sized || split.Width < 600)
                    return;
                sized = true;
                split.SplitterDistance = Math.Min(430, split.Width / 2);
                split.Panel1MinSize = 260;
                split.Panel2MinSize = 200;
            };

            // The grid marks the selected medal's ribbon, says which medals use each, and hands ribbons out.
            tab.Grid.AllowFileDrag = true;
            tab.Grid.IsMarked = f => !IsFavorite(f) && SelectedMedalRibbons().Contains(Path.GetFileName(f));
            Func<string, string> tipFor = tab.Grid.TipFor;
            tab.Grid.TipFor = f =>
            {
                string name = Path.GetFileName(f);
                if (IsFavorite(f))
                    return "Favorite: " + name + "\nGiven to a medal, a copy goes into Aurora's Medals folder.";
                List<string> users = medals.All.Where(a => string.Equals(a.FileName, name, StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                string text = tipFor(f);
                if (users.Count > 0)
                    text += "\nUsed for: " + string.Join(", ", users.Take(6)) + (users.Count > 6 ? " and " + (users.Count - 6) + " more" : "");
                return text;
            };
            // Scott: double-clicking a ribbon gives it new colors; changes can be made here as in Active Medals.
            tab.Grid.FileDoubleClicked += f =>
            {
                if (!IsFavorite(f))
                    RedrawRibbons(new List<string> { Path.GetFileName(f) }, null, "Randomize Colors", RemixRibbon);
            };
            tab.Grid.FileMenu += ShowAvailableMenu;

            LoadWorkingMedals();
            LoadGameLink();
            DedupeExtraMedals();
            medalList.SetItems(medalConditions, id => medals.Get(id));
            MedalSelectionChanged();
            return split;
        }

        private Panel BuildMedalDetails()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 92,
                BackColor = DesignBackground,
                Padding = new Padding(0, 6, 0, 0),
            };
            lblMedalDetails = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Top,
                Height = 18,
                ForeColor = DesignText,
                BackColor = DesignBackground,
                Text = "Select a medal to change it.",
                AutoEllipsis = true,
            };

            Label Caption(string text)
            {
                return new Label { Text = text, AutoSize = true, ForeColor = DesignText, BackColor = DesignBackground, Margin = new Padding(0, 6, 4, 0) };
            }

            txtMedalName = new TextBox { Width = 210, BackColor = DesignPanel, ForeColor = DesignText, Margin = new Padding(0, 3, 10, 3) };
            txtMedalAbbreviation = new TextBox { Width = 50, MaxLength = 6, BackColor = DesignPanel, ForeColor = DesignText, Margin = new Padding(0, 3, 0, 3) };
            numMedalPoints = new NumericUpDown
            {
                Width = 80, Minimum = 0, Maximum = 1000000, BackColor = DesignPanel, ForeColor = DesignText,
                Margin = new Padding(0, 3, 10, 3),
            };
            chkMedalMultiple = new CheckBox
            {
                Text = "Multiple Awards", AutoSize = true, ForeColor = DesignText, BackColor = DesignBackground,
                Margin = new Padding(0, 5, 10, 3),
            };
            btnMedalReset = BarButton("Reset to Default", 120);

            var row1 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, WrapContents = false, BackColor = DesignBackground };
            row1.Controls.Add(Caption("Name"));
            row1.Controls.Add(txtMedalName);
            row1.Controls.Add(Caption("Abbreviation"));
            row1.Controls.Add(txtMedalAbbreviation);
            var row2 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, WrapContents = false, BackColor = DesignBackground };
            row2.Controls.Add(Caption("Points"));
            row2.Controls.Add(numMedalPoints);
            row2.Controls.Add(chkMedalMultiple);
            row2.Controls.Add(btnMedalReset);

            // Docked Top: added last is shown first.
            panel.Controls.Add(row2);
            panel.Controls.Add(row1);
            panel.Controls.Add(lblMedalDetails);

            tips.SetToolTip(txtMedalName, "The medal's name.  Commas are left out, as Aurora's CSV can't hold them.");
            tips.SetToolTip(txtMedalAbbreviation, "Short name shown with the commander's medals.");
            tips.SetToolTip(numMedalPoints, "Points towards promotion; Aurora also lists medals by points.");
            tips.SetToolTip(chkMedalMultiple, "The medal can be awarded to the same commander more than once.");
            tips.SetToolTip(btnMedalReset, "Put the selected medals back as they are in Aurora's medals.csv.");

            txtMedalName.TextChanged += (s, e) => EditMedal(a => a.Name = MedalSet.Clean(txtMedalName.Text));
            txtMedalAbbreviation.TextChanged += (s, e) => EditMedal(a => a.Abbreviation = MedalSet.Clean(txtMedalAbbreviation.Text));
            numMedalPoints.ValueChanged += (s, e) => EditMedal(a => a.Points = (int)numMedalPoints.Value);
            chkMedalMultiple.CheckedChanged += (s, e) => EditMedal(a => a.Multiple = chkMedalMultiple.Checked);
            btnMedalReset.Click += (s, e) => ResetMedals(medalList.SelectedConditions);
            return panel;
        }

        #region Medal Generator

        /// <summary>
        /// The Medal Generator (Scott: an options window, not a window of its own): makes the ribbons asked for straight into
        /// Aurora's Medals folder. Asks whether to overwrite existing medals: Yes puts them in place of pictures no medal uses
        /// (here or in the saved game), lowest number first, the rest as new medals; No adds them all as new medals (any
        /// placeholders first, as Add Image does). Overwritten pictures can be undone one by one.
        /// </summary>
        private void OpenMedalGenerator(ImageTab tab)
        {
            var settings = AuroraMedalGenerator.Settings.Load();
            try
            {
                AuroraMedalGenerator.Theme.Load();
                if (!AuroraMedalGenerator.GenerateOptions.Ask(this, settings))
                    return;
            }
            catch (Exception ex)
            {
                Log.Error("Medal Generator: " + ex);
                MessageBox.Show(this, "The Medal Generator could not run:\n" + ex.Message, "Medal Generator", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Pictures no medal uses, here or in the saved game, that new ribbons may take the place of.
            var unused = new List<string>();
            try
            {
                HashSet<string> used = SavedPictures.Read(tab.Folder);
                used.UnionWith(medals.All.Where(a => a.FileName.Length > 0).Select(a => a.FileName));
                unused = tab.Folder.Images().Where(f => !Placeholders.Is(f) && !used.Contains(Path.GetFileName(f)))
                    .OrderBy(f => Path.GetFileNameWithoutExtension(f), NaturalOrder.Instance).ToList();
            }
            catch (Exception ex)
            {
                Log.Error("Medal Generator: the saved games can't be read, so no medal is overwritten: " + ex.Message);
            }
            bool overwrite = false;
            if (unused.Count > 0)
            {
                DialogResult answer = MessageBox.Show(this, "Overwrite existing medals?\n\nYes: the new ribbons replace the " + unused.Count
                    + " pictures no medal uses (here or in the saved game), lowest numbers first; any more are added as new medals.\n\n"
                    + "No: all " + settings.Count + " are added as new medals.", "Medal Generator",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer == DialogResult.Cancel)
                    return;
                overwrite = answer == DialogResult.Yes;
            }

            var failures = new List<string>();
            var step = new RibbonStep { What = "Generate" };
            var temps = new List<string>();
            int replaced = 0, added = 0;
            Cursor = Cursors.WaitCursor;
            try
            {
                var data = AuroraMedalGenerator.StyleData.Instance;
                var generator = new AuroraMedalGenerator.Generator(data);
                var options = new AuroraMedalGenerator.GeneratorOptions
                {
                    SymmetricOnly = settings.SymmetricOnly, Diagonals = settings.Diagonals, Horizontals = settings.Horizontals,
                    Dashes = settings.Dashes,
                };
                var render = new AuroraMedalGenerator.RenderOptions { Width = settings.Width, Weave = settings.Weave, Border = settings.Border };
                var dice = new Random();
                for (int i = 0; i < settings.Count; i++)
                {
                    var ribbon = AuroraMedalGenerator.RibbonCode.Canonical(generator.Generate(dice.Next(), options), data);
                    byte[] png = AuroraMedalGenerator.Exporter.Bytes(ribbon, render);
                    if (overwrite && replaced < unused.Count)
                    {
                        WriteRibbon(step, unused[replaced], png);
                        replaced++;
                        continue;
                    }
                    // Not a number, so Import gives it ATM's numbering.
                    string temp = Path.Combine(Path.GetTempPath(), "ATM-generated-" + Guid.NewGuid().ToString("N") + ".png");
                    File.WriteAllBytes(temp, png);
                    temps.Add(temp);
                }
                if (temps.Count > 0)
                    added = tab.Folder.Import(temps, failures).Count;
                Log.Info("Medal Generator: " + replaced + " medals overwritten, " + added + " added (" + options + ", " + settings.Width + " wide)");
            }
            catch (Exception ex)
            {
                failures.Add(ex.Message);
                Log.Error("Medal Generator: " + ex);
            }
            finally
            {
                foreach (string t in temps)
                    try { File.Delete(t); } catch (IOException) { }
                Cursor = Cursors.Default;
            }
            FinishStep(step, "Generate", failures);
            if (step.Files.Count == 0)
                RibbonPicturesChanged();
        }

        #endregion

        #region Changing ribbons (both panels)

        // Scott: remixing, re-rolling and devices overwrite the medal's picture in Aurora's Medals folder, and each can be
        // undone on its own (Scott: per medal, not in order across medals; every medal has its own picture): each picture's
        // earlier versions, newest last, with what changed it. Kept while ATM runs.
        private readonly Dictionary<string, List<KeyValuePair<string, byte[]>>> ribbonUndo =
            new Dictionary<string, List<KeyValuePair<string, byte[]>>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// One change to the ribbons as it is made: the pictures as they were before it (each goes to its own picture's undo
        /// history when the change is done) and the medals' ribbon files as they were.
        /// </summary>
        private sealed class RibbonStep
        {
            public string What;
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<int, string> Medals = new Dictionary<int, string>();
            /// <summary>What a file's Undo is called, where it differs from What (a swap names the other file).</summary>
            public readonly Dictionary<string, string> FileWhat = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>Keeps the picture as it is now, the first time this step touches it.</summary>
            public void KeepFile(string path)
            {
                string name = Path.GetFileName(path);
                if (!Files.ContainsKey(name))
                    Files[name] = File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
        }

        private static readonly Random ribbonDice = new Random();

        /// <summary>The ribbon files of these medals, each once, in order.</summary>
        private List<string> RibbonFilesOf(IEnumerable<MedalCondition> conditions)
        {
            return conditions.Select(c => medals.Get(c.Id)).Where(a => a != null && a.FileName.Length > 0)
                .Select(a => a.FileName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Randomize Colors, Re-roll Ribbon, Devices, Set as Favorite and Undo for these ribbon files (names in Aurora's Medals
        /// folder), on a right-click menu of either panel. `owners`: the medals the change is for (Active Medals), each
        /// given its own copy of a ribbon it shares first, so only they change (Scott); null from Available Medals, where the
        /// ribbon pictures themselves change.
        /// </summary>
        private void AddRibbonEdits(ToolStrip menu, List<string> files, List<MedalCondition> owners)
        {
            string many = files.Count > 1 ? " (" + files.Count + " Ribbons)" : "";
            menu.Items.Add("Randomize Colors" + many, null, (s, e) => RedrawRibbons(files, owners, "Randomize Colors", RemixRibbon));
            menu.Items.Add("Re-roll Ribbon" + many, null, (s, e) => RedrawRibbons(files, owners, "Re-roll Ribbon", RerollRibbon));
            menu.Items.Add(DeviceMenu(files, owners));
            // Scott: ribbons not yet in ATM\Extra Graphics\Medals can be saved there.
            List<string> unsaved = files.Where(f => !InFavorites(Path.Combine(medalTab.Folder.Directory, f))).ToList();
            if (unsaved.Count > 0)
                menu.Items.Add("Set as Favorite" + (unsaved.Count > 1 ? " (" + unsaved.Count + " Ribbons)" : ""), null,
                    (s, e) => SetAsFavorite(unsaved));
            // The last change to any ribbon, whichever it was (Scott).
            List<string> undoable = files.Where(f => ribbonUndo.ContainsKey(f) && ribbonUndo[f].Count > 0).ToList();
            List<string> whats = undoable.Select(f => ribbonUndo[f].Last().Key).Distinct().ToList();
            string label = undoable.Count == 0 ? "Undo"
                : "Undo " + (whats.Count == 1 ? whats[0] : "Last Change") + (undoable.Count > 1 ? " (" + undoable.Count + " Ribbons)" : "");
            ToolStripItem undo = menu.Items.Add(label, null, (s, e) => UndoRibbons(undoable));
            undo.Enabled = undoable.Count > 0;
        }

        /// <summary>
        /// The Devices menu (Scott: moved here from the generator): each device, then its metal, adding one at the end of the
        /// row; a frame by metal; then taking them off. Applied to every ribbon given; the first one's frame is ticked.
        /// </summary>
        private ToolStripMenuItem DeviceMenu(List<string> files, List<MedalCondition> owners)
        {
            string path = files.Count > 0 ? Path.Combine(medalTab.Folder.Directory, files[0]) : null;
            AuroraMedalGenerator.Ribbon ribbon = null;
            try
            {
                if (path != null && File.Exists(path) && !Placeholders.Is(path))
                    ribbon = AuroraMedalGenerator.Decorator.Read(path);
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read the ribbon in " + path + ": " + ex.Message);
            }
            if (ribbon == null)
                return new ToolStripMenuItem("Devices") { Enabled = false };
            // Each device added on its own, at the end of the row (Scott).
            var menu = AuroraMedalGenerator.MainForm.DeviceMenu("Devices", ribbon,
                list => ChangeDevices(files, owners, "Add " + (list.Count == 1 ? list[0].Name : list.Count + " letters"),
                    r => r.Devices.AddRange(list)),
                m => ChangeDevices(files, owners, "Frame", r => r.Frame = m));
            menu.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem last = menu.DropDownItems.Add("Remove Last Device", null, (s, e) => ChangeDevices(files, owners, "Remove Device",
                r => { if (r.Devices.Count > 0) r.Devices.RemoveAt(r.Devices.Count - 1); }));
            ToolStripItem all = menu.DropDownItems.Add("Remove All Devices", null, (s, e) => ChangeDevices(files, owners, "Remove All Devices",
                r => { r.Devices.Clear(); r.Frame = null; }));
            last.Enabled = ribbon.Devices.Count > 0;
            // Scott: no Remove Frame; Remove All Devices takes the frame off too.
            all.Enabled = last.Enabled || ribbon.Frame.HasValue;
            menu.Enabled = true;
            return menu;
        }

        /// <summary>The same stripes in new colors (the generator's Remix), devices and frame kept; null if it can't.</summary>
        private static AuroraMedalGenerator.Ribbon RemixRibbon(AuroraMedalGenerator.Ribbon r)
        {
            var generator = new AuroraMedalGenerator.Generator(AuroraMedalGenerator.StyleData.Instance);
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                AuroraMedalGenerator.Ribbon remixed = generator.Remix(r, new Random(ribbonDice.Next()));
                if (remixed != null)
                {
                    remixed.Seed = ribbonDice.Next();
                    remixed.Copy = 0;
                    return remixed;
                }
            }
            return null;
        }

        /// <summary>A new ribbon from the generator (its Symmetric setting), with this one's devices and frame if they fit.</summary>
        private static AuroraMedalGenerator.Ribbon RerollRibbon(AuroraMedalGenerator.Ribbon r)
        {
            var settings = AuroraMedalGenerator.Settings.Load();
            var fresh = new AuroraMedalGenerator.Generator(AuroraMedalGenerator.StyleData.Instance)
                .Generate(ribbonDice.Next(), new AuroraMedalGenerator.GeneratorOptions { SymmetricOnly = settings.SymmetricOnly });
            if (r.Devices.Any(d => d.Kind == AuroraMedalGenerator.DeviceKind.Unknown))
                return fresh;   // a device this version can't draw on another ribbon
            fresh.Devices.AddRange(r.Devices);
            fresh.Frame = r.Frame;
            return AuroraMedalGenerator.RibbonCode.Canonical(fresh, AuroraMedalGenerator.StyleData.Instance);
        }

        /// <summary>A picture's width for drawing a ribbon into it: its own, within the generator's 100-120.</summary>
        private static int RibbonWidth(byte[] png)
        {
            using (var stream = new MemoryStream(png))
            using (var img = Image.FromStream(stream))
                return Math.Max(100, Math.Min(120, img.Width));
        }

        /// <summary>
        /// Randomize Colors and Re-roll Ribbon (Scott): the picture in Aurora's Medals folder is drawn again whole, in place,
        /// so every medal using it changes. An AMG ribbon as kept; any other picture read from its pixels.
        /// </summary>
        private void RedrawRibbons(List<string> files, List<MedalCondition> owners, string what, Func<AuroraMedalGenerator.Ribbon, AuroraMedalGenerator.Ribbon> change)
        {
            string folder = medalTab.Folder.Directory;
            var failures = new List<string>();
            var settings = AuroraMedalGenerator.Settings.Load();
            var step = new RibbonStep { What = what };
            Cursor = Cursors.WaitCursor;
            try
            {
                if (owners != null)
                    files = GameLinked ? GameFilesFor(owners, what) : OwnCopies(step, owners, failures);
                if (files == null)
                    return;
                foreach (string name in files)
                {
                    string path = Path.Combine(folder, name);
                    try
                    {
                        AuroraMedalGenerator.Ribbon was = File.Exists(path) && !Placeholders.Is(path) ? AuroraMedalGenerator.Decorator.ReadWhole(path) : null;
                        if (was == null)
                        {
                            failures.Add(name + ": no ribbon found in it");
                            continue;
                        }
                        AuroraMedalGenerator.Ribbon now = change(was.Clone());
                        if (now == null)
                        {
                            failures.Add(name + ": its ribbon has more colors than can be given new ones");
                            continue;
                        }
                        now = AuroraMedalGenerator.RibbonCode.Canonical(now, AuroraMedalGenerator.StyleData.Instance);
                        byte[] png = AuroraMedalGenerator.Exporter.Bytes(now, new AuroraMedalGenerator.RenderOptions
                            { Width = RibbonWidth(File.ReadAllBytes(path)), Weave = settings.Weave, Border = settings.Border });
                        WriteRibbon(step, path, png);
                        Log.Info("Medals: " + what + ": " + name);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(name + ": " + ex.Message);
                        Log.Error("Medals: " + what + " failed for " + path + ": " + ex);
                    }
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            FinishStep(step, what, failures);
        }

        /// <summary>
        /// Adds or removes devices or the frame (Scott), on the picture itself: from Active Medals, each medal's own copy
        /// (made first if it shares its ribbon). An AMG ribbon is drawn again with its devices; any other picture keeps its
        /// pixels with the devices over it (the plain picture kept in its metadata and written back byte for byte when the
        /// last device comes off).
        /// </summary>
        private void ChangeDevices(List<string> files, List<MedalCondition> owners, string what, Action<AuroraMedalGenerator.Ribbon> change)
        {
            string folder = medalTab.Folder.Directory;
            var failures = new List<string>();
            var step = new RibbonStep { What = what };
            Cursor = Cursors.WaitCursor;
            try
            {
                if (owners != null)
                    files = GameLinked ? GameFilesFor(owners, what) : OwnCopies(step, owners, failures);
                if (files == null)
                    return;
                files = WithMedalCopies(files);
                foreach (string name in files)
                {
                    string path = Path.Combine(folder, name);
                    try
                    {
                        AuroraMedalGenerator.Ribbon was = File.Exists(path) && !Placeholders.Is(path) ? AuroraMedalGenerator.Decorator.Read(path) : null;
                        if (was == null)
                        {
                            failures.Add(name + ": no ribbon found in it");
                            continue;
                        }
                        AuroraMedalGenerator.Ribbon now = was.Clone();
                        change(now);
                        if (now.MetalSignature() == was.MetalSignature())
                            continue;
                        if (!AuroraMedalGenerator.DeviceArt.Fits(now.Devices, now.Frame.HasValue))
                        {
                            failures.Add(name + ": the devices don't fit on its ribbon");
                            continue;
                        }
                        now = AuroraMedalGenerator.RibbonCode.Canonical(now, AuroraMedalGenerator.StyleData.Instance);
                        byte[] png = now.Base != null && now.Devices.Count == 0 && !now.Frame.HasValue
                            ? now.Base   // back to the picture as it was
                            : AuroraMedalGenerator.Decorator.Draw(now, RibbonWidth(File.ReadAllBytes(path)));
                        WriteRibbon(step, path, png);
                        Log.Info("Medals: " + what + ": " + name);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(name + ": " + ex.Message);
                        Log.Error("Medals: " + what + " failed for " + path + ": " + ex);
                    }
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            FinishStep(step, what, failures);
        }

        /// <summary>
        /// What a medal picture shows, to find copies of it: the AMG ribbon's code (devices and frame included), or for any
        /// other picture its plain pixels' MD5 and the devices over them. Null if no ribbon is found.
        /// </summary>
        private static string RibbonKey(string path)
        {
            try
            {
                if (!File.Exists(path) || Placeholders.Is(path))
                    return null;
                AuroraMedalGenerator.Ribbon r = AuroraMedalGenerator.Decorator.Read(path);
                if (r == null)
                    return null;
                if (r.Base != null)
                    return AuroraMedalGenerator.Exporter.Md5Name(r.Base) + "|" + r.MetalSignature();
                return AuroraMedalGenerator.RibbonCode.Encode(AuroraMedalGenerator.RibbonCode.Canonical(r, AuroraMedalGenerator.StyleData.Instance));
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read the ribbon in " + path + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// The pictures and, with them, the medals' own copies of the same ribbon (Scott: adding a device to an Available
        /// Medal a medal uses a copy of gives that medal's copy the device, rather than giving it another picture).
        /// </summary>
        private List<string> WithMedalCopies(List<string> files)
        {
            string folder = medalTab.Folder.Directory;
            var keys = new HashSet<string>(files.Select(f => RibbonKey(Path.Combine(folder, f))).Where(k => k != null));
            var result = new List<string>(files);
            if (keys.Count == 0)
                return result;
            var used = medalConditions.Select(c => medals.Get(c.Id)?.FileName).Where(f => !string.IsNullOrEmpty(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(f => !result.Contains(f, StringComparer.OrdinalIgnoreCase));
            foreach (string f in used.ToList())
                if (keys.Contains(RibbonKey(Path.Combine(folder, f)) ?? ""))
                {
                    result.Add(f);
                    Log.Info("Medals: " + f + " is a medal's copy of the same ribbon; changing it too");
                }
            return result;
        }

        private bool UsesFile(int conditionId, string name)
        {
            MedalAward a = medals.Get(conditionId);
            return a != null && string.Equals(a.FileName, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Gives the medals this ribbon file, keeping what they had for Undo.</summary>
        private void Reassign(RibbonStep step, IEnumerable<MedalCondition> conditions, string file)
        {
            List<MedalCondition> list = conditions.ToList();
            foreach (MedalCondition c in list)
                if (!step.Medals.ContainsKey(c.Id))
                    step.Medals[c.Id] = medals.Get(c.Id)?.FileName;
            SetMedalFile(list, file);
        }

        /// <summary>
        /// While linked to the game (Scott): these medals' own files, changed in place so the game keeps its file names (no
        /// copies). Asks first if another game medal shares one of them; null if not to go ahead.
        /// </summary>
        private List<string> GameFilesFor(List<MedalCondition> owners, string what)
        {
            List<string> files = RibbonFilesOf(owners);
            var mine = new HashSet<int>(owners.Select(c => c.Id));
            // Asked once per ribbon file (Scott), whatever the change.
            var sharing = gameMedals.Where(m => files.Contains(m.FileName, StringComparer.OrdinalIgnoreCase) && !m.Conditions.All(mine.Contains)
                && !sharedFilesOkd.Contains(m.FileName)).ToList();
            var also = sharing.Select(m => m.Name + " (" + m.FileName + ")").Distinct().ToList();
            if (also.Count > 0 && MessageBox.Show(this, "These game medals share the ribbon file, so they change too:\n\n" + Lines(also)
                    + "\n\n" + what + " anyway?", what, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return null;
            sharedFilesOkd.UnionWith(sharing.Select(m => m.FileName));
            return files;
        }

        /// <summary>
        /// Makes sure each of these medals has a ribbon picture no other medal uses (Scott: so each can be changed on its own):
        /// a medal sharing its picture gets a copy of it, except one of them keeps the picture when every medal using it is
        /// among these. Returns the medals' ribbon files, each once.
        /// </summary>
        private List<string> OwnCopies(RibbonStep step, List<MedalCondition> owners, List<string> failures)
        {
            foreach (var group in owners.Where(c => medals.Get(c.Id) != null && medals.Get(c.Id).FileName.Length > 0)
                .GroupBy(c => medals.Get(c.Id).FileName, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var mine = new HashSet<int>(group.Select(c => c.Id));
                bool othersUseIt = medalConditions.Any(c => !mine.Contains(c.Id) && UsesFile(c.Id, group.Key));
                foreach (MedalCondition c in group.Skip(othersUseIt ? 0 : 1).ToList())
                {
                    string copy = CopyMedalFile(group.Key, step, failures);
                    if (copy != null)
                        Reassign(step, new[] { c }, copy);
                }
            }
            return RibbonFilesOf(owners);
        }

        /// <summary>
        /// A copy of a picture in Aurora's Medals folder, added as Add Image would (ATM's numbering); returns its name, or null.
        /// The step (if any) keeps it as made by it, and any placeholder the copy took the place of.
        /// </summary>
        private string CopyMedalFile(string name, RibbonStep step, List<string> failures)
        {
            string folder = medalTab.Folder.Directory;
            string source = Path.Combine(folder, name);
            if (!File.Exists(source))
                return null;
            string temp = Path.Combine(Path.GetTempPath(), "ATM-copy-" + Guid.NewGuid().ToString("N") + Path.GetExtension(name));
            try
            {
                File.Copy(source, temp);
                var failed = new List<string>();
                string copy = medalTab.Folder.Import(new List<string> { temp }, failed).FirstOrDefault();
                failures?.AddRange(failed);
                // Undo takes the copy back to the picture it was copied from, not to whatever had its name before.
                if (copy != null && step != null)
                    step.Files[copy] = File.ReadAllBytes(Path.Combine(folder, copy));
                if (copy != null)
                    Log.Info("Medals: copied " + name + " as " + copy);
                return copy;
            }
            catch (Exception ex)
            {
                failures?.Add(name + ": could not copy it: " + ex.Message);
                Log.Error("Medals: could not copy " + source + ": " + ex);
                return null;
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { }
            }
        }

        /// <summary>Gives each PLACEHOLDER picture in Aurora's Medals folder a generated ribbon (Scott), keeping its name.</summary>
        private void ReplaceMedalPlaceholders()
        {
            try
            {
                foreach (string f in medalTab.Folder.Images().Where(f => Path.GetExtension(f).Equals(".png", StringComparison.OrdinalIgnoreCase) && Placeholders.Is(f)))
                {
                    int width;
                    using (var stream = new MemoryStream(File.ReadAllBytes(f)))
                    using (var img = Image.FromStream(stream))
                        width = img.Width;
                    File.WriteAllBytes(f, ImageFolder.GeneratedMedal(width));
                    Log.Info("Medals: the placeholder " + Path.GetFileName(f) + " is now a generated ribbon");
                }
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not replace the placeholders: " + ex.Message);
            }
        }

        // ---- Favorites (Scott) --------------------------------------------------------------------------------------------

        /// <summary>ATM\Extra Graphics\Medals\Favorites: ribbons kept to use again, shown first in Available Medals.</summary>
        internal static string FavoritesDirectory => Path.Combine(AuroraMedalGenerator.Program.MedalsDirectory, "Favorites");

        private static bool IsFavorite(string path)
        {
            try
            {
                return path != null && string.Equals(Path.GetFullPath(Path.GetDirectoryName(path)).TrimEnd('\\', '/'),
                    Path.GetFullPath(FavoritesDirectory).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>The favorite medals' pictures, in name order.</summary>
        private static List<string> FavoriteFiles()
        {
            try
            {
                if (!Directory.Exists(FavoritesDirectory))
                    return new List<string>();
                return Directory.GetFiles(FavoritesDirectory)
                    .Where(f => new[] { ".png", ".bmp", ".jpg", ".jpeg", ".gif" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f => Path.GetFileNameWithoutExtension(f), NaturalOrder.Instance).ToList();
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not list the favorites: " + ex.Message);
                return new List<string>();
            }
        }

        /// <summary>
        /// Whether the favorites have this picture (the same pixels). A missing picture or a placeholder counts as there
        /// (nothing to keep).
        /// </summary>
        private static bool InFavorites(string path)
        {
            if (!File.Exists(path) || Placeholders.Is(path))
                return true;
            string look = PixelHash(path);
            return look == null || FavoriteFiles().Any(f => PixelHash(f) == look);
        }

        /// <summary>Set as Favorite (Scott): copies the ribbons into Favorites as they are, named Medal-&lt;md5&gt;.png.</summary>
        private void SetAsFavorite(List<string> files)
        {
            var failures = new List<string>();
            foreach (string name in files)
            {
                try
                {
                    byte[] png = File.ReadAllBytes(Path.Combine(medalTab.Folder.Directory, name));
                    string to = AuroraMedalGenerator.Exporter.SaveNamed(png, FavoritesDirectory);
                    Log.Info("Medals: " + name + " set as a favorite, " + to);
                }
                catch (Exception ex)
                {
                    failures.Add(name + ": " + ex.Message);
                }
            }
            RibbonPicturesChanged();
            if (failures.Count > 0)
                MessageBox.Show(this, "Not set as favorites:\n\n" + Lines(failures), "Set as Favorite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>
        /// A copy of a favorite in Aurora's Medals folder, with ATM's numbering, for a medal to use (Scott); its name, or null
        /// (having said why).
        /// </summary>
        private string CopyFavorite(string path)
        {
            var failures = new List<string>();
            string copy = null;
            try
            {
                copy = medalTab.Folder.Import(new List<string> { path }, failures).FirstOrDefault();
                if (copy != null)
                    Log.Info("Medals: favorite " + Path.GetFileName(path) + " copied in as " + copy);
            }
            catch (Exception ex)
            {
                failures.Add(Path.GetFileName(path) + ": " + ex.Message);
            }
            if (copy == null)
                MessageBox.Show(this, "Could not copy the favorite into the Medals folder:\n\n" + Lines(failures), "Favorites",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return copy;
        }

        /// <summary>
        /// Remove from Favorites (Scott): each one copied into Aurora's Medals folder if no picture there looks the same,
        /// then deleted from Favorites.
        /// </summary>
        private void RemoveFromFavorites(List<string> favorites)
        {
            var failures = new List<string>();
            var aurora = new HashSet<string>(medalTab.Folder.Images().Where(f => !Placeholders.Is(f)).Select(PixelHash).Where(h => h != null));
            foreach (string f in favorites)
            {
                try
                {
                    string look = PixelHash(f);
                    if (look == null || !aurora.Contains(look))
                    {
                        var failed = new List<string>();
                        string copy = medalTab.Folder.Import(new List<string> { f }, failed).FirstOrDefault();
                        if (copy == null)
                        {
                            failures.Add(Path.GetFileName(f) + ": not copied, so kept: " + string.Join("; ", failed));
                            continue;
                        }
                        if (look != null)
                            aurora.Add(look);
                        Log.Info("Medals: favorite " + Path.GetFileName(f) + " copied in as " + copy);
                    }
                    File.Delete(f);
                    Log.Info("Medals: removed " + Path.GetFileName(f) + " from the favorites");
                }
                catch (Exception ex)
                {
                    failures.Add(Path.GetFileName(f) + ": " + ex.Message);
                }
            }
            RibbonPicturesChanged();
            if (failures.Count > 0)
                MessageBox.Show(this, "Not removed:\n\n" + Lines(failures), "Remove from Favorites", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>The right-click menu of favorites in Available Medals: give one to the selected medals, or remove them.</summary>
        private void ShowFavoriteMenu(string file, Point at)
        {
            List<string> favorites = medalTab.Grid.SelectedFiles.Where(IsFavorite).ToList();
            if (!favorites.Contains(file, StringComparer.OrdinalIgnoreCase))
                favorites = new List<string> { file };
            var menu = ThemedMenu();
            List<MedalCondition> targets = medalList.SelectedConditions;
            ToolStripItem use = menu.Items.Add("Use for " + (targets.Count == 1 ? "Selected Medal" : targets.Count + " Selected Medals"), null, (s, e) =>
            {
                string copy = CopyFavorite(file);
                if (copy != null)
                {
                    SetRibbon(targets, copy);
                    RibbonPicturesChanged();
                }
            });
            use.Enabled = targets.Count > 0;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Remove from Favorites" + (favorites.Count > 1 ? " (" + favorites.Count + " Ribbons)" : ""), null,
                (s, e) => RemoveFromFavorites(favorites));
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(medalTab.Grid, at);
        }

        /// <summary>Writes a medal's picture (kept first for Undo) and keeps its Decorated copy in step.</summary>
        private void WriteRibbon(RibbonStep step, string path, byte[] png)
        {
            step.KeepFile(path);
            byte[] old = File.Exists(path) ? File.ReadAllBytes(path) : null;
            File.WriteAllBytes(path, png);
            SyncDecorated(old, path);
        }

        /// <summary>
        /// Keeps ATM\Extra Graphics\Medals\Decorated in step with a medal picture that changed (Scott): a picture with devices
        /// or a frame has a copy there, named Medal-&lt;md5&gt;.png; the copy of what it was before goes (unless another medal
        /// picture is still exactly that), so taking the last device off removes it.
        /// </summary>
        private void SyncDecorated(byte[] old, string path)
        {
            try
            {
                string dir = AuroraMedalGenerator.Program.DecoratedDirectory;
                string folder = medalTab.Folder.Directory;
                if (old != null)
                {
                    string was = Path.Combine(dir, AuroraMedalGenerator.Exporter.Md5Name(old));
                    if (File.Exists(was) && !Directory.GetFiles(folder, "*.png").Any(f =>
                        !string.Equals(f, path, StringComparison.OrdinalIgnoreCase) && new FileInfo(f).Length == old.Length && File.ReadAllBytes(f).SequenceEqual(old)))
                        File.Delete(was);
                }
                if (!File.Exists(path))
                    return;
                AuroraMedalGenerator.Ribbon r = AuroraMedalGenerator.Decorator.Read(path);
                if (r != null && (r.Devices.Count > 0 || r.Frame.HasValue))
                    AuroraMedalGenerator.Exporter.SaveNamed(File.ReadAllBytes(path), dir);
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not keep the Decorated copy of " + path + ": " + ex.Message);
            }
        }

        /// <summary>Keeps a step that changed anything for Undo, shows the changes, and says what couldn't be done.</summary>
        private void FinishStep(RibbonStep step, string what, List<string> failures)
        {
            if (step.Files.Count > 0 || step.Medals.Count > 0)
            {
                string folder = medalTab.Folder.Directory;
                foreach (KeyValuePair<string, byte[]> f in step.Files)
                {
                    // Only pictures the change actually altered.
                    string path = Path.Combine(folder, f.Key);
                    if (f.Value == null || (File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(f.Value)))
                        continue;
                    List<KeyValuePair<string, byte[]>> history;
                    if (!ribbonUndo.TryGetValue(f.Key, out history))
                        ribbonUndo[f.Key] = history = new List<KeyValuePair<string, byte[]>>();
                    string named;
                    history.Add(new KeyValuePair<string, byte[]>(step.FileWhat.TryGetValue(f.Key, out named) ? named : step.What, f.Value));
                }
                RibbonPicturesChanged();
            }
            if (failures.Count > 0)
                MessageBox.Show(this, "Not changed:\n\n" + Lines(failures), what, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>Puts each of these pictures back as it was before its own last change (Scott: each medal on its own).</summary>
        private void UndoRibbons(List<string> files)
        {
            var failures = new List<string>();
            // A swap is undone as a pair: the other file goes back too (else the two would show one picture).
            files = files.ToList();
            for (int i = 0; i < files.Count; i++)
            {
                List<KeyValuePair<string, byte[]>> h, other;
                if (!ribbonUndo.TryGetValue(files[i], out h) || h.Count == 0 || !h.Last().Key.StartsWith(SwapWith, StringComparison.Ordinal))
                    continue;
                string partner = h.Last().Key.Substring(SwapWith.Length);
                if (!files.Contains(partner, StringComparer.OrdinalIgnoreCase) && ribbonUndo.TryGetValue(partner, out other)
                        && other.Count > 0 && other.Last().Key == SwapWith + files[i])
                    files.Add(partner);
            }
            foreach (string name in files)
            {
                List<KeyValuePair<string, byte[]>> history;
                if (!ribbonUndo.TryGetValue(name, out history) || history.Count == 0)
                    continue;
                string path = Path.Combine(medalTab.Folder.Directory, name);
                try
                {
                    byte[] old = File.Exists(path) ? File.ReadAllBytes(path) : null;
                    File.WriteAllBytes(path, history.Last().Value);
                    SyncDecorated(old, path);
                    Log.Info("Medals: undid " + history.Last().Key + " on " + name);
                    history.RemoveAt(history.Count - 1);
                }
                catch (Exception ex)
                {
                    failures.Add(name + ": " + ex.Message);
                }
            }
            RibbonPicturesChanged();
            if (failures.Count > 0)
                MessageBox.Show(this, "Not undone:\n\n" + Lines(failures), "Undo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---- De-duplicating (Scott) ------------------------------------------------------------------------------------

        /// <summary>
        /// Groups of pictures that look the same, pixel for pixel (two or more each), ignoring placeholders. Pixels, not file
        /// bytes (Scott: a copy with its devices taken off again is the same ribbon, though its kept data differs).
        /// </summary>
        /// <remarks>Pixels only for Aurora's numbered Medals folder: in Extra Graphics different awards share a look (Navy and
        /// Marine Corps China Service), and their names matter, so there only identical files are duplicates.</remarks>
        private static List<List<string>> SameFiles(IEnumerable<string> files, bool byPixels = true)
        {
            var byLook = new Dictionary<string, List<string>>();
            foreach (string f in files.Where(f => !Placeholders.Is(f)))
            {
                string look = byPixels ? PixelHash(f) : ByteHash(f);
                if (look == null)
                    continue;
                List<string> list;
                if (!byLook.TryGetValue(look, out list))
                    byLook[look] = list = new List<string>();
                list.Add(f);
            }
            return byLook.Values.Where(l => l.Count > 1).ToList();
        }

        private static string ByteHash(string path)
        {
            try
            {
                using (var md5 = System.Security.Cryptography.MD5.Create())
                    return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path)));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static readonly Dictionary<string, KeyValuePair<string, string>> pixelHashes =
            new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>An MD5 of a picture's size and pixels (kept while the file is unchanged); null if it can't be read.</summary>
        private static string PixelHash(string path)
        {
            try
            {
                var info = new FileInfo(path);
                string stamp = info.Length + "|" + info.LastWriteTimeUtc.Ticks;
                KeyValuePair<string, string> known;
                if (pixelHashes.TryGetValue(path, out known) && known.Key == stamp)
                    return known.Value;
                string hash;
                using (var stream = new MemoryStream(File.ReadAllBytes(path)))
                using (var img = Image.FromStream(stream))
                using (var bmp = new Bitmap(img.Width, img.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                    }
                    var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    var pixels = new byte[data.Stride * data.Height];
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                    bmp.UnlockBits(data);
                    using (var md5 = System.Security.Cryptography.MD5.Create())
                        hash = bmp.Width + "x" + bmp.Height + ":" + BitConverter.ToString(md5.ComputeHash(pixels));
                }
                pixelHashes[path] = new KeyValuePair<string, string>(stamp, hash);
                return hash;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Removes unused duplicate pictures from Aurora's Medals folder (Scott): among pictures that look the same, those no
        /// medal here and no saved game uses go; if none of them is used, the first by number stays. Pictures in use are
        /// never removed (each medal may have its own copy). Nothing goes if the saved games can't be read.
        /// </summary>
        private void DedupeAvailableMedals()
        {
            if (medals == null || medalTab == null)
                return;
            try
            {
                var groups = SameFiles(medalTab.Folder.Images());
                if (groups.Count == 0)
                    return;
                HashSet<string> used;
                try
                {
                    used = SavedPictures.Read(medalTab.Folder);
                }
                catch (Exception ex)
                {
                    Log.Error("Medals: not removing duplicates, the saved games can't be read: " + ex.Message);
                    return;
                }
                used.UnionWith(medals.All.Where(a => a.FileName.Length > 0).Select(a => a.FileName));
                foreach (List<string> group in groups)
                {
                    var ordered = group.OrderBy(f => Path.GetFileNameWithoutExtension(f), NaturalOrder.Instance).ToList();
                    bool anyUsed = ordered.Any(f => used.Contains(Path.GetFileName(f)));
                    foreach (string f in ordered.Skip(anyUsed ? 0 : 1).Where(f => !used.Contains(Path.GetFileName(f))))
                    {
                        File.Delete(f);
                        ribbonUndo.Remove(Path.GetFileName(f));
                        Log.Info("Medals: removed " + Path.GetFileName(f) + ", an unused duplicate of "
                            + Path.GetFileName(ordered.First(o => o != f && File.Exists(o))));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not remove duplicates: " + ex.Message);
            }
        }

        /// <summary>
        /// Removes duplicate pictures in each folder under ATM\Extra Graphics\Medals (Scott), each folder on its own: of
        /// identical files the one named Medal-&lt;md5&gt;.png stays (else the first by name).
        /// </summary>
        internal static void DedupeExtraMedals()
        {
            string root = AuroraMedalGenerator.Program.MedalsDirectory;
            if (!Directory.Exists(root))
                return;
            IEnumerable<string> dirs;
            try
            {
                dirs = new[] { root }.Concat(Directory.GetDirectories(root, "*", SearchOption.AllDirectories)).ToList();
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not remove duplicates in " + root + ": " + ex.Message);
                return;
            }
            // Each folder, and each set of duplicates, on its own: one unreadable file stops only its own set.
            foreach (string dir in dirs)
            {
                List<List<string>> groups;
                try
                {
                    var pictures = Directory.GetFiles(dir).Where(f => new[] { ".png", ".bmp", ".jpg", ".jpeg", ".gif" }
                        .Contains(Path.GetExtension(f).ToLowerInvariant()));
                    groups = SameFiles(pictures, false).ToList();
                }
                catch (Exception ex)
                {
                    Log.Error("Medals: could not remove duplicates in " + dir + ": " + ex.Message);
                    continue;
                }
                foreach (List<string> group in groups)
                {
                    try
                    {
                        string keep = group.FirstOrDefault(f => string.Equals(Path.GetFileName(f),
                            AuroraMedalGenerator.Exporter.Md5Name(File.ReadAllBytes(f)), StringComparison.OrdinalIgnoreCase))
                            ?? group.OrderBy(f => Path.GetFileNameWithoutExtension(f), NaturalOrder.Instance).First();
                        foreach (string f in group.Where(f => f != keep))
                        {
                            File.Delete(f);
                            Log.Info("Medals: removed " + f + ", a duplicate of " + Path.GetFileName(keep));
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Medals: could not remove duplicates of " + Path.GetFileName(group[0]) + " in " + dir + ": " + ex.Message);
                    }
                }
            }
        }

        /// <summary>Shows pictures changed in place: the grid's thumbnails (cached by content) and the medal list's ribbons.</summary>
        private void RibbonPicturesChanged()
        {
            List<string> selected = medalTab.Grid.SelectedFiles.Select(Path.GetFileName).ToList();
            LoadImageTab(medalTab);
            SelectImages(medalTab, selected);
            MedalFolderChanged();
        }

        /// <summary>The Available Medals right-click menu: use the ribbon for the selected medals, and change it.</summary>
        private void ShowAvailableMenu(string file, Point at)
        {
            if (IsFavorite(file))
            {
                ShowFavoriteMenu(file, at);
                return;
            }
            List<string> files = medalTab.Grid.SelectedFiles.Where(f => !IsFavorite(f)).Select(Path.GetFileName).ToList();
            if (!files.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase))
                files = new List<string> { Path.GetFileName(file) };
            var menu = ThemedMenu();
            List<MedalCondition> targets = medalList.SelectedConditions;
            // Scott: Go to Medal selects the medal(s) using this ribbon in Active Medals, as clicking them there would.
            List<MedalCondition> users = medalList.ShownConditions.Where(c => UsesFile(c.Id, Path.GetFileName(file))).ToList();
            if (users.Count > 0)
            {
                menu.Items.Add(users.Count == 1 ? "Go to Medal" : "Go to " + users.Count + " Medals", null, (s, e) =>
                {
                    medalList.Select(users, false);
                    medalList.ShowCondition(users[0]);
                    medalList.Focus();
                });
            }
            ToolStripItem use = menu.Items.Add("Use for " + (targets.Count == 1 ? "Selected Medal" : targets.Count + " Selected Medals"), null,
                (s, e) => SetRibbon(targets, Path.GetFileName(file)));
            use.Enabled = targets.Count > 0;
            menu.Items.Add(new ToolStripSeparator());
            AddRibbonEdits(menu, files, null);
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(medalTab.Grid, at);
        }

        #endregion

        #region Working set

        private void LoadWorkingMedals()
        {
            medalDefaults = MedalSet.Defaults(medalConditions, medalTab.Folder.Directory);
            string path = MedalSet.WorkingPath;
            try
            {
                if (File.Exists(path))
                {
                    int skipped;
                    medals = MedalSet.Read(path, out skipped);
                    FillMissingMedals();
                    return;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read " + path + ": " + ex.Message);
            }
            medals = medalDefaults.Clone();
        }

        /// <summary>The medals here become those in `read` (known conditions only), the rest defaults; returns how many were filled.</summary>
        private int TakeMedals(MedalSet read)
        {
            medals = new MedalSet();
            foreach (MedalCondition c in medalConditions)
            {
                MedalAward a = read.Get(c.Id);
                if (a != null)
                    medals.Set(a);
            }
            return FillMissingMedals();
        }

        // Conditions with no medal get the default one.
        private int FillMissingMedals()
        {
            int filled = 0;
            foreach (MedalCondition c in medalConditions)
            {
                if (medals.Get(c.Id) != null)
                    continue;
                medals.Set(DefaultMedal(c));
                filled++;
            }
            return filled;
        }

        private MedalAward DefaultMedal(MedalCondition c)
        {
            MedalAward award = medalDefaults.Get(c.Id);
            return award != null ? award.Clone() : MedalSet.Generated(c);
        }

        private void SaveWorkingMedals()
        {
            try
            {
                medals.Write(MedalSet.WorkingPath, null);
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not save " + MedalSet.WorkingPath + ": " + ex.Message);
            }
        }

        private void MedalsChanged()
        {
            SaveWorkingMedals();
            medalList.RefreshMedals();
            medalTab.Grid.Invalidate();
            ShowMedalDetails();
        }

        /// <summary>Called after the Medals folder is reloaded.</summary>
        private void MedalFolderChanged()
        {
            if (medalList == null)
                return;
            medalList.ReloadRibbons();
            medalTab.Grid.Invalidate();
        }

        #endregion

        #region Selection and details

        private HashSet<string> SelectedMedalRibbons()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (medalList == null)
                return names;
            foreach (MedalCondition c in medalList.SelectedConditions)
            {
                MedalAward a = medals.Get(c.Id);
                if (a != null && a.FileName.Length > 0)
                    names.Add(a.FileName);
            }
            return names;
        }

        private void MedalSelectionChanged()
        {
            ShowMedalDetails();
            medalTab.Grid.Invalidate();
            List<MedalCondition> chosen = medalList.SelectedConditions;
            if (chosen.Count == 1)
            {
                MedalAward a = medals.Get(chosen[0].Id);
                if (a != null)
                    medalTab.Grid.ShowFile(a.FileName);
            }
        }

        private void ShowMedalDetails()
        {
            List<MedalCondition> chosen = medalList.SelectedConditions;
            MedalAward award = chosen.Count == 1 ? medals.Get(chosen[0].Id) : null;
            showingMedalDetails = true;
            try
            {
                bool one = award != null;
                txtMedalName.Enabled = txtMedalAbbreviation.Enabled = numMedalPoints.Enabled = chkMedalMultiple.Enabled = one;
                btnMedalReset.Enabled = chosen.Count > 0;
                if (one)
                {
                    lblMedalDetails.Text = chosen[0].Description;
                    if (txtMedalName.Text != award.Name)
                        txtMedalName.Text = award.Name;
                    if (txtMedalAbbreviation.Text != award.Abbreviation)
                        txtMedalAbbreviation.Text = award.Abbreviation;
                    numMedalPoints.Value = Math.Max(numMedalPoints.Minimum, Math.Min(numMedalPoints.Maximum, award.Points));
                    chkMedalMultiple.Checked = award.Multiple;
                }
                else
                {
                    lblMedalDetails.Text = chosen.Count > 1
                        ? chosen.Count + " medals selected: pick a ribbon to use for all of them."
                        : "Select a medal, then drag a ribbon onto it.";
                    txtMedalName.Text = txtMedalAbbreviation.Text = "";
                    numMedalPoints.Value = 0;
                    chkMedalMultiple.Checked = false;
                }
            }
            finally
            {
                showingMedalDetails = false;
            }
        }

        private void EditMedal(Action<MedalAward> change)
        {
            if (showingMedalDetails)
                return;
            List<MedalCondition> chosen = medalList.SelectedConditions;
            if (chosen.Count != 1)
                return;
            MedalAward award = medals.Get(chosen[0].Id);
            if (award == null)
                return;
            change(award);
            SaveWorkingMedals();
            medalList.RefreshMedals();
        }

        #endregion

        #region Changing medals

        /// <summary>
        /// Gives the medals this ribbon, each its own picture (Scott: so each can be changed without the others): the first
        /// medal that needs it gets the picture itself if no other medal uses it, every other one a copy of it.
        /// </summary>
        private void SetRibbon(List<MedalCondition> conditions, string fileName)
        {
            if (conditions.Count == 0 || string.IsNullOrEmpty(fileName))
                return;
            if (GameLinked)
            {
                SwapRibbon(conditions, fileName);
                return;
            }
            var failures = new List<string>();
            List<MedalCondition> needing = conditions.Where(c => !UsesFile(c.Id, fileName)).ToList();
            bool taken = medalConditions.Any(c => UsesFile(c.Id, fileName));
            bool copied = false;
            foreach (MedalCondition c in needing)
            {
                if (!taken)
                {
                    SetMedalFile(new List<MedalCondition> { c }, fileName);
                    taken = true;
                    continue;
                }
                string copy = CopyMedalFile(fileName, null, failures);
                if (copy != null)
                {
                    SetMedalFile(new List<MedalCondition> { c }, copy);
                    copied = true;
                }
            }
            if (copied)
                RibbonPicturesChanged();
            if (failures.Count > 0)
                MessageBox.Show(this, "Not copied:\n\n" + Lines(failures), "Ribbons", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private const string SwapWith = "Swap with ";

        /// <summary>
        /// While Active Medals are linked to the game (Scott): a new ribbon swaps picture files, so each medal keeps the file
        /// name the game knows it by and shows the new ribbon. The first medal's file and the ribbon's file trade pictures
        /// (a game medal using the ribbon gets this one's old ribbon); any other medal's file gets a copy of the ribbon, its
        /// old picture kept as a new file. Asks first when another game medal would change too. Undo swaps back.
        /// </summary>
        private void SwapRibbon(List<MedalCondition> conditions, string ribbon)
        {
            string folder = medalTab.Folder.Directory;
            ribbon = ribbon.ToLowerInvariant();
            var targets = conditions.Where(c => medals.Get(c.Id) != null && medals.Get(c.Id).FileName.Length > 0
                && !UsesFile(c.Id, ribbon)).GroupBy(c => medals.Get(c.Id).FileName, StringComparer.OrdinalIgnoreCase).ToList();
            var unnamed = conditions.Where(c => medals.Get(c.Id) == null || medals.Get(c.Id).FileName.Length == 0).ToList();
            if (unnamed.Count > 0)
                SetMedalFile(unnamed, ribbon);
            if (targets.Count == 0 || !File.Exists(Path.Combine(folder, ribbon)))
                return;

            // Other game medals that change with these files.
            var mine = new HashSet<int>(conditions.Select(c => c.Id));
            var also = new List<string>();
            var sharedFiles = new List<string>();
            foreach (var group in targets)
                foreach (MedalSet.GameMedal m in gameMedals.Where(m => string.Equals(m.FileName, group.Key, StringComparison.OrdinalIgnoreCase)
                        && !m.Conditions.All(mine.Contains) && !sharedFilesOkd.Contains(m.FileName)))
                {
                    also.Add(m.Name + " (" + m.FileName + ", shares the file)");
                    sharedFiles.Add(m.FileName);
                }
            foreach (MedalSet.GameMedal m in gameMedals.Where(m => string.Equals(m.FileName, ribbon, StringComparison.OrdinalIgnoreCase)))
                also.Add(m.Name + " (" + m.FileName + ", gets " + medals.Get(targets[0].First().Id).Name + "'s old ribbon)");
            also = also.Distinct().ToList();
            if (also.Count > 0 && MessageBox.Show(this, "This also changes, in the game:\n\n" + Lines(also) + "\n\nSwap anyway?",
                    "Swap Ribbon", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            sharedFilesOkd.UnionWith(sharedFiles);

            var failures = new List<string>();
            var step = new RibbonStep { What = "Swap Ribbon" };
            Cursor = Cursors.WaitCursor;
            try
            {
                byte[] picture = File.ReadAllBytes(Path.Combine(folder, ribbon));
                for (int i = 0; i < targets.Count; i++)
                {
                    string mineFile = targets[i].Key;
                    string path = Path.Combine(folder, mineFile);
                    try
                    {
                        if (i == 0)
                        {
                            byte[] old = File.Exists(path) ? File.ReadAllBytes(path) : null;
                            WriteRibbon(step, path, picture);
                            if (old != null)
                                WriteRibbon(step, Path.Combine(folder, ribbon), old);
                            step.FileWhat[mineFile] = SwapWith + ribbon;
                            step.FileWhat[ribbon] = SwapWith + mineFile.ToLowerInvariant();
                            Log.Info("Medals: swapped " + mineFile + " and " + ribbon);
                        }
                        else
                        {
                            if (File.Exists(path) && !Placeholders.Is(path))
                                CopyMedalFile(mineFile, null, failures);   // its old picture kept, as a new file
                            WriteRibbon(step, path, picture);
                            Log.Info("Medals: " + mineFile + " given the ribbon of " + ribbon);
                        }
                    }
                    catch (Exception ex)
                    {
                        failures.Add(mineFile + ": " + ex.Message);
                        Log.Error("Medals: could not swap " + path + ": " + ex);
                    }
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            FinishStep(step, "Swap Ribbon", failures);
        }

        /// <summary>Sets the medals' ribbon file as it is, shared or not.</summary>
        private void SetMedalFile(List<MedalCondition> conditions, string fileName)
        {
            if (conditions.Count == 0 || string.IsNullOrEmpty(fileName))
                return;
            foreach (MedalCondition c in conditions)
            {
                MedalAward award = medals.Get(c.Id) ?? DefaultMedal(c);
                award.FileName = fileName.ToLowerInvariant();
                medals.Set(award);
            }
            MedalsChanged();
        }

        private void ResetMedals(IEnumerable<MedalCondition> conditions)
        {
            var list = conditions.ToList();
            foreach (MedalCondition c in list)
                medals.Set(DefaultMedal(c));
            if (list.Count >= medalConditions.Count)
                Unlink();
            MedalsChanged();
        }

        // Names and abbreviations before the last Generate Names or New Name (Scott: generated names, undoable).
        private Dictionary<int, KeyValuePair<string, string>> namesUndo;

        /// <summary>Generate Names: every medal, or (No) only those still named after their condition or not named.</summary>
        private void GenerateMedalNames()
        {
            DialogResult answer = MessageBox.Show(this, "Replace the names already set as well?\n\nYes: name every medal.\n"
                + "No: name only medals with no name, or still named after their condition.", "Generate Names",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel)
                return;
            var targets = medalConditions.Where(c =>
            {
                if (answer == DialogResult.Yes)
                    return true;
                MedalAward a = medals.Get(c.Id);
                return a != null && (a.Name.Length == 0 || a.Name == MedalSet.Clean(c.Description));
            }).ToList();
            if (targets.Count == 0)
            {
                MessageBox.Show(this, "Every medal already has a name of its own.", "Generate Names");
                return;
            }
            NameMedals(targets);
        }

        private void NameMedals(List<MedalCondition> targets)
        {
            namesUndo = new Dictionary<int, KeyValuePair<string, string>>();
            foreach (MedalCondition c in targets)
            {
                MedalAward a = medals.Get(c.Id);
                if (a != null)
                    namesUndo[c.Id] = new KeyValuePair<string, string>(a.Name, a.Abbreviation);
            }
            MedalNames.Name(targets, medalConditions, medals, Environment.TickCount);
            MedalsChanged();
        }

        private void UndoMedalNames()
        {
            if (namesUndo == null)
                return;
            foreach (var kv in namesUndo)
            {
                MedalAward a = medals.Get(kv.Key);
                if (a == null)
                    continue;
                a.Name = kv.Value.Key;
                a.Abbreviation = kv.Value.Value;
                medals.Set(a);
            }
            namesUndo = null;
            MedalsChanged();
        }

        private void ShowMedalMenu(MedalCondition c, Point at)
        {
            var menu = ThemedMenu();
            List<MedalCondition> targets = medalList.SelectedConditions;
            string onto = targets.Count > 1 ? " to " + targets.Count + " Selected Medals" : "";
            menu.Items.Add("Copy Ribbon", null, (s, e) =>
            {
                MedalAward a = medals.Get(c.Id);
                if (a != null && a.FileName.Length > 0)
                    copiedRibbon = a.FileName;
            });
            ToolStripItem paste = menu.Items.Add("Paste Ribbon" + onto, null, (s, e) => SetRibbon(targets, copiedRibbon));
            paste.Enabled = copiedRibbon != null;
            menu.Items.Add(new ToolStripSeparator());
            // Scott: new colors, a new ribbon, devices and Undo, changing the picture in place.
            AddRibbonEdits(menu, RibbonFilesOf(targets), targets);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("New Name" + (targets.Count > 1 ? "s for " + targets.Count + " Selected Medals" : ""), null,
                (s, e) => NameMedals(targets));
            ToolStripItem undoNames = menu.Items.Add("Undo Names", null, (s, e) => UndoMedalNames());
            undoNames.Enabled = namesUndo != null;
            menu.Items.Add("Reset" + (targets.Count > 1 ? " " + targets.Count + " Selected Medals" : "") + " to Default", null,
                (s, e) => ResetMedals(targets));
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(medalList, at);
        }

        private void ShowMedalHeadingMenu(string group, List<MedalCondition> rows, Point at)
        {
            var menu = ThemedMenu();
            menu.Items.Add("Select All " + group, null, (s, e) => medalList.Select(rows, false));
            menu.Items.Add("Add " + group + " to Selection", null, (s, e) => medalList.Select(rows, true));
            menu.Items.Add(new ToolStripSeparator());
            ToolStripItem paste = menu.Items.Add("Paste Ribbon to All " + group, null, (s, e) => SetRibbon(rows, copiedRibbon));
            paste.Enabled = copiedRibbon != null;
            menu.Items.Add("Reset All " + group + " to Default", null, (s, e) => ResetMedals(rows));
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(medalList, at);
        }

        #endregion

        #region The game's medals (Scott)

        /// <summary>
        /// Read Medals from Game: Active Medals become the medals the game has (read only from AuroraDB.db), and stay
        /// linked to it: a new ribbon then swaps the two picture files, so the game shows it under its own file name.
        /// </summary>
        private void ReadMedalsFromGame()
        {
            List<MedalSet.GameRace> races;
            try
            {
                races = MedalSet.GameRaces(MedalSet.GameDatabase);
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read the saved games: " + ex.Message);
                MessageBox.Show(this, "Could not read the saved games:\n" + ex.Message, "Read Medals from Game", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (races.Count == 0)
            {
                MessageBox.Show(this, "No player race in the saved games has medals.", "Read Medals from Game", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            MedalSet.GameRace race = races.Count == 1 ? races[0] : PickRace(races);
            if (race == null)
                return;
            if (MessageBox.Show(this, "Show the medals of " + race + " in Active Medals, in place of the medals here?\n\n"
                    + "A new ribbon for one swaps the two picture files in the Medals folder, so the game shows it at once "
                    + "(re-open Aurora's Medals window). Names and points reach the game only through Export CSV and Aurora's Import.", "Read Medals from Game",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            try
            {
                MedalSet read;
                List<MedalSet.GameMedal> list = MedalSet.GameMedals(MedalSet.GameDatabase, race.GameId, race.RaceId, out read);
                int filled = TakeMedals(read);
                gameMedals = list;
                sharedFilesOkd.Clear();   // OKs were for the previously linked race's files
                MedalGameLink = race.GameId.ToString(CultureInfo.InvariantCulture) + ":" + race.RaceId.ToString(CultureInfo.InvariantCulture);
                SaveSettings();
                MedalsChanged();
                int unlinked = list.Count(m => m.Conditions.Count == 0);
                Log.Info("Medals: read " + list.Count + " medals from " + race + (filled > 0 ? "; " + filled + " conditions have none" : ""));
                if (filled > 0 || unlinked > 0)
                    MessageBox.Show(this, "Read " + list.Count + " medals."
                        + (filled > 0 ? "\n\n" + filled + " medal conditions have no medal in the game; they show ATM's defaults." : "")
                        + (unlinked > 0 ? "\n\n" + unlinked + " medals in the game have no condition, so they can't be shown." : ""),
                        "Read Medals from Game", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read the game's medals: " + ex);
                MessageBox.Show(this, "Could not read the game's medals:\n" + ex.Message, "Read Medals from Game", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private MedalSet.GameRace PickRace(List<MedalSet.GameRace> races)
        {
            using (var dialog = new Form
            {
                Text = "Read Medals from Game", Size = new Size(380, 260), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            })
            {
                var list = new ListBox { Location = new Point(10, 10), Size = new Size(345, 160) };
                list.Items.AddRange(races.Cast<object>().ToArray());
                list.SelectedIndex = 0;
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(200, 180), Size = new Size(75, 25) };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(280, 180), Size = new Size(75, 25) };
                list.DoubleClick += (s, e) => dialog.DialogResult = DialogResult.OK;
                dialog.Controls.AddRange(new Control[] { list, ok, cancel });
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                return dialog.ShowDialog(this) == DialogResult.OK ? list.SelectedItem as MedalSet.GameRace : null;
            }
        }

        /// <summary>On start: the game's medals again if Active Medals are linked to them (for the swaps' warnings).</summary>
        private void LoadGameLink()
        {
            if (!GameLinked)
                return;
            try
            {
                string[] ids = MedalGameLink.Split(':');
                int game = int.Parse(ids[0], CultureInfo.InvariantCulture), race = int.Parse(ids[1], CultureInfo.InvariantCulture);
                MedalSet ignored;
                gameMedals = MedalSet.GameMedals(MedalSet.GameDatabase, game, race, out ignored);
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read the linked game's medals: " + ex.Message);
            }
        }

        /// <summary>Active Medals no longer the game's own (Import, Reset All).</summary>
        private void Unlink()
        {
            if (!GameLinked)
                return;
            MedalGameLink = "";
            SaveSettings();
            gameMedals = new List<MedalSet.GameMedal>();
            sharedFilesOkd.Clear();
            Log.Info("Medals: no longer linked to the game's medals");
        }

        #endregion

        #region Import and export

        private void ImportMedals()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Import Medals",
                Filter = "CSV file (*.csv)|*.csv|All files (*.*)|*.*",
                InitialDirectory = AuroraConfig.GameDirectory(),
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                try
                {
                    int skipped;
                    MedalSet read = MedalSet.Read(dialog.FileName, out skipped);
                    int known = medalConditions.Count(c => read.Get(c.Id) != null);
                    if (known == 0)
                    {
                        MessageBox.Show(this, "No medals for Aurora's medal conditions were found in " + Path.GetFileName(dialog.FileName)
                            + ".\n\nEach line should be: name, description, abbreviation, points, Y or N, ribbon file, condition IDs.",
                            "Import Medals", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    int filled = TakeMedals(read);
                    Unlink();
                    MedalsChanged();
                    Log.Info("Medals: imported " + known + " medals from " + dialog.FileName
                        + (filled > 0 ? "; " + filled + " not in the file use the defaults" : "")
                        + (skipped > 0 ? "; skipped " + skipped + " unreadable lines" : ""));
                    if (filled > 0 || skipped > 0)
                    {
                        string note = "Imported " + known + " medals.";
                        if (filled > 0)
                            note += "\n\n" + filled + " medal conditions were not in the file and use the defaults.";
                        if (skipped > 0)
                            note += "\n\n" + skipped + " lines could not be read, or name no medal condition, and were skipped.";
                        MessageBox.Show(this, note, "Import Medals", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Medals: could not import " + dialog.FileName + ": " + ex.Message);
                    MessageBox.Show(this, "Could not read " + dialog.FileName + ":\n" + ex.Message,
                        "Import Medals", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ExportMedals()
        {
            // Aurora stops importing at the first medal whose ribbon is missing.
            string folder = medalTab.Folder.Directory;
            List<string> missing = medalConditions
                .Select(c => medals.Get(c.Id))
                .Where(a => a != null && (a.FileName.Length == 0 || !File.Exists(Path.Combine(folder, a.FileName))))
                .Select(a => a.Name + (a.FileName.Length > 0 ? " (" + a.FileName + ")" : " (no ribbon)"))
                .ToList();
            if (missing.Count > 0)
            {
                string list = string.Join("\n", missing.Take(12)) + (missing.Count > 12 ? "\n... and " + (missing.Count - 12) + " more" : "");
                if (MessageBox.Show(this, "These medals' ribbons are not in the Medals folder, so Aurora can't import them:\n\n"
                        + list + "\n\nExport anyway?", "Export Medals",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }

            using (var dialog = new SaveFileDialog
            {
                Title = "Export Medals",
                Filter = "CSV file (*.csv)|*.csv|All files (*.*)|*.*",
                InitialDirectory = AuroraConfig.GameDirectory(),
                FileName = "Medals.csv",
                OverwritePrompt = true,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                try
                {
                    medals.Write(dialog.FileName, medalConditionIds);
                    int count = medals.All.Count(a => medalConditionIds.Contains(a.ConditionId));
                    Log.Info("Medals: exported " + count + " medals to " + dialog.FileName);
                    MessageBox.Show(this, "Saved " + count + " medals to " + dialog.FileName
                        + ".\n\nIn Aurora, open the Medals window, pick the race and click Import.  The medals are added to the race's own; "
                        + "medals it already has are not changed.",
                        "Export Medals", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    Log.Error("Medals: could not export " + dialog.FileName + ": " + ex.Message);
                    MessageBox.Show(this, "Could not save " + dialog.FileName + ":\n" + ex.Message,
                        "Export Medals", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        #endregion

        #endregion
    }
}
