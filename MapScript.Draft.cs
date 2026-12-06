using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>Drafting: a blueprint draws the towers it may become, and a tower draws the creep that switches it on.</summary>
public partial class MapScript
{
    private int DrawFrom(List<int> deck, bool[] drafted)
    {
        IGameAPI api = _api!;
        while (deck.Count > 0)
        {
            // RandomInt is inclusive of both ends, so the last entry is Count - 1; asking for Count draws one past
            // the deck and faults the script for the rest of the match.
            int index = api.RandomInt(0, deck.Count - 1);
            int value = deck[index];
            deck.RemoveAt(index);
            if (!drafted[value])
                return value;
        }

        return -1;
    }

    /// <summary>
    /// A blueprint is the tower's footing. It stands as a building site held at no progress, which is what draws it as
    /// the engine's dark silhouette instead of a finished building, and the three towers it offers are drawn at once.
    /// Everything else it needs is set up here too, so a site created a tick before or after the placement is announced
    /// still ends up with exactly one roll.
    /// </summary>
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

        // A footing snaps onto the centre of the build spot it was raised nearest to, so towers sit dead centre on the
        // terrain's authored platforms instead of wherever the click landed.
        if (!TrySnapToBuildSpot(api, zone, unit, out _))
        {
            api.SendMessageToPlayer(zone.Index, "Every build spot in your maze is taken.");
            api.DestroyUnit(unit, false, false);
            return null;
        }

        // The spot itself has to sit on ground the terrain marks buildable, which catches a spot list that drifted
        // away from the terrain it was authored against.
        if (!OnBuildableGround(api, unit.Position))
        {
            api.SendMessageToPlayer(zone.Index, "Towers only stand on a buildable platform.");
            api.DestroyUnit(unit, false, false);
            return null;
        }

        // The engine refuses a placement at the cap, and it counts no site as a building yet, so the food the footing
        // holds is taken off the cap here and handed back when the finished tower starts to count. Whether a point was
        // actually taken is remembered, so a footing raised with nothing to take gives nothing back.
        var blueprint = new BlueprintState { Unit = unit, Owner = zone.Index, FoodReserved = ReserveFood(api, zone.Index) };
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

        // Held at no progress, so the footing wears the silhouette of something not yet raised and can never complete
        // before the player has chosen what it becomes.
        api.StartUnitConstruction(unit, BlueprintBuildSeconds);
        api.SetUnitConstructionCeiling(unit, 0f);

        HideCards(api, unit, MapContent.TowerCards);
        HideCards(api, unit, MapContent.CreepCards);
        api.SetAbilityState(unit, MapContent.RerollTowersAbility, false, true);
        api.SetAbilityState(unit, MapContent.RerollCreepsAbility, false, true);
        api.SetAbilityState(unit, "ability/buy_star", false, true);
        api.SetAbilityState(unit, "ability/buy_xp", false, true);

        RollTowerOptions(api, blueprint, DraftOptionCount);
        return blueprint;
    }

    private void OnBlueprintCreated(IGameAPI api, UnitId unit)
    {
        if (unit.TemplateID == MapContent.BlueprintBuildingId)
            EnsureBlueprint(api, unit);
    }

    /// <summary>
    /// The tower's site has finished, which only happens once its creep has been chosen and the map released it. That is
    /// the moment the dark silhouette comes off and the tower starts acting as the building it now is.
    /// </summary>
    private void OnTowerSiteFinished(IGameAPI api, UnitId unit)
    {
        if (unit.GetCustomData("tm_kind") is not "tower_site")
            return;

        TowerState? tower = TowerOf(unit);
        if (tower == null || !tower.Active)
            return;

        api.SetUnitHideHealthAndManaBars(unit, false);
        api.EnableUnitAutoCombat(unit, true);
        api.SetUnitCustomData(unit, "tm_kind", "tower");

        // The tower is a building now and the engine counts its food, so the footing's reservation is handed back — but
        // only for a footing the engine placed. A computer's footing is spawned outside the population count, so its
        // reservation is the whole price of the tower and handing it back made every bot tower free.
        if (!api.GetPlayer(tower.Owner).IsComputer)
            ReleaseFood(api, tower.Owner, tower.FoodReserved);
        api.SetAbilityState(unit, "ability/buy_star", false, false);
        api.SetAbilityState(unit, "ability/buy_xp", false, false);

        if (ZoneByIndex(tower.Owner) is { } zone)
        {
            RecomputeTier(api, zone, tower);

            // The swap card is one clock per seat, so a tower finished while that clock runs joins the wait instead of
            // arriving with a ready card that would let the seat swap twice out of one cooldown.
            float remaining = zone.SwapReadyAt - api.GameElapsedTime;
            if (remaining > 0f)
                api.SetAbilityCooldown(unit, MapContent.SwapTowersAbility, remaining);
        }
    }

    /// <summary>Draws up to <paramref name="count"/> more towers for one blueprint and shows exactly the ones it holds.</summary>
    private void RollTowerOptions(IGameAPI api, BlueprintState blueprint, int count)
    {
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        for (int drawn = 0; drawn < count && blueprint.Options.Count < MaxDraftOptions; drawn++)
        {
            int tower = DrawFrom(zone.TowerDeck, zone.DraftedTowers);
            if (tower < 0)
                break;
            blueprint.Options.Add(tower);
        }

        for (int index = 0; index < MapContent.TowerCards.Length; index++)
            api.SetAbilityState(blueprint.Unit, MapContent.TowerCards[index], false, !blueprint.Options.Contains(index));

        api.SetAbilityState(blueprint.Unit, MapContent.RerollTowersAbility, false, blueprint.Options.Count >= MaxDraftOptions);
        PublishOffer(api, blueprint.Unit, blueprint.Options, MapContent.TowerCards);

        if (blueprint.Options.Count > 0)
            SendTowerDraftMessage(api, zone, blueprint);
    }

    /// <summary>Draws up to <paramref name="count"/> more creeps for one tower and shows exactly the ones it holds.</summary>
    private void RollCreepOptions(IGameAPI api, TowerState tower, int count)
    {
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        for (int drawn = 0; drawn < count && tower.CreepOffer.Count < MaxDraftOptions; drawn++)
        {
            int creep = DrawFrom(zone.CreepDeck, zone.DraftedCreeps);
            if (creep < 0)
                break;
            tower.CreepOffer.Add(creep);
        }

        for (int index = 0; index < MapContent.CreepCards.Length; index++)
            api.SetAbilityState(tower.Unit, MapContent.CreepCards[index], false, !tower.CreepOffer.Contains(index));

        api.SetAbilityState(tower.Unit, MapContent.RerollCreepsAbility, false, tower.CreepOffer.Count >= MaxDraftOptions);
        PublishOffer(api, tower.Unit, tower.CreepOffer, MapContent.CreepCards);

        if (tower.CreepOffer.Count > 0)
            SendCreepDraftMessage(api, zone, tower);
    }

    private static void HideCards(IGameAPI api, UnitId unit, string[] cards)
    {
        foreach (string card in cards)
            api.SetAbilityState(unit, card, false, true);
    }

    private BlueprintState? BlueprintOf(UnitId unit)
    {
        // A blueprint that was destroyed without ever being drafted is dropped here, so a reused unit id is never
        // matched to the roll of a footing that no longer stands.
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

    private void SendTowerDraftMessage(IGameAPI api, ZoneState zone, BlueprintState blueprint)
    {
        var line = new StringBuilder("Tower draft: ");
        for (int card = 0; card < blueprint.Options.Count; card++)
        {
            if (card > 0)
                line.Append(", ");
            line.Append(MapContent.Towers[blueprint.Options[card]].Name);
        }

        line.Append(" (food ").Append(FreeFood(api, zone.Index)).Append(')');
        api.SendMessageToPlayer(zone.Index, line.ToString());
    }

    private void SendCreepDraftMessage(IGameAPI api, ZoneState zone, TowerState tower)
    {
        var line = new StringBuilder(tower.Def.Name).Append(" draft: ");
        for (int card = 0; card < tower.CreepOffer.Count; card++)
        {
            if (card > 0)
                line.Append(", ");
            CreepDef creep = MapContent.Creeps[tower.CreepOffer[card]];
            line.Append(creep.Name).Append(" (").Append(creep.Faction).Append(')');
        }

        api.SendMessageToPlayer(zone.Index, line.ToString());
    }

    private void HandleTowerCard(IGameAPI api, UnitId blueprintUnit, string spellId)
    {
        BlueprintState? blueprint = BlueprintOf(blueprintUnit);
        if (blueprint == null || blueprint.Options.Count == 0)
            return;
        ZoneState? zone = ZoneByIndex(blueprint.Owner);
        if (zone == null)
            return;

        int towerIndex = MapContent.TowerIndexFromCard(spellId);
        if (towerIndex < 0 || !blueprint.Options.Contains(towerIndex))
            return;

        TowerDef def = MapContent.Towers[towerIndex];

        // The site has to accept the tower before the draft is spent. Paying the offer out first meant a reveal the engine
        // refused still refunded the other two towers to the deck and cleared the options, leaving a blueprint that could
        // never offer anything while it held its food and its pad, and three towers lost for a tower nobody raised.
        if (!api.RevealBuildingSite(blueprintUnit, def.BuildingId, TowerBuildSeconds))
        {
            api.SendMessageToPlayer(zone.Index, "That tower could not be raised here.");
            return;
        }

        // The towers this blueprint did not raise go back into the deck, so another footing can still draw them.
        foreach (int option in blueprint.Options)
        {
            if (option != towerIndex)
                zone.TowerDeck.Add(option);
        }

        blueprint.Options.Clear();
        api.Shuffle(zone.TowerDeck);

        // The site now stands as the tower and keeps its dark silhouette: it is still held at no progress until the
        // creep that switches it on has been chosen.
        _blueprints.Remove(blueprint);
        HideCards(api, blueprintUnit, MapContent.TowerCards);
        HideCards(api, blueprintUnit, MapContent.CreepCards);
        api.SetAbilityState(blueprintUnit, MapContent.RerollTowersAbility, false, true);
        api.SetAbilityState(blueprintUnit, MapContent.RerollCreepsAbility, false, true);
        api.SetAbilityState(blueprintUnit, "ability/buy_star", false, true);
        api.SetAbilityState(blueprintUnit, "ability/buy_xp", false, true);
        api.SetAbilityState(blueprintUnit, def.AbilityId, true, false);
        api.SetUnitName(blueprintUnit, def.Name);
        api.SetUnitCustomData(blueprintUnit, "tm_kind", "tower_site");

        var tower = new TowerState
        {
            Unit = blueprintUnit,
            Owner = zone.Index,
            Def = def,
            Stars = 1,
            Level = 1,
            // The tower's own crit stats, which is the number Fortune feeds and the crit abilities read. The type
            // declares them, so the map carries no second copy of the figure.
            CritChance = Math.Clamp(api.GetUnitTypeStat(def.BuildingId, "CritChance"), 0f, 1f),
            CritMultiplier = Math.Max(1f, api.GetUnitTypeStat(def.BuildingId, "CritMultiplier")),
            FoodReserved = blueprint.FoodReserved,
        };
        _towers.Add(tower);
        zone.DraftedTowers[towerIndex] = true;

        RollCreepOptions(api, tower, DraftOptionCount);
        // The seat's resolved colour, not the palette colour of its index: in a lobby where the player picked a colour the
        // two differ, and the badge and the line that names the tower are what the player reads the board by.
        api.SetUnitOverheadBadge(blueprintUnit, 1, zone.Color);
        api.CreateFloatingText(def.Name, blueprintUnit.Position + new Vector3(0f, 3f, 0f), zone.Color, 1.5f);
    }

    /// <summary>
    /// What this seat's next reroll costs: the base price, up by half again for each reroll it has already bought this
    /// match. The price never falls back, so rerolling is a standing spend rather than a flat fee.
    /// </summary>
    private static float RerollCost(ZoneState zone)
    {
        return RerollGoldCost * MathF.Pow(RerollCostGrowth, zone.RerollPurchases);
    }

    /// <summary>Takes one reroll's gold off the seat and makes its next reroll dearer.</summary>
    private void SpendReroll(IGameAPI api, ZoneState zone)
    {
        api.AdjustPlayerGold(zone.Index, -RerollCost(zone));
        zone.RerollPurchases++;
    }

    private void HandleTowerReroll(IGameAPI api, UnitId blueprintUnit)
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
            api.SendMessageToPlayer(zone.Index, "A tower reroll costs " + (int)cost + " gold.");
            return;
        }

        SpendReroll(api, zone);
        RollTowerOptions(api, blueprint, DraftOptionCount);
    }

    private void HandleCreepCard(IGameAPI api, UnitId towerUnit, string spellId)
    {
        TowerState? tower = TowerOf(towerUnit);
        if (tower == null || tower.Active || tower.CreepOffer.Count == 0)
            return;
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        int creepIndex = MapContent.CreepIndexFromCard(spellId);
        if (creepIndex < 0 || !tower.CreepOffer.Contains(creepIndex))
            return;

        BindCreep(api, zone, tower, creepIndex);
    }

    private void HandleCreepReroll(IGameAPI api, UnitId towerUnit)
    {
        TowerState? tower = TowerOf(towerUnit);
        if (tower == null || tower.Active || tower.CreepOffer.Count >= MaxDraftOptions)
            return;
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        float cost = RerollCost(zone);
        if (api.GetPlayer(zone.Index).Gold < cost)
        {
            api.SendMessageToPlayer(zone.Index, "A creep reroll costs " + (int)cost + " gold.");
            return;
        }

        SpendReroll(api, zone);
        RollCreepOptions(api, tower, DraftOptionCount);
    }

    /// <summary>
    /// Exchanges the place of the tower the card was cast from with the seat's finished tower the player pointed at.
    /// The seat's swap clock starts on the cast, and every tower it owns carries the cooldown, so one card cast puts the
    /// card on hold across the whole maze rather than on the tower that spent it.
    /// </summary>
    private void HandleSwapTowers(IGameAPI api, UnitId caster, UnitId target)
    {
        TowerState? source = TowerOf(caster);
        if (source == null)
            return;

        ZoneState? zone = ZoneByIndex(source.Owner);
        if (zone == null || zone.Eliminated)
            return;

        if (!source.Active)
        {
            api.SendMessageToPlayer(zone.Index, "Only a finished tower can swap places.");
            return;
        }

        float now = api.GameElapsedTime;
        float remaining = zone.SwapReadyAt - now;
        if (remaining > 0f)
        {
            api.SetAbilityCooldown(caster, MapContent.SwapTowersAbility, remaining);
            api.SendMessageToPlayer(zone.Index, "Tower swap is recharging: " + (int)MathF.Ceiling(remaining) + "s.");
            return;
        }

        // The engine names the tower the click landed on, so the swap moves exactly the one the player picked rather
        // than whichever tower happened to stand closest to the piece of ground the cursor ray hit.
        TowerState? other = target != UnitId.Invalid ? TowerOf(target) : null;
        if (other == null || other == source || !other.Active || other.Unit.IsDead || other.Owner != source.Owner)
        {
            api.SendMessageToPlayer(zone.Index, "Point at another of your finished towers to swap places with it.");
            return;
        }

        api.SwapUnitPositions(source.Unit, other.Unit);
        zone.SwapReadyAt = now + SwapCooldownSeconds;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner == source.Owner && !tower.Unit.IsDead)
                api.SetAbilityCooldown(tower.Unit, MapContent.SwapTowersAbility, SwapCooldownSeconds);
        }

        api.SendMessageToPlayer(zone.Index, source.Def.Name + " and " + other.Def.Name + " swapped places.");
    }

    private void BindCreep(IGameAPI api, ZoneState zone, TowerState tower, int creepIndex)
    {
        CreepDef creep = MapContent.Creeps[creepIndex];
        tower.CreepIndex = creepIndex;
        tower.Active = true;
        zone.TowersBuilt++;

        foreach (int option in tower.CreepOffer)
        {
            if (option != creepIndex)
                zone.CreepDeck.Add(option);
        }

        tower.CreepOffer.Clear();
        PublishOffer(api, tower.Unit, tower.CreepOffer, MapContent.CreepCards);
        api.Shuffle(zone.CreepDeck);
        zone.DraftedCreeps[creepIndex] = true;
        zone.Traits[(int)creep.Faction]++;

        // The creep's icon sits on the tower and only says which creep this tower sends.
        api.AddItemToUnit(tower.Unit, creep.SigilId);
        api.SetUnitTooltipText(tower.Unit, "Creep", creep.Name + " (" + creep.Faction + ")");

        HideCards(api, tower.Unit, MapContent.CreepCards);
        api.SetAbilityState(tower.Unit, MapContent.RerollCreepsAbility, false, true);

        // Releasing the site finishes the construction it has been held out of, which is what takes the dark silhouette
        // off the tower and hands it to its creep draft.
        api.SetUnitConstructionCeiling(tower.Unit, 1f);
        api.AdvanceUnitConstruction(tower.Unit, TowerBuildSeconds);

        RecomputeTier(api, zone, tower);

        Vector3 point = tower.Unit.Position;
        api.CreateFloatingText(creep.Name, point + new Vector3(0f, 3f, 0f), zone.Color, 1.5f);
        api.SendMessageToPlayer(zone.Index, tower.Def.Name + " now sends " + creep.Name + " (" + creep.Faction + ").");
    }

    private void RecomputeTier(IGameAPI api, ZoneState zone, TowerState tower)
    {
        int tier = 0;
        if (tower.Def.Tier2.MetBy(zone.Traits))
            tier = 2;
        else if (tower.Def.Tier1.MetBy(zone.Traits))
            tier = 1;

        if (tier == tower.Tier)
        {
            if (!tower.Active)
                api.SetAbilityState(tower.Unit, tower.Def.AbilityId, true, false);
            return;
        }

        tower.Tier = tier;
        api.SetAbilityState(tower.Unit, tower.Def.AbilityId, tier == 0, false);
        if (tier > 0)
        {
            api.CreateFloatingText(tower.Def.Name + " ON", tower.Unit.Position + new Vector3(0f, 4f, 0f), new Vector3(0.4f, 1f, 0.4f), 2f);
            api.SendMessageToPlayer(zone.Index, tower.Def.Name + " unlocked tier " + tier + " (" + tower.Def.Ability + ").");
        }
    }

    private void RecomputeAllTiers(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            foreach (TowerState tower in _towers)
            {
                if (tower.Owner == zone.Index && tower.Active)
                    RecomputeTier(api, zone, tower);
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
