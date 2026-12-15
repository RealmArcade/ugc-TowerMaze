using System.Collections.Generic;

namespace Realm.Maps;

public enum CreepPassive
{
    None,
    ShieldWall,
    Stampede,
    SecondWind,
    WarDrum,
    SkinShed,
    PackSpeed,
    Plating,
    GraveWard,
    ShieldDiscipline,
    LightFeet,
    Numbers,
    Sanctuary,
    Oath,
    Spotter,
    Spellshield,
    Banner,
    Fade,
    BarkSkin,
    Tailwind,
    Moonwell,
    Camouflage,
    Nova,
    Regrowth,
    Fission,
    Bloodscent,
    Gravemind,
    SoulHarvest,
    Attunement,
    MendOthers,
    GateAura,
}

public enum TowerAbility
{
    None,
    Marked,
    Volley,
    Pierce,
    LongShot,
    Drill,
    Ricochet,
    Arc,
    DeeperCrater,
    Cluster,
    Sunder,
    BoneTide,
    Chill,
    Snare,
    Undertow,
    Ignite,
    Venom,
    Hex,
    Prism,
    Tempo,
    Collapse,
    Shatter,
    Sentence,
    Verdict,
    Standard,
    Cadence,
    Ward,
    CinderMark,
    Frenzy,
    Ledger,
    Split,
}

public sealed class SoldierDef
{
    public SoldierDef(string slug, string name, CreepPassive[] passives, TowerAbility[] abilities,
        string projectile = "weapon/arrow")
    {
        Slug = slug;
        Name = name;
        Passives = passives;
        Abilities = abilities;
        Projectile = projectile;
    }

    public string Slug { get; }
    public string Name { get; }
    public CreepPassive[] Passives { get; }
    public TowerAbility[] Abilities { get; }

    public string Projectile { get; }

    public string UnitId => "unit/creep_" + Slug;
}

public readonly struct StatGrant
{
    public StatGrant(string stat, float amount, bool isPercentage = false)
    {
        Stat = stat;
        Amount = amount;
        IsPercentage = isPercentage;
    }

    public string Stat { get; }
    public float Amount { get; }
    public bool IsPercentage { get; }
}

public sealed class StatItemDef
{
    public StatItemDef(string itemId, string name, params StatGrant[] grants)
    {
        ItemId = itemId;
        Name = name;
        Grants = grants;
    }

    public string ItemId { get; }
    public string Name { get; }
    public StatGrant[] Grants { get; }
}

public static class MapContent
{
    public static readonly SoldierDef[] Soldiers =
    {
        new("grunt_shieldwall", "Grunt Shieldwall", new[] { CreepPassive.ShieldWall }, new TowerAbility[] { }, "weapon/tower_grunt_shieldwall"),
        new("boar_rider", "Boar Rider", new[] { CreepPassive.Stampede }, new TowerAbility[] { }, "weapon/tower_boar_rider"),
        new("ogre_brute", "Ogre Brute", new[] { CreepPassive.SecondWind }, new TowerAbility[] { }, "weapon/tower_ogre_brute"),
        new("shaman_drummer", "Shaman Drummer", new[] { CreepPassive.WarDrum }, new TowerAbility[] { }, "weapon/tower_shaman_drummer"),
        new("wind_wyvern", "Wind Wyvern", new[] { CreepPassive.SkinShed }, new TowerAbility[] { }, "weapon/tower_wind_wyvern"),
        new("warhounder", "Warhounder", new[] { CreepPassive.PackSpeed }, new TowerAbility[] { }, "weapon/tower_warhounder"),
        new("siege_ogre", "Siege Ogre", new[] { CreepPassive.Plating }, new[] { TowerAbility.Arc }, "weapon/tower_siege_ogre"),
        new("bonesetter", "Bonesetter", new[] { CreepPassive.GraveWard }, new[] { TowerAbility.DeeperCrater }, "weapon/tower_bonesetter"),
        new("footman_line", "Footman Line", new[] { CreepPassive.ShieldDiscipline }, new[] { TowerAbility.Cluster }, "weapon/tower_footman_line"),
        new("longbow_skirmisher", "Longbow Skirmisher", new[] { CreepPassive.LightFeet }, new[] { TowerAbility.Sunder }, "weapon/tower_longbow_skirmisher"),
        new("militia_mob", "Militia Mob", new[] { CreepPassive.Numbers }, new[] { TowerAbility.BoneTide }, "weapon/tower_militia_mob"),
        new("cleric", "Cleric", new[] { CreepPassive.Sanctuary }, new[] { TowerAbility.Chill }, "weapon/tower_cleric"),
        new("knight_gallant", "Knight Gallant", new[] { CreepPassive.Oath }, new[] { TowerAbility.Snare }, "weapon/tower_knight_gallant"),
        new("griffin_scout", "Griffin Scout", new[] { CreepPassive.Spotter }, new[] { TowerAbility.Undertow }, "weapon/tower_griffin_scout"),
        new("mage_apprentice", "Mage Apprentice", new[] { CreepPassive.Spellshield }, new[] { TowerAbility.Ignite }, "weapon/tower_mage_apprentice"),
        new("standard_bearer", "Standard Bearer", new[] { CreepPassive.Banner }, new[] { TowerAbility.Venom }, "weapon/tower_standard_bearer"),
        new("nightblade", "Nightblade", new[] { CreepPassive.Fade }, new[] { TowerAbility.Hex }, "weapon/tower_nightblade"),
        new("thornbark", "Thornbark", new[] { CreepPassive.BarkSkin }, new[] { TowerAbility.Prism }, "weapon/tower_thornbark"),
        new("skycaller", "Skycaller", new[] { CreepPassive.Tailwind }, new[] { TowerAbility.Tempo }, "weapon/tower_skycaller"),
        new("moonpriestess", "Moonpriestess", new[] { CreepPassive.Moonwell }, new[] { TowerAbility.Collapse }, "weapon/tower_moonpriestess"),
        new("glade_sentinel", "Glade Sentinel", new[] { CreepPassive.Camouflage }, new[] { TowerAbility.Shatter }, "weapon/tower_glade_sentinel"),
        new("starfall_drifter", "Starfall Drifter", new[] { CreepPassive.Nova }, new[] { TowerAbility.Sentence }, "weapon/tower_starfall_drifter"),
        new("rootbinder", "Rootbinder", new[] { CreepPassive.Regrowth }, new[] { TowerAbility.Verdict }, "weapon/tower_rootbinder"),
        new("imp_swarm", "Imp Swarm", new[] { CreepPassive.Fission }, new[] { TowerAbility.Standard }, "weapon/tower_imp_swarm"),
        new("hellhound", "Hellhound", new[] { CreepPassive.Bloodscent }, new[] { TowerAbility.Cadence, TowerAbility.Marked }, "weapon/tower_hellhound"),
        new("bone_titan", "Bone Titan", new[] { CreepPassive.Gravemind }, new[] { TowerAbility.Ward, TowerAbility.Volley }, "weapon/tower_bone_titan"),
        new("shadow_fiend", "Shadow Fiend", new[] { CreepPassive.SoulHarvest }, new[] { TowerAbility.CinderMark, TowerAbility.Pierce }, "weapon/tower_shadow_fiend"),
        new("void_caller", "Void Caller", new[] { CreepPassive.Attunement }, new[] { TowerAbility.Frenzy, TowerAbility.LongShot }, "weapon/tower_void_caller"),
        new("flesh_sculptor", "Flesh Sculptor", new[] { CreepPassive.MendOthers }, new[] { TowerAbility.Ledger, TowerAbility.Drill }, "weapon/tower_flesh_sculptor"),
        new("warlock_of_the_gate", "Warlock of the Gate", new[] { CreepPassive.GateAura }, new[] { TowerAbility.Split, TowerAbility.Ricochet }, "weapon/tower_warlock_of_the_gate"),
    };

    public static readonly StatItemDef[] StatItems =
    {
        new("item/fist_of_might", "Fist of Might", new StatGrant("Strength", 25)),
        new("item/boots_of_swiftness", "Boots of Swiftness", new StatGrant("Agility", 25)),
        new("item/heart_of_vitality", "Heart of Vitality", new StatGrant("Vitality", 25)),
        new("item/orb_of_intellect", "Orb of Intellect", new StatGrant("Intelligence", 25)),
        new("item/all_seeing_eye", "All-Seeing Eye", new StatGrant("Wisdom", 25)),
        new("item/lucky_coin", "Lucky Coin", new StatGrant("Fortune", 25)),
        new("item/duelists_blade", "Duelist's Blade", new StatGrant("Strength", 13), new StatGrant("Agility", 12)),
        new("item/warriors_gauntlet", "Warrior's Gauntlet", new StatGrant("Strength", 15), new StatGrant("Vitality", 10)),
        new("item/royal_crown", "Royal Crown", new StatGrant("Strength", 20), new StatGrant("Intelligence", 5)),
        new("item/wise_generals_insignia", "Wise General's Insignia", new StatGrant("Strength", 10), new StatGrant("Wisdom", 15)),
        new("item/lions_signet", "Lion's Signet", new StatGrant("Strength", 15), new StatGrant("Fortune", 10)),
        new("item/knights_stride", "Knight's Stride", new StatGrant("Agility", 18), new StatGrant("Vitality", 7)),
        new("item/windcallers_quill", "Windcaller's Quill", new StatGrant("Agility", 15), new StatGrant("Intelligence", 10)),
        new("item/hawks_gaze", "Hawk's Gaze", new StatGrant("Agility", 10), new StatGrant("Wisdom", 15)),
        new("item/boots_of_fortune", "Boots of Fortune", new StatGrant("Agility", 20), new StatGrant("Fortune", 5)),
        new("item/mana_heart", "Mana Heart", new StatGrant("Vitality", 15), new StatGrant("Intelligence", 10)),
        new("item/spirit_leaf", "Spirit Leaf", new StatGrant("Vitality", 10), new StatGrant("Wisdom", 15)),
        new("item/enchanted_coffer", "Enchanted Coffer", new StatGrant("Vitality", 15), new StatGrant("Fortune", 10)),
        new("item/titans_heart", "Titan's Heart", new StatGrant("Strength", 10), new StatGrant("Vitality", 10), new StatGrant("Agility", 5)),
        new("item/crystal_ball_of_fate", "Crystal Ball of Fate", new StatGrant("Intelligence", 10), new StatGrant("Wisdom", 10), new StatGrant("Fortune", 5)),
        new("item/hunters_longbow", "Hunter's Longbow", new StatGrant("Attack", 18), new StatGrant("Range", 3)),
        new("item/berserker_axe", "Berserker Axe", new StatGrant("Attack", 14), new StatGrant("AttackSpeed", 0.10f, true)),
        new("item/spiked_gauntlet", "Spiked Gauntlet", new StatGrant("Attack", 16), new StatGrant("Armor", 6)),
        new("item/warded_bulwark", "Warded Bulwark", new StatGrant("Armor", 7), new StatGrant("MagicResistance", 7)),
        new("item/dragon_helm", "Dragon Helm", new StatGrant("Armor", 6), new StatGrant("HpRegen", 1)),
        new("item/mana_gem", "Mana Gem", new StatGrant("MaxMana", 150), new StatGrant("ManaRegen", 1)),
        new("item/swift_strike_charm", "Swift Strike Charm", new StatGrant("MovementSpeed", 0.10f, true), new StatGrant("CritChance", 0.08f)),
        new("item/assassins_blade", "Assassin's Blade", new StatGrant("AttackSpeed", 0.10f, true), new StatGrant("CritMultiplier", 0.20f)),
        new("item/serrated_edge", "Serrated Edge", new StatGrant("FlatArmorPenetration", 8), new StatGrant("PercentArmorPenetration", 0.06f)),
        new("item/arcane_orb", "Arcane Orb", new StatGrant("FlatMagicPenetration", 8), new StatGrant("ManaRegen", 1)),
    };

    public static StatItemDef? StatItem(string itemId)
    {
        foreach (StatItemDef def in StatItems)
        {
            if (def.ItemId == itemId)
                return def;
        }

        return null;
    }

    public static int SoldierIndex(string slug)
    {
        for (int index = 0; index < Soldiers.Length; index++)
        {
            if (Soldiers[index].Slug == slug)
                return index;
        }

        return -1;
    }

    public static readonly string[] ShrineSpells =
    {
        AbilityIds.ShrineChainsOfTheDeep,
        AbilityIds.ShrineGraveweight,
        AbilityIds.ShrineEmberfall,
        AbilityIds.ShrineSunder,
        AbilityIds.ShrineFervor,
        AbilityIds.ShrineUnmake,
        AbilityIds.ShrineSpur,
        AbilityIds.ShrineVeil,
        AbilityIds.ShrineLengthenTheRoad,
        AbilityIds.ShrineHoldTheGate,
    };

    public static readonly string[] SoldierCards = BuildSoldierCards();

    private static string[] BuildSoldierCards()
    {
        var cards = new string[Soldiers.Length];
        for (int index = 0; index < Soldiers.Length; index++)
            cards[index] = SoldierCardId(Soldiers[index]);
        return cards;
    }

    public static string SoldierCardId(SoldierDef def) => "ability/build_" + def.Slug;

    public static int SoldierIndexFromCard(string cardId)
    {
        for (int index = 0; index < Soldiers.Length; index++)
        {
            if (SoldierCards[index] == cardId)
                return index;
        }

        return -1;
    }

    public static int SoldierIndexByType(string unitType)
    {
        if (string.IsNullOrEmpty(unitType))
            return -1;

        for (int index = 0; index < Soldiers.Length; index++)
        {
            if (Soldiers[index].UnitId == unitType)
                return index;
        }

        return -1;
    }

}
