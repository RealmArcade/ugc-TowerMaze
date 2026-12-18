using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.Ecs.Components.Core;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript : IWasmModule, ILobbyScript
{
    private const int ZoneCount = 4;

    private const int BossSlot = 0;
    private const int FirstProxySlot = 5;
    private const int NeutralTeam = 0;
    private const uint NeutralColor = 0x9E8A6EFF;

    private static readonly string[] RoadSteps = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "Leak" };

    private const string SpawnStep = "Spawn";
    private const string BuilderStep = "BuilderStart";

    private const int StartingLives = 10;
    private const float LivesRegenSeconds = 30f;
    private const float LivesRegenFraction = 0.1f;
    private const float PlatformDelay = 2f;
    private const float GoldPerWave = 25f;
    private const float WoodPerWave = 20f;
    private const float StreakGoldBonus = 0.01f;
    private const float InterestRate = 0.05f;
    private const float MaxInterest = 250f;
    private const float MaxStreakBonus = 250f;
    private const float LeakWood = 25f;
    private const float SmiteCooldownSeconds = 45f;
    private const float SwapCooldownSeconds = 60f;

    private const float BlueprintGoldBaseCost = 100f;
    private const float BlueprintGoldStep = 50f;
    private const float SellRefundShare = 0.75f;

    private const float PurchaseRandomItemGoldCost = 500f;
    private const float PurchaseItemCostGrow = 1.5f;
    private const float PurchaseItemCostRound = 50f;
    private const int BuilderInventorySlots = 6;

    private const float SwapWoodCost = 25f;
    private const float MergeWoodCost = 75f;
    private const float ItemRerollWoodCost = 5f;
    private const float RerollWoodCost = 10f;

    private const int StartingFood = 2;
    private const int CreepOwnerFood = 1000;
    private const float FoodGoldBaseCost = 150f;

    private const float FoodCostStep = 50f;
    private const float FoodCostGrow = 1.50f;
    private const float FoodCostRound = 50f;
    private const float FoodWoodBaseCost = 10f;
    private const float FoodWoodStep = 10f;
    private const int FoodSupplyPerBuy = 2;

    // The map stops food here: the last purchase reaches this cap and then the buy food card is disabled.
    private const int MaxFood = 16;
    private const int DraftOptionCount = 3;

    private const int BossEveryWaves = 5;

    private const float SoldierSwingSeconds = 0.01f;

    private const int StrikeTargets = 3;
    private const float StrikeFalloff = 0.55f;

    private const float CloneReach = 7f;

    private const float RoadReach = 4.5f;
    private const int RoadStepsPerSwing = 3;

    private const float BumpRadius = 1.6f;
    private const float BumpReach = 5f;

    private const int PreviewSteps = 2;
    private const float PreviewLapSeconds = 6f;

    private const float SoldierSettleSeconds = 0.6f;
    private const float BossIdleSeconds = 60f;
    private const float CreepColorSeconds = 10f;
    private const float CreepColorInterval = 0.5f;
    private const float BossScale = 2.75f;
    private const float TowerScale = 1.75f;
    private const float CreepCollisionCircle = 0.9375f;
    private const float BossGold = 100f;
    private const float BossWood = 25f;

    private const float BossMinHealth = 500f;
    private const float BossExecuteShare = 0.15f;

    private const string BossPoolSource = "tm_boss_pool";

    private const string HarmlessSource = "tm_harmless";

    private const float CoinDropChance = 0.05f;
    private const float WoodDropChance = 0.05f;
    private const float ItemDropChance = 0.01f;
    private static readonly float[] DropTierChances = { 0.89f, 0.10f, 0.01f };
    private const float CurrencyLifetimeSeconds = 0f;
    private const float ItemLifetimeSeconds = 0f;

    private const int MaxHeroLevel = 9;
    private const int MergeLevelFactor = 3;
    private const float AuraRadius = 2f;
    private const float LeakOracleRange = 2.5f;

    private static int UnitLevel(UnitId unit) => Math.Max(1, unit.Level);

    private IGameAPI? _api;
    private readonly uint[] _seatColors = new uint[ZoneCount + 1];
    private sealed class ZoneState
    {
        public int Index;
        public int Proxy = -1;
        public int Zone;
        public int Team;
        public Vector3 Color;
        public int Target = -1;
        public bool Seated;
        public bool Eliminated;
        public int Lives = StartingLives;
        public float CleanTimer;
        public int Streak;

        public bool LeakedThisWave;
        public bool WaveFinished;

        public int FoodPurchases;
        public int ItemPurchases;
        public int BlueprintPurchases;

        public float AiSpendTimer;
        public float AiLastActionAt;
        public float AiBlueprintAt;
        public float AiBookUntil;
        public float AiFoodTriedAt;
        public int AiFoodCap = -1;
        public float AiSellAt;
        public float AiItemRerollAt;
        public int AiSmiteBoss = -1;
        public int AiSmitePercent = 15;
        public int AiSmiteCastBoss = -1;
        public int AiSmitePoolPct = -1;
        public float AiLastSpellAt;
        public float AiMergeAt;
        public float AiSwapAt;
        public AiCast? AiPending;

        public int AiDrafts;
        public int AiRerolls;
        public int AiFoodBuys;
        public int AiSpells;
        public int AiSmites;
        public int AiMisses;
        public int AiMerges;
        public int AiSwaps;
        public int AiSells;
        public int AiFallbacks;
        public int AiLootPicks;
        public int AiEquips;
        public int AiItemBuys;
        public int AiItemRerolls;

        public float AiLootNextAt;
        public int AiLootDropId = -1;
        public float AiLootMoveAt;
        public bool AiLootRetried;
        public int AiLootSkipId = -1;
        public float AiLootSkipUntil;

        public readonly Dictionary<string, int> AiSpellUse = new();

        public UnitId Builder = UnitId.Invalid;

        public float SwapReadyAt;

        public bool SpellBookOpen;
        public bool PurchaseFull;
        public int SpawnPlatform;
        public int SpawnPad;
        public int SpawnCopy;

        public int PreviewTours;

        public UnitId Preview = UnitId.Invalid;
        public ZoneState? TargetZone;
        public int TargetLedger = -1;
        public float SpawnTimer;
        public int Leaks;
        public float LastLeakAt;
        public float HoldGateUntil;

        public int StartSoldier = -1;

        public int Sent;

        public int Kills;

        public int SoldiersBuilt;

        public float BossDamage;
    }

    private sealed class SoldierAbilityState
    {
        public int Stacks;
        public UnitId LastTarget = UnitId.Invalid;
        public float Timer;
        public float LastHitAt;
    }

    private sealed class SoldierState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;
        public SoldierDef Def = null!;
        public bool Active;

        public Vector2 Pad;

        public float PaidGold;
        public int Towers = 1;

        public bool SigilEquipped;
        public float SwingTimer;
        public int ShotCount;
        public int CritCount;
        public float LastProjectileAt;
        public float RampTimer;

        public UnitId Target = UnitId.Invalid;
        public float ReacquireTimer;
        public bool ReacquirePending;

        public readonly Dictionary<TowerAbility, SoldierAbilityState> AbilityStates = new();
        public readonly Dictionary<string, bool> AbilityIconDisabled = new();

        public readonly SoldierTelemetry Telemetry = new();

        public bool HadPreview;

        public bool SentPreview;
    }

    private sealed class BlueprintState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;
        public float GoldPaid;

        public readonly List<int> Options = new();

        public int SoldierIndex = -1;

        public int Rerolls;

        public UnitId Preview = UnitId.Invalid;

        public bool Offers(int soldierIndex) => Options.Contains(soldierIndex);
    }

    private sealed class CreepState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;
        public int Zone;
        public int Waypoint;
        public int Laps;

        public SoldierTelemetry? Source;
        public float ObservedDamage;

        public int SoldierIndex = -1;

        public int Army = -1;

        public int Level = 1;
        public bool IsBoss;
        public bool Executing;
        public bool IgnorePassives;
        public float PassiveTimer;
        public float DotTimer;
        public float CreatedAt;

        public float ColorUntil;
        public float ColorNextAt;
        public int Hits;
        public float VeilUntil;
        public float CycleOffset;
        public bool Untargetable;
        public bool SecondWindUsed;
        public bool Splitting;
        public bool GraveWardUsed;
        public bool DroppedLoot;
        public float ShieldPool;
        public float BurnUntil;
        public float BurnDps;
        public UnitId BurnSource = UnitId.Invalid;
        public int PoisonStacks;
        public UnitId PoisonSource = UnitId.Invalid;

        public float PoisonUntil;
        public int ChillStacks;
        public int MarkStacks;
        public int Exposed;
        public float LastHitAt;

        public int BarkStacks;
        public float NovaUntil;
        public float HexUntil;
        public float MendDebt;
        public readonly HashSet<UnitId> SeenAttackers = new();

        public int RampStep;
        public Vector3 StallAnchor;
        public float StallTime;
        public bool StallReordered;

        public float SwingTimer;

        public float HeldUntil;
        public bool ResumeAfterHold;
    }

    private sealed class BossState
    {
        public int Serial;
        public bool Alive;
        public float Pool;
        public float PoolMax;
        public int KillerTeam = -1;
        public float LastDamageAt;
        public readonly List<UnitId> Copies = new();
    }

    private sealed class ZoneRoad
    {
        public Vector3 Spawn;
        public Vector3 Builder;
        public Vector4 Bounds;
        public Coordinate[] Steps = System.Array.Empty<Coordinate>();

        public Vector2[] Pads = System.Array.Empty<Vector2>();

        public Vector2[][] Platforms = System.Array.Empty<Vector2[]>();
    }

    private readonly List<ZoneState> _zones = new();
    private readonly ZoneRoad[] _roads = new ZoneRoad[ZoneCount];
    private readonly List<SoldierState> _soldiers = new();
    private readonly List<BlueprintState> _blueprints = new();
    private readonly List<CreepState> _creeps = new();

    private readonly Dictionary<UnitId, string> _spawnedAs = new();
    private readonly Dictionary<UnitId, HashSet<string>> _appliedStatItems = new();

    private readonly Dictionary<int, int> _soldierArmy = new();

    private readonly Dictionary<UnitId, float> _previewReturnAt = new();
    private readonly BossState _boss = new();

    private readonly Dictionary<string, float> _creepHealthCache = new();
    private int _bossPlayer = -1;
    private bool _started;
    private float _tick;
    private int _wave;
    private bool _waveResting = true;
    private float _waveRestTimer;
    private float _telemetryWaveStartedAt = -1f;

    public void Initialize(IGameAPI api)
    {
        _api = api;
        api.SetUnitBarVisibility(true, false, true);
        api.DisableShroud();
        AddInstructions(api);

        api.OnUnitDied += (victim, killer) => OnUnitDied(api, victim, killer);
        api.OnUnitDamaged += (victim, attacker, damage) => OnUnitDamaged(api, victim, attacker, damage);
        api.OnSpellCast += (caster, abilityId, position, target) => OnSpellCast(api, caster, abilityId, position, target);
        api.OnLootItemCollected += (loot, collector) => OnLootCollected(api, loot, collector);

        api.OnUnitCreated += unit => OnBlueprintCreated(api, unit);
        api.OnConstructionFinished += unit => OnSoldierSiteFinished(api, unit);

        api.AddUnitTypeAbility(BuildingIds.Blueprint, AbilityIds.RerollTowers);
        api.AddUnitTypeAbility(BuildingIds.Blueprint, AbilityIds.BuildBlueprint);

        api.AddUnitTypeAbility(UnitIds.BuilderAvatar, AbilityIds.BuyFood);
        api.AddUnitTypeAbility(UnitIds.BuilderAvatar, AbilityIds.PurchaseRandomItem);
        api.AddUnitTypeAbility(UnitIds.BuilderAvatar, AbilityIds.RerollItem);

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
        UpdatePreviews(api);
        UpdateAi(api, delta);
        UpdateSpawning(api, delta);
        UpdateSoldiers(api, delta);
        UpdateCreeps(api, delta);
        UpdateBoss(api, delta);
        UpdateLives(api, delta);
        UpdateDrops(api);
        UpdateEmberZones(api);
        UpdateDiagnostics(api, delta);
        bool refresh = _tick > 1f;
        if (refresh)
        {
            _tick = 0f;
            RefreshLeaderboard(api);
            RefreshPurchaseAbilities(api);
        }
    }

    private void StartMatch(IGameAPI api)
    {
        _started = true;

        var seated = new List<int>(ZoneCount);
        for (int slot = 1; slot <= ZoneCount; slot++)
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
            int team = teamMode ? player.Team : slot;
            api.SetPlayerTeam(slot, team);

            api.SetPlayerMaxPopulation(slot, StartingFood);
            api.SetPlayerBuildingLimit(slot, 60);
            var state = new ZoneState
            {
                Index = slot,
                Zone = zone,
                Team = team,
                Color = SeatColorAt(api, slot),
                Seated = true,
                AiSpendTimer = 0.25f * (zone + 1),
            };
            _zones.Add(state);
        }

        for (int a = 0; a < _zones.Count; a++)
        {
            for (int b = a + 1; b < _zones.Count; b++)
                StateAlliance(api, _zones[a].Index, _zones[b].Index, _zones[a].Team == _zones[b].Team);
        }

        CreateBossPlayer(api);
        CreateProxyPlayers(api);

        LoadRoads(api);
        foreach (ZoneState zone in _zones)
            SeatZone(api, zone);

        GrantStartingDrafts(api);
        RecomputeTargets();
        SetupLeaderboard(api);
        api.BroadcastMessage("Tower Maze: raise a blueprint where a soldier should stand, draft one of its three soldiers, and it will hold that ground and march copies of itself down an enemy maze.");
    }

    public void LobbyInitialize(ILobbyAPI api)
    {
        api.SetPlayerSlotLimit(ZoneCount);
        SyncLobbyAppearance(api);
        PaintNeutralBoss(api);
    }

    public void LobbyUpdate(ILobbyAPI api, float deltaSeconds)
    {
        SyncLobbyAppearance(api);
        PaintNeutralBoss(api);
    }

    private void PaintNeutralBoss(ILobbyAPI api)
    {
        int slot = NeutralBossSlot(api);
        if (slot < 0 || api.GetPlayerColor(slot) == NeutralColor)
            return;

        api.SetPlayerColor(slot, NeutralColor);
    }

    private static int NeutralBossSlot(ILobbyAPI api)
    {
        for (int other = FirstProxySlot + ZoneCount; other < api.SlotCount; other++)
        {
            if (IsBotSeat(api, other))
                return other;
        }

        return -1;
    }

    private static bool IsBotSeat(ILobbyAPI api, int slot)
    {
        if (slot < 0 || slot >= api.SlotCount)
            return false;

        return !api.IsOccupied(slot) || api.IsComputer(slot);
    }

    private void SyncLobbyAppearance(ILobbyAPI api)
    {
        for (int seat = 1; seat <= ZoneCount; seat++)
        {
            uint color = api.GetPlayerColor(seat);
            if (color == 0u)
                continue;

            _seatColors[seat] = color;

            int proxy = ProxySlotOf(seat);

            bool proxyHeld = proxy < api.SlotCount && (!api.IsOccupied(proxy) || api.IsComputer(proxy));

            if (proxyHeld)
            {
                if (api.GetPlayerColor(proxy) != color)
                    api.SetPlayerColor(proxy, color);

                api.SetPlayerProxyOwner(proxy, seat);
            }

            uint worn = proxyHeld ? api.GetPlayerColor(proxy) : color;
            if (worn == 0u)
                worn = color;

            if (api.GetPlayerMinimapColor(seat, MinimapColorMode.PlayerColors) != worn)
                api.SetPlayerMinimapColor(seat, MinimapColorMode.PlayerColors, worn);

            if (!proxyHeld)
                continue;

            if (api.GetPlayerMinimapColor(proxy, MinimapColorMode.PlayerColors) == worn)
                continue;

            api.SetPlayerMinimapColor(proxy, MinimapColorMode.PlayerColors, worn);
        }
    }

    private static int ProxySlotOf(int seat)
    {
        return FirstProxySlot + seat - 1;
    }

    public bool TryGetStartWarning(ILobbyAPI api, out string message)
    {
        SyncLobbyAppearance(api);
        message = string.Empty;

        int firstTeam = -1;
        int seatedTeamCount = 0;
        for (int slot = 1; slot <= ZoneCount && slot <= api.SlotCount; slot++)
        {
            if (!api.IsOccupied(slot))
                continue;

            int team = api.GetPlayerTeam(slot);
            if (firstTeam < 0)
            {
                firstTeam = team;
                seatedTeamCount = 1;
            }
            else if (team != firstTeam)
            {
                seatedTeamCount++;
                break;
            }
        }

        if (seatedTeamCount == 1)
        {
            message = "This map suggests adding another player or AI, otherwise you won't have enemies to fight.";
            return true;
        }

        return false;
    }

    private void CreateBossPlayer(IGameAPI api)
    {
        if (TryAddSeat(api, BossSlot, "The Boss", NeutralTeam, out int boss))
        {
            _bossPlayer = boss;
            api.SetPlayerTeam(boss, NeutralTeam);
            api.SetPlayerMaxPopulation(boss, CreepOwnerFood);
        }
    }

    private static bool TryAddSeat(IGameAPI api, int preferred, string name, int team, out int slot)
    {
        slot = -1;
        if (IsFreeForBot(api, preferred) && api.AddComputerPlayer(preferred, name, team))
        {
            api.SetPlayerComputerControlled(preferred, false);
            slot = preferred;
            return true;
        }

        for (int other = FirstProxySlot + ZoneCount; other < ScriptPlayersState.SlotCount; other++)
        {
            if (!IsFreeForBot(api, other) || !api.AddComputerPlayer(other, name, team))
                continue;
            api.SetPlayerComputerControlled(other, false);
            slot = other;
            return true;
        }

        return false;
    }

    private static bool IsFreeForBot(IGameAPI api, int slot)
    {
        if (slot < 0 || slot >= ScriptPlayersState.SlotCount)
            return false;

        PlayerId player = api.GetPlayer(slot);
        return !player.IsActive || player.IsComputer;
    }

    private void CreateProxyPlayers(IGameAPI api)
    {
        for (int index = 0; index < _zones.Count; index++)
        {
            ZoneState zone = _zones[index];
            if (!TryAddSeat(api, ProxySlotOf(zone.Index), api.GetPlayerName(zone.Index) + " Soldiers", zone.Team, out int proxy))
                return;

            zone.Proxy = proxy;
        }

        foreach (ZoneState zone in _zones)
        {
            if (zone.Proxy < 0)
                continue;

            api.SetPlayerMaxPopulation(zone.Proxy, CreepOwnerFood);

            foreach (ZoneState other in _zones)
            {
                StateAlliance(api, zone.Proxy, other.Index, zone.Team == other.Team);
                if (other.Proxy >= 0)
                    StateAlliance(api, zone.Proxy, other.Proxy, zone.Team == other.Team);
            }
        }
    }

    private static void StateAlliance(IGameAPI api, int player, int other, bool allied)
    {
        if (api.ArePlayersAllied(player, other) == allied)
            return;

        api.SetPlayersAllied(player, other, allied);
    }

    private void SeatZone(IGameAPI api, ZoneState zone)
    {
        Vector3 anchor = zone.Zone >= 0 && zone.Zone < ZoneCount ? _roads[zone.Zone].Builder : Vector3.Zero;

        UnitId builder = api.SpawnUnitForPlayer(UnitIds.BuilderAvatar, new Vector2(anchor.X, anchor.Z), zone.Index, false, true);
        zone.Builder = builder;
        api.SetUnitMana(builder, 0f);
        api.SetUnitInventorySlots(builder, BuilderInventorySlots);
        ApplySpellBookState(api, zone, false);
        api.SetUnitInvulnerable(builder, true);
        api.SetUnitCustomData(builder, "tm_owner", zone.Index.ToString());
        api.SetAbilityCosts(builder, AbilityIds.BuyFood,
            new[] { (int)AbilityResource.Gold, (int)AbilityResource.Wood },
            new[] { FoodGoldCost(zone), FoodWoodCost(zone) });
        api.SetAbilityCosts(builder, AbilityIds.PurchaseRandomItem,
            new[] { (int)AbilityResource.Gold },
            new[] { PurchaseItemGoldCost(zone) });
        SetBlueprintCost(api, zone);

        api.SetPlayerGold(zone.Index, 175f);
        api.SetPlayerWood(zone.Index, 0f);
    }

    private void GrantStartingDrafts(IGameAPI api)
    {
        if (_zones.Count == 0 || !HasRoad(0) || _roads[0].Pads.Length == 0)
        {
            api.BroadcastMessage("Tower Maze: the terrain marks no buildable platform, so no starting soldier could stand.");
            return;
        }

        Vector2 shared = SharedStartingPad(api);

        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated || !HasRoad(zone.Zone))
                continue;

            ZoneRoad road = _roads[zone.Zone];
            if (road.Pads.Length == 0)
                continue;

            Vector2 spot = NearestPad(road, MirrorInto(zone.Zone, shared));
            UnitId site = api.SpawnUnitForPlayer(BuildingIds.Blueprint, spot, zone.Index, false, false);
            if (!site.IsValid || site.IsDead)
                continue;

            BlueprintState? blueprint = EnsureBlueprint(api, site);
            if (blueprint == null || blueprint.Options.Count == 0)
                continue;

            int soldierIndex = blueprint.Options[api.RandomInt(0, blueprint.Options.Count - 1)];
            HandleSoldierCard(api, site, MapContent.SoldierCards[soldierIndex]);

            zone.StartSoldier = soldierIndex;
        }
    }

    private Vector2 SharedStartingPad(IGameAPI api)
    {
        Vector2[] pads = _roads[0].Pads;
        return pads[api.RandomInt(0, pads.Length - 1)];
    }

    private static Vector2 MirrorInto(int zone, Vector2 point)
    {
        return zone switch
        {
            1 => new Vector2(-point.X, point.Y),
            2 => new Vector2(-point.X, -point.Y),
            3 => new Vector2(point.X, -point.Y),
            _ => point,
        };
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

    private static string CoordinateName(int zone, string part) => "Zone" + (zone + 1) + "_" + part;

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
            Vector2[][] platforms = BuildSpots.PlatformsOf(api, zone);
            var pads = new List<Vector2>();
            foreach (Vector2[] platform in platforms)
                pads.AddRange(platform);

            _roads[zone] = new ZoneRoad
            {
                Spawn = spawn.Center,
                Builder = builder.Center,
                Bounds = bounds,
                Steps = steps,
                Platforms = platforms,
                Pads = pads.ToArray(),
            };
        }
    }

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

    private Vector3 StepPoint(int zone, int step)
    {
        if (!HasRoad(zone))
            return ZoneCenterOf(zone);

        Coordinate box = _roads[zone].Steps[Math.Clamp(step, 0, _roads[zone].Steps.Length - 1)];
        return new Vector3(box.Center.X, 0f, box.Center.Z);
    }

    private Vector3 StepDestination(IGameAPI api, int zone, int step)
    {
        if (!HasRoad(zone))
            return ZoneCenterOf(zone);

        Coordinate box = _roads[zone].Steps[Math.Clamp(step, 0, _roads[zone].Steps.Length - 1)];
        float x = api.RandomFloat(box.Min.X, box.Max.X);
        float z = api.RandomFloat(box.Min.Z, box.Max.Z);
        return new Vector3(x, 0f, z);
    }

    private Vector3 SpawnPoint(int zone)
    {
        if (!HasRoad(zone))
            return ZoneCenterOf(zone);

        Vector3 spawn = _roads[zone].Spawn;
        return new Vector3(spawn.X, 0f, spawn.Z);
    }

    private bool ReachedStep(int zone, int step, Vector3 position)
    {
        if (!HasRoad(zone))
            return false;

        Coordinate box = _roads[zone].Steps[Math.Clamp(step, 0, _roads[zone].Steps.Length - 1)];
        float padX = (box.Max.X - box.Min.X) * 0.25f;
        float padZ = (box.Max.Z - box.Min.Z) * 0.25f;
        return position.X >= box.Min.X - padX && position.X <= box.Max.X + padX
            && position.Z >= box.Min.Z - padZ && position.Z <= box.Max.Z + padZ;
    }

    private bool HasRoad(int zone) =>
        zone >= 0 && zone < ZoneCount && _roads[zone] != null && _roads[zone].Steps.Length > 0;

    private Vector3 ZoneCenterOf(int zone) => HasRoad(zone)
        ? new Vector3((_roads[zone].Bounds.X + _roads[zone].Bounds.Z) * 0.5f, 0f, (_roads[zone].Bounds.Y + _roads[zone].Bounds.W) * 0.5f)
        : Vector3.Zero;

    private static bool OnBuildableGround(IGameAPI api, Vector3 position) =>
        api.IsPointPassable(position.X, position.Z, PathingFlags.Buildable);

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

    private ZoneState? ZoneByIndex(int playerIndex)
    {
        for (int index = 0; index < _zones.Count; index++)
        {
            if (_zones[index].Index == playerIndex)
                return _zones[index];
        }
        return null;
    }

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

    private ZoneState? ZoneOfKiller(IGameAPI api, UnitId killer)
    {
        int player = killer.IsValid ? killer.Player : -1;
        if (player < 0)
            return null;

        if (ZoneOfPlayer(player) is { } own)
            return own;

        ZoneState? fallback = null;
        foreach (ZoneState zone in _zones)
        {
            bool allied = api.ArePlayersAllied(player, zone.Index)
                || (zone.Proxy >= 0 && api.ArePlayersAllied(player, zone.Proxy));
            if (!allied)
                continue;

            if (!zone.Eliminated)
                return zone;

            fallback ??= zone;
        }

        return fallback;
    }

    private Vector3 SeatColorAt(IGameAPI api, int seat)
    {
        if (seat >= 1 && seat <= ZoneCount && _seatColors[seat] != 0u)
            return UnpackColor(_seatColors[seat]);

        return api.GetPlayerColor(seat);
    }

    private Vector3 SeatColorOf(IGameAPI api, int playerIndex)
    {
        ZoneState? zone = ZoneByIndex(playerIndex);
        return zone != null ? zone.Color : SeatColorAt(api, playerIndex);
    }

    private static Vector3 UnpackColor(uint rgba)
    {
        return new Vector3(
            ((rgba >> 24) & 0xFF) / 255f,
            ((rgba >> 16) & 0xFF) / 255f,
            ((rgba >> 8) & 0xFF) / 255f);
    }

    private int CreepOwnerFor(int zoneIndex)
    {
        ZoneState? zone = ZoneByIndex(zoneIndex);
        return zone != null && zone.Proxy >= 0 ? zone.Proxy : zoneIndex;
    }

    private bool IsEnemyArmy(UnitId unit, int ownerPlayer)
    {
        if (unit.IsDead)
            return false;

        ZoneState? owner = ZoneByIndex(ownerPlayer);
        ZoneState? army = ZoneOfPlayer(unit.Player);
        return owner != null && army != null && army.Team != owner.Team;
    }

    private int StandingSoldierOf(UnitId unit)
    {
        SoldierState? soldier = SoldierOf(unit);
        if (soldier == null || !soldier.Active)
            return -1;

        ZoneState? own = ZoneByIndex(soldier.Owner);
        int zone = ZoneAt(unit.Position);
        ZoneState? here = zone >= 0 ? ZoneByZone(zone) : null;
        if (own == null || here == null || here.Team == own.Team || soldier.Unit.IsDead)
            return -1;

        return soldier.Owner;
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

    private SoldierState? SoldierOf(UnitId unit)
    {
        for (int index = 0; index < _soldiers.Count; index++)
        {
            if (_soldiers[index].Unit == unit)
                return _soldiers[index];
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

    private SoldierState? SoldierByIndex(int army, int soldierIndex)
    {
        if (soldierIndex < 0 || soldierIndex >= MapContent.Soldiers.Length)
            return null;

        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner == army && soldier.Active && !soldier.Unit.IsDead
                && soldier.Def.Slug == MapContent.Soldiers[soldierIndex].Slug)
                return soldier;
        }

        return null;
    }

    private bool SynergyMet(int owner, string[] recipe)
    {
        if (recipe.Length < 2)
            return false;

        foreach (string slug in recipe)
        {
            int index = MapContent.SoldierIndex(slug);
            if (index < 0 || SoldierByIndex(owner, index) == null)
                return false;
        }

        return true;
    }

    private bool IsPassiveUnlocked(int owner, CreepPassive passive) =>
        AbilitySynergy.Passives.TryGetValue(passive, out string[]? recipe) && SynergyMet(owner, recipe);

    private bool IsAbilityUnlocked(int owner, TowerAbility ability) =>
        AbilitySynergy.Abilities.TryGetValue(ability, out string[]? recipe) && SynergyMet(owner, recipe);

    private void RefreshOwnerAbilityStates(IGameAPI api, int owner)
    {
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner != owner || !soldier.Active || soldier.Unit.IsDead)
                continue;
            RefreshSoldierAbilityStates(api, soldier);
        }
    }

    private void RefreshSoldierAbilityStates(IGameAPI api, SoldierState soldier)
    {
        foreach (CreepPassive passive in soldier.Def.Passives)
        {
            if (!AbilitySynergy.PassiveAbilityIds.TryGetValue(passive, out string? abilityId))
                continue;
            SetAbilityIconDisabled(api, soldier, abilityId, !IsPassiveUnlocked(soldier.Owner, passive));
        }

        foreach (TowerAbility ability in soldier.Def.Abilities)
        {
            if (!AbilitySynergy.TowerAbilityIds.TryGetValue(ability, out string? abilityId))
                continue;
            SetAbilityIconDisabled(api, soldier, abilityId, !IsAbilityUnlocked(soldier.Owner, ability));
        }
    }

    private static void SetAbilityIconDisabled(IGameAPI api, SoldierState soldier, string abilityId, bool disabled)
    {
        if (soldier.AbilityIconDisabled.TryGetValue(abilityId, out bool previous) && previous == disabled)
            return;
        soldier.AbilityIconDisabled[abilityId] = disabled;
        api.SetAbilityState(soldier.Unit, abilityId, disabled, false);
    }

    private static string? UnitTypeOf(UnitId unit) => unit.IsDead ? null : unit.TemplateID;

    private bool SoldierSent(UnitId attacker)
    {
        if (attacker.IsDead)
            return false;
        return attacker.GetCustomData("tm_kind") is "tower" or "creep"
            && (SoldierOf(attacker) != null || MapContent.SoldierIndexByType(attacker.TemplateID) >= 0);
    }
}
