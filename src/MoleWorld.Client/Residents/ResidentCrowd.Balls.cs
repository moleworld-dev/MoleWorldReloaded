using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private readonly record struct BallFlight(int Id, Vector2 Origin, float Drift, double Start);
    private readonly List<BallFlight> ballFlights = [];
    private bool canPickUpBall;
    private Action<int>? ballSound;
    internal event Action? ResidentToyConsumed;
    internal event Action<int, Vector2>? BallImpact;

    private bool ThrowBall(FarmGame game, BedView bed, int id)
    {
        if (!game.TryThrowResidentBall(bed.Tile, id)) return false;
        foodArrivals.Remove(bed.Tile);
        ballFlights.Add(new(id, bed.Foot + new Vector2(20, -35), random.NextSingle() * 40 - 20, clock));
        ballSound?.Invoke(id == FarmGame.SnowballId ? 146 : 199);
        ResidentToyConsumed?.Invoke();
        return true;
    }

    private void UpdateBallFlights()
    {
        for (int i = 0; i < ballFlights.Count;)
        {
            var flight = ballFlights[i];
            if (clock - flight.Start < 1.4) { i++; continue; }
            ballFlights.RemoveAt(i);
            BallImpact?.Invoke(flight.Id, flight.Origin + new Vector2(flight.Drift, -flight.Drift));
        }
    }

    internal void DrawBallFlights(DrawingContext graphics, ManorContent content, Vector2 camera)
    {
        foreach (var flight in ballFlights)
        {
            double age = clock - flight.Start;
            if (age < 1.2 || content.Catalog.World(flight.Id) is not {} art) continue;
            float t = Math.Clamp((float)((age - 1.2) / .2), 0, 1);
            var center = flight.Origin - camera + new Vector2(flight.Drift, -flight.Drift) * t;
            float scale = 1.5f + .75f * t;
            int width = (int)MathF.Round(art.Source.Width * scale), height = (int)MathF.Round(art.Source.Height * scale);
            var bounds = new Rect((int)MathF.Round(center.X - width * .5f), (int)MathF.Round(center.Y - height * .5f), width, height);
            graphics.DrawImageMirror(content.Picture(art.Id), bounds, art.Source, false);
        }
    }
}
