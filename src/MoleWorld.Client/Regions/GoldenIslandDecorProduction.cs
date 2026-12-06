namespace MoleWorld.Client.Regions;

internal readonly record struct IslandDecorProduction(int IntervalSeconds, long RemainingSeconds, IslandShopYield Yield);

internal sealed partial class GoldenIslandGame
{
    internal IslandDecorProduction? DecorProduction(PlacedDecor placed, long now)
    {
        if (placed.ConstructionReady != 0 || !decorTypes.TryGetValue(placed.Id, out var decor) || !decor.HasScheduledOutput)
            return null;

        // A missing deadline is ready immediately. This also enables the first collection on legacy placements.
        long remaining = placed.ProductionReady is { } ready ? Math.Clamp(ready - now, 0, decor.CooldownSeconds) : 0;
        var rates = ClubRates;
        // Scene 10's regular decoration branch of OutputHanlder applies the club rates directly.
        var yield = new IslandShopYield(
            int.CreateSaturating(decor.OutputCoins * (rates?.Gold ?? 1f)),
            int.CreateSaturating(decor.OutputXp * (rates?.Xp ?? 1f)),
            int.CreateSaturating(decor.OutputPopularity * (rates?.Popularity ?? 1f)));
        return new(decor.CooldownSeconds, remaining, yield);
    }

    internal IslandShopYield? CollectDecorProduction(IslandEditTarget target, long now)
    {
        if (visitorEstate != null) return null;
        int index = State.Decor.FindIndex(d => d.Id == target.Id && d.Site == target.Site);
        if (index < 0) return null;

        var placed = State.Decor[index];
        if (DecorProduction(placed, now) is not { RemainingSeconds: 0 } output) return null;

        State.Decor[index] = placed with { ProductionReady = now + output.IntervalSeconds };
        CreditShopYield(output.Yield);
        return output.Yield;
    }
}
