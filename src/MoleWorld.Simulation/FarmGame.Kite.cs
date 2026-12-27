namespace MoleWorld.Simulation;

// FlyKiteMainLayer (activity 209). All rounds use server time at UTC+8,
// independently of the device's time zone and the manor's daily jobs.
public static class KiteFestival
{
    public const int WindDance = 100024, HornCapacity = 5, HornInterval = 600, CheerPrice = 3;
    public const int Finish = 85800;
    public const int LeftGate = 16266, RightGate = 16267;
    // Both item descriptions explicitly refer to the Lahm exchange. The service
    // recipe is missing. Use each gate's shop price as the offline crystal count.
    internal static readonly CouponOffer[] Offers = [
        new(LeftGate, 1, [new(WindDance, 40)]),
        new(RightGate, 1, [new(WindDance, 40)])
    ];

    internal static (int Day, int Second) Clock(long milliseconds)
    {
        long day = Math.DivRem(milliseconds + 28_800_000L, 86_400_000L, out long offset);
        if (offset < 0) { day--; offset += 86_400_000L; }
        return ((int)day, (int)(offset / 1000));
    }

    // specialEqualProcess (0x1DFD3C) adjusts heights before sorting the results.
    public static (int Yali, int Lele, int Momo) ResolveTies(int yali, int lele, int momo)
    {
        if (yali == lele && lele == momo) return (yali, lele + 1, momo + 2);
        if (yali == lele) { yali += 10; lele += 20; }
        if (yali == momo && yali != lele) { yali += 10; momo += 20; }
        if (lele == momo && lele != yali) { lele += 10; momo += 20; }
        return (yali, lele, momo);
    }

    public static int TeamPrize(int place) => place switch { 1 => 10, 2 => 5, 3 => 2, _ => 0 };

    // FlyKiteGetRewardLayer.displayUI (0x17B6E8) prints "150" but tests
    // against 0x97, and adds both personal bonuses to the team award.
    public static int ContributionPrize(int height, bool topTen) => (height >= 151 ? 8 : 0) + (topTen ? 10 : 0);
}

public readonly record struct KiteRound(int Day, int Second, int Team, int Contribution, int Horns, int NextHorn, bool Results)
{
    public int Remaining => Math.Max(0, KiteFestival.Finish - Second);
    public bool Open => Remaining > 0 && !Results;

    // No historical team service is available. Ten local entrants per team
    // progress throughout the day. No remote accounts or rankings are implied.
    public int MemberHeight(int team, int member)
    {
        if (team is < 1 or > 3 || (uint)member >= 10) return 0;
        uint slot = unchecked((uint)(Day * 107 + team * 31 + member * 19));
        int goal = 10 + (int)((slot * 37u + slot / 11u) % 180u);
        return goal * Math.Min(Second, KiteFestival.Finish) / KiteFestival.Finish;
    }

    public int TeamHeight(int team)
    {
        if (team is < 1 or > 3) return 0;
        int height = team == Team ? Contribution : 0;
        for (int i = 0; i < 10; ++i) height += MemberHeight(team, i);
        return height;
    }

    public int PersonalRank
    {
        get
        {
            if (Team == 0 || Contribution == 0) return 0;
            int rank = 1;
            for (int i = 0; i < 10; ++i)
                if (MemberHeight(Team, i) >= Contribution) rank++;
            return rank;
        }
    }

    public int[] Standings()
    {
        var (a, b, c) = KiteFestival.ResolveTies(TeamHeight(1), TeamHeight(2), TeamHeight(3));
        return [a, b, c];
    }

    public int TeamRank
    {
        get
        {
            if (Team == 0) return 0;
            int[] heights = Standings();
            int own = heights[Team - 1];
            return 1 + heights.Count(h => h > own);
        }
    }

    public int Reward => !Results || Contribution == 0 ? 0 :
        KiteFestival.TeamPrize(TeamRank) + KiteFestival.ContributionPrize(Contribution, PersonalRank is >= 1 and <= 10);
}

public sealed partial class FarmGame
{
    private sealed class KiteProgress
    {
        public int Day, Team, Contribution, Horns, RefillAt, Crystals;
    }

    // Leave headroom for the local teammates and the tie adjustment.
    private const int MaxKiteContribution = int.MaxValue - 2048;
    private KiteProgress? kite;
    public bool KiteStarted => kite != null;
    public KiteRound CurrentKiteRound => KiteAt(lastTime);

    public void OpenKiteFestival(DateTimeOffset now)
    {
        Observe(now);
        if (kite != null) return;
        kite = new() { Day = KiteFestival.Clock(lastTime).Day };
        Revision++;
    }

    private KiteRound KiteAt(long timestamp)
    {
        var (day, second) = KiteFestival.Clock(timestamp);
        if (kite == null || kite.Team == 0) return new(day, second, 0, 0, 0, 0, false);
        bool results = day > kite.Day;
        if (results) second = KiteFestival.Finish;
        // Derive the current stock from the first missing horn. Using a second
        // horn does not restart this clock. At capacity there is no saved credit.
        int horns = kite.Horns, remaining = 0;
        if (horns < KiteFestival.HornCapacity)
        {
            int elapsed = Math.Min(second, KiteFestival.Finish) - kite.RefillAt;
            if (elapsed >= 0)
                horns = Math.Min(KiteFestival.HornCapacity, horns + 1 + elapsed / KiteFestival.HornInterval);
            if (horns < KiteFestival.HornCapacity)
                remaining = elapsed < 0 ? -elapsed : KiteFestival.HornInterval - elapsed % KiteFestival.HornInterval;
        }
        return new(kite.Day, second, kite.Team, kite.Contribution, horns, remaining, results);
    }

    public int JoinKiteTeam(DateTimeOffset now, Random? random = null)
    {
        Observe(now);
        var round = CurrentKiteRound;
        if (kite == null || !round.Open || round.Team != 0) return 0;
        // The original request contains no team choice. Offline, the lucky
        // star assigns one of the same three teams locally.
        kite.Day = round.Day;
        kite.Team = (random ?? Random.Shared).Next(3) + 1;
        kite.Horns = KiteFestival.HornCapacity;
        Revision++;
        return kite.Team;
    }

    // Quotes are rechecked at confirmation. A free refill while the question
    // is open must never turn into an unnecessary purchase.
    public int CheerForKite(DateTimeOffset now, int quotedPrice, Random? random = null)
    {
        Observe(now);
        var round = CurrentKiteRound;
        if (kite == null || !round.Open || round.Team == 0 || kite.Contribution > MaxKiteContribution - 10) return 0;
        int price = round.Horns > 0 ? 0 : KiteFestival.CheerPrice;
        if (quotedPrice != price || BonusCurrency < price) return 0;
        int gained = (random ?? Random.Shared).Next(10) + 1;
        if (price == 0)
        {
            kite.Horns = round.Horns - 1;
            kite.RefillAt = round.Second + (round.NextHorn > 0 ? round.NextHorn : KiteFestival.HornInterval);
        }
        else BonusCurrency -= price;
        kite.Contribution += gained;
        Revision++;
        return gained;
    }

    public bool CollectKiteReward(DateTimeOffset now)
    {
        Observe(now);
        var result = CurrentKiteRound;
        if (kite == null || !result.Results) return false;
        int reward = result.Reward;
        if (kite.Crystals > int.MaxValue - reward) return false;
        kite = new() { Day = KiteFestival.Clock(lastTime).Day, Crystals = kite.Crystals + reward };
        Revision++;
        return true;
    }

    private void WriteKite(BinaryWriter writer)
    {
        if (kite == null) return;
        writer.Write(kite.Day);
        writer.Write((byte)kite.Team);
        writer.Write(kite.Contribution);
        writer.Write((byte)kite.Horns);
        writer.Write(kite.RefillAt);
        writer.Write(kite.Crystals);
    }

    private bool ReadKite(BinaryReader reader, long timestamp)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 18 + sizeof(uint)) return false;
        var saved = new KiteProgress
        {
            Day = reader.ReadInt32(), Team = reader.ReadByte(), Contribution = reader.ReadInt32(),
            Horns = reader.ReadByte(), RefillAt = reader.ReadInt32(), Crystals = reader.ReadInt32()
        };
        var (day, second) = KiteFestival.Clock(timestamp);
        if (saved.Day > day || saved.Day < KiteFestival.Clock(DateTimeOffset.MinValue.ToUnixTimeMilliseconds()).Day ||
            saved.Team > 3 || saved.Crystals < 0 || saved.Contribution < 0 || saved.Contribution > MaxKiteContribution ||
            saved.Horns > KiteFestival.HornCapacity) return false;
        if (saved.Team == 0 || saved.Contribution == 0)
        {
            if (saved.Contribution != 0 || saved.RefillAt != 0 || saved.Horns != (saved.Team == 0 ? 0 : KiteFestival.HornCapacity))
                return false;
        }
        else if (saved.Horns == KiteFestival.HornCapacity || saved.RefillAt < KiteFestival.HornInterval ||
            saved.RefillAt >= KiteFestival.Finish + KiteFestival.HornInterval ||
            saved.Day == day && saved.RefillAt > second + KiteFestival.HornInterval) return false;
        kite = saved;
        return true;
    }
}
