namespace MoleWorld.Simulation;

public readonly record struct DivinePrize(int Id, int Count);

public sealed partial class FarmGame
{
    public const int DivineMaxRounds = 5;
    private const int DivineMiss = 700;
    private readonly record struct WeightedDivinePrize(int Id, int Count, int Weight);

    // Nonzero weights from the five 3.2.0 data columns. A row with no quantity is a decoration.
    private static readonly WeightedDivinePrize[][] divinePools =
    [
        [
            new(14806, 1, 5), new(14807, 1, 10), new(14808, 1, 10), new(14809, 1, 10),
            new(14810, 1, 10), new(709, 5, 5), new(709, 10, 5), new(701, 300, 20),
            new(702, 300, 20), new(705, 1, 5),
        ],
        [
            new(14502, 1, 5), new(14505, 1, 5), new(14803, 1, 5), new(14804, 1, 5),
            new(14805, 1, 5), new(709, 5, 6), new(709, 10, 5), new(710, 5, 4),
            new(DivineMiss, 0, 25), new(701, 500, 15), new(702, 500, 15), new(705, 1, 5),
        ],
        [
            new(18109, 1, 5), new(14153, 1, 5), new(18110, 1, 5), new(18111, 1, 5),
            new(14502, 1, 5), new(14272, 1, 1), new(709, 10, 4), new(710, 5, 3),
            new(710, 10, 2), new(711, 1, 2), new(DivineMiss, 0, 35), new(701, 500, 13),
            new(702, 500, 10), new(705, 1, 5),
        ],
        [
            new(17021, 1, 5), new(18103, 1, 5), new(14949, 1, 3), new(14950, 1, 2),
            new(14951, 1, 5), new(14952, 1, 7), new(14154, 1, 3), new(18107, 1, 3),
            new(18108, 1, 3), new(14272, 1, 1), new(711, 1, 2), new(711, 5, 1),
            new(DivineMiss, 0, 40), new(701, 1000, 5), new(702, 1000, 5), new(705, 1, 10),
        ],
        [
            new(14972, 1, 9), new(17021, 1, 2), new(18113, 1, 5), new(18114, 1, 5),
            new(18115, 1, 5), new(18116, 1, 5), new(18101, 1, 5), new(18102, 1, 5),
            new(14272, 1, 5), new(711, 5, 4), new(DivineMiss, 0, 30), new(702, 1000, 5),
            new(705, 1, 15),
        ],
    ];

    private static readonly HashSet<int> divineDecorations = divinePools.SelectMany(pool => pool)
        .Where(prize => prize.Id > 1000).Select(prize => prize.Id).ToHashSet();

    private long? lastDivineEntry;
    private readonly List<DivinePrize> divineRewards = [];
    private int divineConsolationIndex = -1;
    public IReadOnlyList<DivinePrize> DivineRewards => divineRewards.AsReadOnly();
    public IReadOnlyList<int> DivineRewardIds => divineRewards.Select(prize => prize.Id).ToArray();
    public int RewardTickets { get; private set; }
    public int DivineRound { get; private set; }
    public int DivineRewardId { get; private set; }
    // The crystal cycles uniformly through the round's preview rows before a tap.
    // Its display has a separate random source from the weighted prize draw.
    public DivinePrize PreviewDivinePrize(Random presentationRandom)
    {
        if (DivineRound == 0) return default;
        var pool = divinePools[DivineRound - 1];
        var entry = pool[presentationRandom.Next(pool.Length)];
        return new(entry.Id, entry.Count);
    }
    public int DivineRewardCount => DivineBlocked || divineRewards.Count == 0 ? 0 : divineRewards[^1].Count;
    public bool DivineBlocked => DivineRewardId == DivineMiss;
    public int DivineRetryCost => DivineBlocked ? DivineRound - 1 : 0;
    public DivinePrize? DivineConsolation => divineConsolationIndex >= 0 ? divineRewards[divineConsolationIndex] : null;
    public bool CanRetryDivine => DivineBlocked && divineConsolationIndex < 0 && BonusCurrency >= DivineRetryCost;

    public bool IsDailyDivineFree(DateTimeOffset now) => lastDivineEntry is not long previous ||
        ManorDay(Math.Max(lastTime, now.ToUnixTimeMilliseconds())) > ManorDay(previous);
    public bool CanBeginDivine(DateTimeOffset now) => DivineRound == 0 && PendingDivineItem == 0 &&
        (IsDailyDivineFree(now) || RewardTickets > 0 || BonusCurrency > 0);

    public bool BeginDivine(DateTimeOffset now, Random? random = null)
    {
        Observe(now);
        if (!CanBeginDivine(now)) return false;
        if (!IsDailyDivineFree(now))
        {
            if (RewardTickets > 0) RewardTickets--; else BonusCurrency--;
        }
        lastDivineEntry = lastTime;
        DivineRound = 1;
        DrawDivineReward(random ?? Random.Shared);
        return true;
    }

    public bool ContinueDivine(Random? random = null)
    {
        if (DivineRound is < 1 or >= DivineMaxRounds || DivineBlocked) return false;
        DivineRound++;
        DrawDivineReward(random ?? Random.Shared);
        return true;
    }

    public bool RetryDivine(Random? random = null)
    {
        if (!CanRetryDivine) return false;
        BonusCurrency -= DivineRetryCost;
        DrawDivineReward(random ?? Random.Shared);
        return true;
    }

    public bool ChooseDivineConsolation(Random? random = null)
    {
        if (!DivineBlocked || divineConsolationIndex >= 0) return false;
        divineConsolationIndex = (random ?? Random.Shared).Next(divineRewards.Count);
        Revision++;
        return true;
    }

    private void DrawDivineReward(Random random)
    {
        int roll = random.Next(100);
        foreach (var entry in divinePools[DivineRound - 1])
        {
            if (roll < entry.Weight)
            {
                DivineRewardId = entry.Id;
                if (!DivineBlocked) divineRewards.Add(new(entry.Id, entry.Count));
                Revision++;
                return;
            }
            roll -= entry.Weight;
        }
        throw new InvalidOperationException("The fortune reward weights must add up to 100.");
    }

    public bool ClaimDivine()
    {
        if (DivineRound == 0 || PendingDivineItem != 0 || HasActivityPlacement) return false;
        if (DivineBlocked)
        {
            if (DivineConsolation is not { } prize) return false;
            divinePayout.Add(prize);
        }
        else divinePayout.AddRange(divineRewards);
        DeliverDivineBalances();
        EarnSeaSouls();
        EarnSpringSpirit(friendGift: false);
        EarnAliceDie();
        EndDivine();
        RecordClearedStage(7, 1);
        return true;
    }

    private void DeliverDivineBalance(DivinePrize prize)
    {
        switch (prize.Id)
        {
            case 701: Coins = AddReward(Coins, prize.Count); break;
            case 702: Experience = AddReward(Experience, prize.Count); break;
            case 704: BonusCurrency = AddReward(BonusCurrency, prize.Count); break;
            case 705: RewardTickets = AddReward(RewardTickets, prize.Count); break;
            case 709 or 710 or 711:
                int slot = DivineCoupon(prize.Id) - ManorCoupons.FirstId;
                couponAmounts[slot] = AddReward(couponAmounts[slot], prize.Count);
                break;
            default: throw new InvalidOperationException("Unknown divination balance.");
        }
    }

    // The old festival vouchers were redeemed by a service. Their quantities become usable local jade.
    public static int DivineCoupon(int id) => id switch { 709 => 100014, 710 => 100013, 711 => 100011, _ => 0 };

    internal static bool IsDivineDecoration(int id) => divineDecorations.Contains(id);

    public bool AbandonDivine()
    {
        if (DivineRound == 0) return false;
        EndDivine();
        return true;
    }

    private void EndDivine()
    {
        divineRewards.Clear();
        divineConsolationIndex = -1;
        DivineRewardId = DivineRound = 0;
        Revision++;
    }

    private void WriteDivineState(BinaryWriter writer)
    {
        writer.Write(RewardTickets);
        writer.Write(DivineRound);
        writer.Write(DivineRewardId);
        writer.Write(lastDivineEntry ?? long.MinValue);
        writer.Write((sbyte)divineConsolationIndex);
        // v47: the high bit distinguishes the remaining map gifts from an unclaimed draw.
        var rewards = divinePayout.Count > 0 ? divinePayout : divineRewards;
        writer.Write((byte)(rewards.Count | (divinePayout.Count > 0 ? 0x80 : 0)));
        foreach (var prize in rewards)
        {
            writer.Write(prize.Id);
            writer.Write(prize.Count);
        }
    }

    private static int LegacyDivineCount(int id) => id switch { 701 or 702 => 1000, 704 => 10, 705 => 1, _ => 0 };

    private static bool IsDivinePrize(DivinePrize prize) => prize.Count > 0 &&
        (LegacyDivineCount(prize.Id) == prize.Count ||
         divinePools.Any(pool => pool.Any(entry => entry.Id == prize.Id && entry.Count == prize.Count)));

    private bool ReadDivineState(BinaryReader reader, long timestamp, byte version)
    {
        bool previousSave = version == LegacyDivineVersion;
        int headerBytes = previousSave ? 21 : 22;
        if (reader.BaseStream.Length - reader.BaseStream.Position < headerBytes + sizeof(uint)) return false;
        RewardTickets = reader.ReadInt32();
        DivineRound = reader.ReadInt32();
        DivineRewardId = reader.ReadInt32();
        long start = reader.ReadInt64();
        if (!previousSave) divineConsolationIndex = reader.ReadSByte();
        int tag = reader.ReadByte(), count = tag & 0x7f;
        bool paying = (tag & 0x80) != 0;
        if (paying && (version < 47 || count is 0 or > DivineMaxRounds || DivineRound != 0 ||
            start == long.MinValue || divineConsolationIndex != -1)) return false;
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (RewardTickets < 0 || DivineRound is < 0 or > DivineMaxRounds || !paying && count > DivineRound ||
            remaining < count * (previousSave ? 4L : 8L) ||
            (start != long.MinValue && (!ValidTime(start) || start > timestamp)) ||
            (DivineRound == 0 ? DivineRewardId != 0 : count == 0 || start == long.MinValue) ||
            divineConsolationIndex < -1 || divineConsolationIndex >= count ||
            (!DivineBlocked && divineConsolationIndex != -1) ||
            (DivineBlocked && (previousSave || count >= DivineRound))) return false;
        lastDivineEntry = start == long.MinValue ? null : start;
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int quantity = previousSave ? LegacyDivineCount(id) : reader.ReadInt32();
            var prize = new DivinePrize(id, quantity);
            if (!IsDivinePrize(prize) || id == 704 && (DivineRound != DivineMaxRounds || i != count - 1)) return false;
            if (paying) divinePayout.Add(prize);
            else divineRewards.Add(prize);
        }
        if (paying) return IsDivineDecoration(PendingDivineItem);
        return count == 0 || DivineBlocked || divineRewards[^1].Id == DivineRewardId;
    }
}
