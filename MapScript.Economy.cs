using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const string SigilPrefix = "item/sigil_";
    private const string StatItemSourcePrefix = "tm_stat_item_";
    private const string SigilBonusSource = "tm_sigil";
    private const float SigilBonusPercent = 2f;

    private static readonly string[] SigilBonusStats =
    {
        "Strength", "Agility", "Vitality", "Intelligence", "Wisdom", "Fortune"
    };

    private static int FreeFood(IGameAPI api, int playerIndex)
    {
        PlayerId player = api.GetPlayer(playerIndex);
        return Math.Max(0, player.GetMaxPopulation() - player.GetCurrentPopulation());
    }

    // Food stops at the map's cap, so a seat that holds all of it cannot pay for more.
    private static bool AtMaxFood(IGameAPI api, int playerIndex) =>
        api.GetPlayer(playerIndex).GetMaxPopulation() >= MaxFood;

    // The buy food card is hidden while the spell book is open and disabled once the seat holds all the food.
    private static void ApplyFoodAbilityState(IGameAPI api, ZoneState zone, bool bookOpen) =>
        api.SetAbilityState(zone.Builder, AbilityIds.BuyFood, AtMaxFood(api, zone.Index), bookOpen);

    // The price is a chain, so it is walked from the first purchase: each step adds 25, takes a quarter more, and
    // rounds up to the next 50 gold.
    private static float FoodGoldCost(ZoneState zone)
    {
        float cost = FoodGoldBaseCost;
        for (int purchase = 0; purchase < zone.FoodPurchases; purchase++)
        {
            cost = MathF.Ceiling((cost + FoodCostStep) * FoodCostGrow / FoodCostRound) * FoodCostRound;
        }

        return cost;
    }

    // Wood starts at 10 and rises by 10 for each food already bought.
    private static float FoodWoodCost(ZoneState zone) =>
        FoodWoodBaseCost + FoodWoodStep * zone.FoodPurchases;

    private void HandleBuyFood(IGameAPI api, UnitId builder)
    {
        ZoneState? zone = ZoneOfCaster(builder);
        if (zone == null)
            return;

        if (AtMaxFood(api, zone.Index))
        {
            ApplyFoodAbilityState(api, zone, zone.SpellBookOpen);
            api.SendMessageToPlayer(zone.Index, "Food is already at its maximum of " + MaxFood + ".");
            return;
        }

        PlayerId player = api.GetPlayer(zone.Index);
        float goldCost = FoodGoldCost(zone);
        float woodCost = FoodWoodCost(zone);
        if (player.Gold < goldCost || player.Wood < woodCost)
        {
            api.SendMessageToPlayer(zone.Index, "The next food costs " + (int)goldCost + " gold and "
                + (int)woodCost + " wood.");
            return;
        }

        int foodBefore = player.GetMaxPopulation();
        int foodAfter = Math.Min(MaxFood, foodBefore + FoodSupplyPerBuy);

        api.AdjustPlayerGold(zone.Index, -goldCost);
        api.AdjustPlayerWood(zone.Index, -woodCost);
        zone.FoodPurchases++;
        player.SetMaxPopulation(foodAfter);

        // The card states what this player pays for the next food, so it moves with every purchase.
        api.SetAbilityCosts(zone.Builder, AbilityIds.BuyFood,
            new[] { (int)AbilityResource.Gold, (int)AbilityResource.Wood },
            new[] { FoodGoldCost(zone), FoodWoodCost(zone) });
        ApplyFoodAbilityState(api, zone, zone.SpellBookOpen);

        string nextPrice = foodAfter >= MaxFood
            ? " Food is now at its maximum of " + MaxFood + "."
            : " The next costs " + (int)FoodGoldCost(zone) + " gold and "
                + (int)FoodWoodCost(zone) + " wood.";

        api.SendMessageToPlayer(zone.Index, "Bought " + (foodAfter - foodBefore) + " food: "
            + FreeFood(api, zone.Index) + " free of " + foodAfter + "." + nextPrice);
    }

    private static bool BuilderInventoryFull(IGameAPI api, UnitId builder) =>
        api.GetUnitItems(builder).Count >= BuilderInventorySlots;

    private void RefreshPurchaseAbilities(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated || !zone.Builder.IsValid || zone.Builder.IsDead)
                continue;
            RefreshPurchaseAbilityState(api, zone);
        }
    }

    private static void RefreshPurchaseAbilityState(IGameAPI api, ZoneState zone)
    {
        bool full = BuilderInventoryFull(api, zone.Builder);
        if (zone.PurchaseFull == full)
            return;

        zone.PurchaseFull = full;
        api.SetAbilityState(zone.Builder, AbilityIds.PurchaseRandomItem, full, zone.SpellBookOpen);
    }

    // The pool holds every equippable item: the thirty sigils and the thirty RPG stat items.
    private static List<string> PoolItems()
    {
        var items = new List<string>(MapContent.Soldiers.Length + MapContent.StatItems.Length);
        foreach (SoldierDef soldier in MapContent.Soldiers)
            items.Add(SigilPrefix + soldier.Slug);
        foreach (StatItemDef def in MapContent.StatItems)
            items.Add(def.ItemId);
        return items;
    }

    private static string? PickPurchaseItem(IGameAPI api, UnitId builder)
    {
        List<string> options = PoolItems();
        options.RemoveAll(itemId => api.UnitHasItem(builder, itemId));

        if (options.Count == 0)
            return null;

        return options[api.RandomInt(0, options.Count - 1)];
    }

    private static float BlueprintGoldCost(ZoneState zone) =>
        BlueprintGoldBaseCost + BlueprintGoldStep * zone.BlueprintPurchases;

    private static void SetBlueprintCost(IGameAPI api, ZoneState zone)
    {
        if (!zone.Builder.IsValid || zone.Builder.IsDead)
            return;

        api.SetAbilityCosts(zone.Builder, AbilityIds.BuildBlueprint,
            new[] { (int)AbilityResource.Gold },
            new[] { BlueprintGoldCost(zone) });
    }

    // Each purchase raises the next price by 50%, rounded up to the next 50 gold.
    private static float PurchaseItemGoldCost(ZoneState zone)
    {
        float cost = PurchaseRandomItemGoldCost;
        for (int purchase = 0; purchase < zone.ItemPurchases; purchase++)
            cost = MathF.Ceiling(cost * PurchaseItemCostGrow / PurchaseItemCostRound) * PurchaseItemCostRound;

        return cost;
    }

    private void HandlePurchaseRandomItem(IGameAPI api, UnitId builder)
    {
        ZoneState? zone = ZoneOfCaster(builder);
        if (zone == null || zone.Eliminated)
            return;

        if (BuilderInventoryFull(api, builder))
        {
            RefreshPurchaseAbilityState(api, zone);
            api.SendMessageToPlayer(zone.Index, "The builder's inventory is full.");
            return;
        }

        PlayerId player = api.GetPlayer(zone.Index);
        float goldCost = PurchaseItemGoldCost(zone);
        if (player.Gold < goldCost)
        {
            api.SendMessageToPlayer(zone.Index, "An item costs " + (int)goldCost
                + " gold. You have " + (int)player.Gold + ".");
            return;
        }

        string? itemId = PickPurchaseItem(api, builder);
        if (itemId == null)
        {
            api.SendMessageToPlayer(zone.Index, "No random item is left to buy.");
            return;
        }

        // The item is picked up from the ground, not granted directly: a direct grant binds the item to the builder
        // and keeps it from being dropped onto a soldier.
        Vector3 at = builder.Position;
        LootItemId loot = api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), 1, 0f);
        bool picked = loot.IsValid && api.CollectLootItem(loot.Value, builder);
        if (!picked && loot.IsValid && !loot.IsDespawned)
            api.RemoveLootItem(loot.Value);
        if (!picked && !api.UnitHasItem(builder, itemId))
        {
            RefreshPurchaseAbilityState(api, zone);
            api.SendMessageToPlayer(zone.Index, "The builder cannot carry another item.");
            return;
        }

        api.AdjustPlayerGold(zone.Index, -goldCost);
        zone.ItemPurchases++;
        api.SetAbilityCosts(builder, AbilityIds.PurchaseRandomItem,
            new[] { (int)AbilityResource.Gold },
            new[] { PurchaseItemGoldCost(zone) });
        RefreshPurchaseAbilityState(api, zone);
        api.SendMessageToPlayer(zone.Index, "Bought a random item: " + ItemName(itemId) + ".");
    }

    private void HandleMergeUnits(IGameAPI api, UnitId towerUnit, UnitId targetUnit)
    {
        SoldierState? source = SoldierOf(towerUnit);
        if (source == null || !source.Active || source.Unit.IsDead)
            return;

        ZoneState? zone = ZoneByIndex(source.Owner);
        if (zone == null || zone.Eliminated)
            return;

        int level = UnitLevel(source.Unit);
        if (level >= MaxHeroLevel)
        {
            api.SendMessageToPlayer(zone.Index, source.Def.Name + " is already at level " + MaxHeroLevel + ".");
            return;
        }

        SoldierState? target = targetUnit != UnitId.Invalid ? SoldierOf(targetUnit) : null;
        if (target == null || target == source || !target.Active || target.Unit.IsDead || target.Owner != source.Owner)
        {
            api.SendMessageToPlayer(zone.Index, "Point the merge at another of your finished towers.");
            return;
        }

        if (target.Unit.TemplateID != source.Unit.TemplateID)
        {
            api.SendMessageToPlayer(zone.Index, "A merge needs two towers of the same type.");
            return;
        }

        if (UnitLevel(target.Unit) != level)
        {
            api.SendMessageToPlayer(zone.Index, "A merge needs two towers of the same level.");
            return;
        }

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Wood < MergeWoodCost)
        {
            api.SendMessageToPlayer(zone.Index, "A merge costs " + (int)MergeWoodCost + " wood. You have " + (int)player.Wood + ".");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -MergeWoodCost);

        Vector3 at = target.Unit.Position;

        var inherited = new List<(string ItemId, int Charges)>();
        foreach (string itemId in api.GetUnitItems(target.Unit))
            inherited.Add((itemId, Math.Max(1, api.GetUnitItemCharges(target.Unit, itemId))));

        ClearSoldierAuraProvider(api, target);
        api.KillUnit(target.Unit, false, false);
        _soldiers.Remove(target);
        RefreshOwnerAbilityStates(api, source.Owner);

        source.PaidGold += target.PaidGold;
        source.Towers += target.Towers;
        int mergedLevel = Math.Min(MaxHeroLevel, level * MergeLevelFactor);
        api.SetUnitLevel(source.Unit, mergedLevel);
        api.SetUnitExperience(source.Unit, 0);
        api.SetUnitOverheadBadge(source.Unit, mergedLevel, zone.Color);
        ApplyInventorySlots(api, source);
        TransferMergeItems(api, source.Unit, inherited);

        api.SpawnVisualEffect("vfx/cast_draft", at, 3f);
        api.CreateFloatingText("Level " + mergedLevel,
            source.Unit.Position + new Vector3(0f, 3.5f, 0f), new Vector3(1f, 0.9f, 0.4f), 1.5f);
        api.SendMessageToPlayer(zone.Index, source.Def.Name + " consumed " + target.Def.Name + ": level "
            + mergedLevel + " and freed 1 food.");
    }

    private static void ApplyInventorySlots(IGameAPI api, SoldierState soldier) =>
        api.SetUnitInventorySlots(soldier.Unit, InventorySlotsForLevel(UnitLevel(soldier.Unit)));

    private static void TransferMergeItems(IGameAPI api, UnitId source, List<(string ItemId, int Charges)> items)
    {
        if (items.Count == 0)
            return;

        Vector3 at = source.Position;
        foreach ((string itemId, int charges) in items)
        {
            if (IsSigil(itemId) && FirstSigilOf(source) != null)
            {
                api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), charges, 0f);
                continue;
            }

            LootItemId loot = api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), charges, 0f);
            if (loot.IsValid && !loot.IsDespawned)
                api.CollectLootItem(loot.Value, source);
        }
    }

    private static int InventorySlotsForLevel(int level)
    {
        if (level == 1)
        {
            return 0;
        }

        if (level >= MaxHeroLevel)
        {
            return 3;
        }

        return 1;
    }


    // A level 1 tower has zero unlocked slots, so any item put on it is sent back to the builder at once.
    private void ReturnLockedTowerItems(IGameAPI api, SoldierState soldier)
    {
        if (UnitLevel(soldier.Unit) > 1 || soldier.Unit.GetItems().Count == 0)
            return;

        var items = new List<string>(soldier.Unit.GetItems());
        foreach (string itemId in items)
        {
            int charges = Math.Max(1, api.GetUnitItemCharges(soldier.Unit, itemId));
            if (!api.RemoveItemFromUnit(soldier.Unit, itemId))
                continue;

            if (ZoneByIndex(soldier.Owner) is { } zone && zone.Builder.IsValid && !zone.Builder.IsDead)
            {
                Vector3 at = zone.Builder.Position;
                LootItemId loot = api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), charges, 0f);
                if (loot.IsValid)
                    api.CollectLootItem(loot.Value, zone.Builder);
            }

            api.SendMessageToPlayer(soldier.Owner, "A level 1 tower cannot hold items: " + ItemName(itemId)
                + " went back to the builder.");
        }
    }

    private void HandleSellTower(IGameAPI api, UnitId towerUnit)
    {
        SoldierState? soldier = SoldierOf(towerUnit);
        if (soldier == null || !soldier.Active || soldier.Unit.IsDead)
            return;

        ZoneState? zone = ZoneByIndex(soldier.Owner);
        if (zone == null || zone.Eliminated)
            return;

        int towers = Math.Max(1, soldier.Towers);
        float refund = MathF.Floor(soldier.PaidGold * SellRefundShare);
        int level = UnitLevel(soldier.Unit);
        Vector3 at = soldier.Unit.Position;

        ClearSoldierAuraProvider(api, soldier);
        _soldiers.Remove(soldier);
        api.DestroyUnit(soldier.Unit, false, false);
        RefreshOwnerAbilityStates(api, zone.Index);
        api.AdjustPlayerGold(zone.Index, refund);

        api.SpawnVisualEffect("vfx/cast_draft", at, 3f);
        api.CreateFloatingText("+" + (int)refund + " gold", at + new Vector3(0f, 3.5f, 0f),
            new Vector3(1f, 0.9f, 0.4f), 1.5f);
        api.SendMessageToPlayer(zone.Index, "Sold " + soldier.Def.Name + " (level " + level + ", "
            + towers + (towers == 1 ? " tower" : " towers") + " paid): refunded " + (int)refund
            + " gold and freed 1 food.");
    }

    private void HandleRerollItem(IGameAPI api, UnitId builder, int slotIndex)
    {
        ZoneState? zone = ZoneOfCaster(builder);
        if (zone == null || zone.Eliminated)
            return;

        IReadOnlyList<string> items = api.GetUnitItems(builder);
        if (slotIndex < 0 || slotIndex >= items.Count)
        {
            api.SendMessageToPlayer(zone.Index, "Re-roll Item needs an item in one of the builder's inventory slots.");
            return;
        }

        string currentItem = items[slotIndex];

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Wood < ItemRerollWoodCost)
        {
            api.SendMessageToPlayer(zone.Index, "Re-rolling an item costs " + (int)ItemRerollWoodCost
                + " wood. You have " + (int)player.Wood + ".");
            return;
        }

        List<string> options = PoolItems();
        options.RemoveAll(itemId => itemId == currentItem || api.UnitHasItem(builder, itemId));

        if (options.Count == 0)
        {
            api.SendMessageToPlayer(zone.Index, "No other item is left to roll.");
            return;
        }

        string newItem = options[api.RandomInt(0, options.Count - 1)];
        if (!api.RemoveItemFromUnit(builder, currentItem))
        {
            api.SendMessageToPlayer(zone.Index, "The item could not be re-rolled.");
            return;
        }

        if (!GiveBuilderItem(api, builder, newItem))
        {
            GiveBuilderItem(api, builder, currentItem);
            api.SendMessageToPlayer(zone.Index, "The builder cannot carry another item.");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -ItemRerollWoodCost);
        api.SpawnVisualEffect("vfx/cast_draft", builder.Position, 2f);
        api.SendMessageToPlayer(zone.Index, "Re-rolled " + ItemName(currentItem) + " into "
            + ItemName(newItem) + " for " + (int)ItemRerollWoodCost + " wood.");
    }

    private static bool GiveBuilderItem(IGameAPI api, UnitId builder, string itemId)
    {
        Vector3 at = builder.Position;
        LootItemId loot = api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), 1, 0f);
        bool picked = loot.IsValid && api.CollectLootItem(loot.Value, builder);
        if (!picked && loot.IsValid && !loot.IsDespawned)
            api.RemoveLootItem(loot.Value);
        return picked || api.UnitHasItem(builder, itemId);
    }

    private static bool IsSigil(string itemId) =>
        itemId.StartsWith(SigilPrefix, StringComparison.Ordinal);

    private static string ItemName(string itemId) =>
        MapContent.StatItem(itemId)?.Name ?? SigilName(itemId);

    private static string StatItemSource(string itemId) =>
        StatItemSourcePrefix + itemId;

    private static bool UnitCarries(IReadOnlyList<string> items, string itemId)
    {
        foreach (string held in items)
        {
            if (held == itemId)
                return true;
        }

        return false;
    }

    private void CopyCarrierItemsToClone(IGameAPI api, UnitId clone, SoldierState soldier)
    {
        if (!clone.IsValid || clone.IsDead || !soldier.Unit.IsValid || soldier.Unit.IsDead)
            return;

        int level = UnitLevel(soldier.Unit);
        api.SetUnitInventorySlots(clone, InventorySlotsForLevel(level));
        var carried = new List<string>(api.GetUnitItems(soldier.Unit));
        foreach (string itemId in carried)
        {
            int charges = Math.Max(1, api.GetUnitItemCharges(soldier.Unit, itemId));
            // AddItemToUnitWithCharges binds the copy to the clone (soulbound), so it cannot be dropped on death.
            api.AddItemToUnitWithCharges(clone, itemId, charges);
        }

        foreach (string itemId in carried)
        {
            StatItemDef? def = MapContent.StatItem(itemId);
            if (def == null)
                continue;

            foreach (StatGrant grant in def.Grants)
            {
                if (grant.Stat == "Range")
                    continue;
                api.AddStatModifier(clone, grant.Stat, grant.IsPercentage, grant.Amount, StatItemSource(itemId));
            }
        }

        string? matchingSigil = MatchingSigilForUnit(soldier.Unit.TemplateID);
        if (matchingSigil != null && api.UnitHasItem(clone, matchingSigil))
        {
            foreach (string stat in SigilBonusStats)
                api.AddStatModifier(clone, stat, true, SigilBonusPercent, SigilBonusSource);
        }
    }

    private void UpdateCarrierStatItems(IGameAPI api, UnitId unit)
    {
        if (!unit.IsValid || unit.IsDead)
            return;

        IReadOnlyList<string> carried = api.GetUnitItems(unit);

        if (_appliedStatItems.TryGetValue(unit, out HashSet<string>? applied))
        {
            var stale = new List<string>();
            foreach (string itemId in applied)
            {
                if (!UnitCarries(carried, itemId))
                    stale.Add(itemId);
            }

            foreach (string itemId in stale)
            {
                api.RemoveStatModifiers(unit, StatItemSource(itemId));
                applied.Remove(itemId);
            }

            if (applied.Count == 0)
            {
                _appliedStatItems.Remove(unit);
                applied = null;
            }
        }

        foreach (string itemId in carried)
        {
            StatItemDef? def = MapContent.StatItem(itemId);
            if (def == null)
                continue;

            if (applied == null)
            {
                applied = new HashSet<string>();
                _appliedStatItems[unit] = applied;
            }

            if (!applied.Add(itemId))
                continue;

            foreach (StatGrant grant in def.Grants)
            {
                if (grant.Stat == "Range")
                    continue;
                api.AddStatModifier(unit, grant.Stat, grant.IsPercentage, grant.Amount, StatItemSource(itemId));
            }
        }

        float bonusRange = 0f;
        foreach (string itemId in carried)
        {
            StatItemDef? def = MapContent.StatItem(itemId);
            if (def == null)
                continue;
            foreach (StatGrant grant in def.Grants)
            {
                if (grant.Stat == "Range")
                    bonusRange += grant.Amount;
            }
        }

        ApplyCarrierRange(api, unit, bonusRange);
    }

    private void ApplyCarrierRange(IGameAPI api, UnitId unit, float bonusRange)
    {
        float baseRange = api.GetUnitTypeStat(unit.TemplateID, "Range");
        if (baseRange <= 0f)
            return;

        SoldierState? soldier = SoldierOf(unit);
        float rangeMultiplier = 1f;
        if (soldier != null)
        {
            float rangeLoss = 0f;
            foreach (SoldierState ally in _soldiers)
            {
                if (ally.Unit.IsDead || !ally.Active || !IsAllied(ally.Owner, soldier.Owner))
                    continue;
                if (!SoldierAbilityUnlocked(ally, TowerAbility.Frenzy))
                    continue;
                if (Vector3.DistanceSquared(ally.Unit.Position, soldier.Unit.Position) > TowerAuraRadius * TowerAuraRadius)
                    continue;
                rangeLoss += FrenzyRangeLoss;
            }

            foreach (CreepState creep in _creeps)
            {
                if (creep.Unit.IsDead || IsAllied(creep.Owner, soldier.Owner))
                    continue;
                if (!HasPassive(creep, CreepPassive.Spotter))
                    continue;
                if (Vector3.DistanceSquared(creep.Unit.Position, soldier.Unit.Position) > SpotterRadius * SpotterRadius)
                    continue;
                rangeLoss += SpotterRangeLoss * (creep.SoldierIndex >= 0
                    ? BalanceTuning.PassiveScale(MapContent.Soldiers[creep.SoldierIndex].Slug) : 1f);
            }

            rangeMultiplier = Math.Max(0.1f, 1f - rangeLoss);
        }

        float desired = (baseRange + bonusRange) * rangeMultiplier;
        if (MathF.Abs(unit.Range - desired) > 0.01f)
            api.SetUnitRange(unit, desired);
    }

    private static string? MatchingSigilForUnit(string unitTemplate)
    {
        foreach (SoldierDef soldier in MapContent.Soldiers)
        {
            if (soldier.UnitId == unitTemplate)
                return SigilPrefix + soldier.Slug;
        }

        return null;
    }

    private static string SigilUnitName(string itemId)
    {
        foreach (SoldierDef soldier in MapContent.Soldiers)
        {
            if (itemId == SigilPrefix + soldier.Slug)
                return soldier.Name;
        }

        return "its matching unit";
    }

    private void ReturnSigilToBuilder(IGameAPI api, int ownerIndex, string itemId, int charges)
    {
        ZoneState? zone = ZoneByIndex(ownerIndex);
        if (zone == null || !zone.Builder.IsValid || zone.Builder.IsDead)
            return;

        Vector3 at = zone.Builder.Position;
        LootItemId loot = api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), charges, ItemLifetimeSeconds);
        if (loot.IsValid && !loot.IsDespawned)
            api.CollectLootItem(loot.Value, zone.Builder);
    }

    private void RejectSigil(IGameAPI api, SoldierState soldier, string itemId)
    {
        int charges = Math.Max(1, api.GetUnitItemCharges(soldier.Unit, itemId));
        if (!api.RemoveItemFromUnit(soldier.Unit, itemId))
            return;

        ReturnSigilToBuilder(api, soldier.Owner, itemId, charges);
        api.SendMessageToPlayer(soldier.Owner, "The " + SigilName(itemId) + " only fits "
            + SigilUnitName(itemId) + " and went back to your builder.");
    }

    private void UpdateSoldierSigil(IGameAPI api, SoldierState soldier)
    {
        if (!soldier.Active || soldier.Unit.IsDead)
            return;

        UnitId unit = soldier.Unit;
        string? matchingItem = MatchingSigilForUnit(unit.TemplateID);
        var carried = new List<string>(api.GetUnitItems(unit));
        foreach (string itemId in carried)
        {
            if (!IsSigil(itemId) || itemId == matchingItem)
                continue;

            RejectSigil(api, soldier, itemId);
        }

        if (matchingItem != null && api.UnitHasItem(unit, matchingItem))
        {
            int charges = api.GetUnitItemCharges(unit, matchingItem);
            if (charges > 1)
            {
                api.SetUnitItemCharges(unit, matchingItem, 1);
                ReturnSigilToBuilder(api, soldier.Owner, matchingItem, charges - 1);
                api.SendMessageToPlayer(soldier.Owner, "A tower can hold only one sigil: the extra "
                    + SigilName(matchingItem) + " went back to your builder.");
            }
        }

        bool equipped = matchingItem != null && api.UnitHasItem(unit, matchingItem);
        if (equipped == soldier.SigilEquipped)
            return;

        soldier.SigilEquipped = equipped;
        api.RemoveStatModifiers(unit, SigilBonusSource);

        if (!equipped)
            return;

        foreach (string stat in SigilBonusStats)
            api.AddStatModifier(unit, stat, true, SigilBonusPercent, SigilBonusSource);
    }
}
