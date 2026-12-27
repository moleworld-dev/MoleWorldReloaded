namespace MoleWorld.Simulation;

public enum LahmCare { Water, CatchWorm, Fertilize }
public enum LahmPrize { Daily = 1, Climber, Tree }
public enum LahmWishResult { Unavailable, Shortage, ConfirmReplacement, Received }

public static class LahmSpring
{
    public const int DailyGoal = 120, ClimberGoal = 360, TreeGoal = 840, BlessingCost = 2;
    public const int Climber = 16339, Tree = 16343;

    // displayUI recognizes these daily item IDs (0x435a10). The server chose
    // today's ID, so offline replays rotate the known list by local calendar day.
    public static IReadOnlyList<int> DailyItems { get; } =
        Array.AsReadOnly<int>([14123, 16261, 16279, 16309, 16338, 16342]);
    public static int Interval(LahmCare action) => action switch
    {
        LahmCare.Water => 300, LahmCare.CatchWorm => 600, LahmCare.Fertilize => 900, _ => 0
    };

    public static int ClearCost(int seconds) => seconds switch
    {
        <= 0 or > 900 => 0, <= 300 => 2, <= 600 => 4, _ => 6
    };

    // generateWateringGrowth, generateCatchwormGrowth, generateFertilizerGrowth
    // all roll an inclusive percentile (0x438278, 0x4382a8, 0x4382e4).
    public static int Growth(LahmCare action, int roll, int blessing = 0)
    {
        if (roll is < 1 or > 100) return 0;
        int value = action switch
        {
            LahmCare.Water => roll switch { <= 40 => 1, <= 90 => 2, _ => 3 },
            LahmCare.CatchWorm => roll switch { <= 10 => 2, <= 20 => 3, <= 40 => 4, <= 90 => 5, _ => 6 },
            LahmCare.Fertilize => roll switch { <= 3 => 5, <= 10 => 6, <= 20 => 7, <= 35 => 8, <= 60 => 9, _ => 10 },
            _ => 0
        };
        if (value == 0 || blessing / 100 != (int)action + 1) return value;
        return (blessing % 100) switch { 1 => value + 1, 2 => value + 2, 3 => value + 5, 4 => value * 2, _ => value };
    }

    // getEventNumberOfLahmBless (0x438328). Hundreds select the operation.
    public static int Blessing(int roll) => roll switch
    {
        < 1 or > 100 => 0,
        <= 15 => 101, <= 30 => 201, <= 45 => 301,
        <= 55 => 102, <= 65 => 202, <= 75 => 302,
        <= 80 => 103, <= 85 => 203, <= 90 => 303,
        <= 94 => 104, <= 97 => 204, _ => 304
    };
}

public sealed partial class FarmGame
{
    private sealed class LahmProgress
    {
        public int Today, Total, CarriedItem;
        public byte Claims;
        public readonly int[] Blessings = new int[3];
        public readonly long[] ReadyAt = new long[3];
    }

    private LahmProgress? lahm;
    private LahmPrize lahmDraft;
    private int pendingBlessing;
    public bool LahmStarted => lahm != null;
    public int LahmGrowthToday => lahm?.Today ?? 0;
    public int LahmGrowthTotal => lahm?.Total ?? 0;
    public bool LahmFinale => LahmGrowthTotal >= LahmSpring.TreeGoal;
    public int LahmPreviousItem => lahm?.CarriedItem ?? 0;
    public int LahmDailyItem => !LahmStarted ? 0 : LahmPreviousItem != 0 ? LahmPreviousItem :
        LahmSpring.DailyItems[DailyDate.DayNumber % LahmSpring.DailyItems.Count];
    public int LahmPendingItem { get; private set; }
    public int LahmBlessing(LahmCare action) => lahm != null && (uint)action < 3 ? lahm.Blessings[(int)action] : 0;

    public void OpenLahmSpring(DateTimeOffset now)
    {
        Observe(now);
        if (lahm != null) return;
        lahm = new();
        Revision++;
    }

    private void RollLahmDay()
    {
        if (lahm == null) return;
        if (!LahmFinale && lahm.Today == LahmSpring.DailyGoal && !LahmPrizeClaimed(LahmPrize.Daily))
            lahm.CarriedItem = LahmDailyItem;
        lahm.Today = 0;
        lahm.Claims &= 6;
        pendingBlessing = 0;
    }

    public int LahmCooldown(LahmCare action, DateTimeOffset now)
    {
        if (lahm == null || (uint)action >= 3 || lahm.ReadyAt[(int)action] == 0) return 0;
        long remaining = lahm.ReadyAt[(int)action] - Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        return (int)Math.Clamp((remaining + 999) / 1000, 0, LahmSpring.Interval(action));
    }

    public bool CanCareForLahm => lahm is { Today: < LahmSpring.DailyGoal, Total: < LahmSpring.TreeGoal, CarriedItem: 0 }
        && lahmDraft == 0;

    public int CareForLahm(LahmCare action, DateTimeOffset now, Random? random = null)
    {
        Observe(now);
        if ((uint)action >= 3 || !CanCareForLahm || LahmCooldown(action, now) != 0) return 0;
        int slot = (int)action;
        int value = LahmSpring.Growth(action, (random ?? Random.Shared).Next(100) + 1, lahm!.Blessings[slot]);
        int gained = Math.Min(value, Math.Min(LahmSpring.DailyGoal - lahm.Today, LahmSpring.TreeGoal - lahm.Total));
        lahm.Today += gained;
        lahm.Total += gained;
        lahm.ReadyAt[slot] = lastTime + LahmSpring.Interval(action) * 1000L;
        lahm.Blessings[slot] = 0;
        Revision++;
        ActionCompleted?.Invoke(FarmAction.TendLahm, slot);
        return gained;
    }

    public bool ClearLahmCooldown(LahmCare action, DateTimeOffset now, int quote)
    {
        Observe(now);
        int cost = LahmSpring.ClearCost(LahmCooldown(action, now));
        if (!CanCareForLahm || cost == 0 || quote != cost || BonusCurrency < cost) return false;
        BonusCurrency -= cost;
        lahm!.ReadyAt[(int)action] = 0;
        Revision++;
        return true;
    }

    public LahmWishResult WishForLahmBlessing(DateTimeOffset now, out int received, Random? random = null)
    {
        Observe(now);
        received = 0;
        if (!CanCareForLahm || pendingBlessing != 0) return LahmWishResult.Unavailable;
        if (BonusCurrency < LahmSpring.BlessingCost) return LahmWishResult.Shortage;
        pendingBlessing = LahmSpring.Blessing((random ?? Random.Shared).Next(100) + 1);
        if (lahm!.Blessings[pendingBlessing / 100 - 1] != 0) return LahmWishResult.ConfirmReplacement;
        received = ResolveLahmBlessing(true, now);
        return LahmWishResult.Received;
    }

    public int ResolveLahmBlessing(bool replace, DateTimeOffset now)
    {
        Observe(now);
        int blessing = pendingBlessing;
        pendingBlessing = 0;
        if (!replace || blessing == 0 || !CanCareForLahm || BonusCurrency < LahmSpring.BlessingCost) return 0;
        lahm!.Blessings[blessing / 100 - 1] = blessing;
        BonusCurrency -= LahmSpring.BlessingCost;
        Revision++;
        return blessing;
    }

    public bool LahmPrizeClaimed(LahmPrize prize) => lahm != null && prize is >= LahmPrize.Daily and <= LahmPrize.Tree &&
        (lahm.Claims & (1 << ((int)prize - 1))) != 0;
    public bool CanClaimLahm(LahmPrize prize)
    {
        if (lahm == null || LahmPrizeClaimed(prize)) return false;
        // displayUI branches to the final reward before testing lastRewardFlagOrId.
        // setChildrenVisible: keeps only the tree button (0x435a10, 0x4377ec).
        if (LahmFinale) return prize == LahmPrize.Tree;
        if (LahmPreviousItem != 0) return prize == LahmPrize.Daily;
        return prize switch
        {
            LahmPrize.Daily => lahm.Today == LahmSpring.DailyGoal,
            LahmPrize.Climber => lahm.Total >= LahmSpring.ClimberGoal,
            _ => false
        };
    }


    public bool BeginLahmPlacement(LahmPrize prize, DateTimeOffset now)
    {
        Observe(now);
        if (!CanClaimLahm(prize) || HasActivityPlacement) return false;
        lahmDraft = prize;
        SelectedConstructionId = LahmPendingItem = prize switch
        {
            LahmPrize.Daily => LahmDailyItem,
            LahmPrize.Climber => LahmSpring.Climber,
            _ => LahmSpring.Tree
        };
        Revision++;
        return true;
    }

    public void CancelLahmPlacement()
    {
        if (lahmDraft == 0) return;
        lahmDraft = 0;
        LahmPendingItem = 0;
        SelectedConstructionId = LandId;
        Revision++;
    }

    private void FinishLahmPrize()
    {
        if (lahmDraft == LahmPrize.Daily && LahmPreviousItem != 0) lahm!.CarriedItem = 0;
        else lahm!.Claims |= (byte)(1 << ((int)lahmDraft - 1));
        CancelLahmPlacement();
    }

    private void WriteLahmSpring(BinaryWriter writer)
    {
        if (lahm == null) return;
        writer.Write((byte)lahm.Today);
        writer.Write((ushort)lahm.Total);
        writer.Write((ushort)lahm.CarriedItem);
        writer.Write(lahm.Claims);
        for (int i = 0; i < 3; i++)
        {
            writer.Write((ushort)lahm.Blessings[i]);
            writer.Write(lahm.ReadyAt[i]);
        }
    }

    private bool ReadLahmSpring(BinaryReader reader, long timestamp)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 36 + sizeof(uint)) return false;
        var saved = new LahmProgress
        {
            Today = reader.ReadByte(), Total = reader.ReadUInt16(), CarriedItem = reader.ReadUInt16(), Claims = reader.ReadByte()
        };
        if (saved.Today > LahmSpring.DailyGoal || saved.Total > LahmSpring.TreeGoal || saved.Total < saved.Today ||
            saved.Claims > 7 || (saved.Claims & 1) != 0 && saved.Today < LahmSpring.DailyGoal ||
            (saved.Claims & 2) != 0 && saved.Total < LahmSpring.ClimberGoal ||
            (saved.Claims & 4) != 0 && saved.Total < LahmSpring.TreeGoal ||
            saved.CarriedItem != 0 && (saved.Today != 0 || saved.Total < LahmSpring.DailyGoal ||
                !LahmSpring.DailyItems.Contains(saved.CarriedItem))) return false;
        for (int i = 0; i < 3; i++)
        {
            int blessing = reader.ReadUInt16();
            long ready = reader.ReadInt64();
            if (blessing != 0 && (blessing / 100 != i + 1 || blessing % 100 is < 1 or > 4) ||
                ready != 0 && (!ValidTime(ready - (i + 1) * 300000L) || ready > timestamp + (i + 1) * 300000L))
                return false;
            saved.Blessings[i] = blessing;
            saved.ReadyAt[i] = ready;
        }
        lahm = saved;
        return true;
    }
}
