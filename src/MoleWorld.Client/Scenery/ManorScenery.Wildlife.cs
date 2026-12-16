using System.Text.Json;
using WindEngine;
using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    private Vector2[][]? fishPaths;

    private static int WingOrTailFrame(double phase) => Math.Abs(2 - (int)(phase % 4));

    internal void DrawFish(DrawingContext g, Vector2 camera, double time)
    {
        if (fishPaths == null)
        {
            using var doc = JsonDocument.Parse(content.Data("Scenery_fish_paths"));
            fishPaths = doc.RootElement.EnumerateArray()
                .Select(path => path.EnumerateArray().Select(p => new Vector2(p[0].GetInt32(), p[1].GetInt32())).ToArray()).ToArray();
        }
        var atlas = content.Picture("Scenery_ambient_wildlife");
        for (int i = 0; i < 4; i++)
        {
            var path = fishPaths[i / 2];
            double progress = (time * (1.2 + i * .09) + (.24 + i % 2 * .48) * path.Length) % path.Length;
            int index = (int)progress;
            var from = path[index];
            var to = path[(index + 1) % path.Length];
            var at = Vector2.Lerp(from, to, (float)(progress - index)) - camera;
            var direction = Vector2.Normalize(to - from);
            Transform2D rotation = Transform2D.Identity;
            rotation.M00 = rotation.M11 = direction.Y;
            rotation.M01 = direction.X;
            rotation.M10 = -direction.X;
            g.DrawImageMatrix(atlas, ref rotation, new(1 + WingOrTailFrame(time * 6 + i) * 28,
                59 + i % 3 * 54, 26, 52), at.X, at.Y);
        }
    }

    internal void DrawBirds(DrawingContext g, Rect view, double time)
    {
        var atlas = content.Picture("Scenery_ambient_wildlife");
        double pass = time / 12;
        bool right = (int)pass % 2 == 1;
        for (int i = 0; i < 3; i++)
        {
            float travel = (float)(pass % 1) * (view.Width + 320) - 52 - 76 * i;
            float x = right ? view.X + travel : view.X + view.Width - travel;
            float y = view.Y + view.Height * .27f + MathF.Sin((float)time * 1.3f - i) * 40 + i * 29;
            Transform2D matrix = Transform2D.Identity;
            matrix.M00 = right ? -1 : 1;
            g.DrawImageMatrix(atlas, ref matrix, new(1 + WingOrTailFrame(time * 5 + i) * 65, 1, 63, 56), x, y);
        }
    }
}
