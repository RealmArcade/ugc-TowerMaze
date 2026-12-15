using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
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

        HideCards(api, unit, MapContent.SoldierCards);
        api.SetAbilityState(unit, AbilityIds.RerollTowers, false, true);
        api.SetAbilityState(unit, AbilityIds.BuildBlueprint, false, true);

        ShuffleSoldierDeck(api);
        blueprint.Deck.AddRange(_soldierDeck);
        ShuffleSoldierDeck(api);
        RevealSoldierGroup(api, blueprint, DraftOptionCount);
        return blueprint;
    }

    private void OnBlueprintCreated(IGameAPI api, UnitId unit)
    {
        if (unit.TemplateID == BuildingIds.Blueprint)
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

    private void RaiseSoldier(IGameAPI api, UnitId unit, SoldierState soldier)
    {
        soldier.Active = true;

        api.SetUnitHideHealthAndManaBars(unit, false);
        api.SetUnitCustomData(unit, "tm_kind", "tower");
        api.SetUnitScale(unit, TowerScale);
        api.EnableUnitAutoCombat(unit, false);
        api.SetUnitCommandsFrozen(unit, true);
        api.IssueHoldPositionOrder(unit);
        api.SetUnitLevel(unit, 1);
        api.SetUnitExperience(unit, 0);
        ApplyInventorySlots(api, soldier);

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

    private void ShuffleSoldierDeck(IGameAPI api)
    {
        api.Shuffle(_soldierDeck);
    }

    private void RevealSoldierGroup(IGameAPI api, BlueprintState blueprint, int count)
    {
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        blueprint.Options.Clear();
        AddSoldierOptions(api, blueprint, zone, count);
    }

    private void AddSoldierOptions(IGameAPI api, BlueprintState blueprint, ZoneState zone, int count)
    {
        for (int taken = 0; taken < count && blueprint.Cursor < blueprint.Deck.Count; taken++)
            blueprint.Options.Add(blueprint.Deck[blueprint.Cursor++]);

        for (int index = 0; index < MapContent.SoldierCards.Length; index++)
            api.SetAbilityState(blueprint.Unit, MapContent.SoldierCards[index], false, !blueprint.Options.Contains(index));

        api.SetAbilityState(blueprint.Unit, AbilityIds.RerollTowers, false, blueprint.Cursor >= blueprint.Deck.Count);
        api.SetAbilityCosts(blueprint.Unit, AbilityIds.RerollTowers,
            new[] { (int)AbilityResource.Wood }, new[] { RerollWoodCost(blueprint) });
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

        line.Append(" - food ").Append(FreeFood(api, zone.Index))
            .Append(", gold ").Append((int)api.GetPlayer(zone.Index).Gold)
            .Append(" (a tower costs ").Append((int)TowerGoldPrice).Append("), traits ");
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

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Gold < TowerGoldPrice)
        {
            api.SendMessageToPlayer(zone.Index, def.Name + " costs " + (int)TowerGoldPrice
                + " gold. You have " + (int)player.Gold + ".");
            return;
        }

        Vector2 pad = new(blueprintUnit.Position.X, blueprintUnit.Position.Z);
        bool hadPreview = blueprint.Preview.IsValid && !blueprint.Preview.IsDead;

        UnitId unit = api.SpawnUnitForPlayer(def.UnitId, pad, zone.Index, false, false);
        if (!unit.IsValid || unit.IsDead)
        {
            api.SendMessageToPlayer(zone.Index, "That soldier could not be raised here.");
            return;
        }

        blueprint.Options.Clear();
        blueprint.SoldierIndex = soldierIndex;
        api.AdjustPlayerGold(zone.Index, -TowerGoldPrice);

        _blueprints.Remove(blueprint);
        HideCards(api, blueprintUnit, MapContent.SoldierCards);
        api.DestroyUnit(blueprintUnit, false, false);

        var soldier = new SoldierState
        {
            Unit = unit,
            Owner = zone.Index,
            Def = def,
            Pad = pad,
            PaidGold = TowerGoldPrice,
            HadPreview = hadPreview,
        };
        _soldiers.Add(soldier);
        _spawnedAs[unit] = def.UnitId;

        zone.Traits[(int)def.Faction]++;
        zone.SoldiersBuilt++;

        api.SetUnitColor(unit, zone.Color);
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());
        api.SetUnitCustomData(unit, "tm_army", zone.Index.ToString());
        api.SetUnitCustomData(unit, "tm_soldier", soldierIndex.ToString());
        api.SetUnitOverheadBadge(unit, 1, zone.Color);
        api.CreateFloatingText(def.Name, unit.Position + new Vector3(0f, 3f, 0f), zone.Color, 1.5f);
        api.SendMessageToPlayer(zone.Index, def.Name + " (" + def.Faction + ") raised for " + (int)TowerGoldPrice
            + " gold: " + def.Passive + ", and " + def.Ability + " once " + def.Tier1 + ".");

        RaiseSoldier(api, unit, soldier);
    }

    private void HandleSoldierReroll(IGameAPI api, UnitId blueprintUnit)
    {
        BlueprintState? blueprint = BlueprintOf(blueprintUnit);
        if (blueprint == null || blueprint.Cursor >= blueprint.Deck.Count)
            return;
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        PlayerId player = api.GetPlayer(zone.Index);
        float cost = RerollWoodCost(blueprint);
        if (player.Wood < cost)
        {
            api.SendMessageToPlayer(zone.Index, "A reroll costs " + (int)cost + " wood. You have " + (int)player.Wood + ".");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -cost);
        blueprint.Rerolls++;
        AddSoldierOptions(api, blueprint, zone, DraftOptionCount);
    }

    // Rerolls grow by 5 wood on each use of the same blueprint.
    private static float RerollWoodCost(BlueprintState blueprint) =>
        RerollWoodBaseCost + (RerollWoodStep * blueprint.Rerolls);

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
            api.SetAbilityCooldown(caster, AbilityIds.SwapTowers, remaining);
            api.SendMessageToPlayer(zone.Index, "Soldier swap is recharging: " + (int)MathF.Ceiling(remaining) + "s.");
            return;
        }

        SoldierState? other = target != UnitId.Invalid ? SoldierOf(target) : null;
        if (other == null || other == source || !other.Active || other.Unit.IsDead || other.Owner != source.Owner)
        {
            api.SendMessageToPlayer(zone.Index, "Point at another of your finished soldiers to swap places with it.");
            return;
        }

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Wood < SwapWoodCost)
        {
            api.SendMessageToPlayer(zone.Index, "A swap costs " + (int)SwapWoodCost + " wood. You have " + (int)player.Wood + ".");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -SwapWoodCost);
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
            api.SetAbilityCooldown(soldier.Unit, AbilityIds.SwapTowers, SwapCooldownSeconds);
        }

        api.SendMessageToPlayer(zone.Index, source.Def.Name + " and " + other.Def.Name + " swapped places.");
    }

    private void ShowPreview(IGameAPI api, SoldierState soldier, ZoneState zone, ZoneState enemy)
    {
        zone.TargetZone = enemy;

        if (zone.Preview.IsValid && !zone.Preview.IsDead && zone.Preview.GetCustomData("tm_kind") == "preview")
            api.DestroyUnit(zone.Preview, false, false);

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

        if (preview.GetCustomData("tm_kind") != "preview")
        {
            zone.Preview = UnitId.Invalid;
            return;
        }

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

            // The entity id may have been handed to a tower or a creep after the preview died.
            if (preview.GetCustomData("tm_kind") != "preview")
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

        if (tier == soldier.RecipeTier)
            return;

        soldier.RecipeTier = tier;

        if (tier > 0)
        {
            api.CreateFloatingText(soldier.Def.Name + " ON", soldier.Unit.Position + new Vector3(0f, 4f, 0f), new Vector3(0.4f, 1f, 0.4f), 2f);
            api.SendMessageToPlayer(zone.Index, soldier.Def.Name + " unlocked tier " + tier + " (" + soldier.Def.Ability + ").");
        }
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
