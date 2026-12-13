using WindEngine;
using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private readonly record struct Firework(Vector2 Origin, int Id, double Start);
    private readonly List<Firework> fireworks = [];

    private void DrawFireworks(DrawingContext g)
    {
        for (int i = fireworks.Count - 1; i >= 0; i--)
        {
            var shot = fireworks[i];
            float age = (float)(animationTime - shot.Start);
            if (age >= 2) { fireworks.RemoveAt(i); continue; }
            Vector2 origin = shot.Origin - camera;
            Vector2 center = origin - new Vector2(0, 160);
            if (age < .5f)
            {
                Vector2 head = Vector2.Lerp(origin, center, age * 2);
                g.SetColor(new Color(255, 206, 62));
                g.FillRect((int)head.X - 1, (int)head.Y, 3, 19);
                g.SetColor(Color.White);
                g.FillRect((int)head.X - 3, (int)head.Y - 3, 7, 7);
                continue;
            }

            float t = (age - .5f) / 1.5f;
            int alpha = (int)(255 * (1 - t * t));
            for (int ray = 0; ray < 48; ray++)
            {
                float angle = ray * MathF.Tau / 48;
                Vector2 direction = new(MathF.Cos(angle), MathF.Sin(angle));
                float radius = (ray % 2 == 0 ? 148 : 91) * (1 - MathF.Pow(1 - t, 4));
                Vector2 head = center + direction * radius + new Vector2(0, t * t * 103);
                Vector2 tail = head - direction * (20 * (1 - t)) - new Vector2(0, t * 12);
                int color = shot.Id == 14952 ? ray % 4 : shot.Id - 14949;
                g.SetColor(color switch
                {
                    0 => new Color(69, 205, 255, alpha),
                    1 => new Color(255, 75, 157, alpha),
                    2 => new Color(131, 255, 83, alpha),
                    _ => new Color(255, 192, 55, alpha)
                });
                g.DrawLine((int)tail.X, (int)tail.Y, (int)head.X, (int)head.Y);
                g.FillRect((int)head.X - 3, (int)head.Y - 3, 7, 7);
                g.SetColor(new Color(255, 255, 234, alpha));
                g.FillRect((int)head.X - 1, (int)head.Y - 1, 3, 3);
            }
        }
    }
}
