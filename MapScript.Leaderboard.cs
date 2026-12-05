using System;
using System.Collections.Generic;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// The match's scoreboard: four boards, each ranking every seat on one part of play. A player can switch between them,
/// so the same panel answers "who is winning", "who is sending the most creeps", "who is actually holding their maze"
/// and "who has the money" without a single line of it being unreadable.
/// </summary>
public partial class MapScript
{
    private const string StandingsBoard = "tm_standings";
    private const string OffenseBoard = "tm_offense";
    private const string DefenseBoard = "tm_defense";
    private const string EconomyBoard = "tm_economy";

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
