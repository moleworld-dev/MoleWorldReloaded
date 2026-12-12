using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Numerics;
using WindEngine;
using WindEngine.Resources;
using WindEngine.Particles.Cocos;

namespace MoleWorld.Client.Scenery;

internal sealed class WinterSnow : IDisposable
{
    private readonly ResourceLease<ParticleAsset> fine;
    private readonly ResourceLease<ParticleAsset> large;
    private readonly ParticleSystem fineFlakes, largeFlakes;
    private readonly ParticleRenderer renderer;
    private readonly int height;

    internal WinterSnow(ResourceManager resources, RenderContext render, int width, int height)
    {
        this.height = height;
        renderer = new(render);
        fine = resources.Get<ParticleAsset>(new("mole", "Snow")).Load();
        try
        {
            large = resources.Get<ParticleAsset>(new("mole", "SnowBig")).Load();
        }
        catch
        {
            fine.Dispose();
            throw;
        }
        fineFlakes = Create(fine.Value, width, height, (uint)Random.Shared.Next(1, int.MaxValue));
        largeFlakes = Create(large.Value, width, height, (uint)Random.Shared.Next(1, int.MaxValue));
    }

    // TMSnowLayer.addFromPlistFile (0x1DF630) patches both definitions after loading.
    private static ParticleSystem Create(ParticleAsset asset, int width, int height, uint seed)
    {
        var definition = asset.Definition with
        {
            Position = new(3.8f * width, height),
            PositionVariance = new(5 * width, 0),
            BlendSource = 1,
            BlendDestination = 771
        };
        return new(definition, seed) { PositionType = ParticlePositionType.Grouped };
    }

    internal int Count => fineFlakes.Count + largeFlakes.Count;

    internal void Update(float dt)
    {
        fineFlakes.Update(dt);
        largeFlakes.Update(dt);
    }

    internal void Draw(DrawingContext graphics, float cameraX, int top = 0)
    {
        // The original weather layer follows the village horizontally, with its
        // emission line fixed to the top of the screen when the map pans vertically.
        var transform = Matrix3x2.CreateScale(1, -1) * Matrix3x2.CreateTranslation(-cameraX, height + top);
        renderer.Draw(graphics, fineFlakes, fine.Value.Texture, transform);
        renderer.Draw(graphics, largeFlakes, large.Value.Texture, transform);
    }

    public void Dispose()
    {
        large.Dispose();
        fine.Dispose();
    }
}
