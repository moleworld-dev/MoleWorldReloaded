using WindEngine.Graphics.Drawing;
using System.Numerics;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Particles.Cocos;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    private sealed class Atmosphere(int id, bool mirrored, ParticleSystem system, double time)
    {
        internal readonly int Id = id;
        internal readonly bool Mirrored = mirrored;
        internal readonly ParticleSystem System = system;
        internal double Time = time;
        internal Vector2 Origin;
    }

    private readonly Dictionary<Tile, Atmosphere> atmosphere = [];
    private ParticleRenderer? mistRenderer;

    internal (int Count, Vector2 Origin)? DecorationAtmosphereAt(Tile site) =>
        atmosphere.TryGetValue(site, out var mist) ? (mist.System.Count, mist.Origin) : null;

    internal void DrawSpringSteam(DrawingContext g, Tile site, Rect pool, bool mirrored, double time)
    {
        // Object.addFlog keeps the same local offset when the pool sprite flips.
        DrawMist(g, site, FarmGame.VacationSpringId, mirrored, new(pool.X + 120, pool.Y + pool.Height - 110), .9f, time);
    }

    private void DrawMist(DrawingContext g, Tile site, int id, bool mirrored, Vector2 origin, float scaleX, double time)
    {
        if (!atmosphere.TryGetValue(site, out var mist) || mist.Id != id || mist.Mirrored != mirrored)
        {
            var definition = content.Particle(id == FarmGame.VacationSpringId ? "SpringSteam" : "BarbecueSmoke");
            var seed = unchecked((uint)(site.X * 73856093 ^ site.Y * 19349663 ^ id));
            var system = new ParticleSystem(definition, seed) { PositionType = ParticlePositionType.Grouped };
            atmosphere[site] = mist = new(id, mirrored, system, time);
        }
        // A culled emitter only needs its last particle lifetime when it comes back into view.
        double remaining = Math.Min(time - mist.Time, mist.System.Definition.Life);
        while (remaining > 0)
        {
            double step = Math.Min(remaining, .125);
            mist.System.Update((float)step);
            remaining -= step;
        }
        mist.Time = time;
        mist.Origin = origin;
        mistRenderer ??= new(g.Context);
        var transform = Matrix3x2.CreateScale(scaleX, -1) * Matrix3x2.CreateTranslation(origin);
        mistRenderer.Draw(g, mist.System, content.Picture("ManorMistTexture"), transform);
    }
}
