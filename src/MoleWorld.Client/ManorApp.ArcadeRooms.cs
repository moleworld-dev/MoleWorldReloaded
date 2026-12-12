using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Controls;
using WindEngine.UI.Layout;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private Tile? arcadeSite;
    private bool arcadePractice, arcadeDialog, arcadeNoShells, arcadeFocusRight, arcadeKeyboardFocus;
    private string? arcadeResetQuestion;
    private (Tile Site, bool OutputReady, bool GameReady, bool GameFlagVisible)? mineFlagOrder;
    private static readonly Rect ArcadeReady = new(782, 632, 143, 49);
    private static readonly Rect ArcadePracticeButton = new(729, 644, 124, 72);
    private static readonly Rect ArcadeRewardButton = new(875, 644, 124, 72);
    private static string ArcadeIcon(int id) => MenuGames[id == 5 ? 0 : id].Icon;

    private void OpenArcadeRoom(Tile site)
    {
        arcadeSite = Game.ResolveSite(site);
        arcadeKeyboardFocus = arcadeFocusRight = arcadeDialog = arcadeNoShells = false;
        page = Page.ArcadeRoom;
    }

    private void OpenArcadeShortcut(int gameId)
    {
        Tile? room = Game.FindArcadeRoom(gameId);
        bool practice = room == null || Game.Level < 3 || Game.ArcadeCooldownRemaining(room.Value, CurrentTime) > 0;
        StartArcade(gameId, room, practice);
    }

    private void StartArcade(int id, Tile? site, bool practice)
    {
        arcadeSite = site;
        arcadePractice = practice;
        arcadeDialog = false;
        switch (id)
        {
            case 1: OpenFruitGame(); break;
            case 2: OpenBoard(Page.Bugs); break;
            case 3: OpenBoard(Page.Mining); break;
            case 4: OpenBoard(Page.Plow); break;
            case 5: OpenFishing(); break;
        }
    }

    private void UpdateMineFlagOrder(DateTimeOffset now)
    {
        if (Game.MineSite is not {} site) { mineFlagOrder = null; return; }
        bool outputReady = Game.IsProductionReady(site, now);
        bool gameReady = Game.ArcadeCooldownRemaining(site, now) == 0;
        // The production flag removes an existing game flag. A later game deadline may add it again.
        bool gameFlagVisible = gameReady && (!outputReady || mineFlagOrder is { OutputReady: true } previous &&
            previous.Site == site && (!previous.GameReady || previous.GameFlagVisible));
        mineFlagOrder = (site, outputReady, gameReady, gameFlagVisible);
    }

    internal bool IsArcadeFlagVisible(Tile site, DateTimeOffset now) => Game.Level >= 3 &&
        Game.ArcadeRoomGame(site) != 0 && Game.ArcadeCooldownRemaining(site, now) == 0 &&
        (!Game.IsProductionReady(site, now) || mineFlagOrder is { OutputReady: true, GameFlagVisible: true } flag && flag.Site == site);

    private Rect ArcadeFlagBounds(BedView bed) => GameRoomFlagBounds(bed, MapPromptKind.Game);

    internal Rect ArcadeFlagAt(Tile site) => ArcadeFlagBounds(VisibleSites().First(b => b.Tile == site));
    internal bool InArcadeRoom => page == Page.ArcadeRoom;

    private void DrawArcadeFlag(DrawingContext g, BedView bed)
    {
        Rect frame = ArcadeFlagBounds(bed);
        if (frame.Intersects(MapViewport)) DrawGameRoomFlag(g, frame, ArcadeIcon(Game.ArcadeRoomGame(bed.Tile)));
    }

    private Tile? PickArcadeFlag(Vector2 point)
    {
        if (Game.Level < 3) return null;
        var sites = VisibleSites();
        for (int i = sites.Length - 1; i >= 0; i--)
        {
            var bed = sites[i];
            if (!IsArcadeFlagVisible(bed.Tile, CurrentTime) || !ManorHud.Inside(ArcadeFlagBounds(bed), point)) continue;
            // The map gives an overlapping tap to the older production flag.
            if (Game.IsProductionReady(bed.Tile, CurrentTime) && ManorHud.Inside(ProductionFlagBounds(bed), point)) continue;
            return bed.Tile;
        }
        return null;
    }

    private void DrawArcadeRoom(DrawingContext g)
    {
        DrawScene(g);
        if (arcadeSite is not {} site || ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is not {} house) return;
        int id = Game.ArcadeRoomGame(site);
        BeginManorSidePane(g, 697);
        DrawBuildingPane(g, site, house);
        // BuildingView.showGameRoomInfo reads the building's output clock, independently of reward play.
        if (house.Field("use_cool_down") > 0 && Game.GetProduction(site, CurrentTime) is { IntervalSeconds: > 0 } output)
            DrawArcadeRoomProduction(g, output);
        if (Game.Level >= 3 && id != 0)
        {
            int seconds = Game.ArcadeCooldownRemaining(site, CurrentTime);
            if (seconds == 0)
            {
                g.DrawImage(content.Picture("ArcadeRoomReady"), ArcadeReady.X, ArcadeReady.Y);
                var title = content.Picture("ArcadeRoomTitle" + id);
                float scale = id == 4 ? .42f : .5f;
                int w = (int)(title.Width * scale), h = (int)(title.Height * scale);
                g.DrawImage(title, 854 - w / 2, 657 - h / 2, w, h);
            }
            else
            {
                g.DrawImage(content.Picture("ArcadeRoomPractice"), ArcadePracticeButton.X, ArcadePracticeButton.Y);
                g.DrawImage(content.Picture("ArcadeRoomReward"), ArcadeRewardButton.X, ArcadeRewardButton.Y);
            }
        }
        if (!arcadeDialog && Game.Level >= 3 && arcadeKeyboardFocus) DrawArcadeFocus(g, ArcadeFocusedButton(site));
        g.PopState();
        if (!arcadeDialog) return;
        ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
        g.DrawImage(content.Picture("TravelMessage"), 309, 240);
        arcadeResetQuestion ??= content.Strings("ArcadeRoomStrings")["USE_VIPGOLD_GAME"].Replace("%d", "1");
        string body = arcadeNoShells ? FieldString("NO_VIPGOLD_TITLE") : arcadeResetQuestion;
        hud.Wrap(g, body, new(379, 285, 286, 110), 20, new Color(255, 255, 204));
        Rect confirm = arcadeNoShells ? DepartureOk : DepartureYes;
        g.DrawImage(content.Picture("TravelConfirm"), confirm.X, confirm.Y);
        if (!arcadeNoShells) g.DrawImage(content.Picture("TravelCancel"), DepartureNo.X, DepartureNo.Y);
        if (arcadeKeyboardFocus) DrawArcadeFocus(g, ArcadeFocusedButton(site));
    }

    private readonly UiLabelNode roomDescription = new()
    {
        Wrapping = UiTextWrapping.Wrap,
        VerticalAlignment = UiVerticalAlignment.Top
    };

    private void DrawArcadeRoomDescription(DrawingContext g, string text, Color color)
    {
        var box = new Rect(732, 391, 245, 91);
        text = content.Text(text);
        if (roomDescription.Text != text)
        {
            roomDescription.Text = text;
            // Start at the iPad label size and shrink to fit this panel's original text area.
            for (int size = IpadUi.UiFontSize - 2; size >= 1; size--)
            {
                var font = hud.Font(size);
                roomDescription.Font = font;
                roomDescription.LineSpacing = MathF.Max(0, MathF.Round(size * 1.15f) - font.GetHeight());
                roomDescription.Measure(new(box.Width, box.Height));
                if (roomDescription.DesiredSize.Height <= box.Height) break;
            }
            roomDescription.Arrange(new(box.X, box.Y, box.Width, box.Height));
        }
        roomDescription.TextColor = color;
        g.PushState();
        g.ClipRect(box);
        roomDescription.DrawTree(g);
        g.PopState();
    }

    private void DrawArcadeRoomProduction(DrawingContext g, ProductionStatus output)
    {
        // BuildingView truncates the display clock independently of the instant the output becomes ready.
        long interval = output.IntervalSeconds * 1000L;
        int seconds = (int)(output.RemainingMilliseconds / 1000);
        int percent = (int)Math.Clamp((interval - output.RemainingMilliseconds) * 100 / interval, 0L, 100L);
        g.DrawImage(content.Picture("FieldBar"), 729, 509);
        var bar = content.Picture("FieldProgress");
        int filled = bar.Width * percent / 100;
        if (filled > 0) g.DrawImage(bar, new Rect(729, 509, filled, bar.Height), new Rect(0, 0, filled, bar.Height));
        FieldLabel(g, $"{percent}%", 963, 518, Color.White, false);
        g.DrawImage(content.Picture("FieldTimer"), 729, 536);
        FieldLabel(g, FormatRemainingTime(seconds, FieldString("TIME_LEFT")), 854, 548, Color.White);
    }

    private Rect ArcadeFocusedButton(Tile site) =>
        arcadeDialog ? arcadeNoShells ? DepartureOk : arcadeFocusRight ? DepartureNo : DepartureYes :
        Game.ArcadeCooldownRemaining(site, CurrentTime) == 0 ? ArcadeReady : arcadeFocusRight ? ArcadeRewardButton : ArcadePracticeButton;

    private static void DrawArcadeFocus(DrawingContext g, Rect button)
    {
        g.SetColor(ManorHud.Cream);
        g.DrawRect(button.X - 2, button.Y - 2, button.Width + 4, button.Height + 4);
    }

    private int ArcadeControlsVariant => arcadeDialog ? (arcadeNoShells ? 4 : 3) :
        Game.Level < 3 || arcadeSite == null ? 0 : Game.ArcadeCooldownRemaining(arcadeSite.Value, CurrentTime) == 0 ? 1 : 2;

    private void BuildArcadeControls()
    {
        if (arcadeSite is not {} site) return;
        void Button(Rect bounds, string label, Action action) =>
            AddDialogButton(dialogButtons, bounds, label, () => { arcadeKeyboardFocus = false; action(); }, focusable: false);
        if (arcadeDialog)
        {
            Button(arcadeNoShells ? DepartureOk : DepartureYes, "确定", () => AnswerArcadeReset(site, true));
            if (!arcadeNoShells) Button(DepartureNo, "取消", () => AnswerArcadeReset(site, false));
            return;
        }
        void Close() { page = Page.Manor; PlayFarmSound(38); }
        AddSidePaneDismiss(Close, Close);
        if (Game.Level < 3) return;
        if (Game.ArcadeCooldownRemaining(site, CurrentTime) == 0)
            Button(AtManorSidePane(ArcadeReady), "开始游戏", () => ActivateArcadeRoom(site, false));
        else
        {
            Button(AtManorSidePane(ArcadePracticeButton), "练习", () => ActivateArcadeRoom(site, false));
            Button(AtManorSidePane(ArcadeRewardButton), "挑战", () => ActivateArcadeRoom(site, true));
        }
    }

    private void AnswerArcadeReset(Tile site, bool yes)
    {
        arcadeDialog = false;
        if (yes && !arcadeNoShells && (Game.ArcadeCooldownRemaining(site, CurrentTime) == 0 ||
            Game.ResetArcadeCooldown(site, CurrentTime)))
        {
            SaveProgress();
            StartArcade(Game.ArcadeRoomGame(site), site, false);
        }
    }

    private void ActivateArcadeRoom(Tile site, bool pay)
    {
        if (Game.Level < 3) return;
        bool cooling = Game.ArcadeCooldownRemaining(site, CurrentTime) > 0;
        if (cooling && pay)
        {
            arcadeDialog = true;
            arcadeNoShells = Game.BonusCurrency < 1;
            arcadeFocusRight = false;
            return;
        }
        PlayFarmSound(37);
        StartArcade(Game.ArcadeRoomGame(site), site, cooling);
    }

    private void KeyArcadeRoom(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (arcadeDialog) arcadeDialog = false;
            else { page = Page.Manor; PlayFarmSound(38); }
            return;
        }
        if (key is KeyCode.Left or KeyCode.Right)
        {
            arcadeKeyboardFocus = true;
            arcadeFocusRight = key == KeyCode.Right;
        }
        if (key is not (KeyCode.Return or KeyCode.Space) || arcadeSite is not {} site) return;
        if (arcadeDialog) AnswerArcadeReset(site, !arcadeFocusRight);
        else ActivateArcadeRoom(site, arcadeFocusRight);
        arcadeKeyboardFocus = true;
    }
}
