using WindEngine.Graphics.Drawing;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Social;

internal sealed partial class ManorVisitsView
{
    private sealed record GuestHouse(SweepRoom Room, Vector2 FlagBase, Vector2 ExperienceBase);
    private sealed class SweepFlag(GuestHouse house)
    {
        internal GuestHouse House { get; } = house;
        internal Rect? Bounds;
        internal double Elapsed;
        internal int Experience;
        internal bool Herb;
        internal Vector2 BroomBase;
    }

    private const double BroomSeconds = 40d / 24;
    private readonly List<SweepFlag> sweepFlags = [];
    private readonly List<(int Room, Vector2 Point)> visibleSweepFlags = [];
    internal IReadOnlyList<(int Room, Vector2 Point)> VisibleSweepFlags => visibleSweepFlags;
    internal IReadOnlyList<(int Room, Vector2 World)> SweepTargets => sweepFlags.Where(f => f.Experience == 0)
        .Select(f => (f.House.Room.Id,f.House.FlagBase)).ToArray();
    internal Vector2 GuestCamera => camera;
    internal bool Sweeping => sweepFlags.Any(f => f.Experience > 0 && f.Elapsed < BroomSeconds);

    private static GuestHouse[] ReadGuestHouses(JsonElement map, int tileWidth, int tileHeight)
    {
        List<GuestHouse> houses = [];
        foreach (var sprite in map.GetProperty("sprites").EnumerateArray())
        {
            int id = sprite.GetProperty("objectId").GetInt32();
            if (ManorCatalog.Default.FindItem(id) is not { Type: 5 } room ||
                !sprite.GetProperty("source").TryGetProperty("buildingState",out var state) || state.GetInt32() < 4)
                continue;
            // This is the instance archive index, so two houses of the same design remain separate.
            int instance = sprite.GetProperty("index").GetInt32();
            float x = sprite.GetProperty("left").GetInt32() + sprite.GetProperty("w").GetInt32() * sprite.GetProperty("anchorX").GetSingle();
            float y = sprite.GetProperty("top").GetInt32() + sprite.GetProperty("h").GetInt32() * sprite.GetProperty("anchorY").GetSingle();
            houses.Add(new(new(instance,state.GetInt32()),new(x,y-room.SizeY*tileHeight),
                new(x-.3f*tileWidth,y-.5f*room.SizeY*tileHeight)));
        }
        return houses.ToArray();
    }

    private void BeginGuestSweeps(FarmGame game, DateTimeOffset now)
    {
        ResetGuestSweeps();
        var houses = estate!.Houses;
        foreach (var pick in game.BeginNpcHouseSweeps(GuestKey,houses.Select(h => h.Room).ToArray(),now))
            sweepFlags.Add(new(houses.First(h => h.Room.Id == pick.Id)));
    }

    private void ResetGuestSweeps()
    {
        sweepFlags.Clear();
        visibleSweepFlags.Clear();
    }

    private void UpdateGuestSweeps(double dt)
    {
        foreach (var flag in sweepFlags)
            if (flag.Experience > 0) flag.Elapsed += dt;
        sweepFlags.RemoveAll(f => f.Experience > 0 && f.Elapsed >= BroomSeconds + 3);
    }

    private bool SweepFlagTap(Vector2 point, FarmGame game, DateTimeOffset now)
    {
        for (int i = sweepFlags.Count - 1; i >= 0; i--)
        {
            var flag = sweepFlags[i];
            if (flag.Bounds is not {} bounds || !ManorHud.Inside(bounds,point)) continue;
            int before = game.PendingMugwort;
            flag.Experience = game.SweepNpcHouse(GuestKey,flag.House.Room.Id,now);
            flag.Herb = game.PendingMugwort > before;
            flag.Bounds = null;
            visibleSweepFlags.RemoveAll(row => row.Room == flag.House.Room.Id);
            if (flag.Experience <= 0) { sweepFlags.RemoveAt(i); return true; }
            flag.BroomBase = camera + new Vector2(bounds.X + bounds.Width * .5f,bounds.Y + bounds.Height);
            flag.Elapsed = 0;
            save();
            playSound(104);
            return true;
        }
        foreach (var flag in sweepFlags)
        {
            if (flag.Experience <= 0 || flag.Elapsed >= BroomSeconds) continue;
            var p = flag.BroomBase - camera;
            if (ManorHud.Inside(new Rect((int)p.X-78,(int)p.Y-125,157,125),point)) return true;
        }
        return false;
    }

    private void DrawGuestSweeps(DrawingContext g, ManorContent content)
    {
        visibleSweepFlags.Clear();
        foreach (var flag in sweepFlags)
        {
            flag.Bounds = null;
            if (flag.Experience > 0)
            {
                if (flag.Elapsed < BroomSeconds)
                {
                    var p = flag.BroomBase - camera;
                    int frame = (int)(flag.Elapsed*24)%8;
                    g.DrawImage(content.Picture("FriendSweepFrames"),new Rect((int)p.X-78,(int)p.Y-125,157,125),new Rect(frame*157,0,157,125));
                }
                else DrawVisitExperience(g,content,flag.House.ExperienceBase,flag.Experience,flag.Elapsed-BroomSeconds,flag.Herb);
                continue;
            }
            var xy = flag.House.FlagBase - camera;
            var back = content.Picture("ProductionFlag");
            var icon = content.Picture("FriendSweepIcon");
            double lift = 35 * (1 - Math.Abs(flagSeconds%2.4/1.2 - 1));
            int x = (int)Math.Round(xy.X), bottom = (int)Math.Round(xy.Y - lift);
            var r = new Rect(x-back.Width/2,bottom-back.Height,back.Width,back.Height);
            if (!r.Intersects(EstateViewport)) continue;
            g.DrawImage(back,r.X,r.Y);
            g.DrawImage(icon,x-icon.Width/2,(int)Math.Round(bottom-.6f*back.Height-.5f*icon.Height));
            if (giftPage >= 0) continue;
            flag.Bounds = r;
            visibleSweepFlags.Add((flag.House.Room.Id,new(x,bottom-r.Height*.5f)));
        }
    }

    private void DrawVisitExperience(DrawingContext g, ManorContent content, Vector2 world, int amount, double elapsed, bool herb = false)
    {
        var origin = world - camera;
        int x = (int)Math.Round(origin.X), bottom = (int)Math.Round(origin.Y - 30 * elapsed);
        int alpha = (int)Math.Round(255 * Math.Clamp(1 - elapsed/3,0,1));
        var xp = content.Picture("QuestXp");
        var numbers = content.Picture("HudNumbers");
        g.PushState();
        g.ColorizeImages = true;
        g.Color = new Color(255,255,255,alpha);
        if (herb) content.DrawCoupon(g, GreenRice.Mugwort, new(x - 76, bottom - 40, 51, 40));
        g.DrawImage(xp,x-xp.Width/2,bottom-xp.Height);
        g.Color = new Color(0,255,255,alpha);
        int left=x+20, w=IpadUi.FontWidth, h=IpadUi.FontHeight, columns=numbers.Width/w;
        foreach (char digit in "+" + amount.ToString(CultureInfo.InvariantCulture))
        {
            int glyph=digit-32;
            g.DrawImage(numbers,new Rect(left,bottom-(xp.Height+h)/2,w,h),new Rect(glyph%columns*w,glyph/columns*h,w,h));
            left+=w;
        }
        g.PopState();
    }
}
