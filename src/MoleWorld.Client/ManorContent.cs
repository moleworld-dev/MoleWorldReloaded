using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Regions;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

internal sealed class ManorContent(ResourceManager resources, ManorLanguage? language = null) : IDisposable
{
    internal string Text(string text) => language?.Text(text) ?? text;
    internal string Format(FormattableString message) => language?.Format(message) ?? message.ToString();
    private readonly Dictionary<string, ResourceLease<Image>> pictures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ResourceLease<LocalizationTable>> stringTables = new(StringComparer.Ordinal);
    private CatalogArt? catalogArt;
    internal CatalogArt Catalog => catalogArt ??= new(Data("Manor_shop_art"));
    private IslandMap? islandMap;
    internal IslandMap IslandMap => islandMap ??= JsonSerializer.Deserialize(Data("GoldenIslandMap"), IslandJson.Default.IslandMap)
        ?? throw new InvalidDataException("Golden Island map is empty");
    private Residents.ManorPetArt? petArt;
    internal Residents.ManorPetArt PetArt => petArt ??= new(this);
    private Dictionary<string, Rect>? couponRegions;
    internal IReadOnlyDictionary<string, Rect> CouponRegions
    {
        get
        {
            if (couponRegions == null)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(Data("CouponFrameData"));
                couponRegions = doc.RootElement.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name,
                    p => new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
            }
            return couponRegions;
        }
    }
    internal void DrawCoupon(DrawingContext g, int id, Rect target) =>
        g.DrawImage(Picture("CouponAtlas"), target, CouponRegions[id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);

    internal Image Picture(string id)
    {
        id = language?.Asset(id) ?? id;
        if (!pictures.TryGetValue(id, out var lease))
            pictures.Add(id, lease = resources.Load<Image>("mole", id));
        return lease.Value;
    }

    internal IReadOnlyDictionary<string, string> Strings(string id)
    {
        id = language?.Asset(id) ?? id;
        if (!stringTables.TryGetValue(id, out var lease))
            stringTables.Add(id, lease = resources.Load<LocalizationTable>("mole", id));
        return lease.Value.Strings;
    }

    internal byte[] Data(string id)
    {
        id = language?.Asset(id) ?? id;
        using var value = resources.Load<BinaryResource>("mole", id);
        return value.Value.Bytes.ToArray();
    }

    internal WindEngine.Particles.Cocos.ParticleDefinition Particle(string id)
    {
        using var asset = resources.Load<WindEngine.Particles.Cocos.ParticleAsset>("mole", id);
        return asset.Value.Definition;
    }

    internal ASpriteSheet Actor(string name)
    {
        using var source = new MemoryStream(Data("Actor_" + name + "_data"), false);
        return ASpriteSheet.Load(source, Picture("Actor_" + name));
    }

    internal static string ManorPictureId(string relativePath)
    {
        string path = Path.ChangeExtension(relativePath.Replace('\\', '/'), null);
        return "Manor_" + string.Create(path.Length, path, static (span, value) =>
        {
            for (int i = 0; i < value.Length; i++)
                span[i] = char.IsAsciiLetterOrDigit(value[i]) ? value[i] : '_';
        });
    }

    public void Dispose()
    {
        foreach (var lease in pictures.Values) lease.Dispose();
        pictures.Clear();
        foreach (var lease in stringTables.Values) lease.Dispose();
        stringTables.Clear();
    }
}
