using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandLevelUp(Action travel)
    {
        const int openingLevel = 28, goalLevel = 29, petHouse = 14162;
        Directory.CreateDirectory(images);
        using var art = new ManorContent(Resources);
        var map = art.IslandMap;
        int openingXp = IslandStoryLevelXp(goalLevel) - 1;
        long Now() => CurrentTime.ToUnixTimeSeconds();
        var seed = new GoldenIslandGame(map, null, openingXp, Now);
        seed.State.Coins = 30_000;
        seed.State.Potatoes = 200;
        seed.State.HasCollected = true;
        seed.State.CactusQuestDone = true;
        seed.State.NextQuest = map.Economy.Quests[^1].Id + 1;
        var journal = StoryJournal.Load(art.Data("StoryJournal"));
        seed.State.Story = new() { LastQuestChapter = journal.Chapters.Where(chapter => chapter.Series == "holiday").Max(chapter => chapter.Id),
            ReadLevelChapter = true };
        var site = new IslandTile(94, 19);
        seed.State.Decor.Add(new(petHouse, site));
        foreach (var medal in seed.Achievements) seed.State.MedalDates[medal.Id] = Now();
        InstallIslandFixture(seed.State, openingXp);
        if (InMainQuestDialog) Key(KeyCode.Escape);
        for (int i = 1; i < openingLevel; i++)
        {
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
            if (DisplayedManorLevel.HasValue) Key(KeyCode.Return);
        }
        Require(Game.Level == openingLevel && DisplayedManorLevel == null && InManor &&
            BitConverter.ToInt32(Storage!.UserData.Read("manor/home-level.bin")!) == openingLevel,
            $"The manor's earlier level-up windows were acknowledged before boarding ({Game.Level}, {DisplayedManorLevel}).");

        int beforeShells = Game.BonusCurrency;
        travel();
        yield return true;
        var island = ActiveIslandView!;
        Require(island.ShowingMap, "The Golden Island fixture opens the idle map.");
        var flag = island.DecorProductionFlagBounds(new(petHouse, site)) ??
            throw new InvalidDataException("The ready pet house should have a flag.");
        Tap(new(flag.X + flag.Width * .5f, flag.Y + flag.Height * .5f));
        yield return true;
        Require(DisplayedManorLevel == goalLevel && Game.BonusCurrency == beforeShells + FarmGame.LevelShellReward(goalLevel),
            $"A real Golden Island reward opens the new level and credits the shared level reward once (display {DisplayedManorLevel}, level {Game.Level}, shells {beforeShells} → {Game.BonusCurrency}).");
        Capture("island-level-up-unlocks");
        Key(KeyCode.Return);
        yield return true;
        Require(DisplayedManorLevel == null && ActiveIslandView == island && island.ShowingMap &&
            Game.BonusCurrency == beforeShells + FarmGame.LevelShellReward(goalLevel) &&
            BitConverter.ToInt32(Storage!.UserData.Read("manor/home-level.bin")!) == goalLevel,
            "Confirming returns to the live Golden Island map without repeating the shell reward.");
        Console.WriteLine("D3D11 Golden Island unlock presentation, shared reward, and return path passed.");
    }
}
