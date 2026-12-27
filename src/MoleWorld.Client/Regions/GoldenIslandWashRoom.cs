using System.Text.Json.Serialization;

namespace MoleWorld.Client.Regions;

internal sealed partial class IslandSave
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long WashRoomReady { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    internal const int BeachWashRoomId = 32035;
    internal const int WashRoomInterval = 12 * 60 * 60;

    internal PlacedDecor? BeachWashRoom => State.Decor.Find(item => item.Id == BeachWashRoomId && item.ConstructionReady == 0);

    internal int WashRoomRemaining(long now) => (int)Math.Clamp(State.WashRoomReady - now, 0, WashRoomInterval);

    internal bool ResetWashRoom(long now)
    {
        if (visitorEstate != null || BeachWashRoom == null || WashRoomRemaining(now) == 0 || State.Potatoes < 1)
            return false;
        ChangeBalance(shells: -1);
        State.WashRoomReady = 0;
        return true;
    }

    private void AdvanceWashRoom(long now)
    {
        if (State.WashRoomReady > now + WashRoomInterval) State.WashRoomReady = now + WashRoomInterval;
    }

    internal IslandShopYield? FinishWashRoomRound(IslandEditTarget target, bool practice, int xp, int coins, long now)
    {
        if (visitorEstate != null || BeachWashRoom is not {} room || new IslandEditTarget(room.Id, room.Site) != target ||
            xp < 0 || coins < 0) return null;
        if (practice || WashRoomRemaining(now) > 0 || xp == 0 && coins == 0) return default(IslandShopYield);
        State.WashRoomReady = now + WashRoomInterval;
        return new(CardYield(coins, false, now), CardYield(xp, true, now), 0);
    }
}
