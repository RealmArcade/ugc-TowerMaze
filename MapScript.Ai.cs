using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// A computer seat plays by the same rules a person does: it raises a blueprint on a buildable platform in its own
/// zone whenever it has spare food, takes one of the three towers that blueprint offers, and binds one of the three
/// creeps that tower offers. Every choice is random, and the placement, food, deck and trait bookkeeping all run
/// through the same code the human path uses.
/// </summary>
public partial class MapScript
{
    /// <summary>How long a bot waits between drafts, so a full larder is spent one tower at a time.</summary>
    private const float AiDraftDelay = 1f;

    /// <summary>How long an easy bot sits on food it has just been given before it spends any of it.</summary>
    private const float AiEasyFoodDelay = 60f;

    /// <summary>How long a medium bot sits on food it has just been given before it spends any of it.</summary>
    private const float AiMediumFoodDelay = 30f;

    /// <summary>How long a hard bot sits on food it has just been given before it spends any of it.</summary>
    private const float AiHardFoodDelay = 15f;

    /// <summary>How close two towers have to be to be holding the same authored build spot.</summary>
    private const float AiTowerSpacing = 2.5f;

    /// <summary>How many build locations a bot draws before it gives up on the food for this turn.</summary>
    private const int AiSpotTries = 24;

    private void UpdateAi(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            PlayerId player = api.GetPlayer(zone.Index);
            if (!player.IsComputer || FreeFood(api, zone.Index) <= 0)
            {
                zone.AiFoodDelay = -1f;
                continue;
            }

            // A bot that has just been handed food waits out the delay its seat's difficulty states before it spends
            // any of it, so an easy seat answers a full larder slowly and a hard seat almost at once.
            if (zone.AiFoodDelay < 0f)
            {
                zone.AiFoodDelay = AiFoodDelay(player.BotDifficulty);
                continue;
            }

            zone.AiFoodDelay -= delta;
            if (zone.AiFoodDelay > 0f)
                continue;

            zone.AiTimer -= delta;
            if (zone.AiTimer > 0f)
                continue;

            zone.AiTimer = AiDraftDelay;
            TryAiDraft(api, zone);
        }
    }

    /// <summary>How long a seat waits after being given food before it raises a tower, as its difficulty states.</summary>
    private static float AiFoodDelay(LobbyBotDifficulty difficulty)
    {
        return difficulty switch
        {
            LobbyBotDifficulty.Easy => AiEasyFoodDelay,
            LobbyBotDifficulty.Medium => AiMediumFoodDelay,
            _ => AiHardFoodDelay
        };
    }

    /// <summary>Spends one spare food on a random tower and its random creep, or does nothing when none is free.</summary>
    private void TryAiDraft(IGameAPI api, ZoneState zone)
    {
        if (FreeFood(api, zone.Index) <= 0)
            return;

        // Every tower takes exactly one card from each deck, so the two run out together.
        if (zone.TowerDeck.Count == 0 || zone.CreepDeck.Count == 0)
            return;

        if (!TryPickBuildSpot(api, zone, out Vector2 spot))
            return;

        // The footing is the one the build command raises. Its food is held by ReserveFood and given back by
        // ReleaseFood, so the engine's own population cap is left to those two, as it is on the human path.
        UnitId site = api.SpawnUnitForPlayer(MapContent.BlueprintBuildingId, spot, zone.Index, false, true);
        if (!site.IsValid || site.IsDead)
            return;

        BlueprintState? blueprint = EnsureBlueprint(api, site);
        if (blueprint == null)
            return;

        if (blueprint.Options.Count == 0)
        {
            AbandonBlueprint(api, zone, blueprint);
            return;
        }

        int tower = blueprint.Options[api.RandomInt(0, blueprint.Options.Count - 1)];
        HandleTowerCard(api, site, MapContent.TowerCards[tower]);

        TowerState? raised = TowerOf(site);
        if (raised == null || raised.CreepOffer.Count == 0)
            return;

        int creep = raised.CreepOffer[api.RandomInt(0, raised.CreepOffer.Count - 1)];
        HandleCreepCard(api, site, MapContent.CreepCards[creep]);
    }

    /// <summary>Draws a random authored build spot that none of the zone's own towers or footings already holds.</summary>
    private bool TryPickBuildSpot(IGameAPI api, ZoneState zone, out Vector2 spot)
    {
        spot = default;
        Vector2[] pads = _roads[zone.Zone].Pads;
        if (pads.Length == 0)
            return false;

        for (int attempt = 0; attempt < AiSpotTries; attempt++)
        {
            Vector2 candidate = pads[api.RandomInt(0, pads.Length - 1)];
            if (Occupied(zone.Index, candidate))
                continue;

            spot = candidate;
            return true;
        }

        return false;
    }

    /// <summary>True when one of the zone's own towers or footings stands where a new one would overlap it.</summary>
    private bool Occupied(int owner, Vector2 spot)
    {
        foreach (BlueprintState blueprint in _blueprints)
        {
            if (blueprint.Owner == owner && !blueprint.Unit.IsDead && Near(blueprint.Unit.Position, spot))
                return true;
        }

        foreach (TowerState tower in _towers)
        {
            if (tower.Owner == owner && !tower.Unit.IsDead && Near(tower.Unit.Position, spot))
                return true;
        }

        return false;
    }

    private static bool Near(Vector3 unit, Vector2 spot)
    {
        float dx = unit.X - spot.X;
        float dz = unit.Z - spot.Y;
        return (dx * dx) + (dz * dz) < AiTowerSpacing * AiTowerSpacing;
    }

    /// <summary>Takes a footing that drew no tower back off the board and gives its food back.</summary>
    private void AbandonBlueprint(IGameAPI api, ZoneState zone, BlueprintState blueprint)
    {
        _blueprints.Remove(blueprint);
        ReleaseFood(api, zone.Index);
        api.DestroyUnit(blueprint.Unit, false, false);
    }
}
