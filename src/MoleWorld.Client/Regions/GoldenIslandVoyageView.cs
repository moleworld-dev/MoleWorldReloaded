using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private int cargoPage;
    private IEnumerable<KeyValuePair<int,int>> Cargo => game.State.Souvenirs.Where(p=>p.Value>0).OrderBy(p=>p.Key);

    private void DrawShip(DrawingContext g, Rect view)
    {
        double now=ShipClock();
        float t=0;
        bool returning=false;
        var state=game.State;
        if (state.SailReady!=0 && now<state.SailReady)
        {
            // updateShipPos (0x3639C0) advances for 120 ticks at 24 Hz.
            if (now<state.SailStart+5) t=(float)Math.Pow(Math.Clamp((now-state.SailStart)/5,0,1),2);
            else if (now>=state.SailReady-5) { returning=true; t=(float)Math.Pow((state.SailReady-now)/5,2); }
            else return;
        }
        float x=510-1500*t-camera.X,y=1155+750*t-camera.Y;
        if (x < view.X - 400 || x > view.X + view.Width + 400 || y < view.Y || y > view.Y + view.Height + 450) return;
        ShipAnimation().Draw(g,state.ShipReady ? 0 : 1,animation,x,y,1,returning);
    }

    private List<LedgerCommand> VoyageButtons(long now)
    {
        var commands=new List<LedgerCommand>();
        void Add(int x,int y,int w,int h,string label,Action act,bool selected=false) =>
            commands.Add(new(new(x,y,w,h),label,act,selected));
        {
            int pages=Math.Max(1,(Cargo.Count()+5)/6);
            Add(108,237,147,38,"返回航线",LocateShip);
            Add(620,237,124,38,"上一页",()=>cargoPage=(cargoPage+pages-1)%pages);
            Add(761,237,128,38,"下一页",()=>cargoPage=(cargoPage+1)%pages);
            int i=0;
            foreach (var pair in Cargo.Skip((cargoPage%pages)*6).Take(6))
            {
                var item=game.Decor(pair.Key);
                int pos=i++;
                Add(109+(pos%2)*400,359+pos/2*79,126,34,"摆放船货",()=>
                {
                    game.ChooseDecor(item);
                    if (game.PendingDecor!=null || game.Planting) ledgerOpen=false;
                    if (item.Kind==36 && game.NearestWaterSite(item) is {} site)
                    {
                        follow=false;
                        CenterOn(site.Center);
                    }
                });
            }
        }
        return commands;
    }

    private void DrawVoyagePage(DrawingContext g,ManorHud hud,long now)
    {
        {
            var stock=Cargo.ToArray();
            int pages=Math.Max(1,(stock.Length+5)/6);
            hud.Text(g,content.Format($"船货仓库　{cargoPage%pages+1}/{pages}"),302,238,20,ManorHud.Ink);
            var s=game.State;
            if (s.LastSailingCrew>0)
            {
                var rewards=game.Pool(s.LastSailingMap,s.LastSailingCrew).Rewards;
                string[] units=["摩尔豆","经验","人气","贝壳"];
                var amounts=rewards.Where(r=>r.Id is >=701 and <=704 && s.LastCargo.Contains(r.Id))
                    .Select(r=>$"{units[r.Id-701]} +{r.Count}").ToList();
                int objects=s.LastCargo.Count(id=>id>704);
                if (objects>0) amounts.Add(content.Format($"实物 {objects} 件"));
                hud.Text(g,"最近卸货　"+string.Join("　",amounts),109,283,16,ManorHud.Ink);
            }
            if (stock.Length==0) hud.Text(g,"返航卸货后，可在这里查看和摆放带回的物件。",109,329,19,ManorHud.Ink);
            int i=0;
            foreach (var pair in stock.Skip(cargoPage%pages*6).Take(6))
            {
                var d=game.Decor(pair.Key);
                int x=109+i%2*400,y=324+i/2*79;
                hud.Text(g,$"{d.Name}　×{pair.Value}",x,y,18,ManorHud.Ink);
                var pic=content.Picture(d.Art);
                float ratio=66f/Math.Max(pic.Width,pic.Height);
                g.DrawImage(pic,x+267,y,(int)(pic.Width*ratio),(int)(pic.Height*ratio));
                i++;
            }
        }
    }
}
