using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool LeleHomeSession { get; init; }

    private IEnumerable<bool> VerifyHomeLeleGift()
    {
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var seed = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(seed, 9);
        // The preceding eight assignments have already awarded XP. Stay within level four for this gift.
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(seed, 500);
        Storage!.UserData.Write("manor/home.bin", seed.Save());
        Tap(new(512, 686));
        base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        Require(InMainQuestDialog && Game.AwaitingTutorialAcceptance,
            $"quest 9 is offered (id={Game.ActiveQuestId}, pending={Game.AwaitingTutorialAcceptance}, manor={InManor}, campaign={InCampaign})");
        Tap(new(893, 703));
        yield return true;
        Require(InManor && Game.CanClaimTutorialLeleGift && LeleScreenPosition.HasValue, "Lele arrived in the home manor");
        for (int pan = 0; pan < 15 && LeleScreenPosition is {} pos && (pos.X < 210 || pos.X > 820); pan++)
        {
            var scales = Render.ScreenScales;
            void Mouse(float x, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(
                new InputPoint(scales.TransX + x * scales.ScaleRatioX, scales.TransY + 440 * scales.ScaleRatioY),
                state, InputButtonState.Released, 0)));
            float end = 512 - Math.Clamp(pos.X - 512, -370, 370);
            Mouse(512, InputButtonState.Pressed);
            Mouse(end, InputButtonState.Pressed);
            Mouse(end, InputButtonState.Released);
            yield return true;
        }
        int shells = Game.BonusCurrency, xp = Game.Experience;
        Vector2 lele = LeleScreenPosition!.Value;
        Capture("01-home-lele");
        Tap(lele);
        yield return true;
        Require(InLeleGift && Game.BonusCurrency == shells && !Game.CanClaimQuest, "touching Lele opens his gift before payout");
        Capture("02-gift-window");
        Tap(new(512, 400));
        yield return true;
        Require(InLeleGift && !Game.CanClaimQuest, "only the original confirm button opens the gift");
        Tap(new(520, 464));
        base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest && Game.BonusCurrency == shells + 1 && Game.Experience == xp,
            "the gift pays one shell, then the quest completion dialogue opens");
        Capture("03-quest-9-reward");
        Tap(new(893, 703));
        yield return true;
        Require(Game.IsQuestCompleted(9) && Game.BonusCurrency == shells + 1 && Game.Experience == xp + 233,
            "collecting the quest pays its original 233 XP");
        var bytes = Storage.UserData.Read("manor/home.bin")!;
        Require(FarmGame.TryLoad(scene.Map, bytes, testTime, out var saved) &&
            saved.IsQuestCompleted(9) && !saved.CanClaimLeleGift(testTime.AddHours(23)) &&
            saved.Experience == Game.Experience && saved.BonusCurrency == Game.BonusCurrency, "saved quest, payout and cooldown");
        Console.WriteLine($"Lele at ({lele.X:F0},{lele.Y:F0}), shells {shells}->{Game.BonusCurrency}, " +
            $"XP {xp}->{Game.Experience}, quest {Game.ActiveQuestId}, saved {bytes.Length} bytes.");
    }
}
