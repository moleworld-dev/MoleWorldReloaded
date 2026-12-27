namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // VillageMenuLayer.onAddAllDivineGifts (0x62cd4) pops in reverse draw order.
    // Keep these separate from ordinary storage, including older saved copies of the same item.
    private readonly List<DivinePrize> divinePayout = [];
    public int PendingDivineItem => divinePayout.Count == 0 ? 0 : divinePayout[^1].Id;
    public bool PlacingDivinePrize { get; private set; }

    private void DeliverDivineBalances()
    {
        while (divinePayout.Count > 0 && !IsDivineDecoration(PendingDivineItem))
        {
            DeliverDivineBalance(divinePayout[^1]);
            divinePayout.RemoveAt(divinePayout.Count - 1);
        }
    }

    public bool BeginDivinePlacement()
    {
        if (PendingDivineItem == 0 || HasActivityPlacement) return false;
        PlacingDivinePrize = true;
        SelectedConstructionId = PendingDivineItem;
        Revision++;
        return true;
    }

    public void SuspendDivinePlacement()
    {
        if (!PlacingDivinePrize) return;
        PlacingDivinePrize = false;
        SelectedConstructionId = LandId;
        Revision++;
    }

    // EditMenuLayer.onCancelDivineGift discards only the displayed object.
    public bool AbandonDivinePlacement()
    {
        if (!PlacingDivinePrize) return false;
        FinishDivineItem();
        return true;
    }

    private void FinishDivineItem()
    {
        divinePayout.RemoveAt(divinePayout.Count - 1);
        SuspendDivinePlacement();
        DeliverDivineBalances();
    }
}
