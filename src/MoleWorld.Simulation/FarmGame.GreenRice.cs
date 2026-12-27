namespace MoleWorld.Simulation;

public readonly record struct GreenRiceReward(int Required, int ItemId);

public static class GreenRice
{
    public const int Mugwort = 100025, Dumpling = 100026;
    public const int TeamGoal = 12_800_000, TeamPrize = 10;
    public const int TeamFlag = 1 << 5;

    // PersonalTargetLayer.init / onGetRewardOfPersonal: (0x140ba0, 0x1423b8).
    public static IReadOnlyList<GreenRiceReward> Prizes { get; } = Array.AsReadOnly<GreenRiceReward>(
        [new(10, 16061), new(20, 16118), new(35, 16294), new(50, 16286), new(70, 16288)]);

    // The old service supplied the seasonal exchange rate. The offline replay
    // offers a one-for-one exchange only after the player opens this activity.
    internal static readonly CouponOffer Exchange = new(Dumpling, 1, [new(Mugwort, 1)]);
}

public sealed partial class FarmGame
{
    private sealed class GreenRiceProgress
    {
        public int Herbs, PendingHerbs, Dumplings, Given;
        public byte Claimed;
    }

    private GreenRiceProgress? greenRice;
    private int riceDraft = -1;
    public bool GreenRiceStarted => greenRice != null;
    public int PendingMugwort => greenRice?.PendingHerbs ?? 0;
    public int GreenRiceContribution => greenRice?.Given ?? 0;
    // The server's team count cannot be reconstructed. Only report contributions
    // actually made in this estate, with the unchanged original team target.
    public int GreenRiceTeamTotal => GreenRiceContribution;
    public int GreenRicePendingItem => riceDraft < 0 ? 0 : GreenRice.Prizes[riceDraft].ItemId;
    public bool GreenRiceClaimed(int index) => (uint)index <= GreenRice.Prizes.Count && greenRice != null &&
        (greenRice.Claimed & (1 << index)) != 0;

    public void OpenGreenRice()
    {
        if (greenRice != null) return;
        greenRice = new();
        Revision++;
    }

    // FriendsVillageLayer.getCouponReward / addCoupon are gated to 4.7.0.
    // The original server returned a yes/no flag. Only an opted-in replay
    // rolls a local flag, once per successful sweep or animal care action.
    private void TryEarnMugwort(Random? random)
    {
        if (greenRice == null || greenRice.PendingHerbs >= int.MaxValue - greenRice.Herbs ||
            (random ?? Random.Shared).Next(2) != 0) return;
        greenRice.PendingHerbs++;
    }

    // GameManager.loadMapObjects adds 100025 on returning from the visit.
    public int CollectVisitCoupons()
    {
        int amount = PendingMugwort;
        if (amount == 0) return 0;
        greenRice!.Herbs += amount;
        greenRice.PendingHerbs = 0;
        Revision++;
        return amount;
    }

    public bool ContributeGreenRice(int count)
    {
        if (greenRice == null || count <= 0 || count > greenRice.Dumplings ||
            count > int.MaxValue - greenRice.Given) return false;
        greenRice.Dumplings -= count;
        greenRice.Given += count;
        Revision++;
        return true;
    }

    public bool BeginGreenRicePlacement(int index)
    {
        if ((uint)index >= GreenRice.Prizes.Count || HasActivityPlacement ||
            GreenRiceClaimed(index) || GreenRiceContribution < GreenRice.Prizes[index].Required) return false;
        riceDraft = index;
        SelectedConstructionId = GreenRicePendingItem;
        Revision++;
        return true;
    }

    public void CancelGreenRicePlacement()
    {
        if (riceDraft < 0) return;
        riceDraft = -1;
        SelectedConstructionId = LandId;
        Revision++;
    }

    public bool ClaimGreenRiceTeamPrize()
    {
        if (greenRice == null || GreenRiceTeamTotal < GreenRice.TeamGoal ||
            GreenRiceClaimed(5) || BonusCurrency > int.MaxValue - GreenRice.TeamPrize) return false;
        greenRice.Claimed |= GreenRice.TeamFlag;
        BonusCurrency += GreenRice.TeamPrize;
        Revision++;
        return true;
    }

    private void WriteGreenRice(BinaryWriter writer)
    {
        if (greenRice == null) return;
        writer.Write(greenRice.Herbs);
        writer.Write(greenRice.PendingHerbs);
        writer.Write(greenRice.Dumplings);
        writer.Write(greenRice.Given);
        writer.Write(greenRice.Claimed);
    }

    private bool ReadGreenRice(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 4 * sizeof(int) + 1 + sizeof(uint)) return false;
        var saved = new GreenRiceProgress
        {
            Herbs = reader.ReadInt32(), PendingHerbs = reader.ReadInt32(), Dumplings = reader.ReadInt32(),
            Given = reader.ReadInt32(), Claimed = reader.ReadByte()
        };
        if (saved.Herbs < 0 || saved.PendingHerbs < 0 || saved.Herbs > int.MaxValue - saved.PendingHerbs ||
            saved.Dumplings < 0 || saved.Given < 0 || saved.Claimed > 63 ||
            (saved.Claimed & GreenRice.TeamFlag) != 0 && saved.Given < GreenRice.TeamGoal) return false;
        for (int i = 0; i < GreenRice.Prizes.Count; i++)
            if ((saved.Claimed & (1 << i)) != 0 && saved.Given < GreenRice.Prizes[i].Required) return false;
        greenRice = saved;
        return true;
    }
}
