using WindEngine.Graphics.Drawing;
using WindEngine;
using MoleWorld.Client.Scenery;
using WindEngine.Particles.Cocos;

namespace MoleWorld.Client.Fishing;

public sealed partial class FishingGame
{
    private readonly List<ParticleSystem> catchStars = [];
    private double reactionStart = double.NegativeInfinity;
    private bool happyReaction;

    internal string HeadFrame
    {
        get
        {
            double age = clock - reactionStart;
            if (age >= (phase == Phase.Finale ? 7.5 : 1.5)) return "fish_head1";
            double progress = age % 1.5 / 1.5;
            return happyReaction
                ? progress switch { < .25 => "fish_head1", < .5 => "fish_head2", < .75 => "fish_head3", _ => "fish_head1" }
                : progress is >= (1d / 3) and < (2d / 3) ? "fish_head4" : "fish_head1";
        }
    }

    private void StartReaction(bool happy)
    {
        reactionStart = clock;
        happyReaction = happy;
    }

    private void StartCatchStars()
    {
        // FishingGame.effectStar emits one ring at the hook, including when landing a rare fish.
        catchStars.AddRange(StarBurst.Create(Random.Shared, new(hookX, hookY), 7, .1f));
        Sound?.Invoke(FishingSound.CatchStars);
    }

    private void AdvanceCatchStars(float seconds)
    {
        if (catchStars.Count == 0) return;
        foreach (var spark in catchStars) spark.Update(seconds);
        catchStars.RemoveAll(static spark => spark.IsFinished);
    }

    private void DrawCatchStars(DrawingContext g, Viewport view)
    {
        if (catchStars.Count == 0) return;
        Rect frame = frames["mg_star_1"];
        g.PushState();
        g.SetColorizeImages(true);
        foreach (var spark in catchStars)
        {
            var particle = spark.GetParticle(0);
            var matrix = Transform2D.Identity;
            matrix.M00 = matrix.M11 = particle.Size * view.Scale;
            g.SetColor(StarBurst.Tint(particle));
            g.DrawImageMatrix(atlas, ref matrix, frame, view.X + particle.Position.X * view.Scale,
                view.Y + particle.Position.Y * view.Scale);
        }
        g.PopState();
    }
}
