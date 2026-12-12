using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private readonly record struct IslandEditImage(IslandEditTarget Target, string Art, int W, int H,
        int Columns, int Rows, bool Road = false, IslandShop? Shop = null, bool Flipped=false, long ConstructionReady=0)
    {
        internal Rect Bounds(IslandTile site, bool flip) => Bounds(site, flip, W, H);

        internal Rect Bounds(IslandTile site, bool flip, int spriteWidth, int spriteHeight)
        {
            var center = site.Center;
            int anchor = flip ? Columns : Rows;
            return new((int)Math.Round(center.X-spriteWidth*(double)anchor/(Columns+Rows)),
                (int)center.Y+15-spriteHeight,spriteWidth,spriteHeight);
        }
        internal float Depth => Road ? float.MinValue : Target.Site.Center.Y-7.5f*(Columns+Rows-2);
    }

    private bool editMode, roadOnly, editFlip, editDragging;
    private int returnStoreGroup;
    private IslandEditImage? editImage;
    private IslandTile editSite;
    private Vector2 editGrab;
    private bool placingFromWarehouse;
    private (IslandEditTarget Target, IslandTile Site, bool Flip, bool FromStock)? lastCheckedEdit;
    private bool editIsLegal;
    private ResidentMessageBox? editNotice;
    private Action? editAnswer;
    internal bool InIslandEdit => editMode;
    internal IslandTile? IslandEditSite => editImage.HasValue ? editSite : null;
    internal bool HasIslandEditor => editMode || warehousePage!=IslandWarehousePage.Closed;
    private static readonly string[] EditImages=["EditConfirm","EditFlip","FieldDelete","EditStore","IslandStoreAll"];

    private void BeginIslandEdit()
    {
        returnStoreGroup=storeGroup;storeGroup=-1;
        game.CancelPlacement(); follow=false; roadOnly=false; editMode=true;
        playUi(37);
    }

    private string EditText(string key) => content.Strings("IslandEditText")[key];

    private IslandEditImage DecorImage(int id,IslandTile site,bool flip=false,long constructionReady=0)
    {
        var d=game.Decor(id);
        return new(new(id,site),id==32020?"GoldenIslandCactus":d.Art,d.PixelsWide,d.PixelsHigh,d.Width,d.Height,d.Kind==4,
            Flipped:flip,ConstructionReady:constructionReady);
    }

    private IEnumerable<IslandEditImage> MapEditImages()
    {
        foreach(var item in game.State.Decor) yield return DecorImage(item.Id,item.Site,item.Flipped,item.ConstructionReady);
        foreach(var tile in game.State.Cacti) yield return DecorImage(32020,tile,game.State.FlippedCacti.Contains(tile));
        foreach(var b in game.Buildings)
        {
            var tile=new IslandTile(b.X,b.Y);
            var shop=game.State.Shops.FirstOrDefault(s=>s.Site==tile);
            if(shop!=null)
            {
                var plan=game.Blueprint(b.Id);
                yield return new(new(b.Id,tile),b.Art,b.Width,b.Height,plan.Width,plan.Height,Shop:shop,Flipped:shop.Flipped);
            }
            else
            {
                int size=b.Id==30001?4:5;
                yield return new(new(b.Id,tile),b.Art,b.Width,b.Height,size,size,Flipped:game.EditFlip(new(b.Id,tile)));
            }
        }
        if(game.State.Expansion>=3) yield return new(new(32031,game.CurrentCafeSite),"IslandCafeHouse",200,190,3,3,Flipped:game.EditFlip(new(32031,game.CurrentCafeSite)));
    }

    private static IslandTile IslandPick(Vector2 point)
    {
        int baseX=(int)Math.Round((point.X-30)/30);
        var best=default(IslandTile);
        float distance=float.MaxValue;
        for(int x=baseX-1;x<=baseX+1;x++)
        {
            int y=(int)Math.Round((point.Y-30+15*(x&1))/30);
            var tile=new IslandTile(x,y);
            // The diamond is 60 x 30. This is nearest-centre selection in tile space.
            var delta=point-tile.Center;
            float value=delta.X*delta.X+4*delta.Y*delta.Y;
            if(value<distance){best=tile;distance=value;}
        }
        return best;
    }

    internal Vector2 IslandEditScreen(IslandTile site) => site.Center-camera;
    internal Vector2 IslandObjectScreen(int id, IslandTile site)
    {
        var image=MapEditImages().First(i=>i.Target==new IslandEditTarget(id,site));
        var r=VisibleEditBounds(image,site,image.Flipped);
        return new Vector2(r.X+r.Width*.5f,r.Y+r.Height*.58f)-camera;
    }

    private int EditToolCount => placingFromWarehouse || editImage is not {} e || !game.CanStoreEdit(e.Target) ? 3 :
        game.ClubLevel > 0 ? 5 : 4;

    private Rect RoadVisibilityButton => new(controlsViewport.X + 15, controlsViewport.Y + controlsViewport.Height - 104, 132, 104);
    private Rect EndEditButton => new(controlsViewport.X + controlsViewport.Width - 147, controlsViewport.Y + controlsViewport.Height - 104, 132, 104);

    internal Rect IslandEditTool(int index)
    {
        if(editImage is not {} image) return default;
        var foot=editSite.Center-camera+new Vector2(0,15);
        int bottom = controlsViewport.Y + controlsViewport.Height;
        int x = Math.Clamp((int)Math.Round(foot.X) - 93, controlsViewport.X, Math.Max(controlsViewport.X, controlsViewport.X + controlsViewport.Width - 62 * EditToolCount));
        int y = foot.Y >= bottom - 62 ? (int)foot.Y - image.H - 92 : (int)foot.Y + 30;
        return new(x + index * 62, Math.Clamp(y, controlsViewport.Y, Math.Max(controlsViewport.Y, bottom - 62)), 62, 62);
    }

    private void AskEdit(string text, Action? yes=null)
    {
        editAnswer=yes;
        editNotice=yes==null?ResidentMessageBox.Notice(text):ResidentMessageBox.Confirm(text);
    }

    private void AnswerIslandEdit(bool? result)
    {
        if(result is not {} accepted) return;
        var fn=editAnswer;editNotice=null;editAnswer=null;
        if(accepted) fn?.Invoke();
    }

    private bool EditLegal(IslandEditImage item)
    {
        var key=(item.Target,editSite,editFlip,placingFromWarehouse);
        if(lastCheckedEdit!=key)
        {
            editIsLegal=placingFromWarehouse?game.CanPlaceWarehouse(item.Target.Id,editSite,editFlip):game.CanMoveEdit(item.Target,editSite,editFlip);
            lastCheckedEdit=key;
        }
        return editIsLegal;
    }

    private void ReleaseIslandEdit(bool cancelled=false)
    {
        editImage=null;editDragging=false;lastCheckedEdit=null;
        if(placingFromWarehouse)
        {
            placingFromWarehouse=false;editMode=false;
            if(cancelled) ShowIslandWarehouse(IslandWarehousePage.Stock);
        }
    }

    private void IslandEditCommand(int index)
    {
        if(editImage is not {} item) return;
        var t=item.Target;
        if(index==0)
        {
            if(placingFromWarehouse ? game.PlaceWarehouse(t.Id,editSite,editFlip):game.MoveEdit(t,editSite,editFlip))
            {playUi(40);ReleaseIslandEdit();}
            return;
        }
        if(index==1) {if(t.Id is <14067 or >14070) {editFlip=!editFlip;playUi(39);} return;}
        if(index==2)
        {
            playUi(38);
            if(placingFromWarehouse || !game.CanDeleteEdit(t)) {ReleaseIslandEdit(true);return;}
            AskEdit(EditText("REMOVE_BUILDING_CONTENT").Replace("%@",EditName(t.Id)),()=>{game.DeleteEdit(t);ReleaseIslandEdit();});
            return;
        }
        if(index>=EditToolCount || !game.CanStoreEdit(t))return;
        playUi(40);
        if(!game.HasIslandWarehouse){AskEdit(EditText("NO_STORAGE"));return;}
        bool all=index==4;
        AskEdit(EditText(all?"ONE_KEY_MOVE_GOODS_WARNING":"MOVE_GOODS_WARNING").Replace("%@",EditName(t.Id)),
            ()=>{if(game.StoreEdit(t,all))ReleaseIslandEdit();});
    }

    private string EditName(int id) => id switch {30001 or 30002=>game.Buildings.First(b=>b.Id==id).Name,
        32031=>"咖啡馆",>=30101 and <=30105=>game.Blueprint(id).Name,_=>game.Decor(id).Name};

    private void EndIslandEdit()
    {
        if(editImage.HasValue){ReleaseIslandEdit(true);return;}
        editMode=false;roadOnly=false;playUi(38);OpenIslandStore(returnStoreGroup);
    }

    private void AddEditControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(editNotice, AnswerIslandEdit, add)) return;
        if (editImage.HasValue)
        {
            string[] names = ["确认摆放", "翻转", "移除", "收纳", "全部收纳"];
            for (int i = 0; i < EditToolCount; i++)
            {
                int tool = i;
                add(IslandEditTool(i), names[i], () => IslandEditCommand(tool));
            }
            return;
        }
        add(RoadVisibilityButton, "切换道路显示", () => { roadOnly = !roadOnly; playUi(roadOnly ? 38 : 37); });
        add(EndEditButton, "结束布置", EndIslandEdit);
    }

    private void TapIslandEdit(Vector2 p)
    {
        if (editNotice != null || !ManorHud.Inside(VisibleTerrain(Viewport), p)) return;
        if(editImage is {} selected)
        {
            if(ManorHud.Inside(VisibleEditBounds(selected,editSite,editFlip),p+camera)) {IslandEditCommand(0);return;}
            editSite=IslandPick(p+camera);return;
        }
        foreach(var item in MapEditImages().Where(i=>!roadOnly || i.Road).OrderByDescending(i=>i.Depth))
        {
            if(!ManorHud.Inside(VisibleEditBounds(item,item.Target.Site,item.Flipped),p+camera) || !game.IsEditTarget(item.Target))continue;
            editImage=item;editSite=item.Target.Site;editFlip=item.Flipped;return;
        }
    }

    internal bool IslandEditDrag(Vector2 start,Vector2 point,bool begin)
    {
        if(warehousePage!=IslandWarehousePage.Closed)return true;
        if(!editMode || editImage is not {} item)return false;
        if(editNotice!=null)return true;
        if(begin)
        {
            editDragging=ManorHud.Inside(VisibleEditBounds(item,editSite,editFlip),start+camera);
            editGrab=editSite.Center-start-camera;
        }
        if(!editDragging)return false;
        if (ManorHud.Inside(VisibleTerrain(Viewport), point)) editSite=IslandPick(point+camera+editGrab);
        return true;
    }

    internal bool IslandEditKey(KeyCode key)
    {
        if(warehousePage!=IslandWarehousePage.Closed){KeyWarehouse(key);return true;}
        if(!editMode)return false;
        if(editNotice!=null){AnswerIslandEdit(editNotice.Key(key));return true;}
        if(key is KeyCode.Back or KeyCode.Escape){EndIslandEdit();return true;}
        if(editImage.HasValue)
        {
            int dx=key==KeyCode.Left?-1:key==KeyCode.Right?1:0,dy=key==KeyCode.Up?-1:key==KeyCode.Down?1:0;
            if(dx!=0 || dy!=0)editSite=new(editSite.X+dx,editSite.Y+dy);
            else if(key is KeyCode.Space or KeyCode.Return)IslandEditCommand(0);
            else if(key==(KeyCode)'R')IslandEditCommand(1);
            else if(key==KeyCode.Delete)IslandEditCommand(2);
        }
        else if(key is KeyCode.Return or KeyCode.Space)TapIslandEdit(ViewportCenter);
        else if(key==KeyCode.Left || key==KeyCode.Right || key==KeyCode.Up || key==KeyCode.Down)
            Pan(key==KeyCode.Left?95:key==KeyCode.Right?-95:0,key==KeyCode.Up?75:key==KeyCode.Down?-75:0);
        return true;
    }

    private void EditOutline(DrawingContext g,IslandEditImage image,IslandTile tile,bool flip,Color tint)
    {
        int cols=flip?image.Rows:image.Columns,rows=flip?image.Columns:image.Rows;
        var front=tile.Center-camera+new Vector2(0,15);
        var right=front+new Vector2(cols*30,-cols*15);
        var left=front+new Vector2(-rows*30,-rows*15);
        var back=right+left-front;
        g.SetColor(tint);
        void Edge(Vector2 a,Vector2 b){for(int d=-2;d<=2;d++)g.DrawLine((int)a.X,(int)a.Y+d,(int)b.X,(int)b.Y+d);}
        Edge(front,right);Edge(right,back);Edge(back,left);Edge(left,front);
    }

    private void DrawIslandEdit(DrawingContext g,ManorHud hud,Rect terrain)
    {
        g.PushState();
        g.ClipRect(terrain);
        if(editImage is {} item)
        {
            EditOutline(g,item,editSite,editFlip,EditLegal(item)?new Color(0,255,255):new Color(255,0,0));
            DrawEditObject(g,item,editSite,editFlip);
        }
        else if(roadOnly)foreach(var r in MapEditImages().Where(i=>i.Road))EditOutline(g,r,r.Target.Site,r.Flipped,new Color(0,255,255));
        g.PopState();
        if (editImage.HasValue)
        {
            for(int i=0;i<EditToolCount;i++)
            {
                var r=IslandEditTool(i);g.DrawImage(content.Picture(EditImages[i]),r.X,r.Y);
            }
        }
        else
        {
            var road = RoadVisibilityButton;
            var done = EndEditButton;
            g.DrawImage(content.Picture(roadOnly?"EditOff":"EditOn"),road.X,road.Y);
            g.DrawImage(content.Picture("EditBack"),done.X,done.Y);
        }
        editNotice?.Draw(g,hud,content);
    }

    private bool IsDecorWorksite(IslandEditImage image) => image.ConstructionReady > 0 && image.ConstructionReady > Now();

    private Rect VisibleEditBounds(IslandEditImage image, IslandTile site, bool flip) =>
        IsDecorWorksite(image) ? DecorWorksiteBounds(image, site, flip) : image.Bounds(site, flip);

    private Rect DecorWorksiteBounds(IslandEditImage image, IslandTile site, bool flip)
    {
        var worksite = content.Catalog.SmallWorksite.Source;
        return image.Bounds(site, flip, worksite.Width, worksite.Height);
    }

    private void DrawEditObject(DrawingContext g,IslandEditImage e,IslandTile site,bool flip,bool cameraOnly=false)
    {
        bool building = IsDecorWorksite(e);
        var r = building ? DecorWorksiteBounds(e, site, flip) : e.Bounds(site, flip);
        if(e.Shop?.ConstructionReady>0)
        {
            var scaffold=content.Picture("GoldenIslandConstruction");
            DrawArt(g,"GoldenIslandConstruction",r.X+(r.Width-scaffold.Width)/2,r.Y+r.Height-scaffold.Height);
        }
        else if(e.Shop!=null)motion.DrawShop(g,e.Shop,r.X,r.Y,camera,animation,Now(),flip,r.Width);
        else if (building)
        {
            var worksite = content.Catalog.SmallWorksite;
            r.X -= (int)camera.X;
            r.Y -= (int)camera.Y;
            g.DrawImageMirror(content.Picture(worksite.Id), r, worksite.Source, flip);
        }
        else if(e.Target.Id==30002)RestaurantSprite(g,"house"+game.State.HouseLevel,r.X-(int)camera.X+150,r.Y-(int)camera.Y+121,flip:flip);
        else
        {
            var screen = new Rect(r.X-(int)camera.X,r.Y-(int)camera.Y,r.Width,r.Height);
            if ((!editMode || cameraOnly) && DrawDecorMotion(g, e, screen, flip)) return;
            var pic=content.Picture(e.Art);
            g.DrawImageMirror(pic,screen,new(0,0,pic.Width,pic.Height),flip);
        }
    }
}
