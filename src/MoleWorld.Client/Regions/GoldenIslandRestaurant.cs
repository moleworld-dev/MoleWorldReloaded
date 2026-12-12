using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private readonly Dictionary<string,Rect> restaurantFrames=[];
    private readonly Dictionary<string,string> restaurantStrings=[];
    private enum HousePrompt { Upgrade, Speed, Exchange, NeedCurrency }
    private HousePrompt housePrompt;
    private ResidentMessageBox? houseDialog;
    private long houseQuoteDeadline;
    private int houseQuoteLevel;
    private static readonly Rect HouseUpgradeButton=new(781,661,132,76), HouseSpeedButton=new(710,647,132,104),
        HouseShopButton=new(872,647,132,104), HouseCloseButton=new(945,10,69,69);
    internal bool InRestaurant { get; private set; }
    private IslandObject RestaurantObject => game.Buildings.First(o=>o.Id==30002);
    private bool HouseCanUpgrade => game.NextHouse!=null && game.State.HouseUpgradeReady==0 &&
                                    game.State.Popularity>=game.HousePopularityRequired;

    private void LoadRestaurantArt()
    {
        if(restaurantFrames.Count!=0)return;
        using var doc=JsonDocument.Parse(content.Data("IslandRestaurantArt"));
        foreach(var entry in doc.RootElement.GetProperty("frames").EnumerateObject())
        {
            var v=entry.Value;
            restaurantFrames.Add(entry.Name,new(v[0].GetInt32(),v[1].GetInt32(),v[2].GetInt32(),v[3].GetInt32()));
        }
        foreach(var entry in doc.RootElement.GetProperty("strings").EnumerateObject())
            restaurantStrings.Add(entry.Name,entry.Value.GetString()!);
    }

    private void RestaurantSprite(DrawingContext g,string frame,int x,int y,float scale=1,bool flip=false)
    {
        LoadRestaurantArt();
        var src=restaurantFrames[frame];
        int w=(int)Math.Round(src.Width*scale),h=(int)Math.Round(src.Height*scale);
        g.DrawImageMirror(content.Picture("IslandRestaurantAtlas"),new Rect(x-w/2,y-h/2,w,h),src,flip);
    }

    internal Vector2 HouseScreenPoint()
    {
        var obj=RestaurantObject;
        return new Vector2(obj.Left+obj.Width*.5f,obj.Top+obj.Height*.62f)-camera;
    }

    internal Rect HouseFlagBounds()
    {
        var obj=RestaurantObject;
        var icon=content.Picture(game.IsHouseRewardReady(Now())?"HudExperience":"ProductionFlag");
        double bounce=3*(1-Math.Abs(animation%.8/.4-1));
        int x=(int)Math.Round(obj.Left+obj.Width*.5f-camera.X);
        int y=(int)Math.Round(obj.Top+25-camera.Y-bounce);
        return new(x-icon.Width/2,y-icon.Height,icon.Width,icon.Height);
    }

    private void DrawRestaurantFlag(DrawingContext g,long now)
    {
        bool reward=game.IsHouseRewardReady(now);
        if(!reward && !HouseCanUpgrade)return;
        var bounds=HouseFlagBounds();
        g.DrawImage(content.Picture(reward?"HudExperience":"ProductionFlag"),bounds.X,bounds.Y);
        if(!reward)RestaurantSprite(g,"hammer",bounds.X+bounds.Width/2,bounds.Y+(int)(bounds.Height*.4f));
    }

    private bool TapHouseFlag(Vector2 point,long now)
    {
        bool reward=game.IsHouseRewardReady(now);
        if((!reward && !HouseCanUpgrade) || !ManorHud.Inside(HouseFlagBounds(),point))return false;
        if(reward) TryTakeHouseOutput(now);
        else OpenRestaurant(now);
        return true;
    }

    private void OpenRestaurant(long now)
    {
        game.Cancel();game.AdvanceTimers(now);
        TryTakeHouseOutput(now);
        InRestaurant=true;houseDialog=null;
    }

    private void TryTakeHouseOutput(long now)
    {
        if(!game.IsHouseRewardReady(now) || !game.CollectHouse(now,out int coins,out int xp))return;
        playUi(99);PlayHouseOutput(RestaurantObject,coins,xp);
    }


    private void CloseRestaurant()
    {
        InRestaurant=false;houseDialog=null;playUi(38);
    }

    private void DrawRestaurant(DrawingContext g,ManorHud hud)
    {
        LoadRestaurantArt();LoadShopArt();
        var next=game.NextHouse;
        int level=game.State.HouseLevel;
        long now=Now(),remaining=Math.Max(0,game.State.HouseUpgradeReady-now);
        bool busy=remaining>0 && next!=null;
        int progress=next==null ? 100 : busy ? (int)Math.Clamp(100*(next.Seconds-remaining)/Math.Max(1,next.Seconds),0,100)
            : (int)Math.Clamp(100L*game.HousePopularityProgress/Math.Max(1,next.Popularity),0,100);
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"),683,0);
        ShopSprite(g,"frame1",854,251);ShopSprite(g,"tiile",854,88);
        ShopLabel(g,hud,RestaurantObject.Name,854,88,ShopCream);
        RestaurantSprite(g,"house"+level,854,281);
        if(level<=4)ShopSprite(g,"lv"+level,954,166);
        else RestaurantSprite(g,"lv"+level,954,166);
        var bar=content.Picture("FieldBar");var fill=content.Picture("FieldProgress");
        g.DrawImage(bar,727,460-bar.Height/2);
        int pixels=fill.Width*progress/100;
        if(pixels>0)g.DrawImage(fill,new Rect(727,460-fill.Height/2,pixels,fill.Height),new Rect(0,0,pixels,fill.Height));
        if(!busy)ShopSprite(g,"star",713,460);
        ShopLabel(g,hud,progress+"%",965,460,new Color(102,0,0),17,false);
        if(busy)
        {
            ShopPicture(g,"FieldTimer",854,484);
            string time=restaurantStrings["TIME_LEFT"].Replace("%d小时",content.Format($"{remaining/3600}小时"))
                .Replace("%d分",content.Format($"{remaining%3600/60}分")).Replace("%d秒",content.Format($"{remaining%60}秒"));
            ShopLabel(g,hud,time,854,484,ShopCream,20);
            ShopSprite(g,"buttonusemoney1",776,699);ShopSprite(g,"buttonshop1",938,699);
            ShopLabel(g,hud,game.HouseSpeedupCost(now).ToString(),755,716,new Color(255,0,0),22);
        }
        else if(HouseCanUpgrade)
        {
            ShopSprite(g,"upgrade",847,699);
            ShopLabel(g,hud,next!.Coins.ToString(),880,699,ShopBrown,17);
        }
        RestaurantSprite(g,"word_frame2",854,583,1.3f);
        string text=restaurantStrings[next==null?"INFOLABEL_MAXLEVEL_RESTRA":busy?"INFOLABEL_UPGRAD_SHOP":
            HouseCanUpgrade?"INFOLABEL_UPGRADE_RESTRA":"INFOLABEL_NO_UPGRADE_RESTRA"];
        hud.Wrap(g,text,new(735,544,238,86),19,ShopCream);
        g.DrawImage(content.Picture("FieldClose"),HouseCloseButton.X,HouseCloseButton.Y);
        g.PopState();
        houseDialog?.Draw(g,hud,content);
    }

    private void OpenHouseQuote(HousePrompt action)
    {
        LoadRestaurantArt();
        long now=Now();
        houseQuoteDeadline=game.State.HouseUpgradeReady;houseQuoteLevel=game.State.HouseLevel;
        bool speed=action==HousePrompt.Speed;
        int price=speed?game.HouseSpeedupCost(now):game.NextHouse?.Coins??0;
        bool enough=(speed?game.State.Potatoes:game.State.Coins)>=price;
        housePrompt=enough?action:HousePrompt.NeedCurrency;
        string key=speed ? (enough?"USE_VIPGOLD_CONTENT":"NO_VIPGOLD_CONTENT")
                         : (enough?"USE_GOLD_UPGRADE_RESTAURANT":"NO_GOLD_CONTENT");
        houseDialog=ResidentMessageBox.Confirm(restaurantStrings[key].Replace("%d",price.ToString()));
        playUi(37);
    }

    private void RestaurantExchange()
    {
        housePrompt=HousePrompt.Exchange;
        int price=game.Map.Rules.HouseGold;
        houseDialog=game.State.Coins>=price?ResidentMessageBox.Confirm(content.Format($"用 {price} 摩尔豆兑换一枚超级贝壳？"))
            :ResidentMessageBox.Notice(content.Format($"兑换一枚超级贝壳需要 {price} 摩尔豆。"));
    }

    private void AnswerRestaurant(bool? accepted)
    {
        if(accepted==null)return;
        houseDialog=null;
        if(accepted!=true)return;
        long now=Now();game.AdvanceTimers(now);
        switch(housePrompt)
        {
            case HousePrompt.Upgrade:
                if(HouseCanUpgrade && houseQuoteLevel==game.State.HouseLevel)game.UpgradeHouse(now);
                break;
            case HousePrompt.Speed:
                game.SpeedUpHouse(now,houseQuoteDeadline);
                break;
            case HousePrompt.Exchange: game.ExchangeShell();break;
            case HousePrompt.NeedCurrency:
                InRestaurant=false;ledgerPage=LedgerPage.Village;ledgerOpen=true;break;
        }
    }

    private void AddRestaurantControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(houseDialog, AnswerRestaurant, add)) return;
        add = AddSidePanelControls(add, 683, "关闭布兰的家", CloseRestaurant);
        add(HouseCloseButton, "关闭布兰的家", CloseRestaurant);
        if (HouseCanUpgrade) add(HouseUpgradeButton, "升级", () => OpenHouseQuote(HousePrompt.Upgrade));
        if (game.State.HouseUpgradeReady <= Now()) return;
        add(HouseSpeedButton, "加速升级", () => OpenHouseQuote(HousePrompt.Speed));
        add(HouseShopButton, "兑换贝壳", RestaurantExchange);
    }

    internal bool RestaurantKey(KeyCode key)
    {
        if(!InRestaurant)return false;
        if(houseDialog!=null)AnswerRestaurant(houseDialog.Key(key));
        else if(key is KeyCode.Escape or KeyCode.Back)CloseRestaurant();
        else if(key is KeyCode.Return or KeyCode.Space)
        {
            if(game.State.HouseUpgradeReady>Now())OpenHouseQuote(HousePrompt.Speed);
            else if(HouseCanUpgrade)OpenHouseQuote(HousePrompt.Upgrade);
        }
        return true;
    }
}
