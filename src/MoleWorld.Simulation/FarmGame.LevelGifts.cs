namespace MoleWorld.Simulation;

public sealed record ManorLevelGift(int Level, int Experience, int Coins, int Shells, int CouponId, int Coupons);

public sealed partial class FarmGame
{
    // Ordered rows of the retail 270_0.dat, consumed by ActionLevelLayer.showRewardData.
    public static IReadOnlyList<ManorLevelGift> LevelGifts { get; } = Array.AsReadOnly<ManorLevelGift>([
        new(5, 200, 200, 2, 100014, 10),
        new(10, 400, 400, 4, 100014, 20),
        new(15, 800, 800, 6, 100014, 30),
        new(20, 1600, 1000, 10, 100001, 8),
        new(25, 2000, 1000, 12, 100014, 50),
        new(30, 3000, 2000, 14, 100004, 10),
        new(35, 4000, 3000, 16, 100010, 12),
        new(40, 5000, 3000, 20, 100012, 18)
    ]);
    private byte levelGiftMask;
    public int FirstVisibleLevelGift => (levelGiftMask & 15) == 15 ? 4 : 0;
    private static bool ValidGiftLevel(int level) => level is >= 5 and <= 40 && level % 5 == 0;
    private static int GiftBit(int level) => 1 << (level / 5 - 1);
    public bool HasClaimedLevelGift(int level) => ValidGiftLevel(level) && (levelGiftMask & GiftBit(level)) != 0;
    public bool CanClaimLevelGift(int level) => ValidGiftLevel(level) && Level >= level && !HasClaimedLevelGift(level) &&
        (level <= 20 || FirstVisibleLevelGift == 4);

    public bool ClaimLevelGift(int level)
    {
        if (!CanClaimLevelGift(level)) return false;
        var gift = LevelGifts[level / 5 - 1];
        if (!AddCoupons(gift.CouponId, gift.Coupons)) return false;
        Experience = AddReward(Experience, gift.Experience);
        Coins = AddReward(Coins, gift.Coins);
        BonusCurrency = AddReward(BonusCurrency, gift.Shells);
        levelGiftMask |= (byte)GiftBit(level);
        return true;
    }

    private bool ReadLevelGifts(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 5) return false;
        levelGiftMask = reader.ReadByte();
        return true;
    }
}
