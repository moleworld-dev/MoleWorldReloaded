using System.Text.Json;

namespace MoleWorld.Simulation;

public readonly record struct FlowerIngredient(int Id, int Count);
public sealed record BouquetRecipe(int Id, IReadOnlyList<FlowerIngredient> Materials);

public sealed partial class FarmGame
{
    public const int FlowerStudioId = 6010;
    public bool NightEffectsEnabled { get; set; }
    public event Action<Tile, int, int>? FlowerHarvested;
    public static IReadOnlyList<BouquetRecipe> BouquetRecipes { get; } = LoadRecipes();
    private readonly Dictionary<int, int> sentBouquets = [];
    public IReadOnlyDictionary<int, int> BouquetsForSilt => sentBouquets;
    public bool HasFlowerStudio => OwnedCount(FlowerStudioId) > 0;

    private static IReadOnlyList<BouquetRecipe> LoadRecipes()
    {
        using var stream = typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.Bouquets.json")
            ?? throw new InvalidDataException("Missing flower studio recipes.");
        using var doc = JsonDocument.Parse(stream);
        return Array.AsReadOnly(doc.RootElement.EnumerateArray().Select(row =>
            new BouquetRecipe(row.GetProperty("id").GetInt32(), Array.AsReadOnly(row.GetProperty("materials").EnumerateArray()
                .Select(pair => new FlowerIngredient(pair[0].GetInt32(), pair[1].GetInt32())).ToArray()))).ToArray());
    }

    public bool CanComposeBouquet(int id)
    {
        var recipe = BouquetRecipes.FirstOrDefault(r => r.Id == id);
        return recipe is not null && HasFlowerStudio && Level >= Item(id).Level &&
            gifts.GetValueOrDefault(id) < int.MaxValue &&
            recipe.Materials.All(m => produce.GetValueOrDefault(m.Id) >= m.Count);
    }

    public bool ComposeBouquet(int id)
    {
        if (!CanComposeBouquet(id)) return false;
        foreach (var material in BouquetRecipes.First(r => r.Id == id).Materials)
        {
            int left = produce[material.Id] - material.Count;
            if (left == 0) produce.Remove(material.Id);
            else produce[material.Id] = left;
        }
        gifts[id] = gifts.GetValueOrDefault(id) + 1;
        Status = FormatMessage($"已制作{Item(id).Name}");
        Revision++;
        return true;
    }

    public bool CanSendBouquet(int id) => IsBouquet(id) && Item(id).Field("present_level") > 0 &&
        Level >= Item(id).Level && gifts.GetValueOrDefault(id) > 0 && sentBouquets.GetValueOrDefault(id) < int.MaxValue;

    public bool SendBouquetToSilt(int id)
    {
        if (!CanSendBouquet(id)) return false;
        if (gifts[id] == 1) gifts.Remove(id); else gifts[id]--;
        sentBouquets[id] = sentBouquets.GetValueOrDefault(id) + 1;
        Status = FormatMessage($"丝尔特收到了{Item(id).Name}");
        Revision++;
        return true;
    }

    public static int ManorNightStage(DateTimeOffset now)
    {
        var local = now.ToLocalTime();
        int slot = local.Hour * 2 + local.Minute / 30;
        if (slot >= 38) return Math.Min(5, slot - 38);
        return slot < 14 ? Math.Min(5, 14 - slot) : -1;
    }

    public int DisplayPlantId(CatalogItem plant, DateTimeOffset now)
    {
        if (!NightEffectsEnabled || plant.Type != 26) return plant.Id;
        int variant = plant.Field("day_night_tag");
        return variant > 100 && ManorNightStage(now) >= 0 ? variant : plant.Id;
    }

    public (int Id, int Phase) GetFlowerFrame(Tile plot, DateTimeOffset now)
    {
        if (!crops.TryGetValue(plot, out var crop) || Item(crop.PlantId) is not { Type: 26 } plant) return default;
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        if (StageAt(plot, time) == CropStage.Withered) return (plant.Id, 5);
        long start=FieldGrowthStart(plot,crop);
        int phase = time>start ? (int)Math.Clamp((time-start)*4 / (plant.BuildSeconds*1000L),0,4) : 0;
        return (phase >= 3 ? DisplayPlantId(plant, DateTimeOffset.FromUnixTimeMilliseconds(time)) : plant.Id, phase);
    }

    private (int Id, int Experience) FlowerYield(Tile plot, CatalogItem plant)
    {
        int id = DisplayPlantId(plant, DateTimeOffset.FromUnixTimeMilliseconds(lastTime));
        bool affected = AffectedCrop(plot, 2);
        int multiplier = (id != plant.Id ? 2 : 1) * (affected ? 5 : 4);
        return (id, plant.RewardExperience * multiplier / 4);
    }

    private void WriteBouquetState(BinaryWriter writer)
    {
        writer.Write((byte)sentBouquets.Count);
        foreach (var (id, count) in sentBouquets.OrderBy(pair => pair.Key))
        {
            writer.Write(id);
            writer.Write(count);
        }
    }

    private bool ReadBouquetState(BinaryReader reader)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining < 1) return false;
        int n = reader.ReadByte();
        if (n > BouquetRecipes.Count || remaining < 1L + n * 8L) return false;
        for (int i = 0; i < n; i++)
        {
            int id = reader.ReadInt32(), count = reader.ReadInt32();
            if (!IsBouquet(id) || Item(id).Field("present_level") <= 0 || count <= 0 || !sentBouquets.TryAdd(id, count))
                return false;
        }
        return true;
    }
}
