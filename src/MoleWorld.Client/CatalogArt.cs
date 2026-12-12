using WindEngine.Graphics.Drawing;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

internal readonly record struct ArtRegion(string Id, Rect Source)
{
    internal void Draw(DrawingContext g, ManorContent art, Rect dest) => g.DrawImage(art.Picture(Id), dest, Source);
    internal void Fit(DrawingContext g, ManorContent art, Rect box)
    {
        float factor = Math.Min((float)box.Width / Source.Width, (float)box.Height / Source.Height);
        int w = (int)MathF.Round(Source.Width * factor), h = (int)MathF.Round(Source.Height * factor);
        Draw(g, art, new(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h));
    }
}

internal sealed class CatalogArt
{
    private sealed record Entry(ArtRegion? Icon, ArtRegion? World, Dictionary<string, ArtRegion> Stages, Dictionary<string, ArtRegion> Variants);
    private readonly Dictionary<int, Entry> entries = [];
    internal ArtRegion Seed { get; }
    internal ArtRegion SmallWorksite { get; }
    private readonly ArtRegion earlyWorksite, lateWorksite;
    internal static ArtRegion Parse(JsonElement region) => new(
        ManorContent.ManorPictureId(region.GetProperty("image").GetString()!),
        new(region.GetProperty("x").GetInt32(), region.GetProperty("y").GetInt32(),
            region.GetProperty("w").GetInt32(), region.GetProperty("h").GetInt32()));
    internal CatalogArt(byte[] data)
    {
        using var doc = JsonDocument.Parse(data);
        var root = doc.RootElement;
        Seed = Parse(root.GetProperty("seed"));
        var construction = root.GetProperty("construction");
        SmallWorksite = Parse(construction.GetProperty("2_1"));
        earlyWorksite = Parse(construction.GetProperty("3_1"));
        lateWorksite = Parse(construction.GetProperty("3_2"));
        foreach (var item in root.GetProperty("items").EnumerateObject())
        {
            Dictionary<string, ArtRegion> Regions(string name) => item.Value.GetProperty(name).EnumerateObject()
                .Where(p => p.Value.ValueKind == JsonValueKind.Object).ToDictionary(p => p.Name, p => Parse(p.Value));
            static ArtRegion? Option(JsonElement val) => val.ValueKind == JsonValueKind.Object ? Parse(val) : null;
            entries.Add(int.Parse(item.Name, CultureInfo.InvariantCulture), new(Option(item.Value.GetProperty("icon")),
                Option(item.Value.GetProperty("world")), Regions("stages"), Regions("variants")));
        }
    }
    internal ArtRegion? Icon(int id) => entries.GetValueOrDefault(id)?.Icon;
    internal ArtRegion? World(int id) => entries.GetValueOrDefault(id)?.World;
    internal ArtRegion? Variant(int id, int number) => entries.GetValueOrDefault(id)?.Variants.GetValueOrDefault(number.ToString(CultureInfo.InvariantCulture));
    internal ArtRegion? FirstVariant(int id) => Variant(id, 1);
    internal ArtRegion? Worksite(CatalogItem item, int progress)
    {
        if (item.Type is 1 or 2 or 29) return World(item.Id);
        if (FarmGame.IsCrossing(item.Id))
            return entries.GetValueOrDefault(item.Id)?.Variants.GetValueOrDefault("0");
        // GameData.isBuilding: identifies the three-stage properties independently of footprint size.
        return item.Type is 5 or 6 or 12 or 13 or 21 ? (progress >= 50 ? lateWorksite : earlyWorksite) : SmallWorksite;
    }
    internal ArtRegion? Structure(int id, int grade) => grade > 0 && entries.TryGetValue(id, out var item) &&
        item.Variants.TryGetValue((grade + 1).ToString(CultureInfo.InvariantCulture), out var variant) ? variant : World(id);
    internal ArtRegion? Stage(int id, string stage) => entries.TryGetValue(id, out var item) &&
        item.Stages.TryGetValue(stage, out var result) ? result : null;
}
