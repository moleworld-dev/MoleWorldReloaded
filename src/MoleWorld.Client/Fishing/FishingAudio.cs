using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client.Fishing;

public sealed class FishingAudio : IDisposable
{
    private readonly FishingGame game;
    private readonly MiniGameSoundBank bank;

    private FishingAudio(ResourceManager resources, FishingGame game)
    {
        this.game = game;
        bank = new MiniGameSoundBank(resources, "FishingMusic",
            [((int)FishingSound.Catch, "FishingCatch"), ((int)FishingSound.Hit, "FishingHit"),
             ((int)FishingSound.Lose, "FishingLose"), ((int)FishingSound.Gold, "FishingGold"),
             ((int)FishingSound.Start, "FarmChooseSeed"), ((int)FishingSound.Menu, "LevelUpCloseSound"),
             ((int)FishingSound.Close, "ManorWindowBack"), ((int)FishingSound.Result, "FruitSound64"),
             ((int)FishingSound.CatchStars, "Sound101")]);
        game.Sound += OnSound;
        game.ResultOpened += bank.StopTheme;
    }

    public static FishingAudio Load(ResourceManager resources, FishingGame game) => new(resources, game);
    public void Play() => bank.Play();
    public void Pause() => bank.Pause();
    public void Resume() => bank.Resume();
    private void OnSound(FishingSound sound) => bank.Effect((int)sound);
    public void Dispose()
    {
        game.Sound -= OnSound;
        game.ResultOpened -= bank.StopTheme;
        bank.Dispose();
    }
}
