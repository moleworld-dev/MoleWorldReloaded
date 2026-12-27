using System.Text.Json;

namespace MoleWorld.Simulation;

public readonly record struct AliceOffer(int Id, int Count, int Cost);
public readonly record struct AlicePrize(int Id, int Count);
public readonly record struct AliceCell(int X, int Y);

public static class AliceBoard
{
    public const int Finish = 50;
    public const int StepsPerRest = 5;
    public const int QueenInterval = 20 * 60;
    public const int RestSeconds = 8 * 3600;
    public const int SpeedSeconds = 2 * 3600;
    public const int SpeedPetals = 2;
    public const int PetalId = 100001;
    public const int Heart = 715;
    public static IReadOnlyList<AliceCell> Route { get; }
    public static IReadOnlyList<AliceOffer> Rewards { get; }
    public static IReadOnlyList<AliceOffer> Recycle { get; }
    public static IReadOnlyList<IReadOnlyList<AlicePrize>> Treasure { get; }

    static AliceBoard()
    {
        using var stream = typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.Alice.json")!;
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var offers = (string key) => Array.AsReadOnly(root.GetProperty(key).EnumerateArray()
            .Select(row => new AliceOffer(row[0].GetInt32(), row[1].GetInt32(), row[2].GetInt32())).ToArray());
        Rewards = offers("rewards");
        Recycle = offers("recycle");
        Route = Array.AsReadOnly(root.GetProperty("route").EnumerateArray()
            .Select(row => new AliceCell(row[0].GetInt32(), row[1].GetInt32())).ToArray());
        Treasure = Array.AsReadOnly<IReadOnlyList<AlicePrize>>(root.GetProperty("treasures").EnumerateArray()
            .Select(group => Array.AsReadOnly(group.EnumerateArray()
                .Select(item => new AlicePrize(item[0].GetInt32(), item[1].GetInt32())).ToArray())).ToArray());
    }
}

public sealed partial class FarmGame
{
    private sealed class AliceRun
    {
        public readonly int[] Dice = new int[6];
        public readonly byte[] Chests = new byte[4];
        public byte Player, Queen, Steps, Opened;
        public long PatrolAt, RestUntil;
        public int Fragments;
        public bool Heart, Caught, Won;
        public int PendingChest = -1;

        // The live service sent four chest positions followed by the finish marker.
        // The local replay draws four distinct non-terminal cells once per lap.
        public void ResetMaze(Random random)
        {
            Span<byte> choices = stackalloc byte[AliceBoard.Finish - 1];
            for (int i = 0; i < choices.Length; i++) choices[i] = (byte)(i + 1);
            random.Shuffle(choices);
            choices[..Chests.Length].CopyTo(Chests);
            Array.Sort(Chests);
            Player = Queen = Opened = 0;
            PatrolAt = 0;
        }
    }

    private AliceRun? alice;
    private AliceOffer? aliceDraft;
    public bool AliceStarted => alice != null;
    public int AlicePosition => alice?.Player ?? 0;
    public int AliceQueen => alice?.Queen ?? 0;
    public int AliceMoves => alice?.Steps ?? 0;
    public bool AliceCaught => alice?.Caught == true;
    public bool AliceWon => alice?.Won == true;
    public bool AliceHasHeart => alice?.Heart == true;
    public int AliceFragments => alice?.Fragments ?? 0;
    public int AliceDice(int face) => alice != null && face is >= 1 and <= 6 ? alice.Dice[face - 1] : 0;
    public int AlicePendingItem => aliceDraft?.Id ?? 0;
    public IReadOnlyList<AlicePrize>? AliceTreasure => alice is { PendingChest: >= 0 } run
        ? AliceBoard.Treasure[run.PendingChest] : null;
    public int AliceChest(int index) => alice != null && (uint)index < 4 && (alice.Opened & (1 << index)) == 0
        ? alice.Chests[index] : 0;
    public long AlicePatrolDeadline => alice?.PatrolAt ?? 0;
    public long AliceRestDeadline => alice?.RestUntil ?? 0;
    private long AliceNow(DateTimeOffset now) => Math.Max(lastTime, now.ToUnixTimeMilliseconds());
    public int AliceRestLeft(DateTimeOffset now) => (int)Math.Max(0, (AliceRestDeadline - AliceNow(now) + 999) / 1000);
    public int AlicePatrolLeft(DateTimeOffset now) => (int)Math.Max(0, (AlicePatrolDeadline - AliceNow(now) + 999) / 1000);

    public void OpenAlice(DateTimeOffset now, Random? random = null)
    {
        if (alice == null)
        {
            alice = new();
            alice.ResetMaze(random ?? Random.Shared);
            Revision++;
        }
        Observe(now);
    }

    // The client drew a die from friend packages and Divination. The live reward weights
    // are unavailable. Replays add one uniformly sampled face at the two existing receipts.
    private void EarnAliceDie()
    {
        if (alice == null) return;
        int face = Random.Shared.Next(alice.Dice.Length);
        alice.Dice[face] = AddReward(alice.Dice[face], 1);
    }

    private void AdvanceAlice(long time)
    {
        if (alice == null) return;
        if (alice.RestUntil > 0 && time >= alice.RestUntil)
        {
            alice.Steps = 0;
            alice.RestUntil = 0;
            Revision++;
        }
        if (alice.PatrolAt == 0 || time < alice.PatrolAt) return;
        // A capture sends Alice home. The queen finishes the patrol without resetting
        // at the point of capture. Stop once the queen is back at an empty start.
        while (alice.PatrolAt > 0 && time >= alice.PatrolAt)
        {
            alice.Queen = (byte)((alice.Queen + 1) % AliceBoard.Finish);
            if (alice.Queen != 0 && alice.Queen == alice.Player)
            {
                alice.Player = 0;
                alice.Caught = true;
            }
            alice.PatrolAt = alice.Queen == 0 && alice.Player == 0
                ? 0 : alice.PatrolAt + AliceBoard.QueenInterval * 1000L;
        }
        Revision++;
    }

    public bool MoveAlice(int face, DateTimeOffset now, Random? random = null)
    {
        Observe(now);
        if (alice == null || alice.RestUntil != 0 || AliceDice(face) <= 0 || alice.Caught || alice.Won ||
            alice.PendingChest >= 0 || aliceDraft != null) return false;
        long time = AliceNow(now);
        var rng = random ?? Random.Shared;
        alice.Dice[face - 1]--;
        if (++alice.Steps == AliceBoard.StepsPerRest) alice.RestUntil = time + AliceBoard.RestSeconds * 1000L;
        if (alice.PatrolAt == 0) alice.PatrolAt = time + AliceBoard.QueenInterval * 1000L;
        alice.Player += (byte)face;
        if (alice.Player >= AliceBoard.Finish)
        {
            alice.Fragments = AddReward(alice.Fragments, 1);
            alice.Won = true;
            alice.ResetMaze(rng);
        }
        else
        {
            int box = Array.IndexOf(alice.Chests, alice.Player);
            if (box >= 0 && AliceChest(box) != 0)
            {
                alice.Opened |= (byte)(1 << box);
                alice.PendingChest = rng.Next(AliceBoard.Treasure.Count);
            }
            if (alice.Player == alice.Queen) { alice.Player = 0; alice.Caught = true; }
        }
        Revision++;
        return true;
    }

    public bool SpeedAliceRest(long deadline, DateTimeOffset now)
    {
        Observe(now);
        if (alice == null || deadline == 0 || alice.RestUntil != deadline ||
            CouponCount(AliceBoard.PetalId) < AliceBoard.SpeedPetals) return false;
        couponAmounts[AliceBoard.PetalId - ManorCoupons.FirstId] -= AliceBoard.SpeedPetals;
        alice.RestUntil -= AliceBoard.SpeedSeconds * 1000L;
        if (alice.RestUntil <= AliceNow(now)) { alice.Steps = 0; alice.RestUntil = 0; }
        Revision++;
        return true;
    }

    public bool ConfirmAliceNotice()
    {
        if (alice == null || !alice.Won && !alice.Caught) return false;
        if (alice.Caught) alice.Caught = false;
        else alice.Won = false;
        Revision++;
        return true;
    }

    public bool ClaimAliceTreasure()
    {
        if (alice == null || AliceTreasure is not { } rewards) return false;
        alice.PendingChest = -1;
        foreach (var reward in rewards) GrantAlicePrize(reward.Id, reward.Count);
        Revision++;
        return true;
    }

    private void GrantAlicePrize(int id, int count)
    {
        switch (id)
        {
            case 701: Coins = AddReward(Coins, count); break;
            case 702: Experience = AddReward(Experience, count); break;
            case 704: BonusCurrency = AddReward(BonusCurrency, count); break;
            case 705: RewardTickets = AddReward(RewardTickets, count); break;
            case >= 719 and <= 724:
                ref int dice = ref alice!.Dice[id - 719];
                dice = AddReward(dice, count);
                break;
            case >= ManorCoupons.FirstId and <= ManorCoupons.LastId:
                ref int quantity = ref couponAmounts[id - ManorCoupons.FirstId];
                quantity = AddReward(quantity, count);
                break;
            default: throw new InvalidDataException($"Unexpected Alice prize {id}.");
        }
    }

    public bool RecycleAliceDice(int face)
    {
        if (alice == null || face is < 1 or > 6) return false;
        var offer = AliceBoard.Recycle[face - 1];
        if (AliceDice(face) < offer.Cost) return false;
        alice.Dice[face - 1] -= offer.Cost;
        GrantAlicePrize(offer.Id, offer.Count);
        Revision++;
        return true;
    }
}
