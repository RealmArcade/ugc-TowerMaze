using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private sealed record DropTier(string ItemId, int Amount);

    private const float DropSearchRadius = 3.5f;

    private static readonly DropTier[] CoinTiers =
    {
        new("item/coin_small", 1),
        new("item/coin_middle", 5),
        new("item/coin_large", 25),
    };

    private static readonly DropTier[] WoodTiers =
    {
        new("item/wood_small", 1),
        new("item/wood_middle", 5),
        new("item/wood_large", 25),
    };

    private sealed class DropRecord
    {
        public LootItemId Loot;
        public string ItemId = string.Empty;
        public int Amount;
        public bool IsCurrency;
        public int Owner;
        public Vector2 Spot;
    }

    private readonly Dictionary<int, DropRecord> _drops = new();
    private readonly List<int> _dropIds = new();

    private void RollCreepDrop(IGameAPI api, Vector3 at, int zone)
    {
        ZoneState? owner = ZoneByZone(zone);
        if (owner == null || owner.Eliminated)
            return;

        // Loot lies exactly where the creep fell, even when another unit stands on that spot.
        var spot = new Vector2(at.X, at.Z);

        if (api.RandomFloat(0f, 1f) < CoinDropChance)
            PlaceDrop(api, owner, spot, PickTier(api, CoinTiers));

        if (api.RandomFloat(0f, 1f) < WoodDropChance)
            PlaceDrop(api, owner, spot, PickTier(api, WoodTiers));

        if (api.RandomFloat(0f, 1f) < SigilDropChance)
        {
            string sigilId = PickSigil(api);
            TrackDrop(owner, api.SpawnLootItem(sigilId, spot, 1, SigilLifetimeSeconds), spot, sigilId, 0, false);
        }
    }

    private void PlaceDrop(IGameAPI api, ZoneState owner, Vector2 spot, DropTier tier)
    {
        LootItemId item = api.SpawnLootItem(tier.ItemId, spot, 1, CurrencyLifetimeSeconds);
        TrackDrop(owner, item, spot, tier.ItemId, tier.Amount, true);
    }

    private void TrackDrop(ZoneState owner, LootItemId loot, Vector2 spot, string itemId, int amount, bool isCurrency)
    {
        if (!loot.IsValid)
            return;

        _drops[loot.Value] = new DropRecord
        {
            Loot = loot,
            ItemId = itemId,
            Amount = amount,
            IsCurrency = isCurrency,
            Owner = owner.Index,
            Spot = spot,
        };
        _dropIds.Add(loot.Value);
    }

    private static DropTier PickTier(IGameAPI api, DropTier[] tiers)
    {
        float roll = api.RandomFloat(0f, 1f);
        float running = 0f;
        for (int index = 0; index < tiers.Length; index++)
        {
            running += DropTierChances[index];
            if (roll < running)
                return tiers[index];
        }

        return tiers[0];
    }

    private static string PickSigil(IGameAPI api)
    {
        int index = api.RandomInt(0, MapContent.Soldiers.Length - 1);
        return "item/sigil_" + MapContent.Soldiers[index].Slug;
    }

    private void UpdateDrops(IGameAPI api)
    {
        for (int index = _dropIds.Count - 1; index >= 0; index--)
        {
            int key = _dropIds[index];
            if (!_drops.TryGetValue(key, out DropRecord? record))
            {
                _dropIds.RemoveAt(index);
                continue;
            }

            if (!record.Loot.IsDespawned)
                continue;

            _dropIds.RemoveAt(index);
            _drops.Remove(key);
            SettleDrop(api, record, UnitId.Invalid);
        }
    }

    private void OnLootCollected(IGameAPI api, LootItemId loot, UnitId collector)
    {
        if (!_drops.TryGetValue(loot.Value, out DropRecord? record))
            return;

        _drops.Remove(loot.Value);
        _dropIds.Remove(loot.Value);
        SettleDrop(api, record, collector);
    }

    private void SettleDrop(IGameAPI api, DropRecord record, UnitId collector)
    {
        ZoneState? owner = ZoneByIndex(record.Owner);
        if (owner == null || owner.Eliminated)
            return;

        UnitId holder = collector;
        if (!holder.IsValid || holder.IsDead)
            holder = FindHolder(api, record);

        if (!holder.IsValid || holder.IsDead)
            return;

        if (record.IsCurrency)
        {
            TakeOne(holder, record.ItemId);
            CreditOwner(api, owner, record, holder.Position);
            return;
        }

        if (holder == owner.Builder)
        {
            api.ShowPlayerFeedbackText(owner.Index, "The builder picked up the " + SigilName(record.ItemId)
                + ". Drop it from the builder's inventory onto a soldier to hand it over.", new Vector3(0.75f, 0.8f, 1f));
            return;
        }

        TakeOne(holder, record.ItemId);
        HandSigilToBuilder(api, owner, record.ItemId);
        api.ShowPlayerFeedbackText(owner.Index, "Only the builder may carry a sigil: the " + SigilName(record.ItemId)
            + " went to your builder.", new Vector3(0.9f, 0.7f, 0.4f));
    }

    private static UnitId FindHolder(IGameAPI api, DropRecord record)
    {
        float height = api.GetTerrainHeight(record.Spot.X, record.Spot.Y);
        var center = new Vector3(record.Spot.X, height, record.Spot.Y);

        UnitId fallback = UnitId.Invalid;
        foreach (UnitId unit in api.GetUnitsInRadius(center, DropSearchRadius))
        {
            if (unit.IsDead || unit.GetItemCharges(record.ItemId) <= 0)
                continue;

            if (unit.Player == record.Owner)
                return unit;

            if (!fallback.IsValid)
                fallback = unit;
        }

        return fallback;
    }

    private static void TakeOne(UnitId unit, string itemId)
    {
        int held = unit.GetItemCharges(itemId);
        if (held > 0)
            unit.SetItemCharges(itemId, held - 1);
    }

    private static void CreditOwner(IGameAPI api, ZoneState owner, DropRecord record, Vector3 at)
    {
        bool isCoin = record.ItemId.StartsWith("item/coin", StringComparison.Ordinal);
        if (isCoin)
            api.AdjustPlayerGold(owner.Index, record.Amount);
        else
            api.AdjustPlayerWood(owner.Index, record.Amount);

        api.CreateFloatingText(
            "+" + record.Amount + (isCoin ? " gold" : " wood"),
            at + new Vector3(0f, 3f, 0f),
            isCoin ? new Vector3(1f, 0.85f, 0.3f) : new Vector3(0.55f, 0.8f, 0.4f),
            1.5f);
    }

    private static void HandSigilToBuilder(IGameAPI api, ZoneState owner, string itemId)
    {
        if (!owner.Builder.IsValid || owner.Builder.IsDead)
            return;

        Vector3 at = owner.Builder.Position;
        api.SpawnLootItem(itemId, new Vector2(at.X, at.Z), 1, SigilLifetimeSeconds);
    }

    private static string? FirstSigilOf(UnitId unit)
    {
        IReadOnlyList<string> items = unit.GetItems();
        foreach (string item in items)
        {
            if (item.StartsWith("item/sigil_", StringComparison.Ordinal))
                return item;
        }

        return null;
    }

    private static string SigilName(string itemId)
    {
        foreach (SoldierDef soldier in MapContent.Soldiers)
        {
            if (itemId == "item/sigil_" + soldier.Slug)
                return soldier.Name + " sigil";
        }

        return "sigil";
    }
}
