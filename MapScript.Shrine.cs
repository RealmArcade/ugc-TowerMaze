using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// The shrine sits on the builder avatar as a spell book. Its ten spells share one mana bar, and its
/// reach is the anti-kingmaking rule: defence lands in your own or an ally's zone, offence only in the
/// zone of the opponent you are pointed at.
/// </summary>
public partial class MapScript
{
    private void OnSpellCast(IGameAPI api, UnitId caster, string spellId, Vector3 point)
    {
        if (caster.HasCustomData("tm_platform"))
        {
            switch (spellId)
            {
                case "ability/draft_tower_1": HandleTowerCard(api, caster, 0); return;
                case "ability/draft_tower_2": HandleTowerCard(api, caster, 1); return;
                case "ability/draft_tower_3": HandleTowerCard(api, caster, 2); return;
                case "ability/draft_reroll": HandleTowerReroll(api, caster); return;
            }
            return;
        }

        if (TowerOf(caster) is { } tower)
        {
            switch (spellId)
            {
                case "ability/draft_creep_1": HandleCreepCard(api, caster, 0); return;
                case "ability/draft_creep_2": HandleCreepCard(api, caster, 1); return;
                case "ability/draft_creep_3": HandleCreepCard(api, caster, 2); return;
                case "ability/draft_creep_reroll": HandleCreepReroll(api, caster); return;
                case "ability/buy_star": HandleBuyStar(api, caster); return;
                case "ability/buy_xp": HandleBuyXp(api, caster); return;
            }
            return;
        }

        if (caster.TemplateID != "unit/builder_avatar")
            return;

        ZoneState? zone = ZoneOfCaster(caster);
        if (zone == null || zone.Eliminated)
            return;

        if (spellId == "ability/buy_food")
        {
            HandleBuyFood(api, caster);
            return;
        }

        if (spellId == "ability/shrine_smite")
        {
            CastSmite(api, zone, point);
            return;
        }

        CastShrineSpell(api, zone, spellId, point);
    }

    private void CastShrineSpell(IGameAPI api, ZoneState zone, string spellId, Vector3 point)
    {
        int zoneHere = ZoneAt(point);
        ZoneState? here = zoneHere >= 0 ? ZoneByZone(zoneHere) : null;

        bool offence = spellId is "ability/shrine_spur" or "ability/shrine_veil";
        if (offence)
        {
            int target = PickTargetZone(zone);
            if (here == null || target < 0 || here.Zone != target)
            {
                api.SendMessageToPlayer(zone.Index, "That spell only reaches your assigned opponent's zone.");
                return;
            }
        }
        else
        {
            if (here == null || here.Team != zone.Team)
            {
                api.SendMessageToPlayer(zone.Index, "That spell only lands in your own or an ally's zone.");
                return;
            }
        }

        if (point.X == 0f && point.Z == 0f)
            point = zone.Builder.IsDead ? Vector3.Zero : zone.Builder.Position;

        float now = api.GameElapsedTime;

        switch (spellId)
        {
            case "ability/shrine_emberfall":
            {
                float damage = 30f + (api.GetUnitSpellPower(zone.Builder) * 20f);
                foreach (UnitId unit in api.GetUnitsInRadius(point, 5f))
                {
                    if (IsEnemyCreep(unit, zone.Index))
                        api.DealTypedDamage(zone.Builder, unit, damage, "fire");
                }
                api.SpawnVisualEffect("vfx/burst_ember", point, 4f);
                break;
            }
            case "ability/shrine_graveweight":
                foreach (UnitId unit in api.GetUnitsInRadius(point, 6f))
                {
                    if (IsEnemyCreep(unit, zone.Index))
                        api.AddBuff(unit, "tm_heavy", 6f);
                }
                break;
            case "ability/shrine_sunder":
                foreach (UnitId unit in api.GetUnitsInRadius(point, 5f))
                {
                    if (!IsEnemyCreep(unit, zone.Index))
                        continue;
                    api.AddBuff(unit, "tm_shred", 6f);
                    api.AddBuff(unit, "tm_dread", 6f);
                }
                break;
            case "ability/shrine_fervor":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 7f))
                {
                    if (unit.IsDead || unit.GetCustomData("tm_kind") != "tower" || !IsAllied(unit.Player, zone.Index))
                        continue;
                    api.AddBuff(unit, "tm_fervor", 6f);
                }
                break;
            }
            case "ability/shrine_chains_of_the_deep":
                foreach (UnitId unit in api.GetUnitsInRadius(point, 3f))
                {
                    if (IsEnemyCreep(unit, zone.Index))
                        api.StunUnit(unit, 2.5f);
                }
                break;
            case "ability/shrine_unmake":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 5f))
                {
                    if (unit.IsDead)
                        continue;
                    api.RemoveBuff(unit, "tm_banner");
                    api.RemoveBuff(unit, "tm_heavy");
                    api.RemoveBuff(unit, "tm_slow");
                    api.SetUnitInvulnerable(unit, false);
                }
                break;
            }
            case "ability/shrine_lengthen_the_road":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 14f))
                {
                    CreepState? creep = CreepOf(unit);
                    if (creep == null || creep.IsBoss)
                        continue;
                    int back = Math.Max(1, creep.Waypoint - 2);
                    creep.Waypoint = back;
                    api.TeleportUnit(unit, RoadPoint(creep.Zone, back));
                    api.IssueMoveOrder(unit, RoadPoint(creep.Zone, Math.Min(RoadLocal.Length - 1, back + 1)));
                }
                break;
            }
            case "ability/shrine_veil":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 20f))
                {
                    CreepState? creep = CreepOf(unit);
                    if (creep == null || creep.Owner != zone.Index)
                        continue;
                    api.SetUnitInvulnerable(unit, true);
                    creep.VeilUntil = now + 6f;
                }
                break;
            }
            case "ability/shrine_hold_the_gate":
                zone.HoldGateUntil = now + 10f;
                api.SendMessageToPlayer(zone.Index, "Hold the Gate: nothing leaks for ten seconds.");
                break;
            case "ability/shrine_spur":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 20f))
                {
                    CreepState? creep = CreepOf(unit);
                    if (creep == null || creep.Owner != zone.Index)
                        continue;
                    api.AddBuff(unit, "tm_spur", 6f);
                }
                zone.SpurUntil = now + 6f;
                break;
            }
        }
    }

    private void CastSmite(IGameAPI api, ZoneState zone, Vector3 point)
    {
        UnitId target = UnitId.Invalid;
        float best = float.MaxValue;
        foreach (UnitId copy in _boss.Copies)
        {
            if (copy.IsDead)
                continue;
            float distance = Vector3.Distance(copy.Position, point);
            if (distance < best)
            {
                best = distance;
                target = copy;
            }
        }

        if (target == UnitId.Invalid || !_boss.Alive || best > 12f)
        {
            api.SendMessageToPlayer(zone.Index, "Smite needs a boss in reach.");
            return;
        }

        // Smite is an execution: it only pays out if the blow finishes the shared pool.
        if (_boss.Pool <= _boss.PoolMax * 0.15f)
        {
            DamageBoss(api, target, zone.Builder, _boss.Pool);
            api.SpawnVisualEffect("vfx/burst_holy", target.Position, 3f);
            api.SendMessageToPlayer(zone.Index, "Smite lands: the boss is erased.");
        }
        else
        {
            api.SendMessageToPlayer(zone.Index, "Smite does nothing: the boss is not in execute range.");
        }
    }
}
