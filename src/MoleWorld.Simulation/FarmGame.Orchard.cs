using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int NurseryId = 1010, CandyHouseId = 6013;
    private bool candyGiftReceived, candyGuideComplete;
    private readonly Dictionary<int, int> candies = [];
    private readonly Dictionary<Tile, CandyDrop> candyDrops = [];
    public IReadOnlyDictionary<Tile, CandyDrop> CandyDrops => candyDrops;
    public int CandyCount(int id) => candies.GetValueOrDefault(id);
    public bool CandyGuideComplete => candyGuideComplete;
    public bool CandyGiftReceived => candyGiftReceived;
    private sealed record CandyRecipe(int Low, int High, (int Id, int Weight)[] Chances);
    private static readonly CandyRecipe[] candyRecipes = LoadCandyRecipes();
    private static readonly int[] fruitScores = [10, 20, 30, 40, 24, 60];

    private static CandyRecipe[] LoadCandyRecipes()
    {
        using var source = typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.CandyRecipes.json")!;
        using var json = JsonDocument.Parse(source);
        return json.RootElement.EnumerateArray().Select(row => new CandyRecipe(row[0].GetInt32(), row[1].GetInt32(),
            row[2].EnumerateArray().Select(option => (option[0].GetInt32(), option[1].GetInt32())).ToArray())).ToArray();
    }

    public bool EnterCandyHouse()
    {
        if (OwnedCount(CandyHouseId) == 0) return false;
        if (candyGiftReceived) return true;
        foreach (int id in new[] {1101, 1102, 1105})
            produce[id] = AddReward(produce.GetValueOrDefault(id), 5);
        candyGiftReceived = true;
        Revision++;
        Status = "艾比送了香蕉、菠萝和雪梨，各 5 个";
        return true;
    }

    public int MixCandy(IReadOnlyList<int> fruits) => MixCandy(fruits, Random.Shared);

    public int MixCandy(IReadOnlyList<int> fruits, Random random)
    {
        if (OwnedCount(CandyHouseId) == 0 || !candyGiftReceived || fruits.Count is < 2 or > 6 ||
            fruits.Distinct().Count() != fruits.Count ||
            fruits.Any(id => id is < 1101 or > 1106 || produce.GetValueOrDefault(id) < 5)) return 0;
        if (!candyGuideComplete && !(fruits.Count == 2 && fruits.Contains(1101) && fruits.Contains(1102)))
        {
            Status = "第一次制糖，使用香蕉和菠萝各 5 个";
            return 0;
        }
        int coins = fruits.Count(id => Item(id).CostGold > 0);
        int premium = fruits.Count(id => Item(id).CostVipGold > 0);
        float baseScore = fruits.Sum(id => fruitScores[id - 1101]);
        float score = baseScore + (float)(baseScore * (premium * .2 + coins * .1 - .1));
        var rule = candyRecipes.FirstOrDefault(r => score >= r.Low && score <= r.High);
        if (rule == null) return 0;
        int candy = 1201;
        if (candyGuideComplete)
        {
            int draw = random.Next(100);
            foreach (var choice in rule.Chances)
            {
                candy = choice.Id;
                draw -= choice.Weight;
                if (draw <= 0) break;
            }
        }
        foreach (int id in fruits)
        {
            if (produce[id] == 5) produce.Remove(id);
            else produce[id] -= 5;
        }
        candies[candy] = AddReward(CandyCount(candy), 1);
        candyGuideComplete = true;
        CountAchievement(512, candy);
        Revision++;
        Status = FormatMessage($"做好了{Item(candy).Name}，可以带去喂居民");
        return candy;
    }

    private void WriteOrchard(BinaryWriter writer)
    {
        writer.Write(candyGiftReceived);
        writer.Write(candyGuideComplete);
        writer.Write(candies.Count);
        foreach (var (id, quantity) in candies.OrderBy(pair => pair.Key))
        {
            writer.Write(id); writer.Write(quantity);
        }
        writer.Write(candyDrops.Count);
        foreach (var (tile, drop) in candyDrops.OrderBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X))
        {
            writer.Write(tile.X); writer.Write(tile.Y); writer.Write(drop.Id);
            writer.Write(drop.DroppedAt); writer.Write(drop.EatsAt); writer.Write(drop.Eaten);
        }
    }

    private bool ReadOrchard(BinaryReader reader, long timestamp)
    {
        byte gift = reader.ReadByte(), guide = reader.ReadByte();
        if (gift > 1 || guide > gift) return false;
        candyGiftReceived = gift != 0;
        candyGuideComplete = guide != 0;
        int count = reader.ReadInt32();
        if (count is < 0 or > 8) return false;
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32(), quantity = reader.ReadInt32();
            if (id is < 1201 or > 1208 || quantity <= 0 || !candies.TryAdd(id, quantity)) return false;
        }
        int drops = reader.ReadInt32();
        if (drops < 0 || drops > Map.Width * Map.Height || drops * 29L > reader.BaseStream.Length - reader.BaseStream.Position) return false;
        for (int i = 0; i < drops; i++)
        {
            Tile tile = new(reader.ReadInt32(), reader.ReadInt32());
            int id = reader.ReadInt32();
            long placed = reader.ReadInt64(), eats = reader.ReadInt64();
            byte eaten = reader.ReadByte();
            if (!Map.Contains(tile) || id is < 1201 or > 1208 || !ValidTime(placed) || !ValidTime(eats) ||
                placed > timestamp || eats < placed || eaten > 1 || eaten == 1 && eats > timestamp ||
                !candyDrops.TryAdd(tile, new(id, placed, eats, eaten != 0))) return false;
        }
        return true;
    }
}
