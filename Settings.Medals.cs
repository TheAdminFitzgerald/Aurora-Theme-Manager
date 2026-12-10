using System;
using System.Collections.Generic;
using System.Drawing;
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

        private MedalConditionList medalList;
        private TextBox txtMedalName, txtMedalAbbreviation;
        private NumericUpDown numMedalPoints;
        private CheckBox chkMedalMultiple;
        private Button btnMedalReset, btnUseRibbon;
        private Label lblMedalDetails;
        private Panel medalDetails;
        private bool showingMedalDetails;

        /// <summary>
        /// Splits the Medals tab: medal conditions and their details on the left, the ribbons on the
        /// right.  Returns the control to put in the page in place of the grid.
        /// </summary>
        private Control BuildMedalAwards(ImageTab tab, FlowLayoutPanel bar)
        {
            medalTab = tab;
            bool fromDatabase;
            medalConditions = MedalSet.LoadConditions(out fromDatabase);
            medalConditionIds = new HashSet<int>(medalConditions.Select(c => c.Id));

            // Toolbar: a gap, then the medal buttons (Import and Export go along the bottom of the medal list's side).
            btnUseRibbon = BarButton("Use Ribbon", 90);
            Button start = BarButton("Start Over", 90);
            Button import = BarButton("Import Medals CSV...", 100);
            Button export = BarButton("Export Medals CSV...", 100);
            bar.Controls.Add(new Panel { Width = 1, Height = 24, Margin = new Padding(6, 3, 12, 3), BackColor = DesignButton });
            bar.Controls.Add(btnUseRibbon);
            bar.Controls.Add(start);
            tips.SetToolTip(btnUseRibbon, "Use the selected ribbon for the selected medals.\nOr double-click a ribbon, or drag it onto a medal.");
            tips.SetToolTip(start, "Go back to the medals in Aurora's Medals\\medals.csv.");
            tips.SetToolTip(import, "Load medals from a CSV exported by Aurora's Medals window (or by ATM).");
            tips.SetToolTip(export, "Save the medals as a CSV to load with Import in Aurora's Medals window.");
            btnUseRibbon.Click += (s, e) => UseSelectedRibbon();
            start.Click += (s, e) => StartMedalsOver();
            import.Click += (s, e) => ImportMedals();
            export.Click += (s, e) => ExportMedals();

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
                SetRibbon(targets, Path.GetFileName(file));
            };
            medalList.RowDoubleClicked += c => FindRibbonInGrid(c);
            medalList.RowMenu += ShowMedalMenu;
            medalList.HeadingMenu += ShowMedalHeadingMenu;

            medalDetails = BuildMedalDetails();

            // Import and Export along the bottom, under the selected medal's details, sharing the full width.
            var csvBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = import.Height + 6, ColumnCount = 2, RowCount = 1, BackColor = DesignBackground,
                Padding = new Padding(0, 6, 0, 0), Margin = Padding.Empty,
            };
            csvBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            csvBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            csvBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            import.Dock = export.Dock = DockStyle.Fill;
            import.Margin = new Padding(0, 0, 3, 0);
            export.Margin = new Padding(3, 0, 0, 0);
            csvBar.Controls.Add(import, 0, 0);
            csvBar.Controls.Add(export, 1, 0);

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
            split.Panel1.Controls.Add(Frame("Selected Medals", left));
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
            tab.Grid.IsMarked = f => SelectedMedalRibbons().Contains(Path.GetFileName(f));
            Func<string, string> tipFor = tab.Grid.TipFor;
            tab.Grid.TipFor = f =>
            {
                string name = Path.GetFileName(f);
                List<string> users = medals.All.Where(a => string.Equals(a.FileName, name, StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                string text = tipFor(f);
                if (users.Count > 0)
                    text += "\nUsed for: " + string.Join(", ", users.Take(6)) + (users.Count > 6 ? " and " + (users.Count - 6) + " more" : "");
                return text;
            };
            tab.Grid.FileDoubleClicked += f =>
            {
                if (medalList.SelectedConditions.Count > 0)
                    SetRibbon(medalList.SelectedConditions, Path.GetFileName(f));
            };
            tab.Grid.SelectionChanged += UpdateMedalButtons;

            LoadWorkingMedals();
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
            UpdateMedalButtons();
            medalTab.Grid.Invalidate();
            List<MedalCondition> chosen = medalList.SelectedConditions;
            if (chosen.Count == 1)
            {
                MedalAward a = medals.Get(chosen[0].Id);
                if (a != null)
                    medalTab.Grid.ShowFile(a.FileName);
            }
        }

        private void UpdateMedalButtons()
        {
            if (medalList == null)
                return;
            btnUseRibbon.Enabled = medalList.SelectedConditions.Count > 0 && medalTab.Grid.SelectedFiles.Count == 1;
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
                        : "Select a medal, then double-click a ribbon or drag it onto the medal.";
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

        private void SetRibbon(List<MedalCondition> conditions, string fileName)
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

        private void UseSelectedRibbon()
        {
            List<string> files = medalTab.Grid.SelectedFiles;
            if (files.Count == 1)
                SetRibbon(medalList.SelectedConditions, Path.GetFileName(files[0]));
        }

        private void ResetMedals(IEnumerable<MedalCondition> conditions)
        {
            foreach (MedalCondition c in conditions)
                medals.Set(DefaultMedal(c));
            MedalsChanged();
        }

        private void FindRibbonInGrid(MedalCondition c)
        {
            MedalAward a = medals.Get(c.Id);
            if (a != null && a.FileName.Length > 0)
                medalTab.Grid.Select(new[] { a.FileName });
        }

        private void StartMedalsOver()
        {
            if (MessageBox.Show(this,
                    "Go back to the medals in Aurora's Medals\\medals.csv?\n\nThe current medals are lost unless you export them first.",
                    "Start Over", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            medalDefaults = MedalSet.Defaults(medalConditions, medalTab.Folder.Directory);
            medals = medalDefaults.Clone();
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
            menu.Items.Add("Find Ribbon in Grid", null, (s, e) => FindRibbonInGrid(c));
            menu.Items.Add(new ToolStripSeparator());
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
                    medals = new MedalSet();
                    foreach (MedalCondition c in medalConditions)
                    {
                        MedalAward a = read.Get(c.Id);
                        if (a != null)
                            medals.Set(a);
                    }
                    int filled = FillMissingMedals();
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
