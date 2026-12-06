using System;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Food on a timer, wood for stars and food, gold for experience. Food is the match's own supply: a tower costs one
/// population, so what a player has left to place is what the header already shows, and nothing here counts it twice.
/// </summary>
public partial class MapScript
{
    private static int FreeFood(IGameAPI api, int playerIndex)
    {
        PlayerId player = api.GetPlayer(playerIndex);
        return Math.Max(0, player.GetMaxPopulation() - player.GetCurrentPopulation());
    }

    // A site is not a building yet, so the engine's count leaves it out while it stands unfinished. Holding its food by
    // lowering the cap keeps what the header shows honest, and the point comes back as the finished tower starts to count.
    // Returns false when there was no point to take, which is how a release knows not to hand one out: clamping the take
    // at zero meant a footing placed at a cap of zero came with a free point when it finished.
    private static bool ReserveFood(IGameAPI api, int playerIndex)
    {
        PlayerId player = api.GetPlayer(playerIndex);
        int cap = player.GetMaxPopulation();
        if (cap <= 0)
            return false;

        player.SetMaxPopulation(cap - 1);
        return true;
    }

    private static void ReleaseFood(IGameAPI api, int playerIndex, bool reserved)
    {
        if (!reserved)
            return;

        PlayerId player = api.GetPlayer(playerIndex);
        player.SetMaxPopulation(player.GetMaxPopulation() + 1);
    }

    private void UpdateEconomy(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;
            zone.FoodTimer -= delta;
            if (zone.FoodTimer > 0f)
                continue;

            PlayerId player = api.GetPlayer(zone.Index);
            player.SetMaxPopulation(player.GetMaxPopulation() + 1);
            zone.FoodInterval = MathF.Min(FoodMaxInterval, (zone.FoodInterval * FoodGrowFactor) + FoodGrowFlat);
            zone.FoodTimer = zone.FoodInterval;
            api.SendMessageToPlayer(zone.Index, "Free food: " + FreeFood(api, zone.Index) + " free of " + player.GetMaxPopulation() + ". Next in " + (int)zone.FoodInterval + "s.");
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
        player.SetMaxPopulation(player.GetMaxPopulation() + 1);
        api.SendMessageToPlayer(zone.Index, "Bought food: " + FreeFood(api, zone.Index) + " free of " + player.GetMaxPopulation() + ".");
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
        api.SetUnitOverheadBadge(tower.Unit, tower.Stars, zone.Color);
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
