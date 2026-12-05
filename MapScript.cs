using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.Ecs.Components.Core;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Tower Maze: four identical zones in rotation. Every food spent places a tower that defends your maze and
/// sends its paired creep down an enemy's maze in the same breath, and the draft is what decides both halves.
/// </summary>
public partial class MapScript : IWasmModule
{
    // ---- authored board geometry -------------------------------------------------------------
    // The four zones are the same maze, mirrored into the four quadrants of the board. The road is drawn in the
    // editor as named coordinate boxes, once, in zone 1, and the same boxes are copied mirrored into the other
    // zones; a creep walks them by name, so no path is written down twice and the terrain stays the authority.
    private const int ZoneCount = 4;

    /// <summary>The boxes the road passes through, in walk order; the last one sits on the leak.</summary>
    private static readonly string[] RoadSteps = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "Leak" };

    private const string SpawnStep = "Spawn";
    private const string BuilderStep = "BuilderStart";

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
    // One swap clock covers every tower a seat owns, so the card is unavailable everywhere until it runs out.
    private const float SwapCooldownSeconds = 60f;
    private const float SwapTowerRange = 3f;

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
        public int Proxy = -1;
        public int Zone;
        public int Team;
        public int Target = -1;
        public bool Seated;
        public bool Eliminated;
        public int Lives = StartingLives;
        public float CleanTimer;
        public int Streak;

        /// <summary>Whether a creep leaked out of this maze since its wave began, which is what ends the streak.</summary>
        public bool LeakedThisWave;
        public int Waves;
        public float FoodTimer = FoodBaseInterval;
        public float FoodInterval = FoodBaseInterval;
        public float AiTimer;
        public float AiFoodDelay = -1f;
        public float SwapReadyAt;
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
        public int Leaks;
        public float LastLeakAt;
        public float HoldGateUntil;
        public float FervorUntil;
        public float SpurUntil;
        public Vector3 LastSpellPoint;
        public int StartTower = -1;
        public int StartCreep = -1;

        /// <summary>Creeps this seat's towers have sent into other mazes.</summary>
        public int Sent;

        /// <summary>Creeps its towers have cleared out of its own maze.</summary>
        public int Kills;

        /// <summary>Every tower it has ever finished, which is what the economy board ranks.</summary>
        public int TowersBuilt;

        /// <summary>Total damage its towers have landed on the boss.</summary>
        public float BossDamage;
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
        public float LastProjectileAt;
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
        public Vector3 StallAnchor;
        public float StallTime;
        public bool StallReordered;
    }

    private sealed class BossState
    {
        public bool Alive;
        public float Pool;
        public float PoolMax;
        public int KillerTeam = -1;
        public readonly List<UnitId> Copies = new();
    }

    /// <summary>One zone's road: the boxes it walks through, where its builder starts, and the ground it owns.</summary>
    private sealed class ZoneRoad
    {
        public Vector3 Spawn;
        public Vector3 Builder;
        public Vector4 Bounds;
        public Coordinate[] Steps = System.Array.Empty<Coordinate>();

        /// <summary>The authored build locations of this zone, one per tower a platform was made to hold.</summary>
        public Vector2[] Pads = System.Array.Empty<Vector2>();
    }

    private readonly List<ZoneState> _zones = new();
    private readonly ZoneRoad[] _roads = new ZoneRoad[ZoneCount];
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
        // The board is meant to be read in full: nothing here is hidden, so a player can price every maze before
        // committing a tower to it.
        api.DisableShroud();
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
            api.AddUnitTypeAbility(tower.BuildingId, MapContent.SwapTowersAbility);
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
        UpdateAi(api, delta);
        UpdateSpawning(api, delta);
        UpdateTowers(api, delta);
        UpdateCreeps(api, delta);
        UpdateBoss(api, delta);
        UpdateLives(api, delta);
        UpdateDiagnostics(api, delta);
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

        // Slot zero is the engine's neutral seat, not a player's: the lobby fills the seats numbered from one, and the
        // map offers one zone per filled seat, up to its four. Seating from zero took Neutral's zone and dropped the
        // player in the last seat.
        var seated = new List<int>(ZoneCount);
        for (int slot = 1; slot <= ZoneCount; slot++)
        {
            PlayerId player = api.GetPlayer(slot);
            if (player.IsActive)
                seated.Add(slot);
        }

        // A lobby that states no teams leaves every seat on one team, and that is free-for-all: each seat is given its
        // own team below. Only a lobby that really splits the seats (2v2, co-op) is played with allies.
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
        CreateProxyPlayers(api);

        LoadRoads(api);
        foreach (ZoneState zone in _zones)
            SeatZone(api, zone);

        GrantStartingDrafts(api);
        RecomputeTargets();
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

    /// <summary>
    /// Gives every seat a stand-in player to own the creeps it sends. A creep then belongs to no client, so the seat that
    /// sent it cannot select or order it, while the stand-in sits on the sender's team so relations read exactly as they
    /// did when the sender owned its own creeps.
    /// </summary>
    private void CreateProxyPlayers(IGameAPI api)
    {
        int slot = 4;
        foreach (ZoneState zone in _zones)
        {
            while (slot < ScriptPlayersState.SlotCount && api.GetPlayer(slot).IsActive)
                slot++;
            if (slot >= ScriptPlayersState.SlotCount)
                return;

            if (!api.AddComputerPlayer(slot, api.GetPlayerName(zone.Index) + " Creeps", zone.Team))
                return;

            api.SetPlayerComputerControlled(slot, false);
            zone.Proxy = slot;
            slot++;
        }

        foreach (ZoneState zone in _zones)
        {
            if (zone.Proxy < 0)
                continue;

            foreach (ZoneState other in _zones)
            {
                api.SetPlayersAllied(zone.Proxy, other.Index, zone.Team == other.Team);
                if (other.Proxy >= 0)
                    api.SetPlayersAllied(zone.Proxy, other.Proxy, zone.Team == other.Team);
            }
        }
    }

    private void SeatZone(IGameAPI api, ZoneState zone)
    {
        Vector3 anchor = _roads[zone.Zone].Builder;

        UnitId builder = api.SpawnUnitForPlayer("unit/builder_avatar", new Vector2(anchor.X, anchor.Z), zone.Index, false, true);
        zone.Builder = builder;
        ApplySpellBookState(api, builder, false);
        // The avatar is a unit the player owns and walks where it is told; its shrine cards are cast at a point anywhere
        // in the zone, so walking never takes a spell away. Freezing its orders to tidy the command grid made every move
        // order accepted and then ignored, which reads as a broken unit rather than a tidy one.
        api.SetUnitInvulnerable(builder, true);
        api.SetUnitCustomData(builder, "tm_owner", zone.Index.ToString());

        api.SetPlayerGold(zone.Index, 150f);
        api.SetPlayerWood(zone.Index, 50f);
    }

    /// <summary>
    /// Opens every seat with one draft already on the board: one platform location drawn once and used in every maze,
    /// because the mazes are copies of one another, and a different random tower and creep for each player. The kit is
    /// raised through the ordinary footing and draft path, so it is a real tower with its creep bound, it costs one of
    /// the two starting food, and the player still has food for one more tower.
    /// </summary>
    private void GrantStartingDrafts(IGameAPI api)
    {
        if (_zones.Count == 0 || _roads[0].Pads.Length == 0)
        {
            api.BroadcastMessage("Tower Maze: the terrain marks no buildable platform, so no starting tower could stand.");
            return;
        }

        Vector2 shared = SharedStartingPad(api);

        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;

            ZoneRoad road = _roads[zone.Zone];
            if (road.Pads.Length == 0)
                continue;

            Vector2 spot = NearestPad(road, shared);
            UnitId site = api.SpawnUnitForPlayer(MapContent.BlueprintBuildingId, spot, zone.Index, false, true);
            if (!site.IsValid || site.IsDead)
                continue;

            BlueprintState? blueprint = EnsureBlueprint(api, site);
            if (blueprint == null || blueprint.Options.Count == 0)
                continue;

            int towerIndex = blueprint.Options[api.RandomInt(0, blueprint.Options.Count - 1)];
            HandleTowerCard(api, site, MapContent.TowerCards[towerIndex]);

            TowerState? raised = TowerOf(site);
            if (raised == null || raised.CreepOffer.Count == 0)
                continue;

            int creepIndex = raised.CreepOffer[api.RandomInt(0, raised.CreepOffer.Count - 1)];
            HandleCreepCard(api, site, MapContent.CreepCards[creepIndex]);

            zone.StartTower = towerIndex;
            zone.StartCreep = creepIndex;
        }
    }

    /// <summary>
    /// Draws the one platform the match opens on, in the first zone's own coordinates. Every maze is the same board, so
    /// the same relative point is what each other zone looks up to place its starting tower in the matching spot.
    /// </summary>
    private Vector2 SharedStartingPad(IGameAPI api)
    {
        Vector2[] pads = _roads[0].Pads;
        return pads[api.RandomInt(0, pads.Length - 1)];
    }

    private static Vector2 NearestPad(ZoneRoad road, Vector2 point)
    {
        Vector2 best = road.Pads[0];
        float bestDistance = float.MaxValue;
        foreach (Vector2 pad in road.Pads)
        {
            float dx = pad.X - point.X;
            float dz = pad.Y - point.Y;
            float distance = (dx * dx) + (dz * dz);
            if (distance >= bestDistance)
                continue;
            bestDistance = distance;
            best = pad;
        }

        return best;
    }

    // ---- geometry helpers ------------------------------------------------------------------

    private static string CoordinateName(int zone, string part) => "Zone" + (zone + 1) + "_" + part;

    /// <summary>Reads every zone's road out of the terrain's named coordinates, so the script carries no path of its own.</summary>
    private void LoadRoads(IGameAPI api)
    {
        for (int zone = 0; zone < ZoneCount; zone++)
        {
            var steps = new Coordinate[RoadSteps.Length];
            float minX = float.MaxValue;
            float minZ = float.MaxValue;
            float maxX = float.MinValue;
            float maxZ = float.MinValue;

            for (int step = 0; step < RoadSteps.Length; step++)
            {
                Coordinate box = RoadBox(api, zone, RoadSteps[step]);
                steps[step] = box;
                Grow(box, ref minX, ref minZ, ref maxX, ref maxZ);
            }

            Coordinate spawn = RoadBox(api, zone, SpawnStep);
            Coordinate builder = RoadBox(api, zone, BuilderStep);
            Grow(spawn, ref minX, ref minZ, ref maxX, ref maxZ);
            Grow(builder, ref minX, ref minZ, ref maxX, ref maxZ);

            var bounds = new Vector4(minX, minZ, maxX, maxZ);
            _roads[zone] = new ZoneRoad
            {
                Spawn = spawn.Center,
                Builder = builder.Center,
                Bounds = bounds,
                Steps = steps,
                Pads = BuildSpots.Of(api, zone),
            };
        }
    }

    /// <summary>A box the road is made of. A name the terrain does not carry is reported once, at match start.</summary>
    private static Coordinate RoadBox(IGameAPI api, int zone, string part)
    {
        string name = CoordinateName(zone, part);
        if (!api.HasCoordinate(name))
            api.BroadcastMessage("Tower Maze: the terrain has no coordinate named " + name + ".");
        return api.GetCoordinate(name);
    }

    private static void Grow(Coordinate box, ref float minX, ref float minZ, ref float maxX, ref float maxZ)
    {
        minX = MathF.Min(minX, box.Min.X);
        minZ = MathF.Min(minZ, box.Min.Z);
        maxX = MathF.Max(maxX, box.Max.X);
        maxZ = MathF.Max(maxZ, box.Max.Z);
    }

    /// <summary>Where one box of the road sits. Its last box is the leak, so any step past it reads as the leak.</summary>
    private Vector3 StepPoint(int zone, int step)
    {
        Coordinate box = _roads[zone].Steps[Math.Clamp(step, 0, RoadSteps.Length - 1)];
        return new Vector3(box.Center.X, 0f, box.Center.Z);
    }

    private Vector3 SpawnPoint(int zone)
    {
        Vector3 spawn = _roads[zone].Spawn;
        return new Vector3(spawn.X, 0f, spawn.Z);
    }

    /// <summary>A waypoint counts as reached when the creep is standing inside its box.</summary>
    private bool ReachedStep(int zone, int step, Vector3 position)
    {
        Coordinate box = _roads[zone].Steps[Math.Clamp(step, 0, RoadSteps.Length - 1)];
        return position.X >= box.Min.X && position.X <= box.Max.X
            && position.Z >= box.Min.Z && position.Z <= box.Max.Z;
    }

    /// <summary>A footing may only be raised where the terrain carries the buildable flag.</summary>
    private static bool OnBuildableGround(IGameAPI api, Vector3 position) =>
        api.IsPointPassable(position.X, position.Z, PathingFlags.Buildable);

    /// <summary>
    /// Moves a freshly raised footing onto the centre of the build spot it was placed nearest to, skipping the spots
    /// this player's own towers and footings already hold. False when the zone has no free spot left.
    /// </summary>
    private bool TrySnapToBuildSpot(IGameAPI api, ZoneState zone, UnitId unit, out Vector2 spot)
    {
        spot = default;
        float best = float.MaxValue;
        bool found = false;

        foreach (Vector2 pad in _roads[zone.Zone].Pads)
        {
            if (Occupied(zone.Index, pad))
                continue;

            float dx = pad.X - unit.Position.X;
            float dz = pad.Y - unit.Position.Z;
            float distance = (dx * dx) + (dz * dz);
            if (distance >= best)
                continue;

            best = distance;
            spot = pad;
            found = true;
        }

        if (!found)
            return false;

        api.TeleportUnit(unit, new Vector3(spot.X, api.GetTerrainHeight(spot.X, spot.Y), spot.Y));
        return true;
    }

    /// <summary>How far a unit stands from the centre of the nearest of its zone's authored build spots.</summary>
    private float DistanceToBuildSpot(ZoneState zone, Vector3 position)
    {
        float best = float.MaxValue;
        foreach (Vector2 pad in _roads[zone.Zone].Pads)
        {
            float dx = pad.X - position.X;
            float dz = pad.Y - position.Z;
            best = MathF.Min(best, MathF.Sqrt((dx * dx) + (dz * dz)));
        }

        return best == float.MaxValue ? 0f : best;
    }

    private bool IsInsideZone(int zone, Vector3 position)
    {
        Vector4 box = _roads[zone].Bounds;
        return position.X >= box.X && position.X <= box.Z && position.Z >= box.Y && position.Z <= box.W;
    }

    private int ZoneAt(Vector3 position)
    {
        for (int zone = 0; zone < ZoneCount; zone++)
        {
            if (IsInsideZone(zone, position))
                return zone;
        }
        return -1;
    }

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

    /// <summary>The zone a player index belongs to, following a creep proxy back to the seat it stands in for.</summary>
    private ZoneState? ZoneOfPlayer(int playerIndex)
    {
        ZoneState? zone = ZoneByIndex(playerIndex);
        if (zone != null)
            return zone;

        for (int index = 0; index < _zones.Count; index++)
        {
            if (_zones[index].Proxy == playerIndex)
                return _zones[index];
        }
        return null;
    }

    /// <summary>The player a zone's creeps are spawned under: its stand-in, or the seat itself before stand-ins exist.</summary>
    private int CreepOwnerFor(int zoneIndex)
    {
        ZoneState? zone = ZoneByIndex(zoneIndex);
        return zone != null && zone.Proxy >= 0 ? zone.Proxy : zoneIndex;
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
        ZoneState? a = ZoneOfPlayer(playerA);
        ZoneState? b = ZoneOfPlayer(playerB);
        return a != null && b != null && a.Team == b.Team;
    }
}
