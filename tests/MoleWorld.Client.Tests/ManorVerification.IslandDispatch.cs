using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? IslandDispatchSession { get; init; }

    private IEnumerable<bool> VerifyBranDispatch(string session)
    {
        bool reload = session != "island-dispatch";

        IslandSave Read() => ReadAccountIsland();
        if (!reload)
        {
            PrepareResidentCampaign();
            using var content = new ManorContent(Resources);
            var home = ManorScene.Load(content.Data("Manor_home"));
            var farm = FarmGame.CreateEstate(home.Map, CurrentTime, home.InitialObjects);
            Require(farm.BeginFishing() && farm.CompleteFishing(1, IslandStoryLevelXp(18)), "18-level mainland fixture");
            Storage!.UserData.Write("manor/home.bin", farm.Save());
            var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
            CheckLegacyIslandDispatch(map);
            var model = new GoldenIslandGame(map, null, farm.Experience, () => CurrentTime.ToUnixTimeSeconds());
            model.State.HasCollected = model.State.CactusQuestDone = true;
            model.State.NextQuest = 9;
            model.State.Staff = 2;
            model.State.Decor.Add(new(32021, new(74, 21)));
            model.State.IslandGoods[32002] = 1;
            InstallIslandFixture(model.State);
        }
        if (session == "island-dispatch-natural")
            testTime = DateTimeOffset.FromUnixTimeSeconds(Read().DispatchReady);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        Key((KeyCode)'T'); Tap(new(96,433)); Tap(new(447,464));
        var view = ActiveIslandView!;
        yield return true;
        var before = Read();
        if (session == "island-dispatch-natural")
        {
            Require(view.InBranQuest, "the original quest opens its receipt when the clock runs out");
            // A pointer event writes the island state through the player's ordinary save boundary.
            Tap(new(20,380));
            before = Read();
            Require(before.ReturnedDispatchQuest==9 && before.DispatchReady==0 && before.DispatchStaff==0 &&
                before.NextQuest==9 && before.Staff==2, "the crew is available before collecting rewards");
            yield return true;
            Capture("island-dispatch-natural-return");
            Tap(new(893,703));
            var paid=Read();
            Require(paid.NextQuest==10 && paid.Experience==before.Experience+480 && paid.Potatoes==before.Potatoes,
                "the six-hour return pays 480 XP and consumes no shells");
            Console.WriteLine("Natural six-hour offline return restored both workers before the reward; the receipt paid once.");
            yield break;
        }
        void OpenBran()
        {
            Require(view.IslandNpcPrompt(101) is { Width: 37, Height: 37 }, "Bran has the scaled exclamation sprite");
            var body = view.IslandResidentTouchPoint(101);
            view.Pan((int)MathF.Round(510 - body.X), (int)MathF.Round(400 - body.Y));
            Tap(view.IslandResidentTouchPoint(101));
            Require(view.InBranQuest, "NPC 101's body opens the quest while the exclamation is visible");
        }
        if (reload)
        {
            Require(before.DispatchQuest==9 && before.DispatchStaff==1 && before.Staff==2, "real pending dispatch was restored");
            OpenBran();
            yield return true;
            var running = Capture("island-dispatch-clock-reloaded");
            MatchScreenArt(running,"FieldQuick",824,536,8);
            Tap(new(890,560)); yield return true;
            Capture("island-dispatch-speed-confirm");
            Tap(new(612,464));
            Require(Read().Potatoes==before.Potatoes && Read().DispatchReady==before.DispatchReady,"cancel costs nothing");
            Tap(new(890,560)); Tap(new(447,464));
            Require(Read().ReturnedDispatchQuest==9 && Read().DispatchStaff==0 && Read().Potatoes==before.Potatoes-1,
                "spending one shell releases the worker and defers XP until the receipt");
            yield return true; Capture("island-dispatch-return");
            Tap(new(893,703));
            Require(Read().NextQuest==10 && Read().Experience==before.Experience+480 && Read().ReturnedDispatchQuest==0,
                "confirmation pays the original 480 XP once");
            OpenBran(); Tap(new(893,703));
            Require(Read().Experience==before.Experience+480,"reopening another task does not award work twice");
            Console.WriteLine("Island dispatch restored, price confirmed, worker returned, one 480 XP receipt.");
            yield break;
        }
        OpenBran(); yield return true;
        var offer = Capture("island-dispatch-bran");
        MatchScreenArt(offer,"QuestDispatch",811,592,8);
        MatchScreenArt(offer,"QuestLater",811,672,8);
        Tap(new(892,698));
        Require(!view.InBranQuest && Read().DispatchReady==0,"later reserves no workers");
        var oscar = view.IslandResidentTouchPoint(104);
        view.Pan((int)MathF.Round(510 - oscar.X), (int)MathF.Round(400 - oscar.Y));
        yield return true;
        var marker = view.IslandNpcPrompt(104) ?? throw new InvalidOperationException("Oscar has no recycling prompt.");
        Require(marker is { Width: 37, Height: 37 }, "the warehouse and saleable goods show Oscar's ordinary prompt");
        using (var art = new ManorContent(Resources))
        {
            var icon = art.Picture("HudQuest");
            MatchMapArt(art, Capture("island-oscar-prompt"), new("HudQuest", new(0, 0, icon.Width, icon.Height)),
                marker, null, "Oscar's ordinary exclamation");
        }
        Tap(view.IslandResidentTouchPoint(104));
        Require(view.InIslandWarehouse && Read().IslandGoods[32002] == 1, "touching Oscar opens the recycling panel without selling goods");
        yield return true;
        MatchScreenArt(Capture("island-oscar-recycle"), "BuildingSale", 480, 454, 8);
        Key(KeyCode.Escape);
        OpenBran(); Tap(new(892,618));
        var sent=Read();
        Require(!view.InBranQuest && sent.DispatchQuest==9 && sent.DispatchStaff==1 &&
            sent.DispatchReady-CurrentTime.ToUnixTimeSeconds()==21600 && sent.Potatoes==before.Potatoes, "original one-person, six-hour order");
        OpenBran(); yield return true; Capture("island-dispatch-running");
        Tap(new(893,703)); Key(KeyCode.Escape);
        Require(InManor && Read().NextQuest==9,"leave island with work still running");
        Console.WriteLine("NPC 101 original dispatch/later buttons and six-hour deadline survived departure.");
    }

    private void CheckLegacyIslandDispatch(IslandMap map)
    {
        long now = CurrentTime.ToUnixTimeSeconds();
        var fixture = new GoldenIslandGame(map, null, clock: () => now);
        fixture.State.HasCollected = fixture.State.CactusQuestDone = true;
        fixture.State.NextQuest = 9;
        fixture.State.Staff = 2;
        fixture.State.DispatchReady = now + 21600;
        // Pre-binding files also predate the optional crew/duration fields; the single six-hour job was implicit.
        string old = fixture.ExportSave();
        var restored = new GoldenIslandGame(map, old, clock: () => now);
        Require(restored.AvailableStaff == 1 && restored.State.DispatchQuest == 9, "old matching work migrates to the current quest");
        now += 21600;
        restored = new GoldenIslandGame(map, restored.ExportSave(), clock: () => now);
        Require(restored.AvailableStaff == 2 && restored.ClaimBranWork(9) && !restored.ClaimBranWork(9),
            "old work releases its crew and pays exactly once across restart");
        fixture.State.DispatchStaff = 2;
        fixture.State.DispatchSeconds = 14400;
        fixture.State.DispatchReady = now;
        restored = new GoldenIslandGame(map, fixture.ExportSave(), clock: () => now);
        Require(restored.AvailableStaff == 2 && restored.State.DispatchReady == 0 && !restored.ClaimBranWork(9),
            "an unrelated old free-choice job returns all workers without satisfying a different task");
        restored.State.DispatchReady = 0;
        restored.State.NextQuest = 75;
        var task = restored.CurrentQuest!;
        restored.State.Staff = task.Targets[0];
        restored.State.Potatoes = 100;
        Require(restored.StartBranWork(task.Id,now), "read the two-worker work order");
        long deadline = restored.State.DispatchReady;
        Require(restored.BranWorkShells(deadline-43200)==2*task.Targets[0] &&
            restored.BranWorkShells(deadline-43199)==task.Targets[0], "original 12-hour price boundary");
        int wallet = restored.State.Potatoes;
        Require(!restored.HurryBranWork(task.Id,deadline,deadline) && restored.State.Potatoes==wallet,
            "a stale confirmation after natural return cannot spend shells");
    }
}
