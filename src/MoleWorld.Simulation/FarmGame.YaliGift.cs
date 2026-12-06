namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int YaliId = 14165;
    private long yaliCooldownAt;

    public int? PendingYaliGift { get; private set; }
    // The prompt can appear at the boundary. Touching Yali requires the cooldown to be strictly past.
    public bool IsYaliGiftPromptReady(DateTimeOffset now) => !PendingYaliGift.HasValue && YaliGiftTimeRemaining(now) <= 0;
    public bool CanReceiveYaliGift(DateTimeOffset now) => !PendingYaliGift.HasValue && YaliGiftTimeRemaining(now) < 0;

    private long YaliGiftTimeRemaining(DateTimeOffset now) =>
        yaliCooldownAt + Item(YaliId).Field("use_cool_down") * 1000L - Math.Max(lastTime, now.ToUnixTimeMilliseconds());

    public int? BeginYaliGift(DateTimeOffset now, Random? random = null)
    {
        Observe(now);
        if (!CanReceiveYaliGift(now)) return null;
        var gifts = ManorCatalog.Default.YaliFoodGifts;
        int id = gifts[(random ?? Random.Shared).Next(gifts.Count)].Id;
        if (placingSeabed) CancelSeabedPlacement();
        SelectedConstructionId = id;
        PendingYaliGift = id;
        return id;
    }

    public bool CanPlaceYaliGift(Tile destination, bool flipped = false) => PendingYaliGift is int id &&
        (!flipped || AllowsFlip(Item(id))) && FitsEdit(null, destination, Item(id), flipped);

    public bool PlaceYaliGift(Tile destination, DateTimeOffset now, bool flipped = false)
    {
        Observe(now);
        if (PendingYaliGift is not int id || !CanPlaceYaliGift(destination, flipped)) return false;
        land.Add(destination);
        InstallSite(destination, Item(id), 0, flipped, null);
        CloseYaliGift();
        return true;
    }

    public bool FinishYaliGift(DateTimeOffset now)
    {
        if (!PendingYaliGift.HasValue) return false;
        Observe(now);
        CloseYaliGift();
        return true;
    }

    private void CloseYaliGift()
    {
        // The original editor calls giveGiftOver on both placement and cancellation.
        yaliCooldownAt = lastTime;
        PendingYaliGift = null;
        SelectedConstructionId = LandId;
        Revision++;
    }
}
