using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// The generator's colors, read from the game's AuroraConfig.xml and themed the way ATM themes its own window, so the two
    /// match: the window is built in design colors (black, white, a grey for buttons) and <see cref="Apply"/> maps them
    /// to Background, Standard Text and buttons a shade lighter than the background (ATM's Shade). The font is the
    /// system's, as in ATM.
    /// </summary>
    internal static class Theme
    {
        internal static readonly Color DesignBackground = Color.Black;
        internal static readonly Color DesignText = Color.White;
        internal static readonly Color DesignButton = Color.FromArgb(48, 48, 48);

        // Aurora's own defaults, kept when AuroraConfig.xml has no such color.
        internal static Color Background { get; private set; } = Color.FromArgb(12, 14, 22);
        internal static Color Text { get; private set; } = Color.FromArgb(195, 202, 216);
        internal static Color Button { get; private set; } = Color.FromArgb(25, 30, 43);
        internal static Color Highlight { get; private set; } = Color.FromArgb(65, 210, 235);

        /// <summary>Lines and outlines: ButtonColour lightened 30%, as the Aurora tools draw them.</summary>
        internal static Color Border => ControlPaint.Light(Button, 0.3f);
        /// <summary>A button face and a highlighted menu item: the background 19% of the way to white, as ATM.</summary>
        internal static Color Selected => Shade(Background, 0.19f);
        /// <summary>Menu borders and separators, as ATM's menus: the background 35% of the way to white.</summary>
        internal static Color MenuLine => Shade(Background, 0.35f);
        internal static Color Muted => Mix(Text, Background, 0.55f);

        private static bool loaded;

        /// <summary>Reads the game's AuroraConfig.xml, once. Missing colors keep Aurora's defaults.</summary>
        internal static void Load()
        {
            if (loaded)
                return;
            loaded = true;
            string path = Path.Combine(Program.ToolDirectory, "AuroraConfig.xml");
            try
            {
                XElement root = File.Exists(path) ? XDocument.Load(path).Root : null;
                XElement colours = root?.Element("Colours") ?? new XElement("Colours");
                Background = Read(colours, "Background", Background);
                Text = Read(colours, "StandardTextColour", Text);
                Button = Read(colours, "ButtonColour", Button);
                Highlight = Read(colours, "TextHighlightColour", Highlight);
            }
            catch (Exception)
            {
                // A file that can't be read leaves Aurora's defaults.
            }
        }

        private static int Clamp(int v) => Math.Max(0, Math.Min(255, v));

        private static Color Read(XElement colours, string name, Color fallback)
        {
            XElement e = colours.Element(name);
            if (e == null)
                return fallback;
            int Part(string a, int d) => int.TryParse((string)e.Attribute(a), out int v) ? Clamp(v) : d;
            return Color.FromArgb(Part("R", fallback.R), Part("G", fallback.G), Part("B", fallback.B));
        }

        /// <summary>Maps the design colors of a window and everything in it to the theme, and gives it the map font.</summary>
        internal static void Apply(Form form)
        {
            Load();
            form.BackColor = Background;
            form.ForeColor = Text;
            ApplyChildren(form);
        }

        private static void ApplyChildren(Control parent)
        {
            foreach (Control c in parent.Controls)
                ApplyTo(c);
        }

        private static void ApplyTo(Control c)
        {
            // As ATM: map the design colors; buttons keep their flat style and take the shaded face.
            c.BackColor = Map(c.BackColor);
            c.ForeColor = Map(c.ForeColor);
            if (c is UpDownBase || c is ComboBox)
            {
                c.BackColor = Background;
                c.ForeColor = Text;
            }
            if (c is StatusStrip strip)
            {
                strip.Renderer = new Renderer();
                // A tool strip keeps the system menu font unless given one: the window's, as everything else has.
                var form = strip.FindForm();
                if (form != null) strip.Font = form.Font;
                strip.BackColor = Background;
                strip.ForeColor = Muted;
                strip.SizingGrip = false;
                foreach (ToolStripItem item in strip.Items)
                    item.ForeColor = Muted;
            }
            if (c.HasChildren)
                ApplyChildren(c);
        }

        /// <summary>A right-click menu in the theme, in the window's font (a menu otherwise keeps the system menu font,
        /// and so does each submenu).</summary>
        internal static void Apply(ContextMenuStrip menu, Font font)
        {
            Load();
            menu.Renderer = new Renderer();
            menu.BackColor = Background;
            menu.ForeColor = Text;
            menu.Font = font;
            foreach (ToolStripItem item in menu.Items)
                Style(item, font);
        }

        private static void Style(ToolStripItem item, Font font)
        {
            item.BackColor = Background;
            item.ForeColor = Text;
            item.Font = font;
            if (item is ToolStripMenuItem m)
            {
                m.DropDown.Font = font;
                foreach (ToolStripItem child in m.DropDownItems)
                    Style(child, font);
            }
        }

        private static Color Map(Color design)
        {
            if (design.ToArgb() == DesignBackground.ToArgb()) return Background;
            if (design.ToArgb() == DesignText.ToArgb()) return Text;
            if (design.ToArgb() == DesignButton.ToArgb()) return Selected;
            return design;
        }

        // ATM's Shade: amount of the way toward white (a dark color) or black (a light one).
        private static Color Shade(Color color, float amount)
        {
            int brightness = (color.R * 299 + color.G * 587 + color.B * 114) / 1000;
            Color toward = brightness < 128 ? Color.White : Color.Black;
            return Color.FromArgb(
                (int)(color.R + (toward.R - color.R) * amount),
                (int)(color.G + (toward.G - color.G) * amount),
                (int)(color.B + (toward.B - color.B) * amount));
        }

        /// <summary>amount of a over (1 - amount) of b.</summary>
        internal static Color Mix(Color a, Color b, float amount) => Color.FromArgb(
            (int)(b.R + (a.R - b.R) * amount), (int)(b.G + (a.G - b.G) * amount), (int)(b.B + (a.B - b.B) * amount));

        /// <summary>Paints the background itself: some renderers (Mono's) leave a status bar in the system color.</summary>
        private sealed class Renderer : ToolStripProfessionalRenderer
        {
            public Renderer() : base(new Palette()) { RoundedEdges = false; }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(Background))
                    e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var p = new Pen(MenuLine))
                    if (e.ToolStrip is ToolStripDropDown)
                        e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                // The status bar's top line is a panel of the window's (MainForm), in the border color.
            }
        }

        /// <summary>Menus and the status bar in the theme's colors, not the system's.</summary>
        private sealed class Palette : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Background;
            public override Color ImageMarginGradientBegin => Background;
            public override Color ImageMarginGradientMiddle => Background;
            public override Color ImageMarginGradientEnd => Background;
            public override Color MenuBorder => MenuLine;
            public override Color MenuItemBorder => Selected;
            public override Color MenuItemSelected => Selected;
            public override Color MenuItemSelectedGradientBegin => Selected;
            public override Color MenuItemSelectedGradientEnd => Selected;
            public override Color MenuItemPressedGradientBegin => Selected;
            public override Color MenuItemPressedGradientEnd => Selected;
            public override Color SeparatorDark => MenuLine;
            public override Color SeparatorLight => Background;
            public override Color StatusStripGradientBegin => Background;
            public override Color StatusStripGradientEnd => Background;
        }
    }
}
