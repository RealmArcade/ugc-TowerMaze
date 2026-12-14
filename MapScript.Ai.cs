using System;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const float AiDraftDelay = 1f;

    private const float AiSpendInterval = 2.5f;

    private const float AiEasyFoodDelay = 60f;

    private const float AiMediumFoodDelay = 30f;

    private const float AiHardFoodDelay = 15f;

    private const float AiSoldierSpacing = 2.5f;

    private const int AiSpotTries = 24;

    private const int AiSpellMinTargets = 3;

    private const float AiPileRadius = 4f;

    private const float AiFervorRadius = 7f;

    private const float AiSpellManaShare = 0.02f;

    private const int AiMaxRerolls = 2;

    private void UpdateAi(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            PlayerId player = api.GetPlayer(zone.Index);
            if (!player.IsComputer)
            {
                zone.AiFoodDelay = -1f;
                continue;
            }

            zone.AiSpendTimer -= delta;
            if (zone.AiSpendTimer <= 0f)
            {
                zone.AiSpendTimer = AiSpendInterval;
                RunAiWood(api, zone);
                RunAiSmite(api, zone);
                RunAiShrine(api, zone);
            }

            if (FreeFood(api, zone.Index) <= 0)
            {
                zone.AiFoodDelay = -1f;
                continue;
            }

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

    private static float AiFoodDelay(LobbyBotDifficulty difficulty)
    {
        return difficulty switch
        {
            LobbyBotDifficulty.Easy => AiEasyFoodDelay,
            LobbyBotDifficulty.Medium => AiMediumFoodDelay,
            _ => AiHardFoodDelay
        };
    }

    private void RunAiWood(IGameAPI api, ZoneState zone)
    {
        PlayerId player = api.GetPlayer(zone.Index);
        if (FreeFood(api, zone.Index) > 0 || player.Wood < FoodWoodCost(zone))
            return;

        if (!HasFreeSpot(zone))
            return;

        HandleBuyFood(api, zone.Builder);
    }

    private bool HasFreeSpot(ZoneState zone)
    {
        if (!HasRoad(zone.Zone))
            return false;

        foreach (Vector2 pad in _roads[zone.Zone].Pads)
        {
            if (!Occupied(zone.Index, pad))
                return true;
        }

        return false;
    }

    private void RunAiSmite(IGameAPI api, ZoneState zone)
    {
        if (!_boss.Alive || _boss.PoolMax <= 0f || _boss.Pool > _boss.PoolMax * 0.15f)
            return;

        UnitId builder = zone.Builder;
        if (builder.IsDead || api.GetAbilityCooldown(builder, MapContent.SmiteAbility) > 0f)
            return;

        foreach (UnitId copy in _boss.Copies)
        {
            if (copy.IsDead)
                continue;

            api.CastAbility(builder, MapContent.SmiteAbility, copy.Position);
            return;
        }
    }

    private void RunAiShrine(IGameAPI api, ZoneState zone)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead || builder.MaxMana <= 0f || builder.Mana < builder.MaxMana * AiSpellManaShare)
            return;

        if (zone.Lives <= StartingLives * 0.4f
            && TryFindPile(api, zone, defence: true, out Vector3 _, out int _, out bool defenderAtExit)
            && defenderAtExit
            && TryCastShrineSpell(api, zone, "ability/shrine_hold_the_gate", _roads[zone.Zone].Builder))
            return;

        if (TryFindPile(api, zone, defence: true, out Vector3 point, out int crowd, out _)
            && crowd >= AiSpellMinTargets)
        {
            if (crowd >= AiSpellMinTargets + 1 && TryCastShrineSpell(api, zone, "ability/shrine_emberfall", point))
                return;
            if (TryCastShrineSpell(api, zone, "ability/shrine_chains_of_the_deep", point))
                return;
            if (TryCastShrineSpell(api, zone, "ability/shrine_graveweight", point))
                return;
            if (TryCastShrineSpell(api, zone, "ability/shrine_sunder", point))
                return;
            if (SoldiersNear(zone, point) >= 2 && TryCastShrineSpell(api, zone, "ability/shrine_fervor", point))
                return;
            if (crowd >= AiSpellMinTargets + 2 && TryCastShrineSpell(api, zone, "ability/shrine_lengthen_the_road", point))
                return;

            return;
        }

        if (TryFindPile(api, zone, defence: false, out Vector3 attackPoint, out int wave, out bool waveAtExit)
            && wave >= AiSpellMinTargets)
        {
            if (waveAtExit && TryCastShrineSpell(api, zone, "ability/shrine_veil", attackPoint))
                return;

            TryCastShrineSpell(api, zone, "ability/shrine_spur", attackPoint);
        }
    }

    private bool TryCastShrineSpell(IGameAPI api, ZoneState zone, string spellId, Vector3 point)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead || builder.TemplateID != "unit/builder_avatar")
            return false;
        if (api.GetAbilityCooldown(builder, spellId) > 0f)
            return false;

        api.CastAbility(builder, spellId, point);
        return true;
    }

    private bool TryFindPile(IGameAPI api, ZoneState zone, bool defence, out Vector3 point, out int crowd, out bool atExit)
    {
        point = default;
        crowd = 0;
        atExit = false;

        int maze = defence ? zone.Zone : PickTargetZone(zone);
        if (maze < 0)
            return false;

        foreach (CreepState candidate in _creeps)
        {
            if (!CountsForPile(zone, candidate, defence, maze))
                continue;

            int nearby = 0;
            bool exitInvolved = false;
            foreach (CreepState other in _creeps)
            {
                if (!CountsForPile(zone, other, defence, maze))
                    continue;
                if (Vector3.DistanceSquared(other.Unit.Position, candidate.Unit.Position) > AiPileRadius * AiPileRadius)
                    continue;

                nearby++;
                exitInvolved |= other.Waypoint >= RoadSteps.Length - 2;
            }

            if (nearby <= crowd)
                continue;

            crowd = nearby;
            point = candidate.Unit.Position;
            atExit = exitInvolved;
        }

        return crowd > 0;
    }

    private bool CountsForPile(ZoneState zone, CreepState creep, bool defence, int maze)
    {
        if (creep.Unit.IsDead || creep.IsBoss || creep.Zone != maze)
            return false;

        return defence ? !IsAllied(creep.Owner, zone.Index) : creep.Owner == zone.Index;
    }

    private int SoldiersNear(ZoneState zone, Vector3 point)
    {
        int count = 0;
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner != zone.Index || !soldier.Active || soldier.Unit.IsDead)
                continue;
            if (Vector3.DistanceSquared(soldier.Unit.Position, point) <= AiFervorRadius * AiFervorRadius)
                count++;
        }

        return count;
    }

    private void TryAiDraft(IGameAPI api, ZoneState zone)
    {
        if (FreeFood(api, zone.Index) <= 0)
            return;

        if (api.GetPlayer(zone.Index).Gold < TowerGoldPrice)
            return;

        if (!TryPickBuildSpot(api, zone, out Vector2 spot))
            return;

        UnitId site = api.SpawnUnitForPlayer(MapContent.BlueprintBuildingId, spot, zone.Index, false, true);
        if (!site.IsValid || site.IsDead)
            return;

        BlueprintState? blueprint = EnsureBlueprint(api, site);
        if (blueprint == null)
            return;

        if (blueprint.Options.Count == 0)
            return;

        int soldier = BestSoldierOption(zone, blueprint);
        if (SoldierFitScore(zone, soldier) == 0
            && zone.SoldiersBuilt > 0
            && blueprint.Rerolls < AiMaxRerolls
            && blueprint.Cursor < blueprint.Deck.Count
            && api.GetPlayer(zone.Index).Gold >= RerollGoldCost + TowerGoldPrice)
        {
            blueprint.Rerolls++;
            HandleSoldierReroll(api, site);
            soldier = BestSoldierOption(zone, blueprint);
        }

        HandleSoldierCard(api, site, MapContent.SoldierCards[soldier]);
    }

    private int BestSoldierOption(ZoneState zone, BlueprintState blueprint)
    {
        int best = blueprint.Options[0];
        int bestScore = SoldierFitScore(zone, best);
        foreach (int option in blueprint.Options)
        {
            int score = SoldierFitScore(zone, option);
            if (score <= bestScore)
                continue;
            bestScore = score;
            best = option;
        }

        return best;
    }

    private int SoldierFitScore(ZoneState zone, int soldierIndex)
    {
        SoldierDef def = MapContent.Soldiers[soldierIndex];
        if (def.Tier2.MetBy(zone.Traits))
            return 20;
        if (def.Tier1.MetBy(zone.Traits))
            return 12 + RecipeProgress(zone.Traits, def.Tier2);

        int score = RecipeProgress(zone.Traits, def.Tier1);

        int[] after = (int[])zone.Traits.Clone();
        after[(int)def.Faction]++;
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner != zone.Index || !soldier.Active || soldier.Unit.IsDead || soldier.RecipeTier >= 2)
                continue;

            Recipe recipe = soldier.RecipeTier == 0 ? soldier.Def.Tier1 : soldier.Def.Tier2;
            int before = RecipeProgress(zone.Traits, recipe);
            int now = RecipeProgress(after, recipe);
            if (now > before)
                score += recipe.MetBy(after) ? 3 : 1;
        }

        return score;
    }

    private static int RecipeProgress(int[] traits, Recipe recipe)
    {
        return Math.Min(traits[(int)Faction.Orc], recipe.Orc)
            + Math.Min(traits[(int)Faction.Human], recipe.Human)
            + Math.Min(traits[(int)Faction.Elf], recipe.Elf)
            + Math.Min(traits[(int)Faction.Demon], recipe.Demon);
    }

    private bool TryPickBuildSpot(IGameAPI api, ZoneState zone, out Vector2 spot)
    {
        spot = default;
        if (!HasRoad(zone.Zone))
            return false;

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

    private bool Occupied(int owner, Vector2 spot)
    {
        foreach (BlueprintState blueprint in _blueprints)
        {
            if (blueprint.Owner == owner && !blueprint.Unit.IsDead && Near(blueprint.Unit.Position, spot))
                return true;
        }

        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner == owner && !soldier.Unit.IsDead && Near(soldier.Unit.Position, spot))
                return true;
        }

        return false;
    }

    private static bool Near(Vector3 unit, Vector2 spot)
    {
        float dx = unit.X - spot.X;
        float dz = unit.Z - spot.Y;
        return (dx * dx) + (dz * dz) < AiSoldierSpacing * AiSoldierSpacing;
    }
}
