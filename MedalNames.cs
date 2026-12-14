using System;
using System.Collections.Generic;
using System.Linq;

namespace AuroraThemeManager
{
    /// <summary>
    /// Made-up medal names and abbreviations (Scott: procedurally generated, appropriate to each medal), in the style of
    /// ATM's built-in medals ("Reclamation Ribbon" RCR, "Distinguished Research Cross" DRC, "Order of the Rebuilt Worlds"
    /// ORW). What a condition counts picks the theme ("Commerce Raider", "Pathfinder"); its rank among the conditions
    /// counting the same thing picks how grand the award is, from a ribbon for the first step up to a cross or an order
    /// for the last. One theme per kind of condition in a run, so a ladder of medals reads as a set.
    /// </summary>
    internal static class MedalNames
    {
        /// <summary>Per measurement type: themes (go before the award's form) and nouns for "Order of the ...".</summary>
        private static readonly Dictionary<int, (string[] themes, string[] orders)> Themes = new Dictionary<int, (string[], string[])>
        {
            { 1, (new[] { "Explorer's", "Pathfinder", "Star Voyager's", "Far Horizon" }, new[] { "Distant Stars", "Uncharted Void", "Far Horizon" }) },
            { 2, (new[] { "Xenoarchaeology", "Antiquities", "Lost Civilizations" }, new[] { "Fallen Empires", "Ancient Ones" }) },
            { 3, (new[] { "Survivor's", "Lifeboat", "Phoenix" }, new[] { "Phoenix", "Unbroken Hull" }) },
            { 4, (new[] { "Combat Action", "First Blood", "Battle" }, new[] { "Drawn Sword", "First Strike" }) },
            { 5, (new[] { "Commerce Raider", "Blockade", "Interdiction" }, new[] { "Iron Blockade", "Silent Hunt" }) },
            { 6, (new[] { "Point Defense", "Interception", "Missile Shield" }, new[] { "Unbroken Shield", "Iron Curtain" }) },
            { 7, (new[] { "Fleet Action", "Warship", "Line of Battle", "Naval Valor" }, new[] { "Victorious Fleet", "Burning Sky" }) },
            { 8, (new[] { "Wound", "Battle Scar", "Armored Hull" }, new[] { "Scarred Hull", "Iron Skin" }) },
            { 9, (new[] { "Damage Control", "Wound", "Steadfast Crew" }, new[] { "Steadfast Heart", "Sealed Bulkhead" }) },
            { 10, (new[] { "Ground Combat", "Infantry Valor", "Armored Assault" }, new[] { "Iron Legion", "Unbroken Line" }) },
            { 11, (new[] { "Prospector's", "Geological Survey", "Survey" }, new[] { "Deep Vein", "Rich Earth" }) },
            { 12, (new[] { "Navigator's", "Jump Survey", "Gate Finder" }, new[] { "Open Gate", "Hidden Paths" }) },
            { 13, (new[] { "Scientific Merit", "Academy", "Research" }, new[] { "Enlightened Mind", "Golden Lamp" }) },
            { 14, (new[] { "Innovation", "Inventor's", "Discovery" }, new[] { "Bright Spark", "Open Book" }) },
            { 15, (new[] { "Long Service", "Good Conduct", "Veteran's" }, new[] { "Faithful Service", "Old Guard" }) },
            { 16, (new[] { "Boarding Action", "Prize Crew", "Cutlass" }, new[] { "Grappling Hook", "Taken Prize" }) },
            { 17, (new[] { "Colonial Survey", "New World", "Settler's" }, new[] { "Green Worlds", "Promised Land" }) },
            { 18, (new[] { "Combat Drop", "Orbital Assault", "Airborne" }, new[] { "Falling Star", "Burning Descent" }) },
            { 19, (new[] { "Drop Transport", "Assault Lift", "Dropship" }, new[] { "Iron Wing", "Steady Descent" }) },
            { 20, (new[] { "Reclamation", "Industrial Recovery", "Restoration" }, new[] { "Rebuilt Worlds", "Second Dawn" }) },
            { 21, (new[] { "Salvage", "Wreck Recovery", "Shipbreaker's" }, new[] { "Second Life", "Iron Harvest" }) },
            { 22, (new[] { "Engineering", "Stabilization", "Gatewright's" }, new[] { "Steady Gate", "Anchored Star" }) },
            { 23, (new[] { "Ancient Construct", "Precursor", "Artifact Recovery" }, new[] { "Silent Makers", "First Builders" }) },
        };
        private static readonly (string[] themes, string[] orders) Generic = (new[] { "Merit", "Service", "Achievement" }, new[] { "Golden Star", "Steadfast" });

        /// <summary>The award's form at each level, least to grandest; the adjectives that go with each level.</summary>
        // A fixed climb (Scott: higher steps grander): Ribbon/Badge, Medal, Star, Cross, then an Order or a Grand Cross.
        private static readonly string[][] Forms =
        {
            new[] { "Ribbon", "Badge" },
            new[] { "Medal", "Commendation Medal" },
            new[] { "Star" },
            new[] { "Cross" },
            new[] { "Order", "Cross" },
        };
        private static readonly string[][] Adjectives =
        {
            new string[0],
            new string[0],
            new[] { "", "Meritorious", "Valorous" },
            new[] { "Distinguished", "Superior", "Exemplary" },
            new[] { "Supreme", "Grand", "Stellar", "Exalted" },
        };
        private static readonly HashSet<string> Minor = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "of", "the", "and" };

        /// <summary>
        /// Names the target medals: each gets a name and abbreviation no other medal in the set has. `all` gives each
        /// condition its rank among those counting the same thing. The same seed gives the same names.
        /// </summary>
        internal static void Name(IList<MedalCondition> targets, IList<MedalCondition> all, MedalSet medals, int seed)
        {
            var targetIds = new HashSet<int>(targets.Select(c => c.Id));
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var abbreviations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MedalCondition c in all)
            {
                MedalAward a = medals.Get(c.Id);
                if (a == null || targetIds.Contains(c.Id))
                    continue;
                if (a.Name.Length > 0) names.Add(a.Name);
                if (a.Abbreviation.Length > 0) abbreviations.Add(a.Abbreviation);
            }
            // The ladders: conditions counting the same thing, in their list order (smallest step first).
            var ladders = all.GroupBy(c => c.MeasurementType)
                .ToDictionary(g => g.Key, g => g.OrderBy(c => c.DisplayOrder).Select(c => c.Id).ToList());

            foreach (MedalCondition c in targets.OrderBy(c => c.DisplayOrder))
            {
                MedalAward a = medals.Get(c.Id);
                if (a == null)
                    continue;
                List<int> ladder = ladders.TryGetValue(c.MeasurementType, out var l) ? l : new List<int> { c.Id };
                int tier = Math.Max(0, ladder.IndexOf(c.Id)), tiers = ladder.Count;
                var rng = new Random(unchecked(seed * 31 + c.Id * 7919));
                // One theme per kind of condition in a run, so its medals read as a set.
                int themePick = new Random(unchecked(seed * 17 + c.MeasurementType * 104729)).Next(1000);
                string name = null;
                for (int attempt = 0; attempt < 60 && name == null; attempt++)
                {
                    string n = MedalSet.Clean(Make(c.MeasurementType, tier, tiers, themePick + (attempt >= 20 ? attempt : 0), rng));
                    if (!names.Contains(n))
                        name = n;
                }
                if (name == null)
                    name = MedalSet.Clean(Make(c.MeasurementType, tier, tiers, themePick, rng) + " " + (tier + 1));
                names.Add(name);
                a.Name = name;
                a.Abbreviation = Abbreviate(name, abbreviations);
                abbreviations.Add(a.Abbreviation);
                medals.Set(a);
            }
        }

        /// <summary>A name for step `tier` of `tiers` of a condition counting this measurement type.</summary>
        internal static string Make(int measurementType, int tier, int tiers, int themePick, Random rng)
        {
            var (themes, orders) = Themes.TryGetValue(measurementType, out var t) ? t : Generic;
            string theme = themes[themePick % themes.Length];
            int level = tiers <= 1 ? 2 : tiers == 2 ? (tier == 0 ? 1 : 3)
                : (int)Math.Round(4.0 * tier / (tiers - 1), MidpointRounding.AwayFromZero);
            string form = Pick(Forms[level], rng);
            if (form == "Order")
                return "Order of the " + Pick(orders, rng);
            string adjective = Pick(Adjectives[level], rng) ?? "";
            return (adjective.Length > 0 ? adjective + " " : "") + theme + " " + form;
        }

        /// <summary>
        /// Three letters as the built-in medals have: the initials of the first three words that matter, or with two
        /// words the first two letters of the first and the initial of the last ("Innovation Medal" INM); longer (up to
        /// six) or a number added where another medal has it.
        /// </summary>
        internal static string Abbreviate(string name, ICollection<string> taken)
        {
            var words = name.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => new string(w.Replace("'s", "").Where(char.IsLetter).ToArray()))
                .Where(w => w.Length > 0 && !Minor.Contains(w)).ToList();
            if (words.Count == 0)
                return "";
            var options = new List<string>();
            string initials = new string(words.Select(w => w[0]).ToArray());
            if (words.Count >= 3)
                options.Add(initials.Substring(0, 3));
            else if (words.Count == 2)
                options.Add(words[0].Substring(0, Math.Min(2, words[0].Length)) + words[1][0]);
            else
                options.Add(words[0].Substring(0, Math.Min(3, words[0].Length)));
            if (initials.Length > 3)
                options.Add(initials.Substring(0, Math.Min(6, initials.Length)));
            // The last word's next letters in place of its initial: DRC, DRCR, DRCRO...
            string last = words[words.Count - 1];
            for (int k = 2; k <= Math.Min(last.Length, 4); k++)
                options.Add(options[0].Substring(0, options[0].Length - 1) + last.Substring(0, k));
            foreach (string o in options)
            {
                string up = o.ToUpperInvariant();
                if (up.Length <= 6 && !taken.Contains(up))
                    return up;
            }
            string stem = options[0].ToUpperInvariant();
            for (int n = 2; ; n++)
            {
                string up = stem + n;
                if (!taken.Contains(up) || n > 99)
                    return up;
            }
        }

        private static string Pick(string[] list, Random rng) => list.Length == 0 ? null : list[rng.Next(list.Length)];
    }
}
