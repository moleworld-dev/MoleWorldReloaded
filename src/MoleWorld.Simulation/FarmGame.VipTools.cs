namespace MoleWorld.Simulation;

public enum VipTool
{
    HarvestFlowers,
    HarvestFruit,
    GainAllOutput,
    AccelerateCrops,
    AccelerateBuildings,
    AccelerateFlowers
}

public enum VipToolResult { Applied, Locked, NoTargets, InsufficientFunds, QuoteChanged, Busy }

public readonly struct VipToolQuote
{
    internal VipToolQuote(VipTool tool, int requiredTier, IReadOnlyList<VipToolTarget> targets, int shells)
    {
        Tool = tool;
        RequiredTier = requiredTier;
        TargetList = targets;
        Shells = shells;
    }

    public VipTool Tool { get; }
    public int RequiredTier { get; }
    public int Targets => TargetList?.Count ?? 0;
    public int Coins => 0;
    public int Shells { get; }
    internal IReadOnlyList<VipToolTarget>? TargetList { get; }
}

internal sealed record VipToolTarget(Tile Site, int ObjectId, int Shells = 0, int PetKey = 0, ConstructionQuote? Construction = null);

public sealed partial class FarmGame
{
    // WrapperManager schedules each tool independently at 1/24 s. The tick after the
    // final target clears the busy flag. Round absolute tick times to avoid drift.
    private sealed class VipBatch(long started, IReadOnlyList<VipToolTarget> targets)
    {
        public readonly long Started = started;
        public readonly IReadOnlyList<VipToolTarget> Targets = targets;
        public int Next;
    }

    private readonly Dictionary<VipTool, VipBatch> vipBatches = [];
    private static long VipDelay(int ordinal) => (ordinal * 1000L + 23) / 24;
    public bool IsVipToolBusy(VipTool tool) => vipBatches.ContainsKey(tool);

    public int VipTier => Math.Min(6, Level / 5);

    public static int VipToolTier(VipTool tool) => tool switch
    {
        VipTool.HarvestFlowers or VipTool.HarvestFruit => 2,
        VipTool.GainAllOutput or VipTool.AccelerateCrops or VipTool.AccelerateBuildings => 3,
        VipTool.AccelerateFlowers => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };

    public VipToolQuote GetVipToolQuote(VipTool tool, DateTimeOffset now)
    {
        int tier = VipToolTier(tool);
        if (VipTier < tier) return new(tool, tier, [], 0);
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        var targets = VipToolTargets(tool, DateTimeOffset.FromUnixTimeMilliseconds(time)).ToArray();
        int shells = targets.Aggregate(0, (total, target) => AddReward(total, target.Shells));
        return new(tool, tier, targets, shells);
    }

    public VipToolResult UseVipTool(VipToolQuote quote, DateTimeOffset now)
    {
        Observe(now);
        if (IsVipToolBusy(quote.Tool)) return VipToolResult.Busy;
        now = DateTimeOffset.FromUnixTimeMilliseconds(lastTime);
        var current = GetVipToolQuote(quote.Tool, now);
        if (VipTier < current.RequiredTier) return VipToolResult.Locked;
        if (current.Targets == 0) return VipToolResult.NoTargets;
        if (current.Shells > quote.Shells || !SameVipToolTargets(quote.TargetList, current.TargetList!))
            return VipToolResult.QuoteChanged;
        if (BonusCurrency < quote.Shells) return VipToolResult.InsufficientFunds;
        // Charge the approved quote once. Reserve every paid target before the first
        // save, then reveal each one 500 ms after its own scheduled quickCrop/quickBuild.
        BonusCurrency -= quote.Shells;
        var batch = new VipBatch(lastTime, current.TargetList!);
        vipBatches.Add(quote.Tool, batch);
        if (quote.Shells > 0)
        {
            while (batch.Next < batch.Targets.Count)
            {
                var target = batch.Targets[batch.Next++];
                long delay = VipDelay(batch.Next);
                if (target.Construction is {} construction) StartQuickConstruction(construction, delay);
                else RipenCrop(target.Site, delay);
            }
        }
        return VipToolResult.Applied;
    }

    private void AdvanceVipTools()
    {
        if (vipBatches.Count == 0) return;
        foreach (var (tool, batch) in vipBatches.ToArray())
        {
            long elapsed = lastTime - batch.Started;
            while (batch.Next < batch.Targets.Count && elapsed >= VipDelay(batch.Next + 1))
            {
                var target = batch.Targets[batch.Next++];
                // A player can collect, store or move a pending target while the panel is closed.
                // Never let a late harvest tap plant on an empty bed or claim a replacement.
                if (target.PetKey > 0) ClaimReadyPetGift(target.PetKey);
                else if (tool == VipTool.GainAllOutput)
                {
                    if (GetStructureId(target.Site) == target.ObjectId &&
                        IsProductionReady(target.Site, DateTimeOffset.FromUnixTimeMilliseconds(lastTime)))
                        CollectProduction(target.Site);
                }
                else if (GetPlantId(target.Site) == target.ObjectId && StageAt(target.Site, lastTime) == CropStage.Mature)
                    Interact(target.Site, target.ObjectId, batch: true);
            }
            if (elapsed >= VipDelay(batch.Targets.Count + 1)) vipBatches.Remove(tool);
        }
    }

    private static bool SameVipToolTargets(IReadOnlyList<VipToolTarget>? before, IReadOnlyList<VipToolTarget> current)
    {
        if (before == null || before.Count != current.Count) return false;
        for (int i = 0; i < current.Count; i++)
        {
            VipToolTarget prior = before[i], live = current[i];
            if (prior.Site != live.Site || prior.ObjectId != live.ObjectId || prior.PetKey != live.PetKey ||
                live.Construction is {} ongoing && (prior.Construction is not {} expected || !expected.SameJob(ongoing)))
                return false;
        }
        return true;
    }

    private IEnumerable<VipToolTarget> VipToolTargets(VipTool tool, DateTimeOffset now)
    {
        long time = now.ToUnixTimeMilliseconds();
        if (tool == VipTool.GainAllOutput)
        {
            // oneKeyGainAllOutput collects ready animal flags and eligible SpacialObject output.
            foreach (var pet in activePets.OrderBy(pet => pet.Key))
                if (PetGiftReady(pet.Key, now)) yield return new(default, pet.Id, PetKey: pet.Key);
            foreach (var site in ranchCollection.Keys.OrderBy(site => site.Y).ThenBy(site => site.X))
            {
                int id = GetStructureId(site);
                if (id is not (>= 17101 and <= 17104 or 17110 or >= 14953 and <= 14955 or 14502 or 14505 or
                    32068 or 14971 or 14972 or 14977) && IsSpacialProducer(Item(id)) && IsProductionReady(site, now))
                    yield return new(site, id);
            }
            yield break;
        }
        if (tool == VipTool.AccelerateBuildings)
        {
            foreach (var site in building.Keys.OrderBy(site => site.Y).ThenBy(site => site.X))
            {
                int id = GetStructureId(site);
                if ((UsesBuildingWorker(id) || IsCrossing(id)) && ConstructionProgress(site, time, batch: true) is { Shells: > 0 } quote)
                    yield return new(site, id, quote.Shells, Construction: quote);
            }
            yield break;
        }

        int soil = tool switch
        {
            VipTool.HarvestFlowers or VipTool.AccelerateFlowers => 2001,
            VipTool.HarvestFruit => NurseryId,
            _ => LandId
        };
        bool harvest = tool is VipTool.HarvestFlowers or VipTool.HarvestFruit;
        foreach (var site in crops.Keys.OrderBy(site => 2 * site.Y - (site.X & 1)).ThenBy(site => site.X))
        {
            if (GetStructureId(site) != soil) continue;
            if (harvest)
            {
                if (StageAt(site, time) == CropStage.Mature) yield return new(site, GetPlantId(site));
            }
            else if (CropAccelerationPrice(site, time, batch: true, out int shells)) yield return new(site, GetPlantId(site), shells);
        }
    }
}
