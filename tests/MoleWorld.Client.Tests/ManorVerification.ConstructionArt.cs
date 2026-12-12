using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyConstructionArt()
    {
        FundWaterTower();
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        using var pictures=new ManorContent(Resources);
        var map=ManorScene.Load(pictures.Data("Manor_home"));
        var catalog=pictures.Catalog;
        using var source=JsonDocument.Parse(pictures.Data("Manor_shop_art"));
        var stages=source.RootElement.GetProperty("construction");
        ArtRegion original(string key)=>CatalogArt.Parse(stages.GetProperty(key));
        foreach (int field in new[]{1001,2001,1010})
            Require(catalog.Worksite(ManorCatalog.Default.FindItem(field)!,0)==catalog.World(field),"farms keep their parcel art");
        foreach (int crossing in new[]{15001,15002,15003,15004,15005,15006,16001})
        {
            var item=ManorCatalog.Default.FindItem(crossing)!;
            var frame=CatalogArt.Parse(source.RootElement.GetProperty("items").GetProperty(crossing.ToString())
                .GetProperty("variants").GetProperty("0"));
            Require(catalog.Worksite(item,0)==frame && catalog.Worksite(item,99)==frame && frame!=catalog.World(crossing),
                $"crossing {crossing} uses its own original unfinished frame");
        }
        var small=ManorCatalog.Default.Items.First(i=>i.Type==14 && i.BuildSeconds>0);
        Require(catalog.Worksite(small,0)==original("2_1") && catalog.Worksite(small,99)==original("2_1"),"two-stage goods keep the small scaffold");
        const int house=5002;
        Tap(new(946,711)); SelectStoreItem(house); Tap(new(266,683));
        Require(InManor && Game.SelectedConstructionId==house,"bought the original blue house through the shop");
        var site=FindVisibleBuildSite();
        PlaceOnMap(site);
        for (int frame=0; frame<250 && (!Game.ResidenceWorkers.TryGetValue(site,out var builder) ||
            builder.Route.Count==0 || testTime.ToUnixTimeMilliseconds()<builder.ArrivesAt); frame++)
        {
            testTime=testTime.AddMilliseconds(100);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            yield return true;
        }
        var work=Game.GetConstructionQuote(site,CurrentTime) ?? throw new InvalidOperationException("missing residence construction");
        var start=DateTimeOffset.FromUnixTimeMilliseconds(work.StartedAtMs);
        foreach (var (phase,ms,suffix) in new[]{("3_1",work.DurationSeconds*500L-1,"before-half"),("3_2",work.DurationSeconds*500L,"at-half")})
        {
            testTime=start.AddMilliseconds(ms);
            base.OnUpdate(TimeSpan.FromSeconds(.02));
            yield return true;
            var region=original(phase);
            var foot=ToScreen(site);
            int left=(int)MathF.Round(foot.X-region.Source.Width*.5f);
            int top=(int)MathF.Round(foot.Y+map.TileHeight*.5f-region.Source.Height);
            // The worker and hammer can cover the lower right of the site. The upper left
            // contains the scaffold itself and still distinguishes its frame and exact anchor.
            var sample=region.Source;
            sample.Width/=2;
            sample.Height=sample.Height*2/3;
            MatchScreenArt(Capture("residence-"+suffix),region.Id,left,top,5,sample);
        }
        Console.WriteLine($"Home {house} at {site}, duration {work.DurationSeconds}s: original 3_1 at midpoint minus 1ms, original 3_2 at midpoint. Seven original crossing frames, three soil beds and two-stage decor checked.");
    }
}
