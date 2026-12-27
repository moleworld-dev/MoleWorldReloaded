using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed record CatalogItem(int Id, string Name, string Description, int Type, int Level, int ShopType, int ShopSubType,
    int CostGold, int CostVipGold, int BuildSeconds, int WiltSeconds, int RewardGold, int RewardExperience,
    int SizeX, int SizeY, IReadOnlyDictionary<string, string> Fields)
{
    public int Field(string key) => Fields.TryGetValue(key, out string? value) &&
        int.TryParse(value, CultureInfo.InvariantCulture, out int result) ? result : 0;
    public bool IsPlant => Type == 3 && ShopType == 5 || Type == 26 && ShopType == 6 || Type == 30 && ShopType == 7;
    public bool IsWorkshopDecoration => Type is 7 or 8;
    public int FirstOrderQuest { get; init; }
    public bool IsOfflineDecoration { get; init; }
    public int ClubTier => Math.Max(Field("vip_only") > 0 ? 1 : 0, Field("vip_level"));
    public static int ClubLevelRequirement(int tier) => tier * 5;
    public int OfflineLevel => Math.Max(Level, ClubLevelRequirement(ClubTier));
    // Activity rewards can retain a recycling value after leaving the shop.
    private bool ActivityOnly => Id == 16288 || FarmGame.IsRewardBox(Id);
    // The fruit game house is supplied by createDefaultMapData and has no shop shelf.
    public bool IsStructure => Type == 5 || IsResidentFood || FarmGame.IsResidentToy(Id) || FarmGame.IsResidentDecoration(Id) || FirstOrderQuest > 0 || Id is 6001 or 22001 or FarmGame.WhiteWhaleId or FarmGame.WaterTowerId || FarmGame.IsWaterTowerPrize(Id) || FarmGame.IsCropHouse(Id) || FarmGame.IsCrossing(Id) || FarmGame.IsBouquet(Id) || FarmGame.IsCaribbeanObject(Id) || FarmGame.IsDivineDecoration(Id) ||
        ActivityOnly || ShopType is 1 or 2 && !FarmGame.IsWildlife(Id) && Type is 1 or 2 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 12 or 13 or 14 or 29;
    public bool HasPrice => !ActivityOnly && Id != FarmGame.WhiteWhaleId && !FarmGame.IsWaterTowerPrize(Id) &&
        (!(FarmGame.IsCaribbeanObject(Id) || FarmGame.IsDivineDecoration(Id)) || ShopType != 0 || FirstOrderQuest > 0) &&
        (Id == FarmGame.SpinachId || CostGold > 0 || CostVipGold > 0);
    public bool IsLeleGift => !IsOfflineDecoration && Type is 14 or 8 or 7 or 10 && BuildSeconds == 0 && CostVipGold <= 0 && CostGold <= 1000 &&
        Level <= 25 && ShopType != 0 && Field("limit_count") == 0;
    public bool IsResidentFood => Type == 17 || Field("rest_place") == 6;
    public bool IsYaliFoodGift => IsResidentFood && CostGold < 1000;
}

public sealed record CatalogQuest(int Id, string Title, int TakeLevel, int Story, int Experience, int BonusCurrency,
    string Action, IReadOnlyList<int> Objects, int Quantity)
{
    public bool IsAutomatic { get; init; }
    public bool Supported => Quantity > 0 && (Action is "req_building" or "req_own" or "req_plant" or "req_harvest" or
        "req_work" or "req_update" or "lele_gift" or "friend_ranking" or "silt_visit" or "island_visit" or "edit_mode" ||
        Action == "req_game" && Objects.Count == 1 && Objects[0] is 1 or 2 or 3 or 4 or 7 or 8);
}

public sealed class ManorCatalog
{
    public static ManorCatalog Default { get; } = new();
    private readonly FrozenDictionary<int, CatalogItem> items;
    private readonly FrozenDictionary<int, CatalogQuest> quests;
    private readonly int[] experienceThresholds;
    public IReadOnlyList<CatalogItem> Items { get; }
    public IReadOnlyList<CatalogQuest> Quests { get; }
    internal IReadOnlyList<CatalogItem> GiftPool { get; }
    public IReadOnlyList<CatalogItem> YaliFoodGifts { get; }
    public CatalogItem? FindItem(int id) => items.GetValueOrDefault(id);
    public CatalogQuest? FindQuest(int id) => quests.GetValueOrDefault(id);
    public int LevelAt(int experience)
    {
        int index = Array.BinarySearch(experienceThresholds, experience);
        return index >= 0 ? index + 2 : ~index + 1;
    }

    public int? LevelPercent(int experience)
    {
        int index = LevelAt(experience) - 1;
        // UserInfoLayer.updateXP hides the percentage and fill at the last catalogue level.
        if (index + 1 >= experienceThresholds.Length) return null;
        int start = index == 0 ? 0 : experienceThresholds[index - 1];
        return (int)Math.Clamp(100L * (experience - start) / (experienceThresholds[index] - start), 0, 100);
    }

    private ManorCatalog()
    {
        using var stream = typeof(ManorCatalog).Assembly.GetManifestResourceStream("MoleWorld.ManorCatalog.json")
            ?? throw new InvalidDataException("Missing manor catalogue.");
        using var document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        if (root.GetProperty("format").GetInt32() != 1) throw new InvalidDataException("Unknown manor catalogue.");
        using var offlineStream = typeof(ManorCatalog).Assembly.GetManifestResourceStream("MoleWorld.OfflineManorDecorations.json")
            ?? throw new InvalidDataException("Missing offline manor decorations.");
        using var offline = JsonDocument.Parse(offlineStream);
        var decorations = offline.RootElement.EnumerateObject().ToDictionary(
            field => int.Parse(field.Name, CultureInfo.InvariantCulture), field => field.Value);
        Items = Array.AsReadOnly(root.GetProperty("items").EnumerateArray().Select(ReadItem).Select(item =>
            decorations.Remove(item.Id, out var decoration) ? ApplyOfflineDecoration(item, decoration) : item).ToArray());
        if (decorations.Count != 0) throw new InvalidDataException("An offline manor decoration has no original catalog row.");
        Quests = Array.AsReadOnly(root.GetProperty("quests").EnumerateArray().Select(ReadQuest).ToArray());
        GiftPool = Array.AsReadOnly(Items.Where(item => item.IsLeleGift).OrderBy(item => item.Level).ThenBy(item => item.Id).ToArray());
        YaliFoodGifts = Array.AsReadOnly(Items.Where(item => item.IsYaliFoodGift).ToArray());
        items = Items.ToFrozenDictionary(item => item.Id);
        quests = Quests.ToFrozenDictionary(quest => quest.Id);
        experienceThresholds = root.GetProperty("experienceThresholds").EnumerateArray().Select(x => x.GetInt32()).ToArray();
    }

    private static CatalogItem ApplyOfflineDecoration(CatalogItem original, JsonElement row)
    {
        int price = row.GetProperty("coins").GetInt32();
        int size = row.TryGetProperty("size", out var sizeValue) ? sizeValue.GetInt32() : 1;
        string name = row.TryGetProperty("name", out var nameValue) ? nameValue.GetString()! : original.Name;
        string description = row.GetProperty("description").GetString()!;
        if (original.Type is not (4 or 14) || original.ShopType != 0 || original.HasPrice ||
            price <= 0 || size <= 0 || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(description))
            throw new InvalidDataException($"Invalid offline manor decoration {original.Id}.");

        int shelf = original.Type == 4 ? 1 : 4;
        var fields = new Dictionary<string, string>(original.Fields, StringComparer.Ordinal)
        {
            ["shop_type"] = "2",
            ["shop_sub_type"] = shelf.ToString(CultureInfo.InvariantCulture),
            ["cost_gold"] = price.ToString(CultureInfo.InvariantCulture),
            ["length_x"] = size.ToString(CultureInfo.InvariantCulture),
            ["length_y"] = size.ToString(CultureInfo.InvariantCulture),
            ["store_able"] = "1",
            ["destroyable"] = "1"
        };
        return original with
        {
            Name = name,
            Description = "单机原创｜" + description,
            ShopType = 2,
            ShopSubType = shelf,
            CostGold = price,
            SizeX = size,
            SizeY = size,
            Fields = fields.ToFrozenDictionary(StringComparer.Ordinal),
            IsOfflineDecoration = true
        };
    }

    private static CatalogItem ReadItem(JsonElement row)
    {
        int N(string key) => row.GetProperty(key).GetInt32();
        string S(string key) => row.GetProperty(key).GetString() ?? "";
        return new(N("id"), S("name"), S("description"), N("type"), N("level"), N("shopType"), N("shopSubType"),
            N("costGold"), N("costVipGold"), N("buildSeconds"), N("wiltSeconds"), N("rewardGold"), N("rewardExperience"),
            N("sizeX"), N("sizeY"), row.GetProperty("fields").EnumerateObject()
                .ToFrozenDictionary(field => field.Name, field => field.Value.GetString() ?? ""))
                { FirstOrderQuest = row.TryGetProperty("firstOrderQuest", out var order) ? order.GetInt32() : 0 };
    }

    private static CatalogQuest ReadQuest(JsonElement row)
    {
        int N(string key) => row.GetProperty(key).GetInt32();
        var requirements = row.GetProperty("requirements").EnumerateObject().ToArray();
        string action = "";
        int[] ids = [];
        int quantity = 0;
        if (requirements.Length == 1)
        {
            string[] parts = (requirements[0].Value.GetString() ?? "").Split('/');
            if (parts.Length == 2 && int.TryParse(parts[1], out quantity))
            {
                action = requirements[0].Name;
                ids = parts[0].Split(';').Select(x => int.TryParse(x, out int id) ? id : -1).ToArray();
            }
        }
        else if (requirements.Length == 0 && row.GetProperty("fields").TryGetProperty("cli_step", out _))
        {
            // QuestData.initWithDict maps individual client-script quests to an operation.
            action = N("id") switch
            {
                9 => "lele_gift", 11 => "friend_ranking", 12 => "edit_mode", 353 => "silt_visit",
                278 or 308 or 322 or 342 => "island_visit", _ => ""
            };
            if (action.Length > 0) quantity = 1;
        }
        return new(N("id"), row.GetProperty("title").GetString() ?? "", N("takeLevel"), N("story"), N("experience"),
            N("bonusCurrency"), action, Array.AsReadOnly(ids), quantity)
        {
            IsAutomatic = row.GetProperty("fields").GetProperty("is_active").GetString() == "1"
        };
    }
}
