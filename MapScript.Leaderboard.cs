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
    private const string TierBoard = "tm_tiers";
    private const string SoldierBoard = "tm_soldier_scores";

    private const int TelemetryWaves = 5;

    private sealed class SoldierTelemetry
    {
        public float CreatedAt;
        public float WaveTowerDamage;
        public float WaveDurabilitySum;
        public int WaveDurabilityCount;

        private readonly List<float> _dpsWaves = new();
        private readonly List<float> _durabilityWaves = new();

        public float Dps { get; private set; }
        public float Durability { get; private set; }

        public void FinishWave(float duration)
        {
            AddSample(_dpsWaves, duration > 0f ? WaveTowerDamage / duration : 0f, out float dps);
            Dps = dps;

            if (WaveDurabilityCount > 0)
            {
                AddSample(_durabilityWaves, WaveDurabilitySum / WaveDurabilityCount, out float durability);
                Durability = durability;
            }

            WaveTowerDamage = 0f;
            WaveDurabilitySum = 0f;
            WaveDurabilityCount = 0;
        }

        private static void AddSample(List<float> samples, float value, out float weighted)
        {
            samples.Add(value);
            if (samples.Count > TelemetryWaves)
                samples.RemoveAt(0);
            weighted = WeightedAverage(samples);
        }

        private static float WeightedAverage(List<float> samples)
        {
            float total = 0f;
            float weights = 0f;
            for (int index = 0; index < samples.Count; index++)
            {
                float weight = index + 1;
                total += samples[index] * weight;
                weights += weight;
            }

            return weights > 0f ? total / weights : 0f;
        }
    }

    private void SetupLeaderboard(IGameAPI api)
    {
        api.SetLeaderboardBoard(StandingsBoard, "Standings", true);
        api.SetLeaderboardBoard(OffenseBoard, "Offense", true);
        api.SetLeaderboardBoard(DefenseBoard, "Defense", true);
        api.SetLeaderboardBoard(EconomyBoard, "Economy", true);
        api.SetLeaderboardBoard(TierBoard, "Ability Progress", true);
        api.SetLeaderboardBoard(SoldierBoard, "Soldier Scores", true);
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
        api.ClearLeaderboardBoard(TierBoard);
        api.ClearLeaderboardBoard(SoldierBoard);

        foreach (ZoneState zone in Ranked((left, right) =>
        {
            int order = right.Lives.CompareTo(left.Lives);
            return order != 0 ? order : left.Zone.CompareTo(right.Zone);
        }))
        {
            string value = zone.Eliminated
                ? "overrun"
                : zone.Lives + " lives | streak " + zone.Streak;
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

        RefreshTierBoard(api);
        RefreshSoldierBoard(api);
    }

    private void RefreshSoldierBoard(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            string group = RowLabel(api, zone);
            api.SetLeaderboardBoardGroup(SoldierBoard, zone.Index, group);

            var owned = new List<SoldierState>();
            foreach (SoldierState soldier in _soldiers)
            {
                if (soldier.Owner == zone.Index && !soldier.Unit.IsDead)
                    owned.Add(soldier);
            }

            if (owned.Count == 0)
                continue;

            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SoldierState soldier in owned)
            {
                string baseLabel = SoldierBaseLabel(soldier);
                counts.TryGetValue(baseLabel, out int count);
                counts[baseLabel] = count + 1;
            }

            var rows = new List<(string Label, SoldierState Soldier)>(owned.Count);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SoldierState soldier in owned)
            {
                string baseLabel = SoldierBaseLabel(soldier);
                string label = baseLabel;
                if (counts[baseLabel] > 1)
                {
                    seen.TryGetValue(baseLabel, out int ordinal);
                    ordinal++;
                    seen[baseLabel] = ordinal;
                    label = baseLabel + " #" + ordinal;
                }

                rows.Add((label, soldier));
            }

            rows.Sort((left, right) =>
            {
                int order = right.Soldier.Telemetry.Dps.CompareTo(left.Soldier.Telemetry.Dps);
                if (order != 0)
                    return order;
                order = right.Soldier.Telemetry.Durability.CompareTo(left.Soldier.Telemetry.Durability);
                if (order != 0)
                    return order;
                return string.CompareOrdinal(left.Label, right.Label);
            });

            foreach ((string label, SoldierState soldier) in rows)
            {
                string value = "DPS " + ScoreText(soldier.Telemetry.Dps)
                    + " | Durability " + ScoreText(soldier.Telemetry.Durability);
                api.AddLeaderboardBoardRow(SoldierBoard, zone.Index, group, label, value);
            }
        }
    }

    private static string SoldierBaseLabel(SoldierState soldier) =>
        soldier.Def.Name + " Lv " + UnitLevel(soldier.Unit);

    private static string ScoreText(float value) =>
        ((int)MathF.Round(MathF.Max(0f, value))).ToString();

    private void CreditTowerDamage(UnitId attacker, float damage)
    {
        if (damage <= 0f)
            return;

        SoldierState? soldier = SoldierOf(attacker);
        if (soldier == null || soldier.Unit.IsDead)
            return;

        soldier.Telemetry.WaveTowerDamage += damage;
    }

    private static void RecordCreepDurability(CreepState creep, bool leaked)
    {
        if (creep.IsBoss || creep.Source == null)
            return;

        float observed = creep.ObservedDamage;
        if (leaked)
            observed += MathF.Max(0f, creep.Unit.Health);

        if (observed > 0f)
        {
            creep.Source.WaveDurabilitySum += observed;
            creep.Source.WaveDurabilityCount++;
        }

        creep.ObservedDamage = 0f;
    }

    private void FinalizeWaveTelemetry(float now)
    {
        float waveStart = _telemetryWaveStartedAt;
        foreach (SoldierState soldier in _soldiers)
        {
            float start = MathF.Max(waveStart, soldier.Telemetry.CreatedAt);
            float duration = MathF.Max(1f, now - start);
            soldier.Telemetry.FinishWave(duration);
        }
    }

    private void RefreshTierBoard(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            string group = RowLabel(api, zone);
            api.SetLeaderboardBoardGroup(TierBoard, zone.Index, group);

            var towersByName = new Dictionary<string, List<SoldierState>>(StringComparer.Ordinal);
            var towerOrder = new List<string>();
            foreach (SoldierState soldier in _soldiers)
            {
                if (soldier.Owner != zone.Index || soldier.Unit.IsDead)
                    continue;

                string name = soldier.Def.Name;
                if (!towersByName.TryGetValue(name, out List<SoldierState>? towers))
                {
                    towers = new List<SoldierState>();
                    towersByName[name] = towers;
                    towerOrder.Add(name);
                }

                towers.Add(soldier);
            }

            foreach (string name in towerOrder)
            {
                List<SoldierState> towers = towersByName[name];
                var levels = new List<string>(towers.Count);
                foreach (SoldierState tower in towers)
                    levels.Add("Lv " + UnitLevel(tower.Unit));

                string label = name + " " + string.Join(", ", levels);
                api.AddLeaderboardBoardRow(TierBoard, zone.Index, group, label, NeededUnits(towers[0]));
            }
        }
    }

    private string NeededUnits(SoldierState soldier)
    {
        var needed = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (CreepPassive passive in soldier.Def.Passives)
        {
            if (AbilitySynergy.Passives.TryGetValue(passive, out string[]? recipe))
                AddNeededUnits(soldier.Owner, recipe, needed, seen);
        }

        foreach (TowerAbility ability in soldier.Def.Abilities)
        {
            if (AbilitySynergy.Abilities.TryGetValue(ability, out string[]? recipe))
                AddNeededUnits(soldier.Owner, recipe, needed, seen);
        }

        return needed.Count == 0 ? "none" : string.Join(", ", needed);
    }

    private void AddNeededUnits(int owner, string[] recipe, List<string> needed, HashSet<string> seen)
    {
        foreach (string slug in recipe)
        {
            int index = MapContent.SoldierIndex(slug);
            if (index >= 0 && SoldierByIndex(owner, index) != null)
                continue;

            string name = index >= 0 ? MapContent.Soldiers[index].Name : slug;
            if (seen.Add(name))
                needed.Add(name);
        }
    }

    private List<ZoneState> Ranked(Comparison<ZoneState> order)
    {
        var ranked = new List<ZoneState>(_zones);
        ranked.Sort(order);
        return ranked;
    }

    private string RowLabel(IGameAPI api, ZoneState zone)
    {
        string name = api.GetPlayerName(zone.Index);
        uint color = zone.Index >= 0 && zone.Index < _seatColors.Length ? _seatColors[zone.Index] : 0u;
        if (color == 0u)
            return api.FormatColoredPlayerName(zone.Index);

        return "P" + (zone.Zone + 1) + " [color=#" + ((color >> 8) & 0xFFFFFFu).ToString("X6") + "]"
            + name + "[/color]";
    }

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
