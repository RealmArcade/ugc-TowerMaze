using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.Ecs.Components.Combat;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const float AuraTick = 0.5f;

    private static float TowerScaleOf(SoldierState soldier) => BalanceTuning.TowerScale(soldier.Def.Slug);

    private float TowerScaleOf(UnitId unit)
    {
        if (SoldierOf(unit) is { } soldier)
            return BalanceTuning.TowerScale(soldier.Def.Slug);
        int index = MapContent.SoldierIndexByType(unit.TemplateID);
        return index >= 0 ? BalanceTuning.TowerScale(MapContent.Soldiers[index].Slug) : 1f;
    }

    private static float PassiveScaleOf(CreepState creep) =>
        creep.SoldierIndex >= 0 ? BalanceTuning.PassiveScale(MapContent.Soldiers[creep.SoldierIndex].Slug) : 1f;

    private const int CrewTargetsPerSwing = 3;
    private static readonly HashSet<string> StrikeCrewSlugs = new() { "bonesetter", "footman_line", "militia_mob" };
    private static bool UsesStrikeCrew(SoldierState soldier) => StrikeCrewSlugs.Contains(soldier.Def.Slug);
    private const float CrewFalloff = 0.55f;

    private const float PoisonDpsPerStack = 0.8f;
    private const float PoisonSeconds = 4f;

    private const float ProjectileSpacing = 0.12f;
    private const float ProjectileSpeed = 25.2f;
    private const float ReacquireDelaySeconds = 0.5f;

    private sealed class PendingShot
    {
        public SoldierState Soldier = null!;
        public UnitId Body;
        public UnitId Target;
        public CreepState? TargetCreep;
        public float ImpactTimer;
        public float BaseDamage;
        public float Damage;
        public bool Crit;
        public string AttackType = "physical";
    }

    private readonly List<PendingShot> _pendingShots = new();

    private const float ClusterSplashRatio = 0.35f;

    private const float CraterSplashGrowth = 1.5f;
    private const float CraterOuterRingShare = 0.75f;

    private const float HexMarkPerMultiplier = -3f;
    private const float HexSplashMarkShare = 1f / 3f;
    private const float PrismSplashShare = 0.5f;

    private const float PierceShare = 7f / 12f;

    private const float SpotterRadius = 20f;
    private const float TowerAuraRadius = 20f;
    private const float SpotterRangeLoss = 0.15f;
    private const float FrenzyRangeLoss = 0.10f;

    private const float LightFeetBaseEvasion = 0.10f;
    private const float LightFeetMissingEvasion = 0.5f;
    private const float LightFeetMaxEvasion = 0.65f;

    private const float CamouflageEvasion = 0.3f;

    private const float BarkSkinLullSeconds = 4f;
    private const float BarkSkinBaseBlock = 4f;
    private const float BarkSkinBlockPerStack = 1.5f;
    private const int BarkSkinMaxStacks = 12;

    private const float OathArmorPerSecond = 1.5f;

    private const float AttuneArmorPerSecond = 0.5f;
    private const float AttuneResistPerSecond = 0.5f;
    private const float AttuneHealthPerSecond = 0.01f;
    private const float StampedeAuraBonus = 0.06f;
    private const float TailwindAuraBonus = 0.12f;

    private const float SkinShedBaseCycle = 7f;
    private const float SkinShedCyclePerLevel = 0.5f;
    private const float SkinShedMinCycle = 3f;
    private const float FadeCycle = 4f;
    private const float UntargetableSeconds = 1.2f;
    private const float SpurDamageTakenShare = 0.5f;

    private const float NovaSeconds = 3f;
    private const float HexMarkSeconds = 5f;
    private const float SentenceInterval = 3f;
    private const float TitheGoldPerKill = 10f;
    private const int BoneTideMaxCreeps = 20;
    private const float GraveWardRadius = 3f;
    private const float VerdictWoundedShare = 0.5f;
    private const float VerdictExecuteShare = 0.075f;
    private const string MagicDamageType = "magic";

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
    private string _activeDamageType = "physical";

    private void RegisterStatKeys()
    {
        IGameAPI api = _api!;
        api.RegisterBuffModifier("tm_heavy", "MovementSpeed", true, -0.85f);
        api.RegisterBuffModifier("tm_shred", "Armor", false, -20f);
        api.RegisterBuffModifier("tm_dread", "MagicResistance", false, -20f);
        api.RegisterBuffModifier("tm_mark", "Armor", false, -6f);
        api.RegisterBuffModifier("tm_fervor", "AttackSpeed", true, 0.15f);
        api.RegisterBuffModifier("tm_spur", "MovementSpeed", true, 1.2f);
    }

    private void UpdateSoldiers(IGameAPI api, float delta)
    {
        float now = api.GameElapsedTime;
        UpdatePendingShots(api, delta);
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
            if (soldier.ReacquireTimer > 0f)
            {
                soldier.ReacquireTimer -= delta;
                if (soldier.ReacquireTimer <= 0f)
                {
                    soldier.ReacquireTimer = 0f;
                    soldier.ReacquirePending = false;
                }
            }

            if (soldier.Target != UnitId.Invalid && !IsValidStrikeTarget(soldier, soldier.Target))
            {
                soldier.Target = UnitId.Invalid;
                soldier.ReacquirePending = true;
                soldier.ReacquireTimer = 0f;
            }

            if (soldier.SwingTimer > 0f || soldier.ReacquireTimer > 0f)
                continue;

            if (soldier.ReacquirePending)
            {
                soldier.ReacquireTimer = ReacquireDelaySeconds;
                if (soldier.ReacquireTimer > 0f)
                    continue;
                soldier.ReacquirePending = false;
            }

            Swing(api, soldier, soldier.Unit, soldier.Owner);
            soldier.SwingTimer = SwingSeconds(soldier.Unit);
        }

        _ = now;
    }

    private void UpdatePendingShots(IGameAPI api, float delta)
    {
        for (int index = 0; index < _pendingShots.Count; )
        {
            PendingShot shot = _pendingShots[index];
            if (!shot.Soldier.Active || !_soldiers.Contains(shot.Soldier)
                || !shot.Body.IsValid || shot.Body.IsDead)
            {
                _pendingShots.RemoveAt(index);
                continue;
            }

            shot.ImpactTimer -= delta;
            if (shot.ImpactTimer > 0f)
            {
                index++;
                continue;
            }

            _pendingShots.RemoveAt(index);
            ResolvePendingShot(api, shot);
        }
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

    private static unsafe string DamageTypeOf(UnitId unit)
    {
        int id = unit.Value;
        if (id <= 0 || id >= EcsSharedMemory.MAX_ENTITIES || EcsSharedMemory.Alive[id] == 0) return "physical";
        if (!EcsSharedMemory.HasComponent(id, ComponentIds.Attack)) return "physical";

        string type = StringRegistry.Get(EcsSharedMemory.Attack[id].DamageTypeId);
        return string.IsNullOrEmpty(type) ? "physical" : type;
    }

    private bool SoldierAbilityUnlocked(SoldierState soldier, TowerAbility ability) =>
        System.Array.IndexOf(soldier.Def.Abilities, ability) >= 0 && IsAbilityUnlocked(soldier.Owner, ability);

    private bool IsLongShotAttacker(UnitId attacker)
    {
        if (!attacker.IsValid || attacker.IsDead)
            return false;

        SoldierState? soldier = SoldierOf(attacker);
        return soldier != null && soldier.Active && SoldierAbilityUnlocked(soldier, TowerAbility.LongShot);
    }

    private void TypedDamage(IGameAPI api, UnitId attacker, UnitId target, float amount, string damageType)
    {
        if (amount < 0.5f)
            return;
        string previous = _activeDamageType;
        _activeDamageType = damageType;
        try
        {
            api.DealTypedDamage(attacker, target, amount, damageType);
        }
        finally
        {
            _activeDamageType = previous;
        }
    }

    private bool IsValidStrikeTarget(SoldierState soldier, UnitId target)
    {
        if (target == UnitId.Invalid || target.IsDead || target.Health <= 0f)
            return false;
        if (!IsHitTarget(target, soldier.Owner))
            return false;

        Vector3 origin = soldier.Unit.Position;
        float reach = StrikeReachOf(soldier.Unit);
        return Vector3.DistanceSquared(origin, target.Position) <= reach * reach;
    }

    private void Swing(IGameAPI api, SoldierState soldier, UnitId body, int owner)
    {
        bool woundedOnly = SoldierAbilityUnlocked(soldier, TowerAbility.Verdict);
        UnitId target = soldier.Target;
        if (target != UnitId.Invalid && !IsValidStrikeTarget(soldier, target))
            target = UnitId.Invalid;
        if (target != UnitId.Invalid && BossCopyOf(target) == UnitId.Invalid)
        {
            UnitId boss = PickBossStrikeTarget(api, body, owner);
            if (boss != UnitId.Invalid)
                target = boss;
        }
        if (target == UnitId.Invalid)
        {
            target = PickStrikeTarget(api, body, owner, woundedOnly);
            if (target == UnitId.Invalid)
            {
                soldier.Target = UnitId.Invalid;
                return;
            }
        }
        soldier.Target = target;

        soldier.ShotCount++;

        float now = api.GameElapsedTime;
        if (now - soldier.LastProjectileAt >= ProjectileSpacing)
        {
            soldier.LastProjectileAt = now;
            api.SpawnProjectileFromUnitToUnit(soldier.Def.Projectile, body, target, ProjectileSpeed);
            _diagProjectiles++;
        }

        string attackType = DamageTypeOf(body);
        float baseDamage = Math.Max(1f, body.Damage) * BalanceTuning.TowerDamageScale;
        float damage = baseDamage;
        if (SoldierAbilityUnlocked(soldier, TowerAbility.LongShot))
            damage += UnitLevel(body) * 3f * TowerScaleOf(soldier);

        float critChance = CritChanceOf(body);
        bool crit = false;
        if (critChance > 0f && api.RandomFloat(0f, 1f) < critChance)
        {
            damage *= CritMultiplierOf(body);
            crit = true;
            soldier.CritCount++;
        }

        float travel = Math.Max(0f, Vector3.Distance(body.Position, target.Position) / ProjectileSpeed);
        _pendingShots.Add(new PendingShot
        {
            Soldier = soldier,
            Body = body,
            Target = target,
            TargetCreep = CreepOf(target),
            ImpactTimer = travel,
            BaseDamage = baseDamage,
            Damage = damage,
            Crit = crit,
            AttackType = attackType,
        });
    }

    private void ResolvePendingShot(IGameAPI api, PendingShot shot)
    {
        SoldierState soldier = shot.Soldier;
        UnitId body = shot.Body;
        UnitId target = shot.Target;
        if (!target.IsValid || target.IsDead || target.Health <= 0f)
            return;

        CreepState? targetCreep = CreepOf(target);
        if (targetCreep == null || targetCreep != shot.TargetCreep)
            return;
        if (!IsHitTarget(target, soldier.Owner))
            return;

        Vector3 targetPos = target.Position;
        float targetMaxHealth = target.MaxHealth;
        float targetMagicResistance = target.MagicResistance;
        string attackType = shot.AttackType;
        float baseDamage = shot.BaseDamage;
        float damage = shot.Damage;
        bool crit = shot.Crit;

        bool verdict = SoldierAbilityUnlocked(soldier, TowerAbility.Verdict);
        if (verdict && targetMaxHealth > 0f && target.Health < targetMaxHealth * VerdictExecuteShare * TowerScaleOf(soldier))
            targetCreep.Executing = true;

        bool needsHitTargets = SoldierAbilityUnlocked(soldier, TowerAbility.Collapse)
            || SoldierAbilityUnlocked(soldier, TowerAbility.Shatter);
        HashSet<UnitId>? hitTargets = needsHitTargets ? new HashSet<UnitId> { target } : null;

        UnitId previous = _riderSource;
        _riderSource = body;
        try
        {
            TypedDamage(api, body, target, damage, attackType);

            if (SoldierOf(body) != null && UsesStrikeCrew(soldier))
                StrikeCrew(api, soldier, body, target, targetPos, baseDamage, attackType, verdict, hitTargets);

            ApplySwingSplash(api, soldier, body, target, targetPos, baseDamage, attackType, hitTargets);

            foreach (TowerAbility ability in soldier.Def.Abilities)
            {
                if (IsAbilityUnlocked(soldier.Owner, ability))
                    ApplySoldierRider(api, soldier, ability, body, target, targetPos, damage, crit, attackType, targetMaxHealth, targetMagicResistance, hitTargets);
            }
        }
        finally
        {
            _riderSource = previous;
            if (verdict && CreepOf(target) is { } survivingTarget
                && !survivingTarget.Unit.IsDead && survivingTarget.Unit.Health > 0f)
                survivingTarget.Executing = false;
        }
    }

    private UnitId PickStrikeTarget(IGameAPI api, UnitId body, int owner, bool woundedOnly)
    {
        UnitId boss = PickBossStrikeTarget(api, body, owner);
        if (boss != UnitId.Invalid)
            return boss;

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

    private UnitId PickBossStrikeTarget(IGameAPI api, UnitId body, int owner)
    {
        Vector3 origin = body.Position;
        float reach = StrikeReachOf(body);
        UnitId best = UnitId.Invalid;
        float bestDistance = float.MaxValue;

        foreach (UnitId candidate in api.GetUnitsInRadius(origin, reach))
        {
            if (candidate == body || !IsHitTarget(candidate, owner))
                continue;
            if (BossCopyOf(candidate) == UnitId.Invalid)
                continue;

            float distance = Vector3.DistanceSquared(origin, candidate.Position);
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = candidate;
        }

        return best;
    }

    private void StrikeCrew(IGameAPI api, SoldierState soldier, UnitId body, UnitId primary, Vector3 primaryPos, float baseDamage, string attackType, bool woundedOnly, HashSet<UnitId>? hitTargets)
    {
        int struck = 1;
        foreach (UnitId candidate in api.GetUnitsInRadius(primaryPos, StrikeReachOf(body)))
        {
            if (struck >= CrewTargetsPerSwing)
                return;
            if (candidate == primary || candidate == body || !IsHitTarget(candidate, soldier.Owner))
                continue;

            TypedDamage(api, body, candidate, Math.Max(1f, baseDamage * CrewFalloff), attackType);
            hitTargets?.Add(candidate);
            struck++;
        }
    }

    private unsafe void ApplySwingSplash(IGameAPI api, SoldierState soldier, UnitId body, UnitId primary, Vector3 center, float baseDamage, string attackType, HashSet<UnitId>? hitTargets)
    {
        int id = body.Value;
        if (id <= 0 || id >= EcsSharedMemory.MAX_ENTITIES || EcsSharedMemory.Alive[id] == 0)
            return;
        if (!EcsSharedMemory.HasComponent(id, ComponentIds.Attack))
            return;

        SplashType splashType = EcsSharedMemory.Attack[id].SplashType;
        if (splashType == SplashType.None)
            return;

        float inner = EcsSharedMemory.Attack[id].SplashInnerRadius;
        float medium = EcsSharedMemory.Attack[id].SplashMediumRadius;
        float outer = EcsSharedMemory.Attack[id].SplashOuterRadius;
        float innerRatio = EcsSharedMemory.Attack[id].SplashInnerRatio;
        float mediumRatio = EcsSharedMemory.Attack[id].SplashMediumRatio;
        float outerRatio = EcsSharedMemory.Attack[id].SplashOuterRatio;
        bool deeper = SoldierAbilityUnlocked(soldier, TowerAbility.DeeperCrater);
        if (deeper)
        {
            float scale = TowerScaleOf(soldier);
            float growth = 1f + ((CraterSplashGrowth - 1f) * scale);
            inner *= growth;
            medium *= growth;
            outer *= growth;
            outerRatio += Math.Max(0f, CraterOuterRingShare - outerRatio) * scale;
        }
        if (outer <= 0f)
            return;

        foreach (UnitId victim in api.GetUnitsInRadius(center, outer))
        {
            if (victim == primary || victim == body || !IsHitTarget(victim, soldier.Owner))
                continue;

            float distance = Vector3.Distance(center, victim.Position);
            float ratio;
            if (splashType == SplashType.RadialLinear)
            {
                if (distance <= inner)
                    ratio = innerRatio;
                else if (distance > outer)
                    continue;
                else
                {
                    float span = outer - inner;
                    ratio = span <= 0.0001f
                        ? innerRatio
                        : innerRatio + (((distance - inner) / span) * (outerRatio - innerRatio));
                }
            }
            else if (distance <= inner)
                ratio = innerRatio;
            else if (distance <= medium)
                ratio = mediumRatio;
            else if (distance <= outer)
                ratio = outerRatio;
            else
                continue;

            if (ratio <= 0f)
                continue;
            TypedDamage(api, body, victim, Math.Max(1f, baseDamage * ratio), attackType);
            hitTargets?.Add(victim);
        }

        if (deeper)
            api.SpawnVisualEffect("vfx/burst_iron", center, outer * 0.5f);
    }

    private void OnUnitDamaged(IGameAPI api, UnitId victim, UnitId attacker, float damage)
    {
        if (damage <= 0f)
            return;

        float maxHealth = victim.MaxHealth;
        float credited = maxHealth > 0f ? MathF.Min(damage, maxHealth) : damage;

        if (BossCopyOf(victim) != UnitId.Invalid)
        {
            CreditTowerDamage(attacker, credited);
            DamageBoss(api, victim, attacker, damage);
            return;
        }

        CreepState? creep = CreepOf(victim);
        if (creep != null)
        {
            CreditTowerDamage(attacker, credited);
            creep.ObservedDamage += credited;
            OnCreepDamaged(api, creep, attacker, damage);
        }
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
            ClearSoldierAuraProvider(api, fallen);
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

        CreditTithe(api, creep, killer);
        RecordCreepDurability(creep, false);
        foreach (string itemId in api.GetUnitItems(victim))
            api.RemoveItemFromUnit(victim, itemId);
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

    private void CreditTithe(IGameAPI api, CreepState creep, UnitId killer)
    {
        if (!killer.IsValid)
            return;

        SoldierState? soldier = SoldierOf(killer);
        if (soldier == null || !SoldierAbilityUnlocked(soldier, TowerAbility.Ledger))
            return;

        api.AdjustPlayerGold(soldier.Owner, TitheGoldPerKill);
        api.CreateFloatingText("+" + (int)TitheGoldPerKill + " gold",
            creep.Unit.Position + new Vector3(0f, 3f, 0f), new Vector3(1f, 0.85f, 0.3f), 1.5f);
    }

    private void ApplySoldierRider(IGameAPI api, SoldierState soldier, TowerAbility ability, UnitId body, UnitId target,
        Vector3 targetPos, float damage, bool crit, string attackType, float targetMaxHealth, float targetMagicResistance,
        HashSet<UnitId>? hitTargets)
    {
        bool targetAlive = target.IsValid && !target.IsDead && target.Health > 0f;
        switch (ability)
        {
            case TowerAbility.Marked:
            {
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                if (state.LastTarget == target)
                    state.Stacks = Math.Min(15, state.Stacks + 1);
                else
                    state.Stacks /= 2;
                state.LastTarget = target;
                if (targetAlive && state.Stacks > 0)
                    TypedDamage(api, body, target, damage * 0.04f * state.Stacks * TowerScaleOf(soldier), attackType);
                break;
            }
            case TowerAbility.Drill:
            {
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                if (state.LastTarget == target)
                    state.Stacks = Math.Min(15, state.Stacks + 1);
                else
                    state.Stacks /= 2;
                state.LastTarget = target;
                api.RemoveStatModifiers(body, "tm_drill");
                api.AddStatModifier(body, "AttackSpeed", true, 0.02f * state.Stacks * TowerScaleOf(soldier), "tm_drill");
                break;
            }
            case TowerAbility.Collapse:
            {
                if (hitTargets == null)
                    break;
                foreach (UnitId hit in hitTargets)
                {
                    if (!IsHitTarget(hit, soldier.Owner))
                        continue;
                    api.RemoveStatModifiers(hit, "tm_collapse");
                    api.AddStatModifier(hit, "Armor", false, -8f * TowerScaleOf(soldier), "tm_collapse");
                    api.AddStatModifier(hit, "MagicResistance", false, -8f * TowerScaleOf(soldier), "tm_collapse");
                }
                break;
            }
            case TowerAbility.Shatter:
            {
                if (targetAlive)
                    TypedDamage(api, body, target, Math.Max(4f, targetMagicResistance * 0.5f) * TowerScaleOf(soldier), MagicDamageType);
                if (hitTargets == null)
                    break;
                foreach (UnitId hit in hitTargets)
                {
                    if (!IsHitTarget(hit, soldier.Owner))
                        continue;
                    api.RemoveStatModifiers(hit, "tm_shatter");
                    api.AddStatModifier(hit, "MagicResistance", false, -4f * TowerScaleOf(soldier), "tm_shatter");
                }
                break;
            }
            case TowerAbility.Split:
            {
                int extra = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, targetPos, extra, 0.525f * TowerScaleOf(soldier), 8f, attackType);
                if (targetAlive)
                    TypedDamage(api, body, target, Math.Max(4f, body.Damage * 0.15f) * TowerScaleOf(soldier), attackType);
                break;
            }
            case TowerAbility.Volley:
            {
                int extra = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, targetPos, extra, 0.6f * TowerScaleOf(soldier), 6f, attackType);
                if (targetAlive)
                    TypedDamage(api, body, target, Math.Max(4f, body.Damage * 0.15f) * TowerScaleOf(soldier), attackType);
                break;
            }
            case TowerAbility.Ricochet:
            {
                int bounces = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, targetPos, bounces, 0.40f * TowerScaleOf(soldier), 7f, attackType);
                if (targetAlive)
                    TypedDamage(api, body, target, Math.Max(4f, body.Damage * 0.12f) * TowerScaleOf(soldier), attackType);
                break;
            }
            case TowerAbility.Arc:
            {
                int links = soldier.ShotCount % 2 == 0 ? 2 : 1;
                StrikeNearby(api, soldier, body, target, targetPos, links, 0.525f * TowerScaleOf(soldier), 6f, attackType);
                if (targetAlive)
                    TypedDamage(api, body, target, Math.Max(4f, body.Damage * 0.15f) * TowerScaleOf(soldier), attackType);
                api.SpawnVisualEffect("vfx/burst_void", targetPos, 0.8f);
                break;
            }
            case TowerAbility.Ledger:
                if (targetAlive)
                    TypedDamage(api, body, target, Math.Max(2f, body.Damage * 0.08f) * TowerScaleOf(soldier), attackType);
                break;
            case TowerAbility.Cluster:
            {
                const int charges = 4;
                float chargeDamage = Math.Max(1f, body.Damage * ClusterSplashRatio) * TowerScaleOf(soldier);
                for (int charge = 0; charge < charges; charge++)
                {
                    Vector3 point = targetPos + new Vector3(
                        api.RandomFloat(-2f, 2f), 0f, api.RandomFloat(-2f, 2f));
                    foreach (UnitId victim in api.GetUnitsInRadius(point, 1.6f))
                    {
                        if (IsHitTarget(victim, soldier.Owner))
                            TypedDamage(api, body, victim, chargeDamage, attackType);
                    }
                }
                break;
            }
            case TowerAbility.DeeperCrater:
                break;
            case TowerAbility.Sunder:
            {
                CreepState? creep = targetAlive ? CreepOf(target) : null;
                if (creep != null)
                {
                    creep.MarkStacks = Math.Min(6, creep.MarkStacks + 1);
                    api.RemoveStatModifiers(target, "tm_sunder");
                    api.AddStatModifier(target, "Armor", false, -3f * creep.MarkStacks * TowerScaleOf(soldier), "tm_sunder");
                }
                foreach (UnitId victim in api.GetUnitsInRadius(targetPos, 3f))
                {
                    if (victim == target || !IsHitTarget(victim, soldier.Owner))
                        continue;
                    api.RemoveStatModifiers(victim, "tm_sunder_near");
                    api.AddStatModifier(victim, "Armor", false, -1.5f * TowerScaleOf(soldier), "tm_sunder_near");
                }
                break;
            }
            case TowerAbility.BoneTide:
            {
                int nearby = Math.Min(BoneTideMaxCreeps,
                    CountEnemyCreeps(api, targetPos, 4f, soldier.Owner));
                float radius = Math.Min(6f, 2f + (nearby * 0.2f));
                float scale = TowerScaleOf(soldier);
                float damage2 = 4.5f * nearby * scale;
                foreach (UnitId victim in api.GetUnitsInRadius(targetPos, radius))
                {
                    if (IsHitTarget(victim, soldier.Owner))
                        TypedDamage(api, body, victim, Math.Max(4f * scale, damage2), MagicDamageType);
                }
                break;
            }
            case TowerAbility.Chill:
            {
                CreepState? creep = targetAlive ? CreepOf(target) : null;
                if (creep != null)
                {
                    const int cap = 4;
                    creep.ChillStacks = Math.Min(cap, creep.ChillStacks + 1);
                    api.RemoveStatModifiers(target, "tm_chill");
                    api.AddStatModifier(target, "MovementSpeed", true, -0.08f * creep.ChillStacks * TowerScaleOf(soldier), "tm_chill");
                    api.AddStatModifier(target, "AttackSpeed", true, -0.05f * creep.ChillStacks * TowerScaleOf(soldier), "tm_chill");
                    if (creep.ChillStacks >= cap)
                    {
                        HoldCreep(api, target, 0.5f * TowerScaleOf(soldier));
                        creep.ChillStacks = 0;
                        api.RemoveStatModifiers(target, "tm_chill");
                    }
                }
                break;
            }
            case TowerAbility.Snare:
            {
                if (targetAlive && soldier.ShotCount % 7 is 0 or 4)
                {
                    HoldCreep(api, target, 1f * TowerScaleOf(soldier));
                    api.SpawnVisualEffect("vfx/burst_frost", targetPos, 1f);
                }
                break;
            }
            case TowerAbility.Undertow:
            {
                if (!targetAlive)
                    break;
                CreepState? creep = CreepOf(target);
                bool controlled = creep != null && (creep.ChillStacks > 0
                    || creep.HeldUntil > api.GameElapsedTime
                    || target.HasBuff("tm_heavy"));
                float share = controlled ? 0.04f : 0.02f;
                TypedDamage(api, body, target, Math.Max(5f, target.MaxHealth * share) * TowerScaleOf(soldier), MagicDamageType);
                break;
            }
            case TowerAbility.Ignite:
            {
                CreepState? creep = targetAlive ? CreepOf(target) : null;
                if (creep != null)
                {
                    creep.BurnUntil = api.GameElapsedTime + 3f;
                    creep.BurnDps = Math.Max(3f, 2f + (UnitLevel(soldier.Unit) * 0.6f)) * TowerScaleOf(soldier);
                    creep.BurnSource = body;
                }
                break;
            }
            case TowerAbility.Venom:
            {
                CreepState? creep = targetAlive ? CreepOf(target) : null;
                if (creep != null)
                {
                    creep.PoisonStacks = Math.Min(6, creep.PoisonStacks + 1);
                    creep.PoisonUntil = api.GameElapsedTime + PoisonSeconds;
                    creep.PoisonSource = body;
                }
                break;
            }
            case TowerAbility.Hex:
            case TowerAbility.Prism:
            {
                if (!crit)
                    break;

                float critMultiplier = CritMultiplierOf(body);
                if (ability == TowerAbility.Hex)
                {
                    float now = api.GameElapsedTime;
                    float mark = HexMarkPerMultiplier * critMultiplier * TowerScaleOf(soldier);
                    if (targetAlive)
                    {
                        api.RemoveStatModifiers(target, "tm_hex");
                        api.AddStatModifier(target, "Armor", false, mark, "tm_hex");
                        api.AddStatModifier(target, "MagicResistance", false, mark, "tm_hex");
                        if (CreepOf(target) is { } marked)
                            marked.HexUntil = now + HexMarkSeconds;
                    }

                    float nearbyMark = mark * HexSplashMarkShare;
                    foreach (UnitId victim in api.GetUnitsInRadius(targetPos, 3f))
                    {
                        if (victim == target || !IsHitTarget(victim, soldier.Owner))
                            continue;

                        api.RemoveStatModifiers(victim, "tm_hex");
                        api.AddStatModifier(victim, "Armor", false, nearbyMark, "tm_hex");
                        api.AddStatModifier(victim, "MagicResistance", false, nearbyMark, "tm_hex");
                        if (CreepOf(victim) is { } nearbyMarked)
                            nearbyMarked.HexUntil = now + HexMarkSeconds;
                    }
                }
                else
                {
                    float ratio = (critMultiplier - 1f) * PrismSplashShare * TowerScaleOf(soldier);
                    int extra = soldier.CritCount % 2 == 0 ? 2 : 1;
                    StrikeNearby(api, soldier, body, target, targetPos, extra, ratio, 8f, attackType);
                }
                break;
            }
            case TowerAbility.Sentence:
            {
                if (!targetAlive)
                    break;
                SoldierAbilityState state = AbilityStateOf(soldier, ability);
                float now = api.GameElapsedTime;
                float maxHealth = targetMaxHealth > 0f ? targetMaxHealth : target.MaxHealth;
                if (state.LastTarget != target || state.Timer <= 0f || now - state.LastHitAt > SentenceInterval)
                {
                    state.LastTarget = target;
                    state.Timer = now + SentenceInterval;
                }
                else if (now >= state.Timer)
                {
                    state.Timer = now + SentenceInterval;
                    TypedDamage(api, body, target, maxHealth * 0.055f * TowerScaleOf(soldier), MagicDamageType);
                }
                state.LastHitAt = now;
                break;
            }
            case TowerAbility.Verdict:
            {
                if (!targetAlive)
                    break;
                float maxHealth = targetMaxHealth > 0f ? targetMaxHealth : target.MaxHealth;
                float health = target.Health;
                if (health < maxHealth * VerdictExecuteShare * TowerScaleOf(soldier))
                {
                    CreepState? creep = CreepOf(target);
                    if (creep != null)
                        creep.Executing = true;
                    TypedDamage(api, body, target, Math.Max(1f, health) + maxHealth + 1000f, "pure");
                    if (creep != null && target.IsValid && !target.IsDead && target.Health > 0f)
                        creep.Executing = false;
                    break;
                }
                if (health < maxHealth * VerdictWoundedShare)
                    TypedDamage(api, body, target, Math.Max(12f, maxHealth * 0.06f) * TowerScaleOf(soldier), attackType);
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
                api.AddStatModifier(body, "AttackSpeed", true, 0.03f * state.Stacks * TowerScaleOf(soldier), "tm_tempo");
                break;
            }
        }
    }

    private void StrikeNearby(IGameAPI api, SoldierState soldier, UnitId body, UnitId target, Vector3 targetPos, int count, float ratio, float radius, string attackType)
    {
        int struck = 0;
        foreach (UnitId victim in api.GetUnitsInRadius(targetPos, radius))
        {
            if (struck >= count)
                return;
            if (victim == target || !IsHitTarget(victim, soldier.Owner))
                continue;
            float scale = TowerScaleOf(soldier);
            TypedDamage(api, body, victim, Math.Max(4f * scale, body.Damage * ratio), attackType);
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

    private bool IsEnemyCreep(UnitId unit, int ownerPlayer)
    {
        if (unit.IsDead || unit.IsBuilding || unit.Health <= 0f)
            return false;
        string? kind = unit.GetCustomData("tm_kind");
        if (kind is not "creep" and not "boss")
            return false;
        return !IsAllied(unit.Player, ownerPlayer);
    }

    private bool IsHitTarget(UnitId unit, int ownerPlayer)
    {
        if (!IsEnemyCreep(unit, ownerPlayer))
            return false;

        if (CreepOf(unit) is { } creep)
        {
            if (creep.Untargetable)
                return false;
            float now = _api != null ? _api.GameElapsedTime : 0f;
            if (creep.VeilUntil > now)
                return false;
        }

        return true;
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

        if (creep.Executing)
            return;

        float now = api.GameElapsedTime;

        ShareDamageWithSculptors(api, creep, damage);

        if (creep.IgnorePassives)
            return;

        creep.Hits++;

        if (unit.HasBuff("tm_spur"))
            api.HealUnit(unit, damage * SpurDamageTakenShare);

        foreach (CreepPassive passive in PassivesOf(creep))
        {
            if (!IsPassiveUnlocked(creep.Owner, passive))
                continue;

            switch (passive)
            {
                case CreepPassive.SkinShed:
                case CreepPassive.Fade:
                    if (creep.Untargetable)
                        api.HealUnit(unit, damage);
                    break;
                case CreepPassive.SecondWind:
                    if (!creep.SecondWindUsed && unit.Health < unit.MaxHealth * 0.4f * PassiveScaleOf(creep))
                    {
                        creep.SecondWindUsed = true;
                        api.SetUnitHealth(unit, unit.MaxHealth * 0.5f * PassiveScaleOf(creep));
                        api.SpawnVisualEffect("vfx/burst_holy", unit.Position, 1.5f);
                    }
                    break;
                case CreepPassive.ShieldWall:
                {
                    float scale = PassiveScaleOf(creep);
                    float heal = damage * 0.12f * scale;
                    if (CountSameCreepsNear(api, creep, AuraRadius) > 0)
                        heal += damage * 0.23f * scale;
                    api.HealUnit(unit, heal);
                    break;
                }
                case CreepPassive.ShieldDiscipline:
                    if (creep.SeenAttackers.Add(attacker))
                        api.HealUnit(unit, damage * 0.2f * PassiveScaleOf(creep));
                    break;
                case CreepPassive.LightFeet:
                {
                    if (IsLongShotAttacker(attacker))
                        break;
                    float missing = 1f - (unit.Health / Math.Max(1f, unit.MaxHealth));
                    float chance = Math.Clamp(Math.Min(LightFeetMaxEvasion,
                        LightFeetBaseEvasion + LightFeetMissingEvasion * missing) * PassiveScaleOf(creep), 0f, 0.9f);
                    Evade(api, creep, chance, damage);
                    break;
                }
                case CreepPassive.Numbers:
                {
                    int same = CountSameCreepsNear(api, creep, AuraRadius);
                    api.HealUnit(unit, Math.Min(damage * 0.4f, damage * 0.05f * (same + 1)) * PassiveScaleOf(creep));
                    break;
                }
                case CreepPassive.Plating:
                    api.HealUnit(unit, Math.Min(damage, 6f + creep.Level) * PassiveScaleOf(creep));
                    break;
                case CreepPassive.Oath:
                    break;
                case CreepPassive.BarkSkin:
                {
                    if (now - creep.LastHitAt > BarkSkinLullSeconds)
                        creep.BarkStacks = 0;
                    creep.LastHitAt = now;
                    creep.BarkStacks = Math.Min(BarkSkinMaxStacks, creep.BarkStacks + 1);
                    float block = (BarkSkinBaseBlock + BarkSkinBlockPerStack * creep.BarkStacks) * PassiveScaleOf(creep);
                    api.HealUnit(unit, Math.Min(damage, block));
                    break;
                }
                case CreepPassive.Camouflage:
                    if (IsLongShotAttacker(attacker))
                        break;
                    Evade(api, creep, Math.Clamp(Math.Min(0.75f, CamouflageEvasion + 0.01f * creep.Level) * PassiveScaleOf(creep), 0f, 0.9f), damage);
                    break;
                case CreepPassive.Spellshield:
                {
                    if (!string.Equals(_activeDamageType, MagicDamageType, StringComparison.OrdinalIgnoreCase))
                        break;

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
                    api.HealUnit(unit, damage * 0.08f * PassiveScaleOf(creep));
                    break;
                case CreepPassive.Bloodscent:
                    api.RemoveStatModifiers(unit, "tm_bloodscent");
                    api.AddStatModifier(unit, "MovementSpeed", true,
                        Math.Min(0.4f, 0.03f * creep.Hits) * PassiveScaleOf(creep), "tm_bloodscent");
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
        var sculptors = new List<CreepState>();
        foreach (CreepState other in _creeps)
        {
            if (other.Unit == victim.Unit || other.Unit.IsDead || !HasPassive(other, CreepPassive.MendOthers))
                continue;
            if (!IsAllied(other.Owner, victim.Owner))
                continue;
            if (Vector3.DistanceSquared(other.Unit.Position, victim.Unit.Position) > MendRadius * MendRadius)
                continue;

            sculptors.Add(other);
        }

        float remaining = Math.Min(damage * MendShare, damage);
        foreach (CreepState other in sculptors)
        {
            if (remaining <= 0f)
                break;

            float share = Math.Min(remaining, Math.Max(0f, other.Unit.Health - 1f));
            share = Math.Min(share, damage * MendShare * PassiveScaleOf(other));
            if (share <= 0f)
                continue;

            api.HealUnit(victim.Unit, share);
            api.SetUnitHealth(other.Unit, other.Unit.Health - share);
            other.MendDebt += share;
            remaining -= share;
        }
    }

    private static float UntargetableCycleOf(CreepState creep, CreepPassive passive)
    {
        return passive == CreepPassive.Fade
            ? FadeCycle
            : Math.Max(SkinShedMinCycle,
                SkinShedBaseCycle - (SkinShedCyclePerLevel * (creep.Level - 1)));
    }

    private static float PositiveMod(float value, float period)
    {
        float result = value % period;
        return result < 0f ? result + period : result;
    }

    private void ApplyCreepDots(IGameAPI api, CreepState creep, float now)
    {
        float elapsed = now - creep.DotTimer;
        if (elapsed < AuraTick)
            return;
        elapsed = Math.Min(elapsed, 1f);
        creep.DotTimer = now;

        UnitId unit = creep.Unit;
        if (unit.IsDead || unit.Health <= 0f)
            return;

        if (creep.BurnUntil > now && creep.BurnDps > 0f)
            DealDotDamage(api, creep, unit, creep.BurnSource, creep.BurnDps * elapsed);

        if (unit.IsDead || unit.Health <= 0f)
            return;

        if (creep.PoisonStacks > 0)
        {
            if (now >= creep.PoisonUntil)
                creep.PoisonStacks = 0;
            else
                DealDotDamage(api, creep, unit, creep.PoisonSource, creep.PoisonStacks * PoisonDpsPerStack * elapsed * TowerScaleOf(creep.PoisonSource));
        }
    }

    private void DealDotDamage(IGameAPI api, CreepState creep, UnitId target, UnitId source, float amount)
    {
        if (amount <= 0f)
            return;
        UnitId attacker = source.IsValid ? source : target;
        creep.IgnorePassives = true;
        try
        {
            TypedDamage(api, attacker, target, amount, "pure");
        }
        finally
        {
            creep.IgnorePassives = false;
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
                {
                    string auraSource = "tm_speed_" + passive + "_" + unit.Value;
                    float bonus = (passive == CreepPassive.Stampede ? StampedeAuraBonus : TailwindAuraBonus) * PassiveScaleOf(creep);
                    Aura(api, creep.Owner, unit, 3f, "MovementSpeed", true, bonus, auraSource);
                    string selfSource = auraSource + "_self";
                    api.RemoveStatModifiers(unit, selfSource);
                    api.AddStatModifier(unit, "MovementSpeed", true, bonus, selfSource);
                    break;
                }
                case CreepPassive.WarDrum:
                    AuraHeal(api, creep.Owner, unit, 3f, (3f + creep.Level) * PassiveScaleOf(creep));
                    break;
                case CreepPassive.Sanctuary:
                    AuraHeal(api, creep.Owner, unit, 3f, (4f + creep.Level) * PassiveScaleOf(creep));
                    break;
                case CreepPassive.Banner:
                    Aura(api, creep.Owner, unit, 3f, "MaxHp", true, 0.1f * PassiveScaleOf(creep), "tm_banner_" + unit.Value);
                    break;
                case CreepPassive.GateAura:
                    api.RemoveStatModifiers(unit, "tm_gate_self");
                    api.AddStatModifier(unit, "MagicResistance", false, (10f + creep.Level) * PassiveScaleOf(creep), "tm_gate_self");
                    Aura(api, creep.Owner, unit, 3f, "MagicResistance", false, 8f * PassiveScaleOf(creep), "tm_gate_" + unit.Value);
                    break;
                case CreepPassive.SkinShed:
                case CreepPassive.Fade:
                {
                    float cycle = UntargetableCycleOf(creep, passive);
                    float phase = PositiveMod(now + creep.CycleOffset, cycle);
                    creep.Untargetable = phase < Math.Clamp(UntargetableSeconds * PassiveScaleOf(creep), 0f, cycle);
                    break;
                }
                case CreepPassive.Spotter:
                    break;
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
                            OathArmorPerSecond * seconds * PassiveScaleOf(creep), "tm_oath");
                        break;
                    }

                    api.AddStatModifier(unit, "Armor", false,
                        AttuneArmorPerSecond * seconds * PassiveScaleOf(creep), "tm_attune");
                    api.AddStatModifier(unit, "MagicResistance", false,
                        AttuneResistPerSecond * seconds * PassiveScaleOf(creep), "tm_attune");
                    api.AddStatModifier(unit, "MaxHp", true,
                        AttuneHealthPerSecond * seconds * PassiveScaleOf(creep), "tm_attune");
                    break;
                }
                case CreepPassive.Spellshield:
                {
                    float poolMax = unit.MaxHealth * SpellshieldPoolShare * PassiveScaleOf(creep);
                    if (creep.LastHitAt <= 0f)
                        creep.ShieldPool = poolMax;
                    else if (creep.ShieldPool < poolMax && now - creep.LastHitAt >= SpellshieldRefillPause)
                        creep.ShieldPool = Math.Min(poolMax, creep.ShieldPool + poolMax * SpellshieldRefillShare * AuraTick * PassiveScaleOf(creep));
                    break;
                }
                case CreepPassive.MendOthers:
                {
                    float heal = Math.Min(creep.MendDebt, MendRegenPerSecond * AuraTick * PassiveScaleOf(creep));
                    if (heal > 0f)
                    {
                        float before = unit.Health;
                        api.HealUnit(unit, heal);
                        float healed = Math.Max(0f, unit.Health - before);
                        creep.MendDebt = Math.Max(0f, creep.MendDebt - healed);
                    }
                    break;
                }
                case CreepPassive.PackSpeed:
                {
                    int same = CountSameCreepsNear(api, creep, 3f);
                    api.RemoveStatModifiers(unit, "tm_pack");
                    api.AddStatModifier(unit, "MovementSpeed", true,
                        Math.Min(0.5f, 0.06f * (same + 1)) * PassiveScaleOf(creep), "tm_pack");
                    break;
                }
                case CreepPassive.SoulHarvest:
                {
                    api.RemoveStatModifiers(unit, "tm_harvest");
                    api.AddStatModifier(unit, "MaxHp", true,
                        Math.Min(1.5f, 0.02f * (creep.Exposed + 1)) * PassiveScaleOf(creep), "tm_harvest");
                    break;
                }
                case CreepPassive.Moonwell:
                    api.HealUnit(unit, (1.5f + 0.3f * creep.Level) * AuraTick * PassiveScaleOf(creep));
                    break;
                case CreepPassive.Gravemind:
                    api.HealUnit(unit, (1f + 0.2f * creep.Level) * AuraTick * PassiveScaleOf(creep));
                    break;
                case CreepPassive.Nova:
                    api.RemoveStatModifiers(unit, "tm_nova_self");
                    api.AddStatModifier(unit, "MovementSpeed", true, 0.08f * PassiveScaleOf(creep), "tm_nova_self");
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

    private void ClearLockedCreepPassive(IGameAPI api, CreepState creep, CreepPassive passive)
    {
        UnitId unit = creep.Unit;
        switch (passive)
        {
            case CreepPassive.Stampede:
            case CreepPassive.Tailwind:
            {
                string auraSource = "tm_speed_" + passive + "_" + unit.Value;
                ClearCreepAura(api, creep.Owner, unit, 3f, auraSource);
                api.RemoveStatModifiers(unit, auraSource + "_self");
                break;
            }
            case CreepPassive.Banner:
                ClearCreepAura(api, creep.Owner, unit, 3f, "tm_banner_" + unit.Value);
                break;
            case CreepPassive.GateAura:
                api.RemoveStatModifiers(unit, "tm_gate_self");
                ClearCreepAura(api, creep.Owner, unit, 3f, "tm_gate_" + unit.Value);
                break;
            case CreepPassive.SkinShed:
            case CreepPassive.Fade:
                creep.Untargetable = false;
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
            case CreepPassive.Nova:
                api.RemoveStatModifiers(unit, "tm_nova_self");
                break;
            case CreepPassive.Bloodscent:
                api.RemoveStatModifiers(unit, "tm_bloodscent");
                break;
        }
    }

    private void ClearCreepProviderAuras(IGameAPI api, CreepState creep)
    {
        UnitId unit = creep.Unit;
        foreach (CreepPassive passive in PassivesOf(creep))
        {
            switch (passive)
            {
                case CreepPassive.Stampede:
                case CreepPassive.Tailwind:
                {
                    string auraSource = "tm_speed_" + passive + "_" + unit.Value;
                    ClearCreepAura(api, creep.Owner, unit, 3f, auraSource);
                    api.RemoveStatModifiers(unit, auraSource + "_self");
                    break;
                }
                case CreepPassive.Banner:
                    ClearCreepAura(api, creep.Owner, unit, 3f, "tm_banner_" + unit.Value);
                    break;
                case CreepPassive.GateAura:
                    api.RemoveStatModifiers(unit, "tm_gate_self");
                    ClearCreepAura(api, creep.Owner, unit, 3f, "tm_gate_" + unit.Value);
                    break;
                case CreepPassive.Spotter:
                {
                    string source = "tm_spot_" + unit.Value;
                    foreach (SoldierState soldier in _soldiers)
                        api.RemoveStatModifiers(soldier.Unit, source);
                    break;
                }
            }
        }
    }

    private void ClearCreepAura(IGameAPI api, int owner, UnitId provider, float radius, string source)
    {
        foreach (CreepState creep in _creeps)
        {
            UnitId unit = creep.Unit;
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep" || !IsAllied(creep.Owner, owner))
                continue;
            api.RemoveStatModifiers(unit, source);
        }
    }

    private void Aura(IGameAPI api, int owner, UnitId provider, float radius, string stat, bool percent, float value, string source)
    {
        float radiusSq = radius * radius;
        Vector3 center = provider.Position;
        foreach (CreepState creep in _creeps)
        {
            UnitId unit = creep.Unit;
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep" || !IsAllied(creep.Owner, owner))
                continue;
            api.RemoveStatModifiers(unit, source);
            if (Vector3.DistanceSquared(unit.Position, center) <= radiusSq)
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

        ClearCreepProviderAuras(api, creep);
        if (!creep.DroppedLoot)
        {
            creep.DroppedLoot = true;
            RollCreepDrop(api, point, creep.Zone);
        }

        if (!creep.Executing)
        {
            // Ignite spreads a weaker burn to nearby creeps when a burning creep dies.
            if (creep.BurnUntil > now && creep.BurnDps > 0f)
            {
                float spreadDps = Math.Max(1.5f, creep.BurnDps * 0.5f);
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near == unit || near.IsDead || near.GetCustomData("tm_kind") != "creep")
                        continue;
                    if (creep.BurnSource.IsValid && SoldierOf(creep.BurnSource) is { } fireTower)
                    {
                        if (!IsHitTarget(near, fireTower.Owner))
                            continue;
                    }
                    else if (IsAllied(near.Player, creep.Owner))
                    {
                        continue;
                    }
                    CreepState? burned = CreepOf(near);
                    if (burned == null)
                        continue;
                    if (burned.BurnUntil > now && burned.BurnDps > spreadDps)
                        continue;
                    burned.BurnUntil = now + 3f;
                    burned.BurnDps = spreadDps;
                    burned.BurnSource = creep.BurnSource;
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

            float wardScale = PassiveScaleOf(creep);
            if (!creep.GraveWardUsed
                && wardScale > 0.01f
                && api.RandomFloat(0f, 1f) <= Math.Min(1f, wardScale)
                && (HasPassive(creep, CreepPassive.GraveWard) || HasNearbyGraveWard(creep)))
            {
                creep.GraveWardUsed = true;
                Resurrect(api, creep, point);
            }

            foreach (CreepPassive passive in PassivesOf(creep))
            {
                if (!IsPassiveUnlocked(creep.Owner, passive))
                    continue;

                switch (passive)
                {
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
                        api.HealUnit(near, near.MaxHealth * 0.3f * PassiveScaleOf(creep));
                    }
                    break;
                case CreepPassive.Nova:
                    foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                    {
                        if (near.IsDead || near.GetCustomData("tm_kind") != "creep" || !IsAllied(near.Player, creep.Owner))
                            continue;
                        api.RemoveStatModifiers(near, "tm_nova");
                        api.AddStatModifier(near, "MovementSpeed", true, 0.4f * PassiveScaleOf(creep), "tm_nova");
                        if (CreepOf(near) is { } nearCreep)
                            nearCreep.NovaUntil = now + NovaSeconds;
                    }
                    break;
                case CreepPassive.Regrowth:
                case CreepPassive.Fission:
                {
                    float splitScale = PassiveScaleOf(creep);
                    if (!creep.Splitting && splitScale > 0.01f
                        && api.RandomFloat(0f, 1f) <= Math.Min(1f, splitScale))
                    {
                        int pieces = 2 + (int)Math.Floor(Math.Max(0f, splitScale - 1f));
                        Split(api, creep, point, pieces);
                    }
                    break;
                }
                case CreepPassive.SoulHarvest:
                    break;
                }
            }
        }
    }

    private bool HasNearbyGraveWard(CreepState dead)
    {
        Vector3 point = dead.Unit.Position;
        foreach (CreepState other in _creeps)
        {
            if (other == dead || other.Unit.IsDead || !IsAllied(other.Owner, dead.Owner))
                continue;
            if (!HasPassive(other, CreepPassive.GraveWard))
                continue;
            if (Vector3.DistanceSquared(other.Unit.Position, point) > GraveWardRadius * GraveWardRadius)
                continue;
            return true;
        }

        return false;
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
            float parentScale = parent.Unit.Scale;
            api.SetUnitScale(child, parentScale > 0f ? parentScale * 0.7f : 0.7f);
            api.SetUnitCollisionCircle(child, CreepCollisionCircle);
            float childHealth = Math.Clamp(parent.Unit.MaxHealth * 0.5f * PassiveScaleOf(parent), 1f, parent.Unit.MaxHealth);
            api.SetUnitMaxHealth(child, childHealth);
            api.SetUnitHealth(child, childHealth);
            api.SetUnitCustomData(child, "tm_kind", "creep");
            MakeHarmless(api, child);
            api.IssueMoveOrder(child, StepDestination(api, parent.Zone, parent.Waypoint));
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
                Source = parent.Source,
                Splitting = true,
                CreatedAt = now,
                ColorUntil = now + CreepColorSeconds,
                ColorNextAt = now + CreepColorInterval,
            });
        }
    }

    private void Resurrect(IGameAPI api, CreepState parent, Vector3 point)
    {
        bool willSplit = !parent.Splitting
            && (HasPassive(parent, CreepPassive.Regrowth) || HasPassive(parent, CreepPassive.Fission));
        UnitId risen = api.SpawnUnitForPlayer(parent.Unit.TemplateID, new Vector2(point.X, point.Z), CreepOwnerFor(parent.Owner), false, true);
        if (risen.IsDead)
            return;
        float now = api.GameElapsedTime;
        api.SetUnitCollisionCircle(risen, CreepCollisionCircle);
        api.SetUnitColor(risen, SeatColorOf(api, parent.Owner));
        api.SetUnitLevel(risen, Math.Max(1, parent.Level));
        api.SetUnitHealth(risen, Math.Clamp(risen.MaxHealth * 0.5f * PassiveScaleOf(parent), 1f, risen.MaxHealth));
        api.SetUnitCustomData(risen, "tm_kind", "creep");
        _spawnedAs[risen] = risen.TemplateID;
        MakeHarmless(api, risen);
        api.IssueMoveOrder(risen, StepDestination(api, parent.Zone, parent.Waypoint));
        _creeps.Add(new CreepState
        {
            Unit = risen,
            Owner = parent.Owner,
            Zone = parent.Zone,
            Waypoint = parent.Waypoint,
            SoldierIndex = parent.SoldierIndex,
            Army = parent.Army,
            Level = parent.Level,
            Source = parent.Source,
            Splitting = parent.Splitting || willSplit,
            GraveWardUsed = true,
            DroppedLoot = parent.DroppedLoot,
            SecondWindUsed = parent.SecondWindUsed,
            CreatedAt = now,
            ColorUntil = now + CreepColorSeconds,
            ColorNextAt = now + CreepColorInterval,
        });
    }

    private void ClearSoldierAuraProvider(IGameAPI api, SoldierState soldier)
    {
        int id = soldier.Unit.Value;
        foreach (TowerAbility ability in soldier.Def.Abilities)
        {
            string source = "tm_aura_" + ability + "_" + id;
            if (ability == TowerAbility.CinderMark)
            {
                foreach (CreepState creep in _creeps)
                    api.RemoveStatModifiers(creep.Unit, source);
            }
            else if (ability is TowerAbility.Standard or TowerAbility.Cadence or TowerAbility.Ward or TowerAbility.Frenzy)
            {
                foreach (SoldierState ally in _soldiers)
                    api.RemoveStatModifiers(ally.Unit, source);
            }
            else if (ability == TowerAbility.Pierce)
                api.RemoveStatModifiers(soldier.Unit, "tm_pierce_" + id);
            else if (ability == TowerAbility.Drill)
                api.RemoveStatModifiers(soldier.Unit, "tm_drill");
            else if (ability == TowerAbility.Tempo)
                api.RemoveStatModifiers(soldier.Unit, "tm_tempo");
        }
    }

    private void ApplySoldierAura(IGameAPI api, SoldierState soldier)
    {
        foreach (TowerAbility ability in soldier.Def.Abilities)
        {
            string source = "tm_aura_" + ability + "_" + soldier.Unit.Value;
            bool unlocked = IsAbilityUnlocked(soldier.Owner, ability);

            if (ability is TowerAbility.Drill or TowerAbility.Tempo)
            {
                if (!unlocked)
                    api.RemoveStatModifiers(soldier.Unit, ability == TowerAbility.Drill ? "tm_drill" : "tm_tempo");
                continue;
            }

            if (ability == TowerAbility.Pierce)
            {
                string pierceSource = "tm_pierce_" + soldier.Unit.Value;
                api.RemoveStatModifiers(soldier.Unit, pierceSource);
                if (unlocked)
                    api.AddStatModifier(soldier.Unit, "PercentArmorPenetration", false, PierceShare * TowerScaleOf(soldier), pierceSource);
                continue;
            }

            if (ability == TowerAbility.CinderMark)
            {
                float radiusSq = TowerAuraRadius * TowerAuraRadius;
                Vector3 center = soldier.Unit.Position;
                foreach (CreepState creep in _creeps)
                {
                    UnitId unit = creep.Unit;
                    if (unit.IsDead)
                        continue;
                    api.RemoveStatModifiers(unit, source);
                    if (!unlocked || IsAllied(creep.Owner, soldier.Owner))
                        continue;
                    if (Vector3.DistanceSquared(unit.Position, center) > radiusSq)
                        continue;
                    api.AddStatModifier(unit, "Armor", false, -10f * TowerScaleOf(soldier), source);
                }
                continue;
            }

            if (ability is not (TowerAbility.Standard or TowerAbility.Cadence or TowerAbility.Ward or TowerAbility.Frenzy))
                continue;

            float auraSq = TowerAuraRadius * TowerAuraRadius;
            Vector3 auraCenter = soldier.Unit.Position;
            foreach (SoldierState ally in _soldiers)
            {
                UnitId unit = ally.Unit;
                if (unit.IsDead || !ally.Active)
                    continue;
                if (!IsAllied(ally.Owner, soldier.Owner))
                    continue;

                api.RemoveStatModifiers(unit, source);
                if (!unlocked)
                    continue;
                if (Vector3.DistanceSquared(unit.Position, auraCenter) > auraSq)
                    continue;

                switch (ability)
                {
                    case TowerAbility.Standard:
                        api.AddStatModifier(unit, "Attack", true, 0.15f * TowerScaleOf(soldier), source);
                        break;
                    case TowerAbility.Cadence:
                        api.AddStatModifier(unit, "AttackSpeed", true, 0.15f * TowerScaleOf(soldier), source);
                        break;
                    case TowerAbility.Ward:
                        api.AddStatModifier(unit, "FlatMagicPenetration", false, 8f * TowerScaleOf(soldier), source);
                        api.AddStatModifier(unit, "FlatArmorPenetration", false, 2.5f * TowerScaleOf(soldier), source);
                        break;
                    case TowerAbility.Frenzy:
                        api.AddStatModifier(unit, "AttackSpeed", true, 0.3f * TowerScaleOf(soldier), source);
                        break;
                }
            }
        }
    }
}
