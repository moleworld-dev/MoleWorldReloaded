namespace MoleWorld.Simulation;

public readonly record struct ManorReminder(string Id, DateTimeOffset Due, string Text, Tile? CropTile = null)
{
    public string ActionText => Id == "crop-mature" ? "现在就去" : "查看";
}

public sealed partial class FarmGame
{
    // The game chooses the earliest event first. Disabling that event does not promote a later one.
    public IReadOnlyList<ManorReminder> PlanReminders(DateTimeOffset now, byte mask)
    {
        long gameNow = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        long mature = long.MaxValue, wither = long.MaxValue;
        Tile matureTile = default, witherTile = default;
        // Save() writes the rows in this order. Equal timestamps keep the first field across reloads.
        foreach (var (tile, crop) in crops.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X))
        {
            var stage = StageAt(tile, gameNow);
            if (stage == CropStage.Withered) continue;
            var seed = Item(crop.PlantId);
            long cropStart = FieldGrowthStart(tile,crop);
            if (cropStart>gameNow) continue; // A state-3 field has no running crop timer.
            long ready = cropStart + seed.BuildSeconds * 1000L;
            if (stage != CropStage.Mature && ready > gameNow && ready < mature)
            {
                mature = ready;
                matureTile = tile;
            }
            long warning = ready + (seed.WiltSeconds - 30L) * 1000;
            if (seed.WiltSeconds > 0 && warning < wither)
            {
                wither = warning;
                witherTile = tile;
            }
        }

        long returns = workStarted is long start && ActiveQuest is { Action: "req_work" } job
            ? start + job.Quantity * 1000L : 0;
        if (returns <= gameNow)
            returns = events[(int)ManorEvent.Whale].WorkEnd; // TimeQuest, separate from VipQuest and daily jobs.
        if (returns <= gameNow) returns = long.MaxValue;

        var result = new List<ManorReminder>(2);
        long due = Math.Min(mature, Math.Min(wither, returns));
        if (due > gameNow && ValidTime(due))
        {
            var at = DateTimeOffset.FromUnixTimeMilliseconds(due);
            if (due == mature)
            {
                if ((mask & 2) != 0)
                    result.Add(new("crop-mature", at, FormatMessage($"你种植的{Item(crops[matureTile].PlantId).Name}已经成熟了！快去享受收获的乐趣吧！不要错过时机，让辛苦种植的作物烂在地里哦～"), matureTile));
            }
            else if (due == wither)
            {
                if ((mask & 4) != 0)
                    result.Add(new("crop-wither", at, FormatMessage($"你种植的{Item(crops[witherTile].PlantId).Name}要枯萎了哦！快去抢收吧！不要错过时机，让辛苦种植的作物烂在地里哦～"), witherTile));
            }
            else if ((mask & 8) != 0)
                result.Add(new("resident-return", at, "派出的摩尔完成任务回来了哦!"));
        }

        var utcNow = now.ToUniversalTime();
        if (utcNow <= DateTimeOffset.MaxValue.AddDays(-7))
            result.Add(new("seven-day-return", utcNow.AddDays(7), "菩提大伯和梅森都很想你，快去看看他们吧！"));
        return result;
    }
}
