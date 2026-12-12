using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private const double CopterWait = 1, CopterRiseTime = 1.5, CopterSpinTime = 40d / 24, CopterFade = .1;

    private void UpdateCopterFlight(FarmGame game, FoodVisit visit, double dt)
    {
        double age = visit.Worker.Clock;
        if (age >= CopterWait && age - dt < CopterWait)
            PlayDecorationSound?.Invoke(ManorCatalog.Default.FindItem(visit.Item)!);
        if (age < CopterWait + CopterSpinTime + CopterFade) return;
        bool removed = game.TryFinishCopterFlight(visit.Bed.Tile, visit.Item);
        ReturnYaliFoodWorker(game, visit);
        if (removed) ResidentToyConsumed?.Invoke();
    }

    private double? CopterAge(Tile site) =>
        foodVisits.GetValueOrDefault(site) is { PerformingAction: true } visit && FarmGame.IsResidentCopter(visit.Item)
            ? visit.Worker.Clock - CopterWait : null;

    private static float CopterLift(double age) => (float)(180 * Math.Clamp(age / CopterRiseTime, 0, 1));
    internal float? ResidentCopterLift(Tile site) => CopterAge(site) is double age ? CopterLift(age) : null;

    internal bool DrawCopterFlight(DrawingContext g, ManorContent content, Tile tile, int item, Vector2 foot, bool mirrored)
    {
        if (CopterAge(tile) is not double age || age < 0) return false;
        // StableAnimation.initCopterAnimation cycles frames 1, 2, 3, 2 ten times.
        var stage = ((int)(age * 24) % 4) switch { 0 => "fly1", 2 => "fly3", _ => "fly2" };
        var art = age >= CopterSpinTime ? content.Catalog.World(item) : content.Catalog.Stage(item, stage);
        if (art is not {} frame) return false;
        var rect = new Rect((int)MathF.Round(foot.X - frame.Source.Width * .5f),
            (int)MathF.Round(foot.Y - CopterLift(age) - frame.Source.Height), frame.Source.Width, frame.Source.Height);
        g.PushState();
        if (age >= CopterSpinTime)
        {
            g.SetColorizeImages(true);
            g.SetColor(new Color(255, 255, 255, (int)(255 * Math.Clamp(1 - (age - CopterSpinTime) / CopterFade, 0, 1))));
        }
        g.DrawImageMirror(content.Picture(frame.Id), rect, frame.Source, mirrored);
        g.PopState();
        return true;
    }
}
