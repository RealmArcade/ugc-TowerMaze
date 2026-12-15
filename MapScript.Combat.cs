using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const float AuraTick = 0.5f;

    private const int CrewTargetsPerSwing = 3;
    private const float CrewFalloff = 0.55f;

    private const float PoisonDpsPerStack = 0.8f;
    private const float PoisonSeconds = 4f;

    private const float ProjectileSpacing = 0.12f;
    private const float ProjectileSpeed = 28f;

    private const float ClusterSplashRatio = 0.35f;
    private const float CraterSplashRatio = 0.625f;

    private const float CraterOuterRingLoss = 0.75f;

    private const float HexMarkPerMultiplier = -3f;
    private const float HexSplashMarkShare = 1f / 3f;
    private const float PrismSplashShare = 0.5f;

    private const float PierceShare = 7f / 12f;

    private const float SpotterRadius = 4f;
    private const float SpotterRangeLoss = 0.15f;

    private const float LightFeetBaseEvasion = 0.10f;
    private const float LightFeetMissingEvasion = 0.5f;
    private const float LightFeetMaxEvasion = 0.65f;

    private const float CamouflageEvasion = 0.3f;

    private const float BarkSkinLullSeconds = 4f;
    private const float BarkSkinBaseBlock = 4f;
    private const float BarkSkinBlockPerStack = 1.5f;
    private const float BarkSkinBlockShare = 0.6f;
    private const int BarkSkinMaxStacks = 12;

    private const float OathArmorPerSecond = 1.5f;
    private const float OathArmorCap = 60f;

    private const float AttuneArmorPerSecond = 1f;
    private const float AttuneArmorCap = 40f;
    private const float AttuneResistPerSecond = 1f;
    private const float AttuneResistCap = 40f;
    private const float AttuneHealthPerSecond = 0.02f;
    private const float AttuneHealthCap = 0.6f;

    private const float SpellshieldPoolShare = 0.3f;
    private const float SpellshieldRefillPause = 4f;
    private const float SpellshieldRefillShare = 0.1f;

    private const float MendRadius = 4f;
    private const float MendShare = 0.35f;
    private const float MendRegenPerSecond = 6f;

    private const float SoulHarvestRadius = 3f;
    private const int SoulHarvestMaxStacks = 75;
    private float _auraTimer;

    private UnitId _riderSource = UnitId.Invalid;

    private void RegisterStatKeys()
    {
        IGameAPI api = _api!;
        api.RegisterBuffModifier("tm_slow", "MovementSpeed", true, -0.35f);
        api.RegisterBuffModifier("tm_heavy", "MovementSpeed", true, -0.55f);
        api.RegisterBuffModifier("tm_shred", "Armor", false, -10f);
        api.RegisterBuffModifier("tm_dread", "MagicResistance", false, -10f);
        api.RegisterBuffModifier("tm_mark", "Armor", false, -6f);
        api.RegisterBuffModifier("tm_fervor", "AttackSpeed", true, 0.8f);
        api.RegisterBuffModifier("tm_spur", "MovementSpeed", true, 0.6f);
    }

    private void UpdateSoldiers(IGameAPI api, float delta)
    {
        float now = api.GameElapsedTime;
        _auraTimer -= delta;
        bool auraTick = _auraTimer <= 0f;
        if (auraTick)
            _auraTimer = AuraTick;

        foreach (ZoneState zone in _zones)
        {
            if (zone.Builder.IsValid && !zone.Builder.IsDead)
                UpdateCarrierStatItems(api, zone.Builder);
        }

        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Unit.IsDead)
                continue;

            if (!soldier.Active)
                continue;

            ReturnLockedTowerItems(api, soldier);
            UpdateSoldierSigil(api, soldier);
            UpdateCarrierStatItems(api, soldier.Unit);

            if (auraTick)
                ApplySoldierAura(api, soldier);

            soldier.SwingTimer -= delta;
            if (soldier.SwingTimer > 0f)
                continue;

            soldier.SwingTimer = SwingSeconds(soldier.Unit);
            Swing(api, soldier, soldier.Unit, soldier.Owner);
        }

        _ = now;
    }

    private static float SwingSeconds(UnitId unit)
    {
        float cooldown = unit.IsDead ? 0f : unit.AttackSpeed;
        return Math.Max(SoldierSwingSeconds, cooldown);
    }

    private static unsafe float CritChanceOf(UnitId unit)
    {
        int id = unit.Value;
        if (id <= 0 || id >= EcsSharedMemory.MAX_ENTITIES || EcsSharedMemory.Alive[id] == 0) return 0f;
        if (!EcsSharedMemory.HasComponent(id, ComponentIds.Attack)) return 0f;

        return Math.Clamp(EcsSharedMemory.Attack[id].CritChance, 0f, 1f);
    }

    private static unsafe float CritMultiplierOf(UnitId unit)
    {
        int id = unit.Value;
        if (id <= 0 || id >= EcsSharedMemory.MAX_ENTITIES || EcsSharedMemory.Alive[id] == 0) return 1f;
        if (!EcsSharedMemory.HasComponent(id, ComponentIds.Attack)) return 1f;

        return Math.Max(1f, EcsSharedMemory.Attack[id].CritMultiplier);
    }

    private void Swing(IGameAPI api, SoldierState soldier, UnitId body, int owner)
    {
        UnitId target = PickStrikeTarget(api, body, owner);
        if (target == UnitId.Invalid)
            return;

        soldier.ShotCount++;

        float now = api.GameElapsedTime;
        if (now - soldier.LastProjectileAt >= ProjectileSpacing)
        {
            soldier.LastProjectileAt = now;
            api.SpawnProjectileFromUnitToUnit(soldier.Def.Projectile, body, target, ProjectileSpeed);
            _diagProjectiles++;
        }

        float baseDamage = Math.Max(1f, body.Damage);
        float damage = baseDamage;
        float critChance = CritChanceOf(body);
        if (critChance > 0f && api.RandomFloat(0f, 1f) < critChance)
            damage *= CritMultiplierOf(body);

        UnitId previous = _riderSource;
        _riderSource = body;
        try
        {
            api.DealTypedDamage(body, target, damage, "physical");

            if (SoldierOf(body) != null)
                StrikeCrew(api, soldier, body, target, baseDamage);

            if (target.IsValid && !target.IsDead)
            {
                foreach (TowerAbility ability in soldier.Def.Abilities)
                {
                    if (IsAbilityUnlocked(soldier.Owner, ability))
                        ApplySoldierRider(api, soldier, ability, body, target, damage);
                }
            }
        }
        finally
        {
            _riderSource = previous;
        }
    }

    private UnitId PickStrikeTarget(IGameAPI api, UnitId body, int owner)
    {
        Vector3 origin = body.Position;
        float reach = StrikeReachOf(body);
        UnitId best = UnitId.Invalid;
        float bestDistance = float.MaxValue;

        foreach (UnitId candidate in api.GetUnitsInRadius(origin, reach))
        {
            if (candidate == body || !IsHitTarget(candidate, owner))
                continue;

            float distance = Vector3.DistanceSquared(origin, candidate.Position);
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = candidate;
        }

        return best;
    }

    private void StrikeCrew(IGameAPI api, SoldierState soldier, UnitId body, UnitId primary, float baseDamage)
    {
        int struck = 1;
        foreach (UnitId candidate in api.GetUnitsInRadius(primary.Position, StrikeReachOf(body)))
        {
            if (struck >= CrewTargetsPerSwing)
                return;
            if (candidate == primary || candidate == body || !IsHitTarget(candidate, soldier.Owner))
                continue;

            api.DealTypedDamage(body, candidate, Math.Max(1f, baseDamage * CrewFalloff), "physical");
            struck++;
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

        CreepState? creep = CreepOf(victim);
        if (creep != null)
            OnCreepDamaged(api, creep, attacker, damage);
    }

    private void OnUnitDied(IGameAPI api, UnitId victim, UnitId killer)
    {
        _appliedStatItems.Remove(victim);

        if (BossCopyOf(victim) != UnitId.Invalid)
        {
            KillBoss(api, killer);
            return;
        }

        if (SoldierOf(victim) is { } fallen)
        {
            _soldiers.Remove(fallen);
            RefreshOwnerAbilityStates(api, fallen.Owner);
            return;
        }

        if (BlueprintOf(victim) is { } demolished)
        {
            _blueprints.Remove(demolished);
            return;
        }

        if (victim.GetCustomData("tm_kind") != "creep")
        {
            _spawnedAs.Remove(victim);
            return;
        }

        CreepState? creep = CreepOf(victim);
        if (creep == null)
        {
            _spawnedAs.Remove(victim);
            return;
        }

        if (ZoneByZone(creep.Zone) is { } defender)
            defender.Kills++;

        OnCreepDied(api, creep);
        _creeps.Remove(creep);
        _spawnedAs.Remove(victim);
    }

    private static SoldierAbilityState AbilityStateOf(SoldierState soldier, TowerAbility ability)
    {
        if (!soldier.AbilityStates.TryGetValue(ability, out SoldierAbilityState? state))
        {
            state = new SoldierAbilityState();
            soldier.AbilityStates[ability] = state;
        }

        return state;
    }

    private void ApplySoldierRider(IGameAPI api, SoldierState soldier, TowerAbility ability, UnitId body, UnitId target, float damage)
    {
        switch (ability)
        {
            case TowerAbility.Marked:
            {
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                if (state.LastTarget == target)
                    state.Stacks = Math.Min(15, state.Stacks + 1);
                else
                    state.Stacks = Math.Max(1, state.Stacks / 2);
                state.LastTarget = target;
                api.DealTypedDamage(body, target, Math.Max(2f, damage * 0.04f * state.Stacks), "physical");
                break;
            }
            case TowerAbility.LongShot:
                api.DealTypedDamage(body, target, UnitLevel(soldier.Unit) * 3f, "physical");
                break;
            case TowerAbility.Drill:
            {
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                if (state.LastTarget == target)
                    state.Stacks = Math.Min(15, state.Stacks + 1);
                else
                    state.Stacks /= 2;
                state.LastTarget = target;
                api.RemoveStatModifiers(body, "tm_drill");
                api.AddStatModifier(body, "AttackSpeed", true, 0.02f * state.Stacks, "tm_drill");
                break;
            }
            case TowerAbility.Collapse:
            {
                foreach (UnitId hit in api.GetUnitsInRadius(target.Position, 3.5f))
                {
                    if (!IsHitTarget(hit, soldier.Owner))
                        continue;
                    api.RemoveStatModifiers(hit, "tm_collapse");
                    api.AddStatModifier(hit, "Armor", false, -8f, "tm_collapse");
                    api.AddStatModifier(hit, "MagicResistance", false, -8f, "tm_collapse");
                }
                break;
            }
            case TowerAbility.Shatter:
            {
                api.DealTypedDamage(body, target, Math.Max(4f, target.MagicResistance * 0.5f), "magic");
                foreach (UnitId hit in api.GetUnitsInRadius(target.Position, 3f))
                {
                    if (!IsHitTarget(hit, soldier.Owner))
                        continue;
                    api.RemoveStatModifiers(hit, "tm_shatter");
                    api.AddStatModifier(hit, "MagicResistance", false, -4f, "tm_shatter");
                }
                break;
            }
            case TowerAbility.Split:
            {
                int extra = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, extra, 0.525f, 8f);
                break;
            }
            case TowerAbility.Volley:
            {
                int extra = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, extra, 0.6f, 6f);
                break;
            }
            case TowerAbility.Ricochet:
            {
                int bounces = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, bounces, 0.40f, 7f);
                break;
            }
            case TowerAbility.Arc:
            {
                int links = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, links, 0.525f, 6f);
                api.SpawnVisualEffect("vfx/burst_void", target.Position, 0.8f);
                break;
            }
            case TowerAbility.Cluster:
            {
                const int charges = 4;
                float chargeDamage = Math.Max(1f, body.Damage * ClusterSplashRatio);
                for (int charge = 0; charge < charges; charge++)
                {
                    Vector3 point = target.Position + new Vector3(
                        api.RandomFloat(-2f, 2f), 0f, api.RandomFloat(-2f, 2f));
                    foreach (UnitId victim in api.GetUnitsInRadius(point, 1.6f))
                    {
                        if (IsHitTarget(victim, soldier.Owner))
                            api.DealTypedDamage(body, victim, chargeDamage, "physical");
                    }
                }
                break;
            }
            case TowerAbility.DeeperCrater:
            {
                const float radius = 4f;
                float inner = radius * 0.5f;
                float splash = Math.Max(1f, body.Damage * CraterSplashRatio);
                foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
                {
                    if (!IsHitTarget(victim, soldier.Owner))
                        continue;

                    float scale = Vector3.Distance(target.Position, victim.Position) <= inner
                        ? 1f
                        : CraterOuterRingLoss;
                    api.DealTypedDamage(body, victim, Math.Max(1f, splash * scale), "physical");
                }
                api.SpawnVisualEffect("vfx/burst_iron", target.Position, radius * 0.5f);
                break;
            }
            case TowerAbility.Sunder:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    creep.MarkStacks = Math.Min(6, creep.MarkStacks + 1);
                    api.RemoveStatModifiers(target, "tm_sunder");
                    api.AddStatModifier(target, "Armor", false, -3f * creep.MarkStacks, "tm_sunder");
                    foreach (UnitId victim in api.GetUnitsInRadius(target.Position, 3f))
                    {
                        if (victim == target || !IsHitTarget(victim, soldier.Owner))
                            continue;
                        api.RemoveStatModifiers(victim, "tm_sunder");
                        api.AddStatModifier(victim, "Armor", false, -1.5f, "tm_sunder");
                    }
                }
                break;
            }
            case TowerAbility.BoneTide:
            {
                int nearby = CountEnemyCreeps(api, target.Position, 4f, soldier.Owner);
                float radius = Math.Min(6f, 2f + (nearby * 0.2f));
                float damage2 = 4.5f * nearby;
                foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
                {
                    if (IsHitTarget(victim, soldier.Owner))
                        api.DealTypedDamage(body, victim, Math.Max(4f, damage2), "magic");
                }
                break;
            }
            case TowerAbility.Chill:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    const int cap = 4;
                    creep.ChillStacks = Math.Min(cap, creep.ChillStacks + 1);
                    api.RemoveStatModifiers(target, "tm_chill");
                    api.AddStatModifier(target, "MovementSpeed", true, -0.08f * creep.ChillStacks, "tm_chill");
                    api.AddStatModifier(target, "AttackSpeed", true, -0.05f * creep.ChillStacks, "tm_chill");
                    if (creep.ChillStacks >= cap)
                    {
                        HoldCreep(api, target, 0.5f);
                        creep.ChillStacks = 0;
                        api.RemoveStatModifiers(target, "tm_chill");
                    }
                }
                break;
            }
            case TowerAbility.Snare:
            {
                if (soldier.ShotCount % 7 is 0 or 4)
                {
                    HoldCreep(api, target, 1f);
                    api.SpawnVisualEffect("vfx/burst_frost", target.Position, 1f);
                }
                break;
            }
            case TowerAbility.Undertow:
            {
                CreepState? creep = CreepOf(target);
                bool controlled = creep != null && (creep.ChillStacks > 0
                    || creep.SlowUntil > api.GameElapsedTime
                    || creep.HeldUntil > api.GameElapsedTime);
                if (controlled)
                    api.DealTypedDamage(body, target, Math.Max(5f, target.MaxHealth * 0.04f), "magic");
                break;
            }
            case TowerAbility.Ignite:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    creep.BurnUntil = api.GameElapsedTime + 3f;
                    creep.BurnDps = Math.Max(3f, 2f + (UnitLevel(soldier.Unit) * 0.6f));
                }
                break;
            }
            case TowerAbility.Venom:
            {
                CreepState? creep = CreepOf(target);
                if (creep != null)
                {
                    creep.PoisonStacks = Math.Min(6, creep.PoisonStacks + 1);
                    creep.PoisonUntil = api.GameElapsedTime + PoisonSeconds;
                }
                break;
            }
            case TowerAbility.Hex:
            case TowerAbility.Prism:
            {
                float critChance = CritChanceOf(body);
                if (critChance <= 0f || api.RandomFloat(0f, 1f) >= critChance)
                    break;

                float critMultiplier = CritMultiplierOf(body);
                if (ability == TowerAbility.Hex)
                {
                    float mark = HexMarkPerMultiplier * critMultiplier;
                    api.RemoveStatModifiers(target, "tm_hex");
                    api.AddStatModifier(target, "Armor", false, mark, "tm_hex");
                    float nearbyMark = mark * HexSplashMarkShare;
                    foreach (UnitId victim in api.GetUnitsInRadius(target.Position, 3f))
                    {
                        if (victim == target || !IsHitTarget(victim, soldier.Owner))
                            continue;

                        api.RemoveStatModifiers(victim, "tm_hex");
                        api.AddStatModifier(victim, "Armor", false, nearbyMark, "tm_hex");
                    }
                }
                else
                {
                    float ratio = (critMultiplier - 1f) * PrismSplashShare;
                    int extra = soldier.ShotCount % 2 == 0 ? 2 : 1;
                    StrikeNearby(api, soldier, body, target, extra, ratio, 8f);
                }
                break;
            }
            case TowerAbility.Sentence:
            {
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                state.Timer -= 1f;
                if (state.Timer <= 0f)
                {
                    state.Timer = 3f;
                    api.DealTypedDamage(body, target, Math.Max(10f, target.MaxHealth * 0.055f), "magic");
                }
                break;
            }
            case TowerAbility.Verdict:
            {
                if (target.Health < target.MaxHealth * 0.5f)
                {
                    api.DealTypedDamage(body, target, Math.Max(12f, target.MaxHealth * 0.06f), "physical");
                    if (target.Health < target.MaxHealth * 0.075f)
                        target.Kill(false, false);
                }
                break;
            }
            case TowerAbility.Tempo:
            {
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                if (state.LastTarget == target)
                    state.Stacks = Math.Min(20, state.Stacks + 1);
                else
                    state.Stacks /= 2;
                state.LastTarget = target;
                api.RemoveStatModifiers(body, "tm_tempo");
                api.AddStatModifier(body, "AttackSpeed", true, 0.03f * state.Stacks, "tm_tempo");
                break;
            }
            case TowerAbility.Pierce:
            {
                float ignored = target.Armor * PierceShare;
                api.DealTypedDamage(body, target, Math.Max(4f, ignored), "physical");
                break;
            }
            case TowerAbility.Ledger:
                break;
        }
    }

    private void StrikeNearby(IGameAPI api, SoldierState soldier, UnitId body, UnitId target, int count, float ratio, float radius)
    {
        int struck = 0;
        foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
        {
            if (struck >= count)
                return;
            if (victim == target || !IsHitTarget(victim, soldier.Owner))
                continue;
            api.DealTypedDamage(body, victim, Math.Max(4f, body.Damage * ratio), "physical");
            struck++;
        }
    }

    private int CountEnemyCreeps(IGameAPI api, Vector3 center, float radius, int owner)
    {
        int count = 0;
        foreach (UnitId unit in api.GetUnitsInRadius(center, radius))
        {
            if (IsHitTarget(unit, owner))
                count++;
        }
        return count;
    }

    private bool IsHitTarget(UnitId unit, int ownerPlayer)
    {
        if (unit.IsDead || unit.IsBuilding)
            return false;
        if (unit.GetCustomData("tm_kind") is not "creep" and not "boss")
            return false;
        return !IsAllied(unit.Player, ownerPlayer);
    }

    private static float StrikeReachOf(UnitId body)
    {
        if (body.GetCustomData("tm_kind") == "tower")
        {
            float range = body.Range;
            if (range > 0f)
                return range;
        }

        return CloneReach;
    }

    private void OnCreepDamaged(IGameAPI api, CreepState creep, UnitId attacker, float damage)
    {
        UnitId unit = creep.Unit;

        if (attacker == unit)
            return;

        creep.Hits++;
        float now = api.GameElapsedTime;

        if (!HasPassive(creep, CreepPassive.MendOthers))
            ShareDamageWithSculptors(api, creep, damage);

        foreach (CreepPassive passive in PassivesOf(creep))
        {
            if (!IsPassiveUnlocked(creep.Owner, passive))
                continue;

            switch (passive)
            {
                case CreepPassive.SkinShed:
                case CreepPassive.Fade:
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
                    float missing = 1f - (unit.Health / Math.Max(1f, unit.MaxHealth));
                    float chance = Math.Min(LightFeetMaxEvasion,
                        LightFeetBaseEvasion + LightFeetMissingEvasion * missing);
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
                    break;
                case CreepPassive.BarkSkin:
                {
                    if (now - creep.LastHitAt > BarkSkinLullSeconds)
                        creep.BarkStacks = 0;
                    creep.LastHitAt = now;
                    creep.BarkStacks = Math.Min(BarkSkinMaxStacks, creep.BarkStacks + 1);
                    float block = BarkSkinBaseBlock + BarkSkinBlockPerStack * creep.BarkStacks;
                    api.HealUnit(unit, Math.Min(damage * BarkSkinBlockShare, block));
                    break;
                }
                case CreepPassive.Camouflage:
                    Evade(api, creep, Math.Min(0.75f, CamouflageEvasion + 0.01f * creep.Level), damage);
                    break;
                case CreepPassive.Spellshield:
                {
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
                    break;
                case CreepPassive.MendOthers:
                    break;
                case CreepPassive.Bloodscent:
                    api.RemoveStatModifiers(unit, "tm_bloodscent");
                    api.AddStatModifier(unit, "MovementSpeed", true,
                        Math.Min(0.4f, 0.03f * creep.Hits), "tm_bloodscent");
                    break;
                case CreepPassive.Attunement:
                    break;
            }
        }
    }

    private static void Evade(IGameAPI api, CreepState creep, float chance, float damage)
    {
        if (chance <= 0f || creep.Unit.IsDead)
            return;
        if (api.RandomFloat(0f, 1f) >= chance)
            return;

        api.HealUnit(creep.Unit, damage);
    }

    private void ShareDamageWithSculptors(IGameAPI api, CreepState victim, float damage)
    {
        foreach (CreepState other in _creeps)
        {
            if (other.Unit == victim.Unit || other.Unit.IsDead || !HasPassive(other, CreepPassive.MendOthers))
                continue;
            if (!IsAllied(other.Owner, victim.Owner))
                continue;
            if (Vector3.DistanceSquared(other.Unit.Position, victim.Unit.Position) > MendRadius * MendRadius)
                continue;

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

        float elapsed = now - creep.PassiveTimer;
        if (elapsed < AuraTick)
            return;
        elapsed = Math.Min(elapsed, 1f);
        creep.PassiveTimer = now;

        if (creep.BurnUntil > now && creep.BurnDps > 0f)
            api.DealDamage(unit, unit, creep.BurnDps * elapsed);

        if (creep.PoisonStacks > 0)
        {
            if (now >= creep.PoisonUntil)
                creep.PoisonStacks = 0;
            else
                api.DealDamage(unit, unit, creep.PoisonStacks * PoisonDpsPerStack * elapsed);
        }

        foreach (CreepPassive passive in PassivesOf(creep))
        {
            if (!IsPassiveUnlocked(creep.Owner, passive))
            {
                ClearLockedCreepPassive(api, creep, passive);
                continue;
            }

            switch (passive)
            {
                case CreepPassive.Stampede:
                case CreepPassive.Tailwind:
                    Aura(api, creep.Owner, unit, 3f, "MovementSpeed", true, 0.12f,
                        "tm_speed_" + passive + "_" + unit.Value);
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
                    api.RemoveStatModifiers(unit, "tm_gate_self");
                    api.AddStatModifier(unit, "MagicResistance", false, 10f + creep.Level, "tm_gate_self");
                    Aura(api, creep.Owner, unit, 3f, "MagicResistance", false, 8f, "tm_gate_" + unit.Value);
                    break;
                case CreepPassive.SkinShed:
                case CreepPassive.Fade:
                {
                    int cycle = passive == CreepPassive.Fade ? 4 : 7;
                    float phase = now % cycle;
                    creep.Warded = phase < 1.2f;
                    break;
                }
                case CreepPassive.Spotter:
                {
                    string source = "tm_spot_" + unit.Value;
                    foreach (SoldierState soldier in _soldiers)
                    {
                        if (soldier.Unit.IsDead || !soldier.Active || IsAllied(soldier.Owner, creep.Owner))
                            continue;

                        api.RemoveStatModifiers(soldier.Unit, source);
                        if (Vector3.DistanceSquared(soldier.Unit.Position, unit.Position) <= SpotterRadius * SpotterRadius)
                            api.AddStatModifier(soldier.Unit, "Range", true, -SpotterRangeLoss, source);
                    }
                    break;
                }
                case CreepPassive.Oath:
                case CreepPassive.Attunement:
                {
                    int seconds = (int)(now - creep.CreatedAt);
                    if (seconds == creep.RampStep)
                        break;
                    creep.RampStep = seconds;

                    api.RemoveStatModifiers(unit, "tm_oath");
                    api.RemoveStatModifiers(unit, "tm_attune");
                    if (passive == CreepPassive.Oath)
                    {
                        api.AddStatModifier(unit, "Armor", false,
                            Math.Min(OathArmorCap, OathArmorPerSecond * seconds), "tm_oath");
                        break;
                    }

                    api.AddStatModifier(unit, "Armor", false,
                        Math.Min(AttuneArmorCap, AttuneArmorPerSecond * seconds), "tm_attune");
                    api.AddStatModifier(unit, "MagicResistance", false,
                        Math.Min(AttuneResistCap, AttuneResistPerSecond * seconds), "tm_attune");
                    api.AddStatModifier(unit, "MaxHp", true,
                        Math.Min(AttuneHealthCap, AttuneHealthPerSecond * seconds), "tm_attune");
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
                    api.AddStatModifier(unit, "MovementSpeed", true,
                        Math.Min(0.5f, 0.06f * same), "tm_pack");
                    break;
                }
                case CreepPassive.SoulHarvest:
                {
                    api.RemoveStatModifiers(unit, "tm_harvest");
                    api.AddStatModifier(unit, "MaxHp", true,
                        Math.Min(1.5f, 0.02f * creep.Exposed), "tm_harvest");
                    break;
                }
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

    private void ClearLockedCreepPassive(IGameAPI api, CreepState creep, CreepPassive passive)
    {
        UnitId unit = creep.Unit;
        switch (passive)
        {
            case CreepPassive.Stampede:
            case CreepPassive.Tailwind:
                ClearCreepAura(api, creep.Owner, unit, 3f, "tm_speed_" + passive + "_" + unit.Value);
                break;
            case CreepPassive.Banner:
                ClearCreepAura(api, creep.Owner, unit, 3f, "tm_banner_" + unit.Value);
                break;
            case CreepPassive.GateAura:
                api.RemoveStatModifiers(unit, "tm_gate_self");
                ClearCreepAura(api, creep.Owner, unit, 3f, "tm_gate_" + unit.Value);
                break;
            case CreepPassive.SkinShed:
            case CreepPassive.Fade:
                creep.Warded = false;
                break;
            case CreepPassive.Spotter:
            {
                string source = "tm_spot_" + unit.Value;
                foreach (SoldierState soldier in _soldiers)
                    api.RemoveStatModifiers(soldier.Unit, source);
                break;
            }
            case CreepPassive.Oath:
                api.RemoveStatModifiers(unit, "tm_oath");
                break;
            case CreepPassive.Attunement:
                api.RemoveStatModifiers(unit, "tm_attune");
                break;
            case CreepPassive.PackSpeed:
                api.RemoveStatModifiers(unit, "tm_pack");
                break;
            case CreepPassive.SoulHarvest:
                api.RemoveStatModifiers(unit, "tm_harvest");
                break;
            case CreepPassive.Bloodscent:
                api.RemoveStatModifiers(unit, "tm_bloodscent");
                break;
        }
    }

    private void ClearCreepAura(IGameAPI api, int owner, UnitId provider, float radius, string source)
    {
        foreach (UnitId unit in api.GetUnitsInRadius(provider.Position, radius))
        {
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep" || !IsAllied(unit.Player, owner))
                continue;
            api.RemoveStatModifiers(unit, source);
        }
    }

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
        float now = api.GameElapsedTime;

        RollCreepDrop(api, point, creep.Zone);

        // Ignite spreads a weaker burn to nearby creeps when a burning creep dies.
        if (creep.BurnUntil > now && creep.BurnDps > 0f)
        {
            float spreadDps = Math.Max(1.5f, creep.BurnDps * 0.5f);
            foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
            {
                if (near == unit || near.IsDead || near.GetCustomData("tm_kind") != "creep")
                    continue;
                CreepState? burned = CreepOf(near);
                if (burned == null)
                    continue;
                burned.BurnUntil = now + 3f;
                burned.BurnDps = Math.Max(burned.BurnDps, spreadDps);
            }
        }

        foreach (CreepState near in _creeps)
        {
            if (near.Unit == unit || near.Unit.IsDead || !HasPassive(near, CreepPassive.SoulHarvest))
                continue;
            if (Vector3.DistanceSquared(near.Unit.Position, point) > SoulHarvestRadius * SoulHarvestRadius)
                continue;

            near.Exposed = Math.Min(SoulHarvestMaxStacks, near.Exposed + 1);
        }

        foreach (CreepPassive passive in PassivesOf(creep))
        {
            if (!IsPassiveUnlocked(creep.Owner, passive))
                continue;

            switch (passive)
            {
                case CreepPassive.Spotter:
                {
                    string source = "tm_spot_" + unit.Value;
                    foreach (SoldierState soldier in _soldiers)
                        api.RemoveStatModifiers(soldier.Unit, source);
                    break;
                }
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
                    break;
            }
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
            api.SetUnitLevel(child, Math.Max(1, parent.Level));
            api.SetUnitMaxHealth(child, Math.Max(20f, parent.Unit.MaxHealth * 0.5f));
            api.SetUnitHealth(child, Math.Max(20f, parent.Unit.MaxHealth * 0.5f));
            api.SetUnitCustomData(child, "tm_kind", "creep");
            MakeHarmless(api, child);
            api.IssueMoveOrder(child, StepPoint(parent.Zone, parent.Waypoint));
            _spawnedAs[child] = child.TemplateID;
            _creeps.Add(new CreepState
            {
                Unit = child,
                Owner = parent.Owner,
                Zone = parent.Zone,
                Waypoint = parent.Waypoint,
                SoldierIndex = parent.SoldierIndex,
                Army = parent.Army,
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
        api.SetUnitLevel(risen, Math.Max(1, parent.Level));
        api.SetUnitHealth(risen, risen.MaxHealth * 0.5f);
        api.SetUnitCustomData(risen, "tm_kind", "creep");
        _spawnedAs[risen] = risen.TemplateID;
        MakeHarmless(api, risen);
        api.IssueMoveOrder(risen, StepPoint(parent.Zone, parent.Waypoint));
        _creeps.Add(new CreepState
        {
            Unit = risen,
            Owner = parent.Owner,
            Zone = parent.Zone,
            Waypoint = parent.Waypoint,
            SoldierIndex = parent.SoldierIndex,
            Army = parent.Army,
            Level = parent.Level,
            Warded = true,
            Splitting = true,
            CreatedAt = now,
            ColorUntil = now + CreepColorSeconds,
            ColorNextAt = now + CreepColorInterval,
        });
    }

    private void ApplySoldierAura(IGameAPI api, SoldierState soldier)
    {
        const float radius = AuraRadius;

        foreach (TowerAbility ability in soldier.Def.Abilities)
        {
            string source = "tm_aura_" + ability + "_" + soldier.Unit.Value;
            bool unlocked = IsAbilityUnlocked(soldier.Owner, ability);

            if (!unlocked)
            {
                if (ability == TowerAbility.Drill)
                    api.RemoveStatModifiers(soldier.Unit, "tm_drill");
                else if (ability == TowerAbility.Tempo)
                    api.RemoveStatModifiers(soldier.Unit, "tm_tempo");
            }

            if (ability == TowerAbility.CinderMark)
            {
                foreach (UnitId unit in api.GetUnitsInRadius(soldier.Unit.Position, radius))
                {
                    if (!IsHitTarget(unit, soldier.Owner))
                        continue;
                    api.RemoveStatModifiers(unit, source);
                    if (unlocked)
                        api.AddStatModifier(unit, "Armor", false, -10f, source);
                }
                continue;
            }

            if (ability is not (TowerAbility.Standard or TowerAbility.Cadence or TowerAbility.Ward or TowerAbility.Frenzy))
                continue;

            foreach (UnitId unit in api.GetUnitsInRadius(soldier.Unit.Position, radius))
            {
                if (unit.IsDead || unit == soldier.Unit)
                    continue;

                bool friendlySoldier = IsAllied(unit.Player, soldier.Owner)
                    && unit.GetCustomData("tm_kind") is "tower" or "creep"
                    && (SoldierOf(unit) != null || MapContent.SoldierIndexByType(unit.TemplateID) >= 0);

                if (!friendlySoldier)
                    continue;

                api.RemoveStatModifiers(unit, source);
                if (!unlocked)
                    continue;

                switch (ability)
                {
                    case TowerAbility.Standard:
                        api.AddStatModifier(unit, "Attack", true, 0.15f, source);
                        break;
                    case TowerAbility.Cadence:
                        api.AddStatModifier(unit, "AttackSpeed", true, 0.15f, source);
                        break;
                    case TowerAbility.Ward:
                        api.AddStatModifier(unit, "FlatMagicPenetration", false, 8f, source);
                        api.AddStatModifier(unit, "FlatArmorPenetration", false, 2.5f, source);
                        break;
                    case TowerAbility.Frenzy:
                        api.AddStatModifier(unit, "AttackSpeed", true, 0.3f, source);
                        api.AddStatModifier(unit, "Range", true, -0.10f, source);
                        break;
                }
            }
        }
    }
}
