using System;
using System.Collections.Generic;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// The match's scoreboard: six boards. Four rank every seat on one part of play, so the same panel answers "who is
/// winning", "who is sending the most creeps", "who is actually holding their maze" and "who has the money". The last
/// two are grouped by seat and open on the viewer's own group, so they answer "what traits have I collected" and "what
/// do my towers still need before their next tier unlocks".
/// </summary>
public partial class MapScript
{
    private const string StandingsBoard = "tm_standings";
    private const string OffenseBoard = "tm_offense";
    private const string DefenseBoard = "tm_defense";
    private const string EconomyBoard = "tm_economy";
    private const string FactionBoard = "tm_factions";
    private const string TierBoard = "tm_tiers";

    /// <summary>The factions in the order recipes are written, which is the order both trait boards read them in.</summary>
    private static readonly Faction[] FactionOrder =
    {
        Faction.Human,
        Faction.Orc,
        Faction.Elf,
        Faction.Demon,
    };

    /// <summary>
    /// Declares the boards once at match start. Rows are ungrouped, so every player sees the whole table rather than
    /// only their own line, which is what makes each board a leaderboard instead of a personal sheet.
    /// </summary>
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

    /// <summary>
    /// Rewrites every board from the live state. Boards are cleared and rebuilt because a row can only be appended, and
    /// a seat that climbed to the top should be at the top rather than where it was last tick.
    /// </summary>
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
                zone.Kills + " kills | " + zone.Leaks + " leaked | " + ActiveTowers(zone.Index) + " towers");
        }

        foreach (ZoneState zone in Ranked((left, right) =>
        {
            int order = right.TowersBuilt.CompareTo(left.TowersBuilt);
            return order != 0 ? order : api.GetPlayer(right.Index).Gold.CompareTo(api.GetPlayer(left.Index).Gold);
        }))
        {
            PlayerId player = api.GetPlayer(zone.Index);
            api.AddLeaderboardBoardRow(EconomyBoard, -1, string.Empty, RowLabel(api, zone),
                (int)player.Gold + " gold | " + (int)player.Wood + " wood | " + FreeFood(api, zone.Index) + " food"
                + " | " + zone.StarPurchases + " stars");
        }

        RefreshTraitBoards(api);
    }

    /// <summary>
    /// Writes the two boards a seat reads about its own towers. Both are grouped by seat, which is what makes each
    /// client open them on its own line: the board carries every seat so the group selector still lists them all.
    /// </summary>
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

            // Two towers of one kind are told apart by their count, so a seat can read a line per tower it has raised.
            var named = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (TowerState tower in _towers)
            {
                if (tower.Owner != zone.Index || tower.Unit.IsDead)
                    continue;

                string name = tower.Def.Name;
                int seen = named.TryGetValue(name, out int before) ? before + 1 : 1;
                named[name] = seen;

                string label = name + (seen > 1 ? " #" + seen : string.Empty) + " (T" + tower.Tier + ")";
                api.AddLeaderboardBoardRow(TierBoard, zone.Index, group, label, NextTierNeed(tower, zone));
            }
        }
    }

    /// <summary>
    /// What one tower still needs from each faction before its next tier unlocks, such as "1x Human + 2x Orc". A tower
    /// that already holds the recipe reads "ready", and one at the last tier reads "maxed".
    /// </summary>
    private static string NextTierNeed(TowerState tower, ZoneState zone)
    {
        if (tower.Tier >= 2)
            return "maxed";

        Recipe next = tower.Tier == 0 ? tower.Def.Tier1 : tower.Def.Tier2;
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

    /// <summary>A copy of the seats in the order the board wants them; the comparisons above only read state.</summary>
    private List<ZoneState> Ranked(Comparison<ZoneState> order)
    {
        var ranked = new List<ZoneState>(_zones);
        ranked.Sort(order);
        return ranked;
    }

    private static string RowLabel(IGameAPI api, ZoneState zone) =>
        "P" + (zone.Zone + 1) + " " + api.GetPlayerName(zone.Index);

    private int ActiveTowers(int seat)
    {
        int count = 0;
        foreach (TowerState tower in _towers)
        {
            if (tower.Owner == seat && !tower.Unit.IsDead)
                count++;
        }

        return count;
    }
}
