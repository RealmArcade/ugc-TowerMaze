using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>Waves: the spawn order, the walk down the road, leaks, lives, elimination and the boss.</summary>
public partial class MapScript
{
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

            if (zone.PendingIndex < zone.Pending.Count)
            {
                SpawnFromTower(api, zone, zone.Pending[zone.PendingIndex]);
                zone.PendingIndex++;
                zone.SpawnTimer = SlotDelay;
                continue;
            }

            zone.Pending.Clear();
            zone.PendingIndex = 0;
            zone.SpawnPlatform++;
            if (zone.SpawnPlatform >= PlatformsLocal.Length)
            {
                EndWave(api, zone);
                continue;
            }

            FillPending(zone);
            zone.SpawnTimer = PlatformDelay;
        }
    }

    private void FillPending(ZoneState zone)
    {
        zone.Pending.Clear();
        zone.PendingIndex = 0;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner == zone.Index && tower.Platform == zone.SpawnPlatform && tower.Active && !tower.Unit.IsDead)
                zone.Pending.Add(tower);
        }

        zone.Pending.Sort(static (a, b) => a.Slot.CompareTo(b.Slot));
    }

    private void BeginWave(IGameAPI api, ZoneState zone)
    {
        zone.Resting = false;
        zone.Waves++;
        zone.SpawnPlatform = 0;
        zone.Pending.Clear();
        zone.PendingIndex = 0;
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

        FillPending(zone);

        if (zone.Waves % BossEveryWaves == 0)
            SpawnBoss(api, zone);
    }

    private void EndWave(IGameAPI api, ZoneState zone)
    {
        zone.Resting = true;
        zone.RestTimer = RestBetweenWaves;
        zone.SpawnPlatform = 0;
        zone.Pending.Clear();
        zone.PendingIndex = 0;

        PlayerId player = api.GetPlayer(zone.Index);
        float interest = (player.Gold + player.Wood) * InterestRate;
        if (interest > 0f)
        {
            api.AdjustPlayerGold(zone.Index, interest);
            api.AdjustPlayerWood(zone.Index, interest);
        }
    }

    private void SpawnFromTower(IGameAPI api, ZoneState zone, TowerState tower)
    {
        for (int copy = 0; copy < tower.Stars; copy++)
            SpawnCreepOfTower(api, zone, tower);
    }

    private void SpawnCreepOfTower(IGameAPI api, ZoneState zone, TowerState tower)
    {
        if (tower.CreepIndex < 0)
            return;

        int target = PickTargetZone(zone);
        if (target < 0)
            return;

        CreepDef creep = MapContent.Creeps[tower.CreepIndex];
        Vector3 start = RoadPoint(target, 0);

        UnitId unit = api.SpawnUnitForPlayer(creep.UnitId, new Vector2(start.X, start.Z), zone.Index, false, true);
        if (unit.IsDead)
            return;

        int level = Math.Max(1, tower.Level);
        api.SetUnitLevel(unit, level);
        api.SetUnitCustomData(unit, "tm_kind", "creep");
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());

        // The tower's soulbound item: one attribute, one stack per tower hero level.
        api.AddItemToUnitWithCharges(unit, tower.Def.SoulItemId, level);
        api.AddStatModifier(unit, tower.Def.Grants, false, MapContent.SoulboundPerLevel * level, "tm_soulbound");

        api.IssueMoveOrder(unit, RoadPoint(target, 1));

        _creeps.Add(new CreepState
        {
            Unit = unit,
            Owner = zone.Index,
            Zone = target,
            Waypoint = 1,
            Def = creep,
            Level = level,
            CreatedAt = api.GameElapsedTime,
        });
    }

    /// <summary>The zone this player is pointed at: the next seated zone that is not an ally.</summary>
    private int PickTargetZone(ZoneState zone)
    {
        for (int offset = 1; offset <= ZoneCount; offset++)
        {
            int candidate = (zone.Zone + offset) % ZoneCount;
            ZoneState? other = ZoneByZone(candidate);
            if (other == null || other.Eliminated)
                continue;
            if (other.Team == zone.Team)
                continue;
            return candidate;
        }

        return -1;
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

            if (creep.VeilUntil > 0f && now > creep.VeilUntil)
            {
                api.SetUnitInvulnerable(creep.Unit, false);
                creep.VeilUntil = 0f;
            }

            if (!creep.IsBoss)
                ApplyCreepPassive(api, creep, now);

            Vector3 next = RoadPoint(creep.Zone, creep.Waypoint);
            Vector3 position = creep.Unit.Position;
            float dx = next.X - position.X;
            float dz = next.Z - position.Z;
            if ((dx * dx) + (dz * dz) > 9f)
                continue;

            creep.Waypoint++;
            if (creep.Waypoint >= RoadLocal.Length)
            {
                Leak(api, creep);
                continue;
            }

            api.IssueMoveOrder(creep.Unit, RoadPoint(creep.Zone, creep.Waypoint));
        }
    }

    private void Leak(IGameAPI api, CreepState creep)
    {
        ZoneState? defender = ZoneByZone(creep.Zone);
        float now = api.GameElapsedTime;

        if (defender != null && now < defender.HoldGateUntil)
        {
            // Hold the Gate: the creep is stopped at the exit and cannot leak for the spell's window.
            creep.Waypoint = RoadLocal.Length - 2;
            api.TeleportUnit(creep.Unit, RoadPoint(creep.Zone, creep.Waypoint));
            api.IssueMoveOrder(creep.Unit, RoadPoint(creep.Zone, RoadLocal.Length - 1));
            return;
        }

        if (creep.IsBoss)
        {
            int bossNext = PickTargetZone(ZoneByZone(creep.Zone) ?? _zones[0]);
            int zone = bossNext >= 0 ? bossNext : creep.Zone;
            creep.Zone = zone;
            creep.Waypoint = 1;
            api.TeleportUnit(creep.Unit, RoadPoint(zone, 0));
            api.IssueMoveOrder(creep.Unit, RoadPoint(zone, 1));
            return;
        }

        int damage = 1 << Math.Min(creep.Laps, 3);
        creep.Laps++;

        if (defender != null)
        {
            ApplyLeakDamage(api, defender, damage);
            defender.CleanTimer = 0f;
            defender.Streak = 0;
        }

        ZoneState? owner = ZoneByIndex(creep.Owner);
        if (owner != null && !owner.Eliminated)
        {
            api.AdjustPlayerGold(creep.Owner, LeakGold);
            api.AdjustPlayerWood(creep.Owner, LeakWood);
        }

        ZoneState? from = ZoneByZone(creep.Zone);
        int nextZone = from != null ? PickTargetZone(from) : -1;
        if (nextZone < 0)
            nextZone = creep.Zone;

        creep.Zone = nextZone;
        creep.Waypoint = 1;
        api.TeleportUnit(creep.Unit, RoadPoint(nextZone, 0));
        api.IssueMoveOrder(creep.Unit, RoadPoint(nextZone, 1));
    }

    private void ApplyLeakDamage(IGameAPI api, ZoneState defender, int damage)
    {
        foreach (ZoneState ally in _zones)
        {
            if (ally.Team != defender.Team || ally.Eliminated)
                continue;
            ally.Lives -= damage;
            api.PingPlayerMinimap(ally.Index, ally.Builder.IsDead ? Vector3.Zero : ally.Builder.Position);
            if (ally.Lives <= 0)
                Eliminate(api, ally);
        }
    }

    private void UpdateLives(IGameAPI api, float delta)
    {
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;
            zone.CleanTimer += delta;
            if (zone.CleanTimer < LivesRegenSeconds)
                continue;
            zone.CleanTimer -= LivesRegenSeconds;
            int heal = Math.Max(1, (int)(StartingLives * LivesRegenFraction));
            zone.Lives = Math.Min(StartingLives, zone.Lives + heal);
        }
    }

    private void Eliminate(IGameAPI api, ZoneState zone)
    {
        if (zone.Eliminated)
            return;
        zone.Eliminated = true;
        zone.Lives = 0;
        zone.Pending.Clear();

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

        api.TriggerPlayerDefeat(zone.Index, "Your maze was overrun.");
        api.BroadcastMessage(api.GetPlayerName(zone.Index) + " has been overrun.");

        CheckVictory(api);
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
        int creepIndex = drafted[api.RandomInt(0, drafted.Count)];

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
        _boss.Copies.Clear();

        foreach (ZoneState target in _zones)
        {
            if (target.Eliminated)
                continue;
            SpawnBossCopy(api, creepIndex, target.Zone, pool);
        }

        foreach (ZoneState other in _zones)
            other.HasBossSmite = true;

        api.BroadcastMessage("A boss walks the four mazes: " + MapContent.Creeps[creepIndex].Name + " (" + (int)pool + " health, shared by every copy).");
    }

    private void SpawnBossCopy(IGameAPI api, int creepIndex, int zone, float pool)
    {
        CreepDef creep = MapContent.Creeps[creepIndex];
        Vector3 start = RoadPoint(zone, 0);
        UnitId unit = api.SpawnUnitForPlayer(creep.UnitId, new Vector2(start.X, start.Z), _bossPlayer, false, true);
        if (unit.IsDead)
            return;

        api.SetUnitName(unit, "Boss: " + creep.Name);
        api.SetUnitScale(unit, BossScale);
        api.SetUnitMaxHealth(unit, pool);
        api.SetUnitHealth(unit, pool);
        api.SetUnitInvulnerable(unit, false);
        api.SetUnitCustomData(unit, "tm_kind", "boss");
        api.IssueMoveOrder(unit, RoadPoint(zone, 1));

        _boss.Copies.Add(unit);
        _creeps.Add(new CreepState
        {
            Unit = unit,
            Owner = _bossPlayer,
            Zone = zone,
            Waypoint = 1,
            Def = creep,
            Level = 1,
            IsBoss = true,
            CreatedAt = api.GameElapsedTime,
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

        _boss.Pool = Math.Max(0f, _boss.Pool - damage);
        ZoneState? owner = ZoneByIndex(attacker.Player);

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
            zone.HasBossSmite = false;
        }

        api.BroadcastMessage("The boss is down. Bounty paid to team " + (_boss.KillerTeam + 1) + ".");
    }
}
