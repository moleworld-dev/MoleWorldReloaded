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
    internal string Culture => language?.Culture ?? ManorLanguage.Simplified;
    internal string Format(FormattableString message) => language?.Format(message) ?? message.ToString();
    // Keep handles (not raw texture references) so the selected language can change while a view is alive.
    internal sealed class PictureSet(ResourceManager manager)
    {
        private readonly Dictionary<string, ResourceHandle<Image>> bindings = new(StringComparer.Ordinal);

        internal Image Get(string id)
        {
            if (!bindings.TryGetValue(id, out var binding))
                bindings.Add(id, binding = manager.Get<Image>(new("mole", id)).Bind());
            return binding.Value;
        }

        internal void Release(string id)
        {
            if (bindings.Remove(id, out var binding)) binding.Dispose();
        }

        internal void Clear()
        {
            if (bindings.Count == 0) return;
            foreach (var binding in bindings.Values) binding.Dispose();
            bindings.Clear();
        }
    }

    private readonly PictureSet pictures = new(resources);
    internal PictureSet Retail { get; } = new(resources);
    internal PictureSet Arcade { get; } = new(resources);
    internal PictureSet Activities { get; } = new(resources);
    internal PictureSet Contacts { get; } = new(resources);
    internal PictureSet Story { get; } = new(resources);
    internal PictureSet IslandTerrain { get; } = new(resources);
    private StoreArt? store;
    internal StoreArt Store => store ??= new(this);

    // The next visible tile will bind the new variant. Do not re-encode or reload every previously visited area.
    internal void ReleaseBackgrounds()
    {
        Contacts.Clear();
        Story.Clear();
        IslandTerrain.Clear();
        foreach (var asset in resources.GetAssetCatalog("mole").Resources)
            if (asset.Variants.Any(v => v.Variant.Quality == "low")) pictures.Release(asset.Id);
    }

    internal void ReleaseStore()
    {
        // ASpriteSheet holds the atlas itself. Drop that borrower before releasing the page handles.
        store = null;
        Retail.Clear();
    }
    private readonly Dictionary<string, ResourceHandle<LocalizationTable>> stringTables = new(StringComparer.Ordinal);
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

    internal Image Picture(string id) => pictures.Get(id);

    internal IReadOnlyDictionary<string, string> Strings(string id)
    {
        if (!stringTables.TryGetValue(id, out var lease))
            stringTables.Add(id, lease = resources.Get<LocalizationTable>(new("mole", id)).Bind());
        return lease.Value.Strings;
    }

    internal byte[] Data(string id)
    {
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
        ReleaseStore();
        Contacts.Clear();
        Story.Clear();
        IslandTerrain.Clear();
        Activities.Clear();
        Arcade.Clear();
        pictures.Clear();
        foreach (var lease in stringTables.Values) lease.Dispose();
        stringTables.Clear();
    }
}
