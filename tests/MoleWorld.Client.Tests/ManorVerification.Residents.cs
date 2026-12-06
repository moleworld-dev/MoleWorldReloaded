using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Buffers.Binary;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? ResidentSession { get; init; }

    private void PrepareResidentCampaign()
    {
        // This late-game fixture has already read the opening chapters.
        byte[] bookmark = new byte[12];
        "MWS2"u8.CopyTo(bookmark);
        BinaryPrimitives.WriteInt32LittleEndian(bookmark.AsSpan(4), 1000);
        BinaryPrimitives.WriteInt32LittleEndian(bookmark.AsSpan(8), -1);
        Storage.UserData.Write("manor/home-story.bin", bookmark);
    }

    private IEnumerable<bool> VerifyResidents(bool reload)
    {
        PrepareResidentCampaign();
        typeof(ManorApp).GetMethod("LoadCampaign", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)!.Invoke(this, null);
        void Touch(float x, float y)
        {
            var scales = Render.ScreenScales;
            var point = new InputPoint(scales.TransX + x * scales.ScaleRatioX, scales.TransY + y * scales.ScaleRatioY);
            Input.Dispatch(InputEvent.Touch(new(1, point, point, false, InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(1, point, point, true, InputTouchState.Released)));
        }

        if (!reload)
        {
            using var content = new ManorContent(Resources);
            var scene = ManorScene.Load(content.Data("Manor_home"));
            var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects, startTutorial: true);
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 174);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(fixture, 4_974_250);
            fixture.UpdateAchievements(0); // This established estate has already earned its early-game medals.
            typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(fixture, 5);
            Storage.UserData.Write("manor/home.bin", fixture.Save());
            var level = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(level, fixture.Level);
            Storage.UserData.Write("manor/home-level.bin", level);
        }
        Touch(512, 686);
        yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        if (reload)
        {
            Require(InManor && Game.IsWorking && Game.AvailableResidentCount == 0 && Game.RecruitedResidentCount == 1,
                "four dispatched workers survive restart");
            testTime = testTime.AddSeconds(7201);
            Game.Update(0, testTime);
            Require(Game.CanClaimQuest && Game.AvailableResidentCount == 4, "all four return after the source timer");
            if (!InMainQuestDialog) Key(KeyCode.Tab);
            yield return true;
            MatchScreenArt(Capture("residents-work-receipt"), "QuestConfirm", 832, 677, 8);
            int experience = Game.Experience;
            int reward = Game.ActiveQuest!.Experience;
            Touch(893, 703); yield return true;
            Require(Game.ActiveQuestId == 175 && Game.Experience == experience + reward,
                "the original receipt pays once and advances to the next quest");
            yield break;
        }
        Require(Game.Level == 34 && Game.ResidentCount == 3 && Game.BonusCurrency == 5 &&
            Game.ActiveQuest is { Action: "req_work", Quantity: 7200 } && Game.ActiveQuest.Objects[0] == 4,
            "retail staffing fixture");
        if (!InMainQuestDialog) Key(KeyCode.Tab);
        yield return true;
        Require(InMainQuestDialog, "open the original main quest");
        int beans = Game.Coins;
        Touch(892, 618); yield return true;
        var prompt = Capture("residents-shortage");
        MatchScreenArt(prompt, "TravelConfirm", 386, 438, 8);
        MatchScreenArt(prompt, "TravelCancel", 551, 438, 8);
        Touch(612, 464); yield return true;
        Require(InManor && !InMainQuestDialog && !Game.IsWorking && Game.ResidentCount == 3 &&
            Game.BonusCurrency == 5 && Game.Coins == beans,
            $"declining shortage leaves workforce and wallet intact (working={Game.IsWorking}, residents={Game.ResidentCount}, shells={Game.BonusCurrency})");
        Capture("residents-shortage-cancelled");
        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 174, "reopening from the manor shows the same work quest");
        MatchScreenArt(ReadFrame(), "QuestDispatch", 811, 592, 10);
        Touch(892, 618); Touch(447, 464); yield return true;
        Capture("residents-19001-shelf");
        Touch(266, 683); yield return true;
        MatchScreenArt(ReadFrame(), "TravelConfirm", 386, 438, 8);
        Touch(447, 464);
        Require(Game.RecruitedResidentCount == 1 && Game.ResidentCount == 4 && Game.BonusCurrency == 0 && Game.Coins == beans,
            "the quest shortage links to the actual 19001 merchandise");
        Key(KeyCode.Escape); yield return true;
        Require(InManor, "leave the recruitment shelf");
        Key(KeyCode.Tab); yield return true;
        MatchScreenArt(Capture("residents-work-offer"), "QuestDispatch", 811, 592, 10);
        Touch(892, 618); yield return true;
        Require(InManor && Game.IsWorking && Game.AvailableResidentCount == 0 && Game.BonusCurrency == 0,
            "four residents actually leave the estate");
        Console.WriteLine("D3D11 resident shortage passed: cancel to manor, reopen #174, buy 19001 for five shells, and dispatch four workers.");
    }
}
