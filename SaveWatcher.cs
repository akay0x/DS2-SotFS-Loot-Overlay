using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace DS2LootOverlay
{
    public readonly record struct FarmTokenCounts(
        int LoyceSouls,
        int SunlightMedals,
        int DragonScales,
        int Awestones,
        int RatTails);

    public sealed record Sl2SlotInfo(string EntryName, string CharName);

    public sealed record SaveSyncStatus(
        bool Ok,
        string Message,
        string CharacterName,
        string SlotName,
        bool EstusFound,
        int EstusCurrent,
        int EstusMax,
        int EstusShardsInBag,
        int BoneDustInBag,
        int BoneDustBurnedRaw,
        int NewlyChecked,
        string EstusRawDebug,
        FarmTokenCounts Tokens = default);

    public sealed class SaveWatcher : IDisposable
    {
        private sealed record Bnd4Entry(string Name, long Size, long DataOffset);
        private sealed record SlotData(string EntryName, string CharName, byte[] Plain);

        private static readonly byte[] SotfsKey =
            HexToBytes("59 9F 9B 69 96 40 A5 52 36 EE 2D 70 83 5E C7 44");

        private const int InvStart = 0x1E20;
        private const int InvEnd = 0x10E20;
        private const int KeyStart = 0x10E24;
        private const int KeyEnd = 0x11E24;
        private const int InvStride = 0x10;
        private const int CharNameOffset = 0x03C4;

        private const uint EstusFlaskId = 0x0395E478;
        private const uint EstusShardId = 0x039B89C8;
        private const uint LoyceSoulId = 0x03D9B7C0;
        private const uint SunlightMedalId = 0x03B3E040;
        private const uint DragonScaleId = 0x03B40750;
        private const uint RatTailId = 0x03B42E60;
        private const uint AwestoneId = 0x03B45570;

        private static readonly HashSet<string> ManualOnlyNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Estus Flask Shard", "Sublime Bone Dust", "Fire Seed", "Brightbug",
            "Lifegem", "Radiant Lifegem", "Old Radiant Lifegem", "Elizabeth Mushroom",
            "Divine Blessing", "Fragrant Branch of Yore", "Soul Vessel", "Pharros' Lockstone",
            "Bonfire Ascetic", "Smelter Wedge", "Soul of a Giant", "Loyce Soul",
            "Human Effigy", "Homeward Bone", "Titanite Shard", "Large Titanite Shard",
            "Titanite Chunk", "Titanite Slab", "Twinkling Titanite", "Petrified Dragon Bone",
            "Torch", "Cracked Red Eye Orb", "Cracked Blue Eye Orb", "Simpleton's Spice",
            "Skeptic's Spice", "Smooth & Silky Stone", "Small Smooth & Silky Stone",
            "Petrified Something", "Dragon Scale"
        };

        private readonly string _dbPath;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly HashSet<uint> _autoTrackIds = new();
        private readonly HashSet<uint> _boneDustIds = new();
        private readonly Dictionary<uint, string> _itemNamesById = new();

        private string? _sl2Path;
        private string _lastCharName = "";
        private string _preferredSlotName = "";
        private List<Sl2SlotInfo> _discoveredSlots = new();
        private DateTime _lastWriteUtc = DateTime.MinValue;
        private long _lastLength = -1;
        private bool _autoEnabled = true;

        public event Action<SaveSyncStatus>? StatusUpdated;
        public event Action<string>? CharacterChanged;
        public event Action<IReadOnlyList<Sl2SlotInfo>>? SlotsDiscovered;
        public Func<string, int>? ResolveStartingClassId { get; set; }

        public string? Sl2Path => _sl2Path;
        public IReadOnlyList<Sl2SlotInfo> DiscoveredSlots => _discoveredSlots;

        public string PreferredSlotName
        {
            get => _preferredSlotName;
            set => _preferredSlotName = value ?? "";
        }

        public bool AutoEnabled
        {
            get => _autoEnabled;
            set
            {
                if (_autoEnabled == value) return;
                _autoEnabled = value;
                if (_autoEnabled)
                {
                    _lastWriteUtc = DateTime.MinValue;
                    _lastLength = -1;
                    Poll(force: true);
                }
            }
        }

        public SaveWatcher(string dbPath)
        {
            _dbPath = dbPath;
            _sl2Path = FindLatestSl2Path();
            ReloadTrackedIds();

            _timer = new System.Windows.Forms.Timer { Interval = 1500 };
            _timer.Tick += (_, _) => Poll(force: false);
        }

        public void Start()
        {
            _timer.Start();
            if (_autoEnabled) Poll(force: true);
            else RefreshSlotListOnly();
        }

        public void SetSl2Path(string path)
        {
            _sl2Path = path;
            _lastWriteUtc = DateTime.MinValue;
            _lastLength = -1;
            if (_autoEnabled) Poll(force: true);
            else RefreshSlotListOnly();
        }

        public void SetPreferredSlot(string slotName, bool syncNow)
        {
            _preferredSlotName = slotName ?? "";
            _lastCharName = "";
            _lastWriteUtc = DateTime.MinValue;
            _lastLength = -1;
            if (syncNow) Poll(force: true);
        }

        public void SyncNow()
        {
            ReloadTrackedIds();
            _lastCharName = "";
            Poll(force: true);
        }

        public void RefreshSlotListOnly()
        {
            if (string.IsNullOrWhiteSpace(_sl2Path) || !File.Exists(_sl2Path))
                _sl2Path = FindLatestSl2Path();
            if (string.IsNullOrWhiteSpace(_sl2Path) || !File.Exists(_sl2Path)) return;

            try
            {
                byte[] fileBytes = ReadSharedBytes(_sl2Path);
                var entries = ReadBnd4Entries(fileBytes);
                var activeSlots = ReadActiveSlots(fileBytes, entries);
                UpdateDiscoveredSlots(activeSlots);
            }
            catch { }
        }

        public void ReloadTrackedIds()
        {
            _autoTrackIds.Clear();
            _boneDustIds.Clear();
            _itemNamesById.Clear();

            if (!File.Exists(_dbPath)) return;

            using var conn = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly");
            conn.Open();

            var multiWorldIds = new HashSet<uint>();
            using (var multiCmd = conn.CreateCommand())
            {
                multiCmd.CommandText = @"
                    SELECT GameItemId FROM LootItems
                    WHERE GameItemId > 0 AND SourceType = 'World'
                    GROUP BY GameItemId
                    HAVING COUNT(*) > 1
                    UNION
                    SELECT GameItemId FROM LootItems
                    WHERE GameItemId > 0 AND SourceType = 'Boss'
                    GROUP BY GameItemId
                    HAVING COUNT(DISTINCT Area) > 1;";
                using var r = multiCmd.ExecuteReader();
                while (r.Read())
                {
                    long rawId = r.GetInt64(0);
                    if (rawId > 0 && rawId <= uint.MaxValue)
                        multiWorldIds.Add((uint)rawId);
                }
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT GameItemId, Name, Tier FROM LootItems WHERE GameItemId > 0;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                long rawId = reader.GetInt64(0);
                if (rawId <= 0 || rawId > uint.MaxValue) continue;
                uint id = (uint)rawId;
                string name = reader.GetString(1);
                int tier = reader.GetInt32(2);

                _itemNamesById[id] = name;

                if (name.Equals("Sublime Bone Dust", StringComparison.OrdinalIgnoreCase))
                    _boneDustIds.Add(id);

                if (tier >= 3 && !ManualOnlyNames.Contains(name) && !multiWorldIds.Contains(id))
                    _autoTrackIds.Add(id);
            }
        }

        private void UpdateDiscoveredSlots(List<SlotData> activeSlots)
        {
            _discoveredSlots = activeSlots
                .Select(s => new Sl2SlotInfo(s.EntryName, s.CharName))
                .ToList();
            SlotsDiscovered?.Invoke(_discoveredSlots);
        }

        private void Poll(bool force)
        {
            if (!_autoEnabled && !force) return;

            if (string.IsNullOrWhiteSpace(_sl2Path) || !File.Exists(_sl2Path))
            {
                _sl2Path = FindLatestSl2Path();
                if (_sl2Path == null)
                {
                    EmitError("DS2SOFS0000.sl2 not found (Settings -> Select .sl2 File).");
                    return;
                }
            }

            FileInfo fi;
            try { fi = new FileInfo(_sl2Path); }
            catch { return; }

            if (!force && fi.LastWriteTimeUtc == _lastWriteUtc && fi.Length == _lastLength)
                return;

            try
            {
                byte[] fileBytes = ReadSharedBytes(_sl2Path);
                var entries = ReadBnd4Entries(fileBytes);
                var activeSlots = ReadActiveSlots(fileBytes, entries);
                UpdateDiscoveredSlots(activeSlots);

                if (activeSlots.Count == 0)
                {
                    _lastWriteUtc = fi.LastWriteTimeUtc;
                    _lastLength = fi.Length;
                    Emit(new SaveSyncStatus(true, "No active character slot", "-", "-", false, 0, 0, 0, 0, 0, 0, "-"));
                    return;
                }

                SlotData slot = !string.IsNullOrWhiteSpace(_preferredSlotName)
                    ? (activeSlots.FirstOrDefault(s => s.EntryName.Equals(_preferredSlotName, StringComparison.OrdinalIgnoreCase)) ?? activeSlots[0])
                    : activeSlots[0];

                if (!string.IsNullOrWhiteSpace(slot.CharName) &&
                    !slot.CharName.Equals(_lastCharName, StringComparison.Ordinal))
                {
                    _lastCharName = slot.CharName;
                    CharacterChanged?.Invoke(slot.CharName);
                }

                var foundCounts = new Dictionary<uint, int>();
                bool estusFound = false;
                int estusCurrent = 0;
                int estusMax = 0;
                int estusShardsInBag = 0;
                int boneDustInBag = 0;
                int boneDustBurnedRaw = 0;
                string estusRaw = "none";
                int loyceBag = 0, medalsBag = 0, scalesBag = 0, awestonesBag = 0, tailsBag = 0;

                int maxOff = Math.Min(InvEnd - InvStride, slot.Plain.Length - InvStride);
                for (int off = InvStart; off <= maxOff; off += InvStride)
                {
                    uint rawId = BitConverter.ToUInt32(slot.Plain, off);
                    if (rawId == 0) continue;

                    uint id = RamWatcher.NormalizeTrackedItemId(rawId);
                    uint u8 = BitConverter.ToUInt32(slot.Plain, off + 8);
                    ushort qty16 = BitConverter.ToUInt16(slot.Plain, off + 8);
                    bool isEquipFloat = u8 >= 0x3F800000u && u8 <= 0x45000000u;

                    if (rawId == EstusFlaskId)
                    {
                        estusFound = true;
                        byte bQty = slot.Plain[off + 8];
                        byte bA = slot.Plain[off + 10];
                        byte bB = slot.Plain[off + 11];
                        byte bC = slot.Plain[off + 12];
                        estusCurrent = bA;
                        estusMax = bB;
                        boneDustBurnedRaw = bC;
                        estusRaw = $"qty={bQty} cur={bA} max={bB} bC={bC}";
                    }
                    else if (id == EstusShardId)
                    {
                        if (!isEquipFloat && qty16 < 100) estusShardsInBag += qty16;
                    }
                    else if (_boneDustIds.Contains(id))
                    {
                        if (!isEquipFloat && qty16 < 100) boneDustInBag += qty16;
                    }

                    if (!isEquipFloat && qty16 > 0 && qty16 <= 999)
                    {
                        if (id == LoyceSoulId) loyceBag += qty16;
                        else if (id == SunlightMedalId) medalsBag += qty16;
                        else if (id == DragonScaleId) scalesBag += qty16;
                        else if (id == AwestoneId) awestonesBag += qty16;
                        else if (id == RatTailId) tailsBag += qty16;
                    }

                    if (_autoTrackIds.Contains(id))
                    {
                        int uQty = (!isEquipFloat && qty16 > 0 && qty16 <= 99) ? qty16 : 1;
                        foundCounts[id] = foundCounts.TryGetValue(id, out int oldU) ? oldU + uQty : uQty;
                    }
                }

                int keyMax = Math.Min(KeyEnd - InvStride, slot.Plain.Length - InvStride);
                for (int off = KeyStart; off <= keyMax; off += InvStride)
                {
                    uint rawId = BitConverter.ToUInt32(slot.Plain, off);
                    if (rawId == 0) continue;

                    uint id = RamWatcher.NormalizeTrackedItemId(rawId);
                    ushort qty = BitConverter.ToUInt16(slot.Plain, off + 8);
                    if (qty == 0 || qty > 999) continue;

                    if (id == LoyceSoulId) loyceBag += qty;
                    else if (id == SunlightMedalId) medalsBag += qty;
                    else if (id == DragonScaleId) scalesBag += qty;
                    else if (id == AwestoneId) awestonesBag += qty;
                    else if (id == RatTailId) tailsBag += qty;

                    if (_autoTrackIds.Contains(id))
                        foundCounts[id] = foundCounts.TryGetValue(id, out int oldU) ? oldU + qty : qty;
                }

                int startClassId = ResolveStartingClassId?.Invoke(slot.CharName) ?? 0;
                var starterNames = RamWatcher.GetStarterEquipmentNames(startClassId);
                var foundIds = new HashSet<uint>();
                foreach (var kvp in foundCounts)
                {
                    bool isStarter = starterNames.Count > 0 &&
                                     _itemNamesById.TryGetValue(kvp.Key, out var itemName) &&
                                     starterNames.Contains(itemName);
                    if (isStarter && kvp.Value < 2) continue;
                    foundIds.Add(kvp.Key);
                }

                int newlyChecked = MarkCollectedInDb(foundIds);

                _lastWriteUtc = fi.LastWriteTimeUtc;
                _lastLength = fi.Length;

                int totalShards = (estusFound ? Math.Max(0, estusMax - 1) : 0) + estusShardsInBag;
                int burnedDust = estusFound && boneDustBurnedRaw >= 1 ? Math.Clamp(boneDustBurnedRaw - 1, 0, 5) : 0;
                string dustBagNote = boneDustInBag > 0 ? $" (bag:{boneDustInBag})" : "";
                string estusStr = estusFound
                    ? $"Estus +{burnedDust}/5{dustBagNote}  |  Shards {totalShards}/11"
                    : $"Estus: none  |  Shards {totalShards}/11";

                string msg = $"[SL2] {slot.CharName} ({slot.EntryName})  |  {estusStr}";
                if (newlyChecked > 0)
                    msg += $"  |  +{newlyChecked} checked";

                Emit(new SaveSyncStatus(
                    true, msg, slot.CharName, slot.EntryName,
                    estusFound, estusCurrent, estusMax, estusShardsInBag,
                    boneDustInBag, boneDustBurnedRaw, newlyChecked, estusRaw,
                    new FarmTokenCounts(loyceBag, medalsBag, scalesBag, awestonesBag, tailsBag)));
            }
            catch (IOException) { }
            catch (CryptographicException) { }
            catch (Exception ex) { EmitError($"SL2 read error: {ex.Message}"); }
        }

        private int MarkCollectedInDb(HashSet<uint> foundIds)
        {
            if (foundIds.Count == 0 || !File.Exists(_dbPath)) return 0;

            var validToMark = foundIds.Where(id => _autoTrackIds.Contains(id)).ToList();
            if (validToMark.Count == 0) return 0;

            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE LootItems SET Collected = 1 WHERE Collected = 0 AND GameItemId = @id AND Tier >= 3;";
            var pId = cmd.Parameters.Add("@id", SqliteType.Integer);

            int totalUpdated = 0;
            foreach (uint id in validToMark)
            {
                pId.Value = (long)id;
                totalUpdated += cmd.ExecuteNonQuery();
            }

            tx.Commit();
            return totalUpdated;
        }

        private static List<Bnd4Entry> ReadBnd4Entries(byte[] data)
        {
            if (data.Length < 0x40 || Encoding.ASCII.GetString(data, 0, 4) != "BND4")
                throw new InvalidDataException("Invalid BND4 save file.");

            int count = BitConverter.ToInt32(data, 0x0C);
            int start = (int)BitConverter.ToInt64(data, 0x10);
            int entrySize = (int)BitConverter.ToInt64(data, 0x20);
            bool unicode = data[0x30] != 0;

            var list = new List<Bnd4Entry>();
            for (int i = 0; i < count; i++)
            {
                int pos = start + i * entrySize;
                long size = BitConverter.ToInt64(data, pos + 0x08);
                long dataOffset = BitConverter.ToUInt32(data, pos + 0x10);
                uint nameOffset = BitConverter.ToUInt32(data, pos + 0x14);
                string name = ReadNullString(data, (int)nameOffset, unicode);
                list.Add(new Bnd4Entry(name, size, dataOffset));
            }
            return list;
        }

        private static List<SlotData> ReadActiveSlots(byte[] fileBytes, List<Bnd4Entry> entries)
        {
            var result = new List<SlotData>();
            for (int slotNum = 1; slotNum <= 10; slotNum++)
            {
                string target = $"USER_DATA{slotNum:000}";
                var entry = entries.FirstOrDefault(e => e.Name.Equals(target, StringComparison.OrdinalIgnoreCase));
                if (entry == null || entry.Size <= 0x30) continue;

                byte[] plain = DecryptAndVerify(fileBytes, entry);
                double zr = ComputeZeroRatio(plain);
                if (zr < 0.25) continue;

                string name = ReadNullString(plain, CharNameOffset, unicode: true, maxChars: 16).Trim();
                if (string.IsNullOrWhiteSpace(name)) continue;

                result.Add(new SlotData(entry.Name, name, plain));
            }
            return result;
        }

        private static byte[] DecryptAndVerify(byte[] fileBytes, Bnd4Entry entry)
        {
            int off = (int)entry.DataOffset;
            int size = (int)entry.Size;

            byte[] storedMd5 = new byte[16];
            Buffer.BlockCopy(fileBytes, off, storedMd5, 0, 16);

            using (var md5 = MD5.Create())
            {
                byte[] actual = md5.ComputeHash(fileBytes, off + 0x10, size - 0x10);
                if (!actual.AsSpan().SequenceEqual(storedMd5))
                    throw new CryptographicException("MD5 mismatch (save may be mid-write).");
            }

            byte[] iv = new byte[16];
            Buffer.BlockCopy(fileBytes, off + 0x10, iv, 0, 16);

            int cipherLen = size - 0x20;
            cipherLen -= cipherLen % 16;

            using var aes = Aes.Create();
            aes.KeySize = 128;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.None;
            aes.Key = SotfsKey;
            aes.IV = iv;

            using var dec = aes.CreateDecryptor();
            return dec.TransformFinalBlock(fileBytes, off + 0x20, cipherLen);
        }

        private static string? FindLatestSl2Path()
        {
            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DarkSoulsII");
            if (!Directory.Exists(root)) return null;

            return Directory.GetFiles(root, "DS2SOFS0000.sl2", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }

        private static byte[] ReadSharedBytes(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var ms = new MemoryStream();
            fs.CopyTo(ms);
            return ms.ToArray();
        }

        private static double ComputeZeroRatio(byte[] data)
        {
            if (data.Length == 0) return 0;
            int zeros = 0;
            for (int i = 0; i < data.Length; i++)
                if (data[i] == 0) zeros++;
            return (double)zeros / data.Length;
        }

        private static string ReadNullString(byte[] data, int offset, bool unicode, int maxChars = 64)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < maxChars; i++)
            {
                if (unicode)
                {
                    if (offset + i * 2 + 1 >= data.Length) break;
                    ushort c = BitConverter.ToUInt16(data, offset + i * 2);
                    if (c == 0) break;
                    if (!char.IsControl((char)c)) sb.Append((char)c);
                }
                else
                {
                    if (offset + i >= data.Length) break;
                    byte b = data[offset + i];
                    if (b == 0) break;
                    if (!char.IsControl((char)b)) sb.Append((char)b);
                }
            }
            return sb.ToString();
        }

        private static byte[] HexToBytes(string hex)
        {
            string[] parts = hex.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            byte[] bytes = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                bytes[i] = Convert.ToByte(parts[i], 16);
            return bytes;
        }

        private void Emit(SaveSyncStatus status) => StatusUpdated?.Invoke(status);
        private void EmitError(string message) => Emit(new SaveSyncStatus(false, message, "-", "-", false, 0, 0, 0, 0, 0, 0, "-"));

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
        }
    }
}