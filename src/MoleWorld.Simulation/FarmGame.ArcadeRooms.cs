namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private readonly Dictionary<Tile, long> lastArcadeReward = [];

    public int ArcadeRoomGame(Tile site)
    {
        site = ResolveSite(site);
        if (GetLand(site) != LandStage.Ready) return 0;
        int game = Item(GetStructureId(site)).Field("game_id");
        return game is >= 1 and <= 5 ? game : 0;
    }

    public Tile? FindArcadeRoom(int game) => game is < 1 or > 5 ? null :
        land.Where(t => ArcadeRoomGame(t) == game).OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => (Tile?)t).FirstOrDefault();

    // CutFruit.caculateReward uses inclusive upper bounds for the result badge.
    public static int CutFruitResultBadge(int hits, int bronze, int silver) => hits <= bronze ? 1 : hits <= silver ? 2 : 3;

    // GameRoomState.initWithTarget:data: starts a new building ready for its first reward.
    public int ArcadeCooldownDuration(Tile site)
    {
        site = ResolveSite(site);
        int game = ArcadeRoomGame(site);
        if (game == 0) return 0;
        int frequency = Math.Max(1, Item(GetStructureId(site)).Field("game_cd"));
        return (game == 5 ? 21600 : 86400) / frequency;
    }

    public int ArcadeCooldownRemaining(Tile site, DateTimeOffset now)
    {
        site = ResolveSite(site);
        if (!lastArcadeReward.TryGetValue(site, out long paid)) return 0;
        long remaining = paid + ArcadeCooldownDuration(site) * 1000L - Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        return (int)((Math.Max(0, remaining) + 999) / 1000);
    }

    public bool ResetArcadeCooldown(Tile site, DateTimeOffset now)
    {
        Observe(now);
        site = ResolveSite(site);
        if (BonusCurrency < 1 || ArcadeCooldownRemaining(site, now) <= 0) return false;
        lastArcadeReward.Remove(site);
        BonusCurrency--;
        Revision++;
        return true;
    }

    public bool CompleteArcadeRound(int game, Tile? room, bool practice, int hits, int xp, int gold,
        int clearedStage, bool completedRound, DateTimeOffset now, IReadOnlyList<int>? rareFish = null, bool confirmedReward = true)
    {
        if (hits < 0 || xp < 0 || gold < 0 || clearedStage < 0 ||
            rareFish != null && (game != 5 || rareFish.Count != 4 || rareFish.Any(n => n < 0) ||
                rareFish.Sum(n => (long)n) > hits)) return false;
        Observe(now);
        Tile? site = room.HasValue ? ResolveSite(room.Value) : null;
        bool hasRoom = site.HasValue && ArcadeRoomGame(site.Value) == game;
        bool reward = completedRound && !practice && Level >= 3 && hasRoom && ArcadeCooldownRemaining(site!.Value, now) == 0;
        int creditedXp = reward ? BoostedExperience(xp) : 0, creditedGold = reward ? BoostedGold(gold) : 0;
        if (!completedRound) { hits = 0; clearedStage = 0; }
        // These room callbacks use the raw result in both modes. Standalone practice has no callback.
        if (game is >= 1 and <= 4 && (!hasRoom || xp == 0 && gold == 0)) clearedStage = 0;
        bool countMedal = reward && confirmedReward;
        bool settled = game switch
        {
            1 => CompleteCutFruit(hits, creditedXp, creditedGold, clearedStage, countMedal),
            2 => CompleteBugs(hits, creditedXp, creditedGold, clearedStage, countMedal),
            3 => CompleteMining(hits, creditedXp, creditedGold, clearedStage, countMedal),
            4 => CompletePlow(hits, creditedXp, creditedGold, clearedStage, countMedal),
            5 when gold == 0 && clearedStage == 0 => CompleteFishing(reward ? hits : 0, creditedXp),
            _ => false
        };
        // Building.onMiniGameFinished consumes the reward interval only on a payout.
        if (settled && reward && (creditedXp > 0 || creditedGold > 0)) lastArcadeReward[site!.Value] = lastTime;
        if (settled && reward && rareFish != null) RecordSpecialFish(rareFish);
        return settled;
    }

    private void WriteArcadeRooms(BinaryWriter writer)
    {
        writer.Write(lastArcadeReward.Count);
        foreach (var (site, timestamp) in lastArcadeReward.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X))
        {
            writer.Write(site.X);
            writer.Write(site.Y);
            writer.Write(timestamp);
        }
    }

    private bool ReadArcadeRooms(BinaryReader reader, long timestamp)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining < 4) return false;
        int count = reader.ReadInt32();
        if (count < 0 || count > land.Count || count * 16L > remaining - 4) return false;
        for (int i = 0; i < count; i++)
        {
            Tile site = new(reader.ReadInt32(), reader.ReadInt32());
            long paid = reader.ReadInt64();
            if (!Map.Contains(site) || ArcadeRoomGame(site) == 0 || !ValidTime(paid) || paid > timestamp ||
                !lastArcadeReward.TryAdd(site, paid)) return false;
        }
        return true;
    }
}
