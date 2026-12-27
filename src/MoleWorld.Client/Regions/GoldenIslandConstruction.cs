namespace MoleWorld.Client.Regions;

internal readonly record struct IslandConstruction(IslandEditTarget Target, long ReadyAt, int Duration,
    int SecondsPerShell, string Name, string Art, bool Removable)
{
    internal int Remaining(long now) => (int)Math.Clamp(ReadyAt - now, 0, Duration);
    internal int Shells(long now) => SecondsPerShell <= 0 ? 0 :
        (int)((Remaining(now) + (long)SecondsPerShell - 1) / SecondsPerShell);
}

internal sealed partial class GoldenIslandGame
{
    // Store the paid deadline in the ordinary save. Only the half-second onQuickBuild: delay is transient.
    private readonly Dictionary<IslandEditTarget, double> finishingConstruction = [];
    private double constructionClock;

    internal bool IsFinishingConstruction(IslandEditTarget target) => finishingConstruction.ContainsKey(target);

    internal IslandConstruction? InspectConstruction(IslandEditTarget target, long now)
    {
        if (visitorEstate != null || IsFinishingConstruction(target)) return null;
        if (IsShopId(target.Id))
        {
            if (FindEditShop(target) is not { } shop || shop.ConstructionReady <= now) return null;
            var plan = Blueprint(shop.Id);
            int duration = shop.ConstructionDuration > 0 ? shop.ConstructionDuration : plan.Seconds;
            // All five NewSceneShop records use 3,600 seconds per shell.
            return new(target, shop.ConstructionReady, Math.Max(1, duration), 3600, plan.Name, plan.Art, true);
        }
        var site = State.Decor.Find(d => d.Id == target.Id && d.Site == target.Site);
        if (site == null || site.ConstructionReady <= now) return null;
        var decor = Decor(site.Id);
        int seconds = site.ConstructionDuration > 0 ? site.ConstructionDuration : decor.BuildSeconds;
        return new(target, site.ConstructionReady, Math.Max(1, seconds), decor.AccelerateSecondsPerShell,
            decor.Name, decor.Art, decor.Destroyable);
    }

    internal bool SpeedConstruction(IslandConstruction expected, long now)
    {
        AdvanceTimers(now);
        var target = expected.Target;
        int cost = expected.Shells(now);
        if (cost <= 0 || State.Potatoes < cost || InspectConstruction(target, now) != expected) return false;
        if (FindEditShop(target) is { } shop) shop.ConstructionReady = now;
        else
        {
            int index = State.Decor.FindIndex(d => d.Id == target.Id && d.Site == target.Site);
            State.Decor[index] = State.Decor[index] with { ConstructionReady = now };
        }
        ChangeBalance(shells: -cost);
        finishingConstruction.Add(target, constructionClock + .5);
        return true;
    }

    internal void AdvanceConstruction(double seconds)
    {
        if (finishingConstruction.Count == 0 || seconds <= 0 || !double.IsFinite(seconds)) return;
        constructionClock += seconds;
        foreach (var (target, finish) in finishingConstruction.ToArray())
            if (finish <= constructionClock + 1e-9) finishingConstruction.Remove(target);
    }
}
