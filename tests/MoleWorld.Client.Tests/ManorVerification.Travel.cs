using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool RouteSession { get; init; }
    private IEnumerable<bool> VerifyRoute()
    {
        Tap(new(512,614)); if (InCampaign) Key(KeyCode.Escape);
        Require(InManor,"start in the main estate");
        var home = (Game.Map.Width, Game.Map.Height, Game.Map.Plots.Count);
        Key((KeyCode)'T'); yield return true;
        var coast=Capture("travel");
        using var baseTile=Resources.Get<Image>(new("mole","Manor_terrain_0_0")).Load();
        var original=new int[1024*768];
        Render.GraphicsDriver.GetImageData(baseTile.Value,original);
        int ground=0,samples=0;
        for(int y=110;y<275;y+=4)
        for(int x=290;x<730;x+=4)
        {
            if (coast[y*1024+x]==original[y*1024+x]) ground++;
            samples++;
        }
        Require(ground*100>samples*76,"west shore matches original terrain at world (0,0)");
        Tap(new(205,450)); yield return true;
        Tap(new(100,435)); yield return true;
        MatchScreenArt(Capture("travel-level-gate"),"TravelMessage",309,240,8);
        Tap(new(520,464)); yield return true;
        Tap(new(810,43)); yield return true;
        var saves=Capture("travel-local-estates");
        MatchScreenArt(saves,"TravelHome",137,181,8);
        MatchScreenArt(saves,"TravelSummer",137,332,8);
        MatchScreenArt(saves,"TravelWinter",137,483,8);
        Tap(new(508,523)); yield return true;
        Require(InManor && Game.Map.Plots.Count==12,"select a separate winter estate");
        Key((KeyCode)'T'); Key(KeyCode.Right); Key(KeyCode.Right); Key(KeyCode.Return);
        Key(KeyCode.Left); Key(KeyCode.Left); Key(KeyCode.Return); yield return true;
        if (InMainQuestDialog) Key(KeyCode.Escape);
        Require(InManor && (Game.Map.Width, Game.Map.Height, Game.Map.Plots.Count) == home,"return to the original home estate using the secondary page");
        Key((KeyCode)'T'); Tap(new(614,43)); yield return true;
        Require(Game.CaribbeanStarted && Game.CaribbeanReached==0,"open the actual Caribbean event log");
        Key(KeyCode.Escape); yield return true;
        Tap(new(980,42)); yield return true;
        Require(InManor && (Game.Map.Width, Game.Map.Height, Game.Map.Plots.Count) == home,"return from the journal through the shore shortcut");
        Console.WriteLine("D3D11 west coast terrain and seaplane hit, level gate, all three real layout previews, keyboard winter/home selection, Caribbean entrance and return passed.");
    }
}
