using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Simulation;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Achievements;

internal sealed partial class AchievementsView
{
    // AchievementCell.cellSize and AchievementItems.initVtable: use 799x150 and 3.75 cells on iPad.
    private const int CellHeight = 150;
    private const float TableTop = 123f, TableHeight = CellHeight * 3.75f;
    private static readonly Color Ink = new(102, 0, 0);
    internal static readonly Rect CloseButton = new(941, 5, 69, 69);
    private static readonly Rect TableClip = new(90, 111, 844, 575);
    private static readonly ManorAchievement[] Items = ManorAchievements.All.OrderBy(a => a.Type).ToArray();
    private IslandAchievement[]? islandRows;
    private int RowCount => islandRows?.Length ?? Items.Length;
    private AchievementArt? art;
    internal void RefreshLanguage() => art = null;
    internal ManorListScroll List { get; } = new(TableClip, CellHeight, new(112, 120, 801, 566));
    private float Offset => List.Offset;
    internal int SelectedId { get; private set; }

    internal void SetIsland(GoldenIslandGame island) =>
        islandRows = island.Achievements.OrderBy(item => item.Type).ToArray();

    private int RowId(int index) => islandRows == null ? Items[index].Id : islandRows[index].Id;
    private string BadgeName(int id) => islandRows == null ? $"achievement_badge_{id}" : $"achievement_badge_hv_{id}";

    internal void Open(int selectedId = 0)
    {
        SelectedId = selectedId;
        int row = islandRows == null ? Array.FindIndex(Items, item => item.Id == selectedId) :
            Array.FindIndex(islandRows,item => item.Id == selectedId);
        List.SetContentLength(RowCount * CellHeight + (TableClip.Height - TableHeight));
        List.ScrollTo(Math.Max(0, row) * CellHeight);
    }

    private void Scroll(float rows) => List.ScrollTo(Offset + rows * CellHeight);

    internal bool Tap(Vector2 point, FarmGame? game = null)
    {
        if (CloseButton.Contains((int)point.X, (int)point.Y)) return true;
        if (point.X is < 112 or > 912 || point.Y < TableTop || point.Y >= TableTop + TableHeight) return false;
        int row = (int)((point.Y - TableTop + Offset) / CellHeight);
        if ((uint)row < (uint)RowCount) SelectedId = RowId(row);
        return false;
    }

    internal bool Key(KeyCode key, FarmGame? game = null)
    {
        if (key is KeyCode.Escape or KeyCode.Back) return true;
        if (key == KeyCode.Up) Scroll(-1);
        if (key == KeyCode.Down) Scroll(1);
        if (key == KeyCode.Prior) Scroll(-3.75f);
        if (key == KeyCode.Next) Scroll(3.75f);
        if (key is KeyCode.Return or KeyCode.Space) Tap(new Vector2(512, TableTop + CellHeight / 2), game);
        return false;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game) =>
        DrawAlbum(g,hud,content,game.AchievementUnlocked);
    internal void DrawIsland(DrawingContext g, ManorHud hud, ManorContent content, GoldenIslandGame island) =>
        DrawAlbum(g,hud,content,island.AchievementUnlocked);

    private void DrawAlbum(DrawingContext g, ManorHud hud, ManorContent content, Func<int,bool> unlocked)
    {
        art ??= new(content,islandRows != null);
        g.PushState();
        ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
        art.Draw(g, "achievementBackCenter", 3, 111, 1017, 577);
        List.Draw(g, graphics => DrawRows(graphics, hud, unlocked));
        g.SetColor(new Color(25, 25, 25));
        g.FillRect(new Rect(0, 0, 1024, 58));
        art.Draw(g, "achievementBackTop", 3, 0, 1017, 115);
        art.Draw(g, "achievementBackButtom", 3, 684, 1017, 87);
        art.Draw(g, "title_budge", 398, 50);
        g.DrawImage(content.Picture("IpadButtonClose"), CloseButton.X, CloseButton.Y);
        int owned = islandRows == null ? Items.Count(item=>unlocked(item.Id)) : islandRows.Count(item=>unlocked(item.Id));
        DrawCount(g, content.Picture("HudNumbers"), $"{owned}/{RowCount}");
        g.PopState();
    }

    private void DrawRows(DrawingContext g, ManorHud hud, Func<int, bool> unlocked)
    {
        float offset = Offset;
        int first = Math.Max(0, (int)Math.Floor((offset - (TableTop - TableClip.Y)) / CellHeight));
        for (int i = first; i < RowCount; i++)
        {
            int top = (int)TableTop + i * CellHeight;
            if (top - offset >= TableClip.Y + TableClip.Height) break;
            if (islandRows == null)
            {
                var item=Items[i];
                DrawRow(g,hud,item.Id,item.Name,item.Description,item.Gold,item.Experience,item.Shells,null,unlocked(item.Id),top);
            }
            else
            {
                var item=islandRows[i];
                DrawRow(g,hud,item.Id,item.Name,item.Description,item.Gold,item.Xp,item.Shells,item.Popularity,unlocked(item.Id),top);
            }
        }
    }

    private void DrawRow(DrawingContext g, ManorHud hud, int id, string name, string description, int gold,
        int experience, int shells, int? popularity, bool unlocked, int top)
    {
        art!.Draw(g, "achievement_item", 101, top);
        hud.Text(g, name, 269, top + 24, 26, Ink);
        hud.Wrap(g, description, new Rect(269, top + 65, 320, 85), 16, Ink);
        hud.Text(g, art.RewardText, 751 - hud.TextWidth(art.RewardText, 22), top + 20, 22, Ink);
        int spacing = popularity.HasValue ? 30 : 45;
        DrawReward(g, hud, "gold", gold, top + 20);
        DrawReward(g, hud, "xp", experience, top + 20 + spacing);
        DrawReward(g, hud, "vipgold", shells, top + 20 + 2 * spacing);
        if (popularity.HasValue) DrawReward(g,hud,"star",popularity.Value,top+110);
        if (!unlocked)
        {
            g.PushState();
            g.SetColorizeImages(true);
            g.SetColor(new Color(255, 255, 255, 125));
            art.Draw(g, "ublockAchievementBack", 101, top);
            g.PopState();
        }
        string badge = unlocked ? BadgeName(id) : "achievement_badge_unlocked";
        art.Draw(g, badge, 121, top + (CellHeight - art.Frames[badge].Height) / 2);
    }

    private void DrawReward(DrawingContext g, ManorHud hud, string icon, int amount, int top)
    {
        var source = art!.Frames[icon];
        art.Draw(g, icon, 772, top + (22 - source.Height) / 2);
        hud.Text(g, amount.ToString(CultureInfo.InvariantCulture), 792 + source.Width, top, 22, Ink);
    }

    private static void DrawCount(DrawingContext g, Image digits, string text)
    {
        const int width = 16, height = 20;
        int x = 512 - text.Length * width / 2;
        foreach (char digit in text)
        {
            int index = digit - ' ', columns = digits.Width / width;
            g.DrawImage(digits, new Rect(x, 700, width, height), new Rect(index % columns * width, index / columns * height, width, height));
            x += width;
        }
    }

    private sealed class AchievementArt
    {
        private readonly Image sheet;
        private readonly Image? islandSheet;
        internal readonly Dictionary<string, Rect> Frames;
        internal readonly string RewardText;

        internal AchievementArt(ManorContent content, bool island = false)
        {
            using var doc = JsonDocument.Parse(content.Data("AchievementsFrames"));
            var root = doc.RootElement;
            RewardText = root.GetProperty("reward").GetString()!;
            Frames = root.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name,
                p => new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
            sheet = content.Picture("AchievementsAtlas");
            if (island)
            {
                islandSheet = content.Picture("IslandMedalAtlas");
                using var extra = JsonDocument.Parse(content.Data("IslandMedalFrames"));
                foreach (var frame in extra.RootElement.EnumerateObject())
                    Frames.Add(frame.Name,new(frame.Value[0].GetInt32(),frame.Value[1].GetInt32(),
                        frame.Value[2].GetInt32(),frame.Value[3].GetInt32()));
            }
        }

        internal void Draw(DrawingContext g, string name, int x, int y, int? width = null, int? height = null)
        {
            Rect src = Frames[name];
            var image = islandSheet != null && (name == "star" || name.StartsWith("achievement_badge_hv_",StringComparison.Ordinal)) ? islandSheet : sheet;
            g.DrawImage(image, new Rect(x, y, width ?? src.Width, height ?? src.Height), src);
        }
    }
}
