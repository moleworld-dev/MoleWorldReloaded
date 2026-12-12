using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client.CutFruit;

public sealed class CutFruitAudio : IDisposable
{
    private readonly CutFruitGame game;
    private readonly MiniGameSoundBank bank;
    private static readonly int[] Sounds = [46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 64, 65];

    private CutFruitAudio(ResourceManager resources, CutFruitGame game)
    {
        this.game = game;
        bank = new MiniGameSoundBank(resources, "FruitSound45", Sounds.Select(i => (i, $"FruitSound{i}"))
            .Append((36,"FarmChooseSeed")).Append((37,"LevelUpCloseSound")).Append((38,"ManorWindowBack")));
        game.Sound += bank.Effect;
    }

    public static CutFruitAudio Load(ResourceManager resources, CutFruitGame game) => new(resources, game);
    public void Play() => bank.Play();
    public void Pause() => bank.Pause();
    public void Resume() => bank.Resume();
    public void Dispose() { game.Sound -= bank.Effect; bank.Dispose(); }
}
