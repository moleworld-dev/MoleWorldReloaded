using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private CandyForm inspectedCandy;
    private long lastCandyObservation;
    private readonly List<(Vector2 World, int Amount, double Start)> candyExperience = [];
    internal bool InCandyResidentInfo => page == Page.CandyResidentInfo;
    internal (int Key, Tile Site, int CandyId, int Action, Vector2 Position)[] CandyResidents => crowd.CandyResidents;

    private void PlaceCandy(Tile site)
    {
        var now = CurrentTime;
        if (!crowd.DropCandy(Game, candyToDrop, site, now, placementFlipped)) return;
        PlayFarmSound(40);
        if (Game.CandyCount(candyToDrop) > 0)
            PrepareNextPlacement(site, ManorCatalog.Default.FindItem(candyToDrop)!);
        else ToggleEdit();
        SaveProgress();
    }

    private void CandyPlacementKey(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) { PlayFarmSound(38); ToggleEdit(); return; }
        if (HandleEditToolsKey(key) || selected is not {} tile) return;
        var next = key switch
        {
            KeyCode.Up => FarmMap.Neighbor(tile, 1, -1), KeyCode.Down => FarmMap.Neighbor(tile, -1, 1),
            KeyCode.Left => FarmMap.Neighbor(tile, -1, -1), KeyCode.Right => FarmMap.Neighbor(tile, 1, 1),
            _ => tile
        };
        if (next != tile && Game.Map.Contains(next)) selected = next;
    }

    // Only live scene transitions make sound. Loading a save can settle several old meals at once.
    private bool ObservingCandy(long now) => (page == Page.Manor || InCandyResidentInfo) && !farmAudioSuspended &&
        now >= lastCandyObservation && now - lastCandyObservation <= 2000;

    private void UpdateCandySounds(DateTimeOffset time)
    {
        long now = time.ToUnixTimeMilliseconds();
        if (candyExperience.Count > 0) candyExperience.RemoveAll(x => animationTime - x.Start >= 3);
        if (!ObservingCandy(now)) return;
        foreach (var drop in Game.CandyDrops.Values)
            if (!drop.Eaten && drop.StartsEatingAt > drop.DroppedAt &&
                drop.StartsEatingAt > lastCandyObservation && drop.StartsEatingAt <= now) PlayFarmSound(112);
    }

    private void OnCandyEaten(Tile site, int candyId, int amount)
    {
        if (!ObservingCandy(CurrentTime.ToUnixTimeMilliseconds())) return;
        var resident = CandyResidents.FirstOrDefault(r => r.Site == site && r.CandyId == candyId && r.Action == 8);
        if (amount > 0)
        {
            var foot = resident.Action == 8 ? resident.Position : scene.Center(site);
            int height = actor.FrameSize(8, actor.DurationSeconds(8)-.001).Height;
            candyExperience.Add((foot - new Vector2(5,height), amount, animationTime));
        }
        int sound = candyId switch { 1202 => 0, 1204 => 126, 1205 => 125, 1206 => 127, _ => 130 };
        if (sound != 0) PlayFarmSound(sound);
    }

    private bool InspectCandyResident(CandyForm form)
    {
        if (CurrentTime.ToUnixTimeMilliseconds() >= form.EndsAt) return false;
        inspectedCandy = form;
        PlayFarmSound(form.Id switch { 1301 => 128, 1303 => 138, _ => 32 });
        page = Page.CandyResidentInfo;
        return true;
    }

    private void CloseCandyResidentInfo()
    {
        PlayFarmSound(38);
        page = Page.Manor;
    }

    private void DrawCandyResidentInfo(DrawingContext g)
    {
        DrawScene(g);
        var form = inspectedCandy;
        var item = ManorCatalog.Default.FindItem(form.Id)!;
        long now = CurrentTime.ToUnixTimeMilliseconds();
        int percent = (int)Math.Clamp((now - form.StartedAt) * 100 / (form.EndsAt - form.StartedAt), 0, 100);
        int seconds = (int)Math.Max(0, (form.EndsAt - now) / 1000);

        g.ColorizeImages = false;
        BeginManorSidePane(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), FieldLeft, 0);
        g.DrawImage(content.Picture("FieldInfo"), 721, 50);
        var cream = new Color(255,255,204);
        hud.Text(g, item.Name, 854 - hud.TextWidth(item.Name,20)/2, 66 - hud.LineHeight(20)/2, 20, cream);
        if (content.Catalog.World(form.Id) is {} image)
        {
            int w = image.Source.Width, h = image.Source.Height;
            image.Draw(g, content, new(854-w/2,234-h/2,w,h));
        }
        DrawInfoProgress(g, percent, seconds);
        var note = content.Picture("FieldNote");
        g.DrawImage(note, 722, 488, note.Width, note.Height * 2);
        string hint = form.Id switch
        {
            1301 => "PENGUIN_CANDY_HINT", 1302 => "STATUE_CANDY_HINT",
            1303 => "HAMBERGER_CANDY_HINT", _ => "SNOWMAN_CANDY_HINT"
        };
        hud.Wrap(g, FieldString(hint), new(729,509,249,180), IpadUi.UiFontSize, new Color(239,154,74));
        g.DrawImage(content.Picture("FieldClose"), FieldClose.X, FieldClose.Y);
        g.PopState();
    }

    private void DrawCandyExperience(DrawingContext g)
    {
        foreach (var (world, amount, start) in candyExperience)
        {
            var at = world - camera;
            double elapsed = animationTime - start;
            int x = (int)MathF.Round(at.X), y = (int)Math.Round(at.Y - scene.TileHeight * elapsed);
            int alpha = (int)Math.Clamp(255 * (1 - elapsed / 3), 0, 255);
            var xp = content.Picture("FieldXp");
            var numbers = content.Picture("HudNumbers");
            g.PushState();
            g.ColorizeImages = true; g.Color = new Color(255,255,255,alpha);
            g.DrawImage(xp, x-xp.Width, y-xp.Height);
            g.Color = new Color(0,255,255,alpha);
            const int w = IpadUi.FontWidth, h = IpadUi.FontHeight;
            int left = x+20, top = y-(xp.Height+h)/2, columns = numbers.Width/w;
            foreach (char digit in "+" + amount.ToString(CultureInfo.InvariantCulture))
            {
                int index = digit-32;
                g.DrawImage(numbers, new Rect(left,top,w,h), new Rect(index%columns*w,index/columns*h,w,h));
                left += w;
            }
            g.PopState();
        }
    }
}
