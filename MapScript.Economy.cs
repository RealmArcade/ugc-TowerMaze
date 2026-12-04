using System;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>Food on a timer, wood for stars and food, gold for experience.</summary>
public partial class MapScript
{
    private void UpdateEconomy(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;
            zone.FoodTimer -= delta;
            if (zone.FoodTimer > 0f)
                continue;

            zone.Food++;
            zone.FoodInterval = MathF.Min(FoodMaxInterval, (zone.FoodInterval * FoodGrowFactor) + FoodGrowFlat);
            zone.FoodTimer = zone.FoodInterval;
            api.SendMessageToPlayer(zone.Index, "Free food: " + zone.Food + " in hand. Next in " + (int)zone.FoodInterval + "s.");
        }
    }

    private void HandleBuyFood(IGameAPI api, UnitId builder)
    {
        ZoneState? zone = ZoneOfCaster(builder);
        if (zone == null)
            return;

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Wood < FoodWoodCost)
        {
            api.SendMessageToPlayer(zone.Index, "Food costs " + (int)FoodWoodCost + " wood.");
            return;
        }

        api.AdjustPlayerWood(zone.Index, -FoodWoodCost);
        zone.Food++;
        api.SendMessageToPlayer(zone.Index, "Bought food: " + zone.Food + " in hand.");
    }

    private void HandleBuyStar(IGameAPI api, UnitId towerUnit)
    {
        TowerState? tower = TowerOf(towerUnit);
        if (tower == null)
            return;
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        if (tower.Stars >= MaxStars)
        {
            api.SendMessageToPlayer(zone.Index, tower.Def.Name + " is already at " + MaxStars + " stars.");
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
        tower.Stars++;
        tower.StarWoodSpent += (int)cost;
        api.SetUnitOverheadBadge(tower.Unit, tower.Stars, api.GetPlayerColor(zone.Index));
        api.CreateFloatingText(tower.Stars + " star", tower.Unit.Position + new Vector3(0f, 3.5f, 0f), new Vector3(1f, 0.9f, 0.4f), 1.5f);
        api.SendMessageToPlayer(zone.Index, tower.Def.Name + " is now " + tower.Stars + " stars: it sends " + tower.Stars + " creeps a wave.");
    }

    private void HandleBuyXp(IGameAPI api, UnitId towerUnit)
    {
        TowerState? tower = TowerOf(towerUnit);
        if (tower == null)
            return;
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Gold < XpGoldPerIncrement)
        {
            api.SendMessageToPlayer(zone.Index, "Experience costs " + (int)XpGoldPerIncrement + " gold.");
            return;
        }

        api.AdjustPlayerGold(zone.Index, -XpGoldPerIncrement);
        api.SetUnitExperience(towerUnit, towerUnit.Experience + XpPerIncrement);
        tower.Level = towerUnit.Level;
        api.SendMessageToPlayer(zone.Index, tower.Def.Name + " is level " + tower.Level + ".");
    }
}
