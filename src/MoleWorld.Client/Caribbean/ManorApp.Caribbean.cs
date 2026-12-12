using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Core;
using Vector2=System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private static readonly Rect CaribBack=new(836,78,111,46);
    private static readonly Rect CaribRules=new(696,78,122,46);
    private static readonly Rect CaribMain=new(641,530,250,47);
    private static readonly Rect CaribClaim=new(707,530,118,47);
    private static readonly Rect CaribDivine=new(113,539,195,44);
    private static readonly Rect CaribFive=new(458,467,192,44),CaribTen=new(670,467,192,44);
    private static readonly Rect CaribChart=new(453,158,397,272);
    // Point at the painted port icons on the 869 x 596 iPad chart.
    private static readonly Vector2[] CaribPoints=[new(340,153),new(513,223),new(383,362),new(556,446),new(684,304)];
    private int caribSite;
    private bool caribDiving;
    private int caribConfirmDepth=-1;
    private bool caribConfirmSpeed;
    private bool divineFromCaribbean;
    private bool caribRules;
    private double caribScanEnd;
    private MiniGameSoundBank? caribSound;
    private Page caribReturn;
    private string caribHint="";

    internal void OpenCaribbean()
    {
        caribReturn = page is Page.Tasks or Page.ActivityCenter ? page : Page.Travel;
        Game.EnterCaribbean();
        caribSite=Game.CaribbeanReached;
        caribDiving=Game.CaribbeanPrizeId!=0;
        caribConfirmDepth=-1;
        caribConfirmSpeed=false;
        caribHint="";
        caribRules=false;
        caribScanEnd=0;
        page=Page.Caribbean;
        SaveProgress();
    }

    private static Rect CaribStation(int i)=>new(108,193+61*i,239,45);
    private static Rect CaribDepth(int i)=>new(467,307+59*i,404,46);
    private static Vector2 CaribPort(int i) => new(CaribChart.X+CaribPoints[i].X*CaribChart.Width/869,
        CaribChart.Y+CaribPoints[i].Y*CaribChart.Height/596);
    private static Rect CaribPin(int i) => new((int)CaribPort(i).X-16,(int)CaribPort(i).Y-16,32,32);

    private void BackCaribbean()
    {
        if (caribRules) { caribRules=false; return; }
        if (caribConfirmDepth>=0 || caribConfirmSpeed) { caribConfirmDepth=-1; caribConfirmSpeed=false; return; }
        if (caribDiving && Game.CaribbeanPrizeId==0) { caribDiving=false; return; }
        page=caribReturn;
    }

    private bool CaribbeanScanning => Game.CaribbeanPrizeId != 0 && animationTime < caribScanEnd;
    private bool CaribbeanModal => caribRules || caribConfirmDepth >= 0 || caribConfirmSpeed || Game.CaribbeanPrizeId != 0;

    private int CaribbeanControlsVariant
    {
        get
        {
            int stage = caribRules ? 1 : Game.CaribbeanPrizeId != 0 ? (CaribbeanScanning ? 2 : 3) :
                caribConfirmSpeed ? 4 : caribConfirmDepth >= 0 ? 5 + caribConfirmDepth : caribDiving ? 8 : 0;
            return ((stage * 5 + Game.CaribbeanReached - 1) * 5 + caribSite - 1) * 2 +
                (Game.CaribbeanRestSeconds(CurrentTime) > 0 ? 1 : 0);
        }
    }

    private void BuildCaribbeanControls(UiNode parent)
    {
        List<ArtControl> focusOrder=[];
        void Add(Rect area,string name,Action action,bool focusable=true)
        {
            var button=AddDialogButton(parent,area,name,action,focusable,drawFocus:focusable);
            if (focusable) focusOrder.Add(button);
        }

        if (caribRules) Add(CaribBack,"返回海图",BackCaribbean);
        else if (Game.CaribbeanPrizeId != 0)
        {
            if (!CaribbeanScanning) Add(CaribClaim,"取走宝物",ClaimCaribbeanPrize);
            Add(CaribBack,"返回",BackCaribbean);
        }
        else if (caribConfirmSpeed || caribConfirmDepth >= 0)
        {
            Add(CaribFive,"取消",BackCaribbean);
            Add(CaribTen,caribConfirmSpeed ? "立即启程" : "确认寻宝",ConfirmCaribbeanPayment);
            Add(CaribBack,"返回",BackCaribbean);
        }
        else
        {
            if (caribDiving)
            {
                Add(CaribDepth(0),"浅海寻宝",() => DiveCaribbean(0));
                Add(CaribDepth(1),"中海寻宝",() => DiveCaribbean(1));
                Add(CaribDepth(2),"深海寻宝",() => DiveCaribbean(2));
            }
            else
            {
                Add(CaribMain,FarmGame.CaribbeanSites[caribSite-1].Name+"寻宝",() => { caribDiving=true; caribHint=""; });
                Add(CaribDivine,"前往占卜屋",() => { divineFromCaribbean=true; OpenDivine(); });
                if (Game.CaribbeanRestSeconds(CurrentTime) > 0) Add(CaribFive,"提早启程",() => caribConfirmSpeed=true);
                else if (Game.CaribbeanReached < FarmGame.CaribbeanSites.Count)
                {
                    Add(CaribFive,"投入 5 颗海之魂",() => AdvanceCaribbean(5));
                    Add(CaribTen,"投入 10 颗海之魂",() => AdvanceCaribbean(10));
                }
            }
            for (int i=0;i<FarmGame.CaribbeanSites.Count;i++)
            {
                int index=i;
                string name=FarmGame.CaribbeanSites[i].Name;
                Add(CaribStation(i),name,() => SelectCaribbeanPort(index),i<Game.CaribbeanReached);
                if (!caribDiving) Add(CaribPin(i),name,() => SelectCaribbeanPort(index),focusable:false);
            }
            Add(CaribRules,"活动说明",() => caribRules=true);
            Add(CaribBack,caribDiving ? "返回海图" : "返回",BackCaribbean);
        }
        parent.Navigation.DefaultFocus=focusOrder[0];
        for (int i=0;i<focusOrder.Count;i++)
        {
            var navigation=focusOrder[i].Navigation;
            navigation.TabIndex=i;
            navigation.Left=navigation.Up=focusOrder[(i+focusOrder.Count-1)%focusOrder.Count];
            navigation.Right=navigation.Down=focusOrder[(i+1)%focusOrder.Count];
        }
    }

    private void SelectCaribbeanPort(int index)
    {
        if (index<Game.CaribbeanReached) { caribSite=index+1; caribHint=""; }
        else caribHint="红枫号尚未到达这一站。";
    }

    private void AdvanceCaribbean(int souls)
    {
        Game.AdvanceCaribbean(souls,CurrentTime);
        caribHint=Game.Status;
        SaveProgress();
    }

    private void ConfirmCaribbeanPayment()
    {
        if (caribConfirmSpeed) Game.ResumeCaribbean(CurrentTime);
        else StartCaribbeanDive(caribConfirmDepth);
        caribConfirmDepth=-1;
        caribConfirmSpeed=false;
        caribHint=Game.Status;
        SaveProgress();
    }

    private void DiveCaribbean(int depth)
    {
        if (depth>0) { caribConfirmDepth=depth; return; }
        StartCaribbeanDive(depth);
        caribHint=Game.Status;
        SaveProgress();
    }

    private void ClaimCaribbeanPrize()
    {
        Game.ClaimCaribbean();
        caribHint=Game.Status;
        SaveProgress();
    }

    private void StartCaribbeanDive(int depth)
    {
        if (!Game.DiveCaribbean(caribSite,depth,CurrentTime)) return;
        caribScanEnd=animationTime+4;
        if (Audio!=null && !SoundMuted)
        {
            caribSound??=new MiniGameSoundBank(Resources,null,[(200,"CaribbeanScan")]);
            caribSound.Play();
            caribSound.Effect(200);
        }
    }

    private void DrawCaribbean(DrawingContext g)
    {
        DrawScene(g);
        ManorHud.ShadeViewport(g, new(34, 41, 41, 190));
        g.DrawImage(content.Picture("CaribbeanBulletin"),31,45,957,665);
        g.DrawImage(content.Picture("CaribbeanTitle"),100,118,270,36);
        hud.Button(g,CaribBack,caribRules || caribDiving && Game.CaribbeanPrizeId==0 ? "返回海图" : "返回");
        for (int i=0;i<5;i++)
        {
            var s=FarmGame.CaribbeanSites[i];
            hud.Button(g,CaribStation(i),s.Name+(Game.CaribbeanReached<=i ? "　未抵达" : ""),i==caribSite-1);
        }
        hud.Text(g,content.Format($"海之魂　{Game.SeaSouls}"),115,510,18,ManorHud.Ink);
        hud.Text(g,content.Format($"摩尔豆 {Game.Coins}　贝壳 {Game.BonusCurrency}"),112,600,17,ManorHud.Ink);
        var site=FarmGame.CaribbeanSites[caribSite-1];
        if (Game.CaribbeanPrizeId==0 && !caribRules && !caribConfirmSpeed && caribConfirmDepth<0)
            g.DrawImage(content.Picture("CaribbeanRulesButton"),CaribRules.X+13,CaribRules.Y,96,CaribRules.Height);
        if (caribRules)
        {
            g.DrawImage(content.Picture("CaribbeanRulesTitle"),470,175);
            string[] rules=["每颗海之魂可让红枫号前进 100 海里。","占卜领奖、拉姆家园兑换或领取好友礼物可获得海之魂。",
                "靠港后可在该站寻宝，维护 18 小时后启程。","浅海寻宝消耗 500 摩尔豆。中海与深海寻宝",
                "分别消耗 5、10 个超级贝壳。","五站共用庄园余额，所得装饰可在仓库摆放。"];
            for(int i=0;i<rules.Length;i++) hud.Text(g,rules[i],465,260+i*49,17,ManorHud.Ink);
        }
        else if (Game.CaribbeanPrizeId!=0)
        {
            int id=Game.CaribbeanPrizeId;
            bool scanning=CaribbeanScanning;
            hud.Text(g,scanning ? "正在海底搜寻" : "雷达发现宝物",477,188,25,ManorHud.Ink);
            g.DrawImage(content.Picture("CaribbeanRadar"),612,263,155,155);
            if (scanning)
            {
                double angle=(animationTime-caribScanEnd)*Math.PI;
                var sweep=content.Picture("CaribbeanRadarSweep");
                g.DrawImageRotatedF(sweep,689,340,angle,48,70);
                g.DrawImage(content.Picture("CaribbeanRadarDot"),682,333);
            }
            else
            {
                if (DivineBalancePicture(id) is { } picture)
                    g.DrawImage(content.Picture(picture),645,298,88,88);
                else content.Catalog.Icon(id)?.Fit(g,content,new(632,286,112,112));
                hud.Text(g,$"{FarmGame.CaribbeanPrizeName(id)}　×{Game.CaribbeanPrizeCount}",493,459,23,ManorHud.Ink);
                g.DrawImage(content.Picture("CaribbeanTake"),CaribClaim.X,CaribClaim.Y);
            }
            g.DrawImage(content.Picture("CaribbeanRadarFront"),612,263);
        }
        else if (caribConfirmDepth>=0 || caribConfirmSpeed)
        {
            hud.Text(g,caribConfirmSpeed ? "红枫号维护" : site.Name+"　海底寻宝",471,209,25,ManorHud.Ink);
            string prompt=caribConfirmSpeed ? content.Format($"消耗 {Game.CaribbeanRestSeconds(CurrentTime)/3600+1} 个超级贝壳立即启程？") :
                content.Format($"消耗 {caribConfirmDepth*5} 个超级贝壳寻宝？");
            hud.Text(g,prompt,472,312,22,ManorHud.Ink);
            hud.Button(g,CaribFive,"取消"); hud.Button(g,CaribTen,caribConfirmSpeed ? "立即启程" : "确认寻宝",true);
        }
        else if (caribDiving)
        {
            g.DrawImage(content.Picture("CaribbeanDiveTitle"),472,156,157,44);
            hud.Text(g,site.Name,648,169,24,ManorHud.Ink);
            for(int i=0;i<2;i++) content.Catalog.Icon(site.Featured[i])?.Fit(g,content,new(567+i*120,207,86,85));
            string[] labels=["浅海　500 摩尔豆","中海　5 贝壳","深海　10 贝壳"];
            for(int i=0;i<3;i++)
            {
                var button=CaribDepth(i);
                hud.Button(g,button,labels[i]+content.Format($"　剩 {Game.CaribbeanAttempts(caribSite,i,CurrentTime)} 次"));
                g.DrawImage(content.Picture($"CaribbeanBox{i+1}"),button.X+16,button.Y+6,34,34);
            }
        }
        else
        {
            g.DrawImage(content.Picture("CaribbeanChart"),CaribChart.X,CaribChart.Y,CaribChart.Width,CaribChart.Height);
            int reached=Game.CaribbeanReached-1;
            Vector2 ship=Vector2.Lerp(CaribPort(reached),CaribPort(Math.Min(reached+1,CaribPoints.Length-1)),
                Game.CaribbeanMiles/(float)FarmGame.CaribbeanLegMiles);
            g.DrawImage(content.Picture("CaribbeanShip"),(int)ship.X-13,(int)ship.Y-33);
            long rest=Game.CaribbeanRestSeconds(CurrentTime);
            hud.Text(g,Game.CaribbeanReached==5 ? "红枫号已抵达藏宝海湾" : content.Format($"前往{FarmGame.CaribbeanSites[Game.CaribbeanReached].Name}　还需 {FarmGame.CaribbeanLegMiles-Game.CaribbeanMiles} 海里"),459,438,18,ManorHud.Ink);
            if (rest>0) hud.Button(g,CaribFive,content.Format($"提早启程　{rest/3600+1} 贝壳"));
            else if (Game.CaribbeanReached<5) { hud.Button(g,CaribFive,"投入 5 颗海之魂"); hud.Button(g,CaribTen,"投入 10 颗海之魂"); }
            hud.Button(g,CaribDivine,"前往占卜屋");
            hud.Button(g,CaribMain,site.Name+"寻宝",true);
        }
        if (caribHint.Length!=0) hud.Text(g,caribHint,460,601,15,ManorHud.Ink);
    }
}
