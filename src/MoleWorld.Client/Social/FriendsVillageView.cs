using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Profile;
using MoleWorld.Simulation;
using System.Text.Json;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using WindEngine.UI.Scrolling;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Social;

internal enum VisitDestination { None, Home, Lele, Summer, Winter, Neighbor1, Neighbor2, Neighbor3, Neighbor4, Neighbor5, Neighbor6 }

internal sealed partial class FriendsVillageView(UiManager ui, FontCatalog fonts, FriendVisitors visitors, Action save, Action<int> playSound) : IDisposable
{
    private enum Section { Friends, Recommended, Featured, Visitors, Search }
    private enum Sign { Own, Recommend, Featured, Visitors, Lele, Summer, Winter, Neighbor1, Neighbor2, Neighbor3, Neighbor4, Neighbor5, Neighbor6 }
    private static readonly Sign[] Friends = [Sign.Own, Sign.Recommend, Sign.Featured, Sign.Visitors, Sign.Lele, Sign.Summer, Sign.Winter];
    private static readonly Sign[] Local = [Sign.Lele, Sign.Summer, Sign.Winter];
    private static readonly Sign[] Neighbors = [Sign.Neighbor1,Sign.Neighbor2,Sign.Neighbor3,Sign.Neighbor4,Sign.Neighbor5,Sign.Neighbor6];
    private static readonly (int X, int Y)[] Slots = [(145,336),(0,10),(390,10),(545,336),(790,10),(945,336),(1194,10),
        (1345,336),(1594,10),(1745,336),(1994,10),(2145,336),(2394,10)];
    private FarmGame player = null!;
    internal bool OpeningFriend(string key) => (section is Section.Friends or Section.Search) && player.IsNeighborFriend(key);
    private static LocalNeighbor Neighbor(Sign sign) => LocalNeighbors.All[(int)sign - (int)Sign.Neighbor1];
    private Rect viewport = new(0, 0, ManorApp.Width, ManorApp.Height);
    private Rect controlsViewport = new(0, 0, ManorApp.Width, ManorApp.Height);
    private int ViewRight => viewport.X + viewport.Width;
    private int RightOffset => controlsViewport.X + controlsViewport.Width - ManorApp.Width;
    private Rect SearchBox => new(724 + RightOffset, 39 + controlsViewport.Y, 220, 40);
    private Rect SearchButton => new(951 + RightOffset, 24 + controlsViewport.Y, 65, 60);
    private Rect Back => new(controlsViewport.X + 5, controlsViewport.Y + controlsViewport.Height - 104, 132, 104);
    private Rect SearchPlaque => new(684 + RightOffset, controlsViewport.Y, 340, 89);
    private Section section;
    private Sign[] signs = Friends;
    private FriendVisit[] visibleVisitors = [];
    private float visitorGlowSeconds;
    private readonly UiScrollViewNode scroll = new()
    {
        Layout = UiLayoutSpec.Fill(),
        InertiaEnabled = false,
        BounceEnabled = false,
        DragScrollThreshold = 7,
        TouchDragScrollThreshold = 7,
        FocusBringIntoViewMargin = new(20, 0, 20, 0)
    };
    private readonly List<UiButtonNode> signButtons = [];
    private int pressed = -1;
    private int Offset => (int)MathF.Round(scroll.ScrollX);
    private int menuRevision;
    private string query = "";
    private ManorContent activeContent = null!;
    private FriendSearchField? field;
    private sealed record Resident(string Name, int Level, int Icon, int ArchiveId);
    private readonly Dictionary<Sign, Resident> residents = [];
    internal bool Editing => this.field != null;
    internal string InvitationSent { get; private set; } = "";

    internal void SetViewport(Rect view, Rect safeArea)
    {
        viewport = view;
        controlsViewport = safeArea;
        field?.SetViewport(view, SearchBox);
    }

    internal void Open(ManorContent content, FarmGame game)
    {
        activeContent = content;
        player = game;
        LoadProfiles(content);
        Reset();
    }
    private void Reset()
    {
        CloseField();
        query = "";
        plaqueDialog = null;
        Show(Section.Friends);
    }

    internal void Resume()
    {
        if (section == Section.Visitors && visitors.HasUnread) Show(Section.Visitors);
    }

    private void Show(Section next)
    {
        menuRevision++;
        section = next;
        visibleVisitors = next == Section.Visitors ? visitors.Recent.ToArray() : [];
        signs = next switch
        {
            Section.Friends => [.. Friends, .. Neighbors.Where(s => player.IsNeighborFriend(Neighbor(s).Key))],
            Section.Recommended => [Sign.Lele, .. Neighbors.Where(s => !player.IsNeighborFriend(Neighbor(s).Key))],
            Section.Featured => [Sign.Summer, Sign.Winter],
            Section.Visitors => visibleVisitors.Select(visit => visit.Destination switch
            {
                VisitDestination.Lele => Sign.Lele, VisitDestination.Summer => Sign.Summer, VisitDestination.Winter => Sign.Winter,
                _ => throw new InvalidOperationException("A visitor card requires a resident's village.")
            }).ToArray(),
            Section.Search => Local.Concat(Neighbors).Where(s => Name(s).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                activeContent.Text(Name(s)).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                residents.TryGetValue(s,out var person) && person.ArchiveId.ToString() == query).ToArray(),
            _ => []
        };
        scroll.SetScrollOffset(0, 0);
        visitorGlowSeconds = 0;
        pressed = -1;
        if (next == Section.Visitors && visitors.MarkRead()) save();
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, PlayerPortraits portraits, DateTimeOffset now)
    {
        g.ColorizeImages = false;
        LoadProfiles(content);
        const int tileWidth = ManorApp.Width;
        int offset = Offset;
        int first = (int)Math.Floor((viewport.X + offset) / (double)tileWidth);
        int last = (int)Math.Floor((ViewRight + offset - 1) / (double)tileWidth);
        for (int i = first; i <= last; i++)
        {
            var ground = content.Contacts.Get($"FriendsGround{Math.Clamp(i, 0, 7)}");
            DrawBackdropTile(g, ground, viewport, i * tileWidth - offset, flip: i < 0 && (i & 1) != 0);
        }
        for (int i = 0; i < signs.Length; i++)
        {
            Sign sign = signs[i];
            Rect bounds = SignBounds(i);
            if (bounds.X > ViewRight || bounds.X + bounds.Width < viewport.X - 90) continue;
            bool own = sign == Sign.Own, person = IsPerson(sign);
            bool focused = i < signButtons.Count && signButtons[i].IsFocusVisible;
            int x = Slots[i].X - offset, bottom = 768 - Slots[i].Y;
            if (person)
            {
                int level = own ? game.Level : residents.GetValueOrDefault(sign)?.Level ?? 1;
                int grade = level > 20 ? 3 : 1;
                if (level > 15) Room(5003, 130, 196, grade);
                if (level > 5 || level == 1) Room(5002, 70, 166, grade);
                if (level > 10) Room(5004, 190, 136, grade);
                Room(5001, 130, 106, grade);
                Room(14001, 40, 164); Room(14001, 306, 162);
                if (level >= 6)
                {
                    Room(14002, 48, 157); Room(14002, 283, 170);
                    Room(14003, 63, 180); Room(14003, 289, 150);
                }
            }
            bool originalFeatured = section == Section.Featured && sign == Sign.Summer;
            string id = originalFeatured ? "FriendsFeaturedResident" : Art(sign);
            if (person && (pressed == i || focused)) id += "Down";
            var picture = content.Picture(id);
            if (sign == Sign.Visitors && visitors.HasUnread) DrawVisitorShine(g,content,bounds);
            g.DrawImage(picture, bounds.X, bounds.Y + bounds.Height - picture.Height);
            if (!person)
            {
                if (focused)
                {
                    g.Color = Color.White;
                    g.DrawRect(bounds.X + 4, bounds.Y + 4, bounds.Width - 8, bounds.Height - 8);
                }
                continue;
            }
            // FriendVillageUnit attaches the avatar and two labels to the menu item.
            int baseY = bounds.Y + bounds.Height;
            int avatar = own ? portraits.SelectedId : residents.GetValueOrDefault(sign)?.Icon ?? 14;
            if (originalFeatured)
                g.DrawImage(content.Picture("FriendsFeaturedIcon"),bounds.X+55,baseY-40-27,38,27);
            else if (section == Section.Visitors && sign == Sign.Lele)
                g.DrawImage(content.Picture("StoryFace_molele"),new Rect(bounds.X+55,baseY-40-32,32,32),new Rect(3,0,112,112));
            else
                portraits.Draw(g, avatar, new(bounds.X + 55, baseY - 40 - 32, 32, 32), now.TimeOfDay.TotalSeconds);
            string name = section == Section.Visitors && residents.TryGetValue(sign, out var resident) ? resident.Name : Name(sign);
            Center(own ? portraits.DisplayNickname : name, bounds.X + 90, baseY - 80, 125, IpadUi.FontHeight, literal: own);
            if (own || residents.ContainsKey(sign))
                Center($"LEVEL {(own ? game.Level : residents[sign].Level)}", bounds.X + 90, baseY - 58, 125, 16);
            if (section == Section.Visitors) DrawVisitDetails(g,hud,content,bounds,visibleVisitors[i],now);
            if (NeighborButton(i) is {} button) g.DrawImage(content.Picture(button.Art),button.Bounds.X,button.Bounds.Y);

            void Room(int item, int dx, int dy, int upgrade = 0)
            {
                if (content.Catalog.Structure(item, upgrade) is not {} region) return;
                int w = (int)Math.Round(region.Source.Width * .68), h = (int)Math.Round(region.Source.Height * .68);
                region.Draw(g, content, new(x + dx, bottom - dy - h, w, h));
            }
        }
        g.DrawImage(content.Picture("FriendsReturn"), Back.X, Back.Y);
        if (plaqueDialog?.IsNotice == true) { DrawPlaqueDialog(g,hud,content); return; }
        g.DrawImage(content.Picture("FriendsCount"), controlsViewport.X, controlsViewport.Y);
        var numbers = content.Picture("HudNumbers");
        string count = $"{Local.Length + Neighbors.Count(s => player.IsNeighborFriend(Neighbor(s).Key))}/30";
        for (int i = 0; i < count.Length; i++)
        {
            int glyph = count[i] - 32, columns = numbers.Width / 16;
            int left = (int)Math.Round(173 * .65 + (i - count.Length / 2.0) * 13.6);
            int right = (int)Math.Round(173 * .65 + (i + 1 - count.Length / 2.0) * 13.6);
            g.DrawImage(numbers, new Rect(controlsViewport.X + left, controlsViewport.Y + 24, right - left, 20),
                new Rect(glyph % columns * 16, glyph / columns * 20, 16, 20));
        }
        g.DrawImage(content.Contacts.Get("FriendsSearch"), SearchPlaque.X, SearchPlaque.Y);
        var locate = content.Picture("HudLocate");
        g.DrawImage(locate, 961 + RightOffset, 32 + controlsViewport.Y, (int)Math.Round(locate.Width * .8), (int)Math.Round(locate.Height * .8));
        if (field != null)
        {
            field.Draw(g);
            if (field.Feedback is { } message)
            {
                var hint = new Rect(SearchBox.X, SearchBox.Y + SearchBox.Height + 9, SearchBox.Width, 32);
                ManorHud.Panel(g, hint, ManorHud.Brown, ManorHud.Cream);
                hud.Text(g, message, hint.X + 8, hint.Y + 4, 15, ManorHud.Ink);
            }
        }
        else
        {
            g.Color = Color.White; g.FillRect(SearchBox.X, SearchBox.Y, SearchBox.Width, SearchBox.Height);
            hud.LiteralText(g, query == "" ? content.Text("米米号或昵称") : query, SearchBox.X + 6, SearchBox.Y + 7, 17, new(95,81,65));
        }
        if (section == Section.Search && signs.Length == 0)
        {
            g.DrawImage(content.Picture("FriendsResult"), 689 + RightOffset, 89 + controlsViewport.Y);
            Center("没有找到这位好友", 707 + RightOffset, 130 + controlsViewport.Y, 283, 20);
        }
        if (plaqueDialog != null) DrawPlaqueDialog(g,hud,content);

        void Center(string value, int x, int y, int width, int size, bool literal = false)
        {
            if (!literal) value = content.Text(value);
            while (size > 12 && hud.Font(size).StringWidth(value) > width) size--;
            hud.LiteralText(g, value, x + (width - hud.Font(size).StringWidth(value)) / 2, y, size, new(102,0,0));
        }
    }

    internal static void DrawBackdropTile(DrawingContext g, Image art, Rect view, int left, bool flip = false)
    {
        g.DrawImageMirror(art, new Rect(left, 0, art.Width, art.Height), new Rect(0, 0, art.Width, art.Height), flip);
        if (view.Y < 0)
            g.DrawImageMirror(art, new Rect(left, view.Y, art.Width, -view.Y), new Rect(0, 0, art.Width, 1), flip);
        int below = view.Y + view.Height - art.Height;
        if (below > 0)
            g.DrawImageMirror(art, new Rect(left, art.Height, art.Width, below), new Rect(0, art.Height - 1, art.Width, 1), flip);
    }

    private void DrawVisitorShine(DrawingContext g, ManorContent content, Rect bounds)
    {
        // FriendVillageUnit adds this node behind the entire sign, at (.5,.75) in bottom-up coordinates.
        float cx = bounds.X + bounds.Width * .5f, cy = bounds.Y + bounds.Height * .25f;
        var glow = content.Picture("FriendsVisitorShine");
        float angle = visitorGlowSeconds * (24 * MathF.PI / 180);
        var matrix = Transform2D.Identity;
        matrix.M00 = matrix.M11 = MathF.Cos(angle);
        matrix.M10 = MathF.Sin(angle);
        matrix.M01 = -matrix.M10;
        g.DrawImageMatrix(glow,ref matrix,new Rect(0,0,glow.Width,glow.Height),cx,cy);
        var star = content.Picture("FriendsVisitorStar");
        g.DrawImage(star,(int)MathF.Round(cx-star.Width*.5f),(int)MathF.Round(cy-star.Height*.5f));
    }

    private static void DrawVisitDetails(DrawingContext g, ManorHud hud, ManorContent content, Rect bounds, FriendVisit visit, DateTimeOffset now)
    {
        string time = VisitTime(content, visit.At, now);
        if (time.Length != 0)
        {
            const int size = 18;
            hud.Text(g,time,bounds.X + (bounds.Width - hud.TextWidth(time,size))*.5f,
                bounds.Y + bounds.Height*.32f - hud.LineHeight(size)*.5f,size,Color.Black);
        }
        if ((visit.Flags & FriendVisitors.Praised) == 0) return;
        // The first action badge sits eight pixels below the avatar's lower left corner.
        var badge = content.Picture("FriendsVisitorBadge");
        int left = bounds.X + 55, top = bounds.Y + bounds.Height - 32;
        g.DrawImage(badge,left,top);
        var heart = content.Picture("ProfileLike");
        g.DrawImage(heart,left + (badge.Width-heart.Width)/2,top + (badge.Height-heart.Height)/2);
    }

    internal static string VisitTime(ManorContent content, DateTimeOffset at, DateTimeOffset now)
    {
        long seconds = now.ToUnixTimeSeconds() - at.ToUnixTimeSeconds();
        return seconds switch
        {
            <= 0 => "",
            < 3600 => content.Format($"上次拜访：{seconds/60}分钟前"),
            < 86400 => content.Format($"上次拜访：{seconds/3600}小时前"),
            < 31 * 86400 => content.Format($"上次拜访：{seconds/86400}天前"),
            _ => "上次拜访：很久以前"
        };
    }

    private void LoadProfiles(ManorContent content)
    {
        if (residents.Count > 0) return;
        using var doc = JsonDocument.Parse(content.Data("FriendsResidents"));
        InvitationSent = doc.RootElement.GetProperty("strings").GetProperty("INVITE_FRIEND_SEND_SUCCESS").GetString()!;
        deleteFriendText = doc.RootElement.GetProperty("strings").GetProperty("DELETE_FRIEND_TIPS").GetString()!;
        foreach (var (sign, key) in new[] { (Sign.Summer,"summer"), (Sign.Winter,"winter") })
        {
            var r = doc.RootElement.GetProperty(key);
            residents.Add(sign,new(r.GetProperty("name").GetString()!,r.GetProperty("level").GetInt32(),
                r.GetProperty("icon").GetInt32(),r.GetProperty("archiveId").GetInt32()));
        }
        foreach (var sign in Neighbors)
        {
            var n = Neighbor(sign);
            residents.Add(sign,new(n.Name,n.Level,n.Icon,n.Number));
        }
    }

    internal void DrawGuestBoard(DrawingContext g, ManorHud hud, ManorContent content, PlayerPortraits portraits, VisitDestination destination, DateTimeOffset now)
    {
        LoadProfiles(content);
        Resident? guest = destination switch
        {
            VisitDestination.Lele => null,
            VisitDestination.Winter => residents[Sign.Winter],
            VisitDestination.Summer => residents[Sign.Summer],
            _ => residents[Neighbors[destination - VisitDestination.Neighbor1]]
        };
        var board = content.Picture("HudUserBoard");
        int x = controlsViewport.X + IpadUi.Userinfo.X, y = controlsViewport.Y + ManorApp.Height - IpadUi.Userinfo.Y;
        g.DrawImage(board,x,y);
        int bottom = y + board.Height;
        Rect icon = new(x+IpadUi.UserinfoIcon.X,bottom-IpadUi.UserinfoIcon.Y,47,47);
        if (guest == null)
            g.DrawImage(content.Picture("StoryFace_molele"),icon,new Rect(3,0,112,112));
        else portraits.Draw(g,guest.Icon,icon,now.TimeOfDay.TotalSeconds);
        hud.Text(g,guest?.Name ?? "摩乐乐",x+IpadUi.UserinfoName.X,bottom-IpadUi.UserinfoName.Y-hud.LineHeight(IpadUi.UserinfoFontSize)/2,
            IpadUi.UserinfoFontSize,new(102,0,0));
        if (guest == null) return;
        var digits = content.Picture("HudNumbers");
        int left = x + IpadUi.UserinfoLevel.X;
        foreach (char ch in $"LV{guest.Level}")
        {
            int glyph = ch - 32;
            g.DrawImage(digits,new Rect(left,bottom-IpadUi.UserinfoLevel.Y-10,16,20),new Rect(glyph%16*16,glyph/16*20,16,20));
            left += 16;
        }
    }

    private string Name(Sign sign) => sign switch
    {
        Sign.Lele => "摩乐乐", Sign.Summer => residents[sign].Name + "的夏日庄园", Sign.Winter => residents[sign].Name + "的冬日庄园",
        >= Sign.Neighbor1 => Neighbor(sign).Name, _ => ""
    };
    private static bool IsPerson(Sign sign) => sign is Sign.Own or >= Sign.Lele;
    private static string Art(Sign sign) => sign switch
    {
        Sign.Own => "FriendsOwn", Sign.Recommend => "FriendsRecommend", Sign.Featured => "FriendsFeatured",
        Sign.Visitors => "FriendsVisitors", _ => "FriendsOther"
    };
    private Rect SignBounds(int i)
    {
        var sign = signs[i];
        var (w, h) = sign switch { Sign.Own => (279,154), Sign.Recommend => (282,158), Sign.Featured => (282,170),
            Sign.Visitors => (282,174), _ => (273,147) };
        int y = Slots[i].Y - (section == Section.Friends && sign == Sign.Visitors ? 35 : 0);
        return new(Slots[i].X + 60 - Offset, 768 - y - (IsPerson(sign) ? 214 : 154) - h, w, h);
    }
    internal int ControlRevision => HashCode.Combine(menuRevision, plaqueDialog);

    internal void AddControls(UiNode root, Func<UiNode, Rect, string, Func<VisitDestination>, bool, UiButtonNode> add)
    {
        signButtons.Clear();
        pressed = -1;
        if (plaqueDialog == null)
        {
            // Map signs and their hit targets use the full scrolling viewport.
            int width = signs.Length < 3 ? viewport.Width :
                Math.Max(viewport.Width, Slots[signs.Length - 1].X + 390 - viewport.X);
            var content = new UiPanelNode { Layout = UiLayoutSpec.Absolute(0, 0, width, viewport.Height) };
            scroll.ClearChildren();
            scroll.AddChild(content);
            root.AddChild(scroll);
            foreach (var (bounds, label, action, signIndex) in SignControls())
            {
                var button = add(content, bounds with { X = bounds.X + Offset }, label, action, signIndex.HasValue);
                if (signIndex is not int index) continue;
                button.Navigation.TabIndex = index;
                button.PointerEventReceived += (_, pointer) =>
                {
                    if (pointer.Phase == UiPointerPhase.Down && pointer.Button == UiPointerButton.Primary) pressed = index;
                    else if (pressed == index && pointer.Phase is UiPointerPhase.Up or UiPointerPhase.Cancel) pressed = -1;
                };
                signButtons.Add(button);
            }
            for (int i = 0; i < signButtons.Count; i++)
            {
                var nav = signButtons[i].Navigation;
                nav.Left = nav.Up = signButtons[(i + signButtons.Count - 1) % signButtons.Count];
                nav.Right = nav.Down = signButtons[(i + 1) % signButtons.Count];
            }
            Rect search = SearchPlaque;
            root.AddChild(new UiPanelNode
            {
                Layout = UiLayoutSpec.Absolute(search.X - viewport.X, search.Y - viewport.Y, search.Width, search.Height),
                HitTestMode = UiHitTestMode.Self
            });
        }
        foreach (var (bounds, label, action) in FixedControls()) add(root, bounds, label, action, false);
    }

    private IEnumerable<(Rect Bounds, string Label, Func<VisitDestination> Action, int? SignIndex)> SignControls()
    {
        for (int i = 0; i < signs.Length; i++)
        {
            Sign sign = signs[i];
            string label = sign switch
            {
                Sign.Own => "返回自己的庄园", Sign.Recommend => "推荐好友", Sign.Featured => "特色庄园",
                Sign.Visitors => "最近访客", _ => activeContent.Format($"拜访{Name(sign)}")
            };
            yield return (SignBounds(i), label, () => Activate(sign), i);
        }
        for (int i = 0; i < signs.Length; i++)
        {
            int index = i;
            if (NeighborButton(index) is {} button)
                yield return (button.Bounds, button.Art == "FriendRemove" ? "删除好友" : "添加好友",
                    () => { OpenPlaqueDialog(index); return VisitDestination.None; }, null);
        }
    }

    private IEnumerable<(Rect Bounds, string Label, Func<VisitDestination> Action)> FixedControls()
    {
        if (plaqueDialog is {} notice)
        {
            yield return (notice.ConfirmBounds, "确定", () => { FinishPlaqueDialog(!notice.IsNotice); return VisitDestination.None; });
            if (!notice.IsNotice)
                yield return (notice.CancelBounds, "取消", () => { FinishPlaqueDialog(false); return VisitDestination.None; });
            yield break;
        }
        yield return (Back, "返回", GoBack);
        yield return (SearchBox, "按米米号或昵称搜索", () =>
        {
            if (field == null)
            {
                field = new(ui, fonts, SearchBox, query);
                field.SetViewport(viewport, SearchBox);
            }
            return VisitDestination.None;
        });
        yield return (SearchButton, "查找好友", () => { SubmitSearch(); return VisitDestination.None; });
    }

    internal VisitDestination TapSearch(Vector2 p)
    {
        if (!Editing || ManorHud.Inside(SearchBox, p)) return VisitDestination.None;
        if (ManorHud.Inside(SearchButton, p)) { SubmitSearch(); return VisitDestination.None; }
        CloseField();
        var controls = SignControls().Select(control => (control.Bounds, control.Label, control.Action)).Concat(FixedControls());
        return controls.LastOrDefault(control => ManorHud.Inside(control.Bounds, p)).Action?.Invoke() ?? VisitDestination.None;
    }

    internal VisitDestination Key(KeyCode key)
    {
        if (plaqueDialog != null) { FinishPlaqueDialog(plaqueDialog.Key(key)); return VisitDestination.None; }
        if (Editing)
        {
            if (key == KeyCode.Escape) CloseField();
            else if (key == KeyCode.Return && field!.Submitted) SubmitSearch();
            return VisitDestination.None;
        }
        if (key is KeyCode.Escape or KeyCode.Back) return GoBack();
        if (key is KeyCode.Return or KeyCode.Space && signs.Length > 0 && signButtons.All(button => !button.IsFocused))
            return Activate(signs[0]);
        if (key is KeyCode.Delete or (KeyCode)'A')
        {
            int focused = signButtons.FindIndex(button => button.IsFocusVisible);
            if (focused >= 0 && NeighborButton(focused) is {} button &&
                (key == KeyCode.Delete && button.Art == "FriendRemove" || key == (KeyCode)'A' && button.Art == "FriendRecommendAdd"))
                OpenPlaqueDialog(focused);
        }
        return VisitDestination.None;
    }
    internal void Update(float dt)
    {
        if (section == Section.Friends && visitors.HasUnread) visitorGlowSeconds = (visitorGlowSeconds + dt) % 15;
        if (field?.Submitted == true) SubmitSearch();
    }
    private void SubmitSearch()
    {
        if (field != null)
        {
            if (!field.ValidateSubmission()) return;
            query = field.Text.Trim();
        }
        CloseField();
        Show(query.Length == 0 ? Section.Friends : Section.Search);
    }
    private VisitDestination GoBack()
    {
        if (section == Section.Friends) return VisitDestination.Home;
        Reset();
        return VisitDestination.None;
    }
    private VisitDestination Activate(Sign sign)
    {
        switch (sign)
        {
            case Sign.Own: return VisitDestination.Home;
            case Sign.Lele: return VisitDestination.Lele;
            case Sign.Summer: return VisitDestination.Summer;
            case Sign.Winter: return VisitDestination.Winter;
            case >= Sign.Neighbor1: return VisitDestination.Neighbor1 + (sign - Sign.Neighbor1);
            case Sign.Recommend: Show(Section.Recommended); break;
            case Sign.Featured:
                Show(Section.Featured);
                player.OpenTutorialFriendRanking();
                break;
            case Sign.Visitors: Show(Section.Visitors); break;
        }
        return VisitDestination.None;
    }
    private void CloseField() { field?.Dispose(); field = null; }
    public void Dispose() => CloseField();
}
