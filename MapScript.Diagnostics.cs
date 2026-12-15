using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using Realm.MapAPI;

namespace Realm.Maps;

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

    private void PublishPads(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            var text = new StringBuilder();
            if (!HasRoad(zone.Zone))
            {
                api.SetUnitCustomData(zone.Builder, DiagnosticsPadsKey, string.Empty);
                continue;
            }

            foreach (Vector2 pad in _roads[zone.Zone].Pads)
            {
                if (text.Length > 0)
                    text.Append(',');
                text.Append(Number(pad.X)).Append(';').Append(Number(pad.Y));
            }

            api.SetUnitCustomData(zone.Builder, DiagnosticsPadsKey, text.ToString());
        }
    }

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

        int soldiers = 0;
        int levels = 0;
        int offSpot = 0;
        float offDistance = 0f;
        string offKind = string.Empty;
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner != zone.Index || soldier.Unit.IsDead)
                continue;
            soldiers++;
            levels += UnitLevel(soldier.Unit);
            float offset = DistanceToBuildSpot(zone, soldier.Unit.Position);
            if (offset > 0.01f)
            {
                offSpot++;
                offDistance = Math.Max(offDistance, offset);
                if (offKind.Length == 0)
                    offKind = soldier.Unit.TemplateID + ":" + (soldier.Unit.GetCustomData("tm_kind") ?? "?") + ":a"
                        + (soldier.Active ? 1 : 0) + "@" + (int)soldier.Unit.Position.X + "," + (int)soldier.Unit.Position.Z;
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

        int drops = 0;
        foreach (DropRecord record in _drops.Values)
        {
            if (record.Owner == zone.Index && !record.Loot.IsDespawned)
                drops++;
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
        text.Append(" waves=").Append(_wave);
        text.Append(" soldiers=").Append(soldiers);
        text.Append(" offSpot=").Append(offSpot);
        text.Append(" offDist=").Append(Number(offDistance));
        text.Append(" offKind=").Append(offKind.Length == 0 ? "-" : offKind);
        text.Append(" blueprints=").Append(blueprints);
        text.Append(" creeps=").Append(creeps);
        text.Append(" leaks=").Append(zone.Leaks);
        text.Append(" eliminated=").Append(zone.Eliminated ? 1 : 0);
        text.Append(" streak=").Append(zone.Streak);
        text.Append(" levels=").Append(levels);
        text.Append(" resting=").Append(_waveResting ? 1 : 0);
        text.Append(" start=").Append(zone.StartSoldier);
        text.Append(" builder=").Append(zone.Builder.IsValid && !zone.Builder.IsDead ? 1 : 0);
        text.Append(" mana=").Append((int)(zone.Builder.IsDead ? 0f : zone.Builder.Mana));
        text.Append(" aiDraft=").Append(zone.AiDrafts);
        text.Append(" aiReroll=").Append(zone.AiRerolls);
        text.Append(" aiFood=").Append(zone.AiFoodBuys);
        text.Append(" aiSpell=").Append(zone.AiSpells);
        text.Append(" aiSmite=").Append(zone.AiSmites);
        bool smiteBoss = _boss.Alive && _boss.Serial > 0 && zone.AiSmiteBoss == _boss.Serial;
        text.Append(" aiSmitePct=").Append(smiteBoss ? zone.AiSmitePercent : -1);
        text.Append(" aiSmitePoolPct=").Append(smiteBoss && zone.AiSmiteCastBoss == _boss.Serial ? zone.AiSmitePoolPct : -1);
        text.Append(" aiMiss=").Append(zone.AiMisses);
        text.Append(" aiMerge=").Append(zone.AiMerges);
        text.Append(" aiSwap=").Append(zone.AiSwaps);
        text.Append(" aiSell=").Append(zone.AiSells);
        text.Append(" aiFallback=").Append(zone.AiFallbacks);
        text.Append(" aiLoot=").Append(zone.AiLootPicks);
        text.Append(" aiEquip=").Append(zone.AiEquips);
        text.Append(" aiItemBuy=").Append(zone.AiItemBuys);
        text.Append(" aiItemReroll=").Append(zone.AiItemRerolls);
        text.Append(" aiDrops=").Append(drops);
        text.Append(" aiShrine=");
        bool firstShrine = true;
        foreach (KeyValuePair<string, int> used in zone.AiSpellUse)
        {
            if (!firstShrine)
                text.Append(',');
            firstShrine = false;
            text.Append(used.Key);
        }

        text.Append(" aiWait=").Append(Number(AiIdleSeconds(api, zone)));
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

        int soldiers = 0;
        foreach (SoldierState soldier in _soldiers)
        {
            if (!soldier.Unit.IsDead)
                soldiers++;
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
        text.Append(" soldiers=").Append(soldiers);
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

        int drafts = 0;
        int rerolls = 0;
        int food = 0;
        int spells = 0;
        int smites = 0;
        int misses = 0;
        int merges = 0;
        int swaps = 0;
        int sells = 0;
        int fallbacks = 0;
        int equips = 0;
        int itemBuys = 0;
        int itemRerolls = 0;
        float wait = 0f;
        foreach (ZoneState zone in _zones)
        {
            if (!api.GetPlayer(zone.Index).IsComputer)
                continue;
            drafts += zone.AiDrafts;
            rerolls += zone.AiRerolls;
            food += zone.AiFoodBuys;
            spells += zone.AiSpells;
            smites += zone.AiSmites;
            misses += zone.AiMisses;
            merges += zone.AiMerges;
            swaps += zone.AiSwaps;
            sells += zone.AiSells;
            fallbacks += zone.AiFallbacks;
            equips += zone.AiEquips;
            itemBuys += zone.AiItemBuys;
            itemRerolls += zone.AiItemRerolls;
            wait = MathF.Max(wait, AiIdleSeconds(api, zone));
        }

        text.Append(" aiDraft=").Append(drafts);
        text.Append(" aiReroll=").Append(rerolls);
        text.Append(" aiFood=").Append(food);
        text.Append(" aiSpell=").Append(spells);
        text.Append(" aiSmite=").Append(smites);
        text.Append(" aiMiss=").Append(misses);
        text.Append(" aiMerge=").Append(merges);
        text.Append(" aiSwap=").Append(swaps);
        text.Append(" aiSell=").Append(sells);
        text.Append(" aiFallback=").Append(fallbacks);
        text.Append(" aiEquip=").Append(equips);
        text.Append(" aiItemBuy=").Append(itemBuys);
        text.Append(" aiItemReroll=").Append(itemRerolls);
        text.Append(" aiWait=").Append(Number(wait));
        return text.ToString();
    }

    // Seconds since this bot last pressed one of its buttons. A large number means it sat still.
    private static float AiIdleSeconds(IGameAPI api, ZoneState zone)
    {
        if (!api.GetPlayer(zone.Index).IsComputer)
            return 0f;

        return MathF.Max(0f, api.GameElapsedTime - zone.AiLastActionAt);
    }

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
