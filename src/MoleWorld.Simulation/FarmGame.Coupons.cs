using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed record ManorCoupon(int Id, string Name, string Description, int PlantId, int RelatedType, int Chance);
public readonly record struct CouponCost(int Id, int Count);
public sealed record CouponOffer(int RewardId, int Quantity, IReadOnlyList<CouponCost> Costs);

public static class ManorCoupons
{
    public const int FirstId = 100001, LastId = 100014;
    public static IReadOnlyList<ManorCoupon> All { get; } = Load();

    private static IReadOnlyList<ManorCoupon> Load()
    {
        using var stream = typeof(ManorCoupons).Assembly.GetManifestResourceStream("MoleWorld.Coupons.json")!;
        using var data = JsonDocument.Parse(stream);
        return Array.AsReadOnly(data.RootElement.EnumerateArray().Select(r => new ManorCoupon(
            r[0].GetInt32(), r[1].GetString()!, r[2].GetString()!, r[3].GetInt32(), r[4].GetInt32(), r[5].GetInt32())).ToArray());
    }

    // The original service supplied the recipes. These local combinations match the pets' original artwork.
    public static IReadOnlyList<CouponOffer> Offers { get; } = Array.AsReadOnly<CouponOffer>([
        new(14295, 1, [new(100014, 2), new(100005, 1)]),                 // Orange
        new(14296, 1, [new(100004, 1), new(100003, 1), new(100006, 1)]), // Yellow, green sprout
        new(14297, 1, [new(100011, 1), new(100007, 1)]),                 // Pirate's blue and gold bandanna
        new(14298, 1, [new(100001, 1), new(100008, 1), new(100013, 1)]), // Bear's pink hood and green sprout
        new(14299, 1, [new(100010, 1), new(100012, 1)]),                 // Scholar's blue body and violet cap
        new(14300, 1, [new(100014, 2), new(100001, 1), new(100009, 1)]), // Rabbit's white hood and pink ears
        new(14301, 1, [new(100014, 2), new(100002, 1), new(100010, 1)]), // Chef's white hat and blue body
        new(FarmGame.SeaSoulItemId, 5, [new(100014, 5)])                 // A minimum voyage donation from common flower harvests
    ]);

    public static bool IsBalanceReward(int id) => id is 701 or FarmGame.SeaSoulItemId;
    public static string RewardName(int id) => IsBalanceReward(id)
        ? FarmGame.CaribbeanPrizeName(id)
        : ManorCatalog.Default.FindItem(id)!.Name;
}

public sealed partial class FarmGame
{
    private readonly int[] couponAmounts = new int[ManorCoupons.LastId - ManorCoupons.FirstId + 1];
    public event Action<Tile, int>? CouponHarvested;
    public int CouponCount(int id) => ValidCoupon(id) ? couponAmounts[id - ManorCoupons.FirstId] : 0;
    private static bool ValidCoupon(int id) => id is >= ManorCoupons.FirstId and <= ManorCoupons.LastId;

    public bool AddCoupons(int id, int count)
    {
        if (!ValidCoupon(id) || count < 1 || (long)CouponCount(id) + count > int.MaxValue) return false;
        couponAmounts[id - ManorCoupons.FirstId] += count;
        Revision++;
        return true;
    }

    private void AwardHarvestCoupons(Tile site, CatalogItem plant)
    {
        int type = plant.Type switch { 3 => 1, 26 => 2, 30 => 3, _ => 0 };
        foreach (var coupon in ManorCoupons.All)
        {
            bool general = type != 0 && coupon.RelatedType == type;
            bool specific = coupon.PlantId == plant.Id && Random.Shared.Next(100) < coupon.Chance;
            if ((general || specific) && AddCoupons(coupon.Id, 1))
            {
                Status += $"，{coupon.Name} +1";
                CouponHarvested?.Invoke(site, coupon.Id);
            }
        }
    }

    public bool ExchangeCoupons(int row)
    {
        if ((uint)row >= ManorCoupons.Offers.Count) return false;
        var offer = ManorCoupons.Offers[row];
        if (offer.Costs.Any(c => CouponCount(c.Id) < c.Count)) return false;
        if (offer.RewardId == 701)
        {
            if ((long)Coins + offer.Quantity > int.MaxValue) return false;
            Coins += offer.Quantity;
        }
        else if (offer.RewardId == SeaSoulItemId)
        {
            if ((long)SeaSouls + offer.Quantity > int.MaxValue) return false;
            SeaSouls += offer.Quantity;
        }
        else
        {
            var item = ManorCatalog.Default.FindItem(offer.RewardId);
            if (item is null) return false;
            if (IsManorPet(item))
            {
                if (!HasRoomForPets(item, offer.Quantity)) return false;
                for (int i = 0; i < offer.Quantity; i++) ReceivePet(item);
            }
            else
            {
                if (!item.IsStructure || gifts.GetValueOrDefault(item.Id) > int.MaxValue - offer.Quantity) return false;
                int limit = item.Field("limit_count");
                if (limit > 0 && (long)OwnedCount(item.Id) + building.Keys.Count(t => GetStructureId(t) == item.Id) +
                    gifts.GetValueOrDefault(item.Id) + offer.Quantity > limit) return false;
                gifts[item.Id] = gifts.GetValueOrDefault(item.Id) + offer.Quantity;
                SelectedConstructionId = item.Id;
            }
        }
        foreach (var cost in offer.Costs) couponAmounts[cost.Id - ManorCoupons.FirstId] -= cost.Count;
        Revision++;
        return true;
    }

    private void WriteCoupons(BinaryWriter writer)
    {
        foreach (int quantity in couponAmounts) writer.Write(quantity);
    }

    private bool ReadCoupons(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < couponAmounts.Length * sizeof(int) + sizeof(uint)) return false;
        for (int i = 0; i < couponAmounts.Length; i++)
            if ((couponAmounts[i] = reader.ReadInt32()) < 0) return false;
        return true;
    }
}
