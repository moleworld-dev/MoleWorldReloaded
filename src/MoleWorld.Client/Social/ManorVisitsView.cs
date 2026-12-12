using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Text.Json;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Profile;
using MoleWorld.Client.Regions;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.Resources;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Social;

internal sealed partial class ManorVisitsView(ResourceManager resources, RenderContext render, UiManager ui, FontCatalog fonts,
    Action save, FriendPraises praises, Action<VisitDestination,DateTimeOffset> praise, FriendVisitors visitors, Action<int> playSound,
    Func<string, GoldenIslandGuestView?> openGuestIsland) : IDisposable
{
    private enum Page { Contacts, Lele, Estate }
    private readonly FriendsVillageView contacts = new(ui, fonts, visitors, save, playSound);
    private static readonly Rect Claim = new(645, 648, 188, 48);
    private static readonly Vector2 ScreenCenter = new(512, 384);
    private readonly Dictionary<VisitDestination, GuestEstate> estates = [];
    private Page page;
    private VisitDestination guest;
    private LocalNeighbor? neighbor => LocalNeighbors.Get(guest);
    private bool visitingNeighborFriend;
    private ResidentMessageBox? friendNotice;
    private string? lockedFlight;
    private bool winter => guest == VisitDestination.Winter || neighbor?.Map == "Manor_winter_scene";
    private bool visitingSilt => guest is VisitDestination.Summer or VisitDestination.Winter;
    private string? receipt;
    private DateTimeOffset? greetingStart;
    private ASpriteSheet? hero, ordinary;
    private int giftPage = -1;
    private static readonly Rect GiftShelf = new(696, 31, 132, 42), GiftPrev = new(249, 546, 113, 43),
        GiftNext = new(663, 546, 113, 43), GiftClose = new(435, 546, 151, 43);
    private Vector2 camera;
    private GuestEstate? estate;
    private bool canPan;

    internal Rect Viewport { get; private set; } = new(0, 0, ManorApp.Width, ManorApp.Height);
    private Rect controlsViewport = new(0, 0, ManorApp.Width, ManorApp.Height);
    private Rect Back => new(controlsViewport.X + 15, controlsViewport.Y + controlsViewport.Height - 104, 132, 104);
    private Rect AddFriendButton => AtTopLeft(new(163, 73, 60, 59));

    internal void SetViewport(Rect view, Rect? safeArea = null)
    {
        Rect controls = safeArea ?? view;
        if (view == Viewport && controls == controlsViewport) return;
        bool resized = view != Viewport;
        Viewport = view;
        controlsViewport = controls;
        contacts.SetViewport(view, controls);
        guestIsland?.SetViewport(view, controls);
        if (resized && estate != null) camera = ClampCamera(camera);
    }

    private Rect AtTopLeft(Rect bounds) => new(controlsViewport.X + bounds.X, controlsViewport.Y + bounds.Y, bounds.Width, bounds.Height);

    private Rect EstateViewport
    {
        get
        {
            if (estate == null) return Viewport;
            var world = estate.WorldBounds;
            world.X -= (int)MathF.Round(camera.X);
            world.Y -= (int)MathF.Round(camera.Y);
            return Viewport.Intersection(world);
        }
    }

    private Scenery.WinterSnow? snow;
    private double estateAnimationTime;
    internal int SnowflakeCount => snow?.Count ?? 0;
    internal void Update(float dt, FarmGame game, DateTimeOffset now)
    {
        if (guestIsland != null) { guestIsland.Update(dt,now); return; }
        snow?.Update(dt);
        if (page == Page.Contacts) contacts.Update(dt);
        if (page == Page.Estate)
        {
            estateAnimationTime += dt;
            UpdateGuestWatering(dt,game,now);
            UpdateGuestSweeps(dt);
            UpdateGuestAnimalCare(dt);
        }
    }
    internal void Press(Vector2 p, FarmGame game)
    {
        pressedAnimal = null;
        canPan = false;
        if (!ManorHud.Inside(Viewport, p)) return;
        if (guestIsland != null) { canPan = guestIsland.CanPanFrom(p); return; }
        if (page != Page.Estate || estate == null || flightOffered || friendNotice != null || giftPage >= 0 ||
            !ManorHud.Inside(EstateViewport, p) || ManorHud.Inside(Back, p) ||
            ManorHud.Inside(AtTopLeft(ManorHud.UserBoardBounds), p) || ManorHud.Inside(AtTopLeft(PraiseHeart), p) ||
            (CanInviteNeighbor(game) && ManorHud.Inside(AddFriendButton, p)) ||
            (visitingSilt && game.BouquetsForSilt.Count > 0 && ManorHud.Inside(GiftShelf, p)))
            return;
        canPan = true;
        PressGuestAnimal(p);
    }
    internal bool Pan(Vector2 delta)
    {
        if (!canPan) return true;
        if (guestIsland != null) { guestIsland.Pan(delta); return true; }
        if (flightOffered || friendNotice != null) return false;
        if (page != Page.Estate || estate == null || giftPage >= 0) return false;
        pressedAnimal = null;
        camera = ClampCamera(camera - delta);
        return true;
    }

    internal bool VisitedEstate { get; private set; }
    internal bool UsesLegacyPointer => page != Page.Contacts;
    internal bool HasMenuControls => guestIsland == null && !flightOffered && (page != Page.Contacts || !contacts.Editing);

    internal int ControlRevision(FarmGame game, DateTimeOffset now) => HashCode.Combine(
        page, guest, giftPage, contacts.ControlRevision, friendNotice, game.BouquetsForSilt.Count,
        page == Page.Lele && game.CanClaimLeleGift(now), CanInviteNeighbor(game));

    internal void AddControls(FarmGame game, Func<DateTimeOffset> clock, UiNode root,
        Func<UiNode, Rect, string, Func<bool>, bool, UiButtonNode> add)
    {
        void Add(Rect area, string label, Func<bool> action) => add(root, area, label, action, false);

        if (friendNotice is {} notice)
        {
            Add(notice.ConfirmBounds, "确定", () => { CloseFriendNotice(); return false; });
            return;
        }
        if (page == Page.Contacts)
        {
            contacts.AddControls(root, (parent, area, label, action, focusable) =>
                add(parent, area, label, () => Enter(action(), game), focusable));
            return;
        }
        if (page == Page.Estate && giftPage >= 0)
        {
            Add(GiftClose, "关闭获赠花艺", () => { giftPage = -1; return false; });
            if (giftPage > 0) Add(GiftPrev, "上一页", () => { giftPage--; return false; });
            if ((giftPage + 1) * 4 < game.BouquetsForSilt.Count)
                Add(GiftNext, "下一页", () => { giftPage++; return false; });
            return;
        }
        Add(Back, "返回好友庄园", () => GoBack(game));
        if (CanInviteNeighbor(game))
            Add(AddFriendButton, "添加好友", () => { InviteNeighbor(game); return false; });
        if (page == Page.Estate)
        {
            Add(AtTopLeft(PraiseHeart), "赞赏庄园", () => { praise(guest, clock()); return false; });
            if (visitingSilt && game.BouquetsForSilt.Count > 0)
                Add(GiftShelf, "获赠花艺", () => { giftPage = 0; return false; });
        }
        else if (page == Page.Lele)
        {
            Add(WaterLele, "帮摩乐乐浇水", () => { OpenEstate(VisitDestination.Lele); return false; });
            if (game.CanClaimLeleGift(clock()))
                Add(Claim, "领取礼物", () => { ClaimGift(game, clock()); return false; });
        }
    }

    internal void Open(ManorContent content, FarmGame game)
    {
        VisitedEstate = false;
        page = Page.Contacts;
        giftPage = -1;
        contacts.Open(content,game);
        if (lockedFlight == null)
        {
            using var messages = JsonDocument.Parse(content.Data("TravelMessages"));
            lockedFlight = messages.RootElement[0].GetString();
        }
        receipt = null;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, PlayerPortraits portraits, DateTimeOffset now)
    {
        g.SetColorizeImages(false);
        if (guestIsland != null)
        {
            guestIsland.Draw(g,hud,now);
            contacts.DrawGuestBoard(g,hud,content,portraits,guest,now);
            return;
        }
        if (page == Page.Estate)
        {
            if (estate is null)
            {
                if (!estates.TryGetValue(guest, out estate))
                {
                    var (map,tile) = guest switch
                    {
                        VisitDestination.Lele => ("Manor_home",new Tile(90,19)),
                        VisitDestination.Winter => ("Manor_winter_scene",new Tile(152,12)),
                        _ => ("Manor_scene",new Tile(65,28))
                    };
                    estate = new GuestEstate(content.Data(neighbor?.Map ?? map), tile);
                    estates.Add(guest, estate);
                }
                camera = ClampCamera(estate.Scene.Center(estate.Scene.Map.Spawn) - ScreenCenter);
                if (neighbor == null || visitingNeighborFriend) BeginGuestSweeps(game,now);
                BeginGuestAnimalCare(game,now);
            }
            g.SetColor(new Color(147, 183, 103));
            g.FillRect(Viewport);
            g.PushState();
            g.ClipRect(EstateViewport);
            estate.Draw(g, content, camera, EstateViewport, neighbor == null ? GetWaterTowerActor(content) : null, estateAnimationTime);
            DrawGuestSweeps(g,content);
            DrawGuestWatering(g,hud,content,game,now);
            DrawGuestAnimalCare(g,content);
            snow?.Draw(g, camera.X, Viewport.Y);
            g.PopState();
            DrawPraiseBoard(g, content, now);
            contacts.DrawGuestBoard(g,hud,content,portraits,guest,now);
            if (CanInviteNeighbor(game)) g.DrawImage(content.Picture("FriendInviteAdd"),AddFriendButton.X,AddFriendButton.Y);
            g.DrawImage(content.Picture("FriendsReturn"), Back.X, Back.Y);
            if (visitingSilt && game.BouquetsForSilt.Count > 0) hud.Button(g, GiftShelf, "获赠花艺");
            if (giftPage >= 0) DrawGiftShelf(g, hud, content, game);
            if (flightOffered) DrawGuestFlight(g,hud,content);
            if (friendNotice != null)
            {
                ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
                friendNotice.Draw(g,hud,content);
            }
            return;
        }

        if (page == Page.Lele)
        {
            Image backdrop = content.Picture("StoryTheme_2");
            int first = (int)Math.Floor(Viewport.X / (double)backdrop.Width);
            int last = (int)Math.Floor((Viewport.X + Viewport.Width - 1) / (double)backdrop.Width);
            for (int i = first; i <= last; i++)
                FriendsVillageView.DrawBackdropTile(g, backdrop, Viewport, i * backdrop.Width, flip: (i & 1) != 0);
            bool available = game.CanClaimLeleGift(now);
            bool transformed = available || receipt is not null;
            if (transformed)
            {
                if (hero is null)
                {
                    using var stream = new MemoryStream(content.Data("SocialLeleAnimation"), false);
                    hero = ASpriteSheet.Load(stream, content.Picture("SocialLeleSheet"));
                }
                greetingStart ??= now;
                hero.Draw(g, receipt is null ? 1 : 0, (now - greetingStart.Value).TotalSeconds,
                    387, 261, 3.3f, loop: receipt is null);
            }
            else
            {
                if (ordinary == null)
                {
                    using var stream = new MemoryStream(content.Data("SocialMoleleAnimation"),false);
                    ordinary = ASpriteSheet.Load(stream,content.Picture("SocialMoleleSheet"));
                }
                greetingStart ??= now;
                ordinary.Draw(g,0,(now-greetingStart.Value).TotalSeconds,378,226,3.3f);
            }
            g.DrawImage(content.Picture("DialogBack"), 22, 505, 980, 249);
            hud.Text(g, transformed ? "乐乐侠" : "摩乐乐", 201, 543, 28, ManorHud.Brown);
            string line = receipt ?? (available
                ? "来啦！要看看我给你准备的礼物吗？"
                : game.LastGiftUtc.HasValue ? "今天的礼物已经送到啦！明天再来找我玩吧。"
                : "等庄园再长大一点，我就给你准备礼物！");
            hud.Wrap(g, line, new(201, 591, 637, 56), 22, ManorHud.Ink);
            if (available) hud.Button(g, Claim, "领取礼物", true);
            hud.Button(g, WaterLele, "帮摩乐乐浇水");
            g.DrawImage(content.Picture("FriendsReturn"), Back.X, Back.Y);
            return;
        }

        contacts.Draw(g, hud, content, game, portraits, now);
    }

    internal bool Tap(Vector2 point, FarmGame game, DateTimeOffset now)
    {
        if (!ManorHud.Inside(Viewport, point)) return false;
        if (friendNotice != null) return false;
        if (guestIsland != null) { if (guestIsland.Tap(point,now)) guestIsland = null; return false; }
        if (flightOffered) { GuestFlightTap(point); return false; }
        if (page == Page.Estate && giftPage >= 0) return false;
        if (page == Page.Contacts) return Enter(contacts.TapSearch(point), game);
        if (page == Page.Estate && (!ManorHud.Inside(EstateViewport, point) ||
            ManorHud.Inside(AtTopLeft(ManorHud.UserBoardBounds), point))) return false;
        if (page == Page.Estate && ReleaseGuestAnimal(game,now)) return false;
        if (page == Page.Estate && WaterFlagTap(point,game,now)) return false;
        if (page == Page.Estate && SweepFlagTap(point,game,now)) return false;
        if (page == Page.Estate && ManorHud.Inside(ManorApp.MainlandPlaneZone,point+camera))
        { OfferNeighborFlight(); return false; }
        if (page == Page.Estate && estate is not null)
            camera = ClampCamera(camera + point - ScreenCenter);
        return false;
    }

    internal bool Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (friendNotice != null) { if (friendNotice.Key(key).HasValue) CloseFriendNotice(); return false; }
        if (guestIsland != null) { if (guestIsland.Key(key,now)) guestIsland = null; return false; }
        if (flightOffered) { GuestFlightKey(key); return false; }
        if (page == Page.Estate && giftPage >= 0)
        {
            if (key is KeyCode.Back or KeyCode.Escape or KeyCode.Return) giftPage = -1;
            else if (key is KeyCode.Next or KeyCode.Right) giftPage = Math.Min((game.BouquetsForSilt.Count - 1) / 4, giftPage + 1);
            else if (key is KeyCode.Prior or KeyCode.Left) giftPage = Math.Max(0, giftPage - 1);
            return false;
        }
        if (page == Page.Estate && key == (KeyCode)'L') { praise(guest, now); return false; }
        if (page == Page.Estate && key == (KeyCode)'T' && estate != null) { camera = ClampCamera(Vector2.Zero); return false; }
        if (page == Page.Estate && key == KeyCode.Space && TryWaterGuestTower(game,now)) return false;
        if (page == Page.Estate && key == (KeyCode)'C' && VisibleSweepFlags.Count > 0 &&
            SweepFlagTap(VisibleSweepFlags[0].Point,game,now)) return false;
        if (page == Page.Estate && visitingNeighborFriend && key == KeyCode.Return && AnimalCareFlags is { Count: > 0 } soap)
        {
            PressGuestAnimal(soap.MinBy(f => Vector2.DistanceSquared(f.Point, ScreenCenter)).Point);
            ReleaseGuestAnimal(game,now);
            return false;
        }
        if (page == Page.Estate && visitingSilt && game.BouquetsForSilt.Count > 0 && key is KeyCode.Return or KeyCode.Space)
        { giftPage = 0; return false; }
        if (CanInviteNeighbor(game) && key is KeyCode.Return or KeyCode.Space) { InviteNeighbor(game); return false; }
        if (page == Page.Contacts) return Enter(contacts.Key(key),game);
        if (page == Page.Lele && key == KeyCode.Right) { OpenEstate(VisitDestination.Lele); return false; }
        if (key is KeyCode.Back or KeyCode.Escape) return GoBack(game);
        if (page == Page.Estate)
        {
            Vector2 move = key switch
            {
                KeyCode.Left => new(-160, 0), KeyCode.Right => new(160, 0),
                KeyCode.Up => new(0, -100), KeyCode.Down => new(0, 100), _ => default
            };
            if (estate is not null) camera = ClampCamera(camera + move);
        }
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            if (page == Page.Lele) ClaimGift(game, now);
        }
        return false;
    }

    private bool Enter(VisitDestination destination, FarmGame game)
    {
        if (destination == VisitDestination.None) return false;
        if (destination == VisitDestination.Home) return true;
        if (destination == VisitDestination.Lele)
        {
            receipt = null;
            greetingStart = null;
            page = Page.Lele;
            return false;
        }
        OpenEstate(destination);
        if (neighbor is {} resident) visitingNeighborFriend = contacts.OpeningFriend(resident.Key);
        string? owner = visitingSilt ? "silt" : neighbor?.Key;
        if (owner != null)
        {
            var revision = game.Revision;
            game.RecordDailyVisit(owner);
            if (game.Revision != revision) save();
        }
        return false;
    }

    private void OpenEstate(VisitDestination destination)
    {
        VisitedEstate = true;
        guest = destination;
        visitingNeighborFriend = false;
        friendNotice = null;
        estate = null;
        estateAnimationTime = 0;
        ResetGuestWatering();
        snow = winter ? new(resources, render, ManorApp.Width, ManorApp.Height) : null;
        page = Page.Estate;
    }

    private bool CanInviteNeighbor(FarmGame game) =>
        page == Page.Estate && neighbor is {} resident && !game.IsNeighborFriend(resident.Key);

    private void InviteNeighbor(FarmGame game)
    {
        if (neighbor == null || !game.AddNeighborFriend(neighbor.Key)) return;
        playSound(37);
        friendNotice = ResidentMessageBox.Notice(contacts.InvitationSent);
        save();
    }

    private void CloseFriendNotice()
    {
        friendNotice = null;
        playSound(37);
    }

    private void OfferNeighborFlight()
    {
        if (neighbor is { Level: < 18 })
        {
            playSound(32);
            friendNotice = ResidentMessageBox.Notice(lockedFlight!);
        }
        else OfferGuestFlight();
    }

    private void DrawGiftShelf(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game)
    {
        ManorHud.ShadeViewport(g, new(43, 35, 25, 150));
        ManorHud.Panel(g, new(202, 150, 621, 470), ManorHud.Brown, ManorHud.Cream);
        hud.Text(g, "丝尔特收到的花艺", 251, 185, 29, ManorHud.Ink);
        var gifts = game.BouquetsForSilt.OrderBy(pair => pair.Key).Skip(4 * giftPage).Take(4).ToArray();
        for (int i = 0; i < gifts.Length; i++)
        {
            var (id, count) = gifts[i];
            int x = 236 + i % 2 * 279, y = 254 + i / 2 * 131;
            content.Catalog.World(id)?.Fit(g, content, new(x, y, 99, 99));
            hud.Text(g, ManorCatalog.Default.FindItem(id)!.Name, x + 107, y + 11, 21, ManorHud.Ink);
            hud.Text(g, content.Format($"收到 {count} 件"), x + 108, y + 51, 17, ManorHud.Brown);
        }
        if (giftPage > 0) hud.Button(g, GiftPrev, "上一页");
        if (4 * giftPage + 4 < game.BouquetsForSilt.Count) hud.Button(g, GiftNext, "下一页");
        hud.Button(g, GiftClose, "返回庄园");
    }

    private bool GoBack(FarmGame game)
    {
        if (page == Page.Contacts) return true;
        if (page == Page.Estate)
        {
            game.EndNpcHouseSweeps();
            ResetGuestSweeps();
            EndGuestAnimalCare(game);
        }
        if (page == Page.Estate && guest == VisitDestination.Lele)
        {
            ResetGuestWatering();
            page = Page.Lele;
            return false;
        }
        if (page == Page.Estate && visitingSilt && game.VisitNpcManor()) save();
        snow?.Dispose();
        snow = null;
        ResetGuestWatering();
        page = Page.Contacts;
        contacts.Resume();
        return false;
    }

    public void Dispose() { snow?.Dispose(); contacts.Dispose(); }

    private void ClaimGift(FarmGame game, DateTimeOffset now)
    {
        if (game.ClaimLeleGift(now))
        {
            receipt = game.Status;
            greetingStart = now;
            save();
        }
    }

    private Vector2 ClampCamera(Vector2 point) => ManorApp.ClampToMapViewport(point, Viewport, estate!.WorldBounds);

    private sealed class GuestEstate
    {
        private readonly record struct BedCrop(int Id, Vector2 Foot);
        private readonly record struct GuestSprite(SceneSprite Sprite, BedCrop? Crop);
        private readonly GuestSprite[] sprites;
        internal ManorScene Scene { get; }
        internal Rect WorldBounds => new(0, 0, Scene.PixelWidth, Scene.PixelHeight);

        internal Vector2 TowerFoot { get; }
        internal GuestHouse[] Houses { get; }
        internal GuestAnimal[] Animals { get; }

        internal GuestEstate(byte[] data, Tile towerSite)
        {
            Scene = ManorScene.Load(data);
            TowerFoot = Scene.Center(towerSite) + new Vector2(0,Scene.TileHeight * .5f);
            // Player land is mutable. The guest always shows the beds and crops archived in the IPA.
            using var doc = JsonDocument.Parse(data);
            Houses = ReadGuestHouses(doc.RootElement,Scene.TileWidth,Scene.TileHeight);
            Animals = ReadGuestAnimals(doc.RootElement,Scene.TileHeight);
            var beds = doc.RootElement.GetProperty("plots").EnumerateArray().Select(row =>
            {
                int id = row.GetProperty("objectId").GetInt32();
                var foot = new Vector2(row.GetProperty("footX").GetSingle(), row.GetProperty("footY").GetSingle());
                var sprite = new SceneSprite($"Manor_sprites_object_{id}",
                    new(row.GetProperty("left").GetInt32(), row.GetProperty("top").GetInt32(), 0, 0),
                    false, row.GetProperty("depth").GetSingle());
                return new GuestSprite(sprite, new(row.GetProperty("sourceCropId").GetInt32(), foot));
            });
            sprites = Scene.Objects.Select(s => new GuestSprite(s, null)).Concat(beds)
                .OrderBy(entry => entry.Sprite.Depth).ToArray();
        }

        internal void Draw(DrawingContext g, ManorContent content, Vector2 offset, Rect view, ASpriteSheet? tower, double time)
        {
            foreach (var tile in Scene.Background) DrawSprite(tile);
            foreach (var ground in Scene.Ground) DrawSprite(ground);
            bool towerDrawn = tower == null;
            foreach (var entry in sprites)
            {
                if (!towerDrawn && entry.Sprite.Depth >= TowerFoot.Y - 1.5f * Scene.TileHeight) DrawTower();
                DrawSprite(entry.Sprite);
                if (entry.Crop is not { Id: > 0 } crop) continue;
                Vector2 foot = crop.Foot - offset;
                if (foot.X < view.X - 160 || foot.X > view.X + view.Width + 160 ||
                    foot.Y < view.Y - 20 || foot.Y > view.Y + view.Height + 172) continue;
                if ((content.Catalog.Stage(crop.Id, "mature") ?? content.Catalog.World(crop.Id)) is not {} art) continue;
                art.Draw(g, content, new((int)foot.X - art.Source.Width / 2, (int)foot.Y - art.Source.Height,
                    art.Source.Width, art.Source.Height));
            }
            if (!towerDrawn) DrawTower();

            void DrawTower()
            {
                towerDrawn = true;
                var foot = TowerFoot - offset;
                tower!.Draw(g,0,0,foot.X + 12,foot.Y + 19);
            }

            void DrawSprite(SceneSprite sprite)
            {
                Rect dest = sprite.Bounds;
                dest.X -= (int)Math.Round(offset.X);
                dest.Y -= (int)Math.Round(offset.Y);
                if (dest.X >= view.X + view.Width || dest.Y >= view.Y + view.Height) return;
                if (dest.Width > 0 && (dest.X + dest.Width <= view.X || dest.Y + dest.Height <= view.Y)) return;
                Image im = content.Picture(sprite.ImageId);
                if (dest.Width == 0) { dest.Width = im.Width; dest.Height = im.Height; }
                g.DrawImageMirror(im, dest, new(0, 0, im.Width, im.Height), sprite.Flip);
                if (Scenery.ManorScenery.IsLadybug(sprite.ObjectId))
                    Scenery.ManorScenery.DrawLadybugWing(g, content, sprite.ObjectId, Scenery.ManorScenery.RestingLadybugFrame(time),
                        new(dest.X + dest.Width * .5f, dest.Y + dest.Height * .5f), sprite.Flip, 0);
            }
        }
    }
}
