using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private static bool IsTumbler(int id) => id is 22011 or >= 18113 and <= 18116;
    private readonly Dictionary<Tile, (int Id, double Started, float From, bool Flipped)> tumblerMotions = [];
    private FarmGame? tumblerEstate;

    private void RefreshTumblerMotions()
    {
        if (tumblerEstate != Game)
        {
            tumblerEstate = Game;
            tumblerMotions.Clear();
            return;
        }

        foreach (var (site, motion) in tumblerMotions)
            if (Game.GetStructureId(site) != motion.Id || Game.IsFlipped(site) != motion.Flipped)
                tumblerMotions.Remove(site);
    }

    private void RockTumbler(Tile site, int id)
    {
        RefreshTumblerMotions();
        bool flipped = Game.IsFlipped(site);
        float from = TumblerRotation(site);
        tumblerMotions[site] = (id, animationTime, from, flipped);
    }

    private void DrawTumblerShadow(DrawingContext g, Vector2 foot)
    {
        // Object.addSpecailAnimation adds an unflipped sibling one z-order behind the body.
        // Cocos anchors from the bottom, so its (.5, .25) anchor is (.5, .75) here.
        var shadow = content.Picture("Scenery_tumbler_shadow");
        int x = (int)MathF.Round(foot.X - shadow.Width * .5f);
        int y = (int)MathF.Round(foot.Y - shadow.Height * .75f);
        g.DrawImage(shadow, x, y);
    }

    private bool DrawTouchedTumbler(DrawingContext g, ArtRegion art, Vector2 foot, bool flipped, Tile site)
    {
        if (editing || tumblerEstate != Game || !tumblerMotions.TryGetValue(site, out var motion) || motion.Id != Game.GetStructureId(site) || motion.Flipped != flipped)
            return false;
        // Object.playTumblerAnimation changes the sprite pivot to its bottom centre.
        var screen = StructureBounds(art, foot, .5f, flipped);
        float radians = TumblerRotation(site) * MathF.PI / 180;
        if (radians != 0)
        {
            float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
            var rotation = Transform2D.Identity;
            rotation.M00 = rotation.M11 = cos;
            rotation.M01 = -sin;
            rotation.M10 = sin;
            rotation.M02 = foot.X * (1 - cos) + foot.Y * sin;
            rotation.M12 = foot.Y * (1 - cos) - foot.X * sin;
            g.PushTransform(rotation);
        }
        g.DrawImageMirror(content.Picture(art.Id), screen, art.Source, flipped);
        if (radians != 0) g.PopTransform();
        return true;
    }

    internal float TumblerRotation(Tile site) => tumblerEstate == Game && tumblerMotions.TryGetValue(site, out var motion)
        ? TumblerAngle(animationTime - motion.Started, motion.From) : 0;

    // Object.startShaking alternates linear turns at 18 degrees per 0.125 seconds.
    private static float TumblerAngle(double elapsed, float from)
    {
        float to = from > 0 ? 18 : -18;
        while (true)
        {
            double duration = Math.Abs(to - from) / 144d;
            if (elapsed < duration) return from + (to - from) * (float)(elapsed / duration);
            if (to == 0) return 0;
            elapsed -= duration;
            from = to;
            float amplitude = Math.Abs(to) - 2.5f;
            to = amplitude < 2 ? 0 : -Math.Sign(to) * amplitude;
        }
    }
}
