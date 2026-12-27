using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? QuestRecallSession { get; init; }

    private IEnumerable<bool> VerifyQuestRecall(bool restart)
    {
        testTime = new DateTimeOffset(2026, 1, 1, 1, 0, 0, TimeSpan.Zero);
        string checkpoint = Path.Combine(runRoot, "quest22-before-recall.bin");
        bool dialogsOnly = QuestRecallSession == "quest-recall-dialogs";
        if (!restart && (!dialogsOnly || Storage.UserData.Read("manor/home.bin") == null))
        {
            using var content = new ManorContent(Resources);
            var scene = ManorScene.Load(content.Data("Manor_home"));
            var start = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects);
            // Start this isolated estate at the chapter under test, before a player has dispatched anyone.
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(start, 22);
            Require(start.BeginFishing() && start.CompleteFishing(1, 10000), "earned the level required for the original job");
            start.UpdateAchievements(0);
            if (dialogsOnly) Require(start.DispatchResidents(testTime), "seed a running shift for the dialog-only check");
            Storage.UserData.Write("manor/home.bin", start.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(start.Level));
        }
        else if (restart) testTime = testTime.AddHours(9);
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (restart)
        {
            using var r = new BinaryReader(File.OpenRead(checkpoint));
            int xp = r.ReadInt32(), shells = r.ReadInt32(), coins = r.ReadInt32(), residents = r.ReadInt32();
            Require(Game.ActiveQuestId == 23 && !Game.IsWorking && Game.AvailableResidentCount == residents &&
                Game.Experience == xp + 318 && Game.BonusCurrency == shells - 2 && Game.Coins == coins &&
                Game.IsQuestCompleted(22) && Game.QuoteWorkRecall(testTime) == null,
                "fresh process restores quest 23, its workforce, a single two-shell payment and one reward");
            Key(KeyCode.Tab); yield return true;
            Capture("quest-23-after-restart");
            Tap(new(893,703)); yield return true;
            Require(Game.ActiveQuestId == 23 && Game.Experience == xp + 318 && Game.BonusCurrency == shells - 2,
                "revisiting the next task cannot reapply the previous quest's payment or reward");
            Console.WriteLine($"Cold restart: #23, workers {residents}, XP={Game.Experience}, shells={Game.BonusCurrency}, beans={Game.Coins}.");
            yield break;
        }
        int originalXP = Game.Experience, originalShells = Game.BonusCurrency, originalCoins = Game.Coins;
        int originalWorkers = Game.AvailableResidentCount + (Game.IsWorking ? 1 : 0);
        int[] ActorIds() => IdleResidentActors.Select(actor => actor.Id).Order().ToArray();
        Require(InManor && Game.ActiveQuest is { Id: 22, Quantity: 79200, Experience: 318 } job &&
            job.Objects.SequenceEqual([1]) && originalShells >= 2, "one resident and the original 22-hour task");
        if (dialogsOnly)
        {
            var dispatch = Game.QuoteWorkRecall(testTime) ?? throw new InvalidDataException("The dialog-only fixture needs a resident at work.");
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(dispatch.StartedAt).AddHours(9);
        }
        else
        {
            using (var w = new BinaryWriter(File.Create(checkpoint)))
            {
                w.Write(originalXP); w.Write(originalShells); w.Write(originalCoins); w.Write(originalWorkers);
            }
            Key(KeyCode.Tab); yield return true;
            MatchScreenArt(Capture("quest-22-dispatch"), "QuestDispatch", 811, 592, 8);
            int[] initialActors = ActorIds();
            Tap(new(892, 618));
            Require(Game.IsWorking && Game.ActiveQuestId == 22 && Game.WorkRemaining(testTime) == 79200 &&
                Game.AvailableResidentCount == originalWorkers - 1, "dispatching from the real quest book starts 22 hours");
            Require(initialActors.Length == originalWorkers && ActorIds().SequenceEqual(initialActors.Skip(1)),
                "dispatch immediately removes the earliest idle actor and leaves the other residents in place");
            testTime = testTime.AddHours(9);
        }
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        if (InManor) Key(KeyCode.Tab);
        yield return true;
        var quote = Game.QuoteWorkRecall(testTime);
        Require(quote is { QuestId: 22, Shells: 2 } && Game.WorkRemaining(testTime) == 46800 && !Game.CanClaimQuest,
            "one worker with 13 hours left is quoted two shells");
        int[] price = dialogsOnly ? ReadFrame() : Capture("quest-22-price");
        MatchScreenArt(price, "FieldQuick", 824, 536, 8);
        MatchScreenArt(price, "IslandDispatchDigits", 855, 594, 8, new(48, 0, 24, 24));
        Tap(new(890,588)); yield return true;
        int[] confirmation = Capture("quest-22-confirmation");
        MatchScreenArt(confirmation, "TravelConfirm", 386,438,8);
        MatchScreenArt(confirmation, "TravelCancel", 551,438,8);
        int[] actorsWhileWorking = ActorIds();
        Key(KeyCode.Right); Key(KeyCode.Return); yield return true;
        Require(InManor && Game.IsWorking && Game.QuoteWorkRecall(testTime) == quote && Game.BonusCurrency == originalShells &&
            Game.Experience == originalXP && !Game.CanClaimQuest && Game.AvailableResidentCount == originalWorkers - 1,
            "declining returns to the estate with the worker still out and the wallet unchanged");
        Require(ActorIds().SequenceEqual(actorsWhileWorking), "cancelling recall keeps the same idle actors in the estate");
        Key(KeyCode.Tab); yield return true;
        MatchScreenArt(ReadFrame(), "FieldQuick", 824, 536, 8);
        Tap(new(890,588));
        var confirm = new InputPoint(Viewport.Transform.LogicalToPixels(447, 464));
        Input.Dispatch(InputEvent.Touch(new(31, confirm, confirm, false, InputTouchState.Pressed)));
        Require(Game.IsWorking && Game.BonusCurrency == originalShells, "a press alone cannot spend shells");
        Input.Dispatch(InputEvent.Touch(new(31, confirm, confirm, true, InputTouchState.Released)));
        var recalled = IdleResidentActors.Single(actor => !actorsWhileWorking.Contains(actor.Id));
        Require(recalled.Id > actorsWhileWorking.DefaultIfEmpty().Max() && recalled.BornAt is {} birth &&
            Game.Map.Contains(birth) && !Game.IsWalkBlocked(birth), "recall creates a new actor on a walkable birth tile");
        yield return true;
        Require(!Game.IsWorking && Game.ActiveQuestId == 22 && Game.CanClaimQuest && Game.WorkRemaining(testTime) == 0 &&
            Game.AvailableResidentCount == originalWorkers && Game.BonusCurrency == originalShells - 2 &&
            Game.Experience == originalXP && Game.Coins == originalCoins,
            "confirming recalls one resident for exactly two shells; 318 XP still await manual collection");
        Require(ActorIds().SequenceEqual(actorsWhileWorking.Append(recalled.Id)),
            "the recalled actor appears in the scene alongside the original idle residents");
        int[] returned = Capture("quest-22-returned");
        MatchScreenArt(returned, "QuestConfirm", 832, 677, 8);
        MatchScreenArt(returned, "QuestXp", 454, 647, 8);
        if (dialogsOnly)
        {
            Console.WriteLine($"#22 dialog refresh: cancellation returned to the estate at {originalShells} shells. Reopened and confirmed; {Game.AvailableResidentCount} available residents, {Game.BonusCurrency} shells and {Game.Experience} XP before claiming.");
            yield break;
        }
        Tap(new(893,703)); yield return true;
        Require(InManor && Game.ActiveQuestId == 23 && Game.IsQuestCompleted(22) && Game.Experience == originalXP + 318 &&
            Game.BonusCurrency == originalShells - 2 && Game.Coins == originalCoins, "manual collection grants 318 XP once");
        Capture("quest-22-after-claim");
        Console.WriteLine($"#22: 79,200 s departed, 46,800 s remain at quote; cancellation kept {originalShells} shells; recalled one resident for 2; manually claimed 318 XP, ending {Game.Experience} XP / {Game.BonusCurrency} shells / {Game.Coins} beans.");
    }
}
