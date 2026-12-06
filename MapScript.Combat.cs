using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Tower abilities are riders on the engine's own attacks: the engine shoots, the map script adds what the
/// recipe unlocked. Creep passives are the same idea from the other side, because a creep never casts.
/// </summary>
public partial class MapScript
{
    private const float AuraTick = 0.5f;

    /// <summary>Poison's damage per stack per second, and how long the stacks last after the last application.</summary>
    private const float PoisonDpsPerStack = 0.8f;
    private const float PoisonSeconds = 4f;

    private const float ProjectileSpacing = 0.12f;
    private const float ProjectileSpeed = 28f;

    // Splash is a share of the tower's own attack damage, not of the victim's health. The tower's damage is the number
    // hero levels, the Banner aura and every other attack buff already move, so a splash ability scales with the tower
    // that fires it and stays an anti-swarm tool; a share of the victim's health did neither, which put Mortar Pit's
    // anti-tank numbers on Grenadier Post's body and let a level 1 tower hit as hard as a fed one.
    private const float ClusterSplashRatio = 0.35f;
    private const float CraterSplashRatio = 0.5f;
    private const float CraterSplashRatioTier2 = 0.75f;

    /// <summary>What an outer-ring body takes before tier two widens the crater and the ring stops losing damage.</summary>
    private const float CraterOuterRingLoss = 0.5f;

    // Hex and Ivory Prism are the two crit abilities, so they fire on the tower's own critical strike chance and read
    // its critical multiplier instead of a rate and a number written into the script. The shares below keep the figures
    // these two shipped with while making them derivative: a multiplier of 2 leaves Hex's mark at 6 armour and a
    // multiplier of 2.5 leaves Prism's extra strike at three quarters of a hit.
    private const float HexMarkPerMultiplier = -3f;
    private const float HexSplashMarkShare = 2f / 3f;
    private const float PrismSplashShare = 0.5f;

    /// <summary>
    /// Pierce's share: the fraction of the target's armour each Arbalest shot is paid back for, and how often tier two
    /// takes the rest of it. Tier one ignores half the armour on every shot, tier two ignores all of it every third shot.
    /// </summary>
    private const float PierceShare = 0.5f;
    private const int PierceFullEvery = 3;

    // ---- creep passive dials ----------------------------------------------------------------

    /// <summary>How far the Griffin Scout's jamming reaches, and how much reach it takes off a tower.</summary>
    private const float SpotterRadius = 4f;
    private const float SpotterRangeLoss = 0.15f;

    /// <summary>The Longbow Skirmisher's dodge: a floor, plus more as its health empties.</summary>
    private const float LightFeetBaseEvasion = 0.10f;
    private const float LightFeetMissingEvasion = 0.5f;
    private const float LightFeetMaxEvasion = 0.65f;

    /// <summary>The Glade Sentinel's dodge, which attacking it cannot wear away.</summary>
    private const float CamouflageEvasion = 0.3f;

    /// <summary>Bark Skin's block: base plus a growing stack, reset after this long without a hit.</summary>
    private const float BarkSkinLullSeconds = 4f;
    private const float BarkSkinBaseBlock = 4f;
    private const float BarkSkinBlockPerStack = 1.5f;
    private const float BarkSkinBlockShare = 0.6f;
    private const int BarkSkinMaxStacks = 12;

    /// <summary>Oath's armour ramp, one step per second alive.</summary>
    private const float OathArmorPerSecond = 1.5f;
    private const float OathArmorCap = 60f;

    /// <summary>Attunement's health, armour and resistance ramp, one step per second alive.</summary>
    private const float AttuneArmorPerSecond = 1f;
    private const float AttuneArmorCap = 40f;
    private const float AttuneResistPerSecond = 1f;
    private const float AttuneResistCap = 40f;
    private const float AttuneHealthPerSecond = 0.02f;
    private const float AttuneHealthCap = 0.6f;

    /// <summary>Spellshield's pool, and how fast it comes back once the wearer has been left alone.</summary>
    private const float SpellshieldPoolShare = 0.3f;
    private const float SpellshieldRefillPause = 4f;
    private const float SpellshieldRefillShare = 0.1f;

    /// <summary>Mend Others: the radius it covers, the share it soaks, and how fast it heals that share back.</summary>
    private const float MendRadius = 4f;
    private const float MendShare = 0.35f;
    private const float MendRegenPerSecond = 6f;

    /// <summary>How far a death feeds a Shadow Fiend's Soul Harvest, and how many deaths one may hold.</summary>
    private const float SoulHarvestRadius = 3f;
    private const int SoulHarvestMaxStacks = 75;
    private float _auraTimer;

    // The tower whose rider is being applied right now. A rider deals its own typed damage, and that damage is raised
    // straight back into OnUnitDamaged with this tower as the attacker; without this the rider hits itself forever.
    private UnitId _riderSource = UnitId.Invalid;

    private void RegisterStatKeys()
    {
        IGameAPI api = _api!;
        // Named buff stat keys used by the shrine's control spells.
        api.RegisterBuffModifier("tm_slow", "MovementSpeed", true, -0.35f);
        api.RegisterBuffModifier("tm_heavy", "MovementSpeed", true, -0.55f);
        api.RegisterBuffModifier("tm_shred", "Armor", false, -8f);
        api.RegisterBuffModifier("tm_dread", "MagicResistance", false, -8f);
        api.RegisterBuffModifier("tm_mark", "Armor", false, -6f);
        api.RegisterBuffModifier("tm_fervor", "AttackSpeed", true, 0.6f);
        api.RegisterBuffModifier("tm_spur", "MovementSpeed", true, 0.4f);
    }

    // ---- events ----------------------------------------------------------------------------

    private void OnUnitAttacked(IGameAPI api, UnitId attacker, UnitId target)
    {
        TowerState? tower = TowerOf(attacker);
        if (tower == null || !tower.Active || tower.Tier == 0 || target.IsDead)
            return;

        float now = api.GameElapsedTime;
        tower.ShotCount++;

        switch (tower.Def.Ability)
        {
            case TowerAbility.Volley:
            {
                int extra = tower.Tier >= 2 ? 2 : 1;
                StrikeNearby(api, tower, target, extra, 0.6f, 6f);
                break;
            }
            case TowerAbility.Ricochet:
            {
                int bounces = tower.Tier >= 2 ? 2 : 1;
                StrikeNearby(api, tower, target, bounces, tower.Tier >= 2 ? 0.45f : 0.35f, 7f);
                break;
            }
            case TowerAbility.Arc:
            {
                int links = tower.Tier >= 2 ? 2 : 1;
                StrikeNearby(api, tower, target, links, tower.Tier >= 2 ? 0.6f : 0.45f, 6f);
                api.SpawnVisualEffect("vfx/burst_void", target.Position, 0.8f);
                break;
            }
            case TowerAbility.Cluster:
            {
                int charges = tower.Tier >= 2 ? 5 : 3;
                float chargeDamage = Math.Max(1f, tower.Unit.Damage * ClusterSplashRatio);
                for (int charge = 0; charge < charges; charge++)
                {
                    Vector3 point = target.Position + new Vector3(
                        api.RandomFloat(-2f, 2f), 0f, api.RandomFloat(-2f, 2f));
                    foreach (UnitId victim in api.GetUnitsInRadius(point, 1.6f))
                    {
                        if (IsEnemyCreep(victim, tower.Owner))
                            api.DealTypedDamage(attacker, victim, chargeDamage, "physical");
                    }
                }
                break;
            }
            case TowerAbility.DeeperCrater:
            {
                float radius = tower.Tier >= 2 ? 4.5f : 3.5f;
                float ratio = tower.Tier >= 2 ? CraterSplashRatioTier2 : CraterSplashRatio;
                float inner = radius * 0.5f;
                float splash = Math.Max(1f, tower.Unit.Damage * ratio);
                foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
                {
                    if (!IsEnemyCreep(victim, tower.Owner))
                        continue;

                    // Tier two is the crater that stays wide and stops losing damage at the rim.
                    float scale = tower.Tier >= 2 || Vector3.Distance(target.Position, victim.Position) <= inner
                        ? 1f
                        : CraterOuterRingLoss;
                    api.DealTypedDamage(attacker, victim, Math.Max(1f, splash * scale), "physical");
                }
                api.SpawnVisualEffect("vfx/burst_iron", target.Position, radius * 0.5f);
                break;
            }
            case TowerAbility.Sunder:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    int cap = tower.Tier >= 2 ? 8 : 5;
                    creep.MarkStacks = Math.Min(cap, creep.MarkStacks + 1);
                    api.RemoveStatModifiers(target, "tm_sunder");
                    api.AddStatModifier(target, "Armor", false, -3f * creep.MarkStacks, "tm_sunder");
                    if (tower.Tier >= 2)
                    {
                        foreach (UnitId victim in api.GetUnitsInRadius(target.Position, 3f))
                        {
                            if (victim != target && IsEnemyCreep(victim, tower.Owner))
                            {
                                api.RemoveStatModifiers(victim, "tm_sunder");
                                api.AddStatModifier(victim, "Armor", false, -3f, "tm_sunder");
                            }
                        }
                    }
                }
                break;
            }
            case TowerAbility.BoneTide:
            {
                int nearby = CountEnemyCreeps(api, target.Position, 4f, tower.Owner);
                float radius = Math.Min(6f, 2f + (nearby * 0.2f));
                float damage = tower.Tier >= 2 ? 6f * nearby : 3f * nearby;
                foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
                {
                    if (IsEnemyCreep(victim, tower.Owner))
                        api.DealTypedDamage(attacker, victim, Math.Max(4f, damage), "magic");
                }
                break;
            }
            case TowerAbility.Chill:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    int cap = tower.Tier >= 2 ? 5 : 3;
                    creep.ChillStacks = Math.Min(cap, creep.ChillStacks + 1);
                    api.RemoveStatModifiers(target, "tm_chill");
                    api.AddStatModifier(target, "MovementSpeed", true, -0.08f * creep.ChillStacks, "tm_chill");
                    api.AddStatModifier(target, "AttackSpeed", true, -0.05f * creep.ChillStacks, "tm_chill");
                    if (tower.Tier >= 2 && creep.ChillStacks >= 5)
                    {
                        HoldCreep(api, target, 1f);
                        creep.ChillStacks = 0;
                        api.RemoveStatModifiers(target, "tm_chill");
                    }
                }
                break;
            }
            case TowerAbility.Snare:
            {
                int every = tower.Tier >= 2 ? 3 : 4;
                if (tower.ShotCount % every == 0)
                {
                    HoldCreep(api, target, tower.Tier >= 2 ? 1.2f : 0.8f);
                    api.SpawnVisualEffect("vfx/burst_frost", target.Position, 1f);
                }
                break;
            }
            case TowerAbility.Undertow:
            {
                CreepState? creep = CreepOf(target);
                bool controlled = creep != null && (creep.ChillStacks > 0 || creep.SlowUntil > api.GameElapsedTime);
                if (controlled)
                    api.DealTypedDamage(attacker, target, Math.Max(5f, target.MaxHealth * 0.04f), "magic");
                break;
            }
            case TowerAbility.Ignite:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    creep.BurnUntil = api.GameElapsedTime + 3f;
                    creep.BurnDps = Math.Max(3f, 2f + (tower.Level * 0.6f));
                }
                break;
            }
            case TowerAbility.Venom:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    int cap = tower.Tier >= 2 ? 8 : 5;
                    creep.PoisonStacks = Math.Min(cap, creep.PoisonStacks + 1);
                    creep.PoisonUntil = api.GameElapsedTime + PoisonSeconds;
                }
                break;
            }
            case TowerAbility.Hex:
            case TowerAbility.Prism:
            {
                // The engine rolls a tower's crits but never reports which hit critted, so the rider rolls the tower's
                // own chance. The rate is the card's rate; the two rolls are independent.
                if (tower.CritChance <= 0f || api.RandomFloat(0f, 1f) >= tower.CritChance)
                    break;

                if (tower.Def.Ability == TowerAbility.Hex)
                {
                    // The mark a crit leaves is sized by how hard that crit hit.
                    float mark = HexMarkPerMultiplier * tower.CritMultiplier;
                    api.RemoveStatModifiers(target, "tm_hex");
                    api.AddStatModifier(target, "Armor", false, mark, "tm_hex");
                    if (tower.Tier >= 2)
                    {
                        float nearbyMark = mark * HexSplashMarkShare;
                        foreach (UnitId victim in api.GetUnitsInRadius(target.Position, 3f))
                        {
                            if (victim == target || !IsEnemyCreep(victim, tower.Owner))
                                continue;

                            api.RemoveStatModifiers(victim, "tm_hex");
                            api.AddStatModifier(victim, "Armor", false, nearbyMark, "tm_hex");
                        }
                    }
                }
                else
                {
                    // The extra strike carries the part of the hit that the multiplier added to it.
                    float ratio = (tower.CritMultiplier - 1f) * PrismSplashShare;
                    StrikeNearby(api, tower, target, tower.Tier >= 2 ? 2 : 1, ratio, 8f);
                }
                break;
            }
            case TowerAbility.Sentence:
            {
                tower.AbilityTimer -= 1f;
                if (tower.AbilityTimer <= 0f)
                {
                    tower.AbilityTimer = 3f;
                    float share = tower.Tier >= 2 ? 0.07f : 0.04f;
                    api.DealTypedDamage(attacker, target, Math.Max(10f, target.MaxHealth * share), "magic");
                }
                break;
            }
            case TowerAbility.Verdict:
            {
                if (target.Health < target.MaxHealth * 0.5f)
                {
                    api.DealTypedDamage(attacker, target, Math.Max(12f, target.MaxHealth * 0.06f), "physical");
                    if (tower.Tier >= 2 && target.Health < target.MaxHealth * 0.15f)
                        target.Kill(false, false);
                }
                break;
            }
            case TowerAbility.Tempo:
            {
                if (tower.LastTarget == target)
                    tower.Stacks = Math.Min(20, tower.Stacks + 1);
                else if (tower.Tier >= 2)
                    tower.Stacks = Math.Min(20, tower.Stacks + 1);
                else
                    tower.Stacks = 0;
                tower.LastTarget = target;
                api.RemoveStatModifiers(attacker, "tm_tempo");
                api.AddStatModifier(attacker, "AttackSpeed", true, 0.03f * tower.Stacks, "tm_tempo");
                break;
            }
            case TowerAbility.Pierce:
            {
                // The engine's hit is already past its armour by the time a rider runs, so the armour this shot ignored
                // is paid back as damage: tier one ignores half of it on every shot, and tier two takes the other half
                // too on every third. Before this, tier one did nothing at all and its recipe bought an empty card.
                float ignored = target.Armor * PierceShare;
                if (tower.Tier >= 2 && tower.ShotCount % PierceFullEvery == 0)
                    ignored += target.Armor * (1f - PierceShare);

                api.DealTypedDamage(attacker, target, Math.Max(4f, ignored), "physical");
                break;
            }
        }
    }

    private void OnUnitDamaged(IGameAPI api, UnitId victim, UnitId attacker, float damage)
    {
        if (damage <= 0f)
            return;

        if (BossCopyOf(victim) != UnitId.Invalid)
        {
            DamageBoss(api, victim, attacker, damage);
            return;
        }

        TowerState? tower = TowerOf(attacker);
        if (tower != null && tower.Active && tower.Tier > 0 && attacker != _riderSource)
            OnTowerHit(api, tower, victim, damage);

        CreepState? creep = CreepOf(victim);
        if (creep != null)
            OnCreepDamaged(api, creep, attacker, damage);
    }

    private void OnUnitDied(IGameAPI api, UnitId victim, UnitId killer)
    {
        if (BossCopyOf(victim) != UnitId.Invalid)
        {
            if (_boss.Alive && (_boss.Pool <= 0f || victim.IsDead))
                DamageBoss(api, victim, killer, Math.Max(1f, victim.MaxHealth));
            return;
        }

        // A tower or a footing that died comes out of the bookkeeping here. The engine reuses a unit id once its unit is
        // gone, so an entry left behind would start pointing at somebody else's unit.
        if (TowerOf(victim) is { } fallen)
        {
            _towers.Remove(fallen);
            return;
        }

        if (BlueprintOf(victim) is { } demolished)
        {
            _blueprints.Remove(demolished);
            return;
        }

        CreepState? creep = CreepOf(victim);
        if (creep == null)
            return;

        TowerState? tower = TowerOf(killer);
        if (tower != null && tower.Def.Ability == TowerAbility.Tithe && tower.Tier > 0)
            api.AdjustPlayerGold(tower.Owner, 3f);

        // The kill belongs to the maze the creep died walking: those are the towers that had to clear it.
        if (ZoneByZone(creep.Zone) is { } defender)
            defender.Kills++;

        OnCreepDied(api, creep);
        _creeps.Remove(creep);
    }

    // ---- tower riders ----------------------------------------------------------------------

    private void OnTowerHit(IGameAPI api, TowerState tower, UnitId target, float damage)
    {
        if (target.IsDead || !IsEnemyCreep(target, tower.Owner))
            return;

        // Every tower draws its shot. The engine asks a building for its weapon list only from the unit registry, so a
        // building's own projectile request is dropped and its attacks land invisibly; the map names the weapon itself
        // and sends the flight as a presentation, which every client draws. A splash hit reports one damage event per
        // body, so a short window keeps one volley to one projectile.
        float now = api.GameElapsedTime;
        if (now - tower.LastProjectileAt >= ProjectileSpacing)
        {
            tower.LastProjectileAt = now;
            api.SpawnProjectile(tower.Def.Projectile, tower.Unit.Position, target.Position, ProjectileSpeed);
            _diagProjectiles++;
        }

        UnitId previous = _riderSource;
        _riderSource = tower.Unit;
        try
        {
            ApplyTowerRider(api, tower, target, damage);
        }
        finally
        {
            _riderSource = previous;
        }
    }

    private void ApplyTowerRider(IGameAPI api, TowerState tower, UnitId target, float damage)
    {
        switch (tower.Def.Ability)
        {
            case TowerAbility.Marked:
            {
                int cap = tower.Tier >= 2 ? 20 : 10;
                if (tower.LastTarget == target)
                    tower.Stacks = Math.Min(cap, tower.Stacks + 1);
                else if (tower.Tier < 2)
                    tower.Stacks = 1;
                else
                    tower.Stacks = Math.Min(cap, tower.Stacks + 1);
                tower.LastTarget = target;
                api.DealTypedDamage(tower.Unit, target, Math.Max(2f, damage * 0.04f * tower.Stacks), "physical");
                break;
            }
            case TowerAbility.LongShot:
                api.DealTypedDamage(tower.Unit, target, tower.Level * (tower.Tier >= 2 ? 4f : 2f), "physical");
                break;
            case TowerAbility.Drill:
                if (tower.LastTarget == target)
                    tower.Stacks = Math.Min(15, tower.Stacks + 1);
                else if (tower.Tier < 2)
                    tower.Stacks = 0;
                tower.LastTarget = target;
                api.RemoveStatModifiers(tower.Unit, "tm_drill");
                api.AddStatModifier(tower.Unit, "AttackSpeed", true, 0.02f * tower.Stacks, "tm_drill");
                break;
            case TowerAbility.Collapse:
            {
                float radius = tower.Tier >= 2 ? 4f : 3f;
                foreach (UnitId hit in api.GetUnitsInRadius(target.Position, radius))
                {
                    if (!IsEnemyCreep(hit, tower.Owner))
                        continue;
                    api.RemoveStatModifiers(hit, "tm_collapse");
                    api.AddStatModifier(hit, "Armor", false, tower.Tier >= 2 ? -10f : -6f, "tm_collapse");
                    api.AddStatModifier(hit, "MagicResistance", false, tower.Tier >= 2 ? -10f : -6f, "tm_collapse");
                }
                break;
            }
            case TowerAbility.Shatter:
                api.DealTypedDamage(tower.Unit, target, Math.Max(4f, target.MagicResistance * 0.5f), "magic");
                if (tower.Tier >= 2)
                {
                    foreach (UnitId hit in api.GetUnitsInRadius(target.Position, 3f))
                    {
                        if (!IsEnemyCreep(hit, tower.Owner))
                            continue;
                        api.RemoveStatModifiers(hit, "tm_shatter");
                        api.AddStatModifier(hit, "MagicResistance", false, -8f, "tm_shatter");
                    }
                }
                break;
            case TowerAbility.Split:
            {
                int extra = tower.Tier >= 2 ? 2 : 1;
                StrikeNearby(api, tower, target, extra, tower.Tier >= 2 ? 0.6f : 0.45f, 8f);
                break;
            }
        }
    }

    private void StrikeNearby(IGameAPI api, TowerState tower, UnitId target, int count, float ratio, float radius)
    {
        int struck = 0;
        foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
        {
            if (struck >= count)
                return;
            if (victim == target || !IsEnemyCreep(victim, tower.Owner))
                continue;
            api.DealTypedDamage(tower.Unit, victim, Math.Max(4f, tower.Unit.Damage * ratio), "physical");
            struck++;
        }
    }

    private int CountEnemyCreeps(IGameAPI api, Vector3 center, float radius, int owner)
    {
        int count = 0;
        foreach (UnitId unit in api.GetUnitsInRadius(center, radius))
        {
            if (IsEnemyCreep(unit, owner))
                count++;
        }
        return count;
    }

    private bool IsEnemyCreep(UnitId unit, int ownerPlayer)
    {
        if (unit.IsDead || unit.IsBuilding)
            return false;
        if (unit.GetCustomData("tm_kind") is not "creep" and not "boss")
            return false;
        return !IsAllied(unit.Player, ownerPlayer);
    }

    // ---- creep passives --------------------------------------------------------------------

    private void OnCreepDamaged(IGameAPI api, CreepState creep, UnitId attacker, float damage)
    {
        UnitId unit = creep.Unit;

        // A creep's own burn and poison tick themselves. That is not a hit from anybody, so it is neither dodged,
        // absorbed nor counted: damage over time is meant to be the answer to evasion, not a thing evasion answers.
        if (attacker == unit)
            return;

        creep.Hits++;
        float now = api.GameElapsedTime;

        // A sculptor soaks part of whatever happens to the creeps beside it, whichever body took the hit.
        if (creep.Def.Passive != CreepPassive.MendOthers)
            ShareDamageWithSculptors(api, creep, damage);

        switch (creep.Def.Passive)
        {
            case CreepPassive.SkinShed:
            case CreepPassive.Fade:
                // The window a tower cannot answer, honoured as a dodge rather than as invulnerability.
                if (creep.Warded)
                    api.HealUnit(unit, damage);
                break;
            case CreepPassive.SecondWind:
                if (!creep.SecondWindUsed && unit.Health < unit.MaxHealth * 0.4f)
                {
                    creep.SecondWindUsed = true;
                    api.SetUnitHealth(unit, unit.MaxHealth * 0.5f);
                    api.SpawnVisualEffect("vfx/burst_holy", unit.Position, 1.5f);
                }
                break;
            case CreepPassive.ShieldWall:
                if (CountSameCreepsNear(api, creep, AuraRadius) > 0)
                    api.HealUnit(unit, damage * 0.35f);
                break;
            case CreepPassive.ShieldDiscipline:
                if (creep.Hits <= 1)
                    api.HealUnit(unit, damage * 0.2f);
                break;
            case CreepPassive.LightFeet:
            {
                // Evasion climbs as the body empties: the worse it looks, the harder it is to land the next blow.
                float missing = 1f - (unit.Health / Math.Max(1f, unit.MaxHealth));
                float chance = Math.Min(LightFeetMaxEvasion, LightFeetBaseEvasion + LightFeetMissingEvasion * missing);
                Evade(api, creep, chance, damage);
                break;
            }
            case CreepPassive.Numbers:
            {
                int same = CountSameCreepsNear(api, creep, AuraRadius);
                api.HealUnit(unit, Math.Min(damage * 0.4f, damage * 0.05f * same));
                break;
            }
            case CreepPassive.Plating:
                api.HealUnit(unit, Math.Min(damage * 0.5f, 6f + creep.Level));
                break;
            case CreepPassive.Oath:
                // Armour comes from time alive, not from hits taken; the ramp runs in ApplyCreepPassive.
                break;
            case CreepPassive.BarkSkin:
            {
                // The block grows with every hit it takes and falls away after a lull, so pressure has to be kept on.
                if (now - creep.LastHitAt > BarkSkinLullSeconds)
                    creep.BarkStacks = 0;
                creep.LastHitAt = now;
                creep.BarkStacks = Math.Min(BarkSkinMaxStacks, creep.BarkStacks + 1);
                float block = BarkSkinBaseBlock + BarkSkinBlockPerStack * creep.BarkStacks;
                api.HealUnit(unit, Math.Min(damage * BarkSkinBlockShare, block));
                break;
            }
            case CreepPassive.Camouflage:
                // A floor of evasion that attacking never wears away; nothing lowers it.
                Evade(api, creep, CamouflageEvasion + 0.01f * creep.Level, damage);
                break;
            case CreepPassive.Spellshield:
            {
                // A real pool: it soaks what it can of the hit and then has to refill after a pause. The engine does
                // not report a hit's damage type, so the pool covers every hit rather than magic alone.
                float absorbed = Math.Min(creep.ShieldPool, damage);
                if (absorbed > 0f)
                {
                    api.HealUnit(unit, absorbed);
                    creep.ShieldPool -= absorbed;
                }
                creep.LastHitAt = now;
                break;
            }
            case CreepPassive.GateAura:
                // Its body is magic resistance; that is the defence, applied in ApplyCreepPassive, not a refund here.
                break;
            case CreepPassive.MendOthers:
                // The share it takes from its neighbours arrives here as direct health loss, and it heals it back
                // slowly in ApplyCreepPassive rather than refunding the hit.
                break;
            case CreepPassive.Bloodscent:
                api.RemoveStatModifiers(unit, "tm_bloodscent");
                api.AddStatModifier(unit, "MovementSpeed", true, Math.Min(0.4f, 0.03f * creep.Hits), "tm_bloodscent");
                break;
            case CreepPassive.Attunement:
                // Health, armour and resistance all come from time alive; the ramp runs in ApplyCreepPassive.
                break;
        }
    }

    /// <summary>
    /// One dodge roll. The engine has no untargetable, stealth or accuracy flag, so an evaded hit cannot be redirected
    /// onto another body: it is paid back out of the health it just took, which is as close to a miss as a map script
    /// can get. A blow that already finished the creep cannot be undone, so a dodge window is not a guarantee.
    /// </summary>
    private static void Evade(IGameAPI api, CreepState creep, float chance, float damage)
    {
        if (chance <= 0f || creep.Unit.IsDead)
            return;
        if (api.RandomFloat(0f, 1f) >= chance)
            return;

        api.HealUnit(creep.Unit, damage);
    }

    /// <summary>
    /// Flesh Sculptor: it takes a share of the damage dealt to the creeps standing near it, so focus fire on the pile has
    /// to get through its body first. The share is moved rather than refunded, which is what makes it a damage sink
    /// instead of a flat reduction on the neighbour.
    /// </summary>
    private void ShareDamageWithSculptors(IGameAPI api, CreepState victim, float damage)
    {
        foreach (CreepState other in _creeps)
        {
            if (other.Unit == victim.Unit || other.Unit.IsDead || other.Def.Passive != CreepPassive.MendOthers)
                continue;
            // It soaks for its own wave only; the enemy pile standing in the same road is not its business.
            if (!IsAllied(other.Owner, victim.Owner))
                continue;
            if (Vector3.DistanceSquared(other.Unit.Position, victim.Unit.Position) > MendRadius * MendRadius)
                continue;

            // It will not spend the last point of its own health on the transfer.
            float share = Math.Min(damage * MendShare, other.Unit.Health - 1f);
            if (share <= 0f)
                continue;

            api.HealUnit(victim.Unit, share);
            api.SetUnitHealth(other.Unit, other.Unit.Health - share);
        }
    }

    private void ApplyCreepPassive(IGameAPI api, CreepState creep, float now)
    {
        UnitId unit = creep.Unit;

        // The aura and ramp work runs on a half-second clock. Damage over time is paid for the whole interval since the
        // last one, so it costs the damage per second it advertises instead of that damage per frame: the old code ran
        // every tick, which made a stack of poison thirty times its own card. The interval is clamped so the first tick
        // after a spawn is not billed for the match clock that had already elapsed.
        float elapsed = now - creep.PassiveTimer;
        if (elapsed < AuraTick)
            return;
        elapsed = Math.Min(elapsed, 1f);
        creep.PassiveTimer = now;

        if (creep.BurnUntil > now && creep.BurnDps > 0f)
            api.DealDamage(unit, unit, creep.BurnDps * elapsed);

        // Poison is a stacking debuff with a life of its own: when its window closes the stacks are gone, so an Ignite
        // or a Venom leaves a lasting wound that ends rather than a permanent tax on everything it ever touched.
        if (creep.PoisonStacks > 0)
        {
            if (now >= creep.PoisonUntil)
                creep.PoisonStacks = 0;
            else
                api.DealDamage(unit, unit, creep.PoisonStacks * PoisonDpsPerStack * elapsed);
        }

        switch (creep.Def.Passive)
        {
            case CreepPassive.Stampede:
            case CreepPassive.Tailwind:
                Aura(api, creep.Owner, unit, 3f, "MovementSpeed", true, 0.12f, "tm_speed_" + unit.Value);
                break;
            case CreepPassive.WarDrum:
                AuraHeal(api, creep.Owner, unit, 3f, 3f + creep.Level);
                break;
            case CreepPassive.Sanctuary:
                AuraHeal(api, creep.Owner, unit, 3f, 4f + creep.Level);
                break;
            case CreepPassive.Banner:
                Aura(api, creep.Owner, unit, 3f, "MaxHp", true, 0.1f, "tm_banner_" + unit.Value);
                break;
            case CreepPassive.GateAura:
                // Its own body carries the resistance too, not just the aura it hands out.
                api.RemoveStatModifiers(unit, "tm_gate_self");
                api.AddStatModifier(unit, "MagicResistance", false, 10f + creep.Level, "tm_gate_self");
                Aura(api, creep.Owner, unit, 3f, "MagicResistance", false, 8f, "tm_gate_" + unit.Value);
                break;
            case CreepPassive.SkinShed:
            case CreepPassive.Fade:
            {
                // Untargetable in the design, a dodge window here: the engine has no flag for it, so the window is a
                // guarantee that the hits that land are paid back (see Evade). Invulnerability is not used, because it
                // also stopped the damage-over-time and the shrine's spells, which a dodge should not.
                int cycle = creep.Def.Passive == CreepPassive.Fade ? 4 : 7;
                float phase = now % cycle;
                creep.Warded = phase < 1.2f;
                break;
            }
            case CreepPassive.Spotter:
            {
                // The Scout shortens the reach of the towers it walks past. The modifier is dropped and re-applied every
                // tick, so walking out of the aura takes the debuff with it instead of leaving it on the tower.
                string source = "tm_spot_" + unit.Value;
                foreach (TowerState tower in _towers)
                {
                    if (tower.Unit.IsDead || IsAllied(tower.Owner, creep.Owner))
                        continue;

                    api.RemoveStatModifiers(tower.Unit, source);
                    if (Vector3.DistanceSquared(tower.Unit.Position, unit.Position) <= SpotterRadius * SpotterRadius)
                        api.AddStatModifier(tower.Unit, "Range", true, -SpotterRangeLoss, source);
                }
                break;
            }
            case CreepPassive.Oath:
            case CreepPassive.Attunement:
            {
                // Both ramp once per second spent alive, which is what makes them grow while the wave crawls and not
                // with the number of shots a tower happens to land.
                int seconds = (int)(now - creep.CreatedAt);
                if (seconds == creep.RampStep)
                    break;
                creep.RampStep = seconds;

                api.RemoveStatModifiers(unit, "tm_oath");
                api.RemoveStatModifiers(unit, "tm_attune");
                if (creep.Def.Passive == CreepPassive.Oath)
                {
                    api.AddStatModifier(unit, "Armor", false, Math.Min(OathArmorCap, OathArmorPerSecond * seconds), "tm_oath");
                    break;
                }

                api.AddStatModifier(unit, "Armor", false, Math.Min(AttuneArmorCap, AttuneArmorPerSecond * seconds), "tm_attune");
                api.AddStatModifier(unit, "MagicResistance", false, Math.Min(AttuneResistCap, AttuneResistPerSecond * seconds), "tm_attune");
                api.AddStatModifier(unit, "MaxHp", true, Math.Min(AttuneHealthCap, AttuneHealthPerSecond * seconds), "tm_attune");
                break;
            }
            case CreepPassive.Spellshield:
            {
                float poolMax = unit.MaxHealth * SpellshieldPoolShare;
                if (creep.ShieldPool < poolMax && now - creep.LastHitAt >= SpellshieldRefillPause)
                    creep.ShieldPool = Math.Min(poolMax, creep.ShieldPool + poolMax * SpellshieldRefillShare * AuraTick);
                break;
            }
            case CreepPassive.MendOthers:
                api.HealUnit(unit, MendRegenPerSecond * AuraTick);
                break;
            case CreepPassive.PackSpeed:
            {
                int same = CountSameCreepsNear(api, creep, 3f);
                api.RemoveStatModifiers(unit, "tm_pack");
                api.AddStatModifier(unit, "MovementSpeed", true, Math.Min(0.5f, 0.06f * same), "tm_pack");
                break;
            }
            case CreepPassive.SoulHarvest:
            {
                api.RemoveStatModifiers(unit, "tm_harvest");
                api.AddStatModifier(unit, "MaxHp", true, Math.Min(1.5f, 0.02f * creep.Exposed), "tm_harvest");
                break;
            }
        }
    }

    private int CountSameCreepsNear(IGameAPI api, CreepState creep, float radius)
    {
        int count = 0;
        foreach (UnitId unit in api.GetUnitsInRadius(creep.Unit.Position, radius))
        {
            if (unit == creep.Unit || unit.IsDead)
                continue;
            if (unit.GetCustomData("tm_kind") != "creep" || !IsAllied(unit.Player, creep.Owner))
                continue;
            if (unit.TemplateID == creep.Unit.TemplateID)
                count++;
        }
        return count;
    }

    /// <summary>
    /// A support creep's aura reaches its own side only. Every team's waves share one road, so an aura that filtered on
    /// "is a creep" alone healed and hastened the enemy pile standing in it as much as the carrier's own wave — which made
    /// the whole support archetype a gift to the defender.
    /// </summary>
    private void Aura(IGameAPI api, int owner, UnitId provider, float radius, string stat, bool percent, float value, string source)
    {
        foreach (UnitId unit in api.GetUnitsInRadius(provider.Position, radius))
        {
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep" || !IsAllied(unit.Player, owner))
                continue;
            api.RemoveStatModifiers(unit, source);
            api.AddStatModifier(unit, stat, percent, value, source);
        }
    }

    private void AuraHeal(IGameAPI api, int owner, UnitId provider, float radius, float amount)
    {
        foreach (UnitId unit in api.GetUnitsInRadius(provider.Position, radius))
        {
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep" || !IsAllied(unit.Player, owner))
                continue;
            api.HealUnit(unit, amount * 0.5f);
        }
    }

    private void OnCreepDied(IGameAPI api, CreepState creep)
    {
        UnitId unit = creep.Unit;
        Vector3 point = unit.Position;

        // A Shadow Fiend harvests every death around it, not only another Fiend's.
        foreach (CreepState near in _creeps)
        {
            if (near.Unit == unit || near.Unit.IsDead || near.Def.Passive != CreepPassive.SoulHarvest)
                continue;
            if (Vector3.DistanceSquared(near.Unit.Position, point) > SoulHarvestRadius * SoulHarvestRadius)
                continue;

            near.Exposed = Math.Min(SoulHarvestMaxStacks, near.Exposed + 1);
        }

        switch (creep.Def.Passive)
        {
            case CreepPassive.Spotter:
            {
                // The jamming leaves with the Scout.
                string source = "tm_spot_" + unit.Value;
                foreach (TowerState tower in _towers)
                    api.RemoveStatModifiers(tower.Unit, source);
                break;
            }
            // On-death effects help the dying creep's own side for the same reason the auras do: the pile it dies in is
            // usually somebody else's wave.
            case CreepPassive.Moonwell:
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near.IsDead || near.GetCustomData("tm_kind") != "creep" || !IsAllied(near.Player, creep.Owner))
                        continue;
                    api.SetUnitHealth(near, near.MaxHealth);
                }
                break;
            case CreepPassive.Gravemind:
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near.IsDead || near.GetCustomData("tm_kind") != "creep" || !IsAllied(near.Player, creep.Owner))
                        continue;
                    api.HealUnit(near, near.MaxHealth * 0.3f);
                }
                break;
            case CreepPassive.Nova:
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near.IsDead || near.GetCustomData("tm_kind") != "creep" || !IsAllied(near.Player, creep.Owner))
                        continue;
                    api.RemoveStatModifiers(near, "tm_nova");
                    api.AddStatModifier(near, "MovementSpeed", true, 0.4f, "tm_nova");
                }
                break;
            case CreepPassive.Regrowth:
            case CreepPassive.Fission:
                if (!creep.Splitting)
                    Split(api, creep, point, 2);
                break;
            case CreepPassive.GraveWard:
                if (!creep.Warded)
                {
                    creep.Warded = true;
                    Resurrect(api, creep, point);
                }
                break;
            case CreepPassive.SoulHarvest:
                // Nothing on its own death: the neighbours above collected this one.
                break;
        }

    }

    private void Split(IGameAPI api, CreepState parent, Vector3 point, int pieces)
    {
        float now = api.GameElapsedTime;
        for (int piece = 0; piece < pieces; piece++)
        {
            Vector3 offset = point + new Vector3(api.RandomFloat(-1.5f, 1.5f), 0f, api.RandomFloat(-1.5f, 1.5f));
            UnitId child = api.SpawnUnitForPlayer(parent.Unit.TemplateID, new Vector2(offset.X, offset.Z), CreepOwnerFor(parent.Owner), false, true);
            if (child.IsDead)
                continue;
            api.SetUnitColor(child, SeatColorOf(api, parent.Owner));
            api.SetUnitMaxHealth(child, Math.Max(20f, parent.Unit.MaxHealth * 0.5f));
            api.SetUnitHealth(child, Math.Max(20f, parent.Unit.MaxHealth * 0.5f));
            api.SetUnitCustomData(child, "tm_kind", "creep");
            api.IssueMoveOrder(child, StepPoint(parent.Zone, parent.Waypoint));
            _creeps.Add(new CreepState
            {
                Unit = child,
                Owner = parent.Owner,
                Zone = parent.Zone,
                Waypoint = parent.Waypoint,
                Def = parent.Def,
                Level = parent.Level,
                Splitting = true,
                Warded = true,
                CreatedAt = now,
                ColorUntil = now + CreepColorSeconds,
                ColorNextAt = now + CreepColorInterval,
            });
        }
    }

    private void Resurrect(IGameAPI api, CreepState parent, Vector3 point)
    {
        UnitId risen = api.SpawnUnitForPlayer(parent.Unit.TemplateID, new Vector2(point.X, point.Z), CreepOwnerFor(parent.Owner), false, true);
        if (risen.IsDead)
            return;
        float now = api.GameElapsedTime;
        api.SetUnitColor(risen, SeatColorOf(api, parent.Owner));
        api.SetUnitHealth(risen, risen.MaxHealth * 0.5f);
        api.SetUnitCustomData(risen, "tm_kind", "creep");
        api.IssueMoveOrder(risen, StepPoint(parent.Zone, parent.Waypoint));
        _creeps.Add(new CreepState
        {
            Unit = risen,
            Owner = parent.Owner,
            Zone = parent.Zone,
            Waypoint = parent.Waypoint,
            Def = parent.Def,
            Level = parent.Level,
            Warded = true,
            Splitting = true,
            CreatedAt = now,
            ColorUntil = now + CreepColorSeconds,
            ColorNextAt = now + CreepColorInterval,
        });
    }

    // ---- tower auras -----------------------------------------------------------------------

    private void UpdateTowers(IGameAPI api, float delta)
    {
        _auraTimer -= delta;
        bool auraTick = _auraTimer <= 0f;
        if (auraTick)
            _auraTimer = AuraTick;

        foreach (TowerState tower in _towers)
        {
            if (tower.Unit.IsDead)
                continue;
            tower.Level = tower.Unit.Level;
            if (tower.Active && tower.Tier > 0 && tower.Def.IsSupportAura && auraTick)
                ApplyTowerAura(api, tower);
        }
    }

    private void ApplyTowerAura(IGameAPI api, TowerState tower)
    {
        float radius = AuraRadius;
        string source = "tm_aura_" + tower.Unit.Value;

        foreach (UnitId unit in api.GetUnitsInRadius(tower.Unit.Position, radius))
        {
            if (unit.IsDead || unit == tower.Unit)
                continue;

            if (unit.GetCustomData("tm_kind") == "creep")
            {
                if (tower.Def.Ability == TowerAbility.CinderMark && IsEnemyCreep(unit, tower.Owner))
                {
                    api.RemoveStatModifiers(unit, source);
                    api.AddStatModifier(unit, "Armor", false, tower.Tier >= 2 ? -12f : -8f, source);
                }
                continue;
            }

            if (unit.GetCustomData("tm_kind") != "tower" || !IsAllied(unit.Player, tower.Owner))
                continue;

            switch (tower.Def.Ability)
            {
                case TowerAbility.Standard:
                    api.RemoveStatModifiers(unit, source);
                    api.AddStatModifier(unit, "Attack", true, tower.Tier >= 2 ? 0.2f : 0.1f, source);
                    break;
                case TowerAbility.Cadence:
                    api.RemoveStatModifiers(unit, source);
                    api.AddStatModifier(unit, "AttackSpeed", true, tower.Tier >= 2 ? 0.2f : 0.1f, source);
                    break;
                case TowerAbility.Ward:
                    api.RemoveStatModifiers(unit, source);
                    api.AddStatModifier(unit, "FlatMagicPenetration", false, tower.Tier >= 2 ? 10f : 6f, source);
                    if (tower.Tier >= 2)
                        api.AddStatModifier(unit, "FlatArmorPenetration", false, 5f, source);
                    break;
                case TowerAbility.Frenzy:
                    api.RemoveStatModifiers(unit, source);
                    api.AddStatModifier(unit, "AttackSpeed", true, tower.Tier >= 2 ? 0.35f : 0.25f, source);
                    api.AddStatModifier(unit, "Range", true, tower.Tier >= 2 ? -0.05f : -0.15f, source);
                    break;
            }
        }
    }
}
