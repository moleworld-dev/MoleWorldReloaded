using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class ManorLevelWindow
{
    internal int Level { get; }
    private readonly double start;
    private readonly (int Id, ArtRegion Art)[] unlocked;
    private readonly Flower[] flowers;
    private int playedBursts;
    private static readonly double[] BurstTimes = [.3, 1.3, 2, 3.3];

    internal void UpdateSound(double time, Action<int> play)
    {
        while (playedBursts < BurstTimes.Length && time - start >= BurstTimes[playedBursts])
        {
            play(102);
            playedBursts++;
        }
    }

    private readonly record struct Flower(int Image, float X, float Y, float Dx, float Dy, float Spin, double Birth);

    internal ManorLevelWindow(int level, double time, ManorContent content, bool islandFirst)
    {
        Level = level;
        start = time;
        var manor = ManorCatalog.Default.Items
            .Where(item => item.Level == level && (item.Id == 6001 || item.Field("upgrade_show") != 0))
            .Select(item => (item.Id, Icon: content.Catalog.Icon(item.Id)))
            .Where(item => item.Icon.HasValue)
            .Select(item => (item.Id, item.Icon!.Value));
        var island = content.IslandMap.Economy.LevelUnlocks(level).Select(item =>
        {
            var art = content.Picture(item.Art);
            return (item.Id, new ArtRegion(item.Art, new(0, 0, art.Width, art.Height)));
        });
        unlocked = (islandFirst ? island.Concat(manor) : manor.Concat(island)).DistinctBy(item => item.Id).ToArray();
        var values = new List<Flower>(276);
        var random = Random.Shared;
        foreach (var (count, x, y, second) in new[] {
            (99, 1024f / 3, 192f, .3), (79, 768f, 256f, 1.3),
            (59, 409.6f, 384f, 2.0), (39, 686.08f, 128f, 3.3) })
            for (int i = 0; i < count; i++)
            {
                float angle = random.Next(360) * MathF.Tau / 360f, radius = random.Next(192, 384);
                values.Add(new(random.Next(1, 6), x, y, radius * MathF.Sin(angle), -radius * MathF.Cos(angle),
                    random.Next(2) == 0 ? 1 : -1, second + random.Next(5) / 10.0));
            }
        flowers = values.ToArray();
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, double time, Rect view)
    {
        g.SetColorizeImages(false);
        g.DrawImage(content.Picture("LevelUpBackground"), view.X, view.Y, view.Width, view.Height);
        double age = time - start;
        if (age is > .29 and < 5.71)
        {
            g.PushState();
            g.SetColorizeImages(true);
            foreach (var f in flowers)
            {
                double t = age - f.Birth;
                if (t < 0 || t >= 2) continue;
                float fraction = t < .5 ? (float)t : .5f + (float)(t - .5) / 3;
                var image = content.Picture(FlowerIds[f.Image - 1]);
                int alpha = t < .5 ? 255 : (int)(255 * (2 - t) / 1.5);
                g.SetColor(new Color(255, 255, 255, alpha));
                g.DrawImageRotatedF(image, f.X + f.Dx * fraction - image.Width / 2,
                    f.Y + f.Dy * fraction - image.Height / 2, f.Spin * Math.Tau * 5 * Math.Min(1, t * 2));
            }
            g.PopState();
        }
        QuestDialog.Image(g, content, "DialogBack", IpadUi.LevelupBox);
        CenterText(g, hud, content.Format($"恭喜！你的庄园升到了{Level}级！"), IpadUi.LevelupTitle, IpadUi.LevelupFontSize, new(102, 0, 0));
        int drawn = 0;
        foreach (var (id, icon) in unlocked)
        {
            int row = drawn / 5, columns = Math.Min(5, unlocked.Length - row * 5);
            int x = 500 + (drawn % 5) * 100 - (columns - 1) * 50;
            int y = unlocked.Length <= 5 ? 680 : 725 - ((unlocked.Length - 1) / 5 - row) * 75;
            if (id == 14137) { x += 20; y += 30; }
            if (id == 14072) y += 20;
            float scale = id == 6003 ? .4f : Math.Min(1f, 60f / Math.Max(icon.Source.Width, icon.Source.Height));
            int w = (int)Math.Round(icon.Source.Width * scale), h = (int)Math.Round(icon.Source.Height * scale);
            icon.Draw(g, content, new(x - w / 2, y - h / 2, w, h));
            drawn++;
        }
        if (drawn > 0)
            CenterText(g, hud, "太好了！你现在解锁了这些物品：", IpadUi.LevelupTips, IpadUi.LevelupUnlockFontSize,
                new(153, 51, 0));
        QuestDialog.Image(g, content, "QuestShell", IpadUi.LevelupShell);
        QuestDialog.Number(g, content, IpadUi.LevelupShellCount, FarmGame.LevelShellReward(Level), showPlus: true);
        QuestDialog.Image(g, content, "QuestConfirm", IpadUi.LevelupOkButton);
    }

    private static readonly string[] FlowerIds = ["LevelUpFlower1", "LevelUpFlower2", "LevelUpFlower3", "LevelUpFlower4", "LevelUpFlower5"];

    private static void CenterText(DrawingContext g, ManorHud hud, string text, IpadUi.Placement point, int size, Color color) =>
        hud.Text(g, text, point.X - hud.TextWidth(text, size) / 2, ManorApp.Height - point.Y - hud.LineHeight(size) / 2, size, color);
}
