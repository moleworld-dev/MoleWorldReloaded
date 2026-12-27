using System.Text.Json.Serialization;

namespace MoleWorld.Client.Regions;

// The service stored the earned level and the gifts still on the board. The running
// stopwatch belonged to the island scene and was destroyed on returning to the manor.
internal sealed record IslandOnlineReward(int Level, int[] Items);

internal sealed partial class IslandSave
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IslandOnlineReward? OnlineReward { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    // parseVipDailyReward supplied these rows remotely. The offline schedule uses
    // currency amounts from the first two voyage maps, without consuming ship cargo.
    private sealed record OnlineOffer(int Seconds, int Gold, int Xp, int Popularity = 0, int Shells = 0)
    {
        internal int Count(int id) => id switch
        {
            701 => Gold, 702 => Xp, 703 => Popularity, 704 => Shells, _ => 0
        };

        internal int[] Cards() => Shells > 0 ? [701, 702, 703, 704] : Popularity > 0 ? [701, 702, 703] : [701, 702];
    }

    private static readonly OnlineOffer[] LocalOnlineOffers =
    [
        new(300, 200, 100), new(600, 300, 150), new(900, 500, 200),
        new(1200, 500, 200, 100), new(1500, 650, 300, 150), new(1800, 800, 300, 300),
        new(2100, 800, 300, 300, 1), new(2400, 900, 500, 400, 2),
        new(2700, 1000, 500, 500, 3), new(3000, 1200, 750, 500, 5)
    ];

    private double onlineElapsed, frameRounding;
    internal int OnlineLevel { get; private set; } = 1;
    private OnlineOffer CurrentOnlineOffer => LocalOnlineOffers[OnlineLevel - 1];
    internal bool CanUseOnlineRewards => visitorEstate == null && ClubLevel >= 4;
    internal bool OnlineRewardReady => State.OnlineReward != null;
    internal int OnlineSecondsLeft => OnlineRewardReady ? 0 : CurrentOnlineOffer.Seconds - (int)onlineElapsed;
    internal int[] OnlineCards() => State.OnlineReward is { } earned ? [.. earned.Items] : CurrentOnlineOffer.Cards();

    internal int OnlineCount(int id) =>
        State.OnlineReward is { } earned && !earned.Items.Contains(id) ? 0 : CurrentOnlineOffer.Count(id);

    private void RestoreOnlineReward()
    {
        if (State.OnlineReward is not { } earned) return;
        State.OnlineReward = null;
        if (earned.Level < 1 || earned.Level > LocalOnlineOffers.Length || earned.Items is not { Length: > 0 }) return;
        int[] valid = LocalOnlineOffers[earned.Level - 1].Cards().Where(earned.Items.Contains).ToArray();
        if (valid.Length == 0) return;
        OnlineLevel = earned.Level;
        State.OnlineReward = new(OnlineLevel, valid);
    }

    internal void AdvanceOnlineTime(double seconds)
    {
        if (!CanUseOnlineRewards || OnlineRewardReady || seconds <= 0 || !double.IsFinite(seconds)) return;
        // Retain the error of the last addition. At 120 Hz, summing 36,000
        // uncorrected frame intervals leaves the five-minute card one frame late.
        double increment = seconds - frameRounding;
        double total = onlineElapsed + increment;
        frameRounding = (total - onlineElapsed) - increment;
        onlineElapsed = total;
        if (onlineElapsed < CurrentOnlineOffer.Seconds) return;
        onlineElapsed = frameRounding = 0;
        State.OnlineReward = new(OnlineLevel, CurrentOnlineOffer.Cards());
    }

    internal bool ClaimOnlineReward(int id)
    {
        if (!CanUseOnlineRewards || State.OnlineReward is not { } earned ||
            earned.Level != OnlineLevel || !earned.Items.Contains(id)) return false;
        if (!CreditRewardCurrency(id, CurrentOnlineOffer.Count(id))) return false;
        int[] left = earned.Items.Where(item => item != id).ToArray();
        State.OnlineReward = left.Length == 0 ? null : new(OnlineLevel, left);
        if (left.Length == 0) OnlineLevel = OnlineLevel % LocalOnlineOffers.Length + 1;
        return true;
    }
}
