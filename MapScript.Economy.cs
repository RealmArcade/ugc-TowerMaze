using System;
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

    private static float FoodWoodCost(ZoneState zone) => FoodWoodBaseCost * MathF.Pow(FoodCostGrow, zone.FoodPurchases);

    private void HandleBuyFood(IGameAPI api, UnitId builder)
    {
        ZoneState? zone = ZoneOfCaster(builder);
        if (zone == null)
            return;

        PlayerId player = api.GetPlayer(zone.Index);
        float cost = FoodWoodCost(zone);
        if (player.Wood < cost)
        {
            api.SendMessageToPlayer(zone.Index, "The next food costs " + (int)cost + " wood.");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -cost);
        zone.FoodPurchases++;
        player.SetMaxPopulation(player.GetMaxPopulation() + FoodSupplyPerBuy);
        api.SendMessageToPlayer(zone.Index, "Bought " + FoodSupplyPerBuy + " food: " + FreeFood(api, zone.Index)
            + " free of " + player.GetMaxPopulation() + ". The next costs " + (int)FoodWoodCost(zone) + " wood.");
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

        Vector3 at = target.Unit.Position;

        api.KillUnit(target.Unit, false, false);
        _soldiers.Remove(target);

        // The merge carries the consumed tower's price, so a level N tower holds the prices of every tower merged into it.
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

    // A merge opens inventory slots in steps: 1x holds one, 3x holds two, and 9x fills the six-slot plate.
    private static void ApplyInventorySlots(IGameAPI api, SoldierState soldier) =>
        api.SetUnitInventorySlots(soldier.Unit, InventorySlotsForLevel(UnitLevel(soldier.Unit)));

    private static int InventorySlotsForLevel(int level) => level switch
    {
        >= MaxHeroLevel => 6,
        >= 3 => 2,
        _ => 1,
    };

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
        api.KillUnit(soldier.Unit, false, false);
        api.AdjustPlayerGold(zone.Index, refund);

        api.SpawnVisualEffect("vfx/cast_draft", at, 3f);
        api.CreateFloatingText("+" + (int)refund + " gold", at + new Vector3(0f, 3.5f, 0f),
            new Vector3(1f, 0.9f, 0.4f), 1.5f);
        api.SendMessageToPlayer(zone.Index, "Sold " + soldier.Def.Name + " (level " + level + ", "
            + towers + (towers == 1 ? " tower" : " towers") + " paid): refunded " + (int)refund
            + " gold and freed 1 food.");
    }
}
