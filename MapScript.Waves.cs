using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const float StallMoveDistance = 0.35f;
    private const float StallReorderSeconds = 3f;
    private const float StallRecoverSeconds = 8f;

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

            SoldierState? soldier = SoldierOnPad(zone, platform[zone.SpawnPad]);
            if (soldier == null || zone.SpawnCopy >= UnitLevel(soldier.Unit))
            {
                zone.SpawnPad++;
                zone.SpawnCopy = 0;
                continue;
            }

            SendClone(api, zone, soldier);
            zone.SpawnCopy++;
            zone.SpawnTimer = SlotDelay;
            return;
        }
    }

    private SoldierState? SoldierOnPad(ZoneState zone, Vector2 pad)
    {
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner != zone.Index || !soldier.Active || soldier.Unit.IsDead)
                continue;

            float dx = soldier.Unit.Position.X - pad.X;
            float dz = soldier.Unit.Position.Z - pad.Y;
            if ((dx * dx) + (dz * dz) < BuildSpotRadius * BuildSpotRadius)
                return soldier;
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

        RecomputeAllTiers(api);

        if (zone.Waves % BossEveryWaves == 0)
            SpawnBoss(api, zone);
    }

    private void EndWave(IGameAPI api, ZoneState zone)
    {
        zone.Resting = true;
        zone.RestTimer = RestBetweenWaves;

        if (!zone.LeakedThisWave)
            zone.Streak++;

        PlayerId player = api.GetPlayer(zone.Index);
        float goldInterest = player.Gold * InterestRate;
        float woodInterest = player.Wood * InterestRate;
        if (goldInterest > 0f)
            api.AdjustPlayerGold(zone.Index, goldInterest);
        if (woodInterest > 0f)
            api.AdjustPlayerWood(zone.Index, woodInterest);
    }

    private void SendClone(IGameAPI api, ZoneState zone, SoldierState soldier)
    {
        int target = PickTargetZone(zone);
        if (target < 0 || !HasRoad(target))
            return;

        SoldierDef def = soldier.Def;
        int soldierIndex = MapContent.SoldierIndex(def.Slug);
        Vector3 start = SpawnPoint(target);

        UnitId unit = api.SpawnUnitForPlayer(def.UnitId, new Vector2(start.X, start.Z), CreepOwnerFor(zone.Index), false, true);
        if (unit.IsDead)
            return;

        float now = api.GameElapsedTime;
        api.SetUnitColor(unit, zone.Color);

        int level = UnitLevel(soldier.Unit);
        api.SetUnitLevel(unit, level);
        api.SetUnitCustomData(unit, "tm_kind", "creep");
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());
        api.SetUnitCustomData(unit, "tm_army", zone.Index.ToString());
        api.SetUnitCustomData(unit, "tm_soldier", soldierIndex.ToString());
        _spawnedAs[unit] = def.UnitId;

        if (soldier.RecipeTier > 0)
            SetSignature(api, unit, true);

        api.IssueMoveOrder(unit, StepPoint(target, 0));
        zone.Sent++;

        if (!soldier.SentPreview && zone.TargetZone is { } enemy && enemy.Index == target)
            StartPreviewLap(api, zone, soldier, enemy);

        _creeps.Add(new CreepState
        {
            Unit = unit,
            Owner = zone.Index,
            Army = zone.Index,
            Zone = target,
            Waypoint = 0,
            SoldierIndex = soldierIndex,
            Level = level,
            CreatedAt = now,
            ColorUntil = now + CreepColorSeconds,
            ColorNextAt = now + CreepColorInterval,
            StallAnchor = start,
        });
    }

    private CreepPassive PassiveOf(CreepState creep) =>
        creep.SoldierIndex >= 0 ? MapContent.Soldiers[creep.SoldierIndex].Passive : CreepPassive.None;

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

    private static bool IsHeld(CreepState creep, float now)
    {
        if (now < creep.HeldUntil)
            return true;

        return creep.Unit.HasBuff("tm_slow") || creep.Unit.HasBuff("tm_heavy");
    }

    private void HoldCreep(IGameAPI api, UnitId unit, float seconds)
    {
        api.StunUnit(unit, seconds);
        if (CreepOf(unit) is { } creep)
            creep.HeldUntil = Math.Max(creep.HeldUntil, api.GameElapsedTime + seconds);
    }

    private void RecomputeTargets()
    {
        foreach (ZoneState zone in _zones)
            zone.Target = -1;

        foreach (ZoneState zone in _zones)
        {
            if (!zone.Eliminated)
                zone.Target = NearestFreeOpponent(zone, true);
        }

        foreach (ZoneState zone in _zones)
        {
            if (!zone.Eliminated && zone.Target < 0)
                zone.Target = NearestFreeOpponent(zone, false);
        }
    }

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

            // A creep is spawned from the child-side proxy player but carries the zone player as its owner, so an
            // owner who runs a maze that is no longer there (an eliminated seat that still counts as active) or a
            // creep left in a zone without a road would index a maze that does not exist.
            ZoneState? home = ZoneByIndex(creep.Owner);
            if (home != null && home.Eliminated)
            {
                _creeps.RemoveAt(index);
                if (!creep.IsBoss)
                    creep.Unit.Destroy(false, false);
                continue;
            }

            if (!HasRoad(creep.Zone))
            {
                if (home == null || home.Eliminated)
                {
                    _creeps.RemoveAt(index);
                    if (!creep.IsBoss)
                        creep.Unit.Destroy(false, false);
                    continue;
                }

                creep.Zone = home.Zone;
                creep.Waypoint = 0;
                creep.StallAnchor = SpawnPoint(home.Zone);
                api.TeleportUnit(creep.Unit, creep.StallAnchor);
                if (!creep.IsBoss)
                    api.IssueMoveOrder(creep.Unit, StepPoint(home.Zone, 0));
                continue;
            }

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

        // Once a maze is eliminated its road still exists, but nothing may leak into it or be handed on to its
        // teammates, so the creep is dropped instead of jumping zones that are no longer in play.
        if (defender == null || defender.Eliminated)
        {
            if (creep.IsBoss)
            {
                int zone = defender != null ? NextLeakZone(defender) : creep.Zone;
                creep.Zone = zone;
                creep.Waypoint = 0;
                api.TeleportUnit(creep.Unit, SpawnPoint(zone));
                api.IssueMoveOrder(creep.Unit, StepPoint(zone, 0));
                return;
            }

            _creeps.Remove(creep);
            creep.Unit.Destroy(false, false);
            return;
        }

        if (now < defender.HoldGateUntil)
        {
            creep.Waypoint = RoadSteps.Length - 2;
            api.TeleportUnit(creep.Unit, StepPoint(creep.Zone, creep.Waypoint));
            api.IssueMoveOrder(creep.Unit, StepPoint(creep.Zone, RoadSteps.Length - 1));
            return;
        }

        if (creep.IsBoss)
        {
            _diagLeaks++;
            int zone = NextLeakZone(defender);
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

        ApplyLeakDamage(api, defender, damage);
        defender.CleanTimer = 0f;
        defender.Streak = 0;
        defender.LeakedThisWave = true;
        defender.Leaks++;
        defender.LastLeakAt = now;

        ZoneState? owner = ZoneByIndex(creep.Owner);
        if (owner != null && !owner.Eliminated)
        {
            api.AdjustPlayerGold(creep.Owner, LeakGold);
            api.AdjustPlayerWood(creep.Owner, LeakWood);
        }

        int nextZone = NextLeakZone(defender);
        if (!HasRoad(nextZone))
            nextZone = creep.Zone;
        if (nextZone != creep.Zone)
            _diagLeakZoneJumps++;

        creep.Zone = nextZone;
        creep.Waypoint = 0;
        api.TeleportUnit(creep.Unit, SpawnPoint(nextZone));
        api.IssueMoveOrder(creep.Unit, StepPoint(nextZone, 0));
    }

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

    private void EliminateTeam(IGameAPI api, int team)
    {
        bool eliminatedAny = false;
        foreach (ZoneState zone in _zones)
        {
            if (zone.Team != team || zone.Eliminated)
                continue;

            eliminatedAny = true;
            api.BroadcastMessage("TMPELIM pre zone=" + zone.Zone + " traits=" + zone.Traits.Length + " deck=" + _soldierDeck.Count + " copies=" + _boss.Copies.Count + " creeps=" + _creeps.Count + " soldiers=" + _soldiers.Count + " blueprints=" + _blueprints.Count);
            zone.Eliminated = true;

            ApplySpellBookState(api, zone, false);
            zone.Lives = 0;
            zone.SpawnPlatform = 0;
            zone.SpawnPad = 0;
            zone.SpawnCopy = 0;

            foreach (SoldierState soldier in _soldiers)
            {
                if (soldier.Owner == zone.Index && !soldier.Unit.IsDead)
                    soldier.Unit.Destroy(false, false);
            }

            if (zone.Preview.IsValid && !zone.Preview.IsDead)
                zone.Preview.Destroy(false, false);

            foreach (CreepState creep in _creeps)
            {
                if (creep.Zone == zone.Zone && !creep.Unit.IsDead)
                    creep.Unit.Destroy(false, false);
            }

            _soldiers.RemoveAll(soldier => soldier.Owner == zone.Index);
            _blueprints.RemoveAll(blueprint => blueprint.Owner == zone.Index);
            _creeps.RemoveAll(creep => creep.Zone == zone.Zone);

            api.TriggerPlayerDefeat(zone.Index, "Your maze was overrun.");
            api.BroadcastMessage(api.GetPlayerName(zone.Index) + " has been overrun.");
            api.BroadcastMessage("TMPELIM post zone=" + zone.Zone + " creeps=" + _creeps.Count + " soldiers=" + _soldiers.Count + " blueprints=" + _blueprints.Count + " zones=" + _zones.Count);
        }

        if (!eliminatedAny)
            return;

        api.BroadcastMessage("TMPELIM recompute");
        RecomputeTargets();
        api.BroadcastMessage("TMPELIM leaderboard");
        RefreshLeaderboard(api);
        api.BroadcastMessage("TMPELIM victory");
        CheckVictory(api);
        api.BroadcastMessage("TMPELIM publish");
        PublishDiagnosticsNow(api);
        api.BroadcastMessage("TMPELIM done");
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
            {
                api.BroadcastMessage("TMPVIC pre zone=" + zone.Zone + " deck=" + _soldierDeck.Count + " copies=" + _boss.Copies.Count);
                api.TriggerPlayerVictory(zone.Index);
                api.BroadcastMessage("TMPVIC post");
            }
        }
    }

    private void SpawnBoss(IGameAPI api, ZoneState zone)
    {
        if (_bossPlayer < 0 || !api.GetPlayer(_bossPlayer).IsActive)
            return;

        if (_boss.Alive)
        {
            if (api.GameElapsedTime - _boss.LastDamageAt < BossIdleSeconds)
                return;

            WithdrawBoss(api);
        }

        var drafted = new List<int>(4);
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Unit.IsDead)
                continue;

            int index = MapContent.SoldierIndex(soldier.Def.Slug);
            if (index >= 0 && !drafted.Contains(index))
                drafted.Add(index);
        }

        if (drafted.Count == 0)
        {
            for (int index = 0; index < MapContent.Soldiers.Length; index++)
                drafted.Add(index);
        }

        int soldierIndex = drafted[api.RandomInt(0, drafted.Count - 1)];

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
            SpawnBossCopy(api, soldierIndex, target.Zone, pool);
        }

        _diagBossSpawns++;
        api.BroadcastMessage("A boss walks the four mazes: " + MapContent.Soldiers[soldierIndex].Name + " (" + (int)pool + " health, shared by every copy).");
    }

    private void SpawnBossCopy(IGameAPI api, int soldierIndex, int zone, float pool)
    {
        SoldierDef creep = MapContent.Soldiers[soldierIndex];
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
            SoldierIndex = soldierIndex,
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

    private void DamageBoss(IGameAPI api, UnitId copy, UnitId attacker, float damage)
    {
        if (!_boss.Alive || damage <= 0f)
            return;

        _boss.LastDamageAt = api.GameElapsedTime;
        _diagBossHits++;
        _diagBossDamage += damage;
        if (ZoneOfPlayer(attacker.Player) is { } credited)
            credited.BossDamage += damage;
        if (SoldierSent(attacker))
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
            api.SendMessageToPlayer(zone.Index, "Boss slain: +" + (int)goldEach + " gold, +" + (int)woodEach + " wood.");
        }

        api.BroadcastMessage("The boss is down. Bounty paid to team " + (_boss.KillerTeam + 1) + ".");
    }
}
