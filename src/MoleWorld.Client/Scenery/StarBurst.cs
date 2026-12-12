using WindEngine.Graphics.Drawing;
using WindEngine;
using WindEngine.Particles.Cocos;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal static class StarBurst
{
    internal static ParticleSystem[] Create(Random random, Vector2 origin, int durationUpperBound, float startScale)
    {
        var sparks = new ParticleSystem[20];
        int radius = random.Next(85, 105);
        for (int i = 0; i < sparks.Length; i++)
        {
            // Each original ray has its own direction, life and final scale. The atlas remains game-owned.
            float angle = i * MathF.Tau / sparks.Length + random.Next(2) * .01f;
            float life = random.Next(1, durationUpperBound) * .1f;
            var spark = new ParticleSystem(new ParticleDefinition
            {
                Duration = 0,
                Life = life,
                Angle = angle * (180 / MathF.PI) - 90,
                Position = origin,
                Speed = radius / life,
                StartSize = startScale,
                EndSize = random.Next(15, 40) * .01f,
                EndColor = new(1, 1, 1, 0)
            });
            spark.AddParticle();
            spark.Stop();
            sparks[i] = spark;
        }
        return sparks;
    }

    internal static Color Tint(ParticleSnapshot spark) => new(255, 255, 255, (int)(255 * Math.Clamp(spark.Color.W, 0, 1)));
}
