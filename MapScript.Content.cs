using System.Collections.Generic;

namespace Realm.Maps;

public enum Faction
{
    Orc = 0,
    Human = 1,
    Elf = 2,
    Demon = 3,
}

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

public readonly struct Recipe
{
    public Recipe(int orc, int human, int elf, int demon)
    {
        Orc = orc;
        Human = human;
        Elf = elf;
        Demon = demon;
    }

    public int Orc { get; }
    public int Human { get; }
    public int Elf { get; }
    public int Demon { get; }

    public bool MetBy(int[] counts) =>
        counts[(int)Faction.Orc] >= Orc
        && counts[(int)Faction.Human] >= Human
        && counts[(int)Faction.Elf] >= Elf
        && counts[(int)Faction.Demon] >= Demon;

    public override string ToString()
    {
        var parts = new List<string>(4);
        if (Human > 0) parts.Add(Human + "x Human");
        if (Orc > 0) parts.Add(Orc + "x Orc");
        if (Elf > 0) parts.Add(Elf + "x Elf");
        if (Demon > 0) parts.Add(Demon + "x Demon");
        return parts.Count == 0 ? "no traits" : string.Join(" + ", parts);
    }
}

public sealed class SoldierDef
{
    public SoldierDef(string slug, string name, Faction faction, CreepPassive passive, TowerAbility ability,
        Recipe tier1, Recipe tier2, string projectile = "weapon/arrow")
    {
        Slug = slug;
        Name = name;
        Faction = faction;
        Passive = passive;
        Ability = ability;
        Tier1 = tier1;
        Tier2 = tier2;
        Projectile = projectile;
    }

    public string Slug { get; }
    public string Name { get; }
    public Faction Faction { get; }
    public CreepPassive Passive { get; }
    public TowerAbility Ability { get; }
    public Recipe Tier1 { get; }
    public Recipe Tier2 { get; }

    public string Projectile { get; }

    public string UnitId => "unit/creep_" + Slug;

    public bool IsSupportAura => Ability is TowerAbility.Standard or TowerAbility.Cadence or TowerAbility.Ward
        or TowerAbility.CinderMark or TowerAbility.Frenzy or TowerAbility.Ledger;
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
        new("grunt_shieldwall", "Grunt Shieldwall", Faction.Orc, CreepPassive.ShieldWall, TowerAbility.Marked,
            new Recipe(1, 1, 0, 0), new Recipe(1, 2, 0, 0), "weapon/tower_grunt_shieldwall"),
        new("boar_rider", "Boar Rider", Faction.Orc, CreepPassive.Stampede, TowerAbility.Volley,
            new Recipe(0, 1, 1, 0), new Recipe(0, 2, 1, 0), "weapon/tower_boar_rider"),
        new("ogre_brute", "Ogre Brute", Faction.Orc, CreepPassive.SecondWind, TowerAbility.Pierce,
            new Recipe(0, 2, 0, 0), new Recipe(1, 2, 0, 0), "weapon/tower_ogre_brute"),
        new("shaman_drummer", "Shaman Drummer", Faction.Orc, CreepPassive.WarDrum, TowerAbility.LongShot,
            new Recipe(0, 2, 1, 0), new Recipe(0, 2, 2, 0), "weapon/tower_shaman_drummer"),
        new("wind_wyvern", "Wind Wyvern", Faction.Orc, CreepPassive.SkinShed, TowerAbility.Drill,
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/tower_wind_wyvern"),
        new("warhounder", "Warhounder", Faction.Orc, CreepPassive.PackSpeed, TowerAbility.Ricochet,
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 1, 1), "weapon/tower_warhounder"),
        new("siege_ogre", "Siege Ogre", Faction.Orc, CreepPassive.Plating, TowerAbility.Arc,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 2, 1), "weapon/tower_siege_ogre"),
        new("bonesetter", "Bonesetter", Faction.Orc, CreepPassive.GraveWard, TowerAbility.DeeperCrater,
            new Recipe(1, 1, 0, 0), new Recipe(2, 1, 0, 0), "weapon/tower_bonesetter"),
        new("footman_line", "Footman Line", Faction.Human, CreepPassive.ShieldDiscipline, TowerAbility.Cluster,
            new Recipe(1, 0, 0, 0), new Recipe(2, 1, 0, 0), "weapon/tower_footman_line"),
        new("longbow_skirmisher", "Longbow Skirmisher", Faction.Human, CreepPassive.LightFeet, TowerAbility.Sunder,
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 0, 2), "weapon/tower_longbow_skirmisher"),
        new("militia_mob", "Militia Mob", Faction.Human, CreepPassive.Numbers, TowerAbility.BoneTide,
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 0, 2), "weapon/tower_militia_mob"),
        new("cleric", "Cleric", Faction.Human, CreepPassive.Sanctuary, TowerAbility.Chill,
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 2, 0), "weapon/tower_cleric"),
        new("knight_gallant", "Knight Gallant", Faction.Human, CreepPassive.Oath, TowerAbility.Snare,
            new Recipe(1, 1, 0, 0), new Recipe(1, 1, 1, 0), "weapon/tower_knight_gallant"),
        new("griffin_scout", "Griffin Scout", Faction.Human, CreepPassive.Spotter, TowerAbility.Undertow,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 1, 2), "weapon/tower_griffin_scout"),
        new("mage_apprentice", "Mage Apprentice", Faction.Human, CreepPassive.Spellshield, TowerAbility.Ignite,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 1, 2), "weapon/tower_mage_apprentice"),
        new("standard_bearer", "Standard Bearer", Faction.Human, CreepPassive.Banner, TowerAbility.Venom,
            new Recipe(0, 1, 0, 1), new Recipe(0, 2, 0, 1), "weapon/tower_standard_bearer"),
        new("nightblade", "Nightblade", Faction.Elf, CreepPassive.Fade, TowerAbility.Hex,
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 1, 1), "weapon/tower_nightblade"),
        new("thornbark", "Thornbark", Faction.Elf, CreepPassive.BarkSkin, TowerAbility.Prism,
            new Recipe(1, 1, 0, 0), new Recipe(1, 1, 1, 0), "weapon/tower_thornbark"),
        new("skycaller", "Skycaller", Faction.Elf, CreepPassive.Tailwind, TowerAbility.Tempo,
            new Recipe(1, 0, 1, 0), new Recipe(2, 0, 1, 0), "weapon/tower_skycaller"),
        new("moonpriestess", "Moonpriestess", Faction.Elf, CreepPassive.Moonwell, TowerAbility.Collapse,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 2, 1), "weapon/tower_moonpriestess"),
        new("glade_sentinel", "Glade Sentinel", Faction.Elf, CreepPassive.Camouflage, TowerAbility.Shatter,
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/tower_glade_sentinel"),
        new("starfall_drifter", "Starfall Drifter", Faction.Elf, CreepPassive.Nova, TowerAbility.Sentence,
            new Recipe(1, 0, 0, 1), new Recipe(1, 1, 0, 1), "weapon/tower_starfall_drifter"),
        new("rootbinder", "Rootbinder", Faction.Elf, CreepPassive.Regrowth, TowerAbility.Verdict,
            new Recipe(0, 1, 2, 0), new Recipe(0, 1, 2, 1), "weapon/tower_rootbinder"),
        new("imp_swarm", "Imp Swarm", Faction.Demon, CreepPassive.Fission, TowerAbility.Standard,
            new Recipe(0, 1, 1, 0), new Recipe(0, 2, 1, 0), "weapon/tower_imp_swarm"),
        new("hellhound", "Hellhound", Faction.Demon, CreepPassive.Bloodscent, TowerAbility.Cadence,
            new Recipe(1, 0, 1, 0), new Recipe(2, 0, 1, 0), "weapon/tower_hellhound"),
        new("bone_titan", "Bone Titan", Faction.Demon, CreepPassive.Gravemind, TowerAbility.Ward,
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/tower_bone_titan"),
        new("shadow_fiend", "Shadow Fiend", Faction.Demon, CreepPassive.SoulHarvest, TowerAbility.CinderMark,
            new Recipe(0, 0, 1, 1), new Recipe(1, 0, 1, 1), "weapon/tower_shadow_fiend"),
        new("void_caller", "Void Caller", Faction.Demon, CreepPassive.Attunement, TowerAbility.Frenzy,
            new Recipe(1, 1, 0, 0), new Recipe(2, 1, 0, 0), "weapon/tower_void_caller"),
        new("flesh_sculptor", "Flesh Sculptor", Faction.Demon, CreepPassive.MendOthers, TowerAbility.Ledger,
            new Recipe(1, 1, 0, 0), new Recipe(1, 2, 0, 0), "weapon/tower_flesh_sculptor"),
        new("warlock_of_the_gate", "Warlock of the Gate", Faction.Demon, CreepPassive.GateAura, TowerAbility.Split,
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 2, 0), "weapon/tower_warlock_of_the_gate"),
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
