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
        internal bool StartsAtSea => Target.Id is 33001 or 33002;
    }

    private bool editMode, roadOnly, editFlip, editDragging;
    private int returnStoreGroup;
    private IslandEditImage? editImage;
    private IslandTile editSite;
    private Vector2 editGrab;
    private enum IslandEditSource { Map, Store, Warehouse }
    private IslandEditSource editSource;
    private (IslandEditTarget Target, IslandTile Site, bool Flip, IslandEditSource Source)? lastCheckedEdit;
    private bool editIsLegal;
    private ResidentMessageBox? editNotice;
    private Action? editAnswer;
    internal bool InIslandEdit => editMode;
    internal IslandTile? IslandEditSite => editImage.HasValue ? editSite : null;
    internal bool HasIslandEditor => editMode || warehousePage!=IslandWarehousePage.Closed;
    private static readonly string[] EditImages=["EditConfirm","EditFlip","FieldDelete","EditStore","IslandStoreAll"];

    private void BeginIslandEdit()
    {
        DismissStoreOrigin();
        returnStoreGroup=storeGroup;storeGroup=-1;
        game.CancelPlacement(); follow=false; roadOnly=false; editMode=true;
        playUi(37);
    }

    private string EditText(string key) => content.Strings("IslandEditText")[key];

    private void BeginIslandPlacement(int id, IslandEditSource source)
    {
        follow = roadOnly = editFlip = editDragging = false;
        editMode = true;
        editSource = source;
        lastCheckedEdit = null;
        var plan = game.PendingBuild;
        editImage = plan != null && plan.Id == id
            ? new(new(id, default), plan.Art, plan.PixelsWide, plan.PixelsHigh, plan.Width, plan.Height)
            : DecorImage(id, default);
        if (editImage.Value.StartsAtSea)
        {
            // NewScenePorter.putWaterItem uses line 19, column 65. The imported map offsets columns by 46.
            editSite = new IslandTile(65 + 46, 19);
            CenterOn(editSite.Center + new Vector2(0, 15));
        }
        else editSite = EditFront(editImage.Value, IslandPick(camera + ViewportCenter));
    }

    private IslandTile EditFront(IslandEditImage item, IslandTile touch)
    {
        var front = PlacementGrid.Front(new(touch.X, touch.Y), (editFlip ? item.Rows : item.Columns) / 2,
            (editFlip ? item.Columns : item.Rows) / 2);
        return new(front.X, front.Y);
    }

    private bool ContinueIslandPlacement(IslandEditImage item)
    {
        int id = item.Target.Id;
        if (editSource == IslandEditSource.Store && game.CanBuyAnother(id))
        {
            game.ChooseDecor(game.Decor(id), fromStore: true);
            if (game.PendingPlacementId != id) return false;
        }
        else if (editSource != IslandEditSource.Warehouse || game.WarehouseStock.GetValueOrDefault(id) == 0) return false;

        editFlip = editDragging = false;
        lastCheckedEdit = null;
        if (item.StartsAtSea || game.Decor(id).BuildSeconds > 0)
        {
            BeginIslandPlacement(id, editSource);
            return true;
        }
        var last = editSite;
        foreach (var next in PlacementGrid.Neighbors(new(last.X, last.Y), item.Rows, item.Columns))
        {
            editSite = new(next.X, next.Y);
            if (EditLegal(item)) break;
            editSite = last;
        }
        CenterOn(editSite.Center + new Vector2(0, 15));
        return true;
    }

    private IslandEditImage DecorImage(int id,IslandTile site,bool flip=false,long constructionReady=0)
    {
        var d=game.Decor(id);
        return new(new(id,site),id==32020?"GoldenIslandCactus":d.Art,d.PixelsWide,d.PixelsHigh,d.Width,d.Height,d.Kind==4,
            Flipped:flip,ConstructionReady:constructionReady);
    }

    private IEnumerable<IslandEditImage> MapEditImages()
    {
        foreach(var item in game.State.Decor)
            if (!game.IsIslandAnimal(item.Id)) yield return DecorImage(item.Id,item.Site,item.Flipped,item.ConstructionReady);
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

    private int EditToolCount => editSource != IslandEditSource.Map || editImage is not {} e || !game.CanStoreEdit(e.Target) ? 3 :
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
        var key=(item.Target,editSite,editFlip,editSource);
        if(lastCheckedEdit!=key)
        {
            editIsLegal = editSource switch
            {
                IslandEditSource.Store => game.CanPlacePending(editSite, editFlip),
                IslandEditSource.Warehouse => game.CanPlaceWarehouse(item.Target.Id, editSite, editFlip),
                _ => game.CanMoveEdit(item.Target, editSite, editFlip)
            };
            lastCheckedEdit=key;
        }
        return editIsLegal;
    }

    private void ReleaseIslandEdit(bool cancelled=false)
    {
        editImage=null;editDragging=false;lastCheckedEdit=null;
        var source = editSource;
        if (source == IslandEditSource.Map) return;
        editSource = IslandEditSource.Map;
        editMode = false;
        if (!cancelled) return;
        if (source == IslandEditSource.Warehouse) ShowIslandWarehouse(IslandWarehousePage.Stock);
        else game.CancelPlacement();
    }

    private void IslandEditCommand(int index)
    {
        if(editImage is not {} item) return;
        var t=item.Target;
        if(index==0)
        {
            bool committed = editSource switch
            {
                IslandEditSource.Store => ConfirmIslandPurchase(item),
                IslandEditSource.Warehouse => game.PlaceWarehouse(t.Id, editSite, editFlip),
                _ => game.MoveEdit(t, editSite, editFlip)
            };
            if (!committed) return;
            playUi(40);
            if (!ContinueIslandPlacement(item)) ReleaseIslandEdit();
            return;
        }
        if(index==1) {if(t.Id is <14067 or >14070) {editFlip=!editFlip;playUi(39);} return;}
        if(index==2)
        {
            playUi(38);
            if(editSource != IslandEditSource.Map || !game.CanDeleteEdit(t)) {ReleaseIslandEdit(true);return;}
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

    private bool ConfirmIslandPurchase(IslandEditImage item)
    {
        var plan = game.PendingBuild;
        var decor = plan == null ? game.Decor(item.Target.Id) : null;
        var reward = decor is { BuildSeconds: 0 } ? game.PlacementYield(decor, Now()) : default;
        if (!game.ConfirmPlacement(editSite, editFlip)) return false;
        var center = editSite.Center + new Vector2(-18, 15 - 15 * (editFlip ? item.Columns : item.Rows));
        PlayIslandOutput(center, reward, plan?.Coins ?? decor!.Coins, decor?.Shells ?? 0);
        return true;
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
            if (editSource != IslandEditSource.Map) names[2] = "取消摆放";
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
            var touch = IslandPick(p + camera);
            if (game.EditCells(new(selected.Target.Id, editSite), editFlip).Contains(touch)) IslandEditCommand(0);
            else editSite = editSource == IslandEditSource.Map ? touch : EditFront(selected, touch);
            return;
        }
        foreach(var item in MapEditImages().Where(i=>!roadOnly || i.Road).OrderByDescending(i=>i.Depth))
        {
            if(!ManorHud.Inside(VisibleEditBounds(item,item.Target.Site,item.Flipped),p+camera) || !game.IsEditTarget(item.Target))continue;
            editImage=item;editSite=item.Target.Site;editFlip=item.Flipped;return;
        }
    }

    internal bool IslandEditDrag(Vector2 start,Vector2 point,bool begin)
    {
        if(InBranQuest || warehousePage!=IslandWarehousePage.Closed)return true;
        if(!editMode || editImage is not {} item)return false;
        if(editNotice!=null)return true;
        if(begin)
        {
            editDragging = game.EditCells(new(item.Target.Id, editSite), editFlip).Contains(IslandPick(start + camera)) ||
                editSource == IslandEditSource.Map && ManorHud.Inside(VisibleEditBounds(item, editSite, editFlip), start + camera);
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
        g.Color = tint;
        void Edge(Vector2 a,Vector2 b){for(int d=-2;d<=2;d++)g.DrawLine((int)a.X,(int)a.Y+d,(int)b.X,(int)b.Y+d);}
        Edge(front,right);Edge(right,back);Edge(back,left);Edge(left,front);
    }

    private void DrawIslandEdit(DrawingContext g,ManorHud hud,Rect terrain)
    {
        g.PushState();
        g.ClipRect(terrain);
        if(editImage is {} item)
        {
            bool legal = EditLegal(item);
            EditOutline(g,item,editSite,editFlip,legal?new Color(0,255,255):new Color(255,0,0));
            g.ColorizeImages = true;
            g.Color = legal ? new Color(0,255,255,192) : new Color(255,0,0,192);
            DrawEditObject(g,item,editSite,editFlip);
        }
        else if(roadOnly)foreach(var r in MapEditImages().Where(i=>i.Road))EditOutline(g,r,r.Target.Site,r.Flipped,new Color(0,255,255));
        if (editSource == IslandEditSource.Store) DrawIslandOutput(g);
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

    private bool IsDecorWorksite(IslandEditImage image) => image.ConstructionReady > 0;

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
