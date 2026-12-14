using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private int DrawFrom(List<int> deck, bool[] drafted)
    {
        IGameAPI api = _api!;
        while (deck.Count > 0)
        {
            int index = api.RandomInt(0, deck.Count - 1);
            int value = deck[index];
            deck.RemoveAt(index);
            if (!drafted[value])
                return value;
        }

        return -1;
    }

    private BlueprintState? EnsureBlueprint(IGameAPI api, UnitId unit)
    {
        if (BlueprintOf(unit) is { } existing)
            return existing;

        ZoneState? zone = ZoneByIndex(unit.Player);
        if (zone == null || zone.Eliminated)
        {
            api.DestroyUnit(unit, false, false);
            return null;
        }

        if (!TrySnapToBuildSpot(api, zone, unit, out _))
        {
            api.SendMessageToPlayer(zone.Index, "Every build spot in your maze is taken.");
            api.DestroyUnit(unit, false, false);
            return null;
        }

        if (!OnBuildableGround(api, unit.Position))
        {
            api.SendMessageToPlayer(zone.Index, "Soldiers only stand on a buildable platform.");
            api.DestroyUnit(unit, false, false);
            return null;
        }

        var blueprint = new BlueprintState { Unit = unit, Owner = zone.Index };
        _blueprints.Add(blueprint);

        if (api.GetPlayer(zone.Index).IsComputer)
            _diagAiBuilds++;
        else
            _diagHumanBuilds++;

        api.SetUnitCustomData(unit, "tm_kind", "blueprint");
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());
        api.SetUnitInvulnerable(unit, true);
        api.EnableUnitAutoCombat(unit, false);
        api.SetUnitHideHealthAndManaBars(unit, true);

        api.StartUnitConstruction(unit, BlueprintBuildSeconds);
        api.SetUnitConstructionCeiling(unit, 0f);

        HideCards(api, unit, MapContent.SoldierCards);
        api.SetAbilityState(unit, MapContent.RerollSoldiersAbility, false, true);
        api.SetAbilityState(unit, "ability/buy_star", false, true);
        api.SetAbilityState(unit, MapContent.BuildBlueprintAbility, false, true);

        RollSoldierOptions(api, blueprint, DraftOptionCount);
        return blueprint;
    }

    private void OnBlueprintCreated(IGameAPI api, UnitId unit)
    {
        if (unit.TemplateID == MapContent.BlueprintBuildingId)
            EnsureBlueprint(api, unit);
    }

    private void OnSoldierSiteFinished(IGameAPI api, UnitId unit)
    {
        if (unit.GetCustomData("tm_kind") is not "soldier_site")
            return;

        if (SoldierOf(unit) is not { } soldier)
            return;

        RaiseSoldier(api, unit, soldier);
    }

    // Puts a soldier unit into play: it holds its ground, carries its badge and settles into its tier. Drafting raises a
    // freshly spawned unit straight through here, since RevealBuildingSite only ever raises buildings.
    private void RaiseSoldier(IGameAPI api, UnitId unit, SoldierState soldier)
    {
        soldier.Active = true;

        api.SetUnitHideHealthAndManaBars(unit, false);
        api.SetUnitCustomData(unit, "tm_kind", "tower");
        api.SetUnitScale(unit, TowerScale);
        api.EnableUnitAutoCombat(unit, false);
        api.SetUnitPlayerOrdersLocked(unit, true);
        api.IssueHoldPositionOrder(unit);
        api.SetAbilityState(unit, "ability/buy_star", false, false);

        soldier.SwingTimer = SoldierSettleSeconds;

        if (ZoneByIndex(soldier.Owner) is { } zone)
        {
            RecomputeTier(api, zone, soldier);

            if (zone.TargetZone is { } enemy)
            {
                ShowPreview(api, soldier, zone, enemy);
            }
        }
    }

    private void RollSoldierOptions(IGameAPI api, BlueprintState blueprint, int count)
    {
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        for (int drawn = 0; drawn < count && blueprint.Options.Count < MaxDraftOptions; drawn++)
        {
            int soldier = DrawFrom(zone.SoldierDeck, zone.DraftedSoldiers);
            if (soldier < 0)
            {
                Array.Clear(zone.DraftedSoldiers, 0, zone.DraftedSoldiers.Length);
                for (int index = 0; index < MapContent.Soldiers.Length; index++)
                    zone.SoldierDeck.Add(index);
                api.Shuffle(zone.SoldierDeck);
                soldier = DrawFrom(zone.SoldierDeck, zone.DraftedSoldiers);
                if (soldier < 0)
                    break;
            }

            blueprint.Options.Add(soldier);
            zone.DraftedSoldiers[soldier] = true;
        }

        for (int index = 0; index < MapContent.SoldierCards.Length; index++)
            api.SetAbilityState(blueprint.Unit, MapContent.SoldierCards[index], false, !blueprint.Options.Contains(index));

        api.SetAbilityState(blueprint.Unit, MapContent.RerollSoldiersAbility, false, blueprint.Options.Count >= MaxDraftOptions);
        if (blueprint.Options.Count > 0)
            SendSoldierDraftMessage(api, zone, blueprint);
    }

    private static void HideCards(IGameAPI api, UnitId unit, string[] cards)
    {
        foreach (string card in cards)
            api.SetAbilityState(unit, card, false, true);
    }

    private BlueprintState? BlueprintOf(UnitId unit)
    {
        for (int index = _blueprints.Count - 1; index >= 0; index--)
        {
            if (_blueprints[index].Unit.IsDead)
            {
                _blueprints.RemoveAt(index);
                continue;
            }

            if (_blueprints[index].Unit == unit)
                return _blueprints[index];
        }

        return null;
    }

    private void SendSoldierDraftMessage(IGameAPI api, ZoneState zone, BlueprintState blueprint)
    {
        var line = new StringBuilder("Draft: ");
        for (int card = 0; card < blueprint.Options.Count; card++)
        {
            if (card > 0)
                line.Append(", ");
            SoldierDef def = MapContent.Soldiers[blueprint.Options[card]];
            line.Append(def.Name).Append(" (").Append(def.Faction).Append(')');
        }

        line.Append(" - food ").Append(FreeFood(api, zone.Index)).Append(", traits ");
        line.Append(zone.Traits[(int)Faction.Orc]).Append(" Orc / ")
            .Append(zone.Traits[(int)Faction.Human]).Append(" Human / ")
            .Append(zone.Traits[(int)Faction.Elf]).Append(" Elf / ")
            .Append(zone.Traits[(int)Faction.Demon]).Append(" Demon");
        api.SendMessageToPlayer(zone.Index, line.ToString());
    }

    private void HandleSoldierCard(IGameAPI api, UnitId blueprintUnit, string spellId)
    {
        BlueprintState? blueprint = BlueprintOf(blueprintUnit);
        if (blueprint == null || blueprint.Options.Count == 0)
            return;
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        int soldierIndex = MapContent.SoldierIndexFromCard(spellId);
        if (soldierIndex < 0 || !blueprint.Offers(soldierIndex))
            return;

        SoldierDef def = MapContent.Soldiers[soldierIndex];

        for (int index = 0; index < blueprint.Options.Count; index++)
        {
            int option = blueprint.Options[index];
            if (option == soldierIndex)
                continue;
            zone.DraftedSoldiers[option] = false;
            zone.SoldierDeck.Add(option);
        }

        blueprint.Options.Clear();
        blueprint.SoldierIndex = soldierIndex;
        api.Shuffle(zone.SoldierDeck);

        Vector2 pad = new(blueprintUnit.Position.X, blueprintUnit.Position.Z);
        bool hadPreview = blueprint.Preview.IsValid && !blueprint.Preview.IsDead;

        UnitId unit = api.SpawnUnitForPlayer(def.UnitId, pad, zone.Index, false, true);
        if (!unit.IsValid || unit.IsDead)
        {
            api.SendMessageToPlayer(zone.Index, "That soldier could not be raised here.");
            return;
        }

        _blueprints.Remove(blueprint);
        HideCards(api, blueprintUnit, MapContent.SoldierCards);
        api.DestroyUnit(blueprintUnit, false, false);

        var soldier = new SoldierState
        {
            Unit = unit,
            Owner = zone.Index,
            Def = def,
            Pad = pad,
            Stars = 1,
            Level = 1,
            HadPreview = hadPreview,
            CritChance = Math.Clamp(api.GetUnitTypeStat(def.UnitId, "CritChance"), 0f, 1f),
            CritMultiplier = Math.Max(1f, api.GetUnitTypeStat(def.UnitId, "CritMultiplier")),
        };
        _soldiers.Add(soldier);
        _spawnedAs[unit] = def.UnitId;

        zone.Traits[(int)def.Faction]++;

        api.SetUnitColor(unit, zone.Color);
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());
        api.SetUnitCustomData(unit, "tm_army", zone.Index.ToString());
        api.SetUnitCustomData(unit, "tm_soldier", soldierIndex.ToString());
        api.SetUnitOverheadBadge(unit, 1, zone.Color);
        api.CreateFloatingText(def.Name, unit.Position + new Vector3(0f, 3f, 0f), zone.Color, 1.5f);
        api.SendMessageToPlayer(zone.Index, def.Name + " (" + def.Faction + ") raised: " + def.Passive + ", and " + def.Ability + " once " + def.Tier1 + ".");

        RaiseSoldier(api, unit, soldier);
    }

    private static float RerollCost(ZoneState zone)
    {
        return RerollGoldCost * MathF.Pow(RerollCostGrowth, zone.RerollPurchases);
    }

    private void SpendReroll(IGameAPI api, ZoneState zone)
    {
        api.AdjustPlayerGold(zone.Index, -RerollCost(zone));
        zone.RerollPurchases++;
    }

    private void HandleSoldierReroll(IGameAPI api, UnitId blueprintUnit)
    {
        BlueprintState? blueprint = BlueprintOf(blueprintUnit);
        if (blueprint == null || blueprint.Options.Count >= MaxDraftOptions)
            return;
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        float cost = RerollCost(zone);
        if (api.GetPlayer(zone.Index).Gold < cost)
        {
            api.SendMessageToPlayer(zone.Index, "A reroll costs " + (int)cost + " gold.");
            return;
        }

        SpendReroll(api, zone);
        RollSoldierOptions(api, blueprint, DraftOptionCount);
    }

    private void HandleSwapSoldiers(IGameAPI api, UnitId caster, UnitId target)
    {
        SoldierState? source = SoldierOf(caster);
        if (source == null)
            return;

        ZoneState? zone = ZoneByIndex(source.Owner);
        if (zone == null || zone.Eliminated)
            return;

        if (!source.Active)
        {
            api.SendMessageToPlayer(zone.Index, "Only a finished soldier can swap places.");
            return;
        }

        float now = api.GameElapsedTime;
        float remaining = zone.SwapReadyAt - now;
        if (remaining > 0f)
        {
            api.SetAbilityCooldown(caster, MapContent.SwapSoldiersAbility, remaining);
            api.SendMessageToPlayer(zone.Index, "Soldier swap is recharging: " + (int)MathF.Ceiling(remaining) + "s.");
            return;
        }

        SoldierState? other = target != UnitId.Invalid ? SoldierOf(target) : null;
        if (other == null || other == source || !other.Active || other.Unit.IsDead || other.Owner != source.Owner)
        {
            api.SendMessageToPlayer(zone.Index, "Point at another of your finished soldiers to swap places with it.");
            return;
        }

        api.SwapUnitPositions(source.Unit, other.Unit);

        api.IssueHoldPositionOrder(source.Unit);
        api.IssueHoldPositionOrder(other.Unit);
        source.Pad = new Vector2(source.Unit.Position.X, source.Unit.Position.Z);
        other.Pad = new Vector2(other.Unit.Position.X, other.Unit.Position.Z);

        zone.SwapReadyAt = now + SwapCooldownSeconds;
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner != source.Owner || soldier.Unit.IsDead)
                continue;
            api.SetAbilityCooldown(soldier.Unit, MapContent.SwapSoldiersAbility, SwapCooldownSeconds);
        }

        api.SendMessageToPlayer(zone.Index, source.Def.Name + " and " + other.Def.Name + " swapped places.");
    }

    private void ShowPreview(IGameAPI api, SoldierState soldier, ZoneState zone, ZoneState enemy)
    {
        zone.TargetZone = enemy;

        UnitId preview = SpawnPreview(api, zone, soldier.Def, soldier.Pad);
        if (preview.IsValid && !preview.IsDead)
            zone.Preview = preview;

        StartPreviewLap(api, zone, soldier, enemy);
    }

    private void StartPreviewLap(IGameAPI api, ZoneState zone, SoldierState soldier, ZoneState enemy)
    {
        _ = enemy;
        if (soldier.SentPreview)
            return;

        UnitId preview = zone.Preview;
        if (!preview.IsValid || preview.IsDead)
            return;

        ZoneRoad road = _roads[zone.Zone];
        if (road.Steps.Length == 0)
            return;

        int step = Math.Min(PreviewSteps, road.Steps.Length - 1);
        soldier.SentPreview = true;
        api.IssueMoveOrder(preview, StepPoint(zone.Zone, step));
        _previewReturnAt[preview] = api.GameElapsedTime + PreviewLapSeconds;
    }

    private void UpdatePreviews(IGameAPI api)
    {
        if (_previewReturnAt.Count == 0)
            return;

        var due = new List<UnitId>();
        foreach (KeyValuePair<UnitId, float> entry in _previewReturnAt)
        {
            if (entry.Key.IsDead || api.GameElapsedTime >= entry.Value)
                due.Add(entry.Key);
        }

        foreach (UnitId preview in due)
        {
            _previewReturnAt.Remove(preview);
            if (preview.IsDead)
                continue;

            SoldierState? soldier = PreviewOwnerOf(preview);
            if (soldier == null)
            {
                api.DestroyUnit(preview, false, false);
                continue;
            }

            api.IssueMoveOrder(preview, new Vector3(soldier.Pad.X, 0f, soldier.Pad.Y));
        }
    }

    private SoldierState? PreviewOwnerOf(UnitId unit)
    {
        for (int index = 0; index < _soldiers.Count; index++)
        {
            SoldierState soldier = _soldiers[index];
            if (ZoneByIndex(soldier.Owner) is { } zone && zone.Preview == unit)
                return soldier;
        }

        return null;
    }

    private UnitId SpawnPreview(IGameAPI api, ZoneState zone, SoldierDef def, Vector2 spot)
    {
        UnitId preview = api.SpawnUnitForPlayer(def.UnitId, spot, zone.Index, false, true);
        if (!preview.IsValid || preview.IsDead)
            return UnitId.Invalid;

        _spawnedAs[preview] = def.UnitId;
        api.SetUnitColor(preview, zone.Color);
        api.SetUnitCustomData(preview, "tm_kind", "preview");
        api.SetUnitCustomData(preview, "tm_owner", zone.Index.ToString());
        api.SetUnitInvulnerable(preview, true);
        api.EnableUnitAutoCombat(preview, false);
        api.SetUnitHideHealthAndManaBars(preview, true);

        foreach (string card in api.GetUnitTypeAbilities(def.UnitId))
            api.SetAbilityState(preview, card, true, true);

        return preview;
    }

    private void RecomputeTier(IGameAPI api, ZoneState zone, SoldierState soldier)
    {
        int tier = 0;
        if (soldier.Def.Tier2.MetBy(zone.Traits))
            tier = 2;
        else if (soldier.Def.Tier1.MetBy(zone.Traits))
            tier = 1;

        if (tier == soldier.Tier)
            return;

        soldier.Tier = tier;
        ApplySignature(api, soldier);

        if (tier > 0)
        {
            api.CreateFloatingText(soldier.Def.Name + " ON", soldier.Unit.Position + new Vector3(0f, 4f, 0f), new Vector3(0.4f, 1f, 0.4f), 2f);
            api.SendMessageToPlayer(zone.Index, soldier.Def.Name + " unlocked tier " + tier + " (" + soldier.Def.Ability + ").");
        }
    }

    private void ApplySignature(IGameAPI api, SoldierState soldier)
    {
        bool on = soldier.Tier > 0;
        if (!soldier.Unit.IsDead)
            SetSignature(api, soldier.Unit, on);

        int soldierIndex = MapContent.SoldierIndex(soldier.Def.Slug);
        for (int index = 0; index < _creeps.Count; index++)
        {
            CreepState creep = _creeps[index];
            if (creep.SoldierIndex != soldierIndex || creep.Army != soldier.Owner || creep.Unit.IsDead)
                continue;
            SetSignature(api, creep.Unit, on);
        }
    }

    private static void SetSignature(IGameAPI api, UnitId unit, bool on)
    {
        if (on)
            api.AddStatModifier(unit, MapContent.AbilityStatSource, false, 1f, MapContent.AbilityStatSource);
        else
            api.RemoveStatModifiers(unit, MapContent.AbilityStatSource);
    }

    private void RecomputeAllTiers(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            foreach (SoldierState soldier in _soldiers)
            {
                if (soldier.Owner == zone.Index && soldier.Active)
                    RecomputeTier(api, zone, soldier);
            }
        }
    }

    private ZoneState? ZoneOfCaster(UnitId caster)
    {
        if (caster.GetCustomData("tm_owner") is not { } ownerText)
            return null;
        return ZoneByIndex(int.Parse(ownerText));
    }
}
