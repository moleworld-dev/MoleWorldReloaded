using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

// Server-supplied friend islands have no packaged NPC map. Both offline hosts use the
// unexpanded landing map and one tree on an empty 3 × 3 site, separate from the player's layout.
internal sealed class GoldenIslandGuestView
{
    private static readonly IslandTile TreeSite = new(92,18);
    private readonly ManorContent content;
    private readonly GoldenIslandGame model;
    private readonly string owner;
    private readonly Func<GoldenIslandGame,bool> save;
    private readonly ResortSceneMotion coast;
    private readonly ASpriteSheet avatar, watering;
    private readonly HashSet<IslandTile> land;
    private readonly Queue<IslandTile> route = new();
    private IslandTile current;
    private Vector2 position, camera, kettleWorld;
    private bool dirty, flip, backFacing;
    private double age, wateringStart = -1, rewardStart = -1;
    private int xp, growthAdded;
    private Rect? flag;
    private Rect viewport = new(0, 0, ManorApp.Width, ManorApp.Height);
    private Rect controlsViewport = new(0, 0, ManorApp.Width, ManorApp.Height);
    private IslandMap Map => model.Map;
    private Rect Back => new(controlsViewport.X + 15, controlsViewport.Y + controlsViewport.Height - 104, 132, 104);
    private Rect Board
    {
        get
        {
            var board = ManorHud.UserBoardBounds;
            board.X += controlsViewport.X;
            board.Y += controlsViewport.Y;
            return board;
        }
    }
    private static Vector2 TreeFoot => TreeSite.Center + new Vector2(0,15);
    internal Vector2? FlagPoint => flag is {} box ? new(box.X+box.Width*.5f,box.Y+box.Height*.5f) : null;
    internal bool Watering => wateringStart >= 0;

    internal GoldenIslandGuestView(ManorContent content, GoldenIslandGame model, string owner, Func<GoldenIslandGame,bool> save)
    {
        this.content=content; this.model=model; this.owner=owner; this.save=save;
        coast=new(content);
        avatar=content.Actor("island_mole");
        watering=content.Actor("watering");
        current=IslandTile.Read(Map.Spawn);
        position=current.Center;
        camera=Clamp(position-new Vector2(512,407));
        land=Map.Walkable.Select(IslandTile.Read).ToHashSet();
        for (int a=0;a<3;a++)
            for (int b=0;b<3;b++)
                land.Remove(new(TreeSite.X+a-b,TreeSite.Y-(a+b+(TreeSite.X&1))/2));
    }

    private Rect CoastBounds()
    {
        var bounds = Map.Visible;
        return new(bounds[0], bounds[1], bounds[2] - bounds[0], bounds[3] - bounds[1]);
    }

    private Rect CoastViewport()
    {
        var coast = CoastBounds();
        coast.X -= (int)camera.X;
        coast.Y -= (int)camera.Y;
        return viewport.Intersection(coast);
    }

    private Vector2 Clamp(Vector2 origin) => ManorApp.ClampToMapViewport(origin, viewport, CoastBounds());

    internal void SetViewport(Rect view, Rect safeArea)
    {
        controlsViewport = safeArea;
        if (viewport == view) return;
        viewport = view;
        camera = Clamp(camera);
    }

    internal bool CanPanFrom(Vector2 point) => ManorHud.Inside(CoastViewport(), point) &&
        !ManorHud.Inside(Board, point) && !ManorHud.Inside(Back, point);

    internal void Pan(Vector2 delta) => camera=Clamp(camera-delta);

    internal void Update(float dt,DateTimeOffset now)
    {
        age+=dt;
        float distance=Math.Clamp(dt,0,1)*210;
        while (route.TryPeek(out var next))
        {
            var delta=next.Center-position;
            float length=delta.Length();
            flip=delta.X<0; backFacing=delta.Y<0;
            if (length>distance) { position+=delta*(distance/length); break; }
            current=route.Dequeue(); position=current.Center; distance-=length;
        }
        if (!Watering || age-wateringStart < 2 * watering.DurationSeconds(0)) return;
        wateringStart=-1;
        long time=now.ToUnixTimeSeconds();
        int before=model.GetGuestShellTree(owner,time).Growth;
        xp=model.WaterGuestShellTree(owner,time);
        if (xp == 0) return;
        growthAdded=model.GetGuestShellTree(owner,time).Growth-before;
        rewardStart=age;
        dirty=!save(model);
    }

    internal bool Tap(Vector2 point,DateTimeOffset now)
    {
        if (!ManorHud.Inside(viewport, point)) return false;
        if (ManorHud.Inside(Back, point)) return Leave();
        if (ManorHud.Inside(Board, point) || !ManorHud.Inside(CoastViewport(), point)) return false;
        var world=point+camera;
        var plane=Map.Plane;
        if (ManorHud.Inside(new(plane.X,plane.Y,plane.W,plane.H),world))
            return Leave();
        if (flag is {} box && ManorHud.Inside(box,point) && model.GetGuestShellTree(owner,now.ToUnixTimeSeconds()).CanWater)
        {
            kettleWorld=camera+new Vector2(box.X+box.Width*.5f,box.Y+box.Height);
            wateringStart=age;
            flag=null;
            return false;
        }
        var tile=land.MinBy(t=>Vector2.DistanceSquared(t.Center,world));
        if (Vector2.DistanceSquared(tile.Center,world) > 32*32) return false;
        route.Clear(); position=current.Center;
        GoldenIslandGame.IslandRoute(land,current,tile,route);
        return false;
    }

    private bool Leave()
    {
        if (!dirty) return true;
        dirty=!save(model);
        return !dirty;
    }

    internal bool Key(KeyCode key,DateTimeOffset now)
    {
        if (key is KeyCode.Escape or KeyCode.Back) return Leave();
        if (key is KeyCode.Return or KeyCode.Space && FlagPoint is {} point) return Tap(point,now);
        switch (key)
        {
            case KeyCode.Left: Pan(new(125,0)); break;
            case KeyCode.Right: Pan(new(-125,0)); break;
            case KeyCode.Up: Pan(new(0,90)); break;
            case KeyCode.Down: Pan(new(0,-90)); break;
        }
        return false;
    }

    internal void Draw(DrawingContext g,ManorHud hud,DateTimeOffset now)
    {
        var view = CoastViewport();
        g.SetColor(new Color(83, 175, 203));
        g.FillRect(viewport);
        g.PushState();
        g.ClipRect(view);
        foreach (var patch in Map.Terrain)
            if (new Rect(patch.X - (int)camera.X, patch.Y - (int)camera.Y, patch.W, patch.H).Intersects(view))
                g.DrawImage(content.Picture(patch.Art),patch.X-(int)camera.X,patch.Y-(int)camera.Y);
        coast.DrawCoast(g,camera,age);

        var foot=TreeFoot-camera;
        float treeDepth=TreeSite.Center.Y-30;
        bool treeDrawn=false, avatarDrawn=false;
        foreach (var place in Map.Objects.OrderBy(p=>p.Depth))
        {
            DrawThrough(place.Depth);
            g.DrawImage(content.Picture(place.Art),place.Left-(int)camera.X,place.Top-(int)camera.Y);
        }
        DrawThrough(float.PositiveInfinity);
        var status=model.GetGuestShellTree(owner,now.ToUnixTimeSeconds());
        flag=null;
        if (Watering) watering.Draw(g,0,age-wateringStart,kettleWorld.X-camera.X,kettleWorld.Y-camera.Y);
        else if (status.CanWater)
        {
            var sign=content.Picture("ProductionFlag");
            var drop=content.Picture("WaterTowerVisitDrop");
            int cx=(int)Math.Round(foot.X);
            int bottom=(int)Math.Round(foot.Y-90-35*(1-Math.Abs(age%2.4/1.2-1)));
            Rect rect=new(cx-sign.Width/2,bottom-sign.Height,sign.Width,sign.Height);
            g.DrawImage(sign,rect.X,rect.Y);
            g.DrawImage(drop,cx-drop.Width/2,(int)Math.Round(bottom-.6*sign.Height-drop.Height*.5));
            if (rect.Intersects(view)) flag=rect;
        }
        if (rewardStart>=0 && age-rewardStart<3)
        {
            int x=(int)foot.X-18, y=(int)(foot.Y-45-30*(age-rewardStart));
            int alpha=(int)Math.Round(255*(1-(age-rewardStart)/3));
            g.PushState();
            g.SetColorizeImages(true);
            DrawReward(g,"QuestXp","+"+xp,x,y,1,alpha);
            DrawReward(g,"ShellTreeGrowth"," +"+growthAdded,x,y+(int)(1.3f*IpadUi.FontHeight),.4375f,alpha);
            g.PopState();
        }
        g.PopState();
        g.DrawImage(content.Picture("FriendsReturn"),Back.X,Back.Y);
        if (dirty)
        {
            var paper=content.Picture("HudMessagePaper");
            int left=viewport.X+(viewport.Width-paper.Width)/2,top=viewport.Y+viewport.Height-paper.Height-8;
            g.DrawImage(paper,left,top);
            hud.Wrap(g,"浇树进度暂未写入，返程时重试",new(left+10,top+8,paper.Width-20,paper.Height-14),16,ManorHud.Ink);
        }

        void DrawThrough(float depth)
        {
            if (!avatarDrawn && position.Y<=depth && position.Y<treeDepth) DrawVisitor();
            if (!treeDrawn && treeDepth<=depth)
            {
                var tree=content.Picture("GoldenIslandDecor32015");
                g.DrawImage(tree,(int)Math.Round(foot.X-tree.Width*.5f),(int)foot.Y-tree.Height);
                treeDrawn=true;
            }
            if (!avatarDrawn && position.Y<=depth) DrawVisitor();
        }
        void DrawVisitor()
        {
            int action=route.Count>0 ? (backFacing?MoleActions.WalkBack:MoleActions.WalkFront)
                : (backFacing?MoleActions.IdleBack:MoleActions.IdleFront);
            avatar.Draw(g,action,age,position.X-camera.X,position.Y-camera.Y,1,flip);
            avatarDrawn=true;
        }
    }

    private void DrawReward(DrawingContext g,string art,string label,int x,int bottom,float scale,int alpha)
    {
        var icon=content.Picture(art);
        int w=(int)Math.Round(icon.Width*scale),h=(int)Math.Round(icon.Height*scale);
        g.SetColor(new(255,255,255,alpha));
        g.DrawImage(icon,x-w/2,bottom-h,w,h);
        g.SetColor(new(0,255,255,alpha));
        int left=x+(int)Math.Round(20*scale), top=bottom-(h+IpadUi.FontHeight)/2;
        var digits=content.Picture("HudNumbers");
        int cols=digits.Width/IpadUi.FontWidth;
        foreach (char ch in label)
        {
            int index=ch-32;
            Rect src=new(index%cols*IpadUi.FontWidth,index/cols*IpadUi.FontHeight,IpadUi.FontWidth,IpadUi.FontHeight);
            g.DrawImage(digits,new Rect(left,top,src.Width,src.Height),src);
            left+=IpadUi.FontWidth;
        }
    }
}
