using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2=System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandGame
{
    // NewGameManager.addCoffeeBarOnMap initially uses tileAtLine:20 atColumn:-9.
    internal static IslandTile CafeSite => new(37,20);
}

internal sealed partial class GoldenIslandView
{
    private enum CafeWindow { None, List, Gifts }
    private CafeWindow cafeWindow;
    private ResidentMessageBox? cafeNotice;
    private bool cafeNew, cafeKeyboard;
    private int cafeFocus, cafeQuest;
    private int[] cafeCards=[];
    private readonly Dictionary<string,Rect> cafeFrames=[];
    private readonly Dictionary<string,string> cafeStrings=[];
    private readonly Dictionary<int,string> cafeStories=[];
    internal bool InCafe => cafeWindow!=CafeWindow.None || cafeNotice!=null;
    internal bool InCafeRewards => cafeWindow==CafeWindow.Gifts;
    private static readonly Rect CafeList = new(112,148,799,540);
    private readonly ManorListScroll cafeList = new(new(0, CafeList.Y, ManorApp.Width, CafeList.Height), 90, CafeList);
    private ManorListScroll? ActiveCafeList => cafeWindow == CafeWindow.List && cafeNotice == null ? cafeList : null;
    private Rect CafeHouse => new((int)game.CurrentCafeSite.Center.X-100,(int)game.CurrentCafeSite.Center.Y+15-190,200,190);
    private float CafeDepth=>game.CurrentCafeSite.Center.Y-30;
    private int[] CafeRows => game.Voyages.Cafe.Where(c=>game.CafePhase(c.Id)>0).Select(c=>c.Id).ToArray();

    private void LoadCafe()
    {
        if (cafeFrames.Count!=0) return;
        using var json=JsonDocument.Parse(content.Data("IslandCafeArt"));
        foreach(var row in json.RootElement.GetProperty("frames").EnumerateObject())
        {
            var f=row.Value;
            cafeFrames.Add(row.Name,new(f[0].GetInt32(),f[1].GetInt32(),f[2].GetInt32(),f[3].GetInt32()));
        }
        foreach(var row in json.RootElement.GetProperty("strings").EnumerateObject())
            cafeStrings.Add(row.Name,row.Value.GetString()!);
        foreach(var row in json.RootElement.GetProperty("lines").EnumerateObject())
            cafeStories.Add(int.Parse(row.Name),row.Value.GetString()!);
        LoadShipFrames();
    }

    private void LocateIslandCafe()
    {
        ledgerOpen=false;
        LoadCafe();
        if(game.State.Expansion<3)
        {
            // Prior builds allowed these commissions before the west coast was accessible.
            if(game.State.CafeJobs.Count>0 || CafeRows.Any(id=>game.CafePhase(id)==3)) OpenCafe();
            else cafeNotice=ResidentMessageBox.Notice("扩充第三块黄金岛土地后，可前往海岸上的咖啡馆。");
            return;
        }
        follow=false;
        CenterOn(game.CurrentCafeSite.Center, .6f);
    }

    internal Vector2 CafeHousePoint() => new Vector2(CafeHouse.X+100-(int)camera.X,CafeHouse.Y+130-(int)camera.Y);
    internal Rect CafeFlagBounds()
    {
        // AlarmFlag.initWithObjectTarget:selector:frame:contentSize: anchors its bottom at 70% of the cafe's height.
        return new((int)Math.Round(CafeHouse.X+100-camera.X)-39,(int)Math.Round(CafeHouse.Y+190-190*.7-camera.Y)-82,79,82);
    }

    private bool TapCafeFlag(Vector2 click)
    {
        if(game.State.Expansion<3 || !ManorHud.Inside(CafeFlagBounds(),click)) return false;
        OpenCafe();return true;
    }

    private bool TapCafeBuilding(Vector2 point, IslandObject? front)
    {
        if(game.State.Expansion<3 || !ManorHud.Inside(CafeHouse,point) || front?.Depth>CafeDepth) return false;
        OpenCafe();return true;
    }

    private void OpenCafe()
    {
        game.Cancel();
        follow=false;
        game.AdvanceTimers(Now());
        LoadCafe();
        playUi(32031);
        int rowCount = CafeRows.Length;
        if(rowCount==0) { cafeNotice=ResidentMessageBox.Notice(cafeStrings["NOT_HAVE_CAFE_QUEST"]);return; }
        cafeNew=!game.State.CafeBookSeen;
        game.State.CafeBookSeen=true;
        cafeWindow=CafeWindow.List;
        cafeList.SetContentLength(rowCount * 150);
        cafeList.ScrollTo(0);
        cafeFocus=0;cafeKeyboard=false;
    }

    private void CloseCafe()
    {
        cafeWindow=CafeWindow.None;cafeNotice=null;cafeCards=[];cafeQuest=0;
        playUi(38);
    }

    private static Rect CafeRowButton(int rowY,bool reward) => new(reward ? 754 : 792,rowY+93,reward ? 157 : 119,57);

    private void CafeAction(int id)
    {
        int phase=game.CafePhase(id);
        if(phase==1)
        {
            if(game.AcceptCafe(id,Now())) return;
            var text=game.Voyages.Cafe.Count(c=>game.CafePhase(c.Id) is 2 or 3)>=3
                ? cafeStrings["CAFE_QEUST_LIST_FULL_HINT"] : cafeStrings["MOLE_SHORTAGE_HINT"];
            cafeNotice=ResidentMessageBox.Notice(text);
        }
        else if(phase==3)
        {
            // NewRewardsLayer first lays out placeable items, then currency menus in their original order.
            cafeQuest=id;
            cafeCards=game.CafeRemainingGifts(id).OrderBy(r=>r is >=701 and <=704 ? 1 : 0).ToArray();
            if(cafeCards.Length==0)return;
            cafeWindow=CafeWindow.Gifts;
        }
    }

    private void TakeCafeGift(int reward)
    {
        if(!game.ClaimCafeGift(cafeQuest,reward,Now()))return;
        if(reward>704 || game.CafeRemainingGifts(cafeQuest).Count==0) CloseCafe();
    }

    private void AddCafeControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(cafeNotice, _ => cafeNotice = null, add)) return;
        if (InCafeRewards)
        {
            add(Around(778, 236, 69, 69), "关闭奖励", CloseCafe);
            for (int i = 0; i < cafeCards.Length; i++)
            {
                int reward = cafeCards[i];
                add(reward is >= 701 and <= 704 ? ShipCurrencyBounds(i) : ShipCardBounds(i), "领取咖啡馆奖励", () => TakeCafeGift(reward));
            }
        }
        else add(new(919, 20, 69, 69), "关闭咖啡馆", CloseCafe);
    }

    private void TapCafe(Vector2 p)
    {
        if (cafeNotice != null || InCafeRewards) return;
        cafeKeyboard=false;
        if(!ManorHud.Inside(CafeList,p))return;
        p.Y += cafeList.Offset;
        int row = (int)((p.Y - CafeList.Y) / 150);
        var values=CafeRows;
        if(row<0 || row>=values.Length)return;
        int id=values[row];
        if(ManorHud.Inside(CafeRowButton(CafeList.Y+row*150,game.CafePhase(id)==3),p)) CafeAction(id);
    }

    internal bool CafeKey(KeyCode key)
    {
        if(!InCafe)return false;
        if(cafeNotice!=null) { if(cafeNotice.Key(key)!=null)cafeNotice=null;return true; }
        if(key is KeyCode.Escape or KeyCode.Back) {CloseCafe();return true;}
        if(InCafeRewards)
        {
            if(key is KeyCode.Return or KeyCode.Space && game.CafeRemainingGifts(cafeQuest).FirstOrDefault() is >0 and var reward)
                TakeCafeGift(reward);
            return true;
        }
        var rows=CafeRows;
        if(rows.Length==0){ CloseCafe();return true; }
        cafeFocus=Math.Clamp(cafeFocus,0,rows.Length-1);
        if(key is KeyCode.Up or KeyCode.Down)
        {
            cafeKeyboard=true;
            cafeFocus=Math.Clamp(cafeFocus+(key==KeyCode.Up ? -1 : 1),0,rows.Length-1);
            cafeList.Reveal(cafeFocus * 150, (cafeFocus + 1) * 150);
        }
        else if(key is KeyCode.Space or KeyCode.Return) CafeAction(rows[cafeFocus]);
        return true;
    }

    private void DrawCafeFlag(DrawingContext g, Rect view)
    {
        if(game.State.Expansion<3)return;
        var r=CafeFlagBounds();
        if (!r.Intersects(view)) return;
        LoadCafe();
        g.SetColorizeImages(false);
        ShipSprite(g,"finishalarm",r.X+39,r.Y+41);
        string flag=CafeRows.Length>0 ? "cafe_quest_yes" : "cafe_quest_no";
        var f=cafeFrames[flag];
        int w=(int)Math.Round(f.Width*41f/f.Height);
        CafeFrame(g,flag,new(r.X+(79-w)/2,r.Y+8,w,41));
    }

    private void CafeFrame(DrawingContext g,string key,Rect dest) =>
        g.DrawImage(content.Picture("IslandCafeAtlas"),dest,cafeFrames[key]);

    private void CafeFrame(DrawingContext g,string key,int left,int top)
    {
        var f=cafeFrames[key];CafeFrame(g,key,new(left,top,f.Width,f.Height));
    }

    private void DrawCafe(DrawingContext g, ManorHud hud)
    {
        LoadCafe();
        g.PushState();g.SetColorizeImages(false);
        if(InCafeRewards)
        {
            var remaining=game.CafeRemainingGifts(cafeQuest);
            DrawIslandRewardBoard(g,hud,cafeCards,id=>remaining.Contains(id)?game.CafeRewardCount(cafeQuest,id):0,
                (id,r)=>
                {
                    string key=id.ToString();
                    var f=cafeFrames[key];float scale=Math.Min(1,Math.Min((float)r.Width/f.Width,(float)r.Height/f.Height));
                    int w=(int)Math.Round(f.Width*scale),h=(int)Math.Round(f.Height*scale);
                    CafeFrame(g,key,new(r.X+(r.Width-w)/2,r.Y+(r.Height-h)/2,w,h));
                });
        }
        else if(cafeWindow==CafeWindow.List)
        {
            ManorHud.ShadeViewport(g, new Color(20, 20, 20, 200));
            CafeFrame(g,"cafeBackCenter",new(0,149,1024,548));
            CafeFrame(g,"cafeBackTop",1,0);
            CafeFrame(g,"cafeBackButtom",new(1,692,1023,80));
            CafeFrame(g,"cafe_shopTitle",406,25);
            ShipSprite(g,"buttonclose1",954,54);
            var rows=CafeRows;
            cafeList.SetContentLength(rows.Length * 150);
            cafeList.Draw(g, graphics => DrawCafeRows(graphics, hud, rows));
        }
        cafeNotice?.Draw(g,hud,content);
        g.PopState();
    }

    private void DrawCafeRows(DrawingContext g, ManorHud hud, int[] rows)
    {
        float offset = cafeList.Offset;
        for (int i = (int)(offset / 150); i < rows.Length; i++)
        {
            int top = CafeList.Y + 150 * i;
            if (top - offset >= CafeList.Y + CafeList.Height) break;
            DrawCafeRow(g, hud, game.Cafe(rows[i]), top, cafeKeyboard && i == cafeFocus);
        }
    }

    private void DrawCafeRow(DrawingContext g,ManorHud hud,CafeContract q,int top,bool focused)
    {
        int phase=game.CafePhase(q.Id);
        var dark=new Color(102,0,0);
        CafeFrame(g,"discount_line",new(12,top,1000,3));
        if(cafeNew)CafeFrame(g,"cafe_questNew",97,top+15);
        string[] lines=cafeStories[q.Id].Split('/',2);
        if(lines.Length==2)
        {
            hud.Wrap(g,lines[0],new(172,top+9,480,36),20,dark);
            hud.Wrap(g,lines[1],new(172,top+43,480,48),20,dark);
        }
        else hud.Wrap(g,lines[0],new(172,top+18,480,48),20,dark);
        hud.Wrap(g,q.Tip,new(172,top+116,480,36),16,dark);
        hud.Text(g,cafeStrings["ACHIEVEMENT_REWARD"],671-hud.TextWidth(cafeStrings["ACHIEVEMENT_REWARD"],22),top+108,22,dark);
        CafeFrame(g,"redpacket",692,top+77);
        if(phase==2)
        {
            var job=game.State.CafeJobs.FirstOrDefault(j=>j.Id==q.Id);
            if(job!=null)
            {
                long seconds=Math.Max(0,job.Due-Now());
                string progress=q.Kind=="work" ? content.Format($"剩余{seconds/3600}小时{seconds%3600/60}分{seconds%60}秒") : $"{job.Progress} / {q.Count}";
                hud.Text(g,progress,172,top+81,16,dark);
            }
        }
        if(phase is 2 or 3)
        {
            string seal=phase==2?"cafe_questDoing":"cafe_questDone";
            var f=cafeFrames[seal];CafeFrame(g,seal,512-f.Width/2,top+105-f.Height/2);
        }
        string button=phase==1 ? "cafe_takeQuest" : phase==2 ? "cafe_recieveQuest" : "cafe_getReward";
        var rect=CafeRowButton(top,phase==3);
        CafeFrame(g,button,rect.X,rect.Y);
        if(focused){ g.SetColor(ManorHud.Brown);g.DrawRect(rect.X-2,rect.Y-2,rect.Width+4,rect.Height+4); }
    }
}
