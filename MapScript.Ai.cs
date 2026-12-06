using System;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// A computer seat plays by the same rules a person does: it raises a blueprint on a buildable platform in its own
/// zone whenever it has spare food, takes one of the three towers that blueprint offers, and binds one of the three
/// creeps that tower offers. Every purchase, reroll and spell goes through the same handler a human's card or click
/// reaches, so the seat pays the same gold, wood and mana and waits on the same cooldowns.
/// </summary>
public partial class MapScript
{
    /// <summary>How long a bot waits between drafts, so a full larder is spent one tower at a time.</summary>
    private const float AiDraftDelay = 1f;

    /// <summary>How long a seat waits between economy decisions, so a bot spends steadily rather than in one burst.</summary>
    private const float AiSpendInterval = 2.5f;

    /// <summary>
    /// Gold the seat keeps back before it buys experience, which leaves a reroll's price in the pocket when a draft
    /// turns up nothing the board can use.
    /// </summary>
    private const float AiGoldReserve = 200f;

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

    /// <summary>How many towers and creeps of one mess count as a pile worth spending a spell on.</summary>
    private const int AiSpellMinTargets = 3;

    /// <summary>How wide a pile is, in metres; the shrine's area spells are cast at the middle of one.</summary>
    private const float AiPileRadius = 4f;

    /// <summary>The shrine's own radius for Fervor, so a bot only buffs towers the spell can actually reach.</summary>
    private const float AiFervorRadius = 7f;

    /// <summary>
    /// How full the shrine's bar has to be before a spell is worth casting. All ten spells share the bar, so a bot
    /// spends when it is fairly full as a person would, rather than emptying it the moment a spell comes off cooldown.
    /// </summary>
    private const float AiSpellManaShare = 0.35f;

    /// <summary>How many times one draft may be rerolled before the bot takes what it is holding.</summary>
    private const int AiMaxTowerRerolls = 2;

    /// <summary>How many times one creep draft may be rerolled before the bot takes what it is holding.</summary>
    private const int AiMaxCreepRerolls = 1;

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

            // The spending brain runs whether or not the seat has food: gold, wood and the shrine's bar fill on their
            // own clock, and a bot that only acted when food arrived would bank both currencies for the whole match.
            zone.AiSpendTimer -= delta;
            if (zone.AiSpendTimer <= 0f)
            {
                zone.AiSpendTimer = AiSpendInterval;
                RunAiWood(api, zone);
                RunAiGold(api, zone);
                RunAiSmite(api, zone);
                RunAiShrine(api, zone);
            }

            // A bot that has just been handed food waits out the delay its seat's difficulty states before it spends
            // any of it, so an easy seat answers a full larder slowly and a hard seat almost at once.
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

    // ---- wood: supply and stars -------------------------------------------------------------

    /// <summary>
    /// Wood buys the two things a person buys with it. Supply comes first while the seat has somewhere to put another
    /// tower, because a seat that cannot place is sitting on wood that does nothing; stars come after, and they are
    /// bought on the tower the seat already sends its biggest wave from.
    /// </summary>
    private void RunAiWood(IGameAPI api, ZoneState zone)
    {
        PlayerId player = api.GetPlayer(zone.Index);

        if (FreeFood(api, zone.Index) <= 0
            && player.Wood >= FoodWoodCost
            && zone.TowerDeck.Count > 0
            && HasFreeSpot(zone))
        {
            HandleBuyFood(api, zone.Builder);
            return;
        }

        TowerState? tower = NextStarTower(zone);
        if (tower == null)
            return;

        float cost = StarWoodBaseCost * MathF.Pow(StarCostGrow, zone.StarPurchases);
        if (player.Wood < cost)
            return;

        HandleBuyStar(api, tower.Unit);
    }

    /// <summary>The tower a bot feeds its next star to: the one already sending the biggest wave, so the stars stack.</summary>
    private TowerState? NextStarTower(ZoneState zone)
    {
        TowerState? best = null;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || !tower.Active || tower.Unit.IsDead || tower.Stars >= MaxStars)
                continue;

            if (best == null || tower.Stars > best.Stars
                || (tower.Stars == best.Stars && tower.Level > best.Level))
                best = tower;
        }

        return best;
    }

    /// <summary>Whether the zone still has an authored build location nothing of its own stands on.</summary>
    private bool HasFreeSpot(ZoneState zone)
    {
        foreach (Vector2 pad in _roads[zone.Zone].Pads)
        {
            if (!Occupied(zone.Index, pad))
                return true;
        }

        return false;
    }

    // ---- gold: experience ----------------------------------------------------------------

    /// <summary>
    /// Gold buys hero levels once the seat has a reroll's worth in reserve. The levels go to the tower that already
    /// carries the most stars, which is the same tower the wood above feeds: a person feeding a carry does the same.
    /// </summary>
    private void RunAiGold(IGameAPI api, ZoneState zone)
    {
        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Gold < AiGoldReserve + XpGoldPerIncrement)
            return;

        TowerState? tower = CarryTower(zone);
        if (tower == null)
            return;

        HandleBuyXp(api, tower.Unit);
    }

    /// <summary>The tower a bot invests in: the one with the most stars, and among equals the one with the fewest levels.</summary>
    private TowerState? CarryTower(ZoneState zone)
    {
        TowerState? best = null;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || !tower.Active || tower.Unit.IsDead)
                continue;

            if (best == null || tower.Stars > best.Stars
                || (tower.Stars == best.Stars && tower.Level < best.Level))
                best = tower;
        }

        return best;
    }

    // ---- the shrine: spells and smite ----------------------------------------------------

    /// <summary>
    /// The boss smite is an execution, so the seat waits for the pool to enter the execute window and then spends it —
    /// the same threshold the spell itself checks, so a bot never wastes the card on a boss that would survive it.
    /// </summary>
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

    /// <summary>
    /// The spell book, played the way its own rules ask to be played: defence only in its own maze, offence only in
    /// the maze the seat is pointed at. The bot looks for the biggest pile of bodies on either side and spends the
    /// first spell that fits it and is off cooldown, so the choice of spell is a reaction to the board, not a rotation.
    /// </summary>
    private void RunAiShrine(IGameAPI api, ZoneState zone)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead || builder.MaxMana <= 0f || builder.Mana < builder.MaxMana * AiSpellManaShare)
            return;

        // Hold the Gate is the panic button: it buys ten leak-free seconds, so it is only worth casting with the lives
        // low and something already standing at the exit.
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
            if (TowersNear(zone, point) >= 2 && TryCastShrineSpell(api, zone, "ability/shrine_fervor", point))
                return;
            if (crowd >= AiSpellMinTargets + 2 && TryCastShrineSpell(api, zone, "ability/shrine_lengthen_the_road", point))
                return;

            return;
        }

        // Offence: the seat's own creeps gathered in its opponent's maze. Veil covers the ones about to leak, Spur
        // pushes the whole pack at the exit.
        if (TryFindPile(api, zone, defence: false, out Vector3 attackPoint, out int wave, out bool waveAtExit)
            && wave >= AiSpellMinTargets)
        {
            if (waveAtExit && TryCastShrineSpell(api, zone, "ability/shrine_veil", attackPoint))
                return;

            TryCastShrineSpell(api, zone, "ability/shrine_spur", attackPoint);
        }
    }

    /// <summary>Casts through the same ability a player's card reaches, so the engine charges its mana and cooldown.</summary>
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

    /// <summary>
    /// The tightest group of bodies on one side of the board: enemy creeps in this seat's maze for defence, the
    /// seat's own creeps in the maze it attacks for offence. The point is the middle of the group, and the report
    /// says whether anything in it is already standing on the exit.
    /// </summary>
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

    /// <summary>Whether one creep belongs to the pile being measured — hostile bodies in the maze, or the seat's own.</summary>
    private bool CountsForPile(ZoneState zone, CreepState creep, bool defence, int maze)
    {
        if (creep.Unit.IsDead || creep.IsBoss || creep.Zone != maze)
            return false;

        return defence ? !IsAllied(creep.Owner, zone.Index) : creep.Owner == zone.Index;
    }

    /// <summary>How many of the seat's finished towers stand inside Fervor's radius of a point.</summary>
    private int TowersNear(ZoneState zone, Vector3 point)
    {
        int count = 0;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || !tower.Active || tower.Unit.IsDead)
                continue;
            if (Vector3.DistanceSquared(tower.Unit.Position, point) <= AiFervorRadius * AiFervorRadius)
                count++;
        }

        return count;
    }

    // ---- drafting ------------------------------------------------------------------------

    /// <summary>Spends one spare food on a tower and its creep, taking the pick that moves its recipes forward.</summary>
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

        // Nothing drawn is not a reason to take the footing off the board: a site that has offered nothing yet is left
        // standing, because abandoning one is not a move either the bot or a human has.
        if (blueprint.Options.Count == 0)
            return;

        // A draft of three towers that all miss the board is worth one more look, paid for out of the seat's gold. Only
        // once the seat owns a finished tower, because on the opening draft every recipe reads as unmet and a reroll
        // would buy nothing but a smaller purse.
        int tower = BestTowerOption(zone, blueprint);
        if (TowerFitScore(zone, tower) == 0
            && zone.TowersBuilt > 0
            && blueprint.Rerolls < AiMaxTowerRerolls
            && api.GetPlayer(zone.Index).Gold >= RerollCost(zone))
        {
            blueprint.Rerolls++;
            HandleTowerReroll(api, site);
            tower = BestTowerOption(zone, blueprint);
        }

        HandleTowerCard(api, site, MapContent.TowerCards[tower]);

        TowerState? raised = TowerOf(site);
        if (raised == null || raised.CreepOffer.Count == 0)
            return;

        int creep = BestCreepOption(zone, raised);
        if (CreepFitScore(zone, creep) == 0
            && zone.TowersBuilt > 0
            && raised.Rerolls < AiMaxCreepRerolls
            && api.GetPlayer(zone.Index).Gold >= RerollCost(zone))
        {
            raised.Rerolls++;
            HandleCreepReroll(api, site);
            creep = BestCreepOption(zone, raised);
        }

        HandleCreepCard(api, site, MapContent.CreepCards[creep]);
    }

    /// <summary>The offered tower that moves the seat's recipes furthest along.</summary>
    private int BestTowerOption(ZoneState zone, BlueprintState blueprint)
    {
        int best = blueprint.Options[0];
        int bestScore = TowerFitScore(zone, best);
        foreach (int option in blueprint.Options)
        {
            int score = TowerFitScore(zone, option);
            if (score <= bestScore)
                continue;
            bestScore = score;
            best = option;
        }

        return best;
    }

    /// <summary>The offered creep whose faction the seat's unfinished recipes are shortest of.</summary>
    private int BestCreepOption(ZoneState zone, TowerState tower)
    {
        int best = tower.CreepOffer[0];
        int bestScore = CreepFitScore(zone, best);
        foreach (int option in tower.CreepOffer)
        {
            int score = CreepFitScore(zone, option);
            if (score <= bestScore)
                continue;
            bestScore = score;
            best = option;
        }

        return best;
    }

    /// <summary>
    /// How much a tower would be worth to this board: already unlocked is best, then a tier one the seat is partway
    /// to, and a recipe it holds nothing of is worth nothing.
    /// </summary>
    private static int TowerFitScore(ZoneState zone, int towerIndex)
    {
        TowerDef def = MapContent.Towers[towerIndex];
        if (def.Tier2.MetBy(zone.Traits))
            return 20;
        if (def.Tier1.MetBy(zone.Traits))
            return 12 + RecipeProgress(zone.Traits, def.Tier2);

        return RecipeProgress(zone.Traits, def.Tier1);
    }

    /// <summary>
    /// How much a creep's faction would be worth: one point for every unfinished tower that still wants that faction.
    /// A faction no unfinished recipe asks for is worth nothing, however strong the body.
    /// </summary>
    private int CreepFitScore(ZoneState zone, int creepIndex)
    {
        Faction faction = MapContent.Creeps[creepIndex].Faction;
        int held = zone.Traits[(int)faction];
        int score = 0;

        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || !tower.Active || tower.Unit.IsDead || tower.Tier >= 2)
                continue;

            Recipe recipe = tower.Tier == 0 ? tower.Def.Tier1 : tower.Def.Tier2;
            if (Requirement(recipe, faction) > held)
                score++;
        }

        return score;
    }

    /// <summary>How many of a recipe's components the seat already holds.</summary>
    private static int RecipeProgress(int[] traits, Recipe recipe)
    {
        return Math.Min(traits[(int)Faction.Orc], recipe.Orc)
            + Math.Min(traits[(int)Faction.Human], recipe.Human)
            + Math.Min(traits[(int)Faction.Elf], recipe.Elf)
            + Math.Min(traits[(int)Faction.Demon], recipe.Demon);
    }

    /// <summary>How many of one faction a recipe asks for.</summary>
    private static int Requirement(Recipe recipe, Faction faction)
    {
        return faction switch
        {
            Faction.Orc => recipe.Orc,
            Faction.Human => recipe.Human,
            Faction.Elf => recipe.Elf,
            _ => recipe.Demon
        };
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

}
