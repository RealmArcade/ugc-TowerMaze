using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Tower Maze: four identical zones in rotation. Every food spent places a tower that defends your maze and
/// sends its paired creep down an enemy's maze in the same breath, and the draft is what decides both halves.
/// </summary>
public partial class MapScript : IWasmModule
{
    // ---- authored board geometry -------------------------------------------------------------
    // A zone is an 88 x 72 local box. The road runs entrance -> exit and is mirrored per zone so every
    // maze is the same maze. The four boxes tile the middle of a 192 x 160 board.
    private const int ZoneCount = 4;
    private const float ZoneWidth = 88f;
    private const float ZoneDepth = 72f;

    private static readonly Vector4[] ZoneBoxes =
    {
        new(-92f, -76f, -4f, -4f),
        new(4f, -76f, 92f, -4f),
        new(-92f, 4f, -4f, 76f),
        new(4f, 4f, 92f, 76f),
    };

    private static readonly Vector2[] RoadLocal =
    {
        new(6f, 36f),
        new(26f, 36f),
        new(26f, 10f),
        new(50f, 10f),
        new(50f, 62f),
        new(72f, 62f),
        new(72f, 36f),
        new(84f, 36f),
    };

    // ---- tuning dials -----------------------------------------------------------------------
    private const int StartingLives = 50;
    private const float LivesRegenSeconds = 60f;
    private const float LivesRegenFraction = 0.25f;
    private const float SlotDelay = 0.5f;
    private const float RestBetweenWaves = 30f;
    private const float FirstWaveDelay = 12f;
    private const float GoldPerWave = 25f;
    private const float WoodPerWave = 25f;
    private const float StreakGoldBonus = 0.1f;
    private const float InterestRate = 0.01f;
    private const float LeakGold = 5f;
    private const float LeakWood = 5f;
    // Food is the match's supply: this many towers' worth at the start, one more on the timer or bought with wood.
    // Smite's wait is started by the script, so a smite that found no boss costs nothing.
    private const float SmiteCooldownSeconds = 45f;

    private const int StartingFood = 2;
    private const float FoodBaseInterval = 20f;
    private const float FoodGrowFactor = 1.3f;
    private const float FoodGrowFlat = 0.3f;
    private const float FoodMaxInterval = 240f;
    private const float FoodWoodCost = 400f;
    private const float StarWoodBaseCost = 25f;
    private const float StarCostGrow = 1.5f;
    private const float XpGoldPerIncrement = 100f;
    private const float XpPerIncrement = 100f;
    // A draft draws this many options, a reroll adds this many more, and a card holds no more than the grid can show.
    private const int DraftOptionCount = 3;
    private const int MaxDraftOptions = 9;
    private const float RerollGoldCost = 100f;
    private const float BlueprintBuildSeconds = 2f;
    private const float TowerBuildSeconds = 2f;
    private const float XpPerWave = 100f;
    private const int BossEveryWaves = 5;
    private const float BossScale = 4f;
    private const float BossGold = 100f;
    private const float BossWood = 100f;
    private const float BossXp = 100f;
    private const int MaxStars = 3;
    private const float AuraRadius = 2f;
    private const float LeakOracleRange = 2.5f;

    // ---- runtime state ----------------------------------------------------------------------
    private IGameAPI? _api;
    private sealed class ZoneState
    {
        public int Index;
        public int Zone;
        public int Team;
        public bool Seated;
        public bool Eliminated;
        public int Lives = StartingLives;
        public float CleanTimer;
        public int Streak;
        public int Waves;
        public float FoodTimer = FoodBaseInterval;
        public float FoodInterval = FoodBaseInterval;
        public int StarPurchases;
        public readonly int[] Traits = new int[4];
        public readonly bool[] DraftedTowers = new bool[MapContent.Towers.Length];
        public readonly bool[] DraftedCreeps = new bool[MapContent.Creeps.Length];
        public readonly List<int> TowerDeck = new();
        public readonly List<int> CreepDeck = new();
        public UnitId Builder = UnitId.Invalid;
        public int PendingIndex;
        public float SpawnTimer;
        public float RestTimer;
        public bool Resting = true;
        public readonly List<TowerState> Pending = new();
        public bool HasBossSmite;
        public float HoldGateUntil;
        public float FervorUntil;
        public float SpurUntil;
        public Vector3 LastSpellPoint;
    }

    private sealed class TowerState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;
        public TowerDef Def = null!;
        public int CreepIndex = -1;
        public bool Active;
        public int Level;
        public int Stars = 1;
        public int Tier;
        public float AbilityTimer;
        public float StackTimer;
        public int Stacks;
        public UnitId LastTarget = UnitId.Invalid;
        public float ShredTimer;
        public int ShotCount;
        public float RampTimer;
        public int StarWoodSpent;
        public readonly List<int> CreepOffer = new();
    }

    /// <summary>One raised blueprint and the three towers it is offering.</summary>
    private sealed class BlueprintState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;
        public bool Rolled;
        public readonly List<int> Options = new();

        public bool Offers(int towerIndex) => Options.Contains(towerIndex);
    }

    private sealed class CreepState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;
        public int Zone;
        public int Waypoint;
        public int Laps;
        public CreepDef Def = null!;
        public int Level = 1;
        public bool IsBoss;
        public float PassiveTimer;
        public float CreatedAt;
        public int Setback;
        public int Hits;
        public float VeilUntil;
        public float SlowUntil;
        public bool Warded;
        public bool SecondWindUsed;
        public bool Splitting;
        public float ShieldPool;
        public float BurnUntil;
        public float BurnDps;
        public int PoisonStacks;
        public int ChillStacks;
        public int MarkStacks;
        public int Exposed;
        public float LastHitAt;
    }

    private sealed class BossState
    {
        public bool Alive;
        public float Pool;
        public float PoolMax;
        public int KillerTeam = -1;
        public readonly List<UnitId> Copies = new();
    }

    private readonly List<ZoneState> _zones = new();
    private readonly List<TowerState> _towers = new();
    private readonly List<BlueprintState> _blueprints = new();
    private readonly List<CreepState> _creeps = new();
    private readonly BossState _boss = new();
    private int _bossPlayer = -1;
    private bool _started;
    private float _tick;

    public void Initialize(IGameAPI api)
    {
        _api = api;
        api.SetUnitBarVisibility(true, false, true);
        AddInstructions(api);

        api.OnUnitDied += (victim, killer) => OnUnitDied(api, victim, killer);
        api.OnUnitDamaged += (victim, attacker, damage) => OnUnitDamaged(api, victim, attacker, damage);
        api.OnUnitAttacked += (attacker, target) => OnUnitAttacked(api, attacker, target);
        api.OnSpellCast += (caster, abilityId, position) => OnSpellCast(api, caster, abilityId, position);

        // A blueprint is the tower's footing: the build command raises one, and the tower it becomes is drafted on it.
        api.OnUnitCreated += unit => OnBlueprintCreated(api, unit);
        api.OnConstructionFinished += unit => OnTowerSiteFinished(api, unit);

        // Every tower can draft its creep and buy its own upgrades; the builder avatar holds the shrine.
        foreach (TowerDef tower in MapContent.Towers)
        {
            foreach (string card in MapContent.CreepCards)
                api.AddUnitTypeAbility(tower.BuildingId, card);
            api.AddUnitTypeAbility(tower.BuildingId, MapContent.RerollCreepsAbility);
            api.AddUnitTypeAbility(tower.BuildingId, "ability/buy_star");
            api.AddUnitTypeAbility(tower.BuildingId, "ability/buy_xp");
        }

        api.AddUnitTypeAbility("unit/builder_avatar", "ability/buy_food");

        RegisterStatKeys();
    }

    public void Update(IGameAPI api, float delta)
    {
        _api = api;
        if (!_started)
        {
            if (api.GameElapsedTime < 0.5f)
                return;
            StartMatch(api);
            return;
        }

        _tick += delta;
        UpdateEconomy(api, delta);
        UpdateSpawning(api, delta);
        UpdateTowers(api, delta);
        UpdateCreeps(api, delta);
        UpdateBoss(api, delta);
        UpdateLives(api, delta);
        if (_tick > 1f)
        {
            _tick = 0f;
            RefreshLeaderboard(api);
        }
    }

    // ---- seating ---------------------------------------------------------------------------

    private void StartMatch(IGameAPI api)
    {
        _started = true;

        var seated = new List<int>(4);
        for (int slot = 0; slot < ZoneCount && slot < 8; slot++)
        {
            PlayerId player = api.GetPlayer(slot);
            if (player.IsActive)
                seated.Add(slot);
        }

        bool teamMode = false;
        for (int index = 1; index < seated.Count; index++)
        {
            if (api.GetPlayer(seated[index]).Team != api.GetPlayer(seated[0]).Team)
                teamMode = true;
        }

        for (int zone = 0; zone < seated.Count; zone++)
        {
            int slot = seated[zone];
            PlayerId player = api.GetPlayer(slot);
            if (!teamMode)
                player.Team = slot;

            api.SetPlayerMaxPopulation(slot, StartingFood);
            api.SetPlayerBuildingLimit(slot, 60);
            var state = new ZoneState
            {
                Index = slot,
                Zone = zone,
                Team = player.Team,
                Seated = true,
            };
            for (int index = 0; index < MapContent.Towers.Length; index++)
                state.TowerDeck.Add(index);
            for (int index = 0; index < MapContent.Creeps.Length; index++)
                state.CreepDeck.Add(index);
            _zones.Add(state);
        }

        for (int a = 0; a < _zones.Count; a++)
        {
            for (int b = a + 1; b < _zones.Count; b++)
                api.SetPlayersAllied(_zones[a].Index, _zones[b].Index, _zones[a].Team == _zones[b].Team);
        }

        CreateBossPlayer(api);

        foreach (ZoneState zone in _zones)
            SeatZone(api, zone);

        SetupLeaderboard(api);
        api.BroadcastMessage("Tower Maze: build a blueprint where a tower should stand, pick one of its three towers, then draft the creep that turns it on.");
    }

    private void CreateBossPlayer(IGameAPI api)
    {
        for (int slot = 4; slot < 8; slot++)
        {
            PlayerId player = api.GetPlayer(slot);
            if (player.IsActive)
                continue;
            api.AddComputerPlayer(slot, "The Boss", 9);
            api.SetPlayerComputerControlled(slot, false);
            _bossPlayer = slot;
            return;
        }
    }

    private void SeatZone(IGameAPI api, ZoneState zone)
    {
        Vector3 anchor = ZoneToWorld(zone.Zone, new Vector2(6f, 36f));

        UnitId builder = api.SpawnUnitForPlayer("unit/builder_avatar", new Vector2(anchor.X + 4f, anchor.Z), zone.Index, false, true);
        zone.Builder = builder;
        ApplySpellBookState(api, builder, false);
        // The shrine never walks: its spells are cast at a point anywhere in the zone, and freezing its orders leaves the
        // command grid to the shrine's own cards instead of move and hold sitting in front of them.
        api.SetUnitCommandsFrozen(builder, true);
        api.SetUnitInvulnerable(builder, true);
        api.SetUnitCustomData(builder, "tm_owner", zone.Index.ToString());

        api.SetPlayerGold(zone.Index, 150f);
        api.SetPlayerWood(zone.Index, 50f);
    }

    // ---- geometry helpers ------------------------------------------------------------------

    private static bool MirrorsX(int zone) => zone is 1 or 3;

    private static bool MirrorsZ(int zone) => zone is 2 or 3;

    private static Vector2 ZoneMin(int zone) => new(ZoneBoxes[zone].X, ZoneBoxes[zone].Y);

    private static Vector3 ZoneToWorld(int zone, Vector2 local)
    {
        Vector4 box = ZoneBoxes[zone];
        float x = MirrorsX(zone) ? ZoneWidth - local.X : local.X;
        float z = MirrorsZ(zone) ? ZoneDepth - local.Y : local.Y;
        return new Vector3(box.X + x, 0f, box.Y + z);
    }

    private static bool IsInsideZone(int zone, Vector3 position)
    {
        Vector4 box = ZoneBoxes[zone];
        return position.X >= box.X && position.X <= box.Z && position.Z >= box.Y && position.Z <= box.W;
    }

    private static int ZoneAt(Vector3 position)
    {
        for (int zone = 0; zone < ZoneCount; zone++)
        {
            if (IsInsideZone(zone, position))
                return zone;
        }
        return -1;
    }

    private static Vector3 RoadPoint(int zone, int waypoint) => ZoneToWorld(zone, RoadLocal[waypoint]);

    // ---- lookups ---------------------------------------------------------------------------

    private ZoneState? ZoneByIndex(int playerIndex)
    {
        for (int index = 0; index < _zones.Count; index++)
        {
            if (_zones[index].Index == playerIndex)
                return _zones[index];
        }
        return null;
    }

    private ZoneState? ZoneByZone(int zone)
    {
        for (int index = 0; index < _zones.Count; index++)
        {
            if (_zones[index].Zone == zone)
                return _zones[index];
        }
        return null;
    }

    private TowerState? TowerOf(UnitId unit)
    {
        for (int index = 0; index < _towers.Count; index++)
        {
            if (_towers[index].Unit == unit)
                return _towers[index];
        }
        return null;
    }

    private CreepState? CreepOf(UnitId unit)
    {
        for (int index = 0; index < _creeps.Count; index++)
        {
            if (_creeps[index].Unit == unit)
                return _creeps[index];
        }
        return null;
    }

    private bool IsAllied(int playerA, int playerB)
    {
        if (playerA == playerB)
            return true;
        ZoneState? a = ZoneByIndex(playerA);
        ZoneState? b = ZoneByIndex(playerB);
        return a != null && b != null && a.Team == b.Team;
    }
}
