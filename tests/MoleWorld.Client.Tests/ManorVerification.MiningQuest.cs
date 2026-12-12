using WindEngine.Input;
using System.Collections;
using System.Reflection;
using MoleWorld.Client;
using MoleWorld.Client.Mining;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool MiningQuestSession { get; init; }

    private IEnumerable<bool> VerifyMiningQuest()
    {
        using var art = new ManorContent(Resources);
        var map = ManorScene.Load(art.Data("Manor_home")).Map;
        Tile mine = new(94, 9);
        var farm = FarmGame.CreateEstate(map, CurrentTime, [new(mine, FarmGame.MineId, 0, 4, 0)]);
        Require(farm.BeginFishing() && farm.CompleteFishing(0, 400_000), "the test estate unlocks both mining stages");
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(farm, 33);
        farm.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) farm.ReadAchievement(medal.Id);
        Storage!.UserData.Write("manor/home.bin", farm.Save());
        EnterWithPrimaryTouch();
        Require(InManor && Game.ActiveQuestId == 33 && Game.QuestProgress == 0 && !Game.AwaitingQuestAcceptance,
            "the estate starts with #33 accepted and prior chapters read");
        yield return true;

        Vector2 close = new(978, 44), confirm = new(950, 732);
        void Tick(double dt) => base.OnUpdate(TimeSpan.FromSeconds(dt));

        MiningGame StartRound(int stage, bool practice)
        {
            Vector2 minePosition = ToScreen(mine);
            Tap(minePosition);
            Require(InArcadeRoom, $"the mine opens its actual room for stage {stage}, practice={practice}: " +
                $"tile at {minePosition}, game={Game.ArcadeRoomGame(mine)}, manor={InManor}, quest={InMainQuestDialog}, " +
                $"campaign={InCampaign}, level notice={DisplayedManorLevel}, production ready={Game.IsProductionReady(mine, CurrentTime)}");
            Tap(practice ? new(790, 681) : new(854, 657));
            if (stage == 2) Key(KeyCode.Right);
            Key(KeyCode.Return);
            Tick(.016);
            var round = WorkshopBoard<MiningGame>();
            Require(round.HasPlayed && round.StageNumber == stage && round.Practice == practice && Game.MiningPending,
                "the mine begins the chosen stage and play type");
            return round;
        }

        void BreakStone(MiningGame round, int mineral)
        {
            // Pin one generated rock to a known mineral while exercising the original input and swing path.
            var stones = (IList)typeof(MiningGame).GetField("stones", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(round)!;
            object stone = stones[0]!;
            stone.GetType().GetField("Mineral")!.SetValue(stone, mineral);
            var position = (Vector2)stone.GetType().GetField("Position")!.GetValue(stone)!;
            for (int strike = 0; strike < 14; strike++) { Tap(position); Tick(.315); }
            Require(round.HitCount == 1 && round.MinedCounts[mineral] == 1, "only the chosen rock breaks");
        }

        void EndRound(MiningGame round)
        {
            for (int second = 0; second < 60 && !round.IsResult; second++) Tick(1);
            Require(round.IsResult && round.CompletedRound, "the timer ends the round on the result page");
        }

        int beans = Game.Coins, xp = Game.Experience;
        var abandoned = StartRound(1, false);
        BreakStone(abandoned, 0);
        Tap(new(37, 37)); Tap(new(592, 459)); Tick(.016);
        Require(abandoned.IsClosed && !abandoned.CompletedRound && !Game.MiningPending && Game.QuestProgress == 0 &&
            Game.Coins == beans && Game.Experience == xp && Game.ArcadeCooldownRemaining(mine, CurrentTime) == 0,
            "leaving a live round discards its mined coins and leaves #33 and the clock alone");

        var zero = StartRound(1, false);
        BreakStone(zero, 1);
        EndRound(zero);
        Require(zero.RewardXp == 0 && zero.RewardCoins == 0 && zero.ClearedStage == 0, "a grey stone yields no result for the task");
        Tap(confirm); Tick(.016);
        Require(zero.ConfirmedReward && !Game.MiningPending && Game.QuestProgress == 0 &&
            Game.Coins == beans && Game.Experience == xp && Game.ArcadeCooldownRemaining(mine, CurrentTime) == 0,
            "confirming a zero-reward result leaves #33 and the clock alone");

        var otherStage = StartRound(2, false);
        BreakStone(otherStage, 0);
        EndRound(otherStage);
        Require(otherStage.RewardXp == 0 && otherStage.RewardCoins == 2 && otherStage.ClearedStage == 2 &&
            Game.QuestProgress == 0 && Game.Coins == beans, "a two-coin result reports stage 2 after leaving the page");
        yield return true;
        Capture("mining-stage-2-two-coins");
        Tap(close); Tick(.016);
        Require(!otherStage.ConfirmedReward && !Game.MiningPending && Game.QuestProgress == 0 &&
            Game.Coins == beans + 2 && Game.Experience == xp && Game.ArcadeCooldownRemaining(mine, CurrentTime) == 86400,
            "the result cross pays exactly two coins and starts the clock without satisfying stage 1");

        testTime = testTime.AddMinutes(1);
        var practice = StartRound(1, true);
        BreakStone(practice, 0);
        EndRound(practice);
        Require(practice.RewardXp == 0 && practice.RewardCoins == 2 && practice.ClearedStage == 1 &&
            Game.QuestProgress == 0 && Game.Coins == beans + 2, "a two-coin practice score stays on the result page until dismissal");
        yield return true;
        Capture("mining-stage-1-practice-zero-stars");
        Tap(close); Tick(.016);
        Require(!practice.ConfirmedReward && !Game.MiningPending && Game.CanClaimQuest && Game.QuestProgress == 1 &&
            Game.Coins == beans + 2 && Game.Experience == xp && Game.ArcadeCooldownRemaining(mine, CurrentTime) == 86340,
            "closing the zero-star practice result finishes #33 without paying or restarting the cooldown");
        Tick(.016);
        Require(InMainQuestDialog, "the normal quest receipt opens after mining");
        yield return true;
        Capture("mining-quest-33-receipt");
        Key(KeyCode.Return); Tick(.016);
        Require(Game.ActiveQuestId == 34 && Game.Experience == xp + 240 &&
            !Game.CompleteMining(1, 0, 2, 1) && !Game.ClaimQuest() && Game.Coins == beans + 2,
            "the quest receipt grants its 240 XP once and the round cannot be settled again");
        Require(FarmGame.TryLoad(map, Storage.UserData.Read("manor/home.bin")!, CurrentTime, out var restored) &&
            restored.ActiveQuestId == 34 && restored.Experience == xp + 240 && restored.Coins == beans + 2 &&
            !restored.MiningPending && restored.ArcadeCooldownRemaining(mine, CurrentTime) == 86340,
            "the save retains the single quest payout and the earlier formal round's clock");
        Console.WriteLine("D3D11 mining #33: early exit, zero reward, paid stage 2 close, zero-star stage 1 practice, and single 240 XP receipt.");
    }
}
