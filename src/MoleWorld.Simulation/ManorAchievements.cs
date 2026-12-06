using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed record ManorAchievement(int Id, int Type, string Name, string Description, int Experience,
    int Gold, int Shells, int Threshold, IReadOnlyList<(int Item, int Count)> Requirements);

public static class ManorAchievements
{
    public static IReadOnlyList<ManorAchievement> All { get; } = Load();
    internal static readonly Dictionary<(int Type, int Item), int> CounterLimits = All
        .Where(a => a.Type is 128 or 512 or 1024)
        .SelectMany(a => a.Requirements.Select(r => (Key: (a.Type, r.Item), r.Count)))
        .GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.Max(r => r.Count));

    private static IReadOnlyList<ManorAchievement> Load()
    {
        using var stream = typeof(ManorAchievements).Assembly.GetManifestResourceStream("MoleWorld.ManorAchievements.json")!;
        using var doc = JsonDocument.Parse(stream);
        var medals = new List<ManorAchievement>();
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            int Number(string key) => row.GetProperty(key).GetInt32();
            var requirements = row.GetProperty("items").EnumerateArray()
                .Select(pair => (pair[0].GetInt32(), pair[1].GetInt32())).ToArray();
            medals.Add(new(Number("id"), Number("type"), row.GetProperty("name").GetString()!,
                row.GetProperty("description").GetString()!, Number("experience"), Number("gold"), Number("shells"),
                Number("threshold"), Array.AsReadOnly(requirements)));
        }
        return medals.AsReadOnly();
    }
}
