using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;
using WindEngine;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;

namespace MoleWorld.Client;

internal enum ManorCommand { None, Board, Fold, Profile, Residents, Friends, Build, FreeShells, Journal, Club, Events, Achievements, Service, Exchange }

// VillageMenuLayer and NewSceneVillageMenuLayer both check for 21 idle
// seconds, then move each visible control to its hidden position in 0.3s.
internal sealed class VillageMenuMotion
{
    private double idleTime;
    internal double Slide { get; private set; }
    internal int BoardOffset => -(int)Math.Round(Slide * ManorApp.Height * .35);
    internal void Wake() => idleTime = 0;
    internal void Update(double seconds, bool resting)
    {
        double previous = idleTime;
        if (resting) idleTime += seconds;
        else Wake();
        Slide = idleTime >= 21 ? Math.Min(1, Slide + (idleTime - Math.Max(previous, 21)) / .3)
            : Math.Max(0, Slide - seconds / .3);
    }
}

internal sealed partial class ManorHud
{
    private static readonly int BoardX = IpadUi.Userinfo.X, BoardY = 768 - IpadUi.Userinfo.Y;
    private const int BoardWidth = 223, BoardHeight = 148;
    private static readonly Rect Plaque = new(BoardX, BoardY, BoardWidth, BoardHeight);
    private static readonly Rect Handle = new(BoardX + (BoardWidth - 101) / 2, BoardY, 101, 27);
    private static readonly Rect PortraitHit = new(BoardX, BoardY + BoardHeight - 20 - 70, 2 * BoardWidth / 3, 70);
    private static readonly Rect Avatar = new(BoardX + IpadUi.UserinfoIcon.X, BoardY + BoardHeight - IpadUi.UserinfoIcon.Y, 47, 47);
    internal static Rect BoardPortrait => Avatar;
    internal static Rect UserBoardBounds => Plaque;
    internal static Rect UserBoardHandle(bool folded) => Handle with { Height = folded ? 27 : 47 };
    private static readonly (ManorCommand Command, string Image, Rect Bounds)[] Ribbons =
    [
        (ManorCommand.Club, "HomeClub", new(BoardX + 223, BoardY, 59, 82)),
        (ManorCommand.Events, "HomeEvents", new(BoardX + 223, BoardY + 82, 59, 66)),
        (ManorCommand.Achievements, "HomeAchievements", new(BoardX + 282, BoardY, 59, 82)),
        (ManorCommand.Service, "HomeService", new(BoardX + 282, BoardY + 82, 59, 66)),
        (ManorCommand.Exchange, "HomeExchange", new(BoardX + 341, BoardY, 59, 82)),
        (ManorCommand.Journal, "HomeLetter", new(BoardX + 175, BoardY + BoardHeight - 18, 53, 59))
    ];
    private static readonly Rect Workers = new(BoardX, BoardY + BoardHeight - 8, 165, 49);
    private static readonly (ManorCommand Command, string Image, Rect Bounds, int Slide)[] Signs =
    [
        (ManorCommand.Friends, "HudFriends", new(15, 664, 129, 104), 208),
        (ManorCommand.Build, "HudBuild", new(880, 664, 129, 104), 208),
        (ManorCommand.FreeShells, "HomeFreeShells", new(880, 583, 129, 104), 312)
    ];
    private static Rect AtY(Rect bounds, int offset) => new(bounds.X, bounds.Y + offset, bounds.Width, bounds.Height);

    private sealed class VillageButton(ManorCommand command, Func<Image>? image, Func<UiPointerEvent, bool> acceptsPointer) : UiButtonNode
    {
        internal ManorCommand Command => command;
        internal bool ShowArtwork { get; set; } = true;

        protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent e) =>
            (e.Phase == UiPointerPhase.Cancel || e.Button != UiPointerButton.Secondary && acceptsPointer(e)) &&
            base.OnPointerEvent(router, e);

        protected override void DrawSelf(DrawingContext g)
        {
            if (!ShowArtwork || image == null) return;
            var bounds = GetAbsoluteBounds();
            g.DrawImage(image(), (int)bounds.X, (int)bounds.Y);
        }
    }

    private UiRootHandle? village;
    private VillageButton? plaque, fold, portrait, workers;
    private VillageButton[]? ribbons, signs;
    private (Rect View, int Board, int Signs, int Shells, bool Folded)? villageLayout;

    internal void AttachVillage(UiManager manager, Func<bool> isInteractive, Func<UiPointerEvent, bool> acceptsPointer,
        Action<ManorCommand> activate)
    {
        // The caller supplies the safe viewport in the same coordinates used to draw the manor.
        var panel = new UiPanelNode();
        var root = new UiRoot(panel) { AutoUpdateViewportFromScreen = false, UpdateWithManager = true };
        root.BindHost(null, isInteractive, null, null);
        village = manager.AddRoot(root);

        // Controls are added in pointer hit order, from the plaque underneath to the signs on top.
        plaque = Add(ManorCommand.Board, "庄园资料");
        portrait = Add(ManorCommand.Profile, "个人资料");
        workers = Add(ManorCommand.Residents, "庄园居民");
        ribbons = Ribbons.Select(r => Add(r.Command, r.Command switch
        {
            ManorCommand.Club => "会员",
            ManorCommand.Events => "活动",
            ManorCommand.Achievements => "成就",
            ManorCommand.Service => "服务",
            ManorCommand.Exchange => "兑换",
            _ => "剧情日志"
        }, r.Image)).ToArray();
        fold = Add(ManorCommand.Fold, "收起或展开庄园资料", "HomeFold");
        signs = Signs.Select(s => Add(s.Command, s.Command switch
        {
            ManorCommand.Friends => "好友",
            ManorCommand.Build => "建造",
            _ => "免费贝壳"
        }, s.Image)).ToArray();

        VillageButton Add(ManorCommand command, string label, string? image = null)
        {
            var node = new VillageButton(command, image == null ? null : () => content.Picture(image), acceptsPointer)
            {
                AccessibleName = content.Text(label),
                AccessibilityInfoProvider = () => new(content.Text(label), AccessibilityRole.Button),
                Focusable = false,
                Activated = _ => activate(command)
            };
            panel.AddChild(node);
            return node;
        }
    }

    internal void LayoutVillage(Rect view)
    {
        int signSlide = (int)Math.Round(menuMotion.Slide * Signs[0].Slide);
        int shellSlide = (int)Math.Round(menuMotion.Slide * Signs[2].Slide);
        var layout = (view, BoardOffset, signSlide, shellSlide, BoardFolded);
        if (villageLayout == layout) return;
        villageLayout = layout;
        PlaceBoard(plaque!, Plaque);
        PlaceBoard(portrait!, Avatar.Union(PortraitHit));
        PlaceBoard(workers!, Workers);
        for (int i = 0; i < Ribbons.Length; i++) PlaceBoard(ribbons![i], Ribbons[i].Bounds);

        PlaceTopLeft(fold!, UserBoardHandle(BoardFolded));
        // The expanded board already includes the fold artwork.
        fold!.ShowArtwork = BoardFolded;
        for (int i = 0; i < Signs.Length; i++)
        {
            var sign = Signs[i];
            var node = signs![i];
            Rect bounds = sign.Bounds;
            int bottom = ManorApp.Height - bounds.Y - bounds.Height - (i == 2 ? shellSlide : signSlide);
            node.Layout = i == 0
                ? UiLayoutSpec.Anchored(0, 1, bounds.Width, bounds.Height, UiHorizontalAlignment.Left,
                    UiVerticalAlignment.Bottom).WithOffset(bounds.X, -bottom)
                : UiLayoutSpec.BottomRight(ManorApp.Width - bounds.X - bounds.Width, bottom, bounds.Width, bounds.Height);
        }
        village!.Root.UpdateViewport(view.X, view.Y, view.Width, view.Height);

        void PlaceBoard(VillageButton node, Rect bounds)
        {
            node.Visible = !BoardFolded;
            PlaceTopLeft(node, bounds);
        }

        void PlaceTopLeft(VillageButton node, Rect bounds) =>
            node.Layout = UiLayoutSpec.Absolute(bounds.X, bounds.Y + BoardOffset, bounds.Width, bounds.Height);
    }

    internal Rect VillageSignBounds(ManorCommand command)
    {
        for (int i = 0; i < Signs.Length; i++)
        {
            if (Signs[i].Command != command) continue;
            Rect bounds = signs![i].GetAbsoluteBounds().ToRect();
            Rect view = village!.Root.WidgetBounds;
            return bounds with { X = view.X + bounds.X, Y = view.Y + bounds.Y };
        }
        throw new ArgumentOutOfRangeException(nameof(command));
    }

    internal ManorCommand VillageCommandAt(Vector2 point)
    {
        var view = village!.Root.WidgetBounds;
        return village.Root.RootNode.HitTest(new(point.X - view.X, point.Y - view.Y)) is VillageButton button
            ? button.Command : ManorCommand.None;
    }

    internal bool HitVillage(Vector2 point) => village!.Root.IsPointVisible((int)point.X, (int)point.Y);

    internal void DrawVillage(DrawingContext g, Rect view, FarmGame game, string nickname, string? warning, DateTimeOffset now,
        Action<DrawingContext, Rect> drawPortrait)
    {
        LayoutVillage(view);
        if (!BoardFolded)
        {
            g.PushState();
            g.Translate(view.X, view.Y);
            DrawUserBoard(g, game, nickname, BoardOffset);
            drawPortrait(g, Portrait);
            g.PopState();
        }
        village!.Root.Draw(g);
        DrawVillageOverlays(g, view, game, warning, now);
    }

    internal bool BoardFolded { get; private set; }
    private readonly VillageMenuMotion menuMotion = new();
    private int BoardOffset => menuMotion.BoardOffset;
    internal Rect Portrait => AtY(Avatar, BoardOffset);
    internal void ToggleBoard()
    {
        BoardFolded = !BoardFolded;
        LayoutVillage(village!.Root.WidgetBounds);
    }
    internal void Wake() => menuMotion.Wake();
    internal void UpdateVillage(double seconds, bool resting) => menuMotion.Update(seconds, resting);


    private void DrawVillageOverlays(DrawingContext g, Rect view, FarmGame game, string? warning, DateTimeOffset now)
    {
        DrawBoostClocks(g, view, game.BoostCardRemainingSeconds(false, now), game.BoostCardRemainingSeconds(true, now), menuMotion.Slide, island: false);
        if (warning != null)
        {
            int bottom = view.Y + view.Height;
            g.DrawImage(content.Picture("HudMessagePaper"), 392, bottom - 72);
            Wrap(g, warning, new(402, bottom - 64, 220, 43), 16, Ink);
        }
    }

    internal void DrawBoostClocks(DrawingContext g, Rect view, long goldSeconds, long xpSeconds, double offset, bool island)
    {
        if (goldSeconds <= 0 && xpSeconds <= 0) return;
        g.PushState();
        g.Translate(view.X, view.Y + view.Height - ManorApp.Height);
        DrawClock(goldSeconds, "HudMultiplierGold", 404);
        DrawClock(xpSeconds, "HudMultiplierXp", 534);
        g.PopState();

        void DrawClock(long seconds, string icon, int top)
        {
            if (seconds <= 0) return;
            var image = content.Picture(icon);
            g.DrawImage(image, (int)Math.Round(9.5 - 2 * image.Width * offset), top);
            long hours = seconds / 3600;
            // VillageMenuLayer pads a two-digit hour to three columns. The island uses two.
            string clock = FormattableString.Invariant($"{(!island && hours is >= 10 and < 100 ? " " : "")}{hours:D2}:{seconds / 60 % 60:D2}:{seconds % 60:D2}");
            Text(g, clock, (100 - TextWidth(clock, 16)) / 2f - (float)(200 * offset),
                top + 89 + (21 - LineHeight(16)) / 2f, 16, new Color(80, 36, 1));
        }
    }


    internal void DrawUserBoard(DrawingContext g, FarmGame game, string nickname, int dy)
        => DrawUserBoard(g, nickname, dy, game.Level, game.Experience, game.Coins, game.BonusCurrency,
            game.AvailableResidentCount, game.ResidentCount, false);

    internal void DrawUserBoard(DrawingContext g, string nickname, int dy, int level, int experience, int coins,
        int shells, int availableWorkers, int totalWorkers, bool island)
    {
        g.DrawImage(content.Picture("HudWorkerBoard"), Workers.X, Workers.Y + dy);
        g.DrawImage(content.Picture("HudUserBoard"), BoardX, BoardY + dy);
        var mole = content.Picture(island ? "ResortWorker" : "HudMole");
        int workerY = Workers.Y + Workers.Height - IpadUi.Workerinfo.Y + dy;
        int mw = island ? mole.Width : (int)Math.Round(mole.Width * .8);
        int mh = island ? mole.Height : (int)Math.Round(mole.Height * .8);
        g.DrawImage(mole, Workers.X + 26 - mw / 2, Workers.Y + dy + Workers.Height / 2 + 6 - mh / 2, mw, mh);
        string workers = $"{availableWorkers}/{totalWorkers}";
        AtlasText(workers, Workers.X + IpadUi.Workerinfo.X - workers.Length * 16 * .9f / 2, workerY - 12, .9f, 1.2f);
        int bottom = BoardY + BoardHeight + dy;
        var name = IpadUi.UserinfoName;
        g.PushState();
        try
        {
            g.ClipRect(BoardX + name.X, bottom - name.Y - name.Height / 2, name.Width, name.Height + 1);
            Label(nickname, name, .5f);
        }
        finally { g.PopState(); }
        AtlasText($"LV{level}", BoardX + IpadUi.UserinfoLevel.X, bottom - IpadUi.UserinfoLevel.Y - 10, 1, 1);
        Center("HudXpTrack", IpadUi.UserinfoProgressBar);
        if (ManorCatalog.Default.LevelPercent(experience) is int percent)
        {
            Label($"{percent}%", IpadUi.UserinfoPercent, .5f);
            var img = content.Picture("HudXpFill");
            int w = img.Width * percent / 100;
            if (w > 0)
                g.DrawImage(img, new Rect(BoardX + IpadUi.UserinfoProgressBar.X - img.Width / 2,
                    bottom - IpadUi.UserinfoProgressBar.Y - img.Height / 2, w, img.Height), new Rect(0, 0, w, img.Height));
        }
        Center("HudGold", IpadUi.UserinfoGoldImage);
        Center("HudShell", IpadUi.UserinfoVipImage);
        int coinWidth = IpadUi.UserinfoVipImage.X - content.Picture("HudShell").Width / 2 - IpadUi.UserinfoGoldNum.X - 1;
        Label(coins.ToString(), IpadUi.UserinfoGoldNum, .8f, coinWidth);
        Label(shells.ToString(), IpadUi.UserinfoVipNum, .8f, BoardWidth - IpadUi.UserinfoVipNum.X - 12);

        void Label(string value, IpadUi.Placement entry, float anchorY, int maxWidth = int.MaxValue)
        {
            int size = IpadUi.UserinfoFontSize;
            while (size > 1 && maxWidth != int.MaxValue && TextWidth(value, size) > maxWidth) size--;
            LiteralText(g, value, BoardX + entry.X, bottom - entry.Y - (1 - anchorY) * entry.Height +
                (entry.Height - LineHeight(size)) / 2f, size, new Color(102, 0, 0));
        }
        void Center(string id, IpadUi.Placement entry)
        {
            var im = content.Picture(id);
            g.DrawImage(im, BoardX + entry.X - im.Width / 2, bottom - entry.Y - im.Height / 2);
        }
        void AtlasText(string value, float x, float y, float sx, float sy)
        {
            var atlas = content.Picture("HudNumbers");
            foreach (char c in value)
            {
                int i = c - 32;
                g.DrawImage(atlas, new Rect((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(sx * 16), (int)Math.Round(sy * 20)),
                    new Rect(i % 16 * 16, i / 16 * 20, 16, 20));
                x += sx * 16;
            }
        }
    }
}
