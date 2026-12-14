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

public static class MapContent
{
    public const string AbilityStatSource = "tm_sigil";

    public static readonly SoldierDef[] Soldiers =
    {
        new("grunt_shieldwall", "Grunt Shieldwall", Faction.Orc, CreepPassive.ShieldWall, TowerAbility.Marked,
            new Recipe(1, 1, 0, 0), new Recipe(1, 2, 0, 0), "weapon/arrow"),
        new("boar_rider", "Boar Rider", Faction.Orc, CreepPassive.Stampede, TowerAbility.Volley,
            new Recipe(0, 1, 1, 0), new Recipe(0, 2, 1, 0), "weapon/shock"),
        new("ogre_brute", "Ogre Brute", Faction.Orc, CreepPassive.SecondWind, TowerAbility.Pierce,
            new Recipe(0, 2, 0, 0), new Recipe(1, 2, 0, 0), "weapon/bolt"),
        new("shaman_drummer", "Shaman Drummer", Faction.Orc, CreepPassive.WarDrum, TowerAbility.LongShot,
            new Recipe(0, 2, 1, 0), new Recipe(0, 2, 2, 0), "weapon/arrow"),
        new("wind_wyvern", "Wind Wyvern", Faction.Orc, CreepPassive.SkinShed, TowerAbility.Drill,
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/bolt"),
        new("warhounder", "Warhounder", Faction.Orc, CreepPassive.PackSpeed, TowerAbility.Ricochet,
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 1, 1), "weapon/glaive"),
        new("siege_ogre", "Siege Ogre", Faction.Orc, CreepPassive.Plating, TowerAbility.Arc,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 2, 1), "weapon/orb"),
        new("bonesetter", "Bonesetter", Faction.Orc, CreepPassive.GraveWard, TowerAbility.DeeperCrater,
            new Recipe(1, 1, 0, 0), new Recipe(2, 1, 0, 0), "weapon/cannonball"),
        new("footman_line", "Footman Line", Faction.Human, CreepPassive.ShieldDiscipline, TowerAbility.Cluster,
            new Recipe(1, 0, 0, 0), new Recipe(2, 1, 0, 0), "weapon/bolt"),
        new("longbow_skirmisher", "Longbow Skirmisher", Faction.Human, CreepPassive.LightFeet, TowerAbility.Sunder,
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 0, 2), "weapon/bolt"),
        new("militia_mob", "Militia Mob", Faction.Human, CreepPassive.Numbers, TowerAbility.BoneTide,
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 0, 2), "weapon/shock"),
        new("cleric", "Cleric", Faction.Human, CreepPassive.Sanctuary, TowerAbility.Chill,
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 2, 0), "weapon/shock"),
        new("knight_gallant", "Knight Gallant", Faction.Human, CreepPassive.Oath, TowerAbility.Snare,
            new Recipe(1, 1, 0, 0), new Recipe(1, 1, 1, 0), "weapon/arrow"),
        new("griffin_scout", "Griffin Scout", Faction.Human, CreepPassive.Spotter, TowerAbility.Undertow,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 1, 2), "weapon/shock"),
        new("mage_apprentice", "Mage Apprentice", Faction.Human, CreepPassive.Spellshield, TowerAbility.Ignite,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 1, 2), "weapon/shock"),
        new("standard_bearer", "Standard Bearer", Faction.Human, CreepPassive.Banner, TowerAbility.Venom,
            new Recipe(0, 1, 0, 1), new Recipe(0, 2, 0, 1), "weapon/bolt"),
        new("nightblade", "Nightblade", Faction.Elf, CreepPassive.Fade, TowerAbility.Hex,
            new Recipe(1, 0, 0, 1), new Recipe(1, 0, 1, 1), "weapon/orb"),
        new("thornbark", "Thornbark", Faction.Elf, CreepPassive.BarkSkin, TowerAbility.Prism,
            new Recipe(1, 1, 0, 0), new Recipe(1, 1, 1, 0), "weapon/shock"),
        new("skycaller", "Skycaller", Faction.Elf, CreepPassive.Tailwind, TowerAbility.Tempo,
            new Recipe(1, 0, 1, 0), new Recipe(2, 0, 1, 0), "weapon/orb"),
        new("moonpriestess", "Moonpriestess", Faction.Elf, CreepPassive.Moonwell, TowerAbility.Collapse,
            new Recipe(0, 0, 1, 1), new Recipe(0, 0, 2, 1), "weapon/orb"),
        new("glade_sentinel", "Glade Sentinel", Faction.Elf, CreepPassive.Camouflage, TowerAbility.Shatter,
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/orb"),
        new("starfall_drifter", "Starfall Drifter", Faction.Elf, CreepPassive.Nova, TowerAbility.Sentence,
            new Recipe(1, 0, 0, 1), new Recipe(1, 1, 0, 1), "weapon/orb"),
        new("rootbinder", "Rootbinder", Faction.Elf, CreepPassive.Regrowth, TowerAbility.Verdict,
            new Recipe(0, 1, 2, 0), new Recipe(0, 1, 2, 1), "weapon/arrow"),
        new("imp_swarm", "Imp Swarm", Faction.Demon, CreepPassive.Fission, TowerAbility.Standard,
            new Recipe(0, 1, 1, 0), new Recipe(0, 2, 1, 0), "weapon/arrow"),
        new("hellhound", "Hellhound", Faction.Demon, CreepPassive.Bloodscent, TowerAbility.Cadence,
            new Recipe(1, 0, 1, 0), new Recipe(2, 0, 1, 0), "weapon/shock"),
        new("bone_titan", "Bone Titan", Faction.Demon, CreepPassive.Gravemind, TowerAbility.Ward,
            new Recipe(0, 1, 0, 1), new Recipe(0, 1, 0, 2), "weapon/orb"),
        new("shadow_fiend", "Shadow Fiend", Faction.Demon, CreepPassive.SoulHarvest, TowerAbility.CinderMark,
            new Recipe(0, 0, 1, 1), new Recipe(1, 0, 1, 1), "weapon/cannonball"),
        new("void_caller", "Void Caller", Faction.Demon, CreepPassive.Attunement, TowerAbility.Frenzy,
            new Recipe(1, 1, 0, 0), new Recipe(2, 1, 0, 0), "weapon/orb"),
        new("flesh_sculptor", "Flesh Sculptor", Faction.Demon, CreepPassive.MendOthers, TowerAbility.Ledger,
            new Recipe(1, 1, 0, 0), new Recipe(1, 2, 0, 0), "weapon/arrow"),
        new("warlock_of_the_gate", "Warlock of the Gate", Faction.Demon, CreepPassive.GateAura, TowerAbility.Split,
            new Recipe(0, 1, 1, 0), new Recipe(0, 1, 2, 0), "weapon/bolt"),
    };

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

    public const string SpellBookAbility = "ability/spell_book";

    public const string BuildBlueprintAbility = "ability/build_blueprint";

    public const string SpellBookCloseAbility = "ability/spell_book_close";

    public const string SmiteAbility = "ability/shrine_smite";

    public const string BlueprintBuildingId = "building/blueprint";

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

    public const string RerollSoldiersAbility = "ability/reroll_towers";

    public const string SwapSoldiersAbility = "ability/swap_towers";

    public const string BuilderUnitId = "unit/builder_avatar";

    public const string GiftAbility = "ability/gift_sigil";
}
