using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private void DrawShipWindow(DrawingContext g, ManorHud hud)
    {
        LoadShipFrames();
        g.PushState();
        g.SetColorizeImages(false);
        if (InShipRewards) DrawReturnedCargo(g, hud);
        else if (dockWindow == DockWindow.Details)
        {
            BeginSidePanel(g, 604);
            ShipSprite(g,"cropstoreback",605,384);
            ShipSprite(g,"cropinfoback",808,169);
            var cream = new Color(255,255,204);
            CenterShipLabel(g,hud,shipStrings["name"],808,33,IpadUi.UiFontSize,cream);
            ShipAnimation().Draw(g,game.State.ShipReady ? 0 : 1,animation,772,291,.6f,false);
            ShipSprite(g,"buttonclose1",964,49);
            if (game.State.ShipReady) DrawShipRoutes(g,hud);
            else
            {
                ShipSprite(g,"buildinginfoback",817,496);
                hud.Wrap(g,shipStrings["description"],new(696,451,243,91),IpadUi.UiFontSize-2,cream);
                if (game.State.RepairReady == 0) ShipSprite(g,"button_fix_ship",685,679);
                else DrawShipRepairClock(g,hud);
            }
            g.PopState();
        }
        shipDialog?.Draw(g,hud,content);
        g.PopState();
    }

    private static void CenterShipLabel(DrawingContext g, ManorHud hud, string text, int x, int y, int size, Color color)
    {
        hud.Text(g,text,x-hud.TextWidth(text,size)/2f,y-hud.LineHeight(size)/2f,size,color);
    }

    private void DrawShipRepairClock(DrawingContext g, ManorHud hud)
    {
        long now=Now(), remaining=Math.Clamp(game.State.RepairReady-now,0,18000);
        int percent=(int)((18000-remaining)*100/18000);
        ShipSprite(g,"progressbarback",812,370);
        var fill=shipFrames["progressbariPad"];
        int w=fill.Width*percent/100;
        if(w>0)g.DrawImage(content.Picture("IslandShipAtlas"),new Rect(696,361,w,fill.Height),new(fill.X,fill.Y,w,fill.Height));
        ShipSprite(g,"croptimeback",820,412);
        string time=shipStrings["TIME_LEFT"].Replace("%d小时",content.Format($"{remaining/3600}小时"))
            .Replace("%d分",content.Format($"{remaining%3600/60}分")).Replace("%d秒",content.Format($"{remaining%60}秒"));
        hud.Text(g,time,722,412-hud.LineHeight(IpadUi.UiFontSize)/2f,IpadUi.UiFontSize,Color.White);
        hud.Text(g,$"{percent}%",932,370-hud.LineHeight(IpadUi.UiFontSize)/2f,IpadUi.UiFontSize,Color.White);
        ShipSprite(g,"buttonusemoney1",685,679);
        CenterShipLabel(g,hud,game.RepairSpeedCost(now).ToString(),666,695,IpadUi.UiFontSize+2,new Color(255,0,0));
    }

    private static readonly string[] ShipRouteLabels=["discover_treeOcean","discover_sandGarden","discover_volCano","unlock_map"];
    private void DrawShipRoutes(DrawingContext g, ManorHud hud)
    {
        for (int i=0;i<4;i++)
        {
            int x=702+74*i, y=452+61*i;
            ShipSprite(g,"mole_frame",x,363);
            if (i<shipCrew) ShipSprite(g,"mole_big",x,363);
            bool active=i<game.Voyages.Maps.Length && game.ChartReady(game.Voyages.Maps[i]);
            bool chosen=i<game.Voyages.Maps.Length && shipMap==game.Voyages.Maps[i].Id;
            int opacity=active ? 255 : 100;
            float scale=chosen ? .9f : 1;
            ShipSprite(g,chosen ? "discover_select_map" : "buttonBackground",808,y,scale,opacity);
            ShipSprite(g,ShipRouteLabels[i],808,y,scale,opacity);
        }
        ShipSprite(g,"minus",640,363,1,shipMap==0 ? 100 : 255);
        ShipSprite(g,"add",990,363,1,shipMap==0 ? 100 : 255);
        var fare=shipMap==0 || shipCrew==0 ? null : game.Pool(shipMap,shipCrew);
        ShipSprite(g,fare?.Shells>0 ? "vipgold" : "gold",808,418);
        CenterShipLabel(g,hud,(fare?.Shells>0 ? fare.Shells : fare?.Coins ?? 0).ToString(),848,418,IpadUi.UiFontSize,new Color(102,0,0));
        ShipSprite(g,"discover_buttonExplore",732,713);
        ShipSprite(g,"buttonshop1",867,713);
    }

    private static Rect ShipCurrencyBounds(int slot) => new(306+slot%4*129,297+slot/4*130,110,60);

    private void DrawReturnedCargo(DrawingContext g, ManorHud hud)
    {
        DrawIslandRewardBoard(g,hud,cargoCards,id=>game.ReturnedGift(id)?.Count ?? 0,
            (id,r)=>DrawRewardImage(g,content.Picture(game.Decor(id).Art),r));
    }

    private static void DrawRewardImage(DrawingContext g,Image image,Rect r)
    {
        float scale=Math.Min(1,Math.Min((float)r.Width/image.Width,(float)r.Height/image.Height));
        int w=(int)Math.Round(image.Width*scale),h=(int)Math.Round(image.Height*scale);
        g.DrawImage(image,r.X+(r.Width-w)/2,r.Y+(r.Height-h)/2,w,h);
    }

    private void DrawIslandRewardBoard(DrawingContext g,ManorHud hud,int[] cards,Func<int,int> unclaimed,Action<int,Rect> drawObject)
    {
        LoadShipFrames();
        ManorHud.ShadeViewport(g, new Color(20, 20, 20, 200));
        ShipSprite(g,"cafe_rewardsBoard",512,384);
        ShipSprite(g,"discover_getItem",512,248);
        ShipSprite(g,"buttonclose1",778,236);
        for(int i=0;i<cards.Length;i++)
        {
            int id=cards[i],count=unclaimed(id);
            if(count<=0) continue;
            if(id is >=701 and <=704)
            {
                string key=id switch {701=>"gold",702=>"xp",703=>"star",_=>"vipgold"};
                var r=ShipCurrencyBounds(i);
                var frame=shipFrames[key];
                ShipSprite(g,key,r.X+frame.Width/2,r.Y+r.Height-frame.Height/2);
                hud.Text(g,$"X {count}",r.X-16,r.Y+r.Height+20-hud.LineHeight(IpadUi.UiFontSize)/2f,IpadUi.UiFontSize,Color.White);
            }
            else drawObject(id,ShipCardBounds(i));
        }
    }
}
