namespace MoleWorld.Client.Regions;

internal sealed record IslandAchievement(int Id, string Name, string Description, int Type,
    int[] Targets, int[] Amounts, int Xp, int Gold, int Shells, int Popularity);

internal sealed partial class IslandSave
{
    public int AchievementVersion { get; set; }
    public Dictionary<int, long> MedalDates { get; set; } = [];
    public HashSet<int> NewMedals { get; set; } = [];
    public Dictionary<int, int> MedalSaleCounts { get; set; } = [];
}

internal sealed partial class GoldenIslandGame
{
    private int checkedClubLevel = -1;

    [Flags]
    private enum MedalCondition
    {
        Arrival = 1, House = 2, Expansion = 4, BuildDecor = 16, BuildShop = 32,
        OwnDecor = 64, OwnShops = 128, UpgradeShop = 256, Harvest = 2048, Club = 4096
    }

    internal IReadOnlyList<IslandAchievement> Achievements => Map.Economy.Achievements ?? [];
    internal bool AchievementUnlocked(int id) => State.MedalDates.ContainsKey(id);
    internal bool AchievementNew(int id) => State.NewMedals.Contains(id);
    internal long AchievementUnlockedAt(int id) => State.MedalDates.GetValueOrDefault(id);
    internal void ReadAchievement(int id) => State.NewMedals.Remove(id);

    private void InitializeAchievements()
    {
        State.MedalDates ??= [];
        State.NewMedals ??= [];
        State.MedalSaleCounts ??= [];
        if (State.AchievementVersion < 1)
        {
            // Previous saves retained sequential quest progress, but had no lifetime sale log.
            if (State.CactusQuestDone)
            {
                foreach (var quest in Map.Economy.Quests.Where(q => q.Kind == "harvest" &&
                             q.Targets.Length == 1 && q.Id <= State.NextQuest))
                {
                    int amount = quest.Id < State.NextQuest ? quest.Count :
                        quest.Id == 8 ? State.TaskMelons : quest.Id >= 10 ? State.TaskProgress : 0;
                    CountMedalSales(quest.Targets[0], Math.Clamp(amount, 0, quest.Count));
                }
            }
            State.AchievementVersion = 1;
        }
        CheckMedals(MedalCondition.Arrival | MedalCondition.House | MedalCondition.Expansion |
            MedalCondition.BuildDecor | MedalCondition.BuildShop | MedalCondition.OwnDecor |
            MedalCondition.OwnShops | MedalCondition.UpgradeShop | MedalCondition.Harvest | MedalCondition.Club);
    }

    private void CountMedalSales(int product, int amount)
    {
        if (amount == 0) return;
        foreach (var medal in Achievements)
        {
            if (medal.Type != (int)MedalCondition.Harvest || medal.Targets[0] != product || AchievementUnlocked(medal.Id)) continue;
            int goal = medal.Amounts[0];
            State.MedalSaleCounts[medal.Id] = Math.Min(goal, Math.Clamp(State.MedalSaleCounts.GetValueOrDefault(medal.Id), 0, goal) + amount);
        }
    }

    private void CheckMedals(MedalCondition conditions)
    {
        foreach (var medal in Achievements)
        {
            if ((medal.Type & (int)conditions) == 0 || AchievementUnlocked(medal.Id)) continue;
            int amount = medal.Amounts[0];
            bool earned = (MedalCondition)medal.Type switch
            {
                MedalCondition.Arrival => true,
                MedalCondition.House => State.HouseLevel >= amount,
                MedalCondition.Expansion => 1 + State.Expansion >= amount,
                MedalCondition.BuildShop => State.Shops.Count(s => !s.Starter && s.ConstructionReady == 0) >= amount ||
                    (amount == 1 && State.CactusQuestDone && State.NextQuest > 7),
                MedalCondition.OwnShops => State.Shops.Where(s => s.ConstructionReady == 0)
                    .GroupBy(s => s.Id).Count(group => group.Count() >= amount) >= medal.Targets[0],
                MedalCondition.UpgradeShop => State.Shops.Any(s => s.Id == medal.Targets[0] &&
                    s.ConstructionReady == 0 && s.Level >= amount),
                MedalCondition.BuildDecor or MedalCondition.OwnDecor =>
                    medal.Targets.Select((id, i) => Owned(id) >= medal.Amounts[i]).All(met => met),
                MedalCondition.Harvest => State.MedalSaleCounts.GetValueOrDefault(medal.Id) >= amount,
                MedalCondition.Club => ClubLevel >= amount,
                _ => false
            };
            if (!earned) continue;
            // The original records the unlock, marks it new and posts all four rewards together.
            State.MedalDates.Add(medal.Id, clock());
            State.NewMedals.Add(medal.Id);
            ChangeBalance(medal.Gold, medal.Shells, medal.Xp);
            State.Popularity = AddSaturated(State.Popularity, medal.Popularity);
        }
    }

    private static int AddSaturated(int balance, int reward) => (int)Math.Clamp((long)balance + reward, 0, int.MaxValue);
}
