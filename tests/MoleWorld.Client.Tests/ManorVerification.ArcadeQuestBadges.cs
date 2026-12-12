using WindEngine.Input;
using System.Collections;
using System.Reflection;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Bugs;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool ArcadeQuestBadgesSession { get; init; }

    private IEnumerable<bool> VerifyArcadeQuestBadges()
    {
        const string saveKey = "manor/home.bin";
        var bakery = new Tile(94, 9);
        var fruitRoom = new Tile(84, 12);
        using var art = new ManorContent(Resources);
        var map = ManorScene.Load(art.Data("Manor_home")).Map;
        var fixture = FarmGame.CreateEstate(map, CurrentTime, [new(bakery, 6002, 0, 4, 0), new(fruitRoom, 6001, 0, 4, 0)],
            startTutorial: true);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 99);
        int startingXp = IslandStoryLevelXp(22);
        SetFixtureBalance(fixture, experience: startingXp);
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        SetFixtureBalance(fixture, experience: startingXp);
        Storage!.UserData.Write(saveKey, fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));

        void Tick(double seconds = .016) => base.OnUpdate(TimeSpan.FromSeconds(seconds));
        Vector2 questConfirm = new(893, 703);
        using var frames = JsonDocument.Parse(art.Data("TimedArcadeFrames"));
        void CheckBadge(string capture, string key)
        {
            var data = frames.RootElement.GetProperty("frames").GetProperty(key);
            Rect sprite = new(data[0].GetInt32(), data[1].GetInt32(), data[2].GetInt32(), data[3].GetInt32());
            MatchScreenArt(Capture(capture), "TimedArcadeAtlas",
                (int)MathF.Round(622 - sprite.Width / 2f), 294 - sprite.Height, 9, sprite);
        }
        void SelectThirdStage()
        {
            Key(KeyCode.Right); Tick();
            Key(KeyCode.Right); Tick();
            Key(KeyCode.Return); Tick();
        }
        void CheckDisk(int quest)
        {
            Require(FarmGame.TryLoad(map, Storage.UserData.Read(saveKey)!, CurrentTime, out var saved) &&
                    saved.ActiveQuestId == quest && saved.QuestProgress == 1 && saved.CanClaimQuest,
                $"task {quest} stage-three writeback persisted before the separate quest reward");
        }

        EnterWithPrimaryTouch();
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 99 && Game.CanAcceptQuest, "open #99 through the manor task UI");
        Tap(questConfirm); yield return true;
        Tap(ToScreen(bakery));
        Require(InArcadeRoom, "tap the built bakery for its original game entry");
        Tap(new(854, 657)); SelectThirdStage();
        var bugs = WorkshopBoard<BugGame>();
        Require(bugs.StageNumber == 3 && Game.BugsPending && !bugs.Practice, "start paid stage-three mosquitoes");
        int beforeBugs = Game.Experience;
        var mosquitoes = (IList)typeof(BugGame).GetField("insects", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(bugs)!;
        var position = mosquitoes[0]!.GetType().GetField("Position")!;
        for (int step = 0; step < 80 && !bugs.IsResult; step++)
        {
            foreach (var target in mosquitoes.Cast<object>().Select(bug => (Vector2)position.GetValue(bug)!).ToArray())
                if (target.X is > 95 and < 1010 && target.Y is > 85 and < 750) Tap(target);
            Tick(1);
        }
        Require(bugs.IsResult && bugs.HitCount == 5 && bugs.ClearedStage == 3 && bugs.RewardCoins == 0 &&
                bugs.RewardXp == 125 + (int)Math.Ceiling(bugs.SecondsLeft) &&
                Game.QuestProgress == 0 && Game.Experience == beforeBugs,
            $"stage three mosquitoes can finish with five hits and stay unpaid before confirmation (hits {bugs.HitCount})");
        Tick(1); Tick(.2); yield return true;
        CheckBadge("01-bugs-stage-3-perfect", "perfect");
        Tap(new(953, 732)); Tick();
        Require(bugs.ConfirmedReward && Game.CanClaimQuest && Game.QuestProgress == 1 &&
                Game.Experience == beforeBugs + bugs.RewardXp && Game.ArcadeCooldownRemaining(bakery, CurrentTime) > 0,
            "bug result settles XP once and marks #99 manually claimable");
        CheckDisk(99);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog, "#99 opens its task receipt");
        Tap(questConfirm);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(Game.ActiveQuestId == 100 && Game.CanAcceptQuest && InMainQuestDialog &&
                Game.Experience == beforeBugs + bugs.RewardXp + 1068, "manual #99 claim pays XP and opens #100");
        Tap(questConfirm); yield return true;

        Tap(ToScreen(fruitRoom));
        Require(InArcadeRoom, "tap the built fruit room for its original game entry");
        Tap(new(854, 657)); SelectThirdStage();
        var fruit = ActiveFruitRound!;
        Require(fruit.StageNumber == 3 && Game.CutFruitPending && !fruit.Practice, "start paid stage-three fruit");
        int beforeFruit = Game.Experience, beforeCoins = Game.Coins;
        for (int step = 0; step < 2000 && fruit.HitCount < 40 && !fruit.IsResult; step++)
        {
            Tick(.04);
            foreach (var target in fruit.Targets.Where(t => t.Kind != 8 && t.At.X is > 50 and < 974 && t.At.Y is > 110 and < 650).ToArray())
            {
                if (fruit.HitCount >= 40) break;
                var point = target.At;
                VipTouch(point - new Vector2(45, 3), point + new Vector2(20, 1));
            }
        }
        for (int i = 0; i < 120 && fruit.SecondsLeft > 1; i++) Tick(1);
        for (int i = 0; i < 80 && !fruit.IsResult; i++) Tick(.016);
        Require(fruit.IsResult && fruit.HitCount == 40 && fruit.ClearedStage == 3 && fruit.RewardXp == 56 &&
                fruit.RewardCoins == 0 && Game.Experience == beforeFruit && Game.QuestProgress == 0,
            $"stage three fruit at inclusive upper Good boundary keeps XP and quest pending (hits {fruit.HitCount})");
        yield return true;
        var arrival = Capture("02a-fruit-badge-arrival");
        Tick(1); Tick(.2); yield return true;
        CheckBadge("02-fruit-stage-3-good-at-40", "good");
        var settled = ReadFrame();
        Require(arrival[236 * Width + 622] != settled[236 * Width + 622], "the fruit badge changes during its fade and scale animation");
        VipTouch(new(953, 732)); Tick();
        Require(fruit.ConfirmedReward && Game.CanClaimQuest && Game.QuestProgress == 1 &&
                Game.Experience == beforeFruit + 56 && Game.Coins == beforeCoins && Game.ArcadeCooldownRemaining(fruitRoom, CurrentTime) > 0,
            "fruit result settles XP once and marks #100 manually claimable");
        CheckDisk(100);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog, "#100 opens its own task receipt");
        Capture("03-claim-task-100");
        var milestone = ManorAchievements.All.Single(medal => medal.Type == 8 && medal.Threshold == 100);
        Require(!Game.AchievementUnlocked(milestone.Id), "task milestone is unopened before manual #100 claim");
        Tap(questConfirm);
        for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
        Require(Game.IsQuestCompleted(100) && Game.AchievementUnlocked(milestone.Id) &&
                Game.Experience == beforeFruit + 56 + 1175 + milestone.Experience && InCampaign &&
                BitConverter.ToInt32(Storage.UserData.Read(HandoffStoryKey)!, 4) == 46,
            $"manual #100 claim pays its own XP and triggers chapter 46 (level {Game.Level}, quest {Game.ActiveQuestId}, " +
            $"XP {Game.Experience - beforeFruit}, campaign {InCampaign}, bookmark {BitConverter.ToInt32(Storage.UserData.Read(HandoffStoryKey)!, 4)})");
        Capture("04-story-chapter-46");
        Console.WriteLine($"D3D11 #99/#100: mosquito stage three 5 hits / {bugs.RewardXp} XP and Perfect; fruit stage three 40 hits / 56 XP and Good; each room and manual quest settled, chapter 46 opened.");
    }
}
