using System.Collections.Generic;

namespace Realm.Maps;

// Balance knobs for scripted ability effectiveness, keyed by soldier slug.
// TowerScale multiplies the effect magnitude of the unit's tower abilities;
// PassiveScale multiplies the effect magnitude of its creep passives.
// WaveSlotSeconds and WaveRestSeconds are global wave-cadence capacity knobs.
public static class BalanceTuning
{
    public const float WaveSlotSeconds = 0.5f;
    public const float WaveRestSeconds = 20f;
    public const float CreepSpeedScale = 1f;
    public const float CreepDurabilityScale = 1f;
    public const float TowerDamageScale = 1.0f;
    public const float SmiteExecuteShare = 0.15f;
    public const float SmiteCastThreshold = 0.15f;

    public static readonly Dictionary<string, float> SpellManaCostBySpell = new()
    {
        ["ability/shrine_chains_of_the_deep"] = 30f,
        ["ability/shrine_graveweight"] = 30f,
        ["ability/shrine_emberfall"] = 30f,
        ["ability/shrine_sunder"] = 30f,
        ["ability/shrine_fervor"] = 22f,
        ["ability/shrine_unmake"] = 27f,
        ["ability/shrine_spur"] = 22f,
        ["ability/shrine_veil"] = 5f,
        ["ability/shrine_lengthen_the_road"] = 30f,
        ["ability/shrine_hold_the_gate"] = 22f,
        ["ability/shrine_smite"] = 0f,
    };

    public static readonly Dictionary<string, float> SpellCooldownBySpell = new()
    {
        ["ability/shrine_chains_of_the_deep"] = 8f,
        ["ability/shrine_graveweight"] = 8f,
        ["ability/shrine_emberfall"] = 8f,
        ["ability/shrine_sunder"] = 8f,
        ["ability/shrine_fervor"] = 8f,
        ["ability/shrine_unmake"] = 8f,
        ["ability/shrine_spur"] = 8f,
        ["ability/shrine_veil"] = 2f,
        ["ability/shrine_lengthen_the_road"] = 8f,
        ["ability/shrine_hold_the_gate"] = 8f,
        ["ability/shrine_smite"] = 45f,
    };

    public static readonly Dictionary<string, float> SpellEffectScaleBySpell = new()
    {
        ["ability/shrine_chains_of_the_deep"] = 8f,
        ["ability/shrine_graveweight"] = 8f,
        ["ability/shrine_emberfall"] = 8f,
        ["ability/shrine_sunder"] = 8f,
        ["ability/shrine_fervor"] = 8f,
        ["ability/shrine_unmake"] = 5f,
        ["ability/shrine_spur"] = 8f,
        ["ability/shrine_veil"] = 8f,
        ["ability/shrine_lengthen_the_road"] = 2f,
        ["ability/shrine_hold_the_gate"] = 15f,
        ["ability/shrine_smite"] = 1f,
    };

    public static float SpellManaCost(string spell) => SpellManaCostBySpell.TryGetValue(spell, out float value) ? value : 0f;

    public static float SpellCooldown(string spell) => SpellCooldownBySpell.TryGetValue(spell, out float value) ? value : 0f;

    public static float SpellEffectScale(string spell) => SpellEffectScaleBySpell.TryGetValue(spell, out float value) ? value : 1f;

    public static readonly Dictionary<string, float> TowerScaleBySlug = new()
    {
        ["grunt_shieldwall"] = 1f,
        ["boar_rider"] = 1f,
        ["ogre_brute"] = 1f,
        ["shaman_drummer"] = 1f,
        ["wind_wyvern"] = 1f,
        ["warhounder"] = 1f,
        ["siege_ogre"] = 0.1019f,
        ["bonesetter"] = 2.6595f,
        ["footman_line"] = 0.0753f,
        ["longbow_skirmisher"] = 0.2592f,
        ["militia_mob"] = 0.0834f,
        ["cleric"] = 0.291f,
        ["knight_gallant"] = 0.2568f,
        ["griffin_scout"] = 0.1099f,
        ["mage_apprentice"] = 0.2584f,
        ["standard_bearer"] = 0.2294f,
        ["nightblade"] = 1.6853f,
        ["thornbark"] = 2.6264f,
        ["skycaller"] = 0.0638f,
        ["moonpriestess"] = 0.2839f,
        ["glade_sentinel"] = 0.1695f,
        ["starfall_drifter"] = 0.1927f,
        ["rootbinder"] = 0.5012f,
        ["imp_swarm"] = 0.3445f,
        ["hellhound"] = 0.0371f,
        ["bone_titan"] = 0.0631f,
        ["shadow_fiend"] = 0.1459f,
        ["void_caller"] = 1.3371f,
        ["flesh_sculptor"] = 0.2273f,
        ["warlock_of_the_gate"] = 0.0185f,
    };

    public static readonly Dictionary<string, float> PassiveScaleBySlug = new()
    {
        ["grunt_shieldwall"] = 0.2654f,
        ["boar_rider"] = 0.365f,
        ["ogre_brute"] = 0.4708f,
        ["shaman_drummer"] = 0.0249f,
        ["wind_wyvern"] = 0.1311f,
        ["warhounder"] = 0.4335f,
        ["siege_ogre"] = 0.0538f,
        ["bonesetter"] = 0.3041f,
        ["footman_line"] = 2.7707f,
        ["longbow_skirmisher"] = 0.1461f,
        ["militia_mob"] = 1.0529f,
        ["cleric"] = 0.0111f,
        ["knight_gallant"] = 0.053f,
        ["griffin_scout"] = 0.6579f,
        ["mage_apprentice"] = 1.2081f,
        ["standard_bearer"] = 0.5262f,
        ["nightblade"] = 0.0761f,
        ["thornbark"] = 0.0395f,
        ["skycaller"] = 0.1697f,
        ["moonpriestess"] = 0.0297f,
        ["glade_sentinel"] = 0.1921f,
        ["starfall_drifter"] = 0.6517f,
        ["rootbinder"] = 0.145f,
        ["imp_swarm"] = 0.1007f,
        ["hellhound"] = 0.2245f,
        ["bone_titan"] = 0.1303f,
        ["shadow_fiend"] = 1.5206f,
        ["void_caller"] = 0.0176f,
        ["flesh_sculptor"] = 0.554f,
        ["warlock_of_the_gate"] = 0.6123f,
    };

    public static float TowerScale(string slug) => TowerScaleBySlug.TryGetValue(slug, out float value) ? value : 1f;

    public static float PassiveScale(string slug) => PassiveScaleBySlug.TryGetValue(slug, out float value) ? value : 1f;
}
