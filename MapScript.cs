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
public partial class MapScript : IWasmModule, ILobbyScript
{
    // ---- authored board geometry -------------------------------------------------------------
    // The four zones are the same maze, mirrored into the four quadrants of the board. The road is drawn in the
    // editor as named coordinate boxes, once, in zone 1, and the same boxes are copied mirrored into the other
    // zones; a creep walks them by name, so no path is written down twice and the terrain stays the authority.
    private const int ZoneCount = 4;

    // ---- roster ---------------------------------------------------------------------------
    // The roster plans nine indexes: zero for the boss, one to four for the lobby's players, and five to eight for the
    // stand-ins that own their creeps. The engine refuses to seat a computer player at zero, so the boss falls back to the
    // first free slot above the stand-ins and is drawn in that slot's palette colour instead of the neutral one.
    private const int BossSlot = 0;
    private const int FirstProxySlot = 5;
    private const int BossTeam = 9;

    /// <summary>The boxes the road passes through, in walk order; the last one sits on the leak.</summary>
    private static readonly string[] RoadSteps = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "Leak" };

    private const string SpawnStep = "Spawn";
    private const string BuilderStep = "BuilderStart";

    // ---- tuning dials -----------------------------------------------------------------------
    private const int StartingLives = 50;
    private const float LivesRegenSeconds = 60f;
    private const float LivesRegenFraction = 0.25f;
    private const float SlotDelay = 0.5f;

    /// <summary>The pause between one platform's turn and the next, which is what paces a wave platform by platform.</summary>
    private const float PlatformDelay = 2f;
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
    // Every reroll a seat buys makes its next one this much dearer, permanently: the design prices rerolling as a
    // standing spend rather than a flat fee, so a seat that keeps shopping pays for the privilege for the whole match.
    private const float RerollCostGrowth = 1.5f;
    private const float BlueprintBuildSeconds = 2f;
    private const float TowerBuildSeconds = 2f;
    private const float XpPerWave = 100f;
    private const int BossEveryWaves = 5;
    // How long a boss may go unhit before the next boss wave may replace it. A boss wave is minutes apart, so this only
    // ever fires for a boss nothing in the mazes can reach.
    private const float BossIdleSeconds = 60f;
    // A creep's colour is restated this many seconds after it spawns, at this spacing. The client paints a unit in its
    // owner's colour when the model finishes loading, which lands after the spawn order, so a colour set once at spawn is
    // repainted; ten seconds covers a cold model load and half a second makes the correction read as immediate.
    private const float CreepColorSeconds = 10f;
    private const float CreepColorInterval = 0.5f;
    private const float BossScale = 4f;
    private const float BossGold = 100f;
    private const float BossWood = 100f;
    private const float BossXp = 100f;
    private const int MaxStars = 3;
    private const float AuraRadius = 2f;
    private const float LeakOracleRange = 2.5f;

    // ---- runtime state ----------------------------------------------------------------------
    private IGameAPI? _api;
    // The colour each seat's player chose, packed as the lobby published it, kept from the lobby ticks so the match can
    // colour creeps with it: the game API only ever reports the palette colour for a slot, not the colour a player picked.
    private readonly uint[] _seatColors = new uint[ZoneCount + 1];
    private sealed class ZoneState
    {
        public int Index;
        public int Proxy = -1;
        public int Zone;
        public int Team;
        /// <summary>The colour this seat's units are drawn in, resolved when the match is seated.</summary>
        public Vector3 Color;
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

        /// <summary>Counts down to the seat's next gold, wood, shrine and smite decision.</summary>
        public float AiSpendTimer;
        public float SwapReadyAt;
        public int StarPurchases;
        public readonly int[] Traits = new int[4];
        public readonly bool[] DraftedTowers = new bool[MapContent.Towers.Length];
        public readonly bool[] DraftedCreeps = new bool[MapContent.Creeps.Length];
        public readonly List<int> TowerDeck = new();
        public readonly List<int> CreepDeck = new();
        public UnitId Builder = UnitId.Invalid;

        /// <summary>Whether this seat's builder has its spell book page open. The book is the only time the avatar is
        /// held in place, so the flag is what tells a second book cast to put the page away again.</summary>
        public bool SpellBookOpen;
        /// <summary>Where the wave cursor stands: the platform, the build location inside it, and the copy being sent.</summary>
        public int SpawnPlatform;
        public int SpawnPad;
        public int SpawnCopy;
        public float SpawnTimer;
        public float RestTimer;
        public bool Resting = true;
        public int Leaks;
        public float LastLeakAt;
        public float HoldGateUntil;

        /// <summary>Rerolls this seat has bought, which is what raises the price of its next one.</summary>
        public int RerollPurchases;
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

        /// <summary>
        /// The tower's own critical strike chance and multiplier, read from its type when it is raised. The crit
        /// abilities roll this chance and size their effect with this multiplier, which is where Fortune reaches them.
        /// </summary>
        public float CritChance;
        public float CritMultiplier = 1f;
        public int Tier;
        public float AbilityTimer;
        public float StackTimer;
        public int Stacks;
        public UnitId LastTarget = UnitId.Invalid;
        public float ShredTimer;
        public int ShotCount;
        public float LastProjectileAt;
        public float RampTimer;

        /// <summary>Whether the footing this tower was raised from took a food point off the cap, to be handed back when
        /// the finished tower starts counting.</summary>
        public bool FoodReserved;

        /// <summary>How many times this tower's creep draft has been rerolled, which is what stops a bot rerolling forever.</summary>
        public int Rerolls;
        public readonly List<int> CreepOffer = new();
    }

    /// <summary>One raised blueprint and the three towers it is offering.</summary>
    private sealed class BlueprintState
    {
        public UnitId Unit = UnitId.Invalid;
        public int Owner;

        /// <summary>Whether this footing took a food point off the cap. A footing raised at a cap of zero took nothing
        /// and so must give nothing back.</summary>
        public bool FoodReserved;

        /// <summary>How many times this draft has been rerolled, which is what stops a bot from rerolling forever.</summary>
        public int Rerolls;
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

        /// <summary>When the creep's colour stops being restated, and when it is next due.</summary>
        public float ColorUntil;
        public float ColorNextAt;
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

        /// <summary>When the current poison stacks wear off; the stacks go with the window.</summary>
        public float PoisonUntil;
        public int ChillStacks;
        public int MarkStacks;
        public int Exposed;
        public float LastHitAt;

        /// <summary>Bark Skin's grown block, which a lull without a hit resets to nothing.</summary>
        public int BarkStacks;

        /// <summary>The whole second of life Oath and Attunement last applied their ramp at.</summary>
        public int RampStep;
        public Vector3 StallAnchor;
        public float StallTime;
        public bool StallReordered;

        /// <summary>
        /// The moment the stun holding this body ends. Control that stops a creep outright is meant to stop it, so the
        /// unstick heuristic checks this before deciding the body is stuck.
        /// </summary>
        public float HeldUntil;
    }

    private sealed class BossState
    {
        public bool Alive;
        public float Pool;
        public float PoolMax;
        public int KillerTeam = -1;
        public float LastDamageAt;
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

        /// <summary>
        /// The same locations grouped by platform, in the order the terrain names them. The wave walks this outer-to-inner
        /// so a platform's towers send together and the map paces itself the way its board is laid out.
        /// </summary>
        public Vector2[][] Platforms = System.Array.Empty<Vector2[]>();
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
        api.OnSpellCast += (caster, abilityId, position, target) => OnSpellCast(api, caster, abilityId, position, target);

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
            // The engine is told the team too, not just the zone that holds it: a stand-in is seated on this same number, and
            // both the relation the authority fights by and the minimap's team colours are read from teams.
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
                // Staggered so four bots do not all act, draft and cast on the same tick.
                AiSpendTimer = 0.25f * (zone + 1),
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
        api.BroadcastMessage("Tower Maze: build a blueprint where a tower should stand, pick one of its three towers, then draft the creep that turns it on.");
    }

    /// <summary>
    /// States the roster this lobby offers: every player index above the four seats is reserved for the map, so nobody can be
    /// placed in a slot the map is about to seat a boss or a stand-in in, and each seat and its stand-in are told the colour
    /// their units wear while the lobby can still take that order.
    /// </summary>
    public void LobbyInitialize(ILobbyAPI api)
    {
        api.SetPlayerSlotLimit(ZoneCount);
        SyncLobbyAppearance(api);
    }

    /// <summary>
    /// Follows the seats' colours while the lobby fills. The order has to be placed here: a stand-in is seated only when the
    /// match starts, and the lobby takes no writes after that, so a colour left until Initialize is one the client never sees
    /// and every creep keeps the palette colour of its stand-in.
    /// </summary>
    public void LobbyUpdate(ILobbyAPI api, float deltaSeconds)
    {
        SyncLobbyAppearance(api);
    }

    /// <summary>
    /// Gives every stand-in the colour of the seat it stands in for, so the creeps that seat sends are drawn in the same
    /// colour as its towers and a player can read at a glance who is attacking, and states which seat each stand-in
    /// carries the army of. That colour is then stated as the minimap's player-colour reading of both indexes, the seat
    /// and the stand-in alike. A statement that already matches is left alone, which keeps the lobby tick from repeating
    /// an order the authority has already taken.
    /// </summary>
    private void SyncLobbyAppearance(ILobbyAPI api)
    {
        for (int seat = 1; seat <= ZoneCount; seat++)
        {
            uint color = api.GetPlayerColor(seat);
            if (color == 0u)
                continue;

            // The seat's colour is a fact about the seat, so it is kept even when the stand-in cannot be coloured: the match
            // still needs it to paint that seat's creeps.
            _seatColors[seat] = color;

            int proxy = ProxySlotOf(seat);

            // The slot is the map's own; a person sitting in it means the reservation was refused, and their colour is not
            // this script's to overwrite. The slot also has to be offered before anything is stated for it, because the
            // roster keeps no order for an index past the limit it was given.
            bool proxyHeld = proxy < api.SlotCount && (!api.IsOccupied(proxy) || api.IsComputer(proxy));

            if (proxyHeld)
            {
                if (api.GetPlayerColor(proxy) != color)
                    api.SetPlayerColor(proxy, color);

                // The stand-in carries the seat's army, so the scheme that paints players by their relation to the screen
                // has to read it as that seat - white on the seat's own screen, and that seat's ally or enemy colour on
                // every other.
                api.SetPlayerProxyOwner(proxy, seat);
            }

            // The minimap's player-colour scheme draws from this statement, and both of a seat's armies read from it: its
            // own towers and builder are drawn in the seat's colour, and so are the creeps its stand-in sends. It is stated
            // last, from the colour the stand-in was just given, so the scheme is exactly what the world paints rather than
            // a copy of the seat's colour that could have gone stale under it.
            uint worn = proxyHeld ? api.GetPlayerColor(proxy) : color;
            if (worn == 0u)
                worn = color;

            if (api.GetPlayerMinimapColor(seat, MinimapColorMode.PlayerColors) != worn)
                api.SetPlayerMinimapColor(seat, MinimapColorMode.PlayerColors, worn);

            if (!proxyHeld)
                continue;

            // The creeps this stand-in owns are painted in the seat's colour by the match, so the minimap has to read it
            // that way too: its player-colour scheme must never show one army in two colours.
            if (api.GetPlayerMinimapColor(proxy, MinimapColorMode.PlayerColors) == worn)
                continue;

            api.SetPlayerMinimapColor(proxy, MinimapColorMode.PlayerColors, worn);
        }
    }

    /// <summary>The stand-in that owns one seat's creeps: the seat's own number, shifted into the stand-in range.</summary>
    private static int ProxySlotOf(int seat)
    {
        return FirstProxySlot + seat - 1;
    }

    /// <summary>
    /// No lobby state makes a start unfair here: every seat plays the same maze, so nothing is warned about. The start is
    /// also the last moment the lobby takes orders, so the stand-ins' colours are stated one final time from the seats as
    /// they stand - a colour picked after the last lobby tick would otherwise be one tick stale.
    /// </summary>
    public bool TryGetStartWarning(ILobbyAPI api, out string message)
    {
        SyncLobbyAppearance(api);
        message = string.Empty;
        return false;
    }

    private void CreateBossPlayer(IGameAPI api)
    {
        if (TryAddSeat(api, BossSlot, "The Boss", BossTeam, out int boss))
            _bossPlayer = boss;
    }

    /// <summary>
    /// Takes a seat for a unit owner, preferring the slot the roster plans for it. Should the preferred slot be held by a
    /// human, the seat is taken from the top of the roster instead, above the stand-in range, so a unit is still owned by
    /// somebody and never silently disappears.
    /// </summary>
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

    /// <summary>A slot an owner can be seated in: empty, or already a bot this map may reconfigure.</summary>
    private static bool IsFreeForBot(IGameAPI api, int slot)
    {
        if (slot < 0 || slot >= ScriptPlayersState.SlotCount)
            return false;

        PlayerId player = api.GetPlayer(slot);
        return !player.IsActive || player.IsComputer;
    }

    /// <summary>
    /// Gives every seat a stand-in player to own the creeps it sends. A creep then belongs to no client, so the seat that
    /// sent it cannot select or order it, while the stand-in sits on the sender's team so relations read exactly as they
    /// did when the sender owned its own creeps.
    /// </summary>
    private void CreateProxyPlayers(IGameAPI api)
    {
        for (int index = 0; index < _zones.Count; index++)
        {
            ZoneState zone = _zones[index];
            // Paired by the seat's own number, not by the order it happened to be seated in: the lobby stated the colour for
            // stand-in five to eight belonging to seat one to four, and a lobby with a gap must land on the same pairing.
            if (!TryAddSeat(api, ProxySlotOf(zone.Index), api.GetPlayerName(zone.Index) + " Creeps", zone.Team, out int proxy))
                return;

            zone.Proxy = proxy;
            // The lobby stated the colour while it was open and the engine keeps it for an index nobody held; the match has
            // no lobby any more, so stating it here would only be dropped (LobbyApi is cleared when the match takes over).
        }

        foreach (ZoneState zone in _zones)
        {
            if (zone.Proxy < 0)
                continue;

            foreach (ZoneState other in _zones)
            {
                StateAlliance(api, zone.Proxy, other.Index, zone.Team == other.Team);
                if (other.Proxy >= 0)
                    StateAlliance(api, zone.Proxy, other.Proxy, zone.Team == other.Team);
            }
        }
    }

    /// <summary>
    /// States an alliance only where the authority does not already hold it. A pair it already fights as enemies is left
    /// alone: clearing an alliance is stated as Neutral, which combat still fights, but the minimap's team-colour scheme
    /// draws a Neutral pair as friendly, so clearing one would paint two hostile sides the same colour. The pairs that do
    /// need clearing are the ones the lobby seated as allies and this map split into separate teams; those are the only
    /// pairs left Neutral, because the engine gives a map no way to state an enemy directly.
    /// </summary>
    private static void StateAlliance(IGameAPI api, int player, int other, bool allied)
    {
        if (api.ArePlayersAllied(player, other) == allied)
            return;

        api.SetPlayersAllied(player, other, allied);
    }

    private void SeatZone(IGameAPI api, ZoneState zone)
    {
        Vector3 anchor = _roads[zone.Zone].Builder;

        UnitId builder = api.SpawnUnitForPlayer("unit/builder_avatar", new Vector2(anchor.X, anchor.Z), zone.Index, false, true);
        zone.Builder = builder;
        ApplySpellBookState(api, zone, false);
        // The avatar is a unit the player owns and walks where it is told; its shrine cards are cast at a point anywhere
        // in the zone, so walking never takes a spell away. It is only ever held in place while its spell book page is
        // open, which is a page the player leaves with a card: freezing it for good made every move order accepted and
        // then ignored, which reads as a broken unit rather than a tidy one.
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

            Vector2 spot = NearestPad(road, MirrorInto(zone.Zone, shared));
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
    /// the same relative point is what each other zone looks up to place its starting tower in the matching spot — but
    /// the zones are mirror copies, not translations, so the point has to be reflected into the zone's quadrant first
    /// (see <see cref="MirrorInto"/>). Looking the raw point up in world space landed every seat but the first on
    /// whichever pad of the other quadrant happened to be nearest to the board's centre.
    /// </summary>
    private Vector2 SharedStartingPad(IGameAPI api)
    {
        Vector2[] pads = _roads[0].Pads;
        return pads[api.RandomInt(0, pads.Length - 1)];
    }

    /// <summary>
    /// Maps a point from the first zone's quadrant into another zone's. The four mazes are the same board reflected into
    /// the four quadrants: zone 2 is zone 1 mirrored across the board's north-south axis, zone 4 across its east-west
    /// axis, and zone 3 is both. This is the board's own layout, measured from the authored terrain, so a pad drawn in
    /// zone 1 lands on its true counterpart in every other maze rather than on the pad nearest to it in world space.
    /// </summary>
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

    /// <summary>
    /// The colour a seat's units are drawn in: the colour the lobby published for it, or the palette colour while the
    /// seat never had a lobby colour stated (a match started without a lobby, where the seats use the palette).
    /// </summary>
    private Vector3 SeatColorAt(IGameAPI api, int seat)
    {
        if (seat >= 1 && seat <= ZoneCount && _seatColors[seat] != 0u)
            return UnpackColor(_seatColors[seat]);

        return api.GetPlayerColor(seat);
    }

    /// <summary>The colour of the seat a creep belongs to, for a creep already on the board.</summary>
    private Vector3 SeatColorOf(IGameAPI api, int playerIndex)
    {
        ZoneState? zone = ZoneByIndex(playerIndex);
        return zone != null ? zone.Color : SeatColorAt(api, playerIndex);
    }

    /// <summary>Unpacks a colour the lobby publishes as 0xRRGGBBAA the same way the game client does.</summary>
    private static Vector3 UnpackColor(uint rgba)
    {
        return new Vector3(
            ((rgba >> 24) & 0xFF) / 255f,
            ((rgba >> 16) & 0xFF) / 255f,
            ((rgba >> 8) & 0xFF) / 255f);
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
