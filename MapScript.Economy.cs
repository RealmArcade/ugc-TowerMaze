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

    private void HandleBuyStar(IGameAPI api, UnitId towerUnit)
    {
        SoldierState? soldier = SoldierOf(towerUnit);
        if (soldier == null || !soldier.Active)
            return;
        ZoneState? zone = ZoneByIndex(soldier.Owner);
        if (zone == null)
            return;

        if (soldier.Stars >= MaxStars)
        {
            api.SendMessageToPlayer(zone.Index, soldier.Def.Name + " is already at " + MaxStars + " stars.");
            return;
        }

        float cost = StarWoodBaseCost * MathF.Pow(StarCostGrow, zone.StarPurchases);
        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Wood < cost)
        {
            api.SendMessageToPlayer(zone.Index, "The next star costs " + (int)cost + " wood.");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -cost);
        zone.StarPurchases++;
        soldier.Stars++;
        api.SetUnitOverheadBadge(soldier.Unit, soldier.Stars, zone.Color);
        api.CreateFloatingText(soldier.Stars + " star", soldier.Unit.Position + new Vector3(0f, 3.5f, 0f), new Vector3(1f, 0.9f, 0.4f), 1.5f);
        api.SendMessageToPlayer(zone.Index, soldier.Def.Name + " is now " + soldier.Stars + " stars: it sends " + soldier.Stars + " clones a wave.");
    }
}
