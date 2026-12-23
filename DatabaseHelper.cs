using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DS2LootOverlay
{
    public class LootItem
    {
        public int Id { get; set; }
        public string Area { get; set; } = "";
        public string Name { get; set; } = "";
        public string Source { get; set; } = "";
        public string SourceType { get; set; } = "World";
        public string Vendor { get; set; } = "";
        public int Tier { get; set; }
        public long GameItemId { get; set; }
        public bool Collected { get; set; }
    }

    public class LootSeedEntry
    {
        public string Area { get; set; } = "";
        public string Name { get; set; } = "";
        public string Source { get; set; } = "World";
        public string SourceType { get; set; } = "World";
        public string Vendor { get; set; } = "";
        public int Tier { get; set; } = 1;
        public long GameItemId { get; set; } = 0;
    }

    public class DatabaseHelper
    {
        private readonly string _connectionString;
        public string DbPath { get; }
        public string JsonPath { get; }

        public DatabaseHelper()
        {
            DbPath = Path.Combine(AppContext.BaseDirectory, "ds2_loot.db");
            JsonPath = Path.Combine(AppContext.BaseDirectory, "loot_data.json");
            _connectionString = $"Data Source={DbPath}";
        }

        public void InitializeDatabase()
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS LootItems (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Area TEXT NOT NULL,
                        Name TEXT NOT NULL,
                        Source TEXT NOT NULL,
                        SourceType TEXT NOT NULL DEFAULT 'World',
                        Vendor TEXT NOT NULL DEFAULT '',
                        Tier INTEGER NOT NULL,
                        GameItemId INTEGER NOT NULL DEFAULT 0,
                        Collected INTEGER NOT NULL DEFAULT 0,
                        BackupCollected INTEGER NOT NULL DEFAULT 0
                    );";
                cmd.ExecuteNonQuery();
            }

            EnsureColumnsExist(conn);

            if (!File.Exists(JsonPath))
                CreateStarterJson();

            using var countCmd = conn.CreateCommand();
            countCmd.CommandText = "SELECT COUNT(*) FROM LootItems;";
            if (Convert.ToInt32(countCmd.ExecuteScalar()) == 0)
                ReplaceAllFromJson(JsonPath);
            else
                ApplyBossSoulTierFix(conn);
        }

        private void EnsureColumnsExist(SqliteConnection conn)
        {
            var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(LootItems);";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    existingCols.Add(reader.GetString(1));
            }

            if (!existingCols.Contains("BackupCollected"))
            {
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = "ALTER TABLE LootItems ADD COLUMN BackupCollected INTEGER NOT NULL DEFAULT 0;";
                alterCmd.ExecuteNonQuery();
            }

            if (!existingCols.Contains("SourceType"))
            {
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = "ALTER TABLE LootItems ADD COLUMN SourceType TEXT NOT NULL DEFAULT 'World';";
                alterCmd.ExecuteNonQuery();
            }

            if (!existingCols.Contains("Vendor"))
            {
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = "ALTER TABLE LootItems ADD COLUMN Vendor TEXT NOT NULL DEFAULT '';";
                alterCmd.ExecuteNonQuery();
            }

            using (var migrateCmd = conn.CreateCommand())
            {
                migrateCmd.CommandText = @"
                    UPDATE LootItems
                    SET SourceType = 'NPC'
                    WHERE SourceType = 'Shop' OR Source LIKE '[SHOP]%' OR Source LIKE 'Shop:%';";
                migrateCmd.ExecuteNonQuery();
            }
        }

        private static void ApplyBossSoulTierFix(SqliteConnection conn, SqliteTransaction? tx = null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                UPDATE LootItems
                SET Tier = 3
                WHERE Tier < 3
                  AND (
                        (SourceType = 'Boss' AND (Name LIKE '%Soul%' OR Name LIKE 'Soul of %'))
                        OR Name LIKE 'Soul of %'
                        OR Name IN (
                            'Last Giant Soul', 'Pursuer Soul', 'Dragonrider Soul', 'Old Dragonslayer Soul',
                            'Flexile Sentry Soul', 'Ruin Sentinel Soul', 'Lost Sinner Soul', 'Belfry Gargoyle Soul',
                            'Skeleton Lord Soul', 'Executioner''s Chariot Soul', 'Covetous Demon Soul',
                            'Mytha, the Baneful Queen Soul', 'Smelter Demon Soul', 'Old Iron King Soul',
                            'Royal Rat Vanguard Soul', 'The Rotten Soul', 'Scorpioness Najka Soul',
                            'Royal Rat Authority Soul', 'Duke''s Dear Freja Soul', 'Looking Glass Knight Soul',
                            'Demon of Song Soul', 'Velstadt Soul', 'Guardian Dragon Soul', 'Ancient Dragon Soul',
                            'Giant Lord Soul', 'Throne Defender Soul', 'Throne Watcher Soul', 'Darklurker Soul',
                            'Old Witch Soul', 'Old Dead One Soul', 'Old Paledrake Soul', 'Old King Soul'
                        )
                  )
                  AND Name NOT LIKE '%Lost Undead%'
                  AND Name NOT LIKE '%Nameless Soldier%'
                  AND Name NOT LIKE '%Proud Knight%'
                  AND Name NOT LIKE '%Brave Warrior%'
                  AND Name NOT LIKE '%of a Hero%'
                  AND Name NOT LIKE '%Great Hero%'
                  AND Name NOT LIKE '%Fading Soul%'
                  AND Name NOT LIKE '%Soul Vessel%'
                  AND Name NOT LIKE '%Soul of a Giant%'
                  AND Name NOT LIKE '%Loyce Soul%';";
            cmd.ExecuteNonQuery();
        }

        private void CreateStarterJson()
        {
            var starter = new List<LootSeedEntry>
            {
                new() { Area = "Majula", Name = "Estus Flask Shard", Source = "Majula well", SourceType = "World", Vendor = "", Tier = 4, GameItemId = 0 },
                new() { Area = "Majula", Name = "Soul Vessel", Source = "Metal chest in Cale's house basement", SourceType = "World", Vendor = "", Tier = 4, GameItemId = 0 }
            };

            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(JsonPath, JsonSerializer.Serialize(starter, options));
        }

        public void ReplaceAllFromJson(string jsonPath)
        {
            string json = File.ReadAllText(jsonPath);
            var entries = JsonSerializer.Deserialize<List<LootSeedEntry>>(json);
            if (entries == null || entries.Count == 0) return;

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var transaction = conn.BeginTransaction();

            using (var clearCmd = conn.CreateCommand())
            {
                clearCmd.Transaction = transaction;
                clearCmd.CommandText = "DELETE FROM LootItems;";
                clearCmd.ExecuteNonQuery();
            }

            using (var insertCmd = conn.CreateCommand())
            {
                insertCmd.Transaction = transaction;
                insertCmd.CommandText = @"
                    INSERT INTO LootItems (Area, Name, Source, SourceType, Vendor, Tier, GameItemId, Collected, BackupCollected)
                    VALUES (@area, @name, @source, @sourceType, @vendor, @tier, @gameItemId, 0, 0);";

                var pArea = insertCmd.Parameters.Add("@area", SqliteType.Text);
                var pName = insertCmd.Parameters.Add("@name", SqliteType.Text);
                var pSource = insertCmd.Parameters.Add("@source", SqliteType.Text);
                var pSourceType = insertCmd.Parameters.Add("@sourceType", SqliteType.Text);
                var pVendor = insertCmd.Parameters.Add("@vendor", SqliteType.Text);
                var pTier = insertCmd.Parameters.Add("@tier", SqliteType.Integer);
                var pGameId = insertCmd.Parameters.Add("@gameItemId", SqliteType.Integer);

                foreach (var item in entries)
                {
                    pArea.Value = item.Area;
                    pName.Value = item.Name;
                    pSource.Value = item.Source;
                    pSourceType.Value = string.IsNullOrWhiteSpace(item.SourceType) ? "World" : item.SourceType;
                    pVendor.Value = item.Vendor ?? "";
                    pTier.Value = item.Tier;
                    pGameId.Value = item.GameItemId;
                    insertCmd.ExecuteNonQuery();
                }
            }

            ApplyBossSoulTierFix(conn, transaction);
            transaction.Commit();
        }

        public (int TotalItems, int PreservedCollected) ReloadFromJsonPreservingCollected(string jsonPath)
        {
            string json = File.ReadAllText(jsonPath);
            var entries = JsonSerializer.Deserialize<List<LootSeedEntry>>(json);
            if (entries == null || entries.Count == 0)
                return (0, 0);

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            var exactBuckets = new Dictionary<string, Queue<(int Collected, int Backup)>>(StringComparer.OrdinalIgnoreCase);
            var fallbackBuckets = new Dictionary<string, Queue<(int Collected, int Backup)>>(StringComparer.OrdinalIgnoreCase);

            using (var readCmd = conn.CreateCommand())
            {
                readCmd.CommandText = "SELECT Area, Name, Source, Collected, BackupCollected FROM LootItems WHERE Collected = 1 OR BackupCollected = 1;";
                using var reader = readCmd.ExecuteReader();
                while (reader.Read())
                {
                    string area = reader.GetString(0);
                    string name = reader.GetString(1);
                    string source = reader.GetString(2);
                    var state = (reader.GetInt32(3), reader.GetInt32(4));

                    string exactKey = $"{area}\u001F{name}\u001F{source}";
                    if (!exactBuckets.TryGetValue(exactKey, out var q))
                    {
                        q = new Queue<(int, int)>();
                        exactBuckets[exactKey] = q;
                    }
                    q.Enqueue(state);
                }
            }

            var resolvedStates = new (int Collected, int Backup)[entries.Count];
            var matchedExact = new bool[entries.Count];

            for (int i = 0; i < entries.Count; i++)
            {
                string exactKey = $"{entries[i].Area}\u001F{entries[i].Name}\u001F{entries[i].Source}";
                if (exactBuckets.TryGetValue(exactKey, out var q) && q.Count > 0)
                {
                    resolvedStates[i] = q.Dequeue();
                    matchedExact[i] = true;
                }
            }

            foreach (var kvp in exactBuckets)
            {
                if (kvp.Value.Count == 0) continue;
                string[] parts = kvp.Key.Split('\u001F');
                string fbKey = $"{parts[0]}\u001F{parts[1]}";
                if (!fallbackBuckets.TryGetValue(fbKey, out var fbQ))
                {
                    fbQ = new Queue<(int, int)>();
                    fallbackBuckets[fbKey] = fbQ;
                }
                while (kvp.Value.Count > 0)
                    fbQ.Enqueue(kvp.Value.Dequeue());
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (matchedExact[i]) continue;
                string fbKey = $"{entries[i].Area}\u001F{entries[i].Name}";
                if (fallbackBuckets.TryGetValue(fbKey, out var fbQ) && fbQ.Count > 0)
                    resolvedStates[i] = fbQ.Dequeue();
            }

            int preservedCollected = 0;

            using var transaction = conn.BeginTransaction();

            using (var clearCmd = conn.CreateCommand())
            {
                clearCmd.Transaction = transaction;
                clearCmd.CommandText = "DELETE FROM LootItems;";
                clearCmd.ExecuteNonQuery();
            }

            using (var insertCmd = conn.CreateCommand())
            {
                insertCmd.Transaction = transaction;
                insertCmd.CommandText = @"
                    INSERT INTO LootItems (Area, Name, Source, SourceType, Vendor, Tier, GameItemId, Collected, BackupCollected)
                    VALUES (@area, @name, @source, @sourceType, @vendor, @tier, @gameItemId, @collected, @backup);";

                var pArea = insertCmd.Parameters.Add("@area", SqliteType.Text);
                var pName = insertCmd.Parameters.Add("@name", SqliteType.Text);
                var pSource = insertCmd.Parameters.Add("@source", SqliteType.Text);
                var pSourceType = insertCmd.Parameters.Add("@sourceType", SqliteType.Text);
                var pVendor = insertCmd.Parameters.Add("@vendor", SqliteType.Text);
                var pTier = insertCmd.Parameters.Add("@tier", SqliteType.Integer);
                var pGameId = insertCmd.Parameters.Add("@gameItemId", SqliteType.Integer);
                var pCollected = insertCmd.Parameters.Add("@collected", SqliteType.Integer);
                var pBackup = insertCmd.Parameters.Add("@backup", SqliteType.Integer);

                for (int i = 0; i < entries.Count; i++)
                {
                    var item = entries[i];
                    var (col, bak) = resolvedStates[i];
                    if (col == 1) preservedCollected++;

                    pArea.Value = item.Area;
                    pName.Value = item.Name;
                    pSource.Value = item.Source;
                    pSourceType.Value = string.IsNullOrWhiteSpace(item.SourceType) ? "World" : item.SourceType;
                    pVendor.Value = item.Vendor ?? "";
                    pTier.Value = item.Tier;
                    pGameId.Value = item.GameItemId;
                    pCollected.Value = col;
                    pBackup.Value = bak;
                    insertCmd.ExecuteNonQuery();
                }
            }

            ApplyBossSoulTierFix(conn, transaction);
            transaction.Commit();

            return (entries.Count, preservedCollected);
        }

        public List<LootItem> GetAllLoot()
        {
            var list = new List<LootItem>();
            if (!File.Exists(DbPath)) return list;

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, Area, Name, Source, SourceType, Vendor, Tier, GameItemId, Collected
                FROM LootItems;";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new LootItem
                {
                    Id = reader.GetInt32(0),
                    Area = reader.GetString(1),
                    Name = reader.GetString(2),
                    Source = reader.GetString(3),
                    SourceType = reader.GetString(4),
                    Vendor = reader.GetString(5),
                    Tier = reader.GetInt32(6),
                    GameItemId = reader.GetInt64(7),
                    Collected = reader.GetInt32(8) == 1
                });
            }
            return list;
        }

        public List<string> GetAreas()
        {
            var areas = new List<string>();
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Area FROM LootItems GROUP BY Area ORDER BY MIN(Id);";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                areas.Add(reader.GetString(0));
            return areas;
        }

        public List<(string Vendor, string Area, int Count)> GetVendorsByType(string sourceType)
        {
            var list = new List<(string, string, int)>();
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Vendor, MIN(Area) AS Area, COUNT(*) AS Cnt
                FROM LootItems
                WHERE SourceType = @type AND Vendor != ''
                GROUP BY Vendor
                ORDER BY Vendor ASC;";
            cmd.Parameters.AddWithValue("@type", sourceType);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                string vendor = reader.GetString(0);
                string area = vendor.Equals("Maughlin", StringComparison.OrdinalIgnoreCase)
                    ? "Majula"
                    : reader.GetString(1);
                list.Add((vendor, area, reader.GetInt32(2)));
            }
            return list;
        }

        public List<LootItem> GetLootByVendor(string sourceType, string vendor, bool hideJunk)
        {
            var list = new List<LootItem>();
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            string tierFilter = hideJunk ? "AND Tier >= 2" : "";

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT Id, Area, Name, Source, SourceType, Vendor, Tier, GameItemId, Collected
                FROM LootItems
                WHERE SourceType = @type AND Vendor = @vendor {tierFilter}
                ORDER BY Collected ASC, Tier DESC, Id ASC;";

            cmd.Parameters.AddWithValue("@type", sourceType);
            cmd.Parameters.AddWithValue("@vendor", vendor);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new LootItem
                {
                    Id = reader.GetInt32(0),
                    Area = reader.GetString(1),
                    Name = reader.GetString(2),
                    Source = reader.GetString(3),
                    SourceType = reader.GetString(4),
                    Vendor = reader.GetString(5),
                    Tier = reader.GetInt32(6),
                    GameItemId = reader.GetInt64(7),
                    Collected = reader.GetInt32(8) == 1
                });
            }
            return list;
        }

        public void SetCollected(int id, bool collected)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE LootItems SET Collected = @collected WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@collected", collected ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }

        public int GetCollectedCount()
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM LootItems WHERE Collected = 1;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public bool HasBackup()
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM LootItems WHERE BackupCollected = 1;";
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        public void ResetAllCollected()
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var transaction = conn.BeginTransaction();
            using (var backupCmd = conn.CreateCommand())
            {
                backupCmd.Transaction = transaction;
                backupCmd.CommandText = "UPDATE LootItems SET BackupCollected = Collected;";
                backupCmd.ExecuteNonQuery();
            }

            using (var resetCmd = conn.CreateCommand())
            {
                resetCmd.Transaction = transaction;
                resetCmd.CommandText = "UPDATE LootItems SET Collected = 0;";
                resetCmd.ExecuteNonQuery();
            }

            transaction.Commit();
        }

        public void RestoreFromBackup()
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var transaction = conn.BeginTransaction();
            using (var restoreCmd = conn.CreateCommand())
            {
                restoreCmd.Transaction = transaction;
                restoreCmd.CommandText = "UPDATE LootItems SET Collected = BackupCollected;";
                restoreCmd.ExecuteNonQuery();
            }

            using (var clearCmd = conn.CreateCommand())
            {
                clearCmd.Transaction = transaction;
                clearCmd.CommandText = "UPDATE LootItems SET BackupCollected = 0;";
                clearCmd.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        public List<string> GetCollectedKeys()
        {
            var keys = new List<string>();
            if (!File.Exists(DbPath)) return keys;

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Area, Name, Source FROM LootItems WHERE Collected = 1 ORDER BY Id ASC;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                keys.Add($"{reader.GetString(0)}\u001F{reader.GetString(1)}\u001F{reader.GetString(2)}");
            return keys;
        }

        public void ApplyCollectedKeys(IEnumerable<string> keys)
        {
            if (!File.Exists(DbPath)) return;

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string k in keys)
                counts[k] = counts.TryGetValue(k, out int c) ? c + 1 : 1;

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            var idsToCheck = new List<int>();
            if (counts.Count > 0)
            {
                using var sel = conn.CreateCommand();
                sel.CommandText = "SELECT Id, Area, Name, Source FROM LootItems ORDER BY Id ASC;";
                using var r = sel.ExecuteReader();
                while (r.Read())
                {
                    string key = $"{r.GetString(1)}\u001F{r.GetString(2)}\u001F{r.GetString(3)}";
                    if (counts.TryGetValue(key, out int rem) && rem > 0)
                    {
                        idsToCheck.Add(r.GetInt32(0));
                        counts[key] = rem - 1;
                    }
                }
            }

            using var transaction = conn.BeginTransaction();
            using (var clearCmd = conn.CreateCommand())
            {
                clearCmd.Transaction = transaction;
                clearCmd.CommandText = "UPDATE LootItems SET Collected = 0, BackupCollected = 0;";
                clearCmd.ExecuteNonQuery();
            }

            if (idsToCheck.Count > 0)
            {
                using var upd = conn.CreateCommand();
                upd.Transaction = transaction;
                upd.CommandText = "UPDATE LootItems SET Collected = 1 WHERE Id = @id;";
                var pId = upd.Parameters.Add("@id", SqliteType.Integer);
                foreach (int id in idsToCheck)
                {
                    pId.Value = id;
                    upd.ExecuteNonQuery();
                }
            }

            transaction.Commit();
        }
    }
}