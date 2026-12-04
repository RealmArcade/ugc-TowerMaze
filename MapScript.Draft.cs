using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>Drafting: two decks per player, the tower card and the creep card that switches it on.</summary>
public partial class MapScript
{
    private int DrawFrom(List<int> deck, bool[] drafted)
    {
        IGameAPI api = _api!;
        while (deck.Count > 0)
        {
            int index = api.RandomInt(0, deck.Count);
            int value = deck[index];
            deck.RemoveAt(index);
            if (!drafted[value])
                return value;
        }

        return -1;
    }

    private void OpenTowerDraft(ZoneState zone)
    {
        for (int card = 0; card < zone.TowerOffer.Length; card++)
        {
            if (zone.TowerOffer[card] < 0)
                zone.TowerOffer[card] = DrawFrom(zone.TowerDeck, zone.DraftedTowers);
        }
    }

    private void OpenCreepDraft(TowerState tower)
    {
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;
        for (int card = 0; card < tower.CreepOffer.Length; card++)
        {
            if (tower.CreepOffer[card] < 0)
                tower.CreepOffer[card] = DrawFrom(zone.CreepDeck, zone.DraftedCreeps);
        }
    }

    private void SendDraftMessage(IGameAPI api, ZoneState zone)
    {
        string line = "Tower draft:";
        for (int card = 0; card < zone.TowerOffer.Length; card++)
        {
            int index = zone.TowerOffer[card];
            line += index >= 0
                ? " [" + (card + 1) + "] " + MapContent.Towers[index].Name
                : " [" + (card + 1) + "] -";
        }

        api.SendMessageToPlayer(zone.Index, line + " (food " + zone.Food + ", gold " + (int)api.GetPlayer(zone.Index).Gold + ")");
    }

    private void SendCreepDraftMessage(IGameAPI api, ZoneState zone, TowerState tower)
    {
        string line = tower.Def.Name + " on platform " + (tower.Platform + 1) + " draft:";
        for (int card = 0; card < tower.CreepOffer.Length; card++)
        {
            int index = tower.CreepOffer[card];
            line += index >= 0
                ? " [" + (card + 1) + "] " + MapContent.Creeps[index].Name + " (" + MapContent.Creeps[index].Faction + ")"
                : " [" + (card + 1) + "] -";
        }

        api.SendMessageToPlayer(zone.Index, line);
    }

    private int FreeSlot(int owner, int platform)
    {
        for (int slot = 0; slot < SlotOffsets.Length; slot++)
        {
            bool taken = false;
            for (int index = 0; index < _towers.Count; index++)
            {
                TowerState tower = _towers[index];
                if (tower.Owner == owner && tower.Platform == platform && tower.Slot == slot && !tower.Unit.IsDead)
                {
                    taken = true;
                    break;
                }
            }

            if (!taken && PlatformsLocal[platform].Z > slot)
                return slot;
        }

        return -1;
    }

    private void HandleTowerCard(IGameAPI api, UnitId pedestal, int card)
    {
        ZoneState? zone = ZoneOfCaster(pedestal);
        if (zone == null || card < 0 || card >= 3)
            return;
        if (pedestal.GetCustomData("tm_platform") is not { } platformText)
            return;

        int platform = int.Parse(platformText);
        int offer = zone.TowerOffer[card];
        if (offer < 0)
        {
            api.SendMessageToPlayer(zone.Index, "That tower slot has already been drafted.");
            return;
        }

        if (zone.Food <= 0)
        {
            api.SendMessageToPlayer(zone.Index, "No food left: buy food with wood (400) or wait for the timer.");
            return;
        }

        int slot = FreeSlot(zone.Index, platform);
        if (slot < 0)
        {
            api.SendMessageToPlayer(zone.Index, "That platform is full.");
            return;
        }

        PlaceTower(api, zone, platform, slot, offer);
        zone.Food--;

        for (int index = 0; index < zone.TowerOffer.Length; index++)
        {
            if (index != card && zone.TowerOffer[index] >= 0)
                zone.TowerDeck.Add(zone.TowerOffer[index]);
            zone.TowerOffer[index] = -1;
        }

        api.Shuffle(zone.TowerDeck);
        OpenTowerDraft(zone);
        SendDraftMessage(api, zone);
    }

    private void HandleTowerReroll(IGameAPI api, UnitId pedestal)
    {
        ZoneState? zone = ZoneOfCaster(pedestal);
        if (zone == null)
            return;

        float cost = RerollCost(zone.TowerRerollCount);
        PlayerId player = api.GetPlayer(zone.Index);
        if (player.Gold < cost)
        {
            api.SendMessageToPlayer(zone.Index, "A tower reroll costs " + (int)cost + " gold.");
            return;
        }

        api.AdjustPlayerGold(zone.Index, -cost);
        zone.TowerRerollCount++;
        for (int index = 0; index < zone.TowerOffer.Length; index++)
        {
            if (zone.TowerOffer[index] >= 0)
                zone.TowerDeck.Add(zone.TowerOffer[index]);
            zone.TowerOffer[index] = -1;
        }

        api.Shuffle(zone.TowerDeck);
        OpenTowerDraft(zone);
        SendDraftMessage(api, zone);
    }

    private float RerollCost(int rerolls) => RerollGoldBase * MathF.Pow(RerollGoldGrow, rerolls);

    private void PlaceTower(IGameAPI api, ZoneState zone, int platform, int slot, int towerIndex)
    {
        TowerDef def = MapContent.Towers[towerIndex];
        Vector3 spot = PlatformSpot(zone.Zone, platform, slot);

        UnitId unit = api.SpawnUnitForPlayer(def.BuildingId, new Vector2(spot.X, spot.Z), zone.Index, true, true);
        api.SetUnitName(unit, def.Name);
        api.SetUnitInvulnerable(unit, true);
        api.EnableUnitAutoCombat(unit, false);
        api.SetAbilityState(unit, def.AbilityId, true, false);
        api.SetUnitCustomData(unit, "tm_kind", "tower");
        api.SetUnitCustomData(unit, "tm_owner", zone.Index.ToString());
        api.SetUnitOverheadBadge(unit, 1, api.GetPlayerColor(zone.Index));

        var tower = new TowerState
        {
            Unit = unit,
            Owner = zone.Index,
            Platform = platform,
            Slot = slot,
            Def = def,
            Stars = 1,
            Level = 1,
        };
        _towers.Add(tower);
        zone.DraftedTowers[towerIndex] = true;

        OpenCreepDraft(tower);
        SendCreepDraftMessage(api, zone, tower);
        api.CreateFloatingText(def.Name, spot + new Vector3(0f, 3f, 0f), api.GetPlayerColor(zone.Index), 1.5f);
    }

    private void HandleCreepCard(IGameAPI api, UnitId towerUnit, int card)
    {
        TowerState? tower = TowerOf(towerUnit);
        if (tower == null || tower.Active || card < 0 || card >= 3)
            return;
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        int offer = tower.CreepOffer[card];
        if (offer < 0)
        {
            api.SendMessageToPlayer(zone.Index, "That creep slot has already been drafted.");
            return;
        }

        BindCreep(api, zone, tower, offer);
    }

    private void HandleCreepReroll(IGameAPI api, UnitId towerUnit)
    {
        TowerState? tower = TowerOf(towerUnit);
        if (tower == null || tower.Active)
            return;
        ZoneState? zone = ZoneByIndex(tower.Owner);
        if (zone == null)
            return;

        float cost = RerollCost(zone.CreepRerollCount);
        if (api.GetPlayer(zone.Index).Gold < cost)
        {
            api.SendMessageToPlayer(zone.Index, "A creep reroll costs " + (int)cost + " gold.");
            return;
        }

        api.AdjustPlayerGold(zone.Index, -cost);
        zone.CreepRerollCount++;
        for (int index = 0; index < tower.CreepOffer.Length; index++)
        {
            if (tower.CreepOffer[index] >= 0)
                zone.CreepDeck.Add(tower.CreepOffer[index]);
            tower.CreepOffer[index] = -1;
        }

        api.Shuffle(zone.CreepDeck);
        OpenCreepDraft(tower);
        SendCreepDraftMessage(api, zone, tower);
    }

    private void BindCreep(IGameAPI api, ZoneState zone, TowerState tower, int creepIndex)
    {
        CreepDef creep = MapContent.Creeps[creepIndex];
        tower.CreepIndex = creepIndex;
        tower.Active = true;

        for (int index = 0; index < tower.CreepOffer.Length; index++)
        {
            if (index != -1 && tower.CreepOffer[index] >= 0 && tower.CreepOffer[index] != creepIndex)
                zone.CreepDeck.Add(tower.CreepOffer[index]);
            tower.CreepOffer[index] = -1;
        }

        api.Shuffle(zone.CreepDeck);
        zone.DraftedCreeps[creepIndex] = true;
        zone.Traits[(int)creep.Faction]++;

        // The creep's icon sits on the tower and only says which creep this tower sends.
        api.AddItemToUnit(tower.Unit, creep.SigilId);
        api.EnableUnitAutoCombat(tower.Unit, true);
        api.SetUnitTooltipText(tower.Unit, "Creep", creep.Name + " (" + creep.Faction + ")");

        RecomputeTier(api, zone, tower);

        Vector3 point = tower.Unit.Position;
        api.CreateFloatingText(creep.Name, point + new Vector3(0f, 3f, 0f), api.GetPlayerColor(zone.Index), 1.5f);
        api.SendMessageToPlayer(zone.Index, tower.Def.Name + " now sends " + creep.Name + " (" + creep.Faction + ").");
    }

    private void RecomputeTier(IGameAPI api, ZoneState zone, TowerState tower)
    {
        int tier = 0;
        if (tower.Def.Tier2.MetBy(zone.Traits))
            tier = 2;
        else if (tower.Def.Tier1.MetBy(zone.Traits))
            tier = 1;

        if (tier == tower.Tier)
        {
            if (!tower.Active)
                api.SetAbilityState(tower.Unit, tower.Def.AbilityId, true, false);
            return;
        }

        tower.Tier = tier;
        api.SetAbilityState(tower.Unit, tower.Def.AbilityId, tier == 0, false);
        if (tier > 0)
        {
            api.CreateFloatingText(tower.Def.Name + " ON", tower.Unit.Position + new Vector3(0f, 4f, 0f), new Vector3(0.4f, 1f, 0.4f), 2f);
            api.SendMessageToPlayer(zone.Index, tower.Def.Name + " unlocked tier " + tier + " (" + tower.Def.Ability + ").");
        }
    }

    private void RecomputeAllTiers(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            foreach (TowerState tower in _towers)
            {
                if (tower.Owner == zone.Index && tower.Active)
                    RecomputeTier(api, zone, tower);
            }
        }
    }

    private ZoneState? ZoneOfCaster(UnitId caster)
    {
        if (caster.GetCustomData("tm_owner") is not { } ownerText)
            return null;
        return ZoneByIndex(int.Parse(ownerText));
    }

    private void SetupLeaderboard(IGameAPI api)
    {
        api.SetLeaderboardBoard("tm_board", "Tower Maze", true);
        foreach (ZoneState zone in _zones)
        {
            api.SetLeaderboardBoardGroup("tm_board", zone.Index, api.GetPlayerName(zone.Index));
            api.AddLeaderboardRow("P" + (zone.Zone + 1) + " board", "drafting", api.GetPlayerColor(zone.Index));
        }

        RefreshLeaderboard(api);
    }

    private void RefreshLeaderboard(IGameAPI api)
    {
        foreach (ZoneState zone in _zones)
        {
            string label = "P" + (zone.Zone + 1);
            string traitText = zone.Traits[(int)Faction.Human] + "H " + zone.Traits[(int)Faction.Orc] + "O "
                + zone.Traits[(int)Faction.Elf] + "E " + zone.Traits[(int)Faction.Demon] + "D";
            api.SetLeaderboardValue(label + " board", zone.Lives + " lives | food " + zone.Food + " | wave " + zone.Waves + " | " + traitText);
        }
    }
}
