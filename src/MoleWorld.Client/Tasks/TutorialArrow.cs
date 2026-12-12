using WindEngine.Graphics.Drawing;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

internal enum TutorialDirection { Down, Left, Right, Up }

internal static class TutorialArrow
{
    internal const float ObjectLift = 120;

    internal static Vector2 CellCenter(Rect bounds, TutorialDirection direction) => direction switch
    {
        TutorialDirection.Down => new(bounds.X + bounds.Width * .5f, bounds.Y),
        TutorialDirection.Left => new(bounds.X + bounds.Width, bounds.Y + bounds.Height * .5f),
        TutorialDirection.Right => new(bounds.X, bounds.Y + bounds.Height * .5f),
        TutorialDirection.Up => new(bounds.X + bounds.Width * .5f, bounds.Y + bounds.Height),
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    internal static void Draw(DrawingContext g, ManorContent content, Vector2 center, TutorialDirection direction,
        double elapsedSeconds, float scale = 1)
    {
        var (recoil, angle) = direction switch
        {
            TutorialDirection.Down => (-Vector2.UnitY, 0f),
            TutorialDirection.Left => (Vector2.UnitX, -MathF.PI * .5f),
            TutorialDirection.Right => (-Vector2.UnitX, MathF.PI * .5f),
            TutorialDirection.Up => (Vector2.UnitY, MathF.PI),
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        double phase = Math.Max(0, elapsedSeconds) % 2;
        center += recoil * (float)Math.Min(phase, 2 - phase) * 40 * scale;
        var sprite = content.Picture("CandyGuideArrow");
        var matrix = Transform2D.CreateScale(scale);
        matrix.RotateRad(angle);
        g.PushState();
        g.SetColorizeImages(false);
        g.DrawImageMatrix(sprite, ref matrix, new Rect(0, 0, sprite.Width, sprite.Height), center.X, center.Y);
        g.PopState();
    }
}
