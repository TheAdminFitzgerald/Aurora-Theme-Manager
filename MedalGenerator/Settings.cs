using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AuroraMedalGenerator
{
    /// <summary>The generator's settings, as key=value lines in FileName in ATM's data folder.</summary>
    internal sealed class Settings
    {
        public const string FileName = "Medal Generator.config";

        public string SaveFolder { get; set; } = "";
        /// <summary>Where Open last opened medal pictures from.</summary>
        public string OpenFolder { get; set; } = "";
        public int Width { get; set; } = 110;
        public int Count { get; set; } = 48;
        public bool Weave { get; set; } = true;
        public bool Border { get; set; } = true;
        public bool SymmetricOnly { get; set; }
        public bool Diagonals { get; set; } = true;
        public bool Horizontals { get; set; } = true;
        public bool Dashes { get; set; } = true;
        /// <summary>
        /// The locked ribbons, in order, restored on next open (Scott): space-separated SEED/GROUP/COPY (the seed holds
        /// stripes, diagonals, frame and devices; GROUP links copies, COPY is the copy number).
        /// </summary>
        public string Locked { get; set; } = "";

        private static string Path => System.IO.Path.Combine(Program.DataDirectory, FileName);

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(Path))
                    return s;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(Path))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                if (d.TryGetValue("SaveFolder", out var v)) s.SaveFolder = v;
                if (d.TryGetValue("OpenFolder", out v)) s.OpenFolder = v;
                if (d.TryGetValue("Width", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)) s.Width = i;
                if (d.TryGetValue("Count", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) s.Count = i;
                if (d.TryGetValue("Weave", out v) && bool.TryParse(v, out bool b)) s.Weave = b;
                if (d.TryGetValue("Border", out v) && bool.TryParse(v, out b)) s.Border = b;
                if (d.TryGetValue("SymmetricOnly", out v) && bool.TryParse(v, out b)) s.SymmetricOnly = b;
                if (d.TryGetValue("Diagonals", out v) && bool.TryParse(v, out b)) s.Diagonals = b;
                if (d.TryGetValue("Horizontals", out v) && bool.TryParse(v, out b)) s.Horizontals = b;
                if (d.TryGetValue("Dashes", out v) && bool.TryParse(v, out b)) s.Dashes = b;
                if (d.TryGetValue("Locked", out v)) s.Locked = v;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(Path, new[]
                {
                    "SaveFolder=" + SaveFolder,
                    "OpenFolder=" + OpenFolder,
                    "Width=" + Width.ToString(CultureInfo.InvariantCulture),
                    "Count=" + Count.ToString(CultureInfo.InvariantCulture),
                    "Weave=" + Weave,
                    "Border=" + Border,
                    "SymmetricOnly=" + SymmetricOnly,
                    "Diagonals=" + Diagonals,
                    "Horizontals=" + Horizontals,
                    "Dashes=" + Dashes,
                    "Locked=" + Locked,
                });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
