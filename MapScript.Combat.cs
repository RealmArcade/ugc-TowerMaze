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
    private const float ProjectileSpacing = 0.12f;
    private const float ProjectileSpeed = 28f;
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
                for (int charge = 0; charge < charges; charge++)
                {
                    Vector3 point = target.Position + new Vector3(
                        api.RandomFloat(-2f, 2f), 0f, api.RandomFloat(-2f, 2f));
                    foreach (UnitId victim in api.GetUnitsInRadius(point, 1.6f))
                    {
                        if (IsEnemyCreep(victim, tower.Owner))
                            api.DealTypedDamage(attacker, victim, Math.Max(4f, victim.MaxHealth * 0.05f), "physical");
                    }
                }
                break;
            }
            case TowerAbility.DeeperCrater:
            {
                float radius = tower.Tier >= 2 ? 4.5f : 3.5f;
                float ratio = tower.Tier >= 2 ? 0.75f : 0.5f;
                foreach (UnitId victim in api.GetUnitsInRadius(target.Position, radius))
                {
                    if (IsEnemyCreep(victim, tower.Owner))
                        api.DealTypedDamage(attacker, victim, Math.Max(6f, victim.MaxHealth * 0.06f), "physical");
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
                        api.StunUnit(target, 1f);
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
                    api.StunUnit(target, tower.Tier >= 2 ? 1.2f : 0.8f);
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
                }
                break;
            }
            case TowerAbility.Hex:
            case TowerAbility.Prism:
            {
                if (api.RandomFloat(0f, 1f) < 0.25f)
                {
                    if (tower.Def.Ability == TowerAbility.Hex)
                    {
                        api.RemoveStatModifiers(target, "tm_hex");
                        api.AddStatModifier(target, "Armor", false, -6f, "tm_hex");
                        if (tower.Tier >= 2)
                        {
                            foreach (UnitId victim in api.GetUnitsInRadius(target.Position, 3f))
                            {
                                if (victim != target && IsEnemyCreep(victim, tower.Owner))
                                {
                                    api.RemoveStatModifiers(victim, "tm_hex");
                                    api.AddStatModifier(victim, "Armor", false, -4f, "tm_hex");
                                }
                            }
                        }
                    }
                    else
                    {
                        StrikeNearby(api, tower, target, tower.Tier >= 2 ? 2 : 1, 0.75f, 8f);
                    }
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
                if (tower.Tier >= 2 && tower.ShotCount % 3 == 0)
                    api.DealTypedDamage(attacker, target, Math.Max(8f, target.Armor * 2f), "physical");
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
        creep.Hits++;
        float now = api.GameElapsedTime;

        switch (creep.Def.Passive)
        {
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
                api.HealUnit(unit, damage * 0.1f * missing * 3f);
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
                api.HealUnit(unit, Math.Min(damage * 0.4f, 2f * (now - creep.CreatedAt) * 0.1f));
                break;
            case CreepPassive.BarkSkin:
                api.HealUnit(unit, Math.Min(damage * 0.5f, 4f + (creep.Hits * 1.5f)));
                break;
            case CreepPassive.Camouflage:
                api.HealUnit(unit, damage * 0.2f);
                break;
            case CreepPassive.Spellshield:
                api.HealUnit(unit, damage * 0.15f);
                break;
            case CreepPassive.GateAura:
                api.HealUnit(unit, damage * 0.2f);
                break;
            case CreepPassive.MendOthers:
                api.HealUnit(unit, damage * 0.25f);
                break;
            case CreepPassive.Bloodscent:
                api.RemoveStatModifiers(unit, "tm_bloodscent");
                api.AddStatModifier(unit, "MovementSpeed", true, Math.Min(0.4f, 0.03f * creep.Hits), "tm_bloodscent");
                break;
            case CreepPassive.Attunement:
                api.RemoveStatModifiers(unit, "tm_attune");
                api.AddStatModifier(unit, "Armor", false, Math.Min(30f, 2f * creep.Hits), "tm_attune");
                api.AddStatModifier(unit, "MaxHp", true, Math.Min(0.6f, 0.03f * creep.Hits), "tm_attune");
                break;
        }
    }

    private void ApplyCreepPassive(IGameAPI api, CreepState creep, float now)
    {
        UnitId unit = creep.Unit;
        float tick = now;

        if (creep.BurnUntil > tick && creep.BurnDps > 0f)
            api.DealDamage(unit, unit, creep.BurnDps * 0.5f);

        if (creep.PoisonStacks > 0)
            api.DealDamage(unit, unit, creep.PoisonStacks * 0.8f);

        if (creep.PassiveTimer > now - 0.5f)
            return;
        creep.PassiveTimer = now;

        switch (creep.Def.Passive)
        {
            case CreepPassive.Stampede:
            case CreepPassive.Tailwind:
                Aura(api, unit, 3f, "MovementSpeed", true, 0.12f, "tm_speed_" + unit.Value);
                break;
            case CreepPassive.WarDrum:
                AuraHeal(api, unit, 3f, 3f + creep.Level);
                break;
            case CreepPassive.Sanctuary:
                AuraHeal(api, unit, 3f, 4f + creep.Level);
                break;
            case CreepPassive.Banner:
                Aura(api, unit, 3f, "MaxHp", true, 0.1f, "tm_banner_" + unit.Value);
                break;
            case CreepPassive.GateAura:
                Aura(api, unit, 3f, "MagicResistance", false, 8f, "tm_gate_" + unit.Value);
                break;
            case CreepPassive.SkinShed:
            case CreepPassive.Fade:
            {
                int cycle = creep.Def.Passive == CreepPassive.Fade ? 4 : 7;
                float phase = (tick % cycle);
                bool hidden = phase < 1.2f;
                if (hidden != creep.Warded)
                {
                    creep.Warded = hidden;
                    api.SetUnitInvulnerable(unit, hidden);
                }
                break;
            }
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
            if (unit.GetCustomData("tm_kind") != "creep")
                continue;
            if (unit.TemplateID == creep.Unit.TemplateID)
                count++;
        }
        return count;
    }

    private void Aura(IGameAPI api, UnitId provider, float radius, string stat, bool percent, float value, string source)
    {
        foreach (UnitId unit in api.GetUnitsInRadius(provider.Position, radius))
        {
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep")
                continue;
            api.RemoveStatModifiers(unit, source);
            api.AddStatModifier(unit, stat, percent, value, source);
        }
    }

    private void AuraHeal(IGameAPI api, UnitId provider, float radius, float amount)
    {
        foreach (UnitId unit in api.GetUnitsInRadius(provider.Position, radius))
        {
            if (unit.IsDead || unit.GetCustomData("tm_kind") != "creep")
                continue;
            api.HealUnit(unit, amount * 0.5f);
        }
    }

    private void OnCreepDied(IGameAPI api, CreepState creep)
    {
        UnitId unit = creep.Unit;
        Vector3 point = unit.Position;

        switch (creep.Def.Passive)
        {
            case CreepPassive.Moonwell:
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near.IsDead || near.GetCustomData("tm_kind") != "creep")
                        continue;
                    api.SetUnitHealth(near, near.MaxHealth);
                }
                break;
            case CreepPassive.Gravemind:
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near.IsDead || near.GetCustomData("tm_kind") != "creep")
                        continue;
                    api.HealUnit(near, near.MaxHealth * 0.3f);
                }
                break;
            case CreepPassive.Nova:
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    if (near.IsDead || near.GetCustomData("tm_kind") != "creep")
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
                foreach (UnitId near in api.GetUnitsInRadius(point, 3f))
                {
                    CreepState? other = CreepOf(near);
                    if (other == null || other.Unit == unit)
                        continue;
                    if (other.Def.Passive == CreepPassive.SoulHarvest)
                        other.Exposed++;
                }
                break;
        }

    }

    private void Split(IGameAPI api, CreepState parent, Vector3 point, int pieces)
    {
        for (int piece = 0; piece < pieces; piece++)
        {
            Vector3 offset = point + new Vector3(api.RandomFloat(-1.5f, 1.5f), 0f, api.RandomFloat(-1.5f, 1.5f));
            UnitId child = api.SpawnUnitForPlayer(parent.Unit.TemplateID, new Vector2(offset.X, offset.Z), CreepOwnerFor(parent.Owner), false, true);
            if (child.IsDead)
                continue;
            api.SetUnitColor(child, api.GetPlayerColor(parent.Owner));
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
                CreatedAt = api.GameElapsedTime,
            });
        }
    }

    private void Resurrect(IGameAPI api, CreepState parent, Vector3 point)
    {
        UnitId risen = api.SpawnUnitForPlayer(parent.Unit.TemplateID, new Vector2(point.X, point.Z), CreepOwnerFor(parent.Owner), false, true);
        if (risen.IsDead)
            return;
        api.SetUnitColor(risen, api.GetPlayerColor(parent.Owner));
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
            CreatedAt = api.GameElapsedTime,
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
