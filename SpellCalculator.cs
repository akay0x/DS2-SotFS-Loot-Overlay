using System;
using System.Collections.Generic;

namespace DS2LootOverlay
{
    public enum SpellSchool
    {
        Sorcery = 0,
        Miracle = 1,
        Pyromancy = 2,
        HexStaff = 3,
        HexChime = 4
    }

    public enum SpellKind
    {
        Damage,
        Buff,
        Heal,
        Status,
        Utility
    }

    public sealed record SpellDef(
        uint Id,
        string Name,
        SpellSchool School,
        SpellKind Kind,
        int ReqInt,
        int ReqFth,
        int Slots,
        int[] CastsByTier,
        int BaseDamage01,
        float DamageRate,
        int SplashDamage01,
        float SplashRate,
        int MaxSoulCost,
        string Note);

    public sealed record SpellBuffInput(
        bool AbyssSeal,
        bool SunSeal,
        bool PenalHandcuffs,
        bool DominoMask,
        bool BlueDagger,
        bool UnleashMagic);

    public sealed record SpellCalcResult(
        SpellDef Spell,
        string CatalystName,
        int CatalystElementAr,
        int PrimaryDamage,
        int SplashDamage,
        int Casts,
        bool MeetsRequirements,
        bool IsAttuned,
        string DamageDisplay,
        string SoulTierNote);

    public static class SpellCalculator
    {
        private static readonly int[] AtnCastThresholds = { 1, 15, 20, 26, 32, 38, 43, 49, 58, 79 };

        public static readonly SpellDef[] AllSpells =
        {
            new(31010000, "Soul Arrow", SpellSchool.Sorcery, SpellKind.Damage, 10, 0, 1, new[]{30,31,32,33,34,35,36,37,38,40}, 60, 0.85f, 0, 0f, 0, "Single"),
            new(31020000, "Great Soul Arrow", SpellSchool.Sorcery, SpellKind.Damage, 14, 0, 1, new[]{15,15,16,16,17,17,18,18,19,20}, 150, 0.9f, 0, 0f, 0, "Single"),
            new(31030000, "Heavy Soul Arrow", SpellSchool.Sorcery, SpellKind.Damage, 12, 0, 1, new[]{20,21,22,23,24,25,26,27,28,30}, 70, 0.95f, 0, 0f, 0, "Single"),
            new(31040000, "Great Heavy Soul Arrow", SpellSchool.Sorcery, SpellKind.Damage, 16, 0, 1, new[]{10,10,11,11,12,12,13,13,14,15}, 160, 1.1f, 0, 0f, 0, "Single"),
            new(31050000, "Homing Soul Arrow", SpellSchool.Sorcery, SpellKind.Damage, 25, 0, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 60, 0.7f, 0, 0f, 0, "Homing"),
            new(31060000, "Heavy Homing Soul Arrow", SpellSchool.Sorcery, SpellKind.Damage, 35, 0, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 70, 0.85f, 0, 0f, 0, "Homing"),
            new(31070000, "Homing Soulmass", SpellSchool.Sorcery, SpellKind.Damage, 24, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 1f, 0, 0f, 0, "Per orb (3-5 orbs)"),
            new(31080000, "Homing Crystal Soulmass", SpellSchool.Sorcery, SpellKind.Damage, 32, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 1.5f, 0, 0f, 0, "Per orb (3-5 orbs)"),
            new(31090000, "Soul Spear", SpellSchool.Sorcery, SpellKind.Damage, 40, 0, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 220, 1.8f, 0, 0f, 0, "Piercing"),
            new(31100000, "Crystal Soul Spear", SpellSchool.Sorcery, SpellKind.Damage, 53, 0, 2, new[]{2,2,2,3,3,3,4,4,4,5}, 300, 2f, 0, 0f, 0, "Piercing"),
            new(31110000, "Shockwave", SpellSchool.Sorcery, SpellKind.Utility, 13, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "Knockdown (0 dmg)"),
            new(31120000, "Soul Spear Barrage", SpellSchool.Sorcery, SpellKind.Damage, 17, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0.2f, 0, 0f, 0, "Per shard (~10x)"),
            new(31130000, "Soul Shower", SpellSchool.Sorcery, SpellKind.Damage, 22, 0, 1, new[]{5,5,6,7,8,8,9,10,11,12}, 100, 0.25f, 0, 0f, 0, "Per droplet (multi)"),
            new(31140000, "Soul Greatsword", SpellSchool.Sorcery, SpellKind.Damage, 27, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 250, 1.9f, 0, 0f, 0, "Melee sweep"),
            new(31150000, "Soul Vortex", SpellSchool.Sorcery, SpellKind.Damage, 37, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 100, 0.23125f, 100, 0.15f, 0, "Multi-tick AoE"),
            new(31160000, "Soul Bolt", SpellSchool.Sorcery, SpellKind.Damage, 45, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0.69375f, 0, 0f, 0, "Per hit (beam)"),
            new(31170000, "Soul Geyser", SpellSchool.Sorcery, SpellKind.Damage, 64, 0, 1, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 1.3f, 0, 0f, 0, "Per spear (4x)"),
            new(31180000, "Magic Weapon", SpellSchool.Sorcery, SpellKind.Buff, 10, 0, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0f, 0, 0f, 0, "+50 Mag +15% Mag"),
            new(31190000, "Great Magic Weapon", SpellSchool.Sorcery, SpellKind.Buff, 18, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "+50 Mag +20% Mag"),
            new(31200000, "Crystal Magic Weapon", SpellSchool.Sorcery, SpellKind.Buff, 28, 0, 1, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 0f, 0, 0f, 0, "+50 Mag +30% Mag"),
            new(31210000, "Strong Magic Shield", SpellSchool.Sorcery, SpellKind.Buff, 18, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "100% shield block"),
            new(31220000, "Yearn", SpellSchool.Sorcery, SpellKind.Utility, 19, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "Enemy lure"),
            new(31230000, "Hush", SpellSchool.Sorcery, SpellKind.Utility, 15, 0, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 0, 0f, 0, 0f, 0, "Silent footsteps"),
            new(31240000, "Fall Control", SpellSchool.Sorcery, SpellKind.Utility, 15, 0, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 0, 0f, 0, 0f, 0, "Nullify fall dmg"),
            new(31250000, "Hidden Weapon", SpellSchool.Sorcery, SpellKind.Utility, 14, 0, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 0, 0f, 0, 0f, 0, "Invisible weapon"),
            new(31260000, "Repair", SpellSchool.Sorcery, SpellKind.Utility, 15, 0, 1, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 0f, 0, 0f, 0, "Repair gear"),
            new(31270000, "Cast Light", SpellSchool.Sorcery, SpellKind.Utility, 14, 0, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0f, 0, 0f, 0, "Light orb"),
            new(31280000, "Chameleon", SpellSchool.Sorcery, SpellKind.Utility, 14, 0, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 0, 0f, 0, 0f, 0, "Prop disguise"),
            new(31290000, "Unleash Magic", SpellSchool.Sorcery, SpellKind.Buff, 58, 0, 3, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 0f, 0, 0f, 0, "+20% Spell (-30% HP)"),
            new(31300000, "Soul Flash", SpellSchool.Sorcery, SpellKind.Damage, 28, 0, 1, new[]{4,4,4,4,4,5,5,5,5,6}, 0, 1f, 0, 0f, 0, "AoE burst"),
            new(31310000, "Focus Souls", SpellSchool.Sorcery, SpellKind.Damage, 60, 0, 2, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0.55f, 0, 0f, 0, "Per beam (4x)"),

            new(32010000, "Heal", SpellSchool.Miracle, SpellKind.Heal, 0, 12, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "Small AoE heal"),
            new(32020000, "Med Heal", SpellSchool.Miracle, SpellKind.Heal, 0, 18, 1, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 0f, 0, 0f, 0, "Med AoE heal"),
            new(32030000, "Great Heal Excerpt", SpellSchool.Miracle, SpellKind.Heal, 0, 14, 1, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 0f, 0, 0f, 0, "Fast self heal"),
            new(32040000, "Great Heal", SpellSchool.Miracle, SpellKind.Heal, 0, 28, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "Large AoE heal"),
            new(32050000, "Soothing Sunlight", SpellSchool.Miracle, SpellKind.Heal, 0, 52, 2, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 0f, 0, 0f, 0, "Huge AoE heal"),
            new(32060000, "Replenishment", SpellSchool.Miracle, SpellKind.Heal, 0, 16, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "HP regen"),
            new(32070000, "Resplendent Life", SpellSchool.Miracle, SpellKind.Heal, 0, 25, 2, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "Strong HP regen"),
            new(32080000, "Bountiful Sunlight", SpellSchool.Miracle, SpellKind.Heal, 0, 38, 3, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "AoE HP regen"),
            new(32090000, "Caressing Prayer", SpellSchool.Miracle, SpellKind.Heal, 0, 15, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0f, 0, 0f, 0, "Cure Poison/Bleed"),
            new(32100000, "Force", SpellSchool.Miracle, SpellKind.Utility, 0, 12, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 0, 0f, 0, 0f, 0, "Shockwave stagger"),
            new(32110000, "Wrath of the Gods", SpellSchool.Miracle, SpellKind.Damage, 0, 30, 1, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 1.9f, 0, 0f, 0, "AoE blast"),
            new(32120000, "Emit Force", SpellSchool.Miracle, SpellKind.Damage, 0, 20, 1, new[]{4,4,5,6,6,7,8,8,9,10}, 50, 1f, 0, 0.55f, 0, "Hit + splash"),
            new(32130000, "Heavenly Thunder", SpellSchool.Miracle, SpellKind.Damage, 0, 17, 1, new[]{5,5,6,7,8,8,9,10,11,12}, 0, 1.65f, 0, 0f, 0, "Per bolt (AoE)"),
            new(32140000, "Lightning Spear", SpellSchool.Miracle, SpellKind.Damage, 0, 22, 1, new[]{3,3,4,4,5,7,9,11,13,15}, 0, 1.5f, 0, 0.45f, 0, "Hit + splash"),
            new(32150000, "Great Lightning Spear", SpellSchool.Miracle, SpellKind.Damage, 0, 42, 1, new[]{2,3,3,3,4,5,6,7,8,10}, 0, 1.75f, 0, 0.6f, 0, "Hit + splash"),
            new(32160000, "Sunlight Spear", SpellSchool.Miracle, SpellKind.Damage, 0, 55, 2, new[]{2,2,2,2,3,3,4,4,5,6}, 0, 2.5f, 0, 1f, 0, "Hit + splash"),
            new(32170000, "Soul Appease", SpellSchool.Miracle, SpellKind.Damage, 0, 19, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 600, 0.95f, 0, 0f, 0, "Hollows only AoE"),
            new(32180000, "Blinding Bolt", SpellSchool.Miracle, SpellKind.Damage, 0, 65, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 1.4f, 0, 0f, 0, "Per bolt (multi)"),
            new(32190000, "Magic Barrier", SpellSchool.Miracle, SpellKind.Buff, 0, 14, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "+150 Elem Def"),
            new(32200000, "Great Magic Barrier", SpellSchool.Miracle, SpellKind.Buff, 0, 28, 1, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 0f, 0, 0f, 0, "+250 Elem Def"),
            new(32210000, "Homeward", SpellSchool.Miracle, SpellKind.Utility, 0, 18, 1, new[]{1,1,1,1,1,1,1,1,1,1}, 0, 0f, 0, 0f, 0, "Return to bonfire"),
            new(32220000, "Guidance", SpellSchool.Miracle, SpellKind.Utility, 0, 12, 1, new[]{10,11,12,13,14,15,16,17,18,20}, 0, 0f, 0, 0f, 0, "Reveal messages"),
            new(32230000, "Sacred Oath", SpellSchool.Miracle, SpellKind.Buff, 0, 25, 4, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "+50 Phys, +75 Def"),
            new(32240000, "Unveil", SpellSchool.Miracle, SpellKind.Utility, 0, 13, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0f, 0, 0f, 0, "Locate invader"),
            new(32250000, "Perseverance", SpellSchool.Miracle, SpellKind.Buff, 0, 15, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0f, 0, 0f, 0, "Status resist"),
            new(32260000, "Sunlight Blade", SpellSchool.Miracle, SpellKind.Buff, 0, 36, 1, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 0f, 0, 0f, 0, "+50 Ltn +30% Ltn"),
            new(32300000, "Denial", SpellSchool.Miracle, SpellKind.Buff, 0, 24, 3, new[]{1,1,1,1,1,1,1,1,1,1}, 0, 0f, 0, 0f, 0, "Survive lethal (1 HP)"),
            new(32310000, "Splintering Lightning Spear", SpellSchool.Miracle, SpellKind.Damage, 0, 50, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 1.0175f, 0, 0f, 0, "Per bolt (multi)"),

            new(33010000, "Fireball", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0.75f, 0, 0.5f, 0, "Hit + splash"),
            new(33020000, "Fire Orb", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 1.25f, 0, 0.5f, 0, "Hit + splash"),
            new(33030000, "Great Fireball", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 1.75f, 0, 0.5f, 0, "Hit + splash"),
            new(33040000, "Great Chaos Fireball", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 2, new[]{2,2,2,3,3,3,4,4,4,5}, 200, 1.71125f, 0, 0.5f, 0, "Hit + splash + lava"),
            new(33050000, "Firestorm", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 1.4f, 0, 0f, 0, "Per pillar (AoE)"),
            new(33060000, "Fire Tempest", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 2f, 0, 0f, 0, "Per pillar (AoE)"),
            new(33070000, "Chaos Storm", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 2.1f, 0, 0.25f, 0, "Per pillar + lava"),
            new(33080000, "Combustion", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{10,10,11,11,12,12,13,13,14,15}, 0, 1.25f, 0, 0f, 0, "Close burst"),
            new(33090000, "Great Combustion", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{6,6,6,6,6,7,7,7,7,8}, 0, 1.9f, 0, 0f, 0, "Close burst"),
            new(33100000, "Fire Whip", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0.25f, 0, 0f, 0, "Per hit (whip)"),
            new(33110000, "Poison Mist", SpellSchool.Pyromancy, SpellKind.Status, 0, 0, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "Poison cloud"),
            new(33120000, "Toxic Mist", SpellSchool.Pyromancy, SpellKind.Status, 0, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "Toxic cloud"),
            new(33130000, "Acid Surge", SpellSchool.Pyromancy, SpellKind.Status, 0, 0, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "Corrosive acid"),
            new(33140000, "Lingering Flame", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 2, new[]{4,4,4,5,5,6,6,7,7,8}, 600, 1f, 0, 0f, 0, "Proximity mine"),
            new(33150000, "Flame Swathe", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 2.75f, 0, 0f, 0, "Delayed blast"),
            new(33160000, "Forbidden Sun", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 3, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 1.61875f, 0, 0.7f, 0, "Hit + splash + lava"),
            new(33170000, "Flame Weapon", SpellSchool.Pyromancy, SpellKind.Buff, 0, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "+50 Fire +30% Fire"),
            new(33180000, "Flash Sweat", SpellSchool.Pyromancy, SpellKind.Buff, 0, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "+300 Fire Def"),
            new(33190000, "Iron Flesh", SpellSchool.Pyromancy, SpellKind.Buff, 0, 0, 1, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 0f, 0, 0f, 0, "Heavy poise/armor"),
            new(33200000, "Warmth", SpellSchool.Pyromancy, SpellKind.Heal, 0, 0, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "AoE healing orb"),
            new(33210000, "Immolation", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{8,8,9,10,11,11,12,13,14,15}, 45, 0.6f, 0, 0f, 0, "Self-burn aura/tick"),
            new(33300000, "Fire Snake", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 2, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 1.8f, 0, 0f, 0, "Per pillar (line)"),
            new(33310000, "Dance of Fire", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 2f, 0, 0f, 0, "Arc flame burst"),
            new(33320000, "Outcry", SpellSchool.Pyromancy, SpellKind.Damage, 0, 0, 2, new[]{1,1,1,1,1,1,1,1,1,2}, 0, 1.75f, 0, 0f, 0, "Per pillar (AoE)"),

            new(34010000, "Dark Orb", SpellSchool.HexStaff, SpellKind.Damage, 12, 10, 1, new[]{20,21,22,23,24,25,26,27,28,30}, 0, 1.4f, 0, 0f, 0, "Single"),
            new(34020000, "Dark Hail", SpellSchool.HexStaff, SpellKind.Damage, 19, 12, 2, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 0.35f, 0, 0f, 0, "Per orb (7x)"),
            new(34030000, "Dark Fog", SpellSchool.HexStaff, SpellKind.Status, 25, 14, 2, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "Poison cloud"),
            new(34040000, "Affinity", SpellSchool.HexStaff, SpellKind.Damage, 40, 24, 3, new[]{8,8,9,10,11,11,12,13,14,15}, 0, 1.65f, 0, 0f, 0, "Per orb (up to 5)"),
            new(34050000, "Dead Again", SpellSchool.HexStaff, SpellKind.Damage, 22, 20, 2, new[]{10,11,12,13,14,15,16,17,18,20}, 600, 1.75f, 0, 0f, 0, "Per corpse blast"),
            new(34060000, "Dark Weapon", SpellSchool.HexStaff, SpellKind.Buff, 16, 14, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 0f, 0, 0f, 0, "+50 Dark +30% Dark"),
            new(34070000, "Whisper of Despair", SpellSchool.HexStaff, SpellKind.Utility, 24, 18, 1, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "-150 Phys Def debuff"),
            new(34080000, "Repel", SpellSchool.HexStaff, SpellKind.Buff, 35, 27, 3, new[]{15,15,16,16,17,17,18,18,19,20}, 0, 0f, 0, 0f, 0, "Brief invulnerability"),
            new(34090000, "Twisted Barricade", SpellSchool.HexStaff, SpellKind.Buff, 38, 25, 2, new[]{20,21,22,23,24,25,26,27,28,30}, 0, 0f, 0, 0f, 0, "Deflect spells"),
            new(34100000, "Numbness", SpellSchool.HexStaff, SpellKind.Buff, 42, 30, 2, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0f, 0, 0f, 0, "-35% dmg taken"),
            new(34300000, "Dark Greatsword", SpellSchool.HexStaff, SpellKind.Damage, 55, 29, 2, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 1.9f, 10, 2.5f, 0, "Blade + beam"),
            new(34310000, "Recollection", SpellSchool.HexStaff, SpellKind.Damage, 35, 30, 1, new[]{6,6,6,6,6,7,7,7,7,8}, 0, 0.4f, 0, 0f, 0, "Per orb (multi)"),

            new(35010000, "Scraps of Life", SpellSchool.HexChime, SpellKind.Damage, 8, 12, 1, new[]{4,4,4,5,5,6,6,7,7,8}, 0, 1.1f, 0, 0f, 0, "Per pillar (AoE)"),
            new(35020000, "Darkstorm", SpellSchool.HexChime, SpellKind.Damage, 12, 21, 2, new[]{3,3,3,4,4,4,5,5,5,6}, 400, 1f, 0, 0f, 0, "AoE spin (multi)"),
            new(35030000, "Resonant Soul", SpellSchool.HexChime, SpellKind.Damage, 10, 18, 2, new[]{20,21,22,23,24,25,26,27,28,30}, 300, 1f, 0, 0f, 100, "Max @ 100 souls"),
            new(35040000, "Great Resonant Soul", SpellSchool.HexChime, SpellKind.Damage, 13, 26, 2, new[]{4,4,4,5,5,6,6,7,7,8}, 150, 1.9f, 0, 0f, 500, "Max @ 500 souls"),
            new(35050000, "Climax", SpellSchool.HexChime, SpellKind.Damage, 30, 47, 4, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 6.75f, 0, 0f, 5000, "Max @ 5000 souls"),
            new(35060000, "Resonant Flesh", SpellSchool.HexChime, SpellKind.Buff, 11, 19, 1, new[]{2,2,2,2,2,3,3,3,3,4}, 0, 0f, 0, 0f, 0, "+20% Max HP (2k)"),
            new(35070000, "Resonant Weapon", SpellSchool.HexChime, SpellKind.Buff, 15, 24, 2, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "+50 Dark +50% (2k)"),
            new(35080000, "Lifedrain Patch", SpellSchool.HexChime, SpellKind.Damage, 20, 35, 1, new[]{3,3,3,4,4,4,5,5,5,6}, 50, 1f, 0, 0f, 3000, "AoE zone (3k souls)"),
            new(35090000, "Profound Still", SpellSchool.HexChime, SpellKind.Utility, 20, 42, 2, new[]{1,1,1,1,1,2,2,2,2,3}, 0, 0f, 0, 0f, 0, "Silence casters"),
            new(35300000, "Promised Walk of Peace", SpellSchool.HexChime, SpellKind.Utility, 30, 40, 2, new[]{2,2,2,3,3,3,4,4,4,5}, 0, 0f, 0, 0f, 0, "Encumber AoE"),
            new(35310000, "Dark Dance", SpellSchool.HexChime, SpellKind.Damage, 22, 60, 2, new[]{3,3,3,4,4,4,5,5,5,6}, 0, 0.7f, 0, 0f, 5000, "Per hit (5k souls)")
        };

        public static string GetSchoolLabel(SpellSchool school) => school switch
        {
            SpellSchool.Sorcery => "Sorcery",
            SpellSchool.Miracle => "Miracle",
            SpellSchool.Pyromancy => "Pyromancy",
            SpellSchool.HexStaff => "Hex (Staff)",
            SpellSchool.HexChime => "Hex (Chime)",
            _ => "Spell"
        };

        public static bool CanCastSchool(WeaponArDef w, SpellSchool school)
        {
            string n = w.Name;
            bool isBlackWitch = n.Contains("Black Witch's Staff", StringComparison.OrdinalIgnoreCase);
            bool isSanctumShield = n.Contains("Sanctum Shield", StringComparison.OrdinalIgnoreCase);

            return school switch
            {
                SpellSchool.Sorcery =>
                    w.Type == "Staff" ||
                    n.Contains("Blue Flame", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Pilgrim's Spontoon", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Sorcerer's Twinblade", StringComparison.OrdinalIgnoreCase) ||
                    isSanctumShield,
                SpellSchool.Miracle =>
                    (w.Type == "Chime" && !n.Contains("Caitha's Chime", StringComparison.OrdinalIgnoreCase)) ||
                    n.Contains("Mace of the Insolent", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Disc Chime", StringComparison.OrdinalIgnoreCase) ||
                    isBlackWitch ||
                    isSanctumShield,
                SpellSchool.Pyromancy => w.Type == "Pyromancy Flame",
                SpellSchool.HexStaff =>
                    (w.Type == "Staff" && !n.Contains("Staff of Wisdom", StringComparison.OrdinalIgnoreCase)) ||
                    n.Contains("Pilgrim's Spontoon", StringComparison.OrdinalIgnoreCase) ||
                    isSanctumShield,
                SpellSchool.HexChime =>
                    w.Type == "Chime" ||
                    n.Contains("Mace of the Insolent", StringComparison.OrdinalIgnoreCase) ||
                    isBlackWitch ||
                    isSanctumShield,
                _ => false
            };
        }

        public static int GetCatalystElementAr(ArResult ar, SpellSchool school) => school switch
        {
            SpellSchool.Sorcery => ar.Mag,
            SpellSchool.Miracle => ar.Ltn,
            SpellSchool.Pyromancy => ar.Fire,
            SpellSchool.HexStaff or SpellSchool.HexChime => ar.Dark,
            _ => 0
        };

        public static InfusionType RecommendedCatalystInfusion(SpellSchool school) => school switch
        {
            SpellSchool.Sorcery => InfusionType.Magic,
            SpellSchool.Miracle => InfusionType.Lightning,
            SpellSchool.HexStaff or SpellSchool.HexChime => InfusionType.Dark,
            _ => InfusionType.Normal
        };

        public static int GetCastsForAtn(SpellDef s, int atn)
        {
            int tier = 0;
            for (int i = AtnCastThresholds.Length - 1; i >= 0; i--)
            {
                if (atn >= AtnCastThresholds[i]) { tier = i; break; }
            }
            return s.CastsByTier[Math.Clamp(tier, 0, s.CastsByTier.Length - 1)];
        }

        public static double GetGearSpellMultiplier(SpellSchool school, SpellBuffInput buffs)
        {
            double mult = 1.0;
            if (buffs.DominoMask) mult *= 1.03;
            if (buffs.BlueDagger) mult *= 1.05;
            if (buffs.UnleashMagic) mult *= 1.20;
            if (school == SpellSchool.Miracle && buffs.SunSeal) mult *= 1.05;
            if (school == SpellSchool.Pyromancy && buffs.PenalHandcuffs) mult *= 1.075;
            if ((school == SpellSchool.HexStaff || school == SpellSchool.HexChime) && buffs.AbyssSeal) mult *= 1.075;
            return mult;
        }

        private static (float Rate, string TierTag) ResolveSoulRate(SpellDef s, long? liveSouls)
        {
            if (s.MaxSoulCost <= 0 || !liveSouls.HasValue) return (s.DamageRate, "");
            long souls = liveSouls.Value;
            if (souls >= s.MaxSoulCost) return (s.DamageRate, "T5");

            if (s.Id == 35030000)
                return souls >= 75 ? (0.75f, "T4") : souls >= 50 ? (0.50f, "T3") : souls >= 25 ? (0.25f, "T2") : (0.15f, "T1");
            if (s.Id == 35040000)
                return souls >= 375 ? (1.50f, "T4") : souls >= 250 ? (0.75f, "T3") : souls >= 125 ? (0.50f, "T2") : (0.15f, "T1");
            if (s.Id == 35050000)
                return souls >= 3750 ? (6.00f, "T4") : souls >= 2500 ? (4.00f, "T3") : souls >= 1250 ? (2.50f, "T2") : (0.15f, "T1");
            if (s.Id == 35080000)
                return souls >= 2250 ? (0.85f, "T4") : souls >= 1500 ? (0.65f, "T3") : souls >= 750 ? (0.45f, "T2") : (0.15f, "T1");

            return (s.DamageRate, "");
        }

        public static SpellCalcResult CalculateSpell(
            SpellDef s, WeaponArDef? catalyst, InfusionType catInfusion, int catLevel, bool useMaxCatLv,
            BuildInput b, int atn, SpellBuffInput buffs, long? liveSouls, bool isAttuned)
        {
            int casts = GetCastsForAtn(s, atn);
            bool meetsReq = b.IntStat >= s.ReqInt && b.Fth >= s.ReqFth;
            int catAr = 0;
            string catName = "None";

            if (catalyst != null)
            {
                var useInf = catalyst.Inf.ContainsKey(((int)catInfusion).ToString()) ? catInfusion : InfusionType.Normal;
                var arRes = ArCalculator.Calculate(catalyst, useInf, catLevel, useMaxCatLv, b);
                if (arRes != null)
                {
                    catAr = GetCatalystElementAr(arRes, s.School);
                    string infTag = useInf == InfusionType.Normal ? "" : $"{ArCalculator.GetInfusionShort(useInf)} ";
                    catName = $"{infTag}{catalyst.Name} +{arRes.Level}";
                }
            }

            if (s.Kind != SpellKind.Damage || s.DamageRate <= 0f)
                return new SpellCalcResult(s, catName, catAr, 0, 0, casts, meetsReq, isAttuned, s.Kind.ToString(), "");

            double mult = GetGearSpellMultiplier(s.School, buffs);
            var (effRate, tierTag) = ResolveSoulRate(s, liveSouls);

            int primary = (int)Math.Floor((s.BaseDamage01 + catAr) * effRate * mult);
            int splash = s.SplashRate > 0f ? (int)Math.Floor((s.SplashDamage01 + catAr) * s.SplashRate * mult) : 0;

            string dmgText = splash > 0 ? $"{primary} (+{splash})" : primary.ToString();
            if (!string.IsNullOrEmpty(tierTag) && tierTag != "T5") dmgText += $" [{tierTag}]";

            return new SpellCalcResult(s, catName, catAr, primary, splash, casts, meetsReq, isAttuned, dmgText, tierTag);
        }
    }
}