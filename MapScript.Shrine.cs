using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const float EmberSeconds = 3f;
    private const float EmberTickSeconds = 0.5f;
    private const float EmberRadius = 6f;
    private const float EmberTickDamage = 10f;
    private const float EmberTickSpellPower = 5f;
    private const float VeilSeconds = 9f;
    private const float SpurSeconds = 8f;

    private static readonly string[] UnmakeBuffs = { "tm_heavy", "tm_shred", "tm_dread", "tm_spur" };

    private sealed class EmberZone
    {
        public Vector3 Point;
        public float Until;
        public float NextTick;
        public UnitId Caster = UnitId.Invalid;
        public int Owner;
        public float DamagePerTick;
    }

    private readonly List<EmberZone> _emberZones = new();

    private void OnSpellCast(IGameAPI api, UnitId caster, string spellId, Vector3 point, UnitId target)
    {
        if (caster.TemplateID == BuildingIds.Blueprint)
        {
            if (spellId == AbilityIds.RerollTowers)
            {
                HandleSoldierReroll(api, caster);
                return;
            }

            HandleSoldierCard(api, caster, spellId);
            return;
        }

        if (SoldierOf(caster) is { } soldier)
        {
            if (spellId == AbilityIds.MergeUnits)
            {
                HandleMergeUnits(api, caster, target);
                return;
            }

            if (spellId == AbilityIds.SellTower)
            {
                HandleSellTower(api, caster);
                return;
            }

            if (spellId == AbilityIds.SwapTowers)
            {
                HandleSwapSoldiers(api, caster, target);
                return;
            }

            _ = soldier;
            return;
        }

        if (caster.TemplateID != UnitIds.BuilderAvatar)
            return;

        ZoneState? zone = ZoneOfCaster(caster);
        if (zone == null || zone.Eliminated)
            return;

        if (spellId == AbilityIds.BuyFood)
        {
            HandleBuyFood(api, caster);
            return;
        }

        if (spellId == AbilityIds.PurchaseRandomItem)
        {
            HandlePurchaseRandomItem(api, caster);
            return;
        }

        if (spellId == AbilityIds.RerollItem)
        {
            HandleRerollItem(api, caster, api.GetSpellTargetInventorySlot(caster));
            return;
        }

        if (spellId == AbilityIds.SpellBook)
        {
            ApplySpellBookState(api, zone, !zone.SpellBookOpen);
            return;
        }

        if (spellId == AbilityIds.SpellBookClose)
        {
            ApplySpellBookState(api, zone, false);
            return;
        }

        if (spellId == AbilityIds.ShrineSmite)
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
        api.SetUnitStandardCommandsHidden(builder, open);

        foreach (string spell in MapContent.ShrineSpells)
            api.SetAbilityState(builder, spell, false, !open);

        api.SetAbilityState(builder, AbilityIds.ShrineSmite, false, open);
        api.SetAbilityState(builder, AbilityIds.SpellBook, false, open);
        api.SetAbilityState(builder, AbilityIds.SpellBookClose, false, !open);
        api.SetAbilityState(builder, AbilityIds.BuildBlueprint, false, open);
        api.SetAbilityState(builder, AbilityIds.BuyFood, AtMaxFood(api, zone.Index), open);
        api.SetAbilityState(builder, AbilityIds.RerollItem, false, open);
        bool purchaseFull = BuilderInventoryFull(api, builder);
        zone.PurchaseFull = purchaseFull;
        api.SetAbilityState(builder, AbilityIds.PurchaseRandomItem, purchaseFull, open);
    }

    private void CastShrineSpell(IGameAPI api, ZoneState zone, string spellId, Vector3 point)
    {
        int zoneHere = ZoneAt(point);
        ZoneState? here = zoneHere >= 0 ? ZoneByZone(zoneHere) : null;

        bool offence = spellId is AbilityIds.ShrineSpur or AbilityIds.ShrineVeil;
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
            case AbilityIds.ShrineEmberfall:
            {
                _emberZones.Add(new EmberZone
                {
                    Point = point,
                    Until = now + EmberSeconds,
                    NextTick = now,
                    Caster = zone.Builder,
                    Owner = zone.Index,
                    DamagePerTick = EmberTickDamage + (api.GetUnitSpellPower(zone.Builder) * EmberTickSpellPower),
                });
                api.SpawnVisualEffect("vfx/burst_ember", point, 4f);
                break;
            }
            case AbilityIds.ShrineGraveweight:
                foreach (UnitId unit in api.GetUnitsInRadius(point, 6f))
                {
                    if (IsHitTarget(unit, zone.Index))
                        api.AddBuff(unit, "tm_heavy", 8f);
                }
                break;
            case AbilityIds.ShrineSunder:
                foreach (UnitId unit in api.GetUnitsInRadius(point, 6f))
                {
                    if (!IsHitTarget(unit, zone.Index))
                        continue;
                    api.AddBuff(unit, "tm_shred", 8f);
                    api.AddBuff(unit, "tm_dread", 8f);
                }
                break;
            case AbilityIds.ShrineFervor:
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 8f))
                {
                    if (unit.IsDead || unit.GetCustomData("tm_kind") != "tower" || !IsAllied(unit.Player, zone.Index))
                        continue;
                    api.AddBuff(unit, "tm_fervor", 8f);
                }
                break;
            }
            case AbilityIds.ShrineChainsOfTheDeep:
                foreach (UnitId unit in api.GetUnitsInRadius(point, 3f))
                {
                    if (IsHitTarget(unit, zone.Index))
                        HoldCreep(api, unit, 2.5f);
                }
                break;
            case AbilityIds.ShrineUnmake:
            {
                foreach (UnitId unit in api.GetUnitsInRadius(point, 8f))
                {
                    if (!IsEnemyCreep(unit, zone.Index))
                        continue;
                    foreach (string buff in UnmakeBuffs)
                        api.RemoveBuff(unit, buff);
                    api.SetUnitInvulnerable(unit, false);
                    CreepState? creep = CreepOf(unit);
                    if (creep == null)
                        continue;
                    creep.VeilUntil = 0f;
                    creep.ShieldPool = 0f;
                    EndUntargetableWindow(creep, now);
                }
                break;
            }
            case AbilityIds.ShrineLengthenTheRoad:
            {
                foreach (CreepState creep in _creeps)
                {
                    if (creep.Unit.IsDead || creep.IsBoss || creep.Zone != here.Zone || !HasRoad(creep.Zone))
                        continue;
                    int back = Math.Max(0, creep.Waypoint - 4);
                    creep.Waypoint = back;
                    api.TeleportUnit(creep.Unit, StepPoint(creep.Zone, back));
                    api.IssueMoveOrder(creep.Unit, StepPoint(creep.Zone, back + 1));
                }
                break;
            }
            case AbilityIds.ShrineVeil:
            {
                foreach (CreepState creep in _creeps)
                {
                    if (creep.Unit.IsDead || creep.Owner != zone.Index || creep.Zone != here.Zone)
                        continue;
                    api.SetUnitInvulnerable(creep.Unit, true);
                    creep.VeilUntil = now + VeilSeconds;
                }
                break;
            }
            case AbilityIds.ShrineHoldTheGate:
                zone.HoldGateUntil = now + 18f;
                api.SendMessageToPlayer(zone.Index, "Hold the Gate: nothing leaks for eighteen seconds.");
                break;
            case AbilityIds.ShrineSpur:
            {
                foreach (CreepState creep in _creeps)
                {
                    if (creep.Unit.IsDead || creep.Owner != zone.Index || creep.Zone != here.Zone)
                        continue;
                    api.AddBuff(creep.Unit, "tm_spur", SpurSeconds);
                }
                break;
            }
        }
    }

    private void UpdateEmberZones(IGameAPI api)
    {
        if (_emberZones.Count == 0)
            return;

        float now = api.GameElapsedTime;
        for (int index = _emberZones.Count - 1; index >= 0; index--)
        {
            EmberZone ember = _emberZones[index];
            if (now >= ember.Until)
            {
                _emberZones.RemoveAt(index);
                continue;
            }

            if (now < ember.NextTick)
                continue;

            ember.NextTick = now + EmberTickSeconds;
            if (ember.Caster.IsDead)
                continue;

            foreach (UnitId unit in api.GetUnitsInRadius(ember.Point, EmberRadius))
            {
                if (IsHitTarget(unit, ember.Owner))
                    TypedDamage(api, ember.Caster, unit, ember.DamagePerTick, "magic");
            }
        }
    }

    private void EndUntargetableWindow(CreepState creep, float now)
    {
        creep.Untargetable = false;
        foreach (CreepPassive passive in PassivesOf(creep))
        {
            if (passive is not (CreepPassive.SkinShed or CreepPassive.Fade))
                continue;

            float cycle = UntargetableCycleOf(creep, passive);
            float phase = PositiveMod(now + creep.CycleOffset, cycle);
            if (phase < UntargetableSeconds)
                creep.CycleOffset += (UntargetableSeconds - phase) + 0.01f;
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

        api.SetAbilityCooldown(caster, AbilityIds.ShrineSmite, SmiteCooldownSeconds);

        if (_boss.Pool <= _boss.PoolMax * BossExecuteShare)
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
