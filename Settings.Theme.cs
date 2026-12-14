using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace AuroraThemeManager
{
    public partial class Settings
    {
        #region Window colors from the theme

        private static readonly Color DesignBackground = Color.Black;
        private static readonly Color DesignText = Color.White;
        private static readonly Color DesignPanel = Color.FromArgb(24, 24, 24);
        private static readonly Color DesignButton = Color.FromArgb(48, 48, 48);

        private sealed class DesignColors
        {
            public Color Back, Fore, Border;
        }

        private readonly ConditionalWeakTable<Control, DesignColors> designColors = new ConditionalWeakTable<Control, DesignColors>();

        private int? themedBack, themedText;

        private Color ThemeText
        {
            get { return config.ColorOr("StandardTextColour", DesignText); }
        }

        private void ApplyWindowTheme()
        {
            Color back = config.ColorOr("Background", DesignBackground);
            Color text = ThemeText;
            if (themedBack == back.ToArgb() && themedText == text.ToArgb())
                return;
            themedBack = back.ToArgb();
            themedText = text.ToArgb();
            var map = new Dictionary<int, Color>
            {
                { DesignBackground.ToArgb(), back },
                { DesignText.ToArgb(), text },
                { DesignPanel.ToArgb(), Shade(back, 0.09f) },
                { DesignButton.ToArgb(), Shade(back, 0.19f) },
            };

            SuspendLayout();
            try
            {
                BackColor = back;
                ForeColor = text;
                ThemeChildren(this, map);
            }
            finally
            {
                ResumeLayout(false);
            }
            Invalidate(true);
        }

        private void ThemeChildren(Control parent, Dictionary<int, Color> map)
        {
            foreach (Control control in parent.Controls)
            {
                if (KeepsOwnColors(control))
                    continue;

                DesignColors design;
                if (!designColors.TryGetValue(control, out design))
                {
                    var button = control as ButtonBase;
                    design = new DesignColors
                    {
                        Back = control.BackColor,
                        Fore = control.ForeColor,
                        Border = button != null ? button.FlatAppearance.BorderColor : Color.Empty,
                    };
                    designColors.Add(control, design);
                }

                Color color;
                if (map.TryGetValue(design.Back.ToArgb(), out color))
                    control.BackColor = color;
                if (map.TryGetValue(design.Fore.ToArgb(), out color))
                    control.ForeColor = color;
                var flat = control as ButtonBase;
                if (flat != null && !design.Border.IsEmpty && map.TryGetValue(design.Border.ToArgb(), out color))
                    flat.FlatAppearance.BorderColor = color;

                var spinner = control as UpDownBase;
                if (spinner != null)
                {
                    spinner.Paint -= FillSpinnerBackground;
                    spinner.Paint += FillSpinnerBackground;
                }

                // The event grid themes its own boxes.
                if (control.HasChildren && !(control is EventColourGrid))
                    ThemeChildren(control, map);
            }
        }

        private static void FillSpinnerBackground(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(((Control)sender).BackColor);
        }

        private bool KeepsOwnColors(Control control)
        {
            var button = control as Button;
            if (button != null && button.Tag is AuroraConfig.ColorEntry)
                return true;
            return control == preview || control is ThemePreview || control is IconGrid
                || control == lvAuroraIcons || control == picCurrent || control == picChosen;
        }

        private static Color Shade(Color color, float amount)
        {
            int brightness = (color.R * 299 + color.G * 587 + color.B * 114) / 1000;
            Color toward = brightness < 128 ? Color.White : Color.Black;
            return Color.FromArgb(
                (int)(color.R + (toward.R - color.R) * amount),
                (int)(color.G + (toward.G - color.G) * amount),
                (int)(color.B + (toward.B - color.B) * amount));
        }

        /// <summary>
        /// A context menu in the theme's Background and Standard Text colors and the window's font (Scott: a menu otherwise
        /// keeps the system menu font, and so does each submenu). Items added later get them as the menu opens.
        /// </summary>
        private ContextMenuStrip ThemedMenu()
        {
            Color back = config.ColorOr("Background", DesignBackground);
            Color text = ThemeText;
            var menu = new ContextMenuStrip
            {
                BackColor = back,
                ForeColor = text,
                Font = Font,
                ShowImageMargin = false,
                Renderer = new ThemedMenuRenderer(back, text),
            };
            menu.Opening += (s, e) => ThemeDropDowns(menu);
            return menu;
        }

        /// <summary>Gives the menu's submenus (at every depth) its colors and renderer.</summary>
        private static void ThemeDropDowns(ToolStrip menu)
        {
            foreach (ToolStripItem item in menu.Items)
            {
                item.BackColor = menu.BackColor;
                item.ForeColor = menu.ForeColor;
                item.Font = menu.Font;
                var sub = item as ToolStripMenuItem;
                if (sub == null || !sub.HasDropDownItems)
                    continue;
                sub.DropDown.BackColor = menu.BackColor;
                sub.DropDown.ForeColor = menu.ForeColor;
                sub.DropDown.Font = menu.Font;
                sub.DropDown.Renderer = menu.Renderer;
                // No picture column, except where items have pictures (Scott: the Devices menu shows each device).
                if (sub.DropDown is ToolStripDropDownMenu dm)
                    dm.ShowImageMargin = System.Linq.Enumerable.Any(System.Linq.Enumerable.Cast<ToolStripItem>(sub.DropDownItems), i => i.Image != null);
                ThemeDropDowns(sub.DropDown);
            }
        }

        private sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
        {
            private readonly Color text, disabled;

            public ThemedMenuRenderer(Color back, Color text)
                : base(new ThemedMenuColors(back))
            {
                this.text = text;
                disabled = Color.FromArgb((text.R + back.R) / 2, (text.G + back.G) / 2, (text.B + back.B) / 2);
                RoundedEdges = false;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle,
                    e.Item.Enabled ? text : disabled, e.TextFormat);
            }
        }

        private sealed class ThemedMenuColors : ProfessionalColorTable
        {
            private readonly Color back, hover, line;

            public ThemedMenuColors(Color back)
            {
                this.back = back;
                hover = Shade(back, 0.19f);
                line = Shade(back, 0.35f);
                UseSystemColors = false;
            }

            public override Color ToolStripDropDownBackground { get { return back; } }
            public override Color ImageMarginGradientBegin { get { return back; } }
            public override Color ImageMarginGradientMiddle { get { return back; } }
            public override Color ImageMarginGradientEnd { get { return back; } }
            public override Color MenuBorder { get { return line; } }
            public override Color MenuItemBorder { get { return hover; } }
            public override Color MenuItemSelected { get { return hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return hover; } }
            public override Color SeparatorDark { get { return line; } }
            public override Color SeparatorLight { get { return back; } }
        }

        #endregion
    }
}
