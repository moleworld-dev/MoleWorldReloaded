using MoleWorld.Client;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool FruitPlaySession { get; init; }
    internal override int? FruitRoundSeed => FruitPlaySession || ArcadeQuestBadgesSession ? 135738 : null;

    private IEnumerable<bool> VerifyFruitPlay()
    {
        // The retail combo label shrinks to one logical pixel in its last visible frame.
        using (var tinyLabel = Fonts.Create(1))
            Require(tinyLabel.StringWidth("连击 2") >= 0, "one-pixel combo fade is a valid WindEngine size");
        var shopTile=new Tile(94,9);
        using var content=new ManorContent(Resources);
        var scene=ManorScene.Load(content.Data("Manor_home"));
        var fixture=FarmGame.CreateEstate(scene.Map,CurrentTime,[new(shopTile,6001,0,0,0)]);
        Require(fixture.BeginFishing() && fixture.CompleteFishing(1,13000) && fixture.Level>=7,"prepare original game room and gates");
        Storage!.UserData.Write("manor/home.bin",fixture.Save());
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tap(ToScreen(shopTile));
        yield return true;
        if (ActiveFruitRound == null)
        {
            Capture("fruit-play-building-entry");
            Tap(new(854,657));
            yield return true;
        }
        Require(ActiveFruitRound is {} && !InManor,"the built 6001 game room opens cut fruit");
        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([KeyCode.Right])));
        base.OnUpdate(TimeSpan.FromSeconds(1.0/60));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
        Key(KeyCode.Return);
        var game=ActiveFruitRound!;
        Require(game.HasPlayed && game.StageNumber==2,"start the unlocked retail stage 2 from selection");
        List<int> sounds=[];
        game.Sound+=sounds.Add;
        var representative=game.Targets.Select(target=>target.At.X).ToArray();
        Require(representative.Length is 1 or 3,"retail stage 2 emits one throw or a group of 3");
        bool playing=false, combo=false, bomb=false, missed=false, halves=false;
        void Mouse(Vector2 p,bool down)
        {
            var scale=Render.ScreenScales;
            var point=new InputPoint(scale.TransX+p.X*scale.ScaleRatioX,scale.TransY+p.Y*scale.ScaleRatioY);
            Input.Dispatch(InputEvent.Mouse(new(point,down ? InputButtonState.Pressed : InputButtonState.Released,InputButtonState.Released,0)));
        }
        for(int step=0;step<1400 && !game.IsResult;step++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.04));
            var targets=game.Targets.Where(t=>t.At.Y is >100 and <620).ToArray();
            if (targets.Length==0) continue;
            if(!playing)
            {
                // A stationary press/release must not count as a cut.
                Tap(targets[0].At);
                Require(game.HitCount==0,"tapping without a moved sample leaves fruit whole");
                yield return true; Capture("fruit-play-flight"); playing=true;
                Mouse(new(170,162),true);
                for(int x=190;x<=730;x+=20) Mouse(new(x,155+20*MathF.Sin(x/90f)),true);
                yield return true; Capture("fruit-play-blade");
                Mouse(new(730,155),false);
            }
            foreach(var target in targets)
            {
                if(game.IsResult) break;
                if(target.Kind==8 && (!combo || bomb)) continue;
                if(target.Kind!=8 && game.HitCount>=6 && combo && !missed && bomb) continue;
                int count=game.HitCount;
                double seconds=game.SecondsLeft;
                Mouse(target.At-new Vector2(83,14),true);
                Mouse(target.At-new Vector2(48,6),true);
                Mouse(target.At,true);
                Mouse(target.At+new Vector2(57,7),true);
                if(target.Kind==8 && !bomb && sounds.Contains(50))
                {
                    Require(game.SecondsLeft<=seconds-4.99,"bomb removes five seconds");
                    yield return true; Capture("fruit-play-bomb"); bomb=true;
                }
                if(target.Kind!=8 && !combo && game.HitCount>=5 && sounds.Any(id=>id is 53 or 54 or 55))
                {
                    Require(game.SecondsLeft>=seconds+1.95,"fifth uninterrupted hit adds two seconds");
                    yield return true; Capture("fruit-play-combo"); combo=true;
                }
                Mouse(target.At+new Vector2(57,7),false);
                if(!halves && target.Kind!=8 && game.HitCount>count)
                {
                    base.OnUpdate(TimeSpan.FromSeconds(.2));
                    yield return true; Capture("fruit-play-halves"); halves=true;
                }
            }
            if(game.MissCount>0 && sounds.Contains(51)) missed=true;
            if(playing && combo && bomb && missed && halves && game.HitCount>=6) break;
        }
        Require(playing && combo && bomb && missed && halves,$"sampled cuts, halves, five hit combo, bomb and miss (hits={game.HitCount},sfx={string.Join(',',sounds.Distinct())})");
        int coins=Game.Coins, xp=Game.Experience;
        for(int i=0;i<11;i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        yield return true; Capture("fruit-play-earned-star");
        for(int i=0;i<2000 && !game.IsResult;i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(game.IsResult && game.CompletedRound && game.ClearedStage==2 && sounds.Contains(64) && sounds.Contains(65) &&
            game.RewardCoins==0 && game.RewardXp==(int)(game.HitCount*1.5f),
            "stage two awards floor(hits x 1.5) XP and zero coins after time expires");
        yield return true; Capture("fruit-play-finished");
        Key(KeyCode.Return);
        yield return true;
        Require(InManor && Game.Experience==xp+game.RewardXp && Game.Coins==coins,"original building settles one round");
        Console.WriteLine($"Original 6001 entry, original flight and right-side timer, single-sample hit, animated halves, sounds, +2 streak, -5 bomb, miss and one settlement verified. Hits={game.HitCount}, XP={game.RewardXp}.");
    }
}
