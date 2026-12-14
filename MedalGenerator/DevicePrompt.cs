using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// Typing in devices (Scott: instead of picking each character from a menu). Text: letters, numbers and symbols, each
    /// character a device of its own except that a number is one device, so it spells. Roman numerals: a number, shown as
    /// one Roman numeral device. OK only when it is something and the row still fits on the ribbon.
    /// </summary>
    internal static class DevicePrompt
    {
        /// <summary>The longest text: the ribbon holds at most 15 devices, and its width limits it sooner.</summary>
        private const int MaxText = 15;

        /// <summary>The devices typed in, or null if cancelled.</summary>
        /// <param name="roman">Roman numerals; otherwise text.</param>
        /// <param name="fits">How much the typed devices would be shrunk to fit on the ribbon (1: not at all), or 0 if they can't.</param>
        public static List<Device> Ask(IWin32Window owner, Metal metal, bool roman, Func<List<Device>, float> fits)
        {
            using (var form = new Form
            {
                Text = (roman ? "Roman Numerals" : "Text") + " (" + metal.ToString().ToLowerInvariant() + ")",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(300, 108),
                BackColor = Theme.DesignBackground,
                ForeColor = Theme.DesignText,
            })
            {
                var caption = new Label
                {
                    Text = roman ? "Number (1 to " + Device.MaxRoman + "):" : "Letters, numbers and symbols:",
                    AutoSize = true, Location = new Point(12, 12), BackColor = Theme.DesignBackground, ForeColor = Theme.DesignText,
                };
                var box = new TextBox
                {
                    Location = new Point(12, 34), Width = 276, CharacterCasing = CharacterCasing.Upper,
                    BackColor = Theme.DesignButton, ForeColor = Theme.DesignText, MaxLength = roman ? 4 : MaxText,
                };
                var status = new Label
                {
                    AutoSize = false, Location = new Point(12, 62), Size = new Size(180, 36),
                    BackColor = Theme.DesignBackground, ForeColor = Theme.DesignText,
                };
                var ok = new Button
                {
                    Text = "OK", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, Size = new Size(44, 26),
                    Location = new Point(196, 72), BackColor = Theme.DesignButton, ForeColor = Theme.DesignText,
                };
                var cancel = new Button
                {
                    Text = "Cancel", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, Size = new Size(48, 26),
                    Location = new Point(242, 72), BackColor = Theme.DesignButton, ForeColor = Theme.DesignText,
                };
                form.Controls.AddRange(new Control[] { caption, box, status, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                List<Device> result = null;
                void Check()
                {
                    result = Parse(box.Text, metal, roman, out string say);
                    float scale = result != null ? fits(result) : 1f;
                    if (result != null && scale <= 0)
                    {
                        say = "Too wide to fit, even made smaller";
                        result = null;
                    }
                    else if (result != null && scale < 0.995f)
                        say += " (made smaller to fit)";
                    status.Text = say;
                    ok.Enabled = result != null;
                }
                box.KeyPress += (s, e) =>
                {
                    // Only what the devices can show: digits for Roman numerals; printable ASCII (no spaces) for text.
                    if (!char.IsControl(e.KeyChar) && !(roman ? char.IsDigit(e.KeyChar) : e.KeyChar > ' ' && e.KeyChar < 127))
                        e.Handled = true;
                };
                box.TextChanged += (s, e) => Check();
                Check();
                Theme.Apply(form);
                return form.ShowDialog(owner) == DialogResult.OK ? result : null;
            }
        }

        /// <summary>The devices for the text, and what it will read; null (with why) if it can't be.</summary>
        internal static List<Device> Parse(string text, Metal metal, bool roman, out string say)
        {
            text = (text ?? "").Trim().ToUpperInvariant();
            say = "";
            if (text.Length == 0)
                return null;
            if (roman)
            {
                if (!int.TryParse(text, out int n) || n < 1 || n > Device.MaxRoman)
                {
                    say = "Roman numerals run from 1 to " + Device.MaxRoman;
                    return null;
                }
                var d = new Device(DeviceKind.Roman, metal, n);
                say = "Reads " + d.Text;
                return new List<Device> { d };
            }
            if (!text.All(c => c > ' ' && c < 127))
            {
                say = "Letters, numbers and symbols only";
                return null;
            }
            var list = new List<Device>();
            for (int i = 0; i < text.Length; )
            {
                char c = text[i];
                if (char.IsDigit(c))
                {
                    // A number is one device; a leading zero ("007") keeps each digit as its own, so the zeros stay.
                    int end = i;
                    while (end < text.Length && char.IsDigit(text[end])) end++;
                    string digits = text.Substring(i, end - i);
                    if (digits.Length > 1 && digits[0] != '0' && digits.Length <= 5)
                        list.Add(new Device(DeviceKind.Numeral, metal, int.Parse(digits)));
                    else
                        list.AddRange(digits.Select(ch => new Device(DeviceKind.Numeral, metal, ch - '0')));
                    i = end;
                }
                else
                {
                    list.Add(c >= 'A' && c <= 'Z' ? Device.Letter(c, metal) : new Device(DeviceKind.Symbol, metal, c));
                    i++;
                }
            }
            if (list.Count > MaxText)
            {
                say = "At most " + MaxText + " devices";
                return null;
            }
            say = "Reads " + string.Concat(list.Select(d => d.Text));
            return list;
        }
    }
}
