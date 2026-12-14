using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private void OnSpellCast(IGameAPI api, UnitId caster, string spellId, Vector3 point, UnitId target)
    {
        if (caster.TemplateID == MapContent.BlueprintBuildingId)
        {
            if (spellId == MapContent.RerollSoldiersAbility)
            {
                HandleSoldierReroll(api, caster);
                return;
            }

            HandleSoldierCard(api, caster, spellId);
            return;
        }

        if (SoldierOf(caster) is { } soldier)
        {
            if (spellId == MapContent.MergeUnitsAbility)
            {
                HandleMergeUnits(api, caster, target);
                return;
            }

            if (spellId == MapContent.SellTowerAbility)
            {
                HandleSellTower(api, caster);
                return;
            }

            if (spellId == MapContent.SwapSoldiersAbility)
            {
                HandleSwapSoldiers(api, caster, target);
                return;
            }

            _ = soldier;
            return;
        }

        if (caster.TemplateID != MapContent.BuilderUnitId)
            return;

        ZoneState? zone = ZoneOfCaster(caster);
        if (zone == null || zone.Eliminated)
            return;

        if (spellId == "ability/buy_food")
        {
            HandleBuyFood(api, caster);
            return;
        }

        if (spellId == MapContent.SpellBookAbility)
        {
            ApplySpellBookState(api, zone, !zone.SpellBookOpen);
            return;
        }

        if (spellId == MapContent.SpellBookCloseAbility)
        {
            ApplySpellBookState(api, zone, false);
            return;
        }

        if (spellId == MapContent.SmiteAbility)
        {
            CastSmite(api, caster, zone, point);
            return;
        }

        CastShrineSpell(api, zone, spellId, point);
    }

    private static void ApplySpellBookState(IGameAPI api, ZoneState zone, bool open)
    {
        UnitId builder = zone.Builder;
        zone.SpellBookOpen = open;
        api.SetUnitCommandsFrozen(builder, open);

        foreach (string spell in MapContent.ShrineSpells)
            api.SetAbilityState(builder, spell, false, !open);

        api.SetAbilityState(builder, MapContent.SmiteAbility, false, open);
        api.SetAbilityState(builder, MapContent.SpellBookAbility, false, false);
        api.SetAbilityState(builder, MapContent.SpellBookCloseAbility, false, !open);
        api.SetAbilityState(builder, MapContent.BuildBlueprintAbility, false, open);
        api.SetAbilityState(builder, "ability/buy_food", false, open);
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
                float damage = 60f + (api.GetUnitSpellPower(zone.Builder) * 30f);
                foreach (UnitId unit in api.GetUnitsInRadius(point, 6f))
                {
                    if (IsHitTarget(unit, zone.Index))
                        api.DealTypedDamage(zone.Builder, unit, damage, "fire");
                }
                api.SpawnVisualEffect("vfx/burst_ember", point, 4f);
                break;
            }
            case "ability/shrine_graveweight":
                foreach (UnitId unit in api.GetUnitsInRadius(point, 6f))
                {
                    if (IsHitTarget(unit, zone.Index))
                        api.AddBuff(unit, "tm_heavy", 8f);
                }
                break;
            case "ability/shrine_sunder":
                foreach (UnitId unit in api.GetUnitsInRadius(point, 6f))
                {
                    if (!IsHitTarget(unit, zone.Index))
                        continue;
                    api.AddBuff(unit, "tm_shred", 8f);
                    api.AddBuff(unit, "tm_dread", 8f);
                }
                break;
            case "ability/shrine_fervor":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 8f))
                {
                    if (unit.IsDead || unit.GetCustomData("tm_kind") != "tower" || !IsAllied(unit.Player, zone.Index))
                        continue;
                    api.AddBuff(unit, "tm_fervor", 8f);
                }
                break;
            }
            case "ability/shrine_chains_of_the_deep":
                foreach (UnitId unit in api.GetUnitsInRadius(point, 3f))
                {
                    if (IsHitTarget(unit, zone.Index))
                        HoldCreep(api, unit, 2.5f);
                }
                break;
            case "ability/shrine_unmake":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 8f))
                {
                    if (!IsHitTarget(unit, zone.Index))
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
                foreach (UnitId unit in api.GetUnitsInRadius(point, 20f))
                {
                    CreepState? creep = CreepOf(unit);
                    if (creep == null || creep.IsBoss || !HasRoad(creep.Zone))
                        continue;
                    int back = Math.Max(0, creep.Waypoint - 4);
                    creep.Waypoint = back;
                    api.TeleportUnit(unit, StepPoint(creep.Zone, back));
                    api.IssueMoveOrder(unit, StepPoint(creep.Zone, back + 1));
                }
                break;
            }
            case "ability/shrine_veil":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 25f))
                {
                    CreepState? creep = CreepOf(unit);
                    if (creep == null || creep.Owner != zone.Index)
                        continue;
                    api.SetUnitInvulnerable(unit, true);
                    creep.VeilUntil = now + 9f;
                }
                break;
            }
            case "ability/shrine_hold_the_gate":
                zone.HoldGateUntil = now + 18f;
                api.SendMessageToPlayer(zone.Index, "Hold the Gate: nothing leaks for eighteen seconds.");
                break;
            case "ability/shrine_spur":
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 20f))
                {
                    CreepState? creep = CreepOf(unit);
                    if (creep == null || creep.Owner != zone.Index)
                        continue;
                    api.AddBuff(unit, "tm_spur", 8f);
                }
                break;
            }
        }
    }

    private void CastSmite(IGameAPI api, UnitId caster, ZoneState zone, Vector3 point)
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

        api.SetAbilityCooldown(caster, MapContent.SmiteAbility, SmiteCooldownSeconds);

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
