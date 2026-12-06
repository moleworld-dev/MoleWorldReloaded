#:property AssemblyName=MoleWorld.Client.Tests
#:property JsonSerializerIsReflectionEnabledByDefault=false
#:project ../../src/MoleWorld.Client/MoleWorld.Client.csproj

using System.Text.Json;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;

var map = JsonSerializer.Deserialize(File.ReadAllBytes(args.FirstOrDefault() ??
    "assets/regions/golden-island/GoldenIslandMap.json"), IslandJson.Default.IslandMap)!;
long now = 1_800_000_000;
GoldenIslandGame Open(string? save = null) => new(map, save, clock: () => now);
static void Check(bool pass, string name)
{
    if (!pass) throw new InvalidOperationException(name);
}
var game = Open();
float[] expectedRates = [1.03f, 1.05f, 1.08f, 1.12f, 1.15f, 1.18f];
var rates = map.Economy.ClubOutput!;
Check(rates.Length == expectedRates.Length && rates.All(r => r.Gold == expectedRates[r.Level-1] && r.Xp == expectedRates[r.Level-1]),
    "Bundled 250_1.dat coin and XP rates, tiers 1–6");
var thresholds = new[] { 0, 160_000, 560_000, 1_360_000, 2_960_000, 6_560_000 };
int[] prices = [0, 2_000, 4_000, 6_000, 10_000, 16_000];
int[] gold = [1_000, 2_000, 4_000, 6_000, 10_000, 18_000];
int[] xp = [2_000, 4_000, 6_000, 8_000, 12_000, 15_000];
int[] staff = [16, 21, 30, 45, 66, 80];
for (int i = 0; i < gold.Length; i++)
{
    int level = i + 1;
    int coins = game.State.Coins, experience = game.State.Experience;
    Check(game.House.Level == level && game.House.Workers == staff[i] && game.House.Cooldown == 43_200,
        $"Level {level} completed row");
    Check(game.IsHouseRewardReady(now), "Gift available");
    Check(game.CollectHouse(now, out int paidCoins, out int paidXp) && !game.CollectHouse(now), $"Pay level {level} once");
    int firstQuestXp = i == 0 ? map.Rules.FirstQuestXp : 0;
    Check(game.House.Gold == gold[i] && game.House.Xp == xp[i] && paidCoins == (int)(gold[i] * 1.08f) &&
        paidXp == (int)(xp[i] * 1.08f) && game.State.Coins == coins + paidCoins && game.State.Experience == experience + paidXp + firstQuestXp &&
        game.State.HouseReady == now + 43_200 && !game.IsHouseRewardReady(now + 43_199), $"Level {level} actual collection");
    Console.WriteLine($"L{level} base {gold[i]}/{xp[i]}, VIP3 paid +{paidCoins} coins/+{paidXp} XP; cap {staff[i]}");
    if (i == gold.Length - 1) break;
    var next = game.NextHouse!;
    int threshold = thresholds[i + 1];
    int segment = threshold - thresholds[i];
    Check(next.Level == level + 1 && next.Coins == prices[i + 1] && next.Seconds == 86_400 &&
        next.Popularity == segment && next.SpeedupShells == 24 && game.HousePopularityRequired == threshold,
        $"Target table L{level + 1}");
    game.State.Popularity = threshold - 1;
    game.State.Coins = next.Coins;
    Check(game.HousePopularityProgress == segment - 1 && !game.UpgradeHouse(now) &&
        game.State.Coins == next.Coins && game.State.HouseUpgradeReady == 0, "One popularity short");
    game.State.Popularity++;
    game.State.Coins--;
    Check(!game.UpgradeHouse(now) && game.State.HouseUpgradeReady == 0, "One coin short");
    game.State.Coins++;
    Check(game.HousePopularityProgress == segment && game.UpgradeHouse(now), "Exact total threshold");
    long due = now + 86_400;
    Check(game.State.HouseUpgradeReady == due && game.State.Coins == 0 && game.State.Popularity == threshold &&
        !game.UpgradeHouse(now) && !game.CollectHouse(now + 1), "One charge, no harvest during construction");
    game = Open(game.ExportSave());
    Check(game.State.HouseLevel == level && game.State.HouseUpgradeReady == due && game.State.Coins == 0, "In-flight reload");
    foreach (var (seconds, quote) in new[] { (86_400,24), (43_201,13), (43_200,12), (3_601,2), (3_600,1), (1,1), (0,0) })
        Check(game.HouseSpeedupCost(due - seconds) == quote, "Remaining quote at " + seconds);

    var medal = map.Economy.Achievements!.Single(a => a.Type == 2 && a.Amounts[0] == level + 1);
    int paid = 0;
    if (level % 2 != 0)
    {
        now = due - 3_601;
        game.State.Potatoes = 1;
        Check(!game.SpeedUpHouse(now, due) && game.State.Potatoes == 1 && game.State.HouseUpgradeReady == due, "Insufficient shells");
        game.State.Potatoes = 24;
        Check(!game.SpeedUpHouse(now, due + 1) && game.State.Potatoes == 24, "Stale confirmation");
        now++;
        Check(game.SpeedUpHouse(now, due), "Confirmed current lower price");
        paid = 1;
    }
    else
    {
        now = due;
        game.State.Potatoes = 24;
        Check(!game.SpeedUpHouse(now, due), "Natural completion never charges an expired speed quote");
    }
    Check(game.House.Level == level + 1 && game.State.HouseUpgradeReady == 0 && game.State.HouseReady == now + 43_200 &&
        game.State.Potatoes == 24 - paid + medal.Shells && game.State.Coins == medal.Gold &&
        !game.SpeedUpHouse(now, due), "One completed level, medal and debit");
    string settled = game.ExportSave();
    game = Open(settled);
    Check(game.ExportSave() == settled, "Completed save reload is inert");
    Console.WriteLine($"L{level}->{level + 1}: total {threshold}, segment {segment}, price {next.Coins}, acceleration {paid}, medal {medal.Id}");
    now = game.State.HouseReady;
}
Check(game.NextHouse == null && !game.UpgradeHouse(now) && game.HousePopularityRequired == thresholds[^1], "Maximum level");

// Reuse the actual old IslandSave shape: level, absolute upgrade/harvest timestamps and total popularity.
// Paid levels obtained under the old, smaller threshold are retained with their original wallet.
var legacy = Open(game.ExportSave());
legacy.State.HouseLevel = 3;
legacy.State.Popularity = 400_000;
legacy.State.Coins = 80_000;
legacy.State.Potatoes = 5;
legacy.State.HouseReady = now + 43_200;
legacy = Open(legacy.ExportSave());
Check(legacy.House.Level == 3 && legacy.HousePopularityProgress == 0 && legacy.HousePopularityRequired == 1_360_000 &&
    !legacy.UpgradeHouse(now) && legacy.State.Coins == 80_000 && legacy.State.Popularity == 400_000, "Grandfathered level");
legacy.State.Popularity = 800_000;
legacy.State.HouseUpgradeReady = now + 86_400;
legacy = Open(legacy.ExportSave());
Check(legacy.House.Level == 3 && legacy.State.HouseUpgradeReady == now + 86_400, "Grandfathered already-paid construction");
now += 86_400;
legacy = Open(legacy.ExportSave());
Check(legacy.House.Level == 4 && legacy.State.HouseUpgradeReady == 0 && legacy.State.Popularity == 800_000 &&
    legacy.State.Coins == 80_000 && legacy.State.Potatoes == 5 && legacy.HousePopularityProgress == 0, "Legacy completion without repayment");
Check(Open(legacy.ExportSave()).ExportSave() == legacy.ExportSave(), "Repeated legacy load");

var timing = Open();
timing.CollectHouse(now);
timing.State.Popularity = thresholds[1];
now += 1_800;
Check(timing.UpgradeHouse(now), "Partial cooldown at start");
long completion = timing.State.HouseUpgradeReady;
now = completion;
timing = Open(timing.ExportSave());
Check(timing.State.HouseReady == completion + 1_800 && !timing.IsHouseRewardReady(now), "Original production timestamp after natural completion");
now = completion + 1_800;
Check(timing.CollectHouse(now) && !timing.CollectHouse(now), "Pay higher-level income exactly at reconstructed timestamp");
now += 3 * 86_400;
timing.State.Popularity = thresholds[2];
Check(timing.UpgradeHouse(now), "Start with a long-overdue unclaimed gift");
now = timing.State.HouseUpgradeReady;
timing = Open(timing.ExportSave());
Check(timing.State.HouseReady == now + 43_200, "A future output anchor resets to the current clock");
now -= 600;
timing.AdvanceTimers(now);
Check(timing.State.HouseReady == now + 43_200 && !timing.CollectHouse(now), "Clock rollback resets a single gift interval");

var member = Open();
member.State.Experience = 15_000_000;
int[] manorLevels = [18,20,25,30,35];
int[] memberCoins = [1080,1120,1150,1180,1180];
int[] memberXp = [2160,2240,2300,2360,2360];
for (int i = 0; i < manorLevels.Length; i++)
{
    int low = 0, minimumXp = int.MaxValue;
    while (low < minimumXp)
    {
        int mid = low + (minimumXp - low) / 2;
        if (ManorCatalog.Default.LevelAt(mid) < manorLevels[i]) low = mid + 1;
        else minimumXp = mid;
    }
    member = new(map, member.ExportSave(), minimumXp, () => now);
    int before = member.State.Experience;
    Check(member.CollectHouse(now, out int paidCoins, out int paidXp) && paidCoins == memberCoins[i] && paidXp == memberXp[i] &&
        member.State.Experience == before + paidXp + (i == 0 ? map.Rules.FirstQuestXp : 0), "Mainland membership on return");
    Check(!member.CollectHouse(now, out paidCoins, out paidXp) && paidCoins == 0 && paidXp == 0, "No stale animation payout");
    Console.WriteLine($"Mainland {manorLevels[i]}, paid {memberCoins[i]}/{memberXp[i]}; high island XP does not raise membership");
    now = member.State.HouseReady;
}
Console.WriteLine("PASS: six payout rows, five cumulative gates, all quote boundaries, natural and paid completion, prior saves and exact gift timers.");
