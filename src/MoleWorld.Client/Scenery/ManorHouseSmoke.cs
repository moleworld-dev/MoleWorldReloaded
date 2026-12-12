using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Numerics;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Particles.Cocos;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal sealed class ManorHouseSmoke(RenderContext render, Image texture)
{
    private sealed record Emitter(int Id, int Grade, bool Mirrored, ParticleSystem System)
    {
        internal double Time;
    }

    // Retail CCParticleSmoke defaults as overridden by ParticalManager.showSmoke (0x1976B8).
    private static readonly ParticleDefinition Definition = new()
    {
        MaxParticles = 3,
        Life = 3,
        Angle = 90,
        AngleVariance = 13,
        Speed = 1,
        RadialAcceleration = 12,
        StartSize = 3,
        EndSize = 35,
        EndSizeVariance = 15,
        StartColorVariance = new(.02f, .02f, .02f, 0),
        EndColor = Vector4.Zero
    };
    private static readonly Matrix3x2 ToScreen = Matrix3x2.CreateSkew(-MathF.PI / 12, 0) * Matrix3x2.CreateScale(1, -1);
    private readonly ParticleRenderer renderer = new(render);
    private readonly Dictionary<Tile, Emitter> emitters = [];
    private readonly List<Tile> retired = [];

    internal void Clear() => emitters.Clear();
    internal void Discard(Tile site) => emitters.Remove(site);
    internal int ParticleCount(Tile site) => emitters.TryGetValue(site, out var emitter) ? emitter.System.Count : 0;

    internal void Prune(FarmGame game)
    {
        retired.Clear();
        foreach (var (site, emitter) in emitters)
            if (game.GetLand(site) != LandStage.Ready || game.GetStructureId(site) != emitter.Id ||
                game.GetUpgradeLevel(site) != emitter.Grade || game.IsFlipped(site) != emitter.Mirrored)
                retired.Add(site);
        foreach (Tile site in retired) emitters.Remove(site);
    }

    internal void Draw(DrawingContext graphics, Tile tile, int id, int grade, bool mirrored, Rect body, double time)
    {
        if (Chimney(id, grade, mirrored) is not {} offset) return;
        if (!emitters.TryGetValue(tile, out var emitter) || emitter.Id != id || emitter.Grade != grade || emitter.Mirrored != mirrored)
        {
            uint seed = unchecked((uint)HashCode.Combine(tile.X, tile.Y, id, grade));
            var system = new ParticleSystem(Definition, seed) { PositionType = ParticlePositionType.Grouped };
            emitter = new(id, grade, mirrored, system) { Time = time };
            emitters[tile] = emitter;
        }
        if (time > emitter.Time)
        {
            emitter.System.Update((float)Math.Min(time - emitter.Time, .25));
            emitter.Time = time;
        }
        var transform = ToScreen * Matrix3x2.CreateTranslation(body.X + offset.X, body.Y + body.Height - offset.Y);
        renderer.Draw(graphics, emitter.System, texture, transform);
    }

    // Building.addSmoke (0xADB08) gives iPad positions relative to the texture's bottom left.
    internal static Vector2? Chimney(int id, int grade, bool mirrored) => id switch
    {
        >= 5001 and <= 5004 or 5013 => new(90, 165),
        >= 5005 and <= 5008 => grade == 1 ? (mirrored ? new(85, 145) : new(65, 146)) :
            (mirrored ? new(104, 145) : new(73, 146)),
        5010 => grade == 1 ? (mirrored ? new(95, 185) : new(88, 185)) :
            (mirrored ? new(104, 180) : new(75, 180)),
        5014 => grade == 1 ? (mirrored ? new(93, 140) : new(65, 141)) :
            (mirrored ? new(107, 145) : new(73, 146)),
        5016 => mirrored ? new(135, 152) : new(40, 152),
        5011 or 5012 or 5015 or 14978 or 16002 or 16163 or 16181 or 16201 or 16289 or 16321 or 16434 or 31166 => null,
        _ => Vector2.Zero
    };
}
