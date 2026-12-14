using System;
using System.Collections.Generic;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private const string StandingsBoard = "tm_standings";
    private const string OffenseBoard = "tm_offense";
    private const string DefenseBoard = "tm_defense";
    private const string EconomyBoard = "tm_economy";
    private const string FactionBoard = "tm_factions";
    private const string TierBoard = "tm_tiers";

    private static readonly Faction[] FactionOrder =
    {
        Faction.Human,
        Faction.Orc,
        Faction.Elf,
        Faction.Demon,
    };

    private void SetupLeaderboard(IGameAPI api)
    {
        api.SetLeaderboardBoard(StandingsBoard, "Standings", true);
        api.SetLeaderboardBoard(OffenseBoard, "Offense", true);
        api.SetLeaderboardBoard(DefenseBoard, "Defense", true);
        api.SetLeaderboardBoard(EconomyBoard, "Economy", true);
        api.SetLeaderboardBoard(FactionBoard, "Faction Counts", true);
        api.SetLeaderboardBoard(TierBoard, "Tier Progress", true);
        RefreshLeaderboard(api);
    }

    private void RefreshLeaderboard(IGameAPI api)
    {
        if (_zones.Count == 0)
            return;

        api.ClearLeaderboardBoard(StandingsBoard);
        api.ClearLeaderboardBoard(OffenseBoard);
        api.ClearLeaderboardBoard(DefenseBoard);
        api.ClearLeaderboardBoard(EconomyBoard);
        api.ClearLeaderboardBoard(FactionBoard);
        api.ClearLeaderboardBoard(TierBoard);

        foreach (ZoneState zone in Ranked((left, right) =>
        {
            int order = right.Lives.CompareTo(left.Lives);
            return order != 0 ? order : right.Waves.CompareTo(left.Waves);
        }))
        {
            string value = zone.Eliminated
                ? "overrun | wave " + zone.Waves
                : zone.Lives + " lives | wave " + zone.Waves + " | streak " + zone.Streak;
            api.AddLeaderboardBoardRow(StandingsBoard, -1, string.Empty, RowLabel(api, zone), value);
        }

        foreach (ZoneState zone in Ranked((left, right) =>
        {
            int order = right.Sent.CompareTo(left.Sent);
            return order != 0 ? order : right.BossDamage.CompareTo(left.BossDamage);
        }))
        {
            api.AddLeaderboardBoardRow(OffenseBoard, -1, string.Empty, RowLabel(api, zone),
                zone.Sent + " sent | " + (int)zone.BossDamage + " boss damage");
        }

        foreach (ZoneState zone in Ranked((left, right) =>
        {
            int order = right.Kills.CompareTo(left.Kills);
            return order != 0 ? order : left.Leaks.CompareTo(right.Leaks);
        }))
        {
            api.AddLeaderboardBoardRow(DefenseBoard, -1, string.Empty, RowLabel(api, zone),
                zone.Kills + " kills | " + zone.Leaks + " leaked | " + ActiveSoldiers(zone.Index) + " soldiers");
        }

        foreach (ZoneState zone in Ranked((left, right) =>
        {
            int order = right.SoldiersBuilt.CompareTo(left.SoldiersBuilt);
            return order != 0 ? order : api.GetPlayer(right.Index).Gold.CompareTo(api.GetPlayer(left.Index).Gold);
        }))
        {
            PlayerId player = api.GetPlayer(zone.Index);
            api.AddLeaderboardBoardRow(EconomyBoard, -1, string.Empty, RowLabel(api, zone),
                (int)player.Gold + " gold | " + (int)player.Wood + " wood | " + FreeFood(api, zone.Index) + " food"
                + " | " + MergeLevels(zone.Index) + " tower levels");
        }

        RefreshTraitBoards(api);
    }

    private void RefreshTraitBoards(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            string group = RowLabel(api, zone);
            api.SetLeaderboardBoardGroup(FactionBoard, zone.Index, group);
            api.SetLeaderboardBoardGroup(TierBoard, zone.Index, group);

            foreach (Faction faction in FactionOrder)
            {
                api.AddLeaderboardBoardRow(FactionBoard, zone.Index, group, faction.ToString(),
                    zone.Traits[(int)faction].ToString());
            }

            var named = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SoldierState soldier in _soldiers)
            {
                if (soldier.Owner != zone.Index || soldier.Unit.IsDead)
                    continue;

                string name = soldier.Def.Name;
                int seen = named.TryGetValue(name, out int before) ? before + 1 : 1;
                named[name] = seen;

                string label = name + (seen > 1 ? " #" + seen : string.Empty) + " (T" + soldier.RecipeTier + ")";
                api.AddLeaderboardBoardRow(TierBoard, zone.Index, group, label, NextTierNeed(soldier, zone));
            }
        }
    }

    private static string NextTierNeed(SoldierState soldier, ZoneState zone)
    {
        if (soldier.RecipeTier >= 2)
            return "maxed";

        Recipe next = soldier.RecipeTier == 0 ? soldier.Def.Tier1 : soldier.Def.Tier2;
        var parts = new List<string>(4);
        AddNeed(parts, Faction.Human, next.Human - zone.Traits[(int)Faction.Human]);
        AddNeed(parts, Faction.Orc, next.Orc - zone.Traits[(int)Faction.Orc]);
        AddNeed(parts, Faction.Elf, next.Elf - zone.Traits[(int)Faction.Elf]);
        AddNeed(parts, Faction.Demon, next.Demon - zone.Traits[(int)Faction.Demon]);
        return parts.Count == 0 ? "ready" : string.Join(" + ", parts);
    }

    private static void AddNeed(List<string> parts, Faction faction, int missing)
    {
        if (missing > 0)
            parts.Add(missing + "x " + faction);
    }

    private List<ZoneState> Ranked(Comparison<ZoneState> order)
    {
        var ranked = new List<ZoneState>(_zones);
        ranked.Sort(order);
        return ranked;
    }

    private static string RowLabel(IGameAPI api, ZoneState zone) =>
        "P" + (zone.Zone + 1) + " " + api.GetPlayerName(zone.Index);

    private int ActiveSoldiers(int seat)
    {
        int count = 0;
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner == seat && !soldier.Unit.IsDead)
                count++;
        }

        return count;
    }

    private int MergeLevels(int seat)
    {
        int levels = 0;
        foreach (SoldierState soldier in _soldiers)
        {
            if (soldier.Owner == seat && !soldier.Unit.IsDead)
                levels += UnitLevel(soldier.Unit);
        }

        return levels;
    }
}
