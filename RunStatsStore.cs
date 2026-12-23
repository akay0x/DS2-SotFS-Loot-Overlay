using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DS2LootOverlay
{
    public sealed class AreaRunStat
    {
        public int Deaths { get; set; }
        public int Hits { get; set; }
    }

    public sealed class BossLogEntry
    {
        public string BossName { get; set; } = "";
        public string Area { get; set; } = "";
        public int MaxHp { get; set; }
        public int Attempts { get; set; }
        public int KillHits { get; set; }
        public double KillSeconds { get; set; }
        public string TimestampUtc { get; set; } = "";
    }

    public sealed class RunStatsData
    {
        public int TotalDeaths { get; set; }
        public int TotalHits { get; set; }
        public Dictionary<string, AreaRunStat> AreaStats { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> PendingBossAttempts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<BossLogEntry> BossLogs { get; set; } = new();
    }

    public sealed class RunStatsStore
    {
        private readonly string _path;
        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

        public RunStatsData Data { get; private set; } = new();
        public bool UseStandaloneFile { get; set; } = true;
        public event Action? StatsChanged;

        public string ActiveBossName { get; private set; } = "";
        public string ActiveBossArea { get; private set; } = "";
        public bool IsBossInArena { get; private set; }
        public int ActiveBossAttempts { get; private set; }
        public int ActiveBossAttemptHits { get; private set; }
        public int ActiveBossCurHp { get; private set; }
        public int ActiveBossMaxHp { get; private set; }
        public DateTime ActiveBossAttemptStartUtc { get; private set; }

        public RunStatsStore()
        {
            _path = Path.Combine(AppContext.BaseDirectory, "run_stats.json");
            Load();
        }

        public static RunStatsData Normalize(RunStatsData? src)
        {
            var d = src ?? new RunStatsData();
            d.AreaStats = new Dictionary<string, AreaRunStat>(
                d.AreaStats ?? new Dictionary<string, AreaRunStat>(),
                StringComparer.OrdinalIgnoreCase);
            d.PendingBossAttempts = new Dictionary<string, int>(
                d.PendingBossAttempts ?? new Dictionary<string, int>(),
                StringComparer.OrdinalIgnoreCase);
            d.BossLogs ??= new List<BossLogEntry>();
            return d;
        }

        public void Load()
        {
            if (!File.Exists(_path))
            {
                Data = new RunStatsData();
                return;
            }

            try
            {
                string json = File.ReadAllText(_path);
                Data = Normalize(JsonSerializer.Deserialize<RunStatsData>(json));
            }
            catch
            {
                Data = new RunStatsData();
            }
        }

        public void LoadFromData(RunStatsData? data)
        {
            Data = Normalize(data);
            IsBossInArena = false;
            ActiveBossName = "";
            ActiveBossArea = "";
            ActiveBossAttempts = 0;
            ActiveBossAttemptHits = 0;
            ActiveBossCurHp = 0;
            ActiveBossMaxHp = 0;
        }

        public void Save()
        {
            if (UseStandaloneFile)
            {
                try
                {
                    File.WriteAllText(_path, JsonSerializer.Serialize(Data, JsonOpts));
                }
                catch
                {
                    // Ignore transient file lock
                }
            }
            StatsChanged?.Invoke();
        }

        public AreaRunStat GetAreaStat(string area)
        {
            string key = string.IsNullOrWhiteSpace(area) ? "Unknown" : area;
            if (!Data.AreaStats.TryGetValue(key, out var stat))
            {
                stat = new AreaRunStat();
                Data.AreaStats[key] = stat;
            }
            return stat;
        }

        public (int Deaths, int Hits) PeekAreaStat(string area)
        {
            if (string.IsNullOrWhiteSpace(area)) return (0, 0);
            return Data.AreaStats.TryGetValue(area, out var s) ? (s.Deaths, s.Hits) : (0, 0);
        }

        public void RecordHit(string area)
        {
            Data.TotalHits++;
            GetAreaStat(area).Hits++;

            if (IsBossInArena)
                ActiveBossAttemptHits++;

            Save();
        }

        public void RecordDeath(string area)
        {
            Data.TotalDeaths++;
            GetAreaStat(area).Deaths++;

            if (IsBossInArena)
            {
                IsBossInArena = false;
                ActiveBossAttemptHits = 0;
                ActiveBossCurHp = 0;
                ActiveBossMaxHp = 0;
            }

            Save();
        }

        public void AdjustHits(string area, int delta)
        {
            Data.TotalHits = Math.Max(0, Data.TotalHits + delta);
            var a = GetAreaStat(area);
            a.Hits = Math.Max(0, a.Hits + delta);
            if (IsBossInArena)
                ActiveBossAttemptHits = Math.Max(0, ActiveBossAttemptHits + delta);
            Save();
        }

        public void AdjustDeaths(string area, int delta)
        {
            Data.TotalDeaths = Math.Max(0, Data.TotalDeaths + delta);
            var a = GetAreaStat(area);
            a.Deaths = Math.Max(0, a.Deaths + delta);
            Save();
        }

        public void EnterBossArena(string bossName, string area, int curHp = 0, int maxHp = 0)
        {
            string cleanName = string.IsNullOrWhiteSpace(bossName) ? $"Boss ({area})" : bossName.Trim();
            string cleanArea = string.IsNullOrWhiteSpace(area) ? "Unknown" : area;

            Data.PendingBossAttempts.TryGetValue(cleanName, out int prevAttempts);
            int nextAttempt = prevAttempts + 1;
            Data.PendingBossAttempts[cleanName] = nextAttempt;

            ActiveBossName = cleanName;
            ActiveBossArea = cleanArea;
            ActiveBossAttempts = nextAttempt;
            ActiveBossAttemptHits = 0;
            ActiveBossCurHp = curHp;
            ActiveBossMaxHp = maxHp;
            ActiveBossAttemptStartUtc = DateTime.UtcNow;
            IsBossInArena = true;
            Save();
        }

        public void UpdateActiveBossHp(int curHp, int maxHp)
        {
            if (!IsBossInArena) return;
            ActiveBossCurHp = Math.Max(0, curHp);
            if (maxHp > 0) ActiveBossMaxHp = maxHp;
        }

        public void LeaveBossArenaWithoutKill()
        {
            if (!IsBossInArena) return;
            if (Data.PendingBossAttempts.TryGetValue(ActiveBossName, out int att))
            {
                if (att <= 1) Data.PendingBossAttempts.Remove(ActiveBossName);
                else Data.PendingBossAttempts[ActiveBossName] = att - 1;
            }

            IsBossInArena = false;
            ActiveBossAttemptHits = 0;
            ActiveBossCurHp = 0;
            ActiveBossMaxHp = 0;
            Save();
        }

        public BossLogEntry? CompleteBossKill()
        {
            if (!IsBossInArena) return null;

            double secs = Math.Max(0, (DateTime.UtcNow - ActiveBossAttemptStartUtc).TotalSeconds);
            var entry = new BossLogEntry
            {
                BossName = ActiveBossName,
                Area = ActiveBossArea,
                MaxHp = ActiveBossMaxHp,
                Attempts = ActiveBossAttempts,
                KillHits = ActiveBossAttemptHits,
                KillSeconds = Math.Round(secs, 1),
                TimestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
            };

            Data.BossLogs.Add(entry);
            Data.PendingBossAttempts.Remove(ActiveBossName);

            IsBossInArena = false;
            ActiveBossName = "";
            ActiveBossArea = "";
            ActiveBossAttempts = 0;
            ActiveBossAttemptHits = 0;
            ActiveBossCurHp = 0;
            ActiveBossMaxHp = 0;

            Save();
            return entry;
        }

        public void CancelBoss()
        {
            if (!string.IsNullOrEmpty(ActiveBossName))
                Data.PendingBossAttempts.Remove(ActiveBossName);

            IsBossInArena = false;
            ActiveBossName = "";
            ActiveBossArea = "";
            ActiveBossAttempts = 0;
            ActiveBossAttemptHits = 0;
            ActiveBossCurHp = 0;
            ActiveBossMaxHp = 0;
            Save();
        }

        public TimeSpan GetActiveBossElapsed() =>
            IsBossInArena ? DateTime.UtcNow - ActiveBossAttemptStartUtc : TimeSpan.Zero;

        public void ResetAll()
        {
            Data = new RunStatsData();
            IsBossInArena = false;
            ActiveBossName = "";
            ActiveBossArea = "";
            ActiveBossAttempts = 0;
            ActiveBossAttemptHits = 0;
            ActiveBossCurHp = 0;
            ActiveBossMaxHp = 0;
            Save();
        }

        public string ExportSummaryTxt(string charName, int soulMemory, int collectedCount, int totalItems)
        {
            string outPath = Path.Combine(
                AppContext.BaseDirectory,
                $"run_summary_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

            var (tier, range, _) = SoulMemoryHelper.GetTierInfo(soulMemory);

            var sb = new StringBuilder();
            sb.AppendLine("==========================================");
            sb.AppendLine("  DS2: SotFS Run Summary");
            sb.AppendLine("==========================================");
            sb.AppendLine($"Character   : {(string.IsNullOrWhiteSpace(charName) ? "-" : charName)}");
            sb.AppendLine($"Date        : {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Soul Memory : {soulMemory:N0} (Tier {tier}: {range})");
            sb.AppendLine($"Loot        : {collectedCount} / {totalItems}");
            sb.AppendLine($"Total Deaths: {Data.TotalDeaths}");
            sb.AppendLine($"Total Hits  : {Data.TotalHits}");
            sb.AppendLine();

            sb.AppendLine("--- BOSS LOG (HP, Attempts & Kill-Attempt Hits) ---");
            if (Data.BossLogs.Count == 0)
            {
                sb.AppendLine("  (No boss kills logged)");
            }
            else
            {
                foreach (var b in Data.BossLogs)
                {
                    var ts = TimeSpan.FromSeconds(b.KillSeconds);
                    string hpStr = b.MaxHp > 0 ? b.MaxHp.ToString() : "-";
                    sb.AppendLine(
                        $"  {b.BossName,-28} | HP: {hpStr,6} | Area: {b.Area,-24} | Att: {b.Attempts,2} | Kill Hits: {b.KillHits,2} | Time: {(int)ts.TotalMinutes:00}:{ts.Seconds:00}");
                }
            }
            sb.AppendLine();

            sb.AppendLine("--- AREA DEATHS & HITS ---");
            if (Data.AreaStats.Count == 0)
            {
                sb.AppendLine("  (No area stats recorded)");
            }
            else
            {
                foreach (var kvp in Data.AreaStats.OrderByDescending(x => x.Value.Deaths).ThenByDescending(x => x.Value.Hits))
                {
                    sb.AppendLine($"  {kvp.Key,-32} | Deaths: {kvp.Value.Deaths,3} | Hits: {kvp.Value.Hits,4}");
                }
            }

            File.WriteAllText(outPath, sb.ToString());
            return outPath;
        }
    }

    public static class SoulMemoryHelper
    {
        private static readonly int[] TierMax =
        {
            9_999, 19_999, 29_999, 39_999, 49_999, 69_999, 89_999, 109_999, 129_999, 149_999,
            179_999, 209_999, 239_999, 269_999, 299_999, 349_999, 399_999, 449_999, 499_999, 599_999,
            699_999, 799_999, 899_999, 999_999, 1_099_999, 1_199_999, 1_299_999, 1_399_999, 1_499_999, 1_749_999,
            1_999_999, 2_249_999, 2_499_999, 2_749_999, 2_999_999, 4_999_999, 6_999_999, 8_999_999, 11_999_999, 14_999_999,
            19_999_999, 29_999_999, 44_999_999, 359_999_999, int.MaxValue
        };

        public static (int Tier, string RangeLabel, string MatchInfo) GetTierInfo(int sm)
        {
            if (sm < 0) sm = 0;
            int idx = 0;
            while (idx < TierMax.Length - 1 && sm > TierMax[idx]) idx++;

            int tier = idx + 1;
            int min = idx == 0 ? 0 : TierMax[idx - 1] + 1;
            int max = TierMax[idx];

            string range = max == int.MaxValue
                ? $"{FormatCompact(min)}+"
                : $"{FormatCompact(min)} - {FormatCompact(max)}";

            int wsMin = Math.Max(1, tier - 3);
            int wsMax = Math.Min(45, tier + 1);
            int redMax = Math.Min(45, tier + 4);

            return (tier, range, $"White Sign: T{wsMin}-T{wsMax}  |  Red Orb: T{tier}-T{redMax}");
        }

        public static string FormatCompact(int value)
        {
            if (value >= 1_000_000) return $"{value / 1_000_000.0:0.##}M";
            if (value >= 1_000) return $"{value / 1_000.0:0.#}k";
            return value.ToString();
        }
    }

    public static class AgilityHelper
    {
        public static (int Agl, int RollIframes, string NextHint) GetInfo(int adp, int atn)
        {
            int s = adp * 3 + atn;
            int agl;
            if (s <= 20) agl = 85;
            else if (s <= 120) agl = 80 + (s / 4);
            else agl = Math.Min(120, 110 + (int)((s - 120) / 27.6));

            int iframes = agl switch
            {
                >= 116 => 16,
                >= 114 => 15,
                >= 111 => 14,
                >= 105 => 13,
                >= 99 => 12,
                >= 96 => 11,
                >= 92 => 10,
                >= 88 => 9,
                >= 86 => 8,
                _ => 7
            };

            string nextHint = agl switch
            {
                < 88 => "Next: 88 (9f)",
                < 92 => "Next: 92 (10f)",
                < 96 => "Next: 96 (11f / DS1)",
                < 99 => "Next: 99 (12f)",
                < 105 => "Next: 105 (13f / DS3)",
                < 111 => "Next: 111 (14f)",
                _ => "Max practical"
            };

            return (agl, iframes, nextHint);
        }
    }
}