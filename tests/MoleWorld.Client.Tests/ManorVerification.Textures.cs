using WindEngine.Graphics.Imaging;
using WindEngine.Resources;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyTextures()
    {
        int count = 0;
        long before = 0, after = 0;
        foreach (var record in Resources.GetAssetCatalog("mole").Resources)
        {
            var low = record.Variants.SingleOrDefault(v => v.Variant.Quality == "low");
            if (low == null) continue;
            Require(record.Id.StartsWith("Scenery_bg_") || record.Id.StartsWith("Manor_terrain_") ||
                record.Id.StartsWith("GoldenIslandTerrain") || record.Id.StartsWith("FriendsGround") ||
                record.Id.StartsWith("StoryTheme_"), $"Unexpected scaled image {record.Id}.");
            Require(record.Variants.Select(v => v.Location?.Hash ?? v.Blob).Distinct().Count() == 2,
                $"{record.Id}: auto, low and original must share two payloads.");
            ResourceId id = new("mole", record.Id);
            using var original = Resources.GetExact<Image>(id).Load();
            using var reduced = Resources.GetExact<Image>(id, low.Variant).Load();
            var a = original.Value;
            var b = reduced.Value;
            Require(a.Width == b.Width && a.Height == b.Height && b.PixelWidth < a.PixelWidth &&
                b.PixelHeight < a.PixelHeight && Math.Max(b.PixelWidth, b.PixelHeight) <= 512,
                $"{id} must keep {a.Width}x{a.Height} layout at {b.PixelWidth}x{b.PixelHeight} pixels.");
            before += a.PixelWidth * a.PixelHeight * 4L;
            after += b.PixelWidth * b.PixelHeight * 4L;
            if (++count % 4 == 0) yield return true;
        }
        Require(count == 36 && after < before / 3, "Check every standalone background in this build.");
        Console.WriteLine($"Backgrounds: {count}; RGBA8 at original {before:N0} bytes and low {after:N0} bytes.");

        var previous = Resources.Selection;
        var ground = new ResourceId("mole", "FriendsGround0");
        using var binding = Resources.Get<Image>(ground).Bind();
        try
        {
            Resources.SetDisplay(.5f);
            Require(binding.Value.PixelWidth == 512 && binding.Value.Width == 1024, "Small display selects half scale.");
            Resources.SetDisplay(.75f);
            Require(binding.Value.PixelWidth == 1024, "Round display scale up to a usable background.");
            Resources.SetDisplay(2, "low");
            Require(binding.Value.PixelWidth == 512 && Resources.Match(ground).Variant?.Quality == "low",
                "A manual memory preference overrides the physical scale.");
            Resources.SetDisplay(.4f, "original");
            Require(binding.Value.PixelWidth == 1024, "A manual full quality request also overrides the physical scale.");
        }
        finally { Resources.Select(previous); }
    }
}
