using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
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
        float cost = FoodGoldCost(zone);
        if (player.Gold < cost)
        {
            api.SendMessageToPlayer(zone.Index, "The next food costs " + (int)cost + " gold.");
            return;
        }

        int foodBefore = player.GetMaxPopulation();
        int foodAfter = Math.Min(MaxFood, foodBefore + FoodSupplyPerBuy);

        api.AdjustPlayerGold(zone.Index, -cost);
        zone.FoodPurchases++;
        player.SetMaxPopulation(foodAfter);

        // The card states what this player pays for the next food, so it moves with every purchase.
        api.SetAbilityCosts(zone.Builder, AbilityIds.BuyFood,
            new[] { (int)AbilityResource.Gold }, new[] { FoodGoldCost(zone) });
        ApplyFoodAbilityState(api, zone, zone.SpellBookOpen);

        string nextPrice = foodAfter >= MaxFood
            ? " Food is now at its maximum of " + MaxFood + "."
            : " The next costs " + (int)FoodGoldCost(zone) + " gold.";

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

    // The purchase pool is the map's thirty sigils, one for each soldier.
    private static string? PickPurchaseItem(IGameAPI api, UnitId builder)
    {
        var options = new List<string>(MapContent.Soldiers.Length);
        foreach (SoldierDef soldier in MapContent.Soldiers)
        {
            string itemId = "item/sigil_" + soldier.Slug;
            if (!api.UnitHasItem(builder, itemId))
                options.Add(itemId);
        }

        if (options.Count == 0)
            return null;

        return options[api.RandomInt(0, options.Count - 1)];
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
        if (player.Gold < PurchaseRandomItemGoldCost)
        {
            api.SendMessageToPlayer(zone.Index, "A random item costs " + (int)PurchaseRandomItemGoldCost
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

        api.AdjustPlayerGold(zone.Index, -PurchaseRandomItemGoldCost);
        RefreshPurchaseAbilityState(api, zone);
        api.SendMessageToPlayer(zone.Index, "Bought a random item: " + SigilName(itemId) + ".");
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

        api.KillUnit(target.Unit, false, false);
        _soldiers.Remove(target);

        source.PaidGold += target.PaidGold;
        int mergedLevel = Math.Min(MaxHeroLevel, level * MergeLevelFactor);
        api.SetUnitLevel(source.Unit, mergedLevel);
        api.SetUnitExperience(source.Unit, 0);
        api.SetUnitOverheadBadge(source.Unit, mergedLevel, zone.Color);
        ApplyInventorySlots(api, source);

        api.SpawnVisualEffect("vfx/cast_draft", at, 3f);
        api.CreateFloatingText("Level " + mergedLevel,
            source.Unit.Position + new Vector3(0f, 3.5f, 0f), new Vector3(1f, 0.9f, 0.4f), 1.5f);
        api.SendMessageToPlayer(zone.Index, source.Def.Name + " consumed " + target.Def.Name + ": level "
            + mergedLevel + " and freed 1 food.");
    }

    private static void ApplyInventorySlots(IGameAPI api, SoldierState soldier) =>
        api.SetUnitInventorySlots(soldier.Unit, InventorySlotsForLevel(UnitLevel(soldier.Unit)));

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


    // The engine reads zero unlocked slots as "use the match rule" (six), so a level 1 tower gets one engine slot
    // and any item put on it is sent back to the builder at once.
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

            api.SendMessageToPlayer(soldier.Owner, "A level 1 tower cannot hold items: " + SigilName(itemId)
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

        int towers = Math.Max(1, (int)MathF.Round(soldier.PaidGold / TowerGoldPrice));
        float refund = MathF.Floor(soldier.PaidGold * SellRefundShare);
        int level = UnitLevel(soldier.Unit);
        Vector3 at = soldier.Unit.Position;

        _soldiers.Remove(soldier);
        api.DestroyUnit(soldier.Unit, false, false);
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
            api.SendMessageToPlayer(zone.Index, "Re-roll Item needs a sigil in one of the builder's inventory slots.");
            return;
        }

        string currentItem = items[slotIndex];
        if (!currentItem.StartsWith("item/sigil_", StringComparison.Ordinal))
        {
            api.SendMessageToPlayer(zone.Index, "Only a sigil can be re-rolled.");
            return;
        }

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Wood < ItemRerollWoodCost)
        {
            api.SendMessageToPlayer(zone.Index, "Re-rolling an item costs " + (int)ItemRerollWoodCost
                + " wood. You have " + (int)player.Wood + ".");
            return;
        }

        var options = new List<string>(MapContent.Soldiers.Length);
        foreach (SoldierDef soldier in MapContent.Soldiers)
        {
            string itemId = "item/sigil_" + soldier.Slug;
            if (itemId == currentItem || api.UnitHasItem(builder, itemId))
                continue;
            options.Add(itemId);
        }

        if (options.Count == 0)
        {
            api.SendMessageToPlayer(zone.Index, "No other sigil is left to roll.");
            return;
        }

        string newItem = options[api.RandomInt(0, options.Count - 1)];
        if (!api.RemoveItemFromUnit(builder, currentItem))
        {
            api.SendMessageToPlayer(zone.Index, "The sigil could not be re-rolled.");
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
        api.SendMessageToPlayer(zone.Index, "Re-rolled " + SigilName(currentItem) + " into "
            + SigilName(newItem) + " for " + (int)ItemRerollWoodCost + " wood.");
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
}
