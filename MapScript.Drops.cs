using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private sealed record DropTier(string ItemId, int Amount, float Scale);

    private static readonly DropTier[] CoinTiers =
    {
        new("item/coin_small", 1, 1f),
        new("item/coin_middle", 5, 1.75f),
        new("item/coin_large", 25, 3f),
    };

    private static readonly DropTier[] WoodTiers =
    {
        new("item/wood_small", 1, 1f),
        new("item/wood_middle", 5, 1.75f),
        new("item/wood_large", 25, 3f),
    };

    private sealed class DropRecord
    {
        public string ItemId = string.Empty;
        public int Amount;
        public bool IsCurrency;
    }

    private readonly Dictionary<int, DropRecord> _drops = new();

    private void RollCreepDrop(IGameAPI api, Vector3 at)
    {
        if (api.RandomFloat(0f, 1f) < CoinDropChance)
            PlaceDrop(api, PickTier(api, CoinTiers), at);

        if (api.RandomFloat(0f, 1f) < WoodDropChance)
            PlaceDrop(api, PickTier(api, WoodTiers), at);

        if (api.RandomFloat(0f, 1f) < SigilDropChance)
        {
            string sigilId = PickSigil(api);
            LootItemId sigil = api.SpawnLootItem(sigilId, new Vector2(at.X, at.Z), 1, SigilLifetimeSeconds);
            if (!sigil.IsDespawned)
                _drops[sigil.Value] = new DropRecord { ItemId = sigilId, Amount = 0, IsCurrency = false };
        }
    }

    private void PlaceDrop(IGameAPI api, DropTier tier, Vector3 at)
    {
        float angle = api.RandomFloat(0f, MathF.PI * 2f);
        float distance = api.RandomFloat(0.5f, DropScatter);
        var spot = new Vector2(at.X + (MathF.Cos(angle) * distance), at.Z + (MathF.Sin(angle) * distance));

        LootItemId item = api.SpawnLootItem(tier.ItemId, spot, 1, CurrencyLifetimeSeconds);
        if (!item.IsDespawned)
            _drops[item.Value] = new DropRecord { ItemId = tier.ItemId, Amount = tier.Amount, IsCurrency = true };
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

    private void OnLootCollected(IGameAPI api, LootItemId loot, UnitId collector)
    {
        if (!_drops.TryGetValue(loot.Value, out DropRecord? record))
            return;
        _drops.Remove(loot.Value);

        if (!collector.IsValid || collector.IsDead)
            return;

        ZoneState? zone = ZoneByIndex(collector.Player);
        if (zone == null || zone.Eliminated)
            return;

        if (!record.IsCurrency)
        {
            if (collector.TemplateID != MapContent.BuilderUnitId)
            {
                collector.RemoveItem(record.ItemId);
                api.SpawnLootItem(record.ItemId, new Vector2(collector.Position.X, collector.Position.Z), 1, SigilLifetimeSeconds);
                api.ShowPlayerFeedbackText(zone.Index, "Only the builder may carry a sigil: send the builder to pick it up.",
                    new Vector3(0.9f, 0.7f, 0.4f));
                return;
            }

            api.ShowPlayerFeedbackText(zone.Index, "The builder picked up the " + SigilName(record.ItemId)
                + ". Use Gift on the builder to hand it to a soldier.", new Vector3(0.75f, 0.8f, 1f));
            return;
        }

        bool isCoin = record.ItemId.StartsWith("item/coin", StringComparison.Ordinal);
        if (isCoin)
            api.AdjustPlayerGold(zone.Index, record.Amount);
        else
            api.AdjustPlayerWood(zone.Index, record.Amount);

        api.CreateFloatingText(
            "+" + record.Amount + (isCoin ? " gold" : " wood"),
            collector.Position + new Vector3(0f, 3f, 0f),
            isCoin ? new Vector3(1f, 0.85f, 0.3f) : new Vector3(0.55f, 0.8f, 0.4f),
            1.5f);
    }

    private void HandleGift(IGameAPI api, UnitId builder)
    {
        ZoneState? zone = ZoneByIndex(builder.Player);
        if (zone == null || zone.Eliminated)
            return;

        string? sigilId = FirstSigilOf(builder);
        if (sigilId == null)
        {
            api.ShowPlayerFeedbackText(zone.Index, "The builder is carrying no sigil. Collect one from the ground first.",
                new Vector3(0.9f, 0.7f, 0.4f));
            return;
        }

        UnitId recipient = PickGiftRecipient(api, builder, zone);
        if (!recipient.IsValid)
        {
            api.ShowPlayerFeedbackText(zone.Index, "Walk the builder up to one of your soldiers first: the sigil is handed over at arm's length.",
                new Vector3(0.9f, 0.7f, 0.4f));
            return;
        }

        if (recipient.HasItem(sigilId))
        {
            api.ShowPlayerFeedbackText(zone.Index, "That soldier already carries a " + SigilName(sigilId) + ".",
                new Vector3(0.9f, 0.7f, 0.4f));
            return;
        }

        if (!recipient.AddItem(sigilId))
        {
            api.ShowPlayerFeedbackText(zone.Index, "That soldier has no room for the sigil.", new Vector3(0.9f, 0.7f, 0.4f));
            return;
        }

        builder.RemoveItem(sigilId);
        api.ShowPlayerFeedbackText(zone.Index, "Gave the " + SigilName(sigilId) + " to a soldier.",
            new Vector3(0.75f, 0.9f, 0.75f));
    }

    private UnitId PickGiftRecipient(IGameAPI api, UnitId builder, ZoneState zone)
    {
        UnitId best = UnitId.Invalid;
        float bestDistance = GiftRange;
        foreach (UnitId candidate in api.GetUnitsInRadius(builder.Position, GiftRange))
        {
            if (candidate.IsDead || candidate == builder)
                continue;

            if (candidate.Player != zone.Index || SoldierOf(candidate) == null)
                continue;

            float distance = Vector3.Distance(candidate.Position, builder.Position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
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
