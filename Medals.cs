using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace AuroraThemeManager
{
    /// <summary>One of Aurora's medal conditions (DIM_MedalCondition).</summary>
    internal sealed class MedalCondition
    {
        public int Id;
        public string Description;
        public int MeasurementType;
        public int DisplayOrder;
        public string Group;
        /// <summary>
        /// What its requirement counts (Military Shipping, Commercial Shipping, Hostile Missiles...), shown as a sub-heading
        /// when its group has more than one condition counting it (Scott); null otherwise.
        /// </summary>
        public string Subgroup;
    }

    /// <summary>The medal awarded for one condition: a line of Aurora's medal CSV.</summary>
    internal sealed class MedalAward
    {
        public int ConditionId;
        public string Name = "";
        public string Description = "";
        public string Abbreviation = "";
        public int Points;
        public bool Multiple;
        public string FileName = "";

        internal MedalAward Clone()
        {
            return (MedalAward)MemberwiseClone();
        }

        internal bool SameAs(MedalAward other)
        {
            return other != null && Name == other.Name && Description == other.Description
                && Abbreviation == other.Abbreviation && Points == other.Points && Multiple == other.Multiple
                && string.Equals(FileName, other.FileName, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// One medal per condition, in the CSV format Aurora's Medals window imports:
    /// <c>Name,Description,Abbreviation,Points,Y|N,FileName,ConditionID[,ConditionID...]</c>.
    /// Aurora splits on commas without quoting, so text fields lose their commas.  The working set is
    /// kept in ATM\Medals.csv.
    /// </summary>
    internal sealed class MedalSet
    {
        private readonly Dictionary<int, MedalAward> awards = new Dictionary<int, MedalAward>();

        internal static string WorkingPath
        {
            get { return Path.Combine(Program.DataDirectory, "Medals.csv"); }
        }

        internal int Count { get { return awards.Count; } }

        internal IEnumerable<MedalAward> All { get { return awards.Values; } }

        internal MedalAward Get(int conditionId)
        {
            MedalAward award;
            return awards.TryGetValue(conditionId, out award) ? award : null;
        }

        internal void Set(MedalAward award)
        {
            awards[award.ConditionId] = award;
        }

        internal void Clear()
        {
            awards.Clear();
        }

        internal MedalSet Clone()
        {
            var copy = new MedalSet();
            foreach (MedalAward award in awards.Values)
                copy.Set(award.Clone());
            return copy;
        }

        #region CSV

        /// <summary>Reads a medal CSV, counting unreadable lines in <paramref name="skipped"/>.</summary>
        internal static MedalSet Read(string path, out int skipped)
        {
            return Read(File.ReadAllLines(path), out skipped);
        }

        /// <summary>A line naming several conditions sets the same medal for each.</summary>
        internal static MedalSet Read(IEnumerable<string> lines, out int skipped)
        {
            var set = new MedalSet();
            skipped = 0;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0)
                    continue;
                string[] parts = line.Split(',');
                int points;
                if (parts.Length < 7 || parts[0].Trim().Length == 0
                    || !int.TryParse(parts[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out points))
                {
                    skipped++;
                    continue;
                }
                bool any = false;
                for (int i = 6; i < parts.Length; i++)
                {
                    int id;
                    if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                        continue;
                    set.Set(new MedalAward
                    {
                        ConditionId = id,
                        Name = parts[0].Trim(),
                        Description = parts[1].Trim(),
                        Abbreviation = parts[2].Trim(),
                        Points = points,
                        Multiple = parts[4].Trim().Equals("Y", StringComparison.OrdinalIgnoreCase),
                        FileName = parts[5].Trim(),
                    });
                    any = true;
                }
                if (!any)
                    skipped++;
            }
            return set;
        }

        /// <summary>
        /// Writes the set in Aurora's format, highest points first as Aurora exports.  Only conditions in
        /// <paramref name="known"/> are written: Aurora's import never finishes on an unknown one.
        /// </summary>
        internal void Write(string path, ICollection<int> known)
        {
            var sb = new StringBuilder();
            foreach (MedalAward a in awards.Values
                .Where(a => known == null || known.Contains(a.ConditionId))
                .OrderByDescending(a => a.Points).ThenBy(a => a.ConditionId))
            {
                sb.Append(Clean(a.Name)).Append(',')
                  .Append(Clean(a.Description)).Append(',')
                  .Append(Clean(a.Abbreviation)).Append(',')
                  .Append(a.Points.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(a.Multiple ? "Y" : "N").Append(',')
                  .Append(Clean(a.FileName)).Append(',')
                  .Append(a.ConditionId.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            }
            string temp = path + ".tmp";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }

        /// <summary>Text Aurora can read back: no commas or line breaks.</summary>
        internal static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            return text.Replace(",", "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        #endregion

        #region Defaults

        /// <summary>
        /// The starting medals: Aurora's Medals\medals.csv if there is one, else ATM's copy; any condition
        /// still missing is named after itself and uses (id).png.
        /// </summary>
        internal static MedalSet Defaults(IEnumerable<MedalCondition> conditions, string medalFolder)
        {
            MedalSet set = null;
            string game = Path.Combine(medalFolder, "medals.csv");
            try
            {
                if (File.Exists(game))
                {
                    int skipped;
                    set = Read(game, out skipped);
                    if (set.Count == 0)
                        set = null;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read " + game + ": " + ex.Message);
            }
            if (set == null)
                set = BuiltInDefaults();

            foreach (MedalCondition c in conditions)
            {
                if (set.Get(c.Id) != null)
                    continue;
                set.Set(Generated(c));
            }
            return set;
        }

        /// <summary>A medal named after its condition, with the (id).png ribbon.</summary>
        internal static MedalAward Generated(MedalCondition c)
        {
            return new MedalAward
            {
                ConditionId = c.Id,
                Name = Clean(c.Description),
                Description = Clean(c.Description),
                Abbreviation = "",
                Points = c.DisplayOrder,
                Multiple = false,
                FileName = c.Id.ToString(CultureInfo.InvariantCulture) + ".png",
            };
        }

        private static MedalSet BuiltInDefaults()
        {
            string text = Resource("AuroraThemeManager.Resources.Medals.DefaultMedals.csv");
            int skipped;
            return text == null ? new MedalSet() : Read(text.Split('\n'), out skipped);
        }

        private static string Resource(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null)
                    return null;
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
        }

        #endregion

        #region Conditions

        // MeasurementType → group.  Unlisted types go in Other.
        private static readonly Dictionary<int, string> groups = new Dictionary<int, string>
        {
            { 3, "Ship Combat" }, { 4, "Ship Combat" }, { 5, "Ship Combat" }, { 6, "Ship Combat" },
            { 7, "Ship Combat" }, { 8, "Ship Combat" }, { 9, "Ship Combat" },
            { 10, "Ground Combat" }, { 16, "Ground Combat" }, { 18, "Ground Combat" }, { 19, "Ground Combat" },
            { 1, "Exploration" }, { 2, "Exploration" }, { 11, "Exploration" }, { 12, "Exploration" },
            { 17, "Exploration" }, { 23, "Exploration" },
            { 20, "Salvage and Engineering" }, { 21, "Salvage and Engineering" }, { 22, "Salvage and Engineering" },
            { 13, "Research" }, { 14, "Research" },
            { 15, "Service" },
        };

        /// <summary>Group order in the list.</summary>
        internal static readonly string[] GroupOrder =
        {
            "Ship Combat", "Ground Combat", "Exploration", "Salvage and Engineering", "Research", "Service", "Other",
        };

        /// <summary>
        /// What each measurement type counts: the sub-headings in Active Medals (Scott). Types with one name share a
        /// sub-heading: surviving a ship's destruction, armor damage and internal damage are all Damage Suffered (Scott).
        /// </summary>
        private static readonly Dictionary<int, string> subgroups = new Dictionary<int, string>
        {
            { 1, "Star Systems" }, { 2, "Alien Ruins" }, { 3, "Damage Suffered" }, { 4, "Hostile Ships" },
            { 5, "Commercial Shipping" }, { 6, "Hostile Missiles" }, { 7, "Military Shipping" }, { 8, "Damage Suffered" },
            { 9, "Damage Suffered" }, { 10, "Hostile Ground Forces" }, { 11, "System Bodies With Minerals" },
            { 12, "Jump Points" }, { 13, "Research Points" }, { 14, "Research Projects" }, { 15, "Years of Service" },
            { 16, "Boarding Combat" }, { 17, "Habitable Worlds" }, { 18, "Combat Drops (Formation)" },
            { 19, "Combat Drops (Transport)" }, { 20, "Abandoned Installations" }, { 21, "Salvage" },
            { 22, "Jump Point Stabilization" }, { 23, "Ancient Constructs" },
        };

        private static string GroupOf(int measurementType)
        {
            string group;
            return groups.TryGetValue(measurementType, out group) ? group : "Other";
        }

        /// <summary>Medal conditions from AuroraDB.db (read only), falling back to ATM's list.</summary>
        internal static List<MedalCondition> LoadConditions(out bool fromDatabase)
        {
            fromDatabase = false;
            List<MedalCondition> list;
            try
            {
                list = DatabaseConditions();
                fromDatabase = list.Count > 0;
                if (!fromDatabase)
                    list = BuiltInConditions();
            }
            catch (Exception ex)
            {
                Log.Error("Medals: could not read medal conditions from AuroraDB.db, using ATM's list: " + ex.Message);
                list = BuiltInConditions();
            }
            foreach (MedalCondition c in list)
                c.Group = GroupOf(c.MeasurementType);
            // A sub-heading for each measurement type a group has more than one condition for (Scott: Military Shipping,
            // Commercial Shipping...); its conditions kept together, in the order of the first of each.
            string NameOf(MedalCondition c)
            {
                string name;
                return subgroups.TryGetValue(c.MeasurementType, out name) ? name : "Type " + c.MeasurementType;
            }
            foreach (var same in list.GroupBy(c => new { c.Group, Name = NameOf(c) }).Where(g => g.Count() > 1))
                foreach (MedalCondition c in same)
                    c.Subgroup = same.Key.Name;
            var firstOfType = list.GroupBy(c => new { c.Group, Name = NameOf(c) })
                .ToDictionary(g => g.Key, g => g.Min(c => c.DisplayOrder));
            // Medals with no sub-heading go first in their group, so none looks to be under the sub-heading above it.
            return list
                .OrderBy(c => Array.IndexOf(GroupOrder, c.Group))
                .ThenBy(c => c.Subgroup == null ? 0 : 1)
                .ThenBy(c => firstOfType[new { c.Group, Name = NameOf(c) }])
                .ThenBy(c => NameOf(c))
                .ThenBy(c => c.DisplayOrder)
                .ThenBy(c => c.Id)
                .ToList();
        }

        // MedalConditionID,MeasurementType,DisplayOrder,Description lines; # starts a comment.
        private static List<MedalCondition> BuiltInConditions()
        {
            var list = new List<MedalCondition>();
            string text = Resource("AuroraThemeManager.Resources.Medals.MedalConditions.csv");
            if (text == null)
                return list;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                string[] parts = line.Split(new[] { ',' }, 4);
                int id, type, order;
                if (parts.Length == 4
                    && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                    && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out type)
                    && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out order))
                    list.Add(new MedalCondition { Id = id, MeasurementType = type, DisplayOrder = order, Description = parts[3].Trim() });
            }
            return list;
        }

        #region The game's own medals (Scott)

        /// <summary>A player race in the saved games, whose medals can be read.</summary>
        internal sealed class GameRace
        {
            public int GameId, RaceId;
            public string Game = "", Race = "";
            public int Medals;
            public override string ToString() => Game + ": " + Race + " (" + Medals + " medals)";
        }

        /// <summary>A medal in the game, with the condition(s) it is awarded for.</summary>
        internal sealed class GameMedal
        {
            public int MedalId;
            public string Name = "", FileName = "";
            public List<int> Conditions = new List<int>();
        }

        internal static string GameDatabase => Path.Combine(AuroraConfig.GameDirectory(), "AuroraDB.db");

        /// <summary>The saved games, read only (ATM never writes AuroraDB.db).</summary>
        private static DbConnection OpenGameDatabase(string dbPath)
        {
            if (!File.Exists(dbPath))
                throw new FileNotFoundException("AuroraDB.db not found", dbPath);
            Assembly sqlite = Assembly.UnsafeLoadFrom(Path.Combine(AuroraConfig.GameDirectory(), "System.Data.SQLite.dll"));
            Type connectionType = sqlite.GetType("System.Data.SQLite.SQLiteConnection", true);
            var connection = (DbConnection)Activator.CreateInstance(connectionType, "Data Source=" + dbPath + ";Read Only=True;");
            connection.Open();
            return connection;
        }

        private static void Query(DbConnection connection, string sql, Action<DbDataReader> row, params (string name, object value)[] args)
        {
            using (DbCommand command = connection.CreateCommand())
            {
                command.CommandText = sql;
                foreach (var (name, value) in args)
                {
                    DbParameter p = command.CreateParameter();
                    p.ParameterName = name;
                    p.Value = value;
                    command.Parameters.Add(p);
                }
                using (DbDataReader reader = command.ExecuteReader())
                    while (reader.Read())
                        row(reader);
            }
        }

        private static int Int(DbDataReader r, int i) => r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
        private static string Text(DbDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetValue(i).ToString().Trim();

        /// <summary>The player races (not NPRs) with medals, in every saved game.</summary>
        internal static List<GameRace> GameRaces(string dbPath)
        {
            var list = new List<GameRace>();
            using (DbConnection connection = OpenGameDatabase(dbPath))
                Query(connection,
                    "SELECT r.GameID, g.GameName, r.RaceID, r.RaceName, COUNT(m.MedalID) FROM FCT_Race r " +
                    "JOIN FCT_Game g ON g.GameID = r.GameID JOIN FCT_RaceMedals m ON m.RaceID = r.RaceID AND m.GameID = r.GameID " +
                    "WHERE r.NPR = 0 GROUP BY r.GameID, g.GameName, r.RaceID, r.RaceName ORDER BY g.GameName, r.RaceName",
                    r => list.Add(new GameRace { GameId = Int(r, 0), Game = Text(r, 1), RaceId = Int(r, 2), Race = Text(r, 3), Medals = Int(r, 4) }));
            return list;
        }

        /// <summary>The race's medals as they are in the game, each with its conditions.</summary>
        internal static List<GameMedal> GameMedals(string dbPath, int gameId, int raceId, out MedalSet set)
        {
            var medals = new Dictionary<int, GameMedal>();
            var result = new MedalSet();
            using (DbConnection connection = OpenGameDatabase(dbPath))
            {
                var rows = new Dictionary<int, MedalAward>();
                Query(connection,
                    "SELECT MedalID, MedalName, MedalDescription, Abbreviation, MedalPoints, MultipleAwards, MedalFileName " +
                    "FROM FCT_RaceMedals WHERE GameID = @g AND RaceID = @r",
                    r =>
                    {
                        int id = Int(r, 0);
                        string file = Text(r, 6);
                        try { file = Path.GetFileName(file); } catch (ArgumentException) { }
                        rows[id] = new MedalAward
                        {
                            Name = Clean(Text(r, 1)),
                            Description = Clean(Text(r, 2)),
                            Abbreviation = Clean(Text(r, 3)),
                            Points = Int(r, 4),
                            Multiple = Int(r, 5) != 0,
                            FileName = file.ToLowerInvariant(),
                        };
                        medals[id] = new GameMedal { MedalId = id, Name = rows[id].Name, FileName = rows[id].FileName };
                    }, ("@g", gameId), ("@r", raceId));
                Query(connection, "SELECT MedalConditionID, MedalID FROM FCT_MedalConditionAssignment WHERE GameID = @g",
                    r =>
                    {
                        int condition = Int(r, 0), id = Int(r, 1);
                        MedalAward a;
                        if (!rows.TryGetValue(id, out a))
                            return;
                        MedalAward award = a.Clone();
                        award.ConditionId = condition;
                        result.Set(award);
                        medals[id].Conditions.Add(condition);
                    }, ("@g", gameId));
            }
            set = result;
            return medals.Values.ToList();
        }

        #endregion

        private static List<MedalCondition> DatabaseConditions()
        {
            var list = new List<MedalCondition>();
            using (DbConnection connection = OpenGameDatabase(GameDatabase))
                Query(connection, "SELECT MedalConditionID, Description, MeasurementType, DisplayOrder FROM DIM_MedalCondition",
                    r =>
                    {
                        if (!r.IsDBNull(0))
                            list.Add(new MedalCondition { Id = Int(r, 0), Description = Text(r, 1), MeasurementType = Int(r, 2), DisplayOrder = Int(r, 3) });
                    });
            return list;
        }

        #endregion
    }
}
