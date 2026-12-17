using System.Collections.Generic;

namespace Realm.Maps;

// Balance knobs for scripted ability effectiveness, keyed by soldier slug.
// TowerScale multiplies the effect magnitude of the unit's tower abilities;
// PassiveScale multiplies the effect magnitude of the unit's creep passives.
// WaveSlotSeconds and WaveRestSeconds are global wave-cadence capacity knobs.
// These values are adjusted by tools/balance/run-balance-suite.mjs.
public static class BalanceTuning
{
    public const float WaveSlotSeconds = 0.5f;
    public const float WaveRestSeconds = 20f;
    public const float CreepSpeedScale = 1f;
    public const float CreepDurabilityScale = 1f;
    public const float TowerDamageScale = 1f;

    public static readonly Dictionary<string, float> TowerScaleBySlug = new()
    {
        ["grunt_shieldwall"] = 1f,
        ["boar_rider"] = 1f,
        ["ogre_brute"] = 1f,
        ["shaman_drummer"] = 1f,
        ["wind_wyvern"] = 1f,
        ["warhounder"] = 1f,
        ["siege_ogre"] = 1f,
        ["bonesetter"] = 16.1083f,
        ["footman_line"] = 0.2732f,
        ["longbow_skirmisher"] = 0.1792f,
        ["militia_mob"] = 1f,
        ["cleric"] = 0.4601f,
        ["knight_gallant"] = 0.5075f,
        ["griffin_scout"] = 1f,
        ["mage_apprentice"] = 0.3728f,
        ["standard_bearer"] = 0.5f,
        ["nightblade"] = 3.8286f,
        ["thornbark"] = 1f,
        ["skycaller"] = 0.1719f,
        ["moonpriestess"] = 0.5871f,
        ["glade_sentinel"] = 0.2599f,
        ["starfall_drifter"] = 0.2524f,
        ["rootbinder"] = 0.4192f,
        ["imp_swarm"] = 0.5423f,
        ["hellhound"] = 0.1894f,
        ["bone_titan"] = 0.4476f,
        ["shadow_fiend"] = 0.4346f,
        ["void_caller"] = 1.7032f,
        ["flesh_sculptor"] = 0.7706f,
        ["warlock_of_the_gate"] = 1f,
    };

    public static readonly Dictionary<string, float> PassiveScaleBySlug = new()
    {
        ["grunt_shieldwall"] = 1f,
        ["boar_rider"] = 0.7967f,
        ["ogre_brute"] = 0.8266f,
        ["shaman_drummer"] = 0.0703f,
        ["wind_wyvern"] = 0.2516f,
        ["warhounder"] = 1f,
        ["siege_ogre"] = 0.1244f,
        ["bonesetter"] = 0.4363f,
        ["footman_line"] = 30f,
        ["longbow_skirmisher"] = 0.2657f,
        ["militia_mob"] = 1f,
        ["cleric"] = 0.061f,
        ["knight_gallant"] = 0.0469f,
        ["griffin_scout"] = 2.2358f,
        ["mage_apprentice"] = 1.4758f,
        ["standard_bearer"] = 1.3084f,
        ["nightblade"] = 0.1492f,
        ["thornbark"] = 0.0918f,
        ["skycaller"] = 0.628f,
        ["moonpriestess"] = 1f,
        ["glade_sentinel"] = 0.3421f,
        ["starfall_drifter"] = 30f,
        ["rootbinder"] = 0.3866f,
        ["imp_swarm"] = 0.2499f,
        ["hellhound"] = 0.4666f,
        ["bone_titan"] = 1f,
        ["shadow_fiend"] = 1f,
        ["void_caller"] = 0.0438f,
        ["flesh_sculptor"] = 1f,
        ["warlock_of_the_gate"] = 1f,
    };

    public static float TowerScale(string slug) => TowerScaleBySlug.TryGetValue(slug, out float value) ? value : 1f;

    public static float PassiveScale(string slug) => PassiveScaleBySlug.TryGetValue(slug, out float value) ? value : 1f;
}
