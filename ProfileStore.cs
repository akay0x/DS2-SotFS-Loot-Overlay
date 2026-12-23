using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DS2LootOverlay
{
    public sealed class CharacterProfileData
    {
        public string CharacterName { get; set; } = "";
        public int StartingClassId { get; set; } = 0;
        public List<string> CollectedKeys { get; set; } = new();
        public HashSet<string> DefeatedBossIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> MovedNpcs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<int> PinnedLootIds { get; set; } = new();
        public RunStatsData? RunStats { get; set; }
        public DateTime LastSavedUtc { get; set; } = DateTime.UtcNow;
    }

    public static class ProfileStore
    {
        public static readonly string ProfilesDir =
            Path.Combine(AppContext.BaseDirectory, "profiles");

        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

        public static bool HasAnyProfile()
        {
            if (!Directory.Exists(ProfilesDir)) return false;
            try { return Directory.EnumerateFiles(ProfilesDir, "*.json").Any(); }
            catch { return false; }
        }

        public static string GetProfilePath(string charName)
        {
            string safe = SanitizeFileName(charName);
            return Path.Combine(ProfilesDir, $"{safe}.json");
        }

        public static bool Exists(string charName) =>
            !string.IsNullOrWhiteSpace(charName) && File.Exists(GetProfilePath(charName));

        public static CharacterProfileData? Load(string charName)
        {
            if (string.IsNullOrWhiteSpace(charName)) return null;
            string path = GetProfilePath(charName);
            if (!File.Exists(path)) return null;

            try
            {
                string json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<CharacterProfileData>(json);
                if (data == null) return null;

                data.CharacterName = string.IsNullOrWhiteSpace(data.CharacterName) ? charName : data.CharacterName;
                data.CollectedKeys ??= new List<string>();
                data.PinnedLootIds ??= new List<int>();
                data.DefeatedBossIds = new HashSet<string>(
                    data.DefeatedBossIds ?? new HashSet<string>(),
                    StringComparer.OrdinalIgnoreCase);
                data.MovedNpcs = new Dictionary<string, string>(
                    data.MovedNpcs ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase);
                data.RunStats = RunStatsStore.Normalize(data.RunStats);
                return data;
            }
            catch
            {
                return null;
            }
        }

        public static int GetSavedStartingClassId(string charName) =>
            Load(charName)?.StartingClassId ?? 0;

        public static void Save(CharacterProfileData data)
        {
            if (data == null || string.IsNullOrWhiteSpace(data.CharacterName)) return;
            try
            {
                Directory.CreateDirectory(ProfilesDir);
                data.LastSavedUtc = DateTime.UtcNow;
                string path = GetProfilePath(data.CharacterName);
                File.WriteAllText(path, JsonSerializer.Serialize(data, JsonOpts));
            }
            catch { }
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "_default";
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (char ch in name.Trim())
                sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);

            string result = sb.ToString().Trim('.', ' ');
            return string.IsNullOrWhiteSpace(result) ? "_default" : result;
        }
    }
}