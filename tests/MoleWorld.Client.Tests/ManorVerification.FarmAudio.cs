using WindEngine.Input;
using WindEngine.Audio.Playback;
using System.Reflection;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool FarmAudioSession { get; init; }

    private bool PlayingFarmSound(int key)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var bank = typeof(ManorApp).GetField("farmSounds", flags)!.GetValue(this);
        return bank != null && ((Dictionary<int, SoundInstance>)typeof(MiniGameSoundBank)
            .GetField("effects", flags)!.GetValue(bank)!)[key].IsPlaying();
    }

    private bool PlayingFarmSound(string asset)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var bank = typeof(ManorApp).GetField("farmSounds", flags)!.GetValue(this);
        return bank != null && ((Dictionary<string, SoundInstance>)typeof(MiniGameSoundBank)
            .GetField("effectsByResource", flags)!.GetValue(bank)!).TryGetValue(asset, out var effect) && effect.IsPlaying();
    }

    private IEnumerable<bool> VerifyFarmAudio()
    {
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        base.OnActiveChanged(true);
        var bed = Game.Map.Plots.Single(t => Game.GetPlantId(t) == FarmGame.SpinachId);
        List<FarmAction> events = [];
        Game.ActionCompleted += (action, _) => events.Add(action);
        bool hasDevice = Audio != null;
        Vector2 camera = ManorCameraReference();
        Tap(ToScreen(PickFloor()));
        Require(events.Count == 0 && !PlayingFarmSound(95) && ManorCameraReference() == camera,
            "empty ground stays silent and does not move the camera");
        Tap(ToScreen(bed));
        Require(PlayingFarmSound(95) == hasDevice && Game.Spinach == 1, "single harvest plays UI_018 on collection");
        Tap(ToScreen(bed));
        Tap(new(802, 194));
        Require(PlayingFarmSound(60) == hasDevice && Game.GetPlot(bed, CurrentTime) == CropStage.Planted, "sowing plays UI_016");
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].GrowsAt);
        base.OnUpdate(TimeSpan.FromSeconds(.1));
        if (InMainQuestDialog) Key(KeyCode.Escape);
        Tap(ToScreen(bed));
        Require(ReadingCrop && PlayingFarmSound(32) == hasDevice && Game.GetPlot(bed, CurrentTime) == CropStage.Watered,
            $"growing crop tap plays UI_001 (info {ReadingCrop}, sound {PlayingFarmSound(32)}/{hasDevice}, stage {Game.GetPlot(bed, CurrentTime)})");
        Key(KeyCode.Escape);
        Require(events.SequenceEqual([FarmAction.Harvest, FarmAction.Sow]), "opening crop information does not charge a second seed or harvest");
        Key((KeyCode)'M');
        Require(!PlayingFarmSound(32) && !PlayingFarmSound(60), "muting stops live voices");
        testTime = testTime.AddSeconds(10);
        Tap(ToScreen(bed));
        Require(Game.Spinach == 2 && !PlayingFarmSound(95), "muted crop still pays without audio");
        Key((KeyCode)'M');
        Require(!PlayingFarmSound(95), "unmuting does not replay a harvest");
        base.OnActiveChanged(false);
        Tap(ToScreen(bed));
        Tap(new(802, 194));
        base.OnActiveChanged(true);
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Planted && !PlayingFarmSound(60), "reactivation avoids replaying suspended effects");
        Console.WriteLine($"D3D11 farm audio with device={hasDevice}: sow/water/harvest, quiet ground input, mute and reactivation passed.");
    }
}
