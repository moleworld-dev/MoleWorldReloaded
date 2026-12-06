namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandGame
{
    // levelupHV.dat stores the additional construction value for each level.
    // The island's build value is cumulative and is never spent on an upgrade.
    internal int HousePopularityRequired => Map.Economy.House.Take(State.HouseLevel + 1).Sum(row => row.Popularity);

    internal int HousePopularityProgress => NextHouse is { } next
        ? Math.Clamp(State.Popularity - (HousePopularityRequired - next.Popularity), 0, next.Popularity)
        : House.Popularity;

    internal bool IsHouseRewardReady(long now) => State.HouseUpgradeReady == 0 && now >= State.HouseReady;

    internal bool CollectHouse(long now) => CollectHouse(now, out _, out _);

    internal bool CollectHouse(long now, out int coins, out int experience)
    {
        AdvanceTimers(now);
        coins = 0;
        experience = 0;
        if (!IsHouseRewardReady(now))
        {
            Status = State.HouseUpgradeReady != 0
                ? "布兰的家正在升级。"
                : "布兰的家下次收益还需 " + Remaining(State.HouseReady - now);
            return false;
        }
        var rates = ClubRates;
        // showOutGoldXP multiplies as float and truncates separately before paying each amount.
        coins = (int)(House.Gold * (rates?.Gold ?? 1f));
        experience = (int)(House.Xp * (rates?.Xp ?? 1f));
        ChangeBalance(coins: coins, experience: experience);
        State.HouseReady = now + House.Cooldown;
        Status = FormatMessage($"布兰的家收益 +{coins} 摩尔豆，经验 +{experience}。");
        if (!State.HasCollected)
        {
            State.HasCollected = true;
            ChangeBalance(experience: rules.FirstQuestXp);
            Status += FormatMessage($" 任务经验 +{rules.FirstQuestXp}。");
            CheckCactusQuest();
        }
        return true;
    }

    internal bool UpgradeHouse(long now)
    {
        bool alreadyBuilding = State.HouseUpgradeReady != 0;
        AdvanceTimers(now);
        var next = NextHouse;
        if (alreadyBuilding)
        {
            Status = State.HouseUpgradeReady != 0 ? "布兰的家正在升级。" : "布兰的家已经完成升级。";
            return false;
        }
        if (next == null)
        {
            Status = "布兰的家已经达到最高等级。";
            return false;
        }
        if (State.Coins < next.Coins || State.Popularity < HousePopularityRequired)
        {
            Status = FormatMessage($"升级需要 {next.Coins} 摩尔豆，人气累计达到 {HousePopularityRequired}。");
            return false;
        }
        ChangeBalance(coins: -next.Coins);
        State.HouseUpgradeReady = now + next.Seconds;
        Status = "布兰的家开始升级。";
        return true;
    }

    internal int HouseSpeedupCost(long now)
    {
        if (State.HouseUpgradeReady == 0 || State.HouseUpgradeReady <= now || NextHouse is not { Seconds: > 0 } next)
            return 0;
        long remaining = Math.Min(next.Seconds, State.HouseUpgradeReady - now);
        return (int)((remaining * next.SpeedupShells + next.Seconds - 1) / next.Seconds);
    }

    internal bool SpeedUpHouse(long now, long? expectedReady = null)
    {
        AdvanceTimers(now);
        if (expectedReady.HasValue && expectedReady.Value != State.HouseUpgradeReady) return false;
        int cost = HouseSpeedupCost(now);
        if (cost == 0) return false;
        if (State.Potatoes < cost)
        {
            Status = FormatMessage($"立即完成需要 {cost} 枚超级贝壳。");
            return false;
        }
        ChangeBalance(shells: -cost);
        // quickUpgrade backdates the beginning to one second before a full interval.
        FinishHouse(now, now - 1, NextHouse!.Seconds);
        Status = FormatMessage($"布兰的家已升至 {State.HouseLevel} 级。");
        return true;
    }

    private void AdvanceHouse(long now)
    {
        if (State.HouseUpgradeReady == 0)
        {
            // OutputHanlder.innerupdate: (0x14B7FE) restarts the cycle if the clock moved back.
            State.HouseReady = Math.Min(State.HouseReady, now + House.Cooldown);
            return;
        }
        if (NextHouse is not { } next) return;
        if (now < State.HouseUpgradeReady - next.Seconds)
            State.HouseUpgradeReady = now + next.Seconds;
        if (now >= State.HouseUpgradeReady)
            FinishHouse(now, State.HouseUpgradeReady, next.Seconds);
    }

    private void FinishHouse(long now, long finish, int duration)
    {
        long start = finish - duration;
        long lastCollection = State.HouseReady - House.Cooldown;
        // onUpgradeFinishHandler (0x31C33E–0x31C3AA) reanchors the gift timer
        // using both the construction start and the preceding collection.
        long nextCollection = now + House.Cooldown;
        if (lastCollection < start)
            nextCollection = Math.Min(nextCollection, finish + (start - lastCollection));
        State.HouseReady = nextCollection;
        State.HouseUpgradeReady = 0;
        State.HouseLevel++;
        CheckMedals(MedalCondition.House);
    }
}
