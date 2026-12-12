using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client.Scenery;
using WindEngine;
using WindEngine.Particles.Cocos;

namespace MoleWorld.Client;

public abstract partial class ArcadeBoard
{
    protected virtual bool UseScoreStars => false;
    protected virtual int ScoreStarCount => Rating;
    protected virtual bool ShowMultipleStarsAtOnce => true;
    private readonly List<ScoreStar> scoreStars = [];
    private int previousStarCount;

    private sealed class ScoreStar(int index, ParticleSystem[] sparks)
    {
        public readonly int Index = index;
        public readonly ParticleSystem[] Sparks = sparks;
        public float Age;
    }

    private void AdvanceScoreStars(float dt)
    {
        if (!UseScoreStars) return;
        int count = ScoreStarCount;
        if (count > previousStarCount)
        {
            int end = ShowMultipleStarsAtOnce ? count : previousStarCount + 1;
            float height = Frames["mg_star_1"].Height;
            for (int i = previousStarCount; i < end; i++)
                scoreStars.Add(new(i, StarBurst.Create(Random, new(ScoreStarX(i), height), 5, .08f)));
            previousStarCount = count;
        }
        foreach (var star in scoreStars)
        {
            float before = star.Age;
            star.Age += dt;
            if (star.Age < 1 || before >= 1.4f) continue;
            if (before < 1) Play(101);
            float burstSeconds = star.Age - MathF.Max(before, 1);
            foreach (var spark in star.Sparks) spark.Update(burstSeconds);
        }
    }

    private static float ScoreStarX(int index) => 512 + (index - 1) * 100;

    private void DrawScoreStars(Canvas c)
    {
        if (scoreStars.Count == 0) return;
        float height = Frames["mg_star_1"].Height;
        foreach (var star in scoreStars)
        {
            float t = MathF.Min(star.Age,1);
            float endX = ScoreStarX(star.Index);
            Vector2 at = Vector2.Lerp(new(512,-height/2-10),new(endX,height*.75f),t);
            c.Sprite("mg_star_1",at.X,at.Y,4-3*t,1080*t,tint:new Color(255,255,255,(byte)(255*t)));
            if (star.Age is < 1 or >= 1.4f) continue;
            foreach (var spark in star.Sparks)
            {
                if (spark.IsFinished) continue;
                var particle = spark.GetParticle(0);
                c.Sprite("mg_star_1", particle.Position.X, particle.Position.Y, particle.Size, tint: StarBurst.Tint(particle));
            }
        }
    }
}
