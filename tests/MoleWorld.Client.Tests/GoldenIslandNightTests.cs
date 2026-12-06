using System.Text.Json;
using MoleWorld.Client.Regions;
using MoleWorld.Client.Scenery;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal static class GoldenIslandNightTests
{
    internal static void Run(IslandMap map, JsonElement nightArt)
    {
        var decorations = map.Economy.Decor.ToDictionary(item => item.Id);
        var lights = ManorNight.ReadLightBindings(nightArt);
        var frames = nightArt.GetProperty("frames");
        var fountain = lights[(14511, 0)].Single();
        Require(decorations[14511] is { Store: true, DayNightTag: 2 } && fountain.Frame == "roadlight1" &&
            frames.TryGetProperty(fountain.Frame, out _), "The stocked moon fountain uses the original night glow.");
        var bounds = new Rect(100, 200, 120, 160);
        Require(fountain.Center(bounds, false, 1f / 3, true) == new Vector2(142, 235) &&
            fountain.Center(bounds, true, 1f / 3, true) == new Vector2(178, 235),
            "Fountain offsets are relative to the footprint and follow its mirrored anchor.");

        var small = lights[(22028, 0)];
        Require(decorations[22028].Store && small.Length == 2 &&
            small.All(lamp => lamp.Frame == "lanternLight" && lamp.Scale == 1f) &&
            small[0].Center(bounds, false, .5f, false) == new Vector2(122, 306) &&
            small[1].Center(bounds, true, .5f, false) == new Vector2(146, 276),
            "The small lantern has both original glows, including the mirrored child position.");
        var large = lights[(22029, 0)].Single();
        Require(decorations[22029].Store && large.Frame == "lanternLight" &&
            frames.TryGetProperty(large.Frame, out _) && large.Scale == 1.2f &&
            large.Center(bounds, true, .5f, false) == new Vector2(141, 284),
            "The large lantern has its distinct mirrored offset and 1.2-scale glow.");
        Require(decorations[22030].Store && !lights.ContainsKey((22030, 0)),
            "The Chinese knot has no night glow in the original table.");
        Require(lights[(14514, 0)].Single().Frame == "starlight" && lights[(14516, 0)].Single().Frame == "starlight",
            "The previously deployed star lamps retain their dedicated glow.");
        Console.WriteLine("Golden Island night lights passed: original art, mirrored offsets, child lights and night eligibility.");
    }

    private static void Require(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }
}
