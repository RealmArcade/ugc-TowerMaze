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
        if (_zones.Count == 0)
            return;

        if (_waveResting)
        {
            _waveRestTimer -= delta;
            if (_waveRestTimer > 0f)
                return;
            BeginWave(api);
            return;
        }

        bool anyActive = false;
        bool allDone = true;
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            anyActive = true;
            if (zone.WaveFinished)
                continue;

            zone.SpawnTimer -= delta;
            if (zone.SpawnTimer > 0f)
            {
                allDone = false;
                continue;
            }

            if (AdvanceWave(api, zone))
                zone.WaveFinished = true;
            else
                allDone = false;
        }

        if (anyActive && allDone)
            EndWave(api);
    }

    private bool AdvanceWave(IGameAPI api, ZoneState zone)
    {
        ZoneRoad road = _roads[zone.Zone];
        while (true)
        {
            if (zone.SpawnPlatform >= road.Platforms.Length)
                return true;

            Vector2[] platform = road.Platforms[zone.SpawnPlatform];
            if (zone.SpawnPad >= platform.Length)
            {
                zone.SpawnPlatform++;
                zone.SpawnPad = 0;
                zone.SpawnCopy = 0;

                if (zone.SpawnPlatform >= road.Platforms.Length)
                    return true;

                zone.SpawnTimer = PlatformDelay;
                return false;
            }

            SoldierState? soldier = SoldierOnPad(zone, platform[zone.SpawnPad]);
            // The tower's level raises the clone's stats, never the number of clones: one pad sends one clone.
            if (soldier == null || zone.SpawnCopy >= 1)
            {
                zone.SpawnPad++;
                zone.SpawnCopy = 0;
                continue;
            }

            SendClone(api, zone, soldier);
            zone.SpawnCopy++;
                            zone.SpawnTimer = BalanceTuning.WaveSlotSeconds;
            return false;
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

    private void BeginWave(IGameAPI api)
    {
        float now = api.GameElapsedTime;
        if (_wave > 0 && _telemetryWaveStartedAt >= 0f)
            FinalizeWaveTelemetry(now);

        _waveResting = false;
        _wave++;
        _telemetryWaveStartedAt = now;

        foreach (CreepState creep in _creeps)
        {
            creep.SecondWindUsed = false;
            creep.GraveWardUsed = false;
        }

        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            zone.WaveFinished = false;
            zone.LeakedThisWave = false;
            zone.SpawnPlatform = 0;
            zone.SpawnPad = 0;
            zone.SpawnCopy = 0;
            zone.SpawnTimer = 0f;

            float gold = GoldPerWave * _wave;
            gold += Math.Min(gold * (StreakGoldBonus * zone.Streak), MaxStreakBonus);
            api.AdjustPlayerGold(zone.Index, gold);
            api.AdjustPlayerWood(zone.Index, WoodPerWave);
        }

        api.BroadcastMessage("Wave " + _wave + " begins.");

        if (_wave % BossEveryWaves == 0)
            SpawnBoss(api);
    }

    private void EndWave(IGameAPI api)
    {
        _waveResting = true;
        _waveRestTimer = BalanceTuning.WaveRestSeconds;

        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            if (!zone.LeakedThisWave)
                zone.Streak++;

            PlayerId player = api.GetPlayer(zone.Index);
            float goldInterest = Math.Min(player.Gold * InterestRate, MaxInterest);
            if (goldInterest > 0f)
                api.AdjustPlayerGold(zone.Index, goldInterest);
        }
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
        CopyCarrierItemsToClone(api, unit, soldier);
        if (Math.Abs(BalanceTuning.CreepDurabilityScale - 1f) > 1e-4f)
            api.SetUnitMaxHealth(unit, unit.MaxHealth * BalanceTuning.CreepDurabilityScale);
        if (Math.Abs(BalanceTuning.CreepSpeedScale - 1f) > 1e-4f)
            api.AddStatModifier(unit, "MovementSpeed", true, BalanceTuning.CreepSpeedScale - 1f, "tm_balance_speed");
        MakeHarmless(api, unit);
        api.SetUnitHealth(unit, unit.MaxHealth);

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
            Source = soldier.Telemetry,
            CreatedAt = now,
            ColorUntil = now + CreepColorSeconds,
            ColorNextAt = now + CreepColorInterval,
            StallAnchor = start,
        });
    }

    private static CreepPassive[] PassivesOf(CreepState creep) =>
        creep.SoldierIndex >= 0 ? MapContent.Soldiers[creep.SoldierIndex].Passives : System.Array.Empty<CreepPassive>();

    private bool HasPassive(CreepState creep, CreepPassive passive)
    {
        if (!IsPassiveUnlocked(creep.Owner, passive))
            return false;

        foreach (CreepPassive active in PassivesOf(creep))
        {
            if (active == passive)
                return true;
        }

        return false;
    }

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

        return creep.Unit.HasBuff("tm_heavy");
    }

    private void HoldCreep(IGameAPI api, UnitId unit, float seconds)
    {
        if (seconds <= 0f)
            return;
        api.StunUnit(unit, seconds);
        if (CreepOf(unit) is { } creep)
        {
            creep.HeldUntil = Math.Max(creep.HeldUntil, api.GameElapsedTime + seconds);
            creep.ResumeAfterHold = true;
        }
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

        CreepState[] creeps = _creeps.ToArray();
        foreach (CreepState creep in creeps)
        {
            if (!_creeps.Contains(creep))
                continue;

            if (creep.Unit.IsDead)
            {
                ClearCreepProviderAuras(api, creep);
                _creeps.Remove(creep);
                continue;
            }

            // The engine reuses entity ids: this id may now stand for a tower or a preview, not a creep.
            string kind = creep.Unit.GetCustomData("tm_kind");
            if (creep.IsBoss ? kind != "boss" : kind != "creep")
            {
                ClearCreepProviderAuras(api, creep);
                _creeps.Remove(creep);
                continue;
            }

            ZoneState? home = ZoneByIndex(creep.Owner);
            if (home != null && home.Eliminated)
            {
                ClearCreepProviderAuras(api, creep);
                _creeps.Remove(creep);
                if (!creep.IsBoss)
                    creep.Unit.Destroy(false, false);
                continue;
            }

            if (!HasRoad(creep.Zone))
            {
                if (home == null || home.Eliminated)
                {
                    ClearCreepProviderAuras(api, creep);
                    _creeps.Remove(creep);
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

            if (creep.HexUntil > 0f && now >= creep.HexUntil)
            {
                api.RemoveStatModifiers(creep.Unit, "tm_hex");
                creep.HexUntil = 0f;
            }

            if (creep.NovaUntil > 0f && now >= creep.NovaUntil)
            {
                api.RemoveStatModifiers(creep.Unit, "tm_nova");
                creep.NovaUntil = 0f;
            }

            if (creep.ResumeAfterHold && now >= creep.HeldUntil && !creep.Unit.HasBuff("tm_heavy"))
            {
                creep.ResumeAfterHold = false;
                creep.StallAnchor = creep.Unit.Position;
                creep.StallTime = 0f;
                creep.StallReordered = false;
                if (!creep.Unit.IsDead)
                    api.IssueMoveOrder(creep.Unit, StepPoint(creep.Zone, creep.Waypoint));
            }

            if (!creep.IsBoss)
                ApplyCreepPassive(api, creep, now);
            ApplyCreepDots(api, creep, now);
            if (!_creeps.Contains(creep))
                continue;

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

            ClearCreepProviderAuras(api, creep);
            _creeps.Remove(creep);
            creep.Unit.Destroy(false, false);
            return;
        }

        if (now < defender.HoldGateUntil)
        {
            TypedDamage(api, defender.Builder, creep.Unit, creep.Unit.MaxHealth * 0.5f, "magic");
            if (creep.Unit.IsDead || !creep.Unit.IsValid || !_creeps.Contains(creep))
                return;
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

        RecordCreepDurability(creep, true);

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
            zone.Eliminated = true;

            ApplySpellBookState(api, zone, false);
            zone.Lives = 0;
            zone.SpawnPlatform = 0;
            zone.SpawnPad = 0;
            zone.SpawnCopy = 0;

            foreach (SoldierState soldier in _soldiers)
            {
                if (soldier.Owner != zone.Index)
                    continue;
                ClearSoldierAuraProvider(api, soldier);
                if (!soldier.Unit.IsDead)
                    soldier.Unit.Destroy(false, false);
            }

            if (zone.Preview.IsValid && !zone.Preview.IsDead)
                zone.Preview.Destroy(false, false);

            foreach (CreepState creep in _creeps)
            {
                if (creep.Zone != zone.Zone)
                    continue;
                ClearCreepProviderAuras(api, creep);
                if (!creep.Unit.IsDead)
                    creep.Unit.Destroy(false, false);
            }

            _soldiers.RemoveAll(soldier => soldier.Owner == zone.Index);
            _blueprints.RemoveAll(blueprint => blueprint.Owner == zone.Index);
            _creeps.RemoveAll(creep => creep.Zone == zone.Zone);

            api.TriggerPlayerDefeat(zone.Index, "Your maze was overrun.");
            api.BroadcastMessage(api.GetPlayerName(zone.Index) + " has been overrun.");
        }

        if (!eliminatedAny)
            return;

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
            {
                api.BroadcastMessage("TMPVIC pre zone=" + zone.Zone + " copies=" + _boss.Copies.Count);
                api.TriggerPlayerVictory(zone.Index);
                api.BroadcastMessage("TMPVIC post");
            }
        }
    }

    private void SpawnBoss(IGameAPI api)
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

        int probeZone = _zones[0].Zone;
        foreach (ZoneState active in _zones)
        {
            if (active.Eliminated)
                continue;
            probeZone = active.Zone;
            if (HasRoad(active.Zone))
                break;
        }

        float pool = Math.Max(NextWaveHealth(api, probeZone), BossMinHealth);

        _boss.Serial++;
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
        int executeAt = (int)MathF.Floor(pool * BossExecuteShare);
        api.BroadcastMessage("Boss encounter (shared health pool). Smite execute below " + executeAt + " health.");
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
        MakeHarmless(api, unit);

        api.AddStatModifier(unit, "MaxHp", false, pool - unit.MaxHealth, BossPoolSource);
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
            if (copy.IsDead || copy.GetCustomData("tm_kind") != "boss")
                _boss.Copies.RemoveAt(index);
        }

        if (_boss.Copies.Count == 0)
        {
            KillBoss(api, UnitId.Invalid);
            return;
        }

        SyncBossHealth(api);
    }

    private void SyncBossHealth(IGameAPI api)
    {
        foreach (UnitId copy in _boss.Copies)
        {
            if (copy.IsDead)
                continue;

            if (MathF.Abs(copy.MaxHealth - _boss.PoolMax) > 0.5f)
                api.SetUnitMaxHealth(copy, _boss.PoolMax);

            if (MathF.Abs(copy.Health - _boss.Pool) > 0.5f)
                api.SetUnitHealth(copy, _boss.Pool);
        }
    }

    private static void MakeHarmless(IGameAPI api, UnitId unit)
    {
        float damage = unit.Damage;
        if (damage > 0f)
            api.AddStatModifier(unit, "Attack", false, -damage, HarmlessSource);

        api.SetUnitDamage(unit, 0f);
        api.EnableUnitAutoCombat(unit, false);
    }

    private float NextWaveHealth(IGameAPI api, int probeZone)
    {
        float total = 0f;
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated || !HasRoad(zone.Zone))
                continue;

            foreach (Vector2[] platform in _roads[zone.Zone].Platforms)
            {
                foreach (Vector2 pad in platform)
                {
                    SoldierState? soldier = SoldierOnPad(zone, pad);
                    if (soldier == null)
                        continue;

                    int level = UnitLevel(soldier.Unit);
                    total += CreepMaxHealth(api, soldier.Def.UnitId, level, probeZone);
                }
            }
        }

        return total;
    }

    private float CreepMaxHealth(IGameAPI api, string unitId, int level, int probeZone)
    {
        string key = unitId + "#" + level;
        if (_creepHealthCache.TryGetValue(key, out float known))
            return known;

        if (_bossPlayer < 0)
            return 0f;

        Vector3 start = SpawnPoint(probeZone);
        UnitId probe = api.SpawnUnitForPlayer(unitId, new Vector2(start.X, start.Z), _bossPlayer, false, true);
        if (probe.IsDead)
            return 0f;

        api.SetUnitLevel(probe, level);
        float health = probe.MaxHealth;
        probe.Destroy(false, false);

        if (health > 0f)
            _creepHealthCache[key] = health;

        return health;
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
        if (ZoneOfKiller(api, attacker) is { } credited)
            credited.BossDamage += damage;
        if (SoldierSent(attacker))
            _diagBossTowerHits++;

        _boss.Pool = Math.Max(0f, _boss.Pool - damage);

        if (_boss.Pool > 0f)
        {
            foreach (UnitId other in _boss.Copies)
            {
                if (other == copy || other.IsDead)
                    continue;
                api.SetUnitMaxHealth(other, _boss.PoolMax);
                api.SetUnitHealth(other, _boss.Pool);
            }
            return;
        }

        KillBoss(api, attacker);
    }

    // The boss stands in four mazes as four copies, and the copies fall together: the loss of any one of them ends the
    // boss, pays the team that felled that copy, and takes the other three off the board at once.
    private void KillBoss(IGameAPI api, UnitId killer)
    {
        if (!_boss.Alive)
            return;

        ZoneState? credited = ZoneOfKiller(api, killer);
        _boss.Alive = false;
        _boss.Pool = 0f;
        _boss.KillerTeam = credited?.Team ?? -1;

        foreach (UnitId copy in _boss.Copies)
        {
            if (!copy.IsDead)
                copy.Kill(false, false);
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

        float bossIndex = Math.Max(1, _boss.Serial);
        float goldEach = BossGold * bossIndex / winners.Count;
        float woodEach = BossWood * bossIndex / winners.Count;
        foreach (ZoneState zone in winners)
        {
            api.AdjustPlayerGold(zone.Index, goldEach);
            api.AdjustPlayerWood(zone.Index, woodEach);
            api.SendMessageToPlayer(zone.Index, "Boss slain: +" + (int)goldEach + " gold, +" + (int)woodEach + " wood.");
        }

        api.BroadcastMessage("The boss is down. Bounty paid to team " + (_boss.KillerTeam + 1) + ".");
    }
}
