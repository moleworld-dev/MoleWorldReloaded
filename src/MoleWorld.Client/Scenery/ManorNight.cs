using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;
using Matrix3x2 = System.Numerics.Matrix3x2;
using MoleWorld.Client.Animation;
using WindEngine;
using WindEngine.Resources;
using WindEngine.Particles.Cocos;

namespace MoleWorld.Client.Scenery;

/// <summary>The shared night renderer. All inputs are display time and transient screen coordinates.</summary>
internal sealed class ManorNight : IDisposable
{
    internal sealed record Lamp(string Frame, Vector2 Normal, Vector2 Flipped, float Scale, bool Mirror, bool Inverse)
    {
        internal Vector2 Center(Rect bounds, bool flipped, float footprintAnchor, bool useFootprint)
        {
            var offset = flipped ? Flipped : Normal;
            var originX = useFootprint ? bounds.Width * (flipped ? 1 - footprintAnchor : footprintAnchor) : 0;
            return new(bounds.X + originX + offset.X, bounds.Y + bounds.Height - offset.Y);
        }
    }
    private readonly record struct Placement(int Id, int Grade, Rect Bounds, bool Flip, float Anchor, int Key);
    private static readonly Color[] Shades = [new(114,121,133),new(94,102,116),new(75,84,100),
        new(55,65,84),new(36,48,69),new(21,36,64)];
    private static readonly (int X,int Y)[] MoonJets = [(-23,-22),(24,-22),(-32,-58),(-14,-65),(11,-65),(30,-58)];
    private static readonly (int X,int Y)[] AngelJets = [(-3,-56),(60,-56),(0,-80),(10,-80),(47,-80),(54,-80)];
    private readonly Dictionary<string,Rect> frames = [];
    private readonly Dictionary<(int,int),Lamp[]> groups;
    private readonly List<Placement> objects = [];
    private readonly ResourceLeaseGroup particleLeases = new();
    private readonly Dictionary<string,ParticleAsset> assets = [];
    private readonly Dictionary<(int Key,string Emitter,int Slot),ParticleSystem> systems = [];
    private readonly HashSet<(int,string,int)> visible = [];
    private readonly List<(int,string,int)> stale = [];
    private readonly ResourceManager resources;
    private readonly ParticleRenderer renderer;
    private readonly RenderContext render;
    private DeviceImage? world;
    private DrawingContext? worldCanvas;
    private readonly Image atlas;
    private readonly ASpriteSheet flame;
    private double started, time;
    private double? dayStarted;
    private float delta;
    private int shade = -1;
    internal bool Active => shade >= 0;
    internal double Elapsed => time - started;
    internal double? OwlDayElapsed => dayStarted is {} start ? time-start : null;

    internal ManorNight(ManorContent content, ResourceManager resources, RenderContext render)
    {
        this.resources = resources;
        this.render = render;
        renderer = new(render);
        using var doc = JsonDocument.Parse(content.Data("Scenery_night_positions"));
        foreach (var p in doc.RootElement.GetProperty("frames").EnumerateObject())
        {
            var r=p.Value;
            frames.Add(p.Name,new(r[0].GetInt32(),r[1].GetInt32(),r[2].GetInt32(),r[3].GetInt32()));
        }
        groups = ReadLightBindings(doc.RootElement);
        atlas = content.Picture("Scenery_night_lamps");
        using var data = new MemoryStream(content.Data("Scenery_night_flameMotion"),false);
        flame = ASpriteSheet.Load(data,content.Picture("Scenery_night_flame"));
    }

    internal static Dictionary<(int, int), Lamp[]> ReadLightBindings(JsonElement data)
    {
        var bindings = new Dictionary<(int, int), Lamp[]>();
        foreach (var row in data.GetProperty("bindings").EnumerateObject())
        {
            var key = row.Name.Split('_');
            bindings.Add((int.Parse(key[0], CultureInfo.InvariantCulture), int.Parse(key[1], CultureInfo.InvariantCulture)),
                row.Value.EnumerateArray().Select(light =>
                {
                    var xy = light.GetProperty("xy");
                    return new Lamp(light.GetProperty("frame").GetString()!, new(xy[0].GetSingle(), xy[1].GetSingle()),
                        new(xy[2].GetSingle(), xy[3].GetSingle()), light.GetProperty("scale").GetSingle(),
                        light.GetProperty("mirror").GetBoolean(), light.GetProperty("inverse").GetBoolean());
                }).ToArray());
        }
        return bindings;
    }

    internal DrawingContext BeginWorld(Rect view)
    {
        if (world == null || world.Width != view.Width || world.Height != view.Height)
        {
            world?.Dispose();
            world = render.GraphicsDriver.CreateRenderTarget(view.Width, view.Height);
            worldCanvas = render.CreateGraphics(world);
        }
        worldCanvas!.PushState();
        worldCanvas.Translate(-view.X, -view.Y);
        return worldCanvas;
    }

    internal static int Stage(DateTimeOffset now) => FarmGame.ManorNightStage(now);

    internal void Begin(int stage, double animationTime)
    {
        if (Active && stage < 0) dayStarted = animationTime;
        if (!Active || stage < 0)
        {
            started = animationTime;
            systems.Clear();
        }
        delta = (float)Math.Clamp(animationTime-time,0,.25);
        time=animationTime;
        shade=stage;
        objects.Clear();
        visible.Clear();
    }

    internal bool Object(DrawingContext g,int id,int level,Rect r,bool flip,float anchor,int key)
    {
        if (level < 0 || id <= 0) return false;
        RegisterObjectLight(id, level, r, flip, anchor, key);
        if (id is not (14282 or 14525 or 22014)) return false;
        var source=frames[id.ToString(CultureInfo.InvariantCulture)];
        g.DrawImageMirror(atlas,r,source,flip);
        return true;
    }

    internal void RegisterObjectLight(int id, int level, Rect bounds, bool flip, float anchor, int key)
    {
        int family = id switch { >=5001 and <=5004 or 5013 => 5001, >=5005 and <=5008 or 5014 => 5005, _ => id };
        bool eligible = family switch {5001 or 5005 => level>=2,5011 or 5012=>level>=1,_=>true};
        int grade = id == 14978 ? 0 : level;
        if (eligible && (groups.ContainsKey((family, grade)) || id is 16132 or 16224 or 14947 or 14948))
            objects.Add(new(family, grade, bounds, flip, anchor, key));
    }

    internal void Finish(DrawingContext g,Vector2 camera,float mapHeight,Rect view,Rect mapBounds)
    {
        worldCanvas!.PopState();
        g.PushState();
        g.ColorizeImages = true;
        // Original GL_DST_COLOR / GL_SRC_COLOR gives D*C + C*D, including blue > 1 at dusk.
        g.Color = Shades[shade];
        g.DrawMode = DrawMode.Normal;
        g.DrawImage(world!,view.X,view.Y);
        g.DrawMode = DrawMode.Additive;
        g.DrawImage(world!,view.X,view.Y);
        g.DrawMode = DrawMode.Normal;
        g.Color = Color.White;
        g.ClipRect(mapBounds);
        foreach (var placement in objects) DrawObjectLights(g, placement);
        if (Elapsed>=1)
            DrawEmitter(g,-1,"firefly",0,new(1.5f*ManorApp.Width-camera.X,mapHeight-camera.Y-.8f*ManorApp.Height));
        stale.Clear();
        foreach (var key in systems.Keys)
            if (!visible.Contains(key)) stale.Add(key);
        foreach (var key in stale) systems.Remove(key);
        g.PopState();
    }

    private void DrawObjectLights(DrawingContext g,Placement o)
    {
        Rect r=o.Bounds;
        float footX = r.X+r.Width*(o.Flip?1-o.Anchor:o.Anchor);
        Vector2 bottomLeft = new(r.X,r.Y+r.Height);
        if (o.Id is 16132 or 16224)
        {
            DrawEmitter(g,o.Key,o.Id==16132?"world_tree_top":"wish_tree",0,bottomLeft+new Vector2(.5f*r.Width,-.77f*r.Height));
            if (o.Id==16132)
            {
                DrawEmitter(g,o.Key,"world_tree_left",0,bottomLeft+new Vector2(.24f*r.Width,-.62f*r.Height));
                DrawEmitter(g,o.Key,"world_tree_right",0,bottomLeft+new Vector2(.76f*r.Width,-.61f*r.Height));
            }
            return;
        }
        if (o.Id is 14947 or 14948)
        {
            var point=new Vector2(footX,bottomLeft.Y-r.Height*.5f-(o.Id==14947?30:20));
            float scale = o.Id==14947?.45f:.6f;
            float pulse = 1+.35f*(1-Math.Abs((float)(Elapsed%2)-1));
            DrawLamp(g,"fireeffect",point+new Vector2(0,30),scale*pulse,false);
            flame.Draw(g,0,Elapsed,point.X,point.Y,scale);
            return;
        }
        foreach (var lamp in groups[(o.Id,o.Grade)])
        {
            // Fountains and ponds move their emitter back to the node's footprint anchor.
            var point = lamp.Center(r, o.Flip, o.Anchor, o.Id is 14148 or 14511 or 22013 or 22015);
            if (o.Id==14148) { DrawEmitter(g,o.Key,"moonlightPool",0,point); continue; }
            if (o.Id==14933)
            {
                double phase=Elapsed%4;
                int frame=(int)(Elapsed/4)%3+2;
                DrawLamp(g,"14933_"+frame,point,1,false,opacity:(int)(255*(1-Math.Abs(phase-2)/2)));
                continue;
            }
            if (o.Id is 14514 or 14516)
                DrawStarLamp(g,atlas,frames[lamp.Frame],point,Elapsed);
            else if (o.Id == 14511)
            {
                float cycle=(float)(Elapsed%3);
                float pulse=1-Math.Abs(cycle-1.5f)/1.5f;
                int opacity=(int)(255-(cycle<1.5 && Elapsed<1.5?0:155*(1-pulse)));
                DrawLamp(g,lamp.Frame,point,1+.2f*pulse,false,(float)(Elapsed*Math.PI/9),opacity);
            }
            else DrawLamp(g,lamp.Frame,point,lamp.Scale,lamp.Inverse?!o.Flip:lamp.Mirror&&o.Flip);
            if (o.Id is 14511 or 22013 or 22015)
            {
                bool moon=o.Id==14511;
                DrawEmitter(g,o.Key,moon?"moonlight":"treviStar",0,point,o.Id==22015);
                if (o.Id==22015) continue;
                var jets=moon?MoonJets:AngelJets;
                for (int i=0;i<jets.Length;i++)
                    DrawEmitter(g,o.Key,"moonlightFountain",i,point+new Vector2(jets[i].X+(!moon&&o.Flip?-56:0),-jets[i].Y));
                if (!moon) DrawEmitter(g,o.Key,"moonlightPool",0,point+new Vector2(-10+(o.Flip?16:0),96));
            }
        }
    }

    private static void DrawStarLamp(DrawingContext g,Image atlas,Rect source,Vector2 center,double elapsed)
    {
        float cycle = (float)(elapsed % 3);
        float pulse = 1 - Math.Abs(cycle - 1.5f) / 1.5f;
        DrawLampFrame(g, atlas, source, center, 1, false, (float)(elapsed * Math.PI / 9), (int)(255 - 105 * pulse));
    }

    private void DrawLamp(DrawingContext g,string name,Vector2 center,float scale,bool flip,float radians=0,int opacity=255) =>
        DrawLampFrame(g,atlas,frames[name],center,scale,flip,radians,opacity);

    private static void DrawLampFrame(DrawingContext g,Image image,Rect source,Vector2 center,float scale,bool flip,float radians,int opacity)
    {
        g.Color = new Color(255,255,255,opacity);
        var matrix=Transform2D.Identity;
        matrix.Scale(flip?-scale:scale,scale);
        if (radians!=0) matrix.RotateRad(-radians);
        g.DrawImageMatrix(image,ref matrix,source,center.X,center.Y);
        g.Color = Color.White;
    }

    private void DrawEmitter(DrawingContext g,int key,string name,int slot,Vector2 point,bool enlarged=false)
    {
        if (!assets.TryGetValue(name,out var asset))
            assets.Add(name,asset=particleLeases.Load(resources.Get<ParticleAsset>(new("mole","Scenery_night_ps_"+name))));
        var handle=(key,name,slot);
        visible.Add(handle);
        if (!systems.TryGetValue(handle,out var system))
        {
            var spec=asset.Definition;
            if (name=="firefly") spec=spec with { Position=Vector2.Zero,PositionVariance=new(2*ManorApp.Width,.9f*ManorApp.Height),BlendSource=770,BlendDestination=1 };
            if (enlarged) spec=spec with {StartSize=40,EndSize=300};
            systems.Add(handle,system=new(spec,(uint)Random.Shared.Next(1,int.MaxValue)) { PositionType=ParticlePositionType.Grouped });
        }
        system.Update(delta);
        renderer.Draw(g,system,asset.Texture,Matrix3x2.CreateScale(1,-1)*Matrix3x2.CreateTranslation(point));
    }

    public void Dispose()
    {
        particleLeases.Dispose();
        assets.Clear();
        world?.Dispose();
    }
}
