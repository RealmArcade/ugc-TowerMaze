using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const float AiThinkInterval = 0.75f;

    private const float AiBookSeconds = 4f;

    private const float AiVerifySeconds = 1.5f;

    private const float AiSoldierSpacing = 2.5f;

    private const int AiSpotTries = 24;

    private const int AiSpellMinTargets = 2;

    private const float AiPileRadius = 4f;

    private const int AiMaxRerolls = 2;

    private const int AiRichRerolls = 6;

    private const float AiRichWood = 80f;

    private const int AiSellFloor = 3;

    private const int AiMergeFloor = 3;

    private const float AiSwapChance = 0.5f;

    private const float AiSmiteReach = 20f;

    private const int AiSmiteMinPercent = 5;

    private const int AiSmiteMaxPercent = 20;

    private const float AiWeakDraftScore = 10f;

    private const int AiItemTowerFloor = 5;

    private const float AiItemRerollDelay = 10f;

    private const float AiShrineSaveSeconds = 240f;

    private const float AiLootInterval = 30f;

    private const float AiLootReach = 2.5f;

    private const float AiLootRetarget = 4f;

    private const float AiLootGiveUp = 8f;

    private static readonly string[] ShrineCards =
    {
        AbilityIds.ShrineChainsOfTheDeep,
        AbilityIds.ShrineGraveweight,
        AbilityIds.ShrineEmberfall,
        AbilityIds.ShrineSunder,
        AbilityIds.ShrineFervor,
        AbilityIds.ShrineUnmake,
        AbilityIds.ShrineSpur,
        AbilityIds.ShrineVeil,
        AbilityIds.ShrineLengthenTheRoad,
        AbilityIds.ShrineHoldTheGate,
    };

    private sealed class AiCast
    {
        public string Spell = string.Empty;
        public Vector3 Point;

        public UnitId Target = UnitId.Invalid;
        public bool Cast;
    }

    // The ladder runs a seated computer through the same buttons a player has: draft, reroll, buy food, the spell book,
    // every shrine spell, smite, merge, swap, sell, buy items, equip items and reroll items. Each step is attempted
    // every think, so a bot that can afford something always spends it.
    private void UpdateAi(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            PlayerId player = api.GetPlayer(zone.Index);
            if (!player.IsComputer)
                continue;

            zone.AiSpendTimer -= delta;
            if (zone.AiSpendTimer > 0f)
                continue;
            zone.AiSpendTimer = AiThinkInterval;

            RunAiLoot(api, zone);
            RunAiEquipItems(api, zone);
            RunAiSmiteChase(api, zone);

            if (RunAiSpellBook(api, zone))
                continue;

            if (RunAiSpell(api, zone))
                continue;

            // A bot that can always afford another tower would never reach its merge or swap card, so now and then
            // one of those comes first.
            if (api.RandomInt(0, 99) < 15)
            {
                if (RunAiMerge(api, zone))
                    continue;
                if (RunAiSwap(api, zone))
                    continue;
            }

            if (RunAiDraft(api, zone))
                continue;

            if (RunAiBuyFood(api, zone, player))
                continue;

            if (RunAiMerge(api, zone))
                continue;

            if (RunAiSell(api, zone, player))
                continue;

            if (RunAiSwap(api, zone))
                continue;

            if (RunAiRerollItem(api, zone, player))
                continue;

            RunAiBuyItem(api, zone, player);
        }
    }

    private static void AiActed(ZoneState zone, IGameAPI api) => zone.AiLastActionAt = api.GameElapsedTime;

    // Every thirty seconds a bot looks for loot lying in its maze. Its builder walks to one random item at a time
    // and picks it up on arrival; it repeats until no loot is left. The navmesh finds the path; the road is ignored.
    private void RunAiLoot(IGameAPI api, ZoneState zone)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead)
            return;

        float now = api.GameElapsedTime;
        bool active = zone.AiLootDropId >= 0;
        if (!active && now < zone.AiLootNextAt)
            return;

        Vector3 here = builder.Position;
        var spot = new Vector2(here.X, here.Z);

        // Collect every drop the builder has reached. The handler removes the drop from the list, so walk it backwards.
        for (int index = _dropIds.Count - 1; index >= 0; index--)
        {
            if (!_drops.TryGetValue(_dropIds[index], out DropRecord? record))
                continue;
            if (record.Owner != zone.Index || record.Loot.IsDespawned)
                continue;
            if (Vector2.Distance(record.Spot, spot) > AiLootReach)
                continue;

            if (!api.CollectLootItem(record.Loot.Value, builder))
                continue;

            zone.AiLootPicks++;
            if (zone.AiLootDropId == record.Loot.Value)
            {
                zone.AiLootDropId = -1;
                zone.AiLootMoveAt = 0f;
                zone.AiLootRetried = false;
            }

            AiActed(zone, api);
        }

        if (active && zone.AiLootDropId >= 0)
        {
            bool kept = _drops.TryGetValue(zone.AiLootDropId, out DropRecord? current)
                && current.Owner == zone.Index && !current.Loot.IsDespawned;
            if (!kept)
            {
                zone.AiLootDropId = -1;
                zone.AiLootMoveAt = 0f;
                zone.AiLootRetried = false;
            }
            else if (zone.AiLootMoveAt > 0f)
            {
                float waited = now - zone.AiLootMoveAt;
                if (waited >= AiLootGiveUp)
                {
                    // The builder cannot get there: leave this item for the next call and take another one.
                    zone.AiLootSkipId = zone.AiLootDropId;
                    zone.AiLootSkipUntil = now + AiLootInterval;
                    zone.AiLootDropId = -1;
                    zone.AiLootMoveAt = 0f;
                    zone.AiLootRetried = false;
                }
                else if (waited < AiLootRetarget || zone.AiLootRetried)
                {
                    return;
                }
                else
                {
                    zone.AiLootRetried = true;
                    api.IssueMoveOrder(builder, new Vector3(current!.Spot.X, 0f, current.Spot.Y));
                    return;
                }
            }
        }

        var candidates = new List<DropRecord>(8);
        for (int index = 0; index < _dropIds.Count; index++)
        {
            if (!_drops.TryGetValue(_dropIds[index], out DropRecord? record))
                continue;
            if (record.Owner != zone.Index || record.Loot.IsDespawned)
                continue;
            if (record.Loot.Value == zone.AiLootSkipId && now < zone.AiLootSkipUntil)
                continue;

            candidates.Add(record);
        }

        if (candidates.Count == 0)
        {
            // Nothing left to collect: look again on the next thirty second call.
            zone.AiLootDropId = -1;
            zone.AiLootMoveAt = 0f;
            zone.AiLootRetried = false;
            zone.AiLootNextAt = now + AiLootInterval;
            return;
        }

        DropRecord? target = null;
        for (int index = 0; index < candidates.Count; index++)
        {
            if (candidates[index].Loot.Value == zone.AiLootDropId)
            {
                target = candidates[index];
                break;
            }
        }

        if (target == null)
        {
            target = candidates[api.RandomInt(0, candidates.Count - 1)];
            zone.AiLootDropId = target.Loot.Value;
            if (!active)
                zone.AiLootNextAt = now + AiLootInterval;
        }

        zone.AiLootMoveAt = now;
        zone.AiLootRetried = false;
        api.IssueMoveOrder(builder, new Vector3(target.Spot.X, 0f, target.Spot.Y));
        AiActed(zone, api);
    }

    // The spell book swaps the builder's cards for the shrine spells while it is open, so the bot opens it, casts the
    // one spell it picked, then closes it again. The cast is checked against the ability cooldown the host reports.
    private bool RunAiSpellBook(IGameAPI api, ZoneState zone)
    {
        UnitId builder = zone.Builder;
        float now = api.GameElapsedTime;

        if (builder.IsDead)
        {
            zone.AiPending = null;
            return false;
        }

        if (!zone.SpellBookOpen)
        {
            // The open card never reached the map, so the chosen spell is dropped and the next one is tried later.
            if (zone.AiPending != null)
            {
                zone.AiPending = null;
                zone.AiMisses++;
            }

            return false;
        }

        if (zone.AiPending is { Cast: false } pending)
        {
            pending.Cast = true;
            api.CastAbility(builder, pending.Spell, pending.Point, pending.Target);
            ApplyShrineCost(api, builder, pending.Spell);

            if (pending.Spell == AbilityIds.ShrineSmite)
            {
                zone.AiSmites++;
                zone.AiSmiteCastBoss = zone.AiSmiteBoss;
                zone.AiSmitePoolPct = _boss.Alive && _boss.PoolMax > 0f
                    ? (int)MathF.Ceiling(_boss.Pool / _boss.PoolMax * 100f)
                    : -1;
            }
            else
            {
                zone.AiSpells++;
                zone.AiLastSpellAt = now;
                string name = ShrineName(pending.Spell);
                zone.AiSpellUse[name] = zone.AiSpellUse.TryGetValue(name, out int used) ? used + 1 : 1;
            }

            zone.AiBookUntil = now;
            AiActed(zone, api);
            return true;
        }

        if (now >= zone.AiBookUntil)
        {
            zone.AiPending = null;
            api.CastAbility(builder, AbilityIds.SpellBookClose, builder.Position);
            AiActed(zone, api);
        }

        return true;
    }

    // A script cast skips the host's own price, so the busy bot pays what a player pays: the mana on the card and its
    // cooldown. Without that it would cast every think for free.
    private static void ApplyShrineCost(IGameAPI api, UnitId builder, string spell)
    {
        if (spell == AbilityIds.ShrineSmite || builder.IsDead)
            return;

        float cost = ShrineManaCost(spell);
        if (cost > 0f)
            api.SetUnitMana(builder, MathF.Max(0f, builder.Mana - cost));

        float cooldown = ShrineCooldown(spell);
        if (cooldown > 0f)
            api.SetAbilityCooldown(builder, spell, cooldown);
    }

    private static float ShrineCooldown(string spell) => spell switch
    {
        AbilityIds.ShrineChainsOfTheDeep => 14f,
        AbilityIds.ShrineGraveweight => 16f,
        AbilityIds.ShrineEmberfall => 18f,
        AbilityIds.ShrineFervor => 18f,
        AbilityIds.ShrineSpur => 18f,
        AbilityIds.ShrineSunder => 20f,
        AbilityIds.ShrineUnmake => 20f,
        AbilityIds.ShrineVeil => 40f,
        AbilityIds.ShrineLengthenTheRoad => 45f,
        AbilityIds.ShrineHoldTheGate => 90f,
        _ => 0f,
    };

    // Picks one affordable spell with a target on the board, opens the book, and leaves the cast for the next think.
    private bool RunAiSpell(IGameAPI api, ZoneState zone)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead || builder.MaxMana <= 0f || zone.SpellBookOpen)
            return false;

        var candidates = new List<AiCast>(8);

        if (TryFindSmiteTarget(api, zone, out Vector3 bossPoint, out UnitId bossCopy))
            candidates.Add(new AiCast { Spell = AbilityIds.ShrineSmite, Point = bossPoint, Target = bossCopy });

        if (TryFindPile(api, zone, defence: true, out Vector3 defence, out int crowd, out bool atExit)
            && crowd >= AiSpellMinTargets)
        {
            Consider(api, builder, candidates, AbilityIds.ShrineEmberfall, defence);
            Consider(api, builder, candidates, AbilityIds.ShrineChainsOfTheDeep, defence);
            Consider(api, builder, candidates, AbilityIds.ShrineGraveweight, defence);
            Consider(api, builder, candidates, AbilityIds.ShrineSunder, defence);
            Consider(api, builder, candidates, AbilityIds.ShrineUnmake, defence);

            Consider(api, builder, candidates, AbilityIds.ShrineLengthenTheRoad, defence);
            Consider(api, builder, candidates, AbilityIds.ShrineFervor, defence);

            _ = atExit;
        }

        // The gate stops every leak for a while, so any enemy creep in the maze is reason enough to raise it.
        if (TryFindPile(api, zone, defence: true, out Vector3 gate, out int gateCrowd, out _) && gateCrowd >= 1)
            Consider(api, builder, candidates, AbilityIds.ShrineHoldTheGate, gate);

        if (TryFindPile(api, zone, defence: false, out Vector3 attack, out int wave, out bool waveAtExit)
            && wave >= AiSpellMinTargets)
        {
            Consider(api, builder, candidates, AbilityIds.ShrineSpur, attack);
            Consider(api, builder, candidates, AbilityIds.ShrineVeil, attack);
            _ = waveAtExit;
        }

        if (candidates.Count == 0)
            return false;

        // A smite is free and rare, so it goes first whenever a boss is in reach.
        if (candidates[0].Spell == AbilityIds.ShrineSmite)
            return OpenSpellBook(api, zone, candidates[0]);

        // Every bot learns a different part of the spell book first, so the seats together cover all ten cards
        // instead of all buying the same cheap ones. A card this bot has never cast still comes before a known one.
        int share = zone.Zone % 3;
        var mine = new List<AiCast>(4);
        foreach (AiCast candidate in candidates)
        {
            string name = ShrineName(candidate.Spell);
            if (zone.AiSpellUse.ContainsKey(name))
                continue;

            if (ShrineCardIndex(candidate.Spell) % 3 == share)
                mine.Add(candidate);
        }

        List<AiCast> pool = mine;
        if (pool.Count == 0)
        {
            // Nothing of its own to learn right now: hold the mana for it, and only fall back to a card it already
            // knows once it has waited long enough.
            bool saving = HasUnseenShrine(zone)
                && api.GameElapsedTime - zone.AiLastSpellAt < AiShrineSaveSeconds;
            if (saving)
                return false;

            foreach (AiCast candidate in candidates)
            {
                if (zone.AiSpellUse.ContainsKey(ShrineName(candidate.Spell)))
                    pool.Add(candidate);
            }

            if (pool.Count == 0)
                pool = candidates;
        }

        return OpenSpellBook(api, zone, pool[api.RandomInt(0, pool.Count - 1)]);
    }

    private bool OpenSpellBook(IGameAPI api, ZoneState zone, AiCast cast)
    {
        zone.AiPending = cast;
        zone.AiBookUntil = api.GameElapsedTime + AiBookSeconds;
        api.CastAbility(zone.Builder, AbilityIds.SpellBook, zone.Builder.Position);
        AiActed(zone, api);
        return true;
    }

    private static void Consider(IGameAPI api, UnitId builder, List<AiCast> candidates, string spell, Vector3 point)
    {
        if (api.GetAbilityCooldown(builder, spell) > 0f)
            return;

        if (builder.Mana < ShrineManaCost(spell) + 1f)
            return;

        candidates.Add(new AiCast { Spell = spell, Point = point });
    }

    private static int ShrineCardIndex(string spell)
    {
        for (int index = 0; index < ShrineCards.Length; index++)
        {
            if (ShrineCards[index] == spell)
                return index;
        }

        return -1;
    }

    private static bool HasUnseenShrine(ZoneState zone)
    {
        foreach (string card in ShrineCards)
        {
            if (!zone.AiSpellUse.ContainsKey(ShrineName(card)))
                return true;
        }

        return false;
    }

    private static string ShrineName(string spell) =>
        spell.StartsWith("ability/shrine_", StringComparison.Ordinal) ? spell[15..] : spell;

    private static int ShrineManaCost(string spell) => spell switch
    {
        AbilityIds.ShrineChainsOfTheDeep => 60,
        AbilityIds.ShrineGraveweight => 120,
        AbilityIds.ShrineEmberfall => 180,
        AbilityIds.ShrineSunder => 240,
        AbilityIds.ShrineFervor => 300,
        AbilityIds.ShrineUnmake => 360,
        AbilityIds.ShrineSpur => 420,
        AbilityIds.ShrineVeil => 480,
        AbilityIds.ShrineLengthenTheRoad => 540,
        AbilityIds.ShrineHoldTheGate => 600,
        _ => 0,
    };

    private bool TryFindSmiteTarget(IGameAPI api, ZoneState zone, out Vector3 point, out UnitId copy)
    {
        point = default;
        copy = UnitId.Invalid;

        if (!_boss.Alive || _boss.PoolMax <= 0f)
            return false;

        // Each bot rolls its own health share for every boss, between 5% and 20%, and holds the smite until the
        // shared boss pool falls to that share.
        if (zone.AiSmiteBoss != _boss.Serial)
        {
            zone.AiSmiteBoss = _boss.Serial;
            zone.AiSmitePercent = api.RandomInt(AiSmiteMinPercent, AiSmiteMaxPercent);
        }

        if (!SmiteArmed(zone))
            return false;

        UnitId builder = zone.Builder;
        if (builder.IsDead || api.GetAbilityCooldown(builder, AbilityIds.ShrineSmite) > 0f)
            return false;

        foreach (UnitId candidate in _boss.Copies)
        {
            if (candidate.IsDead)
                continue;
            if (Vector3.Distance(candidate.Position, builder.Position) > AiSmiteReach)
                continue;

            point = candidate.Position;
            copy = candidate;
            return true;
        }

        return false;
    }

    // True once the shared boss pool has fallen to the health share this bot rolled for the current boss and the
    // bot has not spent its smite on that boss yet.
    private bool SmiteArmed(ZoneState zone)
    {
        if (!_boss.Alive || _boss.PoolMax <= 0f || _boss.Serial <= 0)
            return false;
        if (zone.AiSmiteBoss != _boss.Serial || zone.AiSmiteCastBoss == _boss.Serial)
            return false;

        return _boss.Pool <= _boss.PoolMax * zone.AiSmitePercent / 100f;
    }

    // While the smite is armed the builder flies at the boss copy in its own maze, so the smite is in reach at the
    // boss health the bot picked.
    private void RunAiSmiteChase(IGameAPI api, ZoneState zone)
    {
        if (!SmiteArmed(zone))
            return;

        UnitId builder = zone.Builder;
        if (builder.IsDead)
            return;

        foreach (CreepState creep in _creeps)
        {
            if (!creep.IsBoss || creep.Zone != zone.Zone || creep.Unit.IsDead)
                continue;
            if (Vector3.Distance(creep.Unit.Position, builder.Position) <= AiSmiteReach * 0.75f)
                return;

            api.IssueMoveOrder(builder, new Vector3(creep.Unit.Position.X, 0f, creep.Unit.Position.Z));
            AiActed(zone, api);
            return;
        }
    }

    // One open draft at a time: take the blueprint the bot placed (or the one the engine's own opponent left), then
    // pick the best of its three cards. A blueprint that stays standing still is resolved by hand so the bot cannot
    // stall if the host refuses the card.
    private bool RunAiDraft(IGameAPI api, ZoneState zone)
    {
        PlayerId player = api.GetPlayer(zone.Index);
        float now = api.GameElapsedTime;

        BlueprintState? blueprint = FirstBlueprintOf(zone);
        if (blueprint == null)
        {
            if (FreeFood(api, zone.Index) <= 0 || player.Gold < BlueprintGoldCost(zone))
                return false;
            if (!TryPickBuildSpot(api, zone, out Vector2 spot))
                return false;

            UnitId site = api.SpawnUnitForPlayer(BuildingIds.Blueprint, spot, zone.Index, false, false);
            if (!site.IsValid || site.IsDead)
                return false;

            blueprint = EnsureBlueprint(api, site, charge: true);
            if (blueprint == null)
                return false;

            zone.AiBlueprintAt = now;
        }

        if (zone.AiBlueprintAt <= 0f)
            zone.AiBlueprintAt = now;

        if (blueprint.Options.Count == 0)
            return false;

        bool stale = now - zone.AiBlueprintAt >= AiVerifySeconds * 2f;

        int soldier = BestSoldierOption(zone, blueprint);
        int score = SoldierFitScore(zone, soldier);
        int rerollCap = player.Wood >= AiRichWood ? AiRichRerolls : AiMaxRerolls;
        bool weak = score < AiWeakDraftScore;
        bool rich = player.Wood >= AiRichWood;
        float reroll = RerollWoodCost;
        // A weak draft may spend saved food wood for a cheap reroll, but never the wood kept for a merge.
        // Spare wood rerolls above every reserve.
        float mergeReserve = TowersOf(zone) >= AiMergeFloor && TryFindMergePair(zone, out _, out _)
            ? MergeWoodCost : 0f;
        float floor = weak ? reroll + mergeReserve : reroll + AiWoodReserve(api, zone);
        if ((weak || rich)
            && blueprint.Rerolls < rerollCap
            && player.Wood >= floor)
        {
            zone.AiRerolls++;
            zone.AiBlueprintAt = now;
            api.CastAbility(blueprint.Unit, AbilityIds.RerollTowers, blueprint.Unit.Position);
            AiActed(zone, api);
            return true;
        }

        zone.AiDrafts++;

        if (stale)
        {
            zone.AiFallbacks++;
            HandleSoldierCard(api, blueprint.Unit, MapContent.SoldierCards[soldier]);
            AiActed(zone, api);
            return true;
        }

        api.CastAbility(blueprint.Unit, MapContent.SoldierCards[soldier], blueprint.Unit.Position);
        AiActed(zone, api);
        return true;
    }

    private BlueprintState? FirstBlueprintOf(ZoneState zone)
    {
        foreach (BlueprintState blueprint in _blueprints)
        {
            if (blueprint.Owner == zone.Index && !blueprint.Unit.IsDead)
                return blueprint;
        }

        return null;
    }

    // The bot buys food as soon as it can pay the gold and wood price, still keep gold for a tower, and has
    // somewhere to build. The purchase is the avatar's own card; a refused card is retried through the map handler.
    private bool RunAiBuyFood(IGameAPI api, ZoneState zone, PlayerId player)
    {
        if (AtMaxFood(api, zone.Index))
            return false;

        float now = api.GameElapsedTime;

        if (zone.AiFoodCap >= 0)
        {
            if (now - zone.AiFoodTriedAt < AiVerifySeconds)
                return false;

            bool bought = player.GetMaxPopulation() > zone.AiFoodCap;
            zone.AiFoodCap = -1;
            if (!bought)
            {
                zone.AiFallbacks++;
                HandleBuyFood(api, zone.Builder);
                AiActed(zone, api);
                return true;
            }
        }

        if (zone.SpellBookOpen || zone.Builder.IsDead)
            return false;

        float cost = FoodGoldCost(zone);
        if (player.Gold < cost + BlueprintGoldCost(zone) || player.Wood < FoodWoodCost(zone))
            return false;

        int free = FreeFood(api, zone.Index);
        bool room = HasFreeSpot(zone);
        if (!room)
            return false;

        if (free >= 2 && player.Gold < cost * 2f)
            return false;

        zone.AiFoodCap = player.GetMaxPopulation();
        zone.AiFoodTriedAt = now;
        zone.AiFoodBuys++;
        api.CastAbility(zone.Builder, AbilityIds.BuyFood, zone.Builder.Position);
        AiActed(zone, api);
        return true;
    }

    // Selling is the way out of a full maze or a food-capped board. Blueprints and food grow more expensive, so a
    // bot does not sell just because its purse is empty; that only loses gold on every cycle.
    private bool RunAiSell(IGameAPI api, ZoneState zone, PlayerId player)
    {
        float now = api.GameElapsedTime;
        if (now < zone.AiSellAt)
            return false;

        if (TowersOf(zone) <= AiSellFloor)
            return false;

        bool noFood = FreeFood(api, zone.Index) <= 0;
        bool mazeFull = !HasFreeSpot(zone);
        bool foodCapped = noFood
            && (AtMaxFood(api, zone.Index) || player.Gold < FoodGoldCost(zone));
        if (!mazeFull && !foodCapped)
            return false;
        if (TryFindMergePair(zone, out _, out _))
            return false;
        if (player.Gold < BlueprintGoldCost(zone))
            return false;

        SoldierState? victim = CheapestTowerOf(zone);
        if (victim == null)
            return false;

        zone.AiSellAt = now + 120f;
        zone.AiSells++;
        api.CastAbility(victim.Unit, AbilityIds.SellTower, victim.Unit.Position);
        AiActed(zone, api);
        return true;
    }

    private bool RunAiMerge(IGameAPI api, ZoneState zone)
    {
        float now = api.GameElapsedTime;
        if (now < zone.AiMergeAt)
            return false;
        zone.AiMergeAt = now + 8f;

        if (TowersOf(zone) < AiMergeFloor)
            return false;
        if (api.GetPlayer(zone.Index).Wood < MergeWoodCost)
            return false;

        if (!TryFindMergePair(zone, out SoldierState? source, out SoldierState? target))
            return false;

        zone.AiMerges++;
        HandleMergeUnits(api, source!.Unit, target!.Unit);
        AiActed(zone, api);
        return true;
    }

    private bool TryFindMergePair(ZoneState zone, out SoldierState? source, out SoldierState? target)
    {
        source = null;
        target = null;
        foreach (SoldierState first in _soldiers)
        {
            if (!IsLiveTower(zone, first) || UnitLevel(first.Unit) >= MaxHeroLevel)
                continue;

            foreach (SoldierState second in _soldiers)
            {
                if (second == first || !IsLiveTower(zone, second))
                    continue;
                if (second.Unit.TemplateID != first.Unit.TemplateID)
                    continue;
                if (UnitLevel(second.Unit) != UnitLevel(first.Unit))
                    continue;

                source = first;
                target = second;
                return true;
            }
        }

        return false;
    }

    // Wood the bot keeps back for the next food purchase and for a merge it already has the towers for.
    private float AiWoodReserve(IGameAPI api, ZoneState zone)
    {
        float reserve = AtMaxFood(api, zone.Index) ? 0f : FoodWoodCost(zone);
        if (TowersOf(zone) >= AiMergeFloor && TryFindMergePair(zone, out _, out _))
            reserve += MergeWoodCost;
        return reserve;
    }

    private bool RunAiSwap(IGameAPI api, ZoneState zone)
    {
        float now = api.GameElapsedTime;
        if (now < zone.SwapReadyAt || now < zone.AiSwapAt)
            return false;
        if (TowersOf(zone) < 2)
            return false;
        if (api.GetPlayer(zone.Index).Wood < SwapWoodCost + AiWoodReserve(api, zone))
            return false;
        if (api.RandomInt(0, 99) >= (int)(AiSwapChance * 100f))
            return false;

        SoldierState? first = null;
        SoldierState? second = null;
        foreach (SoldierState soldier in _soldiers)
        {
            if (!IsLiveTower(zone, soldier))
                continue;

            if (first == null)
            {
                first = soldier;
                continue;
            }

            second = soldier;
            break;
        }

        if (first == null || second == null)
            return false;

        zone.AiSwapAt = now + 20f;
        zone.AiSwaps++;
        HandleSwapSoldiers(api, first.Unit, second.Unit);
        AiActed(zone, api);
        return true;
    }

    private static bool IsLiveTower(ZoneState zone, SoldierState soldier) =>
        soldier.Owner == zone.Index && soldier.Active && !soldier.Unit.IsDead;

    private int TowersOf(ZoneState zone)
    {
        int count = 0;
        foreach (SoldierState soldier in _soldiers)
        {
            if (IsLiveTower(zone, soldier))
                count++;
        }

        return count;
    }

    private SoldierState? CheapestTowerOf(ZoneState zone)
    {
        SoldierState? best = null;
        foreach (SoldierState soldier in _soldiers)
        {
            if (!IsLiveTower(zone, soldier))
                continue;
            if (best == null || soldier.PaidGold < best.PaidGold)
                best = soldier;
        }

        return best;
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

    // Every passive and tower ability unlocks only while all named soldiers of its recipe stand on the board.
    // A new tower scores for each recipe it completes or moves one missing soldier from complete; a duplicate
    // scores for the merge it enables instead, because a second copy adds no recipe ingredient.
    private int SoldierFitScore(ZoneState zone, int soldierIndex)
    {
        SoldierDef def = MapContent.Soldiers[soldierIndex];
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (SoldierState soldier in _soldiers)
        {
            if (IsLiveTower(zone, soldier))
                present.Add(soldier.Def.Slug);
        }

        if (present.Contains(def.Slug))
            return CanMergeSlug(zone, def.Slug) ? 13 : 2;

        int score = 4;
        var seenPassives = new HashSet<CreepPassive>();
        var seenAbilities = new HashSet<TowerAbility>();
        foreach (SoldierState soldier in _soldiers)
        {
            if (!IsLiveTower(zone, soldier))
                continue;
            score += ScoreSoldierEffects(soldier.Def, present, def.Slug, seenPassives, seenAbilities);
        }

        score += ScoreSoldierEffects(def, present, def.Slug, seenPassives, seenAbilities);
        return score;
    }

    private bool CanMergeSlug(ZoneState zone, string slug)
    {
        foreach (SoldierState soldier in _soldiers)
        {
            if (IsLiveTower(zone, soldier) && soldier.Def.Slug == slug && UnitLevel(soldier.Unit) < MaxHeroLevel)
                return true;
        }

        return false;
    }

    private static int ScoreSoldierEffects(SoldierDef def, HashSet<string> present, string candidate,
        HashSet<CreepPassive> seenPassives, HashSet<TowerAbility> seenAbilities)
    {
        int score = 0;
        foreach (CreepPassive passive in def.Passives)
        {
            if (!seenPassives.Add(passive))
                continue;
            if (AbilitySynergy.Passives.TryGetValue(passive, out string[]? recipe))
                score += ScoreRecipe(recipe, present, candidate, 4, 1);
        }

        foreach (TowerAbility ability in def.Abilities)
        {
            if (!seenAbilities.Add(ability))
                continue;
            if (AbilitySynergy.Abilities.TryGetValue(ability, out string[]? recipe))
                score += ScoreRecipe(recipe, present, candidate, 6, 2);
        }

        return score;
    }

    private static int ScoreRecipe(string[] recipe, HashSet<string> present, string candidate,
        int unlockWeight, int partialWeight)
    {
        if (recipe.Length < 2 || present.Contains(candidate))
            return 0;

        bool hasCandidate = false;
        int missing = 0;
        foreach (string slug in recipe)
        {
            if (slug == candidate)
            {
                hasCandidate = true;
                continue;
            }

            if (!present.Contains(slug))
                missing++;
        }

        if (!hasCandidate)
            return 0;
        if (missing == 0)
            return unlockWeight;
        if (missing == 1)
            return partialWeight;
        return 0;
    }

    // Equipping follows the engine rule: a tower has no slot at level 1, one at level 3 and three at level 9.
    // A matching sigil fills the slot first; other carried stat items fill any remaining open slot.
    private bool RunAiEquipItems(IGameAPI api, ZoneState zone)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead)
            return false;

        bool acted = false;
        for (int pass = 0; pass < BuilderInventorySlots; pass++)
        {
            if (!TryAiEquipOne(api, zone, builder))
                break;
            acted = true;
        }

        if (acted)
            AiActed(zone, api);
        return acted;
    }

    private bool TryAiEquipOne(IGameAPI api, ZoneState zone, UnitId builder)
    {
        IReadOnlyList<string> items = api.GetUnitItems(builder);

        foreach (string itemId in items)
        {
            if (!IsSigil(itemId))
                continue;

            string slug = itemId[SigilPrefix.Length..];
            SoldierState? target = null;
            foreach (SoldierState soldier in _soldiers)
            {
                if (!IsLiveTower(zone, soldier) || soldier.Def.Slug != slug)
                    continue;
                if (api.UnitHasItem(soldier.Unit, itemId) || FreeTowerInventorySlots(api, soldier) <= 0)
                    continue;
                if (target == null || UnitLevel(soldier.Unit) > UnitLevel(target.Unit))
                    target = soldier;
            }

            if (target != null && TryAiMoveItem(api, builder, target.Unit, itemId))
            {
                zone.AiEquips++;
                return true;
            }
        }

        foreach (string itemId in items)
        {
            if (IsSigil(itemId) || MapContent.StatItem(itemId) == null)
                continue;

            SoldierState? target = null;
            foreach (SoldierState soldier in _soldiers)
            {
                if (!IsLiveTower(zone, soldier) || FreeTowerInventorySlots(api, soldier) <= 0)
                    continue;
                if (api.UnitHasItem(soldier.Unit, itemId))
                    continue;
                if (target == null || UnitLevel(soldier.Unit) > UnitLevel(target.Unit))
                    target = soldier;
            }

            if (target != null && TryAiMoveItem(api, builder, target.Unit, itemId))
            {
                zone.AiEquips++;
                return true;
            }
        }

        return false;
    }

    private static int FreeTowerInventorySlots(IGameAPI api, SoldierState soldier)
    {
        int unlocked = InventorySlotsForLevel(UnitLevel(soldier.Unit));
        if (unlocked <= 0)
            return 0;
        return Math.Max(0, unlocked - api.GetUnitItems(soldier.Unit).Count);
    }

    private static bool TryAiMoveItem(IGameAPI api, UnitId from, UnitId to, string itemId)
    {
        if (from.IsDead || to.IsDead)
            return false;

        int charges = Math.Max(1, api.GetUnitItemCharges(from, itemId));
        Vector3 at = to.Position;
        LootItemId loot = api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), 1, ItemLifetimeSeconds);
        if (!loot.IsValid)
            return false;

        if (!api.CollectLootItem(loot.Value, to))
        {
            if (!loot.IsDespawned)
                api.RemoveLootItem(loot.Value);
            return false;
        }

        if (charges <= 1)
            api.RemoveItemFromUnit(from, itemId);
        else
            api.SetUnitItemCharges(from, itemId, charges - 1);
        return true;
    }

    private bool HasSigilTarget(IGameAPI api, ZoneState zone, string itemId)
    {
        string slug = itemId[SigilPrefix.Length..];
        foreach (SoldierState soldier in _soldiers)
        {
            if (!IsLiveTower(zone, soldier) || soldier.Def.Slug != slug)
                continue;
            if (!api.UnitHasItem(soldier.Unit, itemId))
                return true;
        }

        return false;
    }

    private bool HasOpenTowerSlot(IGameAPI api, ZoneState zone)
    {
        foreach (SoldierState soldier in _soldiers)
        {
            if (IsLiveTower(zone, soldier) && FreeTowerInventorySlots(api, soldier) > 0)
                return true;
        }

        return false;
    }

    // A sigil with no matching tower only takes up a builder slot. Re-roll it for a small wood cost when
    // wood is not needed for a merge. Other items wait for a tower slot or a merge to open.
    private bool RunAiRerollItem(IGameAPI api, ZoneState zone, PlayerId player)
    {
        UnitId builder = zone.Builder;
        if (builder.IsDead || zone.SpellBookOpen)
            return false;

        float now = api.GameElapsedTime;
        if (now < zone.AiItemRerollAt)
            return false;
        if (player.Wood < ItemRerollWoodCost + AiWoodReserve(api, zone))
            return false;

        IReadOnlyList<string> items = api.GetUnitItems(builder);
        for (int index = 0; index < items.Count; index++)
        {
            string itemId = items[index];
            if (!IsSigil(itemId) || HasSigilTarget(api, zone, itemId))
                continue;
            if (api.GetUnitItemCharges(builder, itemId) > 1)
                continue;

            zone.AiItemRerollAt = now + AiItemRerollDelay;
            zone.AiItemRerolls++;
            HandleRerollItem(api, builder, index);
            AiActed(zone, api);
            return true;
        }

        return false;
    }

    // Save past the next blueprint and food cost before buying an item. The purchase is the builder's own
    // card; the next think equips the item on a tower with an open slot.
    private bool RunAiBuyItem(IGameAPI api, ZoneState zone, PlayerId player)
    {
        UnitId builder = zone.Builder;
        if (zone.SpellBookOpen || builder.IsDead)
            return false;
        if (BuilderInventoryFull(api, builder) || !HasOpenTowerSlot(api, zone))
            return false;

        if (TowersOf(zone) < AiItemTowerFloor && !AtMaxFood(api, zone.Index))
            return false;
        if (player.Gold < PurchaseItemGoldCost(zone) + BlueprintGoldCost(zone))
            return false;

        zone.AiItemBuys++;
        api.CastAbility(builder, AbilityIds.PurchaseRandomItem, builder.Position);
        AiActed(zone, api);
        return true;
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
