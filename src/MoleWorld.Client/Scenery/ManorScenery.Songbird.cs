using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    internal const int SongbirdId = 14804;
    private readonly Dictionary<Tile, (bool Flipped, double Started)> songbirds = [];

    internal Rect SongbirdBounds(CatalogItem bird, Rect screen, bool flipped, double time)
    {
        var motion = placed[SongbirdId];
        var origin = PlacedMotionOrigin(screen, PlacedFootX(bird, screen), motion, 1, flipped);
        Rect bounds = Sheet(motion.Sheet).FrameBounds(motion.Action, time, flipped);
        bounds.X += (int)MathF.Round(origin.X);
        bounds.Y += (int)MathF.Round(origin.Y);
        return bounds;
    }

    private void DrawSongbirdNotes(DrawingContext g, Tile site, Vector2 origin, bool flipped, double time)
    {
        if (!songbirds.TryGetValue(site, out var bird) || bird.Flipped != flipped)
            songbirds[site] = bird = (flipped, time);

        // Object.addSingAnimation and resetChildPosition chain two independent CCMoveBy actions.
        // The newly attached sprites start opaque. Later loops begin with the previous fade-out.
        double age = time - bird.Started;
        double phase = age % 3.9;
        if (phase >= 1.65 || (phase < .1 && age >= 3.9)) return;
        float fadeIn = (float)Math.Clamp((phase - .1) / .25, 0, 1);
        float opacity = phase < .1 ? 1 : phase < 1.35 ? fadeIn : (float)((1.65 - phase) / .3);
        float drift = (float)Math.Clamp(phase - .35, 0, 1);
        var start = origin + new Vector2(2 * fadeIn, -2 * fadeIn);
        var direction = new Vector2(flipped ? -1 : 1, -1);

        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255, 255, 255, (int)(255 * opacity)));
        DrawNote("Scenery_songbird_note1", start + new Vector2(flipped ? -12 : -2, -50) + direction * (10 * drift));
        DrawNote("Scenery_songbird_note2", start + new Vector2(flipped ? -12 : 8, -60) + direction * (16 * drift));
        g.PopState();

        void DrawNote(string name, Vector2 center)
        {
            var note = content.Picture(name);
            g.DrawImage(note, (int)MathF.Round(center.X - note.Width * .5f), (int)MathF.Round(center.Y - note.Height * .5f));
        }
    }
}
