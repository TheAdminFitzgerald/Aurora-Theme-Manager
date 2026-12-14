using System.IO;

namespace AuroraMedalGenerator
{
    /// <summary>
    /// Where the Medal Generator, built into ATM, finds things: the game folder (AuroraConfig.xml, Medals) and
    /// ATM's own data folder (its settings, Extra Graphics). Once AMG.exe's Program.
    /// </summary>
    internal static class Program
    {
        internal const string AppName = "Medal Generator";

        /// <summary>The game folder: AuroraConfig.xml and Medals are here.</summary>
        internal static string ToolDirectory => AuroraThemeManager.AuroraConfig.GameDirectory();

        /// <summary>ATM's data folder: the generator's settings are kept here.</summary>
        internal static string DataDirectory => AuroraThemeManager.Program.DataDirectory;

        /// <summary>ATM\Extra Graphics\Medals: where the generator saves ribbons and reads them back from (Scott).</summary>
        internal static string MedalsDirectory => Path.Combine(DataDirectory, "Extra Graphics", "Medals");

        /// <summary>ATM\Extra Graphics\Medals\Decorated: a copy of every medal picture with devices or a frame (Scott).</summary>
        internal static string DecoratedDirectory => Path.Combine(MedalsDirectory, "Decorated");
    }
}
