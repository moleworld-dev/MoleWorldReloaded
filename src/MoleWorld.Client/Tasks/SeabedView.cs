using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Scenery;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Particles.Cocos;
using Matrix3x2 = System.Numerics.Matrix3x2;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Tasks;

internal sealed class SeabedView
{
    private enum Screen { Dive, Rules, Exchange, KingGift }
    private readonly ManorContent content;
    private readonly Action<int> sound;
    private readonly Dictionary<string, Rect> frames;
    private readonly Dictionary<string, string> strings;
    private static readonly Color PriceColor = new(154, 1, 103);
    private static readonly Vector2 Middle = new(512, 384);
    private static readonly string[] ShellFrames = ["", "icon_seashells1", "icon_seashells2", "icon_seashells3", "icon_seashells4"];
    private static readonly string[] Prices = ["", "SEA_TREASURE_TIPS_2", "SEA_TREASURE_TIPS_3", "SEA_TREASURE_TIPS_4", "SEA_TREASURE_TIPS_5"];
    private static readonly string[] Buttons = ["button_rule", "button_continue", "button_exchange"];
    private Screen screen;
    private ResidentMessageBox? message;
    private bool refreshing, initialized, keyboard;
    private int focus;
    private readonly int[] dugTypes = new int[5];
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private ManorScenery? scenery;
    private ParticleRenderer? renderer;
    private ParticleSystem[]? stars;
    private long lastDraw;
    internal bool ModalOpen => screen != Screen.Dive || message != null;
    internal bool CanDig => !ModalOpen;
    internal object ControlState => screen;
    internal ResidentMessageBox? Prompt => message;

    internal SeabedView(ManorContent content, Action<int> playSound)
    {
        this.content = content;
        sound = playSound;
        using var doc = JsonDocument.Parse(content.Data("SeabedFrames"));
        frames = doc.RootElement.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name,
            p => new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
        strings = doc.RootElement.GetProperty("strings").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    internal void Open(FarmGame game, DateTimeOffset now)
    {
        if (initialized) return;
        game.OpenSeabed(now);
        if (game.PendingSeabedItem != 0) screen = Screen.KingGift;
        initialized = true;
    }

    private static Vector2 Big(float x, float y) => Middle + new Vector2((x - .5f) * 893, (.5f - y) * 641);
    private static Vector2 Small(float x, float y) => Middle + new Vector2((x - .5f) * 738, (.5f - y) * 544);
    private static Vector2 Shell(int i) => (i < 3 ? Big(.30f, .50f) : Big(.37f, .31f)) + new Vector2(i % 3 * 200, 0);
    private static Vector2 Price(int i) => (i < 3 ? Big(.30f, .42f) : Big(.37f, .23f)) + new Vector2(i % 3 * 200, 0);
    private static Vector2 Bubble(int i) => (i < 3 ? Big(.35f, .54f) : Big(.42f, .36f)) + new Vector2(i % 3 * 200, 0);
    private static Vector2 Card(int row) => Small(.27f, .64f) + new Vector2(row % 3 * 1.2f * 131, row / 3 * 1.1f * 156);
    private static Vector2 Button(int i) => i switch { 0 => Big(.35f, .04f), 1 => Big(.50f, .10f), _ => Big(.65f, .04f) };
    private Vector2 CloseAt => screen == Screen.Rules ? Small(.95f, .9f) : Small(.92f, .93f);
    private static Rect Box(Vector2 at, int w, int h) =>
        new((int)MathF.Round(at.X - w * .5f), (int)MathF.Round(at.Y - h * .5f), w, h);
    private Rect Bounds(string frame, Vector2 at) => Box(at, frames[frame].Width, frames[frame].Height);
    private void DrawFrame(DrawingContext g, string frame, Vector2 at) =>
        g.DrawImage(content.Activities.Get("SeabedAtlas"), Bounds(frame, at), frames[frame]);
    private bool Hit(string frame, Vector2 at, Vector2 p) => ManorHud.Inside(Bounds(frame, at), p);

    internal void Draw(DrawingContext g, ManorHud hud, FarmGame game, DateTimeOffset now)
    {
        Open(game, now);
        g.ColorizeImages = false;
        DrawFrame(g, "board_big", Middle);
        for (int i = 0; i < 5; i++)
        {
            var shell = game.SeabedShellAt(i, now);
            var price = Price(i);
            var bubble = Bubble(i);
            // The original 1220 dig reply updates the pearl total and leaves the opened shell's sprite
            // and price in place while its bubble counts down. A refresh replaces all five images.
            int type = shell.RemainingSeconds > 0 && dugTypes[i] != 0 ? dugTypes[i] : shell.Type;
            DrawFrame(g, ShellFrames[type], Shell(i));
            DrawFrame(g, "bg_need", price);
            string cost = strings[Prices[type]];
            hud.Text(g, cost, price.X - hud.TextWidth(cost, 18) * .5f, price.Y + 45 * .25f - hud.LineHeight(18) * .5f, 18, PriceColor);
            DrawFrame(g, "bg_bubble", bubble);
            if (shell.RemainingSeconds == 0) DrawFrame(g, "icon_pearl", bubble - new Vector2(0, 83 * .25f));
            else hud.Text(g, $"{shell.RemainingSeconds / 60:00}:{shell.RemainingSeconds % 60:00}",
                bubble.X + (.08f - .5f) * 68, bubble.Y + (.5f - .97f) * 83, 26, Color.Black);
        }
        for (int i = 0; i < Buttons.Length; i++) DrawFrame(g, Buttons[i], Button(i));
        DrawFrame(g, "tips_continue", Big(.3f, .12f));
        var own = Big(.81f, .66f);
        hud.Text(g, $"X{game.SeabedPearls}", own.X, own.Y, 28, Color.Black);

        if (screen != Screen.Dive)
        {
            QuestBulletin.Shade(g);
            if (screen == Screen.KingGift) DrawObject(g, game.PendingSeabedItem, Middle);
            else
            {
                DrawFrame(g, "board_small", Middle);
                if (screen == Screen.Rules)
                {
                    DrawFrame(g, "title_rule", Small(.5f, .85f));
                    DrawFrame(g, "icon_seashells5", Small(.5f, .55f));
                    DrawFrame(g, "tips_rule", Small(.5f, .25f));
                }
                else DrawExchange(g, hud, game);
                DrawFrame(g, "button_off", CloseAt);
            }
        }
        if (keyboard && message == null && screen is Screen.Dive or Screen.Exchange)
        {
            Rect r = screen == Screen.Exchange ? Bounds("bg_exchange", Card(focus)) : focus < 5 ?
                Bounds(ShellFrames[game.SeabedShellAt(focus, now).Type], Shell(focus)) : Bounds(Buttons[focus - 5], Button(focus - 5));
            g.Color = Color.White; g.DrawRect(r.X, r.Y, r.Width, r.Height);
        }
        message?.Draw(g, hud, content);
    }

    private void DrawObject(DrawingContext g, int id, Vector2 at, float scale = 1)
    {
        if (content.Catalog.Icon(id) is not { } art) return;
        int w = (int)MathF.Round(art.Source.Width * scale), h = (int)MathF.Round(art.Source.Height * scale);
        if (ManorCatalog.Default.FindItem(id)?.Field("rest_place") == 4 &&
            (scenery ??= new(content)).DrawStoreActor(g, id, at, art.Source.Height, scale, clock.Elapsed.TotalSeconds)) return;
        art.Draw(g, content, Box(at, w, h));
    }

    private void DrawExchange(DrawingContext g, ManorHud hud, FarmGame game)
    {
        DrawFrame(g, "title_exchange", Small(.5f, .87f));
        if (stars == null)
        {
            var definition = content.Particle("SeabedContinuousStar");
            stars = Enumerable.Range(0, FarmGame.SeabedOffers.Count).Select(i =>
                new ParticleSystem(definition, (uint)(218 + i)) { PositionType = ParticlePositionType.Grouped }).ToArray();
            renderer = new(g.Context);
        }
        long ticks = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = lastDraw == 0 ? 0 : (float)Math.Min(.1, System.Diagnostics.Stopwatch.GetElapsedTime(lastDraw, ticks).TotalSeconds);
        lastDraw = ticks;
        for (int row = 0; row < FarmGame.SeabedOffers.Count; row++)
        {
            var offer = FarmGame.SeabedOffers[row]; var center = Card(row);
            DrawFrame(g, "bg_exchange", center);
            hud.Text(g, $"X{offer.Cost}", center.X - .02f * 131, center.Y + .30f * 156, 22, new(255, 255, 0));
            DrawObject(g, offer.ItemId, center - new Vector2(0, row switch { 4 => .05f * 156, 5 => .17f * 156, _ => 0 }), row == 5 ? .7f : 1);
            if (game.SeabedPearls < offer.Cost) continue;
            stars[row].Update(dt);
            renderer!.Draw(g, stars[row], content.Picture("SeabedStars"),
                Matrix3x2.CreateScale(1, -1) * Matrix3x2.CreateTranslation(center));
        }
        var own = Small(.55f, .15f);
        hud.Text(g, $"X{game.SeabedPearls}", own.X, own.Y, 22, Color.Black);
        DrawFrame(g, "tips_seashells", Small(.46f, .12f));
    }

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> now)
    {
        if (message != null) yield break;
        if (screen == Screen.KingGift)
        {
            yield return new(new(0, 0, ManorApp.Width, ManorApp.Height), "领取贝壳王礼品", () => Place(game));
            yield break;
        }
        if (screen != Screen.Dive)
        {
            yield return QuestControl.Command(Bounds("button_off", CloseAt), "关闭", CloseModal);
            if (screen == Screen.Exchange)
                for (int i = 0; i < FarmGame.SeabedOffers.Count; i++)
                {
                    int row = i;
                    var item = ManorCatalog.Default.FindItem(FarmGame.SeabedOffers[row].ItemId)!;
                    yield return new(Bounds("bg_exchange", Card(row)), game.FormatMessage($"兑换{item.Name}"), () =>
                    {
                        keyboard = false;
                        return ChooseOffer(game, row);
                    });
                }
            yield break;
        }
        string[] names = ["寻宝规则", "继续挖掘", "珍珠兑换"];
        for (int i = 0; i < Buttons.Length; i++)
        {
            int index = i;
            yield return QuestControl.Command(Bounds(Buttons[i], Button(i)), names[i], () =>
            {
                keyboard = false;
                Activate(index + 5, game, now());
            });
        }
    }

    internal void TapShell(Vector2 p, FarmGame game, DateTimeOffset now)
    {
        if (!CanDig) return;
        keyboard = false;
        for (int i = 0; i < 5; i++)
            if (Hit(ShellFrames[game.SeabedShellAt(i, now).Type], Shell(i), p)) { Activate(i, game, now); return; }
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        Open(game, now);
        if (message != null) return QuestBookAction.None;
        if (screen == Screen.KingGift)
            return key is KeyCode.Return or KeyCode.Space or KeyCode.Escape or KeyCode.Back ? Place(game) : QuestBookAction.None;
        if (screen != Screen.Dive && key is KeyCode.Escape or KeyCode.Back)
        {
            CloseModal();
            return QuestBookAction.None;
        }
        if (screen == Screen.Rules)
        {
            if (key is KeyCode.Return or KeyCode.Space) CloseModal();
            return QuestBookAction.None;
        }
        int count = screen == Screen.Exchange ? FarmGame.SeabedOffers.Count : 8;
        if (key is KeyCode.Return or KeyCode.Space)
        {
            if (screen == Screen.Exchange) return ChooseOffer(game, focus);
            Activate(focus, game, now);
            return QuestBookAction.None;
        }
        int direction = key switch { KeyCode.Right or (KeyCode)'D' or KeyCode.Tab => 1, KeyCode.Left or (KeyCode)'A' => -1,
            KeyCode.Down or (KeyCode)'S' => 3, KeyCode.Up or (KeyCode)'W' => -3, _ => 0 };
        if (direction != 0) { focus = (focus + count + direction) % count; keyboard = true; }
        return QuestBookAction.None;
    }

    private void Activate(int slot, FarmGame game, DateTimeOffset now)
    {
        if (slot < 5)
        {
            int type = game.SeabedShellAt(slot, now).Type;
            var result = game.DigSeabed(slot, now);
            switch (result.Status)
            {
                case SeabedDigStatus.Success when result.ItemId != 0:
                case SeabedDigStatus.PendingReward:
                    screen = Screen.KingGift;
                    break;
                case SeabedDigStatus.Success:
                    dugTypes[slot] = type;
                    message = ResidentMessageBox.Notice(strings["SEA_TREASURE_PEARL"].Replace("%d", result.Pearls.ToString()));
                    break;
                case SeabedDigStatus.NeedCoins: message = ResidentMessageBox.Notice(strings["SEA_TREASURE_NO_GOLDS"]); break;
                case SeabedDigStatus.NeedCoupons: message = ResidentMessageBox.Notice(strings["SEA_TREASURE_NO_COUPONS"]); break;
            }
            return;
        }
        if (slot == 6)
        {
            refreshing = true;
            message = ResidentMessageBox.Confirm(strings["SEA_TREASURE_KEEP_DUG"]);
            return;
        }
        sound(32);
        screen = slot == 5 ? Screen.Rules : Screen.Exchange;
        focus = 0; lastDraw = 0;
    }

    internal void AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now)
    {
        message = null;
        if (accepted && refreshing)
        {
            if (game.RefreshSeabed(now)) { Array.Clear(dugTypes); sound(32); }
            else message = ResidentMessageBox.Notice("你的贝壳不足哦！");
        }
        refreshing = false;
    }

    private QuestBookAction ChooseOffer(FarmGame game, int row) =>
        game.ExchangeSeabed(row) ? Place(game) : QuestBookAction.None;

    private QuestBookAction Place(FarmGame game)
    {
        if (!game.BeginSeabedPlacement()) return QuestBookAction.None;
        sound(32);
        return QuestBookAction.PlaceGift;
    }

    private void CloseModal()
    {
        if (screen == Screen.Exchange) sound(38);
        screen = Screen.Dive;
        focus = 0; keyboard = false;
    }
}
