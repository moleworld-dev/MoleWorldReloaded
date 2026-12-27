namespace MoleWorld.Simulation;

public readonly record struct SeabedOffer(int ItemId, int Cost);
public readonly record struct SeabedShell(int Type, long ReadyAt, int RemainingSeconds);
public enum SeabedDigStatus { Success, CoolingDown, NeedCoins, NeedCoupons, PendingReward, Invalid }
public readonly record struct SeabedDigResult(SeabedDigStatus Status, int Pearls = 0, int ItemId = 0);

public sealed partial class FarmGame
{
    public static IReadOnlyList<SeabedOffer> SeabedOffers { get; } = Array.AsReadOnly<SeabedOffer>([
        new(31178, 10), new(31172, 10), new(31168, 50), new(31170, 50), new(31174, 80), new(31173, 100)
    ]);
    // Original generateRandomRewardId rolls an integer on [1,100] against these inclusive upper bounds.
    private static readonly (int Upper, int Id)[] RoyalShellPrizes =
        [(5,31167), (10,31169), (30,31171), (50,31175), (68,31177), (80,31178), (100,31180)];
    private readonly byte[] seabedTypes = [1, 2, 3, 1, 2];
    private readonly long[] seabedReadyAt = new long[5];
    private uint seabedRandom;
    private int seabedDigStreak, pendingRoyalPrize;
    private int seabedOfferRow = -1;
    private bool placingSeabed;

    public int SeabedPearls { get; private set; }
    public bool PlacingRoyalShellPrize => placingSeabed && pendingRoyalPrize != 0;
    public int PendingSeabedItem => pendingRoyalPrize != 0 ? pendingRoyalPrize :
        seabedOfferRow >= 0 ? SeabedOffers[seabedOfferRow].ItemId : 0;

    public void OpenSeabed(DateTimeOffset now)
    {
        Observe(now);
        if (seabedRandom != 0) return;
        seabedRandom = unchecked((uint)lastTime ^ (uint)(lastTime >> 32));
        if (seabedRandom == 0) seabedRandom = 1;
        Revision++;
    }

    public SeabedShell SeabedShellAt(int slot, DateTimeOffset now)
    {
        if ((uint)slot >= seabedTypes.Length) return default;
        long end = seabedReadyAt[slot];
        long current = Math.Max(lastTime / 1000, now.ToUnixTimeSeconds());
        return new(seabedTypes[slot], end, (int)Math.Clamp(end - current, 0, 300));
    }

    public SeabedDigResult DigSeabed(int slot, DateTimeOffset now)
    {
        if ((uint)slot >= seabedTypes.Length) return new(SeabedDigStatus.Invalid);
        OpenSeabed(now);
        if (PendingSeabedItem != 0) return new(SeabedDigStatus.PendingReward, 0, PendingSeabedItem);
        var shell = SeabedShellAt(slot, now);
        if (shell.RemainingSeconds > 0) return new(SeabedDigStatus.CoolingDown);
        if (shell.Type == 4)
        {
            pendingRoyalPrize = RoyalPrizeForRoll(1 + SeabedRoll(100));
            seabedTypes[slot] = NextOrdinaryShell(slot);
            seabedReadyAt[slot] = 0;
            Revision++;
            return new(SeabedDigStatus.Success, 0, pendingRoyalPrize);
        }

        int pearls = shell.Type * 2 - 1;
        if (SeabedPearls > int.MaxValue - pearls) return new(SeabedDigStatus.Invalid);
        if (shell.Type == 1)
        {
            if (Coins < 1000) return new(SeabedDigStatus.NeedCoins);
            Coins -= 1000;
        }
        else
        {
            int plain = shell.Type == 2 ? 5 : 10;
            int colored = shell.Type == 2 ? 100006 : 100005;
            if (CouponCount(100014) < plain || CouponCount(colored) < 1) return new(SeabedDigStatus.NeedCoupons);
            couponAmounts[100014 - ManorCoupons.FirstId] -= plain;
            couponAmounts[colored - ManorCoupons.FirstId]--;
        }
        SeabedPearls += pearls;
        seabedDigStreak = Math.Min(10, seabedDigStreak + 1);
        // The retail service chose the next type. Locally a king has a growing chance, guaranteed
        // on the tenth paid dig since the last appearance. Keep at most one on the board.
        if (!seabedTypes.Contains((byte)4) && (seabedDigStreak == 10 || SeabedRoll(100) < 3 * seabedDigStreak))
        {
            seabedTypes[slot] = 4;
            seabedDigStreak = 0;
        }
        else seabedTypes[slot] = NextOrdinaryShell(slot);
        seabedReadyAt[slot] = Math.Min(DateTimeOffset.MaxValue.ToUnixTimeSeconds(), lastTime / 1000 + 300);
        Revision++;
        return new(SeabedDigStatus.Success, pearls);
    }

    private byte NextOrdinaryShell(int slot) => slot == 0 ? (byte)1 : (byte)(1 + SeabedRoll(3));

    private int SeabedRoll(int count)
    {
        // Persist the generator alongside the board so restoring an unanswered reward cannot reroll it.
        uint value = seabedRandom;
        value ^= value << 13;
        value ^= value >> 17;
        value ^= value << 5;
        seabedRandom = value;
        return (int)(value % (uint)count);
    }

    internal static int RoyalPrizeForRoll(int roll) =>
        roll is >= 1 and <= 100 ? RoyalShellPrizes.First(p => roll <= p.Upper).Id : 0;

    public bool RefreshSeabed(DateTimeOffset now)
    {
        if (BonusCurrency < 3 || PendingSeabedItem != 0) return false;
        OpenSeabed(now);
        BonusCurrency -= 3;
        for (int i = 0; i < seabedTypes.Length; i++)
        {
            if (seabedTypes[i] != 4) seabedTypes[i] = NextOrdinaryShell(i);
            seabedReadyAt[i] = 0;
        }
        Revision++;
        return true;
    }

    public bool ExchangeSeabed(int row)
    {
        if ((uint)row >= SeabedOffers.Count || PendingSeabedItem != 0 || SeabedPearls < SeabedOffers[row].Cost) return false;
        seabedOfferRow = row;
        return true;
    }

    public bool BeginSeabedPlacement()
    {
        if (PendingSeabedItem == 0 || HasActivityPlacement) return false;
        placingSeabed = true;
        SelectedConstructionId = PendingSeabedItem;
        Revision++;
        return true;
    }

    public void CancelSeabedPlacement()
    {
        if (!placingSeabed && seabedOfferRow < 0) return;
        placingSeabed = false;
        seabedOfferRow = -1;
        SelectedConstructionId = LandId;
        Revision++;
    }

    // EditMenuLayer.onCancelActivityGift disposes the royal reward only after confirmation.
    public bool AbandonRoyalShellPrize()
    {
        if (!PlacingRoyalShellPrize) return false;
        pendingRoyalPrize = 0;
        CancelSeabedPlacement();
        return true;
    }

    private bool PlaceSeabedItem(Tile destination, bool flipped)
    {
        int id = PendingSeabedItem;
        if (id == 0 || id != SelectedConstructionId) return false;
        CatalogItem item = Item(id);
        if (flipped && !AllowsFlip(item) || !FitsEdit(null, destination, item, flipped)) return false;
        if (seabedOfferRow >= 0)
        {
            int price = SeabedOffers[seabedOfferRow].Cost;
            if (SeabedPearls < price) return false;
            SeabedPearls -= price;
        }
        land.Add(destination);
        InstallSite(destination, item, 0, flipped, null);
        RecordQuestAction("req_building", id);
        RecordDailyAction("build", id);
        pendingRoyalPrize = 0;
        CancelSeabedPlacement();
        Status = FormatMessage($"已摆放{item.Name}");
        return true;
    }

    private void WriteSeabed(BinaryWriter writer)
    {
        writer.Write(seabedRandom);
        if (seabedRandom == 0) return;
        writer.Write(SeabedPearls);
        writer.Write((byte)seabedDigStreak);
        writer.Write(pendingRoyalPrize);
        for (int i = 0; i < seabedTypes.Length; i++)
        {
            writer.Write(seabedTypes[i]);
            writer.Write(seabedReadyAt[i]);
        }
    }

    private bool ReadSeabed(BinaryReader reader)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (Remaining() < sizeof(uint)) return false;
        seabedRandom = reader.ReadUInt32();
        if (seabedRandom == 0) return true;
        if (Remaining() < 9 + 9 * seabedTypes.Length) return false;
        SeabedPearls = reader.ReadInt32();
        seabedDigStreak = reader.ReadByte();
        pendingRoyalPrize = reader.ReadInt32();
        if (SeabedPearls < 0 || seabedDigStreak > 10 ||
            pendingRoyalPrize != 0 && !RoyalShellPrizes.Any(p => p.Id == pendingRoyalPrize)) return false;
        for (int i = 0; i < seabedTypes.Length; i++)
        {
            seabedTypes[i] = reader.ReadByte();
            seabedReadyAt[i] = reader.ReadInt64();
            if (seabedTypes[i] is < 1 or > 4 || seabedReadyAt[i] < 0 ||
                seabedReadyAt[i] > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return false;
        }
        return seabedTypes.Count(t => t == 4) + (pendingRoyalPrize == 0 ? 0 : 1) <= 1;
    }
}
