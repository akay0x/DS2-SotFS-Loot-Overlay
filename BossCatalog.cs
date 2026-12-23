using System;
using System.Collections.Generic;
using System.Linq;

namespace DS2LootOverlay
{
    public enum BossSection
    {
        BaseGame = 0,
        SunkenKing = 1,
        OldIronKing = 2,
        IvoryKing = 3
    }

    public sealed record BossTradeInfo(string ItemName, string Trader, bool IsNgPlusSoul = false);

    public sealed record BossDefinition(
        string Id,
        string Name,
        string Area,
        BossSection Section,
        bool IsMajor, // 4 Lord Souls + Base Endgame/Pinnacle + DLC Pinnacle bosses
        int NgMaxHp,
        int NgSouls,
        string SoulName,
        string Notes,
        BossTradeInfo[] Trades)
    {
        public bool IsDlc => Section != BossSection.BaseGame;
    }

    public sealed record MovableNpcRule(string MatchToken, string DisplayName, string[] Destinations);

    public static class BossCatalog
    {
        public static readonly IReadOnlyList<BossDefinition> All = new BossDefinition[]
        {
            // --- BASE GAME (32) ---
            new("last_giant", "The Last Giant", "Forest of Fallen Giants", BossSection.BaseGame, false, 2530, 10000, "Soul of the Last Giant", "",
                new[] { new BossTradeInfo("Giant Stone Axe", "Straid") }),

            new("pursuer", "The Pursuer", "Forest of Fallen Giants", BossSection.BaseGame, false, 3110, 17000, "Soul of the Pursuer", "",
                new[] { new BossTradeInfo("Pursuer's Ultra Greatsword", "Straid"), new BossTradeInfo("Pursuer's Greatshield", "Straid") }),

            new("dragonrider", "Dragonrider", "Heide's Tower of Flame", BossSection.BaseGame, false, 3050, 12000, "Dragonrider Soul", "",
                new[] { new BossTradeInfo("Dragonrider's Halberd", "Straid"), new BossTradeInfo("Dragonrider Twinblade", "Straid"), new BossTradeInfo("Dragonrider Bow", "Straid"), new BossTradeInfo("Dragonrider Greatshield", "Straid") }),

            new("old_dragonslayer", "Old Dragonslayer", "Cathedral of Blue", BossSection.BaseGame, false, 2880, 20000, "Old Dragonslayer Soul", "",
                new[] { new BossTradeInfo("Dragonslayer Spear", "Ornifex") }),

            new("flexile_sentry", "Flexile Sentry", "No-man's Wharf", BossSection.BaseGame, false, 3150, 14000, "Flexile Sentry Soul", "",
                new[] { new BossTradeInfo("Warped Sword", "Straid"), new BossTradeInfo("Arced Sword", "Straid"), new BossTradeInfo("Barbed Club", "Straid") }),

            new("ruin_sentinels", "Ruin Sentinels", "The Lost Bastille", BossSection.BaseGame, false, 3010, 33000, "Ruin Sentinel Soul", "3x Boss",
                new[] { new BossTradeInfo("Heavy Homing Soul Arrow", "Straid") }),

            new("belfry_gargoyles", "Belfry Gargoyles", "Belfry Luna", BossSection.BaseGame, false, 1400, 25000, "Belfry Gargoyle Soul", "Multi-Boss",
                new[] { new BossTradeInfo("Gargoyle Bident", "Straid") }),

            new("lost_sinner", "The Lost Sinner", "Sinner's Rise", BossSection.BaseGame, true, 4000, 45000, "Soul of the Lost Sinner", "Great Soul · NG+: Old Witch Soul",
                new[] { new BossTradeInfo("Lost Sinner's Sword", "Ornifex"), new BossTradeInfo("Chaos Blade", "Ornifex", true), new BossTradeInfo("Flame Weapon", "Straid", true) }),

            new("executioners_chariot", "Executioner's Chariot", "Huntsman's Copse", BossSection.BaseGame, false, 4010, 19000, "Executioner's Chariot Soul", "Undead Purgatory",
                new[] { new BossTradeInfo("Chariot Lance", "Straid"), new BossTradeInfo("Shield Crossbow", "Straid") }),

            new("skeleton_lords", "Skeleton Lords", "Huntsman's Copse", BossSection.BaseGame, false, 1430, 15000, "Skeleton Lord's Soul", "3x Boss",
                new[] { new BossTradeInfo("Roaring Halberd", "Straid") }),

            new("covetous_demon", "Covetous Demon", "Earthen Peak", BossSection.BaseGame, false, 2470, 13000, "Covetous Demon Soul", "",
                new[] { new BossTradeInfo("Bone Scythe", "Straid") }),

            new("mytha", "Mytha, the Baneful Queen", "Earthen Peak", BossSection.BaseGame, false, 3570, 20000, "Mytha, the Baneful Queen Soul", "",
                new[] { new BossTradeInfo("Mytha's Bent Blade", "Straid") }),

            new("smelter_demon", "Smelter Demon", "Iron Keep", BossSection.BaseGame, false, 5230, 32000, "Smelter Demon Soul", "",
                new[] { new BossTradeInfo("Smelter Sword", "Straid") }),

            new("old_iron_king", "Old Iron King", "Iron Keep", BossSection.BaseGame, true, 6330, 48000, "Old Iron King Soul", "Great Soul · NG+: Old King Soul",
                new[] { new BossTradeInfo("Iron King Hammer", "Ornifex"), new BossTradeInfo("Dragonslayer Greatbow", "Ornifex", true), new BossTradeInfo("Blinding Bolt", "Straid", true) }),

            new("royal_rat_vanguard", "Royal Rat Vanguard", "Grave of Saints", BossSection.BaseGame, false, 1600, 11000, "Royal Rat Vanguard Soul", "",
                new[] { new BossTradeInfo("Toxic Mist", "Straid") }),

            new("the_rotten", "The Rotten", "Black Gulch", BossSection.BaseGame, true, 5600, 47000, "Soul of the Rotten", "Great Soul · NG+: Old Dead One Soul",
                new[] { new BossTradeInfo("Butcher's Knife", "Ornifex"), new BossTradeInfo("Crypt Blacksword", "Ornifex", true), new BossTradeInfo("Numbness", "Straid", true) }),

            new("scorpioness_najka", "Scorpioness Najka", "Shaded Woods", BossSection.BaseGame, false, 3700, 23000, "Scorpioness Najka Soul", "",
                new[] { new BossTradeInfo("Soul Shower", "Straid") }),

            new("royal_rat_authority", "Royal Rat Authority", "Doors of Pharros", BossSection.BaseGame, false, 3230, 14000, "Royal Rat Authority Soul", "",
                new[] { new BossTradeInfo("Acid Surge", "Straid") }),

            new("prowling_magus", "Prowling Magus & Congregation", "Brightstone Cove Tseldora", BossSection.BaseGame, false, 980, 7000, "", "No Boss Soul (Titanite Slab)",
                Array.Empty<BossTradeInfo>()),

            new("freja", "The Duke's Dear Freja", "Brightstone Cove Tseldora", BossSection.BaseGame, true, 4220, 42000, "Soul of the Duke's Dear Freja", "Great Soul · NG+: Old Paledrake Soul",
                new[] { new BossTradeInfo("Spider's Silk", "Ornifex"), new BossTradeInfo("Spider Fang", "Ornifex"), new BossTradeInfo("Moonlight Greatsword", "Ornifex", true), new BossTradeInfo("Crystal Soul Spear", "Straid", true) }),

            new("twin_dragonriders", "Twin Dragonriders", "Drangleic Castle", BossSection.BaseGame, false, 2960, 26000, "Dragonrider Soul", "2x Boss",
                new[] { new BossTradeInfo("Dragonrider's Halberd", "Straid"), new BossTradeInfo("Dragonrider Twinblade", "Straid"), new BossTradeInfo("Dragonrider Bow", "Straid"), new BossTradeInfo("Dragonrider Greatshield", "Straid") }),

            new("looking_glass_knight", "Looking Glass Knight", "Drangleic Castle", BossSection.BaseGame, false, 5110, 25500, "Looking Glass Knight Soul", "",
                new[] { new BossTradeInfo("Thorned Greatsword", "Ornifex"), new BossTradeInfo("King's Mirror", "Ornifex") }),

            new("demon_of_song", "Demon of Song", "Shrine of Amana", BossSection.BaseGame, false, 6180, 26000, "Demon of Song Soul", "",
                new[] { new BossTradeInfo("Spotted Whip", "Straid") }),

            new("velstadt", "Velstadt, the Royal Aegis", "Undead Crypt", BossSection.BaseGame, false, 6430, 50000, "Soul of Velstadt", "",
                new[] { new BossTradeInfo("Sacred Chime Hammer", "Ornifex"), new BossTradeInfo("Sacred Oath", "Straid") }),

            new("vendrick", "Vendrick", "Undead Crypt", BossSection.BaseGame, false, 11450, 90000, "Soul of the King", "Soul picked up in Shrine of Amana",
                new[] { new BossTradeInfo("Ruler's Sword", "Ornifex"), new BossTradeInfo("King's Ultra Greatsword", "Ornifex"), new BossTradeInfo("King's Shield", "Ornifex") }),

            new("guardian_dragon", "Guardian Dragon", "Aldia's Keep", BossSection.BaseGame, false, 5270, 37000, "Guardian Dragon Soul", "",
                new[] { new BossTradeInfo("Spitfire Spear", "Ornifex"), new BossTradeInfo("Drakewing Ultra Greatsword", "Ornifex") }),

            new("ancient_dragon", "Ancient Dragon", "Dragon Shrine", BossSection.BaseGame, false, 19840, 120000, "", "Drops Soul of a Giant + Petrified Dragon Bone",
                Array.Empty<BossTradeInfo>()),

            new("giant_lord", "Giant Lord", "Giant Memories", BossSection.BaseGame, false, 7000, 75000, "Giant Lord Soul", "",
                new[] { new BossTradeInfo("Repel", "Straid") }),

            new("darklurker", "Darklurker", "Dark Chasm of Old", BossSection.BaseGame, true, 4410, 22000, "Darklurker Soul", "Pilgrims of Dark",
                new[] { new BossTradeInfo("Lifedrain Patch", "Straid") }),

            new("throne_watcher_defender", "Throne Watcher & Defender", "Throne of Want", BossSection.BaseGame, false, 3440, 68000, "Throne Watcher & Defender Souls", "2x Boss",
                new[] { new BossTradeInfo("Watcher Greatsword", "Ornifex"), new BossTradeInfo("Watcher's Shield", "Ornifex"), new BossTradeInfo("Defender Greatsword", "Ornifex"), new BossTradeInfo("Defender's Shield", "Ornifex") }),

            new("nashandra", "Nashandra", "Throne of Want", BossSection.BaseGame, true, 8820, 90000, "Soul of Nashandra", "Final Boss",
                new[] { new BossTradeInfo("Scythe of Want", "Ornifex"), new BossTradeInfo("Bow of Want", "Ornifex"), new BossTradeInfo("Chime of Want", "Ornifex") }),

            new("aldia", "Aldia, Scholar of the First Sin", "Throne of Want", BossSection.BaseGame, true, 9750, 0, "", "No Boss Soul",
                Array.Empty<BossTradeInfo>()),

            // --- SUNKEN KING DLC (3) ---
            new("elana", "Elana, the Squalid Queen", "Shulva / Dragon's Sanctum", BossSection.SunkenKing, false, 9280, 72000, "Soul of Elana, Squalid Queen", "",
                new[] { new BossTradeInfo("Wrathful Axe", "Ornifex") }),

            new("sinh", "Sinh, the Slumbering Dragon", "Shulva / Dragon's Sanctum", BossSection.SunkenKing, true, 10030, 84000, "Soul of Sinh, the Slumbering Dragon", "",
                new[] { new BossTradeInfo("Yorgh's Spear", "Ornifex") }),

            new("gank_squad", "Graverobber, Varg & Cerah", "Shulva / Dragon's Sanctum", BossSection.SunkenKing, false, 2800, 60000, "", "Cave of the Dead (3x Boss, no soul)",
                Array.Empty<BossTradeInfo>()),

            // --- OLD IRON KING DLC (3) ---
            new("fume_knight", "Fume Knight", "Brume Tower", BossSection.OldIronKing, true, 10070, 84000, "Soul of the Fume Knight", "",
                new[] { new BossTradeInfo("Fume Sword", "Ornifex"), new BossTradeInfo("Fume Ultra Greatsword", "Ornifex") }),

            new("blue_smelter", "Blue Smelter Demon", "Iron Passage", BossSection.OldIronKing, false, 6060, 75000, "Smelter Demon Soul", "",
                new[] { new BossTradeInfo("Aged Smelter Sword", "Ornifex") }),

            new("sir_alonne", "Sir Alonne", "Memory of the Old Iron King", BossSection.OldIronKing, true, 7990, 80000, "Soul of Sir Alonne", "",
                new[] { new BossTradeInfo("Bewitched Alonne Sword", "Ornifex") }),

            // --- IVORY KING DLC (3) ---
            new("aava", "Aava, the King's Pet", "Frozen Eleum Loyce", BossSection.IvoryKing, false, 7080, 78000, "Soul of Aava, the King's Pet", "",
                new[] { new BossTradeInfo("Ivory Straight Sword", "Ornifex") }),

            new("burnt_ivory_king", "Burnt Ivory King", "Frozen Eleum Loyce", BossSection.IvoryKing, true, 8040, 92000, "Soul of the Ivory King", "",
                new[] { new BossTradeInfo("Ivory King Ultra Greatsword", "Ornifex") }),

            new("lud_zallen", "Lud & Zallen, the King's Pets", "Frigid Outskirts", BossSection.IvoryKing, false, 4640, 56000, "Souls of Lud & Zallen", "2x Boss",
                new[] { new BossTradeInfo("Loyce Greatsword", "Ornifex"), new BossTradeInfo("Loyce Shield", "Ornifex") })
        };

        public static string GetSectionTitle(BossSection section) => section switch
        {
            BossSection.BaseGame => "── BASE GAME ──",
            BossSection.SunkenKing => "── CROWN OF THE SUNKEN KING ──",
            BossSection.OldIronKing => "── CROWN OF THE OLD IRON KING ──",
            BossSection.IvoryKing => "── CROWN OF THE IVORY KING ──",
            _ => ""
        };

        public static BossDefinition? Match(string? bossName, int maxHp, string? area)
        {
            if (!string.IsNullOrWhiteSpace(bossName))
            {
                var byName = All.FirstOrDefault(b => b.Name.Equals(bossName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (byName != null) return byName;

                var partial = All.FirstOrDefault(b =>
                    b.Name.Contains(bossName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    bossName.Trim().Contains(b.Name, StringComparison.OrdinalIgnoreCase));
                if (partial != null) return partial;
            }

            if (maxHp > 0)
            {
                var byHp = All.FirstOrDefault(b => b.NgMaxHp == maxHp);
                if (byHp != null) return byHp;
            }

            if (!string.IsNullOrWhiteSpace(area))
            {
                var inArea = All.Where(b => b.Area.Equals(area.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (inArea.Count == 1) return inArea[0];
            }

            return null;
        }
    }

    public static class MovableNpcCatalog
    {
        // Only NPCs that actually open a shop in their starting area and later relocate
        public static readonly IReadOnlyList<MovableNpcRule> Rules = new MovableNpcRule[]
        {
            new("Melentia",   "Merchant Hag Melentia",  new[] { "Majula" }),
            new("Licia",      "Licia of Lindeldt",      new[] { "Majula" }),
            new("Carhillion", "Carhillion of the Fold", new[] { "Majula" }),
            new("Chloanne",   "Stone Trader Chloanne",  new[] { "Majula" }),
            new("Gilligan",   "Laddersmith Gilligan",   new[] { "Majula" }),
            new("Gavlan",     "Lonesome Gavlan",        new[] { "Harvest Valley", "Doors of Pharros" }),
            new("Grandahl",   "Darkdiver Grandahl",     new[] { "Black Gulch", "Drangleic Castle" })
        };

        public static MovableNpcRule? FindRule(string vendorName)
        {
            if (string.IsNullOrWhiteSpace(vendorName)) return null;
            return Rules.FirstOrDefault(r => vendorName.Contains(r.MatchToken, StringComparison.OrdinalIgnoreCase));
        }
    }
}