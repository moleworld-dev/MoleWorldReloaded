using WindEngine.Graphics.Drawing;
using WindEngine;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

/// <summary>Scrolls the original 220×210 LevelChooseCell gallery within the scaled arcade frame.</summary>
internal sealed class ArcadeGallery
{
    private const int Top = 425, CellWidth = 220, FirstCenter = 200, LastCenter = 824;
    private ManorListScroll? list;
    private float scale = 1, left, top;
    private bool tracking;

    internal static float CellCenter(int index) => FirstCenter + CellWidth * index;
    internal float Center(int index) => CellCenter(index) - (list?.Offset ?? 0) / scale;

    private void Configure(int count, int width, int height)
    {
        float nextScale = Math.Min(width / 1024f, height / 768f);
        if (nextScale <= 0) return;
        left = (width - 1024 * nextScale) / 2;
        top = (height - 768 * nextScale) / 2;
        Rect viewport = new((int)MathF.Round(left), (int)MathF.Round(top + Top * nextScale),
            (int)MathF.Round(1024 * nextScale), (int)MathF.Round((768 - Top) * nextScale));
        if (list?.Viewport != viewport || scale != nextScale)
        {
            float offset = (list?.Offset ?? 0) / scale;
            Cancel();
            scale = nextScale;
            list = new(viewport, orientation: UiOrientation.Horizontal, dragThreshold: 8 * scale);
            list.SetContentLength(viewport.Width + Math.Max(0, CellCenter(count - 1) - LastCenter) * scale);
            list.ScrollTo(offset * scale);
        }
    }

    internal void Reveal(int index, int count)
    {
        if (list == null) Configure(count, 1024, 768);
        if (list == null) return;
        float cx = Center(index);
        if (cx < 120) list.ScrollTo((CellCenter(index) - FirstCenter) * scale);
        if (cx > 904) list.ScrollTo((CellCenter(index) - LastCenter) * scale);
    }

    internal void Begin(Vector2 p, int count, int width, int height)
    {
        Configure(count, width, height);
        Cancel();
        var at = ToViewport(p);
        tracking = list != null && ManorHud.Inside(list.InputBounds, at);
        if (tracking) list!.Pointer(UiPointerPhase.Down, at, null);
    }

    private Vector2 ToViewport(Vector2 point) => new(left + point.X * scale, top + point.Y * scale);

    internal void Move(Vector2 p)
    {
        if (tracking) list!.Pointer(UiPointerPhase.Move, ToViewport(p), null);
    }

    internal int End(Vector2 p, int count)
    {
        if (!tracking) return -1;
        Move(p);
        tracking = false;
        if (!list!.Pointer(UiPointerPhase.Up, ToViewport(p), null) || p.Y is < 435 or >= 635) return -1;
        for (int i=0; i<count; i++)
            if (Math.Abs(p.X - Center(i)) < 100) return i;
        return -1;
    }

    internal void Cancel()
    {
        if (tracking) list!.Pointer(UiPointerPhase.Cancel, default, null);
        tracking = false;
    }

    internal void Draw(DrawingContext graphics, int width, int height, int count, Action<DrawingContext> draw)
    {
        Configure(count, width, height);
        list?.Draw(graphics, draw);
    }
}

internal sealed partial class TimedArcadeUi
{
    internal void DrawPause(DrawingContext g,int w,int h,bool paused,int? focused = null, Rect? viewport = null)
    {
        if (!paused) { DrawSprite(g,w,h,"mg_buttonpause",37.5f,37.5f); return; }
        g.SetColor(ArcadeBackdrop.PauseShade);
        var view = viewport ?? new Rect(0, 0, 1024, 768);
        g.FillRect(Destination(w,h,view.X,view.Y,view.Width,view.Height));
        DrawSprite(g,w,h,"messageboxback",504,384);
        DrawSprite(g,w,h,"pause1",504,344);
        // CCMenuItemSpriteIndependent.selected enlarges items without a selected frame by 1.08.
        DrawSprite(g,w,h,"buttoncontinue1",432,459,focused == 0 ? 1.08f : 1);
        DrawSprite(g,w,h,"buttonexit1",592,459,focused == 1 ? 1.08f : 1);
    }

    private static void Label(Action<string,float,float,int,Color> text,int w,int h,string value,float x,float y,int size,Color color)
    {
        Rect at = Destination(w,h,x,y,0,0);
        text(value,at.X,at.Y,Math.Max(1,(int)MathF.Round(size * Math.Min(w/1024f,h/768f))),color);
    }

    private static readonly string[] Prompts = ["","gameprompt_3","gameprompt_2","gameprompt","gamespiling"];
    private static readonly string[] Grades = ["","cutfruit","wormgrade","oregrade","spiling"];
    private static readonly string[] Characters = ["","wensente","jieke","anzhuo","youna"];

    internal void Choose(DrawingContext g,int w,int h,int game,int level,int selected,int[] requirements,
        ArcadeGallery gallery,Action<string,float,float,int,Color> text)
    {
        DrawFrame(g,w,h,game,false);
        string prompt=Prompts[game];
        DrawSprite(g,w,h,prompt,512,163+frames[prompt].Height/2f);
        gallery.Draw(g, w, h, requirements.Length, graphics =>
            DrawChooseCells(graphics, w, h, game, level, selected, requirements, gallery, text));
    }

    private void DrawChooseCells(DrawingContext g, int w, int h, int game, int level, int selected, int[] requirements,
        ArcadeGallery gallery, Action<string,float,float,int,Color> text)
    {
        for (int i=0; i<requirements.Length; i++)
        {
            float center = gallery.Center(i);
            if (center < -104 || center > 1128) continue;
            float x = ArcadeGallery.CellCenter(i);
            DrawSprite(g,w,h,"storeitemback_1",x,535);
            DrawSprite(g,w,h,Grades[game]+(i+1),x,535);
            if (level < requirements[i])
            {
                DrawSprite(g,w,h,"storeitemback_2",x,535);
                string label=required.Replace("%d",requirements[i].ToString());
                Label(text,w,h,label,center-label.Length*10,518,20,new Color(153,51,0));
            }
            if (i==selected) DrawSprite(g,w,h,"storeitemback_3",x,535);
        }
    }

    internal void DrawNumber(DrawingContext g,int w,int h,int value,float left,float top)
    {
        foreach (char digit in value.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            DrawSprite(g,w,h,"n"+digit,left+12,top+12);
            left+=24;
        }
    }

    internal void Result(DrawingContext g,int w,int h,int game,bool practice,int rating,int xp,int coins,double age,
        Action<string,float,float,int,Color> text,Mining.MiningGame? mine=null)
    {
        DrawFrame(g,w,h,game,true,practice);
        if (mine != null)
        {
            MineralResult(g,w,h,mine,xp,coins,text);
            return;
        }
        DrawSprite(g,w,h,"mg_outputback",610,404.5f);
        string actor=Characters[game];
        var r=frames[actor];
        DrawSprite(g,w,h,actor,100+r.Width/2f,404.5f+(frames["youna"].Height-r.Height)/2f);
          if (rating>0) DrawResultBadge(g,w,h,rating,age);
        if (xp==0 && coins==0)
        {
            int charsPerLine=14;
            int lines=(poor.Length+charsPerLine-1)/charsPerLine;
            for(int i=0;i<lines;i++)
            {
                string line=poor.Substring(i*charsPerLine,Math.Min(charsPerLine,poor.Length-i*charsPerLine));
                Label(text,w,h,line,620-line.Length*13,411-(lines*30)/2f+i*30,27,new Color(153,51,0));
            }
            return;
        }
        Label(text,w,h,total,560,360,30,new Color(102,0,0));
        DrawSprite(g,w,h,"xp",503,469);
        DrawNumber(g,w,h,xp,667,457);
    }

    internal void DrawResultBadge(DrawingContext g, int w, int h, int rating, double age)
    {
        string badge = rating == 1 ? "poor" : rating == 2 ? "good" : "perfect";
        double fade = Math.Clamp((age - .3) / .3, 0, 1);
        // AchivementLayer.drawLevel waits, stamps the badge down, then rebounds twice.
        float scale = age switch
        {
            < .6 => Lerp(3, 1, fade),
            < .8 => Lerp(1, 1.4f, (age - .6) / .2),
            < 1 => Lerp(1.4f, 1, (age - .8) / .2),
            < 1.1 => Lerp(1, 1.2f, (age - 1) / .1),
            < 1.15 => Lerp(1.2f, 1, (age - 1.1) / .05),
            _ => 1
        };
        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255, 255, 255, (int)Math.Round(Lerp(51, 255, fade))));
        DrawSprite(g, w, h, badge, 622, 294 - frames[badge].Height / 2f, scale);
        g.PopState();

        static float Lerp(float start, float end, double factor) => start + (end - start) * (float)factor;
    }

    private void MineralResult(DrawingContext g,int w,int h,Mining.MiningGame mine,int xp,int coins,Action<string,float,float,int,Color> text)
    {
        var strip = content.Picture("IpadStoreBottomStrip");
        var (stripTop, stripHeight) = FrameStrip(3, true);
        g.DrawImage(strip, Destination(w, h, -102, stripTop, 1229, stripHeight), new Rect(0, 0, strip.Width, strip.Height));
        int xpColumn=0, coinColumn=0;
        for(int i=0;i<mine.MinedCounts.Count;i++)
        {
            var reward=Mining.MiningGame.MineralReward(i);
            if(reward.Xp>0) MineralCard(155+xpColumn++*192,358,reward.Xp,mine.MinedCounts[i],i,true);
            if(reward.Coins>0) MineralCard(205+coinColumn++*192,538,reward.Coins,mine.MinedCounts[i],i,false);
        }
        void MineralCard(float x,float bottom,int value,int count,int kind,bool experience)
        {
            DrawSprite(g,w,h,"goalbanner",x+95.5f,bottom-67.5f);
            Label(text,w,h,gains,x+95-gains.Length*10,bottom-112,20,new Color(102,0,0));
            DrawSprite(g,w,h,"mine_"+(kind+1),x+40,bottom-65);
            DrawNumber(g,w,h,value,x+(value>=100?65:75),bottom-74);
            DrawSprite(g,w,h,experience?"xp":"gold",x+160,bottom-60);
            DrawSprite(g,w,h,"multiply",x+75,bottom-15-frames["multiply"].Height/2f);
            int digits=count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
            DrawNumber(g,w,h,count,x+115-digits*12,bottom-42);
        }
        DrawSprite(g,w,h,"anzhuo",20+frames["anzhuo"].Width/2f,718-frames["anzhuo"].Height/2f);
        Label(text,w,h,total,330,660,30,new Color(102,0,0));
        DrawSprite(g,w,h,"gold",496,678); DrawNumber(g,w,h,coins,530,666);
        DrawSprite(g,w,h,"xp",711,678); DrawNumber(g,w,h,xp,740,666);
    }
}
