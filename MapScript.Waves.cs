using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>Waves: the spawn order, the walk down the road, leaks, lives, elimination and the boss.</summary>
public partial class MapScript
{
    // A creep only gets a new order when it enters the next box, so one pinned on a maze corner would stand there for
    // the rest of the match. This much movement clears it; this long without any gets its order again, and this long
    // without any still sets it down on the box it was walking to, which is road by construction.
    private const float StallMoveDistance = 0.35f;
    private const float StallReorderSeconds = 3f;
    private const float StallRecoverSeconds = 8f;

    /// <summary>How close a tower has to stand to a build location to be the tower that location sends for.</summary>
    private const float BuildSpotRadius = 2.5f;

    private void UpdateSpawning(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            if (zone.Resting)
            {
                zone.RestTimer -= delta;
                if (zone.RestTimer > 0f)
                    continue;
                BeginWave(api, zone);
                continue;
            }

            zone.SpawnTimer -= delta;
            if (zone.SpawnTimer > 0f)
                continue;

            AdvanceWave(api, zone);
        }
    }

    /// <summary>
    /// Walks the wave cursor one step: the platforms in authored order, each platform's build locations in order, and
    /// each tower's star copies one after another. A creep leaves every slot cadence and the cursor pauses a platform
    /// cadence when it moves to the next platform, which is the rhythm the map's dials are written against; an empty
    /// location costs nothing, so a sparse board sends its wave sooner instead of waiting out slots nobody filled.
    /// </summary>
    private void AdvanceWave(IGameAPI api, ZoneState zone)
    {
        ZoneRoad road = _roads[zone.Zone];
        while (true)
        {
            if (zone.SpawnPlatform >= road.Platforms.Length)
            {
                EndWave(api, zone);
                return;
            }

            Vector2[] platform = road.Platforms[zone.SpawnPlatform];
            if (zone.SpawnPad >= platform.Length)
            {
                zone.SpawnPlatform++;
                zone.SpawnPad = 0;
                zone.SpawnCopy = 0;

                if (zone.SpawnPlatform >= road.Platforms.Length)
                {
                    EndWave(api, zone);
                    return;
                }

                zone.SpawnTimer = PlatformDelay;
                return;
            }

            TowerState? tower = TowerOnPad(zone, platform[zone.SpawnPad]);
            if (tower == null || zone.SpawnCopy >= tower.Stars)
            {
                zone.SpawnPad++;
                zone.SpawnCopy = 0;
                continue;
            }

            SpawnCreepOfTower(api, zone, tower);
            zone.SpawnCopy++;
            zone.SpawnTimer = SlotDelay;
            return;
        }
    }

    /// <summary>The finished tower standing on one authored build location, or null when that location is empty.</summary>
    private TowerState? TowerOnPad(ZoneState zone, Vector2 pad)
    {
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || !tower.Active || tower.Unit.IsDead)
                continue;

            float dx = tower.Unit.Position.X - pad.X;
            float dz = tower.Unit.Position.Z - pad.Y;
            if ((dx * dx) + (dz * dz) < BuildSpotRadius * BuildSpotRadius)
                return tower;
        }

        return null;
    }

    private void BeginWave(IGameAPI api, ZoneState zone)
    {
        zone.Resting = false;
        zone.Waves++;
        zone.LeakedThisWave = false;
        zone.SpawnPlatform = 0;
        zone.SpawnPad = 0;
        zone.SpawnCopy = 0;
        zone.SpawnTimer = 0f;

        float gold = GoldPerWave * zone.Waves * (1f + StreakGoldBonus * zone.Streak);
        api.AdjustPlayerGold(zone.Index, gold);
        api.AdjustPlayerWood(zone.Index, WoodPerWave);

        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || tower.Unit.IsDead)
                continue;
            api.SetUnitExperience(tower.Unit, tower.Unit.Experience + XpPerWave);
            tower.Level = tower.Unit.Level;
        }

        RecomputeAllTiers(api);

        if (zone.Waves % BossEveryWaves == 0)
            SpawnBoss(api, zone);
    }

    private void EndWave(IGameAPI api, ZoneState zone)
    {
        zone.Resting = true;
        zone.RestTimer = RestBetweenWaves;

        // A wave survived without a leak lengthens the streak, which is the bonus the next wave's gold is paid at.
        // Nothing ever lengthened it before, so the bonus on being leak free never actually paid anything.
        if (!zone.LeakedThisWave)
            zone.Streak++;

        // Interest is one percent of what each purse is still holding, paid in the currency that was banked: gold earns
        // gold and wood earns wood. Paying one percent of the combined total into both purses charged the player for
        // every coin twice and minted wood — the scarcest resource in the match — out of gold, which also made star and
        // food purchases cheaper than the design's economy intends.
        PlayerId player = api.GetPlayer(zone.Index);
        float goldInterest = player.Gold * InterestRate;
        float woodInterest = player.Wood * InterestRate;
        if (goldInterest > 0f)
            api.AdjustPlayerGold(zone.Index, goldInterest);
        if (woodInterest > 0f)
            api.AdjustPlayerWood(zone.Index, woodInterest);
    }

    private void SpawnCreepOfTower(IGameAPI api, ZoneState zone, TowerState tower)
    {
        if (tower.CreepIndex < 0)
            return;

        int target = PickTargetZone(zone);
        if (target < 0)
            return;

        CreepDef creep = MapContent.Creeps[tower.CreepIndex];
        Vector3 start = SpawnPoint(target);

        UnitId unit = api.SpawnUnitForPlayer(creep.UnitId, new Vector2(start.X, start.Z), CreepOwnerFor(zone.Index), false, true);
        if (unit.IsDead)
            return;

        // The creep is stated in the sending seat's colour, not left to its stand-in's palette colour. The statement only
        // holds until the client finishes loading the model, when it paints the owner's colour again, so UpdateCreeps keeps
        // restating it for a few seconds after the spawn. The mesh has to carry a player mask for the colour to show at all:
        // IgnorePlayerColor only decides whether a mask the model has is used, so every draftable mesh must be team-coloured.
        float now = api.GameElapsedTime;
        api.SetUnitColor(unit, zone.Color);

        int level = Math.Max(1, tower.Level);
        api.SetUnitLevel(unit, level);
        api.SetUnitCustomData(unit, "tm_kind", "creep");
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());

        // The tower's soulbound item: one attribute, one stack per tower hero level.
        api.AddItemToUnitWithCharges(unit, tower.Def.SoulItemId, level);
        api.AddStatModifier(unit, tower.Def.Grants, false, MapContent.SoulboundPerLevel * level, "tm_soulbound");

        api.IssueMoveOrder(unit, StepPoint(target, 0));
        zone.Sent++;

        _creeps.Add(new CreepState
        {
            Unit = unit,
            Owner = zone.Index,
            Zone = target,
            Waypoint = 0,
            Def = creep,
            Level = level,
            CreatedAt = now,
            ColorUntil = now + CreepColorSeconds,
            ColorNextAt = now + CreepColorInterval,
            StallAnchor = start,
        });
    }

    /// <summary>
    /// Walks a creep that has stopped moving back onto its road: a shove that cost it its order is answered by giving
    /// the order again, and a body still standing where it was is set down on the box it was walking to.
    /// </summary>
    private void RecoverStalledCreep(IGameAPI api, CreepState creep, float delta, float now, Vector3 here)
    {
        if (Vector3.Distance(here, creep.StallAnchor) > StallMoveDistance)
        {
            creep.StallAnchor = here;
            creep.StallTime = 0f;
            creep.StallReordered = false;
            return;
        }

        creep.StallTime += delta;
        if (creep.StallTime >= StallRecoverSeconds)
        {
            // A creep under control is standing still because a tower is holding it there, and a rooted or muted body
            // covers less than StallMoveDistance in the window by design. Teleporting it to the next box handed the
            // control board's work straight back to the creep it had stopped, so while anything is holding the body the
            // clock is cleared and the creep is left where the towers put it.
            if (IsHeld(creep, now))
            {
                creep.StallTime = 0f;
                return;
            }

            Vector3 point = StepPoint(creep.Zone, creep.Waypoint);
            api.TeleportUnit(creep.Unit, point);
            creep.StallAnchor = point;
            creep.StallTime = 0f;
            creep.StallReordered = false;
            _diagUnstickTeleports++;
            return;
        }

        if (creep.StallTime >= StallReorderSeconds && !creep.StallReordered)
        {
            creep.StallReordered = true;
            api.IssueMoveOrder(creep.Unit, StepPoint(creep.Zone, creep.Waypoint));
            _diagUnstickReorders++;
        }
    }

    /// <summary>
    /// True while a control effect, rather than the terrain, is what keeps the creep from moving: a stun still running, or
    /// one of the map's slow buffs on the body.
    /// </summary>
    private static bool IsHeld(CreepState creep, float now)
    {
        if (now < creep.HeldUntil)
            return true;

        return creep.Unit.HasBuff("tm_slow") || creep.Unit.HasBuff("tm_heavy");
    }

    /// <summary>
    /// Stuns a creep and records how long the body is meant to stand still, so the unstick heuristic does not read a hold
    /// as a stuck creep and undo the control that put it there.
    /// </summary>
    private void HoldCreep(IGameAPI api, UnitId unit, float seconds)
    {
        api.StunUnit(unit, seconds);
        if (CreepOf(unit) is { } creep)
            creep.HeldUntil = Math.Max(creep.HeldUntil, api.GameElapsedTime + seconds);
    }

    /// <summary>
    /// Pairs every live player with one opponent: the next one round the seat ring that neither an ally nor another
    /// player's target. Every player therefore attacks exactly one player and is attacked by exactly one, which turns
    /// the ring into a matching instead of stacking a whole team onto one maze. Free-for-all keeps its 0 -> 1 -> 2 -> 3
    /// -> 0 ring, and a 2v2 pairs each ally with a different enemy. Seat order decides who draws first, so the earliest
    /// seat takes the nearest enemy it can reach and the next one takes the enemy still free.
    /// </summary>
    private void RecomputeTargets()
    {
        foreach (ZoneState zone in _zones)
            zone.Target = -1;

        foreach (ZoneState zone in _zones)
        {
            if (!zone.Eliminated)
                zone.Target = NearestFreeOpponent(zone, true);
        }

        // Uneven teams cannot be paired one-to-one, and the surplus player must still have somewhere to send its
        // creeps: it joins the attack on the nearest enemy maze rather than sitting the round out.
        foreach (ZoneState zone in _zones)
        {
            if (!zone.Eliminated && zone.Target < 0)
                zone.Target = NearestFreeOpponent(zone, false);
        }
    }

    /// <summary>
    /// The closest live enemy zone walking the ring, counting a zone as free only when <paramref name="freeOnly"/> is
    /// set and no other player already attacks it. -1 leaves the player with no opponent at all.
    /// </summary>
    private int NearestFreeOpponent(ZoneState zone, bool freeOnly)
    {
        for (int offset = 1; offset <= ZoneCount; offset++)
        {
            int candidate = (zone.Zone + offset) % ZoneCount;
            ZoneState? other = ZoneByZone(candidate);
            if (other == null || other.Eliminated || other.Team == zone.Team)
                continue;
            if (freeOnly && TargetedByAnyoneElse(candidate, zone))
                continue;
            return candidate;
        }

        return -1;
    }

    private bool TargetedByAnyoneElse(int candidate, ZoneState zone)
    {
        foreach (ZoneState other in _zones)
        {
            if (other != zone && other.Target == candidate)
                return true;
        }

        return false;
    }

    /// <summary>The zone this player is pointed at, or -1 when every other team is gone.</summary>
    private int PickTargetZone(ZoneState zone)
    {
        ZoneState? target = zone.Target >= 0 ? ZoneByZone(zone.Target) : null;
        if (target == null || target.Eliminated)
        {
            RecomputeTargets();
            target = zone.Target >= 0 ? ZoneByZone(zone.Target) : null;
        }

        return target != null && !target.Eliminated ? zone.Target : -1;
    }

    /// <summary>
    /// The maze a leaked creep walks next: the next zone of the maze it just leaked out of, or that zone again when it
    /// has no ally. A creep is only ever walked into an enemy's maze, so a leak never hands it to anyone on its own
    /// side; in free-for-all it simply runs the same maze again.
    /// </summary>
    private int NextLeakZone(ZoneState defender)
    {
        for (int offset = 1; offset <= ZoneCount; offset++)
        {
            int candidate = (defender.Zone + offset) % ZoneCount;
            ZoneState? other = ZoneByZone(candidate);
            if (other == null || other.Eliminated)
                continue;
            if (other.Team != defender.Team)
                continue;
            return candidate;
        }

        return defender.Zone;
    }

    private void UpdateCreeps(IGameAPI api, float delta)
    {
        float now = api.GameElapsedTime;
        for (int index = _creeps.Count - 1; index >= 0; index--)
        {
            CreepState creep = _creeps[index];
            if (creep.Unit.IsDead)
            {
                _creeps.RemoveAt(index);
                continue;
            }

            // The client repaints a unit's player colour when its model finishes loading, which lands after the spawn order,
            // so the seat's colour is said again until the model is surely in place.
            if (now < creep.ColorUntil && now >= creep.ColorNextAt)
            {
                api.SetUnitColor(creep.Unit, SeatColorOf(api, creep.Owner));
                creep.ColorNextAt = now + CreepColorInterval;
            }

            if (creep.VeilUntil > 0f && now > creep.VeilUntil)
            {
                api.SetUnitInvulnerable(creep.Unit, false);
                creep.VeilUntil = 0f;
            }

            if (!creep.IsBoss)
                ApplyCreepPassive(api, creep, now);

            Vector3 position = creep.Unit.Position;
            RecoverStalledCreep(api, creep, delta, now, position);

            if (!ReachedStep(creep.Zone, creep.Waypoint, position))
                continue;

            creep.Waypoint++;
            if (creep.Waypoint >= RoadSteps.Length)
            {
                Leak(api, creep);
                continue;
            }

            api.IssueMoveOrder(creep.Unit, StepPoint(creep.Zone, creep.Waypoint));
        }
    }

    private void Leak(IGameAPI api, CreepState creep)
    {
        ZoneState? defender = ZoneByZone(creep.Zone);
        float now = api.GameElapsedTime;

        if (defender != null && now < defender.HoldGateUntil)
        {
            // Hold the Gate: the creep is stopped at the exit and cannot leak for the spell's window.
            creep.Waypoint = RoadSteps.Length - 2;
            api.TeleportUnit(creep.Unit, StepPoint(creep.Zone, creep.Waypoint));
            api.IssueMoveOrder(creep.Unit, StepPoint(creep.Zone, RoadSteps.Length - 1));
            return;
        }

        if (creep.IsBoss)
        {
            _diagLeaks++;
            int zone = defender != null ? NextLeakZone(defender) : creep.Zone;
            if (zone != creep.Zone)
                _diagLeakZoneJumps++;
            creep.Zone = zone;
            creep.Waypoint = 0;
            api.TeleportUnit(creep.Unit, SpawnPoint(zone));
            api.IssueMoveOrder(creep.Unit, StepPoint(zone, 0));
            return;
        }

        int damage = 1 << Math.Min(creep.Laps, 3);
        creep.Laps++;
        _diagLeaks++;

        if (defender != null)
        {
            ApplyLeakDamage(api, defender, damage);
            defender.CleanTimer = 0f;
            defender.Streak = 0;
            defender.LeakedThisWave = true;
            defender.Leaks++;
            defender.LastLeakAt = now;
        }

        ZoneState? owner = ZoneByIndex(creep.Owner);
        if (owner != null && !owner.Eliminated)
        {
            api.AdjustPlayerGold(creep.Owner, LeakGold);
            api.AdjustPlayerWood(creep.Owner, LeakWood);
        }

        ZoneState? from = ZoneByZone(creep.Zone);
        int nextZone = from != null ? NextLeakZone(from) : creep.Zone;
        if (nextZone != creep.Zone)
            _diagLeakZoneJumps++;

        creep.Zone = nextZone;
        creep.Waypoint = 0;
        api.TeleportUnit(creep.Unit, SpawnPoint(nextZone));
        api.IssueMoveOrder(creep.Unit, StepPoint(nextZone, 0));
    }

    /// <summary>
    /// A leak costs the defending team, not one of its zones: the pool is one counter the whole team shares, so a leak
    /// is subtracted once and every zone of that team states the same number. Spending the last of it clears every zone
    /// the team owns at once.
    /// </summary>
    private void ApplyLeakDamage(IGameAPI api, ZoneState defender, int damage)
    {
        ZoneState? leader = null;
        foreach (ZoneState ally in _zones)
        {
            if (ally.Team != defender.Team || ally.Eliminated)
                continue;
            leader ??= ally;
        }

        if (leader == null)
            return;

        leader.Lives = Math.Max(0, leader.Lives - damage);
        foreach (ZoneState ally in _zones)
        {
            if (ally.Team != defender.Team || ally.Eliminated)
                continue;
            ally.Lives = leader.Lives;
            ally.CleanTimer = 0f;
            ally.Streak = 0;
            ally.LeakedThisWave = true;
            api.PingPlayerMinimap(ally.Index, ally.Builder.IsDead ? Vector3.Zero : ally.Builder.Position);
        }

        if (leader.Lives <= 0)
            EliminateTeam(api, defender.Team);
    }

    private void UpdateLives(IGameAPI api, float delta)
    {
        for (int index = 0; index < _zones.Count; index++)
        {
            ZoneState zone = _zones[index];
            if (zone.Eliminated)
                continue;

            // One clock and one counter answer for a whole team, so only its first live zone runs the regen.
            bool firstOfTeam = true;
            for (int other = 0; other < index; other++)
            {
                if (!_zones[other].Eliminated && _zones[other].Team == zone.Team)
                {
                    firstOfTeam = false;
                    break;
                }
            }

            if (!firstOfTeam)
                continue;

            zone.CleanTimer += delta;
            if (zone.CleanTimer < LivesRegenSeconds)
                continue;
            zone.CleanTimer -= LivesRegenSeconds;
            int heal = Math.Max(1, (int)(StartingLives * LivesRegenFraction));
            zone.Lives = Math.Min(StartingLives, zone.Lives + heal);
            foreach (ZoneState ally in _zones)
            {
                if (ally.Team == zone.Team && !ally.Eliminated)
                    ally.Lives = zone.Lives;
            }
        }
    }

    /// <summary>Losing clears every zone the team owns and stops its spawns, exactly as one player losing clears its one zone.</summary>
    private void EliminateTeam(IGameAPI api, int team)
    {
        bool eliminatedAny = false;
        foreach (ZoneState zone in _zones)
        {
            if (zone.Team != team || zone.Eliminated)
                continue;

            eliminatedAny = true;
            zone.Eliminated = true;

            // An open book freezes the avatar's orders, and a cast from an eliminated seat is ignored, so the page has
            // to be put away here or the avatar stays frozen with no card left to close it.
            ApplySpellBookState(api, zone, false);
            zone.Lives = 0;
            zone.SpawnPlatform = 0;
            zone.SpawnPad = 0;
            zone.SpawnCopy = 0;

            foreach (TowerState tower in _towers)
            {
                if (tower.Owner == zone.Index && !tower.Unit.IsDead)
                    tower.Unit.Destroy(false, false);
            }

            foreach (CreepState creep in _creeps)
            {
                if (creep.Zone == zone.Zone && !creep.Unit.IsDead)
                    creep.Unit.Destroy(false, false);
            }

            // Whatever stood in the emptied maze leaves the bookkeeping too, so nothing keeps acting on a unit id the
            // engine is free to hand to something else.
            _towers.RemoveAll(tower => tower.Owner == zone.Index);
            _blueprints.RemoveAll(blueprint => blueprint.Owner == zone.Index);
            _creeps.RemoveAll(creep => creep.Zone == zone.Zone);

            api.TriggerPlayerDefeat(zone.Index, "Your maze was overrun.");
            api.BroadcastMessage(api.GetPlayerName(zone.Index) + " has been overrun.");
        }

        if (!eliminatedAny)
            return;

        // The board changed: everyone still playing is pointed at a fresh target that is not the empty zone.
        RecomputeTargets();
        RefreshLeaderboard(api);
        CheckVictory(api);
        PublishDiagnosticsNow(api);
    }

    private void CheckVictory(IGameAPI api)
    {
        var liveTeams = new List<int>(4);
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated || liveTeams.Contains(zone.Team))
                continue;
            liveTeams.Add(zone.Team);
        }

        if (liveTeams.Count != 1)
            return;

        foreach (ZoneState zone in _zones)
        {
            if (!zone.Eliminated)
                api.TriggerPlayerVictory(zone.Index);
        }
    }

    // ---- boss ------------------------------------------------------------------------------

    private void SpawnBoss(IGameAPI api, ZoneState zone)
    {
        if (_bossPlayer < 0 || !api.GetPlayer(_bossPlayer).IsActive)
            return;

        // Every zone reaches a boss wave on its own clock, and each of them used to summon a whole new boss while the
        // last one still walked: four bosses a round, each pooled from the health of the ones before it.
        //
        // A boss nothing can reach — a pool the mazes' towers cannot touch, or copies stuck off the walk — used to block
        // every later boss wave for the rest of the match, because this is the only place a boss is ever summoned and it
        // refused while one was alive. A boss nobody has hit for a minute is treated as unkillable and withdrawn, so the
        // next boss wave is still a boss wave; a boss that is actually being fought is never cut short.
        if (_boss.Alive)
        {
            if (api.GameElapsedTime - _boss.LastDamageAt < BossIdleSeconds)
                return;

            WithdrawBoss(api);
        }

        var drafted = new List<int>(4);
        foreach (ZoneState other in _zones)
        {
            for (int index = 0; index < other.DraftedCreeps.Length; index++)
            {
                if (other.DraftedCreeps[index] && !drafted.Contains(index))
                    drafted.Add(index);
            }
        }

        if (drafted.Count == 0)
            return;
        // RandomInt is inclusive of both ends, so the last entry is Count - 1.
        int creepIndex = drafted[api.RandomInt(0, drafted.Count - 1)];

        float pool = 0f;
        foreach (CreepState creep in _creeps)
        {
            if (creep.Unit.IsDead)
                continue;
            pool += creep.Unit.MaxHealth;
        }

        pool = Math.Max(pool, 500f);

        _boss.Alive = true;
        _boss.Pool = pool;
        _boss.PoolMax = pool;
        _boss.KillerTeam = -1;
        _boss.LastDamageAt = api.GameElapsedTime;
        _boss.Copies.Clear();

        foreach (ZoneState target in _zones)
        {
            if (target.Eliminated)
                continue;
            SpawnBossCopy(api, creepIndex, target.Zone, pool);
        }

        _diagBossSpawns++;
        api.BroadcastMessage("A boss walks the four mazes: " + MapContent.Creeps[creepIndex].Name + " (" + (int)pool + " health, shared by every copy).");
    }

    private void SpawnBossCopy(IGameAPI api, int creepIndex, int zone, float pool)
    {
        CreepDef creep = MapContent.Creeps[creepIndex];
        Vector3 start = SpawnPoint(zone);
        UnitId unit = api.SpawnUnitForPlayer(creep.UnitId, new Vector2(start.X, start.Z), _bossPlayer, false, true);
        if (unit.IsDead)
            return;

        api.SetUnitName(unit, "Boss: " + creep.Name);
        api.SetUnitScale(unit, BossScale);
        api.SetUnitMaxHealth(unit, pool);
        api.SetUnitHealth(unit, pool);
        api.SetUnitInvulnerable(unit, false);
        api.SetUnitCustomData(unit, "tm_kind", "boss");
        api.IssueMoveOrder(unit, StepPoint(zone, 0));

        _boss.Copies.Add(unit);
        _diagBossCopies++;
        _creeps.Add(new CreepState
        {
            Unit = unit,
            Owner = _bossPlayer,
            Zone = zone,
            Waypoint = 0,
            Def = creep,
            Level = 1,
            IsBoss = true,
            CreatedAt = api.GameElapsedTime,
            StallAnchor = start,
        });
    }

    private void UpdateBoss(IGameAPI api, float delta)
    {
        if (!_boss.Alive)
            return;

        for (int index = _boss.Copies.Count - 1; index >= 0; index--)
        {
            UnitId copy = _boss.Copies[index];
            if (copy.IsDead)
                _boss.Copies.RemoveAt(index);
        }

        if (_boss.Copies.Count == 0)
            _boss.Alive = false;
    }

    private UnitId BossCopyOf(UnitId unit)
    {
        if (!_boss.Alive)
            return UnitId.Invalid;
        foreach (UnitId copy in _boss.Copies)
        {
            if (copy == unit)
                return copy;
        }
        return UnitId.Invalid;
    }

    /// <summary>Every point of damage on any copy comes off one pool, and every copy shows the pool.</summary>
    private void DamageBoss(IGameAPI api, UnitId copy, UnitId attacker, float damage)
    {
        if (!_boss.Alive || damage <= 0f)
            return;

        // Boss pressure is only real if towers actually land hits on it; both totals are published so a run can tell
        // "no tower can reach the boss" from "the pool is simply too big".
        _boss.LastDamageAt = api.GameElapsedTime;
        _diagBossHits++;
        _diagBossDamage += damage;
        if (ZoneOfPlayer(attacker.Player) is { } credited)
            credited.BossDamage += damage;
        if (TowerOf(attacker) != null)
            _diagBossTowerHits++;

        _boss.Pool = Math.Max(0f, _boss.Pool - damage);
        ZoneState? owner = ZoneOfPlayer(attacker.Player);

        if (_boss.Pool > 0f)
        {
            foreach (UnitId other in _boss.Copies)
            {
                if (other.IsDead)
                    continue;
                api.SetUnitHealth(other, _boss.Pool);
            }
            return;
        }

        _boss.Alive = false;
        _boss.KillerTeam = owner?.Team ?? -1;
        foreach (UnitId other in _boss.Copies)
        {
            if (!other.IsDead)
                other.Kill(false, false);
        }
        _boss.Copies.Clear();

        AwardBossBounty(api);
    }

    /// <summary>
    /// Ends a boss that has gone unhit for a whole minute. The copies leave without a kill and nobody is paid a bounty,
    /// because an unkillable boss is a map failure rather than a victory: the point is to free the one boss slot so the
    /// next boss wave can walk.
    /// </summary>
    private void WithdrawBoss(IGameAPI api)
    {
        _boss.Alive = false;
        _boss.Pool = 0f;
        _boss.KillerTeam = -1;
        foreach (UnitId copy in _boss.Copies)
        {
            if (!copy.IsDead)
                copy.Kill(false, false);
        }
        _boss.Copies.Clear();
        api.BroadcastMessage("The boss withdraws from the mazes, unbroken.");
    }

    private void AwardBossBounty(IGameAPI api)
    {
        if (_boss.KillerTeam < 0)
            return;

        var winners = new List<ZoneState>(4);
        foreach (ZoneState zone in _zones)
        {
            if (!zone.Eliminated && zone.Team == _boss.KillerTeam)
                winners.Add(zone);
        }

        if (winners.Count == 0)
            return;

        float goldEach = BossGold / winners.Count;
        float woodEach = BossWood / winners.Count;
        foreach (ZoneState zone in winners)
        {
            api.AdjustPlayerGold(zone.Index, goldEach);
            api.AdjustPlayerWood(zone.Index, woodEach);
            foreach (TowerState tower in _towers)
            {
                if (tower.Owner != zone.Index || tower.Unit.IsDead)
                    continue;
                api.SetUnitExperience(tower.Unit, tower.Unit.Experience + BossXp);
                tower.Level = tower.Unit.Level;
            }

            api.SendMessageToPlayer(zone.Index, "Boss slain: +" + (int)goldEach + " gold, +" + (int)woodEach + " wood, +" + (int)BossXp + " XP per tower.");
        }

        api.BroadcastMessage("The boss is down. Bounty paid to team " + (_boss.KillerTeam + 1) + ".");
    }
}
