using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private sealed record DropTier(string ItemId, int Amount);

    private const float DropScatter = 0.4f;
    private const float DropClearRadius = 2.5f;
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

        Vector2 spot = DropSpot(api, owner, at);

        if (api.RandomFloat(0f, 1f) < CoinDropChance)
            PlaceDrop(api, owner, spot, PickTier(api, CoinTiers));

        if (api.RandomFloat(0f, 1f) < WoodDropChance)
            PlaceDrop(api, owner, spot, PickTier(api, WoodTiers));

        if (api.RandomFloat(0f, 1f) < SigilDropChance)
        {
            string sigilId = PickSigil(api);
            Vector2 landing = Scatter(api, spot);
            TrackDrop(owner, api.SpawnLootItem(sigilId, landing, 1, SigilLifetimeSeconds), landing, sigilId, 0, false);
        }
    }

    /// <summary>
    ///     Chooses where a creep's drop lies: the buildable pad nearest the body that no unit already stands on. The
    ///     engine lifts a ground item for whichever unit stands nearest it, so a drop left on the creep road is taken by
    ///     the next creep in line before the builder can walk to it. A clear pad on the defender's own platform stays put
    ///     until one of the defender's units reaches it.
    /// </summary>
    private Vector2 DropSpot(IGameAPI api, ZoneState owner, Vector3 at)
    {
        var body = new Vector2(at.X, at.Z);
        if (!HasRoad(owner.Zone))
            return body;

        Vector2 fallback = body;
        float fallbackGap = float.MaxValue;
        Vector2 clear = body;
        float clearGap = float.MaxValue;

        foreach (Vector2 pad in _roads[owner.Zone].Pads)
        {
            float gap = Vector2.DistanceSquared(pad, body);
            if (gap < fallbackGap)
            {
                fallbackGap = gap;
                fallback = pad;
            }

            if (Occupied(owner.Index, pad) || gap >= clearGap || !PadIsClear(api, pad))
                continue;

            clearGap = gap;
            clear = pad;
        }

        return clearGap < float.MaxValue ? clear : fallback;
    }

    private static bool PadIsClear(IGameAPI api, Vector2 pad)
    {
        float height = api.GetTerrainHeight(pad.X, pad.Y);
        var center = new Vector3(pad.X, height, pad.Y);
        foreach (UnitId unit in api.GetUnitsInRadius(center, DropClearRadius))
        {
            if (!unit.IsDead)
                return false;
        }

        return true;
    }

    private static Vector2 Scatter(IGameAPI api, Vector2 spot)
    {
        float angle = api.RandomFloat(0f, MathF.PI * 2f);
        float distance = api.RandomFloat(0.15f, DropScatter);
        return new Vector2(spot.X + (MathF.Cos(angle) * distance), spot.Y + (MathF.Sin(angle) * distance));
    }

    private void PlaceDrop(IGameAPI api, ZoneState owner, Vector2 spot, DropTier tier)
    {
        Vector2 landing = Scatter(api, spot);
        LootItemId item = api.SpawnLootItem(tier.ItemId, landing, 1, CurrencyLifetimeSeconds);
        TrackDrop(owner, item, landing, tier.ItemId, tier.Amount, true);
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

    /// <summary>
    ///     Settles every drop the engine has lifted off the ground. The engine takes a ground item for the nearest unit
    ///     on its own and does not raise <see cref="IGameAPI.OnLootItemCollected" /> for that pickup, so a drop would
    ///     otherwise leave the world with nothing paid for it. The unit standing where the drop lay tells who took it:
    ///     when one of the owner's units has it the owner is paid, and a sigil a soldier took goes back to the builder.
    /// </summary>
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
