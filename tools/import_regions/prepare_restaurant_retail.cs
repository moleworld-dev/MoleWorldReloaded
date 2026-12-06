#:property AssemblyName=MoleWorld.Client.Tests
#:property JsonSerializerIsReflectionEnabledByDefault=false
#:project ../../src/MoleWorld.Client/MoleWorld.Client.csproj

using System.Text.Json;
using MoleWorld.Client.Regions;

if (args.Length != 2) throw new ArgumentException("Expected GoldenIslandMap.json and a new output directory.");
var map = JsonSerializer.Deserialize(File.ReadAllBytes(args[0]), IslandJson.Default.IslandMap)!;
var output = Path.GetFullPath(args[1]);
if (Directory.Exists(output)) throw new IOException("Use a new fixture directory.");
Directory.CreateDirectory(output);

// Let an island earn the upgrade prerequisites using its public economy, without touching
// the restaurant. The subsequent retail player uses its real wall clock for every action.
long start = DateTimeOffset.UtcNow.AddDays(-8).ToUnixTimeSeconds();
long now = start;
var game = new GoldenIslandGame(map, null, clock: () => now);
game.Hire(now);
now = game.State.HireReady;
game.AdvanceTimers(now);
var fruit = game.State.Shops.Single();
int sales = 0;
while (game.State.Popularity < game.HousePopularityRequired)
{
    game.Trade(fruit,now);
    if (fruit.Product != 30204 || fruit.SaleReady != now + 300) throw new Exception("Starter watermelon shipment did not start.");
    now = fruit.SaleReady;
    game.Trade(fruit,now);
    if (fruit.SaleReady != 0 || ++sales > 2000) throw new Exception("Starter stall could not earn the level-two requirement.");
}
int exchanges = 0;
while (game.State.Potatoes < 24)
{
    int previous = game.State.Potatoes;
    game.ExchangeShell();
    if (game.State.Potatoes != previous + 1) throw new Exception("Insufficient earned island coins for acceleration.");
    exchanges++;
}
if (game.State.HasCollected || game.State.HouseLevel != 1 || game.State.HouseUpgradeReady != 0 ||
    game.State.Coins < game.NextHouse!.Coins || game.State.Story != null ||
    game.State.MedalDates.ContainsKey(2) || now >= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
    throw new Exception("Fixture must keep the first collection, level-two medal and upgrade available.");
File.WriteAllText(Path.Combine(output,"golden-island.json"),game.ExportSave());
if (!game.CollectHouse(now) || !game.UpgradeHouse(now)) throw new Exception("The earned island could not start its first upgrade.");
now=game.State.HouseUpgradeReady;
game.AdvanceTimers(now);
if (game.State.HouseLevel!=2 || !game.State.MedalDates.ContainsKey(2) || game.State.HouseReady>=DateTimeOffset.UtcNow.ToUnixTimeSeconds())
    throw new Exception("Independent mature level-two house fixture is not ready.");
File.WriteAllText(Path.Combine(output,"level-two-ready.json"),game.ExportSave());
string provenance = $"Virtual UTC {start} through {now}. One six-hour hire, {sales} five-minute watermelon sales, " +
    $"{exchanges} exchanges of 1000 island coins for one shell. golden-island.json retains the first collection and first upgrade. " +
    $"A separate level-two-ready.json then collects once, starts a real 24-hour upgrade, and waits for its deadline.";
File.WriteAllText(Path.Combine(output,"earned.txt"),provenance + Environment.NewLine);
Console.WriteLine(provenance);
