using MoleWorld.Client.Bugs;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

public sealed class ArcadeAudio : IDisposable
{
    private readonly ArcadeBoard game;
    private readonly MiniGameSoundBank bank;
    private ArcadeAudio(ResourceManager resources, ArcadeBoard game)
    {
        this.game = game;
        bool plow = game is Plow.PlowGame;
        int[] effects = game is BugGame ? [67, 69, 71, 72, 74, 76, 97, 98, 101] : plow ? [89, 90, 91, 101] : [85, 86, 87, 101];
        bank = new MiniGameSoundBank(resources, plow ? "FishingMusic" : "FruitSound45", effects.Select(i => (i, $"Sound{i}"))
            .Append((36, "FarmChooseSeed")).Append((37, "LevelUpCloseSound")).Append((38, "ManorWindowBack"))
            .Append((64, "FruitSound64")).Append((65, "FruitSound65")));
        game.Sound += bank.Effect;
        if (game is BugGame bugs) bugs.AmbienceChanged += bank.SetAmbience;
    }
    public static ArcadeAudio Load(ResourceManager resources, ArcadeBoard game) => new(resources, game);
    public void Play() => bank.Play();
    public void Pause() => bank.Pause();
    public void Resume() => bank.Resume();
    public void Dispose()
    {
        game.Sound -= bank.Effect;
        if (game is BugGame bugs) bugs.AmbienceChanged -= bank.SetAmbience;
        bank.Dispose();
    }
}
