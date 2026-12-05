using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Test instrumentation: while cheats are on, the map states what only it knows — lives, food, waves, leaks, the boss
/// and the counters behind them — in unit custom data, so a headless match can read the whole board without a screen.
/// A normal match never pays for any of it, and nothing here changes how the map plays.
/// </summary>
public partial class MapScript
{
    private const float DiagnosticsInterval = 1f;

    private const string DiagnosticsKey = "tm_diag";
    private const string DiagnosticsGlobalKey = "tm_diag_global";
    private const string DiagnosticsPadsKey = "tm_pads";
    private const string DiagnosticsOfferKey = "tm_offer";

    private float _diagTimer;
    private bool _diagPadsPublished;
    private int _diagLeaks;
    private int _diagLeakZoneJumps;
    private int _diagUnstickReorders;
    private int _diagUnstickTeleports;
    private int _diagBossSpawns;
    private int _diagBossCopies;
    private int _diagBossHits;
    private int _diagBossTowerHits;
    private float _diagBossDamage;
    private int _diagProjectiles;
    private int _diagAiBuilds;
    private int _diagHumanBuilds;

    private void UpdateDiagnostics(IGameAPI api, float delta)
    {
        if (!api.CheatsEnabled)
            return;

        if (!_diagPadsPublished)
        {
            _diagPadsPublished = true;
            PublishPads(api);
        }

        _diagTimer -= delta;
        if (_diagTimer > 0f)
            return;
        _diagTimer = DiagnosticsInterval;
        PublishDiagnosticsNow(api);
    }

    /// <summary>States the board at once, so a state change that ends the match is never reported a second late.</summary>
    private void PublishDiagnosticsNow(IGameAPI api)
    {
        if (!api.CheatsEnabled)
            return;

        foreach (ZoneState zone in _zones)
        {
            api.SetUnitCustomData(zone.Builder, DiagnosticsKey, BuildZoneDiagnostics(api, zone));
            api.SetUnitCustomData(zone.Builder, "tm_seat", zone.Index.ToString(CultureInfo.InvariantCulture));
        }

        if (_zones.Count > 0)
            api.SetUnitCustomData(_zones[0].Builder, DiagnosticsGlobalKey, BuildGlobalDiagnostics(api));
    }

    /// <summary>States every authored build spot of every zone once, so a harness can place towers the way a player does.</summary>
    private void PublishPads(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            var text = new StringBuilder();
            foreach (Vector2 pad in _roads[zone.Zone].Pads)
            {
                if (text.Length > 0)
                    text.Append(',');
                text.Append(Number(pad.X)).Append(';').Append(Number(pad.Y));
            }

            api.SetUnitCustomData(zone.Builder, DiagnosticsPadsKey, text.ToString());
        }
    }

    /// <summary>States the cards one unit is offering, so a harness picks from the same three a player would see.</summary>
    private static void PublishOffer(IGameAPI api, UnitId unit, List<int> options, string[] cards)
    {
        if (!api.CheatsEnabled)
            return;

        var text = new StringBuilder();
        foreach (int option in options)
        {
            if (option < 0 || option >= cards.Length)
                continue;
            if (text.Length > 0)
                text.Append(',');
            text.Append(cards[option]);
        }

        api.SetUnitCustomData(unit, DiagnosticsOfferKey, text.ToString());
    }

    private string BuildZoneDiagnostics(IGameAPI api, ZoneState zone)
    {
        PlayerId player = api.GetPlayer(zone.Index);

        int towers = 0;
        int tier = 0;
        int offSpot = 0;
        float offDistance = 0f;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner != zone.Index || tower.Unit.IsDead)
                continue;
            towers++;
            tier = Math.Max(tier, tower.Tier);
            float offset = DistanceToBuildSpot(zone, tower.Unit.Position);
            if (offset > 0.01f)
            {
                offSpot++;
                offDistance = Math.Max(offDistance, offset);
            }
        }

        int blueprints = 0;
        foreach (BlueprintState blueprint in _blueprints)
        {
            if (blueprint.Owner == zone.Index && !blueprint.Unit.IsDead)
                blueprints++;
        }

        int creeps = 0;
        foreach (CreepState creep in _creeps)
        {
            if (creep.Owner == zone.Index && !creep.Unit.IsDead)
                creeps++;
        }

        var text = new StringBuilder(192);
        text.Append("zone=").Append(zone.Zone);
        text.Append(" seat=").Append(zone.Index);
        text.Append(" team=").Append(zone.Team);
        text.Append(" target=").Append(zone.Target);
        text.Append(" computer=").Append(player.IsComputer ? 1 : 0);
        text.Append(" active=").Append(player.IsActive ? 1 : 0);
        text.Append(" lives=").Append(zone.Lives);
        text.Append(" gold=").Append((int)player.Gold);
        text.Append(" wood=").Append((int)player.Wood);
        text.Append(" free=").Append(FreeFood(api, zone.Index));
        text.Append(" cap=").Append(player.GetMaxPopulation());
        text.Append(" pop=").Append(player.GetCurrentPopulation());
        text.Append(" waves=").Append(zone.Waves);
        text.Append(" towers=").Append(towers);
        text.Append(" offSpot=").Append(offSpot);
        text.Append(" offDist=").Append(Number(offDistance));
        text.Append(" blueprints=").Append(blueprints);
        text.Append(" creeps=").Append(creeps);
        text.Append(" leaks=").Append(zone.Leaks);
        text.Append(" eliminated=").Append(zone.Eliminated ? 1 : 0);
        text.Append(" streak=").Append(zone.Streak);
        text.Append(" tier=").Append(tier);
        text.Append(" stars=").Append(zone.StarPurchases);
        text.Append(" resting=").Append(zone.Resting ? 1 : 0);
        text.Append(" start=").Append(zone.StartTower).Append(':').Append(zone.StartCreep);
        text.Append(" builder=").Append(zone.Builder.IsValid && !zone.Builder.IsDead ? 1 : 0);
        return text.ToString();
    }

    private string BuildGlobalDiagnostics(IGameAPI api)
    {
        int creeps = 0;
        foreach (CreepState creep in _creeps)
        {
            if (!creep.Unit.IsDead)
                creeps++;
        }

        int towers = 0;
        foreach (TowerState tower in _towers)
        {
            if (!tower.Unit.IsDead)
                towers++;
        }

        var text = new StringBuilder(256);
        text.Append("t=").Append(Number(api.GameElapsedTime));
        text.Append(" seats=");
        foreach (ZoneState zone in _zones)
        {
            text.Append(zone.Index).Append('@').Append(zone.Zone).Append(':').Append(zone.Team).Append(':')
                .Append(api.GetPlayer(zone.Index).IsComputer ? 'c' : 'h').Append(',');
        }

        text.Append(" creeps=").Append(creeps);
        text.Append(" towers=").Append(towers);
        text.Append(" targets=");
        foreach (ZoneState zone in _zones)
        {
            if (zone.Eliminated)
                continue;
            text.Append(zone.Zone).Append('>').Append(zone.Target).Append(',');
        }
        text.Append(" boss=").Append(_boss.Alive ? 1 : 0);
        text.Append(" bossPool=").Append((int)_boss.Pool);
        text.Append(" bossCopies=").Append(_boss.Copies.Count);
        text.Append(" bossSpawns=").Append(_diagBossSpawns);
        text.Append(" bossCopySpawns=").Append(_diagBossCopies);
        text.Append(" bossHits=").Append(_diagBossHits);
        text.Append(" bossTowerHits=").Append(_diagBossTowerHits);
        text.Append(" bossDamage=").Append((int)_diagBossDamage);
        text.Append(" projectiles=").Append(_diagProjectiles);
        text.Append(" leaks=").Append(_diagLeaks);
        text.Append(" leakJumps=").Append(_diagLeakZoneJumps);
        text.Append(" reorders=").Append(_diagUnstickReorders);
        text.Append(" unstick=").Append(_diagUnstickTeleports);
        text.Append(" aiBuilds=").Append(_diagAiBuilds);
        text.Append(" humanBuilds=").Append(_diagHumanBuilds);
        return text.ToString();
    }

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
