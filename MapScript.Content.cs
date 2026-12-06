using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>One of the four creep factions. The enum order is the order trait counts are stored in.</summary>
public enum Faction
{
    Orc = 0,
    Human = 1,
    Elf = 2,
    Demon = 3,
}

/// <summary>
/// The passive a creep carries. Creeps never attack and never cast, so every entry here is self-defence,
/// an aura that helps other creeps, or an on-death effect.
/// </summary>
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

/// <summary>One tower's activatable ability, unlocked by a trait recipe.</summary>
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
    Tithe,
    Split,
}

/// <summary>A trait requirement. Counts are per faction, and tier two always contains tier one's components.</summary>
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

    /// <summary>The recipe as the card shows it, for example "2x Human + 1x Orc".</summary>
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

/// <summary>One of the thirty creeps, as the map script needs it: its faction trait and its passive.</summary>
public sealed class CreepDef
{
    public CreepDef(string slug, string name, Faction faction, CreepPassive passive)
    {
        Slug = slug;
        Name = name;
        Faction = faction;
        Passive = passive;
    }

    public string Slug { get; }
    public string Name { get; }
    public Faction Faction { get; }
    public CreepPassive Passive { get; }
    public string UnitId => "unit/creep_" + Slug;

    /// <summary>The item that sits on the tower and only says which creep it spawns.</summary>
    public string SigilId => "item/sigil_" + Slug;
}

/// <summary>One of the thirty towers: its recipe and the attribute its soulbound item grants a creep.</summary>
public sealed class TowerDef
{
    public TowerDef(string slug, string name, TowerAbility ability, string grants, Recipe tier1, Recipe tier2,
        string projectile = "weapon/arrow")
    {
        Slug = slug;
        Name = name;
        Ability = ability;
        Grants = grants;
        Tier1 = tier1;
        Tier2 = tier2;
        Projectile = projectile;
    }

    public string Slug { get; }
    public string Name { get; }
    public TowerAbility Ability { get; }
    public string Grants { get; }
    public Recipe Tier1 { get; }
    public Recipe Tier2 { get; }

    /// <summary>The weapon whose model the tower's shot flies as; the map draws it because the engine cannot name a building's weapon for its own projectile request.</summary>
    public string Projectile { get; }
    public string BuildingId => "building/tower_" + Slug;
    public string AbilityId => "ability/tower_" + Slug;

    /// <summary>The item the tower hands to every creep it spawns: one attribute, one stack per hero level.</summary>
    public string SoulItemId => "item/tower_" + Slug;

    /// <summary>Support towers pay their ability out to allied towers instead of to the creeps in front of them.</summary>
    public bool IsSupportAura => Ability is TowerAbility.Standard or TowerAbility.Cadence or TowerAbility.Ward
        or TowerAbility.CinderMark or TowerAbility.Frenzy or TowerAbility.Tithe;
}

/// <summary>The authored content of the map. Everything else in the script is rules.</summary>
public static class MapContent
{
    /// <summary>Flat amount of one attribute that a tower's soulbound item grants per hero level.</summary>
    public const float SoulboundPerLevel = 2f;

    public static readonly CreepDef[] Creeps =
    {
        new("grunt_shieldwall", "Grunt Shieldwall", Faction.Orc, CreepPassive.ShieldWall),
        new("boar_rider", "Boar Rider", Faction.Orc, CreepPassive.Stampede),
        new("ogre_brute", "Ogre Brute", Faction.Orc, CreepPassive.SecondWind),
        new("shaman_drummer", "Shaman Drummer", Faction.Orc, CreepPassive.WarDrum),
        new("wind_wyvern", "Wind Wyvern", Faction.Orc, CreepPassive.SkinShed),
        new("warhounder", "Warhounder", Faction.Orc, CreepPassive.PackSpeed),
        new("siege_ogre", "Siege Ogre", Faction.Orc, CreepPassive.Plating),
        new("bonesetter", "Bonesetter", Faction.Orc, CreepPassive.GraveWard),
        new("footman_line", "Footman Line", Faction.Human, CreepPassive.ShieldDiscipline),
        new("longbow_skirmisher", "Longbow Skirmisher", Faction.Human, CreepPassive.LightFeet),
        new("militia_mob", "Militia Mob", Faction.Human, CreepPassive.Numbers),
        new("cleric", "Cleric", Faction.Human, CreepPassive.Sanctuary),
        new("knight_gallant", "Knight Gallant", Faction.Human, CreepPassive.Oath),
        new("griffin_scout", "Griffin Scout", Faction.Human, CreepPassive.Spotter),
        new("mage_apprentice", "Mage Apprentice", Faction.Human, CreepPassive.Spellshield),
        new("standard_bearer", "Standard Bearer", Faction.Human, CreepPassive.Banner),
        new("nightblade", "Nightblade", Faction.Elf, CreepPassive.Fade),
        new("thornbark", "Thornbark", Faction.Elf, CreepPassive.BarkSkin),
        new("skycaller", "Skycaller", Faction.Elf, CreepPassive.Tailwind),
        new("moonpriestess", "Moonpriestess", Faction.Elf, CreepPassive.Moonwell),
        new("glade_sentinel", "Glade Sentinel", Faction.Elf, CreepPassive.Camouflage),
        new("starfall_drifter", "Starfall Drifter", Faction.Elf, CreepPassive.Nova),
        new("rootbinder", "Rootbinder", Faction.Elf, CreepPassive.Regrowth),
        new("imp_swarm", "Imp Swarm", Faction.Demon, CreepPassive.Fission),
        new("hellhound", "Hellhound", Faction.Demon, CreepPassive.Bloodscent),
        new("bone_titan", "Bone Titan", Faction.Demon, CreepPassive.Gravemind),
        new("shadow_fiend", "Shadow Fiend", Faction.Demon, CreepPassive.SoulHarvest),
        new("void_caller", "Void Caller", Faction.Demon, CreepPassive.Attunement),
        new("flesh_sculptor", "Flesh Sculptor", Faction.Demon, CreepPassive.MendOthers),
        new("warlock_of_the_gate", "Warlock of the Gate", Faction.Demon, CreepPassive.GateAura),
    };

    public static readonly TowerDef[] Towers =
    {
        new("watchtower", "Watchtower", TowerAbility.Marked, "Vitality",
            new Recipe(1, 1, 0, 0), new Recipe(1, 2, 0, 0)),
        new("crossbow_nest", "Crossbow Nest", TowerAbility.Volley, "Agility",
            new Recipe(0, 1, 1, 0), new Recipe(0, 2, 1, 0)),
        new("arbalest_roost", "Arbalest Roost", TowerAbility.Pierce, "Strength",
            new Recipe(0, 2, 0, 0), new Recipe(1, 2, 0, 0)),
        new("snipers_roost", "Sniper's Roost", TowerAbility.LongShot, "Agility",
            new Recipe(0, 2, 1, 0), new Recipe(0, 2, 2, 0)),
        new("flintlock_battery", "Flintlock Battery", TowerAbility.Drill, "Agility",
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/bolt"),
        new("glaive_launcher", "Glaive Launcher", TowerAbility.Ricochet, "Vitality",
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 1, 1), "weapon/glaive"),
        new("stormrod", "Stormrod", TowerAbility.Arc, "Intelligence",
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 2, 1), "weapon/orb"),
        new("mortar_pit", "Mortar Pit", TowerAbility.DeeperCrater, "Vitality",
            new Recipe(1, 1, 0, 0), new Recipe(2, 1, 0, 0), "weapon/cannonball"),
        new("grenadier_post", "Grenadier Post", TowerAbility.Cluster, "Strength",
            new Recipe(1, 0, 0, 0), new Recipe(2, 1, 0, 0), "weapon/bolt"),
        new("siege_ballista", "Siege Ballista", TowerAbility.Sunder, "Strength",
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 0, 2), "weapon/bolt"),
        new("skull_battery", "Skull Battery", TowerAbility.BoneTide, "Wisdom",
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 0, 2), "weapon/shock"),
        new("frost_spire", "Frost Spire", TowerAbility.Chill, "Strength",
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 2, 0), "weapon/shock"),
        new("wardens_crossbow", "Warden's Crossbow", TowerAbility.Snare, "Strength",
            new Recipe(1, 1, 0, 0), new Recipe(1, 1, 1, 0)),
        new("tidecaller", "Tidecaller", TowerAbility.Undertow, "Intelligence",
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 1, 2), "weapon/shock"),
        new("flame_caster", "Flame Caster", TowerAbility.Ignite, "Intelligence",
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 1, 2), "weapon/shock"),
        new("poisoners_lodge", "Poisoner's Lodge", TowerAbility.Venom, "Wisdom",
            new Recipe(0, 1, 0, 1), new Recipe(0, 2, 0, 1), "weapon/bolt"),
        new("hex_totem", "Hex Totem", TowerAbility.Hex, "Fortune",
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 1, 1), "weapon/orb"),
        new("ivory_prism", "Ivory Prism", TowerAbility.Prism, "Fortune",
            new Recipe(1, 1, 0, 0), new Recipe(1, 1, 1, 0), "weapon/shock"),
        new("chrono_spire", "Chrono Spire", TowerAbility.Tempo, "Agility",
            new Recipe(1, 0, 1, 0), new Recipe(2, 0, 1, 0), "weapon/orb"),
        new("void_cannon", "Void Cannon", TowerAbility.Collapse, "Intelligence",
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 2, 1), "weapon/orb"),
        new("spellbreaker_spire", "Spellbreaker Spire", TowerAbility.Shatter, "Vitality",
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/orb"),
        // Tier two adds the Human to tier one's Orc and Demon. A tier two that shares only one component of its tier
        // one is not a higher tier: it would unlock the stronger ability without ever meeting the weaker recipe.
        new("writ_of_punishment", "Writ of Punishment", TowerAbility.Sentence, "Agility",
            new Recipe(1, 0, 0, 1), new Recipe(1, 1, 0, 1), "weapon/orb"),
        new("beacon_of_judgement", "Beacon of Judgement", TowerAbility.Verdict, "Vitality",
            new Recipe(0, 1, 2, 0), new Recipe(0, 1, 2, 1)),
        new("banner_tower", "Banner Tower", TowerAbility.Standard, "Vitality",
            new Recipe(0, 1, 1, 0), new Recipe(0, 2, 1, 0)),
        new("war_drum_tower", "War Drum Tower", TowerAbility.Cadence, "Strength",
            new Recipe(1, 0, 1, 0), new Recipe(2, 0, 1, 0), "weapon/shock"),
        new("shrine_of_warding", "Shrine of Warding", TowerAbility.Ward, "Intelligence",
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/orb"),
        new("ash_sentinel", "Ash Sentinel", TowerAbility.CinderMark, "Vitality",
            new Recipe(0, 0, 1, 1), new Recipe(1, 0, 1, 1), "weapon/cannonball"),
        new("frenzy_totem", "Frenzy Totem", TowerAbility.Frenzy, "Agility",
            new Recipe(1, 1, 0, 0), new Recipe(2, 1, 0, 0), "weapon/shock"),
        new("bounty_ledger", "Bounty Ledger", TowerAbility.Tithe, "Fortune",
            new Recipe(1, 1, 0, 0), new Recipe(1, 2, 0, 0)),
        new("twin_spire", "Twin Spire", TowerAbility.Split, "Wisdom",
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 2, 0), "weapon/bolt"),
    };

    public static CreepDef Creep(string slug)
    {
        for (int index = 0; index < Creeps.Length; index++)
        {
            if (Creeps[index].Slug == slug)
                return Creeps[index];
        }

        return null;
    }

    public static TowerDef Tower(string slug)
    {
        for (int index = 0; index < Towers.Length; index++)
        {
            if (Towers[index].Slug == slug)
                return Towers[index];
        }

        return null;
    }

    public static int CreepIndex(string slug)
    {
        for (int index = 0; index < Creeps.Length; index++)
        {
            if (Creeps[index].Slug == slug)
                return index;
        }

        return -1;
    }

    public static int TowerIndex(string slug)
    {
        for (int index = 0; index < Towers.Length; index++)
        {
            if (Towers[index].Slug == slug)
                return index;
        }

        return -1;
    }

    /// <summary>The ten spells the shrine's spell book opens onto, in grid order.</summary>
    public static readonly string[] ShrineSpells =
    {
        "ability/shrine_emberfall",
        "ability/shrine_graveweight",
        "ability/shrine_sunder",
        "ability/shrine_fervor",
        "ability/shrine_spur",
        "ability/shrine_chains_of_the_deep",
        "ability/shrine_unmake",
        "ability/shrine_lengthen_the_road",
        "ability/shrine_veil",
        "ability/shrine_hold_the_gate",
    };

    /// <summary>The card that opens the spell book, the card that backs out of it, and the one spell left outside it.</summary>
    public const string SpellBookAbility = "ability/spell_book";

    /// <summary>The build card the builder carries: it places the blueprint the tower draft is played on.</summary>
    public const string BuildBlueprintAbility = "ability/build_blueprint";

    public const string SpellBookCloseAbility = "ability/spell_book_close";

    public const string SmiteAbility = "ability/shrine_smite";

    /// <summary>The placeholder the builder's build command raises; it becomes the tower the player drafts on it.</summary>
    public const string BlueprintBuildingId = "building/blueprint";

    /// <summary>One draft card per tower, in tower order: a blueprint offers any three of them.</summary>
    public static readonly string[] TowerCards = BuildTowerCards();

    private static string[] BuildTowerCards()
    {
        var cards = new string[Towers.Length];
        for (int index = 0; index < Towers.Length; index++)
            cards[index] = TowerCardId(Towers[index]);
        return cards;
    }

    /// <summary>The card that raises one tower from a blueprint.</summary>
    public static string TowerCardId(TowerDef def) => "ability/build_" + def.Slug;

    /// <summary>The tower a draft card raises, or -1 when the id is not one of ours.</summary>
    public static int TowerIndexFromCard(string cardId)
    {
        for (int index = 0; index < Towers.Length; index++)
        {
            if (TowerCards[index] == cardId)
                return index;
        }

        return -1;
    }
    /// <summary>One draft card per creep, in creep order: a tower offers any three of them.</summary>
    public static readonly string[] CreepCards = BuildCreepCards();

    private static string[] BuildCreepCards()
    {
        var cards = new string[Creeps.Length];
        for (int index = 0; index < Creeps.Length; index++)
            cards[index] = CreepCardId(Creeps[index]);
        return cards;
    }

    /// <summary>The card that binds one creep to a tower.</summary>
    public static string CreepCardId(CreepDef def) => "ability/draft_creep_" + def.Slug;

    /// <summary>The creep a draft card binds, or -1 when the id is not one of ours.</summary>
    public static int CreepIndexFromCard(string cardId)
    {
        for (int index = 0; index < Creeps.Length; index++)
        {
            if (CreepCards[index] == cardId)
                return index;
        }

        return -1;
    }

    /// <summary>The dice cards that draw three more options into an open draft.</summary>
    public const string RerollTowersAbility = "ability/reroll_towers";

    public const string RerollCreepsAbility = "ability/reroll_creeps";

    /// <summary>The card every tower carries: it exchanges this tower's place with another of the player's towers.</summary>
    public const string SwapTowersAbility = "ability/swap_towers";
}
