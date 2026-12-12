using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Painting;

internal sealed class PaintingRoom(IGraphicsDriver driver, PaintingBook book, ManorContent assets) : IDisposable
{
    private static readonly (string Asset, string Reference, string Name, int Level)[] Plates =
    [
        ("PaintingVisitor", "PaintingVisitorReference", "小摩尔", 9),
        ("PaintingBowl", "PaintingBowlReference", "烘焙碗", 12),
        ("PaintingCrate", "PaintingCrateReference", "矿场木箱", 15),
        ("PaintingGirl", "PaintingGirlReference", "双辫摩尔", 18),
    ];
    private static readonly Color[] Palette =
        [new(221,73,78), new(246,151,54), new(248,207,72), new(102,174,101),
         new(75,158,208), new(159,116,195), new(113,79,63), new(255,255,255)];
    internal static readonly Rect Paper = new(56, 174, PaintingBook.Width, PaintingBook.Height);
    private static readonly Rect Back = new(817, 50, 151, 50), Fine = new(758,252,98,51),
        Broad = new(866,252,98,51), UndoButton = new(758,523,206,51);
    private static readonly Rect ReferencePanel = new(758, 113, 206, 122), ReferenceBounds = new(852, 120, 104, 108);
    private readonly int[] pixels = new int[PaintingBook.Width * PaintingBook.Height];
    private readonly DeviceImage?[] previews = new DeviceImage?[PaintingBook.Count];
    private readonly bool[] previewDirty = new bool[PaintingBook.Count];
    private DeviceImage? texture;
    private bool upload, penDown, drawingGesture, keyCursor;
    private Vector2 cursor = new(Paper.X + Paper.Width / 2, Paper.Y + Paper.Height / 2);
    private InkStroke? active;
    private string? notice;
    private int pointCount, level;
    internal bool Editing { get; private set; }
    internal bool Closed { get; private set; }
    internal int StrokeCount => book.Sheets[book.Selected].Count;
    private static Rect Card(int i) => new(48 + i % 2 * 475, 190 + i / 2 * 223, 452, 202);
    private static Rect Swatch(int i) => new(760 + (i % 4) * 53, 377 + (i / 4) * 55, 46, 46);

    internal void Open(int manorLevel)
    {
        level = manorLevel;
        Closed = Editing = false;
        notice = null;
    }

    internal void Press(Vector2 p)
    {
        drawingGesture = Editing && ManorHud.Inside(Paper,p);
        if (!drawingGesture) return;
        EndStroke();
        keyCursor = false;
        Start(p);
    }

    internal void Move(Vector2 p)
    {
        if (!drawingGesture || active == null) return;
        if (ManorHud.Inside(Paper,p))
        {
            Add(p);
            return;
        }

        // The final segment follows the drag until it first crosses the edge of the paper.
        var last = active.Points[^1];
        var from = new Vector2(Paper.X + last.X, Paper.Y + last.Y);
        var delta = p - from;
        var edge = Vector2.Clamp(p, new(Paper.X, Paper.Y), new(Paper.X + Paper.Width - 1, Paper.Y + Paper.Height - 1));
        float fraction = p.X == edge.X ? 1 : (edge.X - from.X) / delta.X;
        if (p.Y != edge.Y) fraction = Math.Min(fraction, (edge.Y - from.Y) / delta.Y);
        Add(from + delta * fraction);
        EndStroke();
    }

    internal void Release(Vector2 p)
    {
        if (drawingGesture)
        {
            Move(p);
            EndStroke();
            drawingGesture = false;
        }
    }

    internal void Cancel()
    {
        EndStroke();
        drawingGesture = false;
    }

    internal void AddControls(Action<Rect, string, Action> add)
    {
        add(Back, Editing ? "返回画册" : "返回庄园", Leave);
        if (!Editing)
        {
            for (int i = 0; i < Plates.Length; i++)
            {
                int sheet = i;
                add(Card(i), Plates[i].Name, () => Select(sheet));
            }
            return;
        }
        add(Fine, "细笔", () => SetPen(false));
        add(Broad, "粗笔", () => SetPen(true));
        add(UndoButton, "撤销一笔", Undo);
        string[] colors = ["红色", "橙色", "黄色", "绿色", "蓝色", "紫色", "棕色", "白色"];
        for (int i = 0; i < Palette.Length; i++)
        {
            int color = i;
            add(Swatch(i), colors[i], () => SetColor(color));
        }
    }

    internal void Key(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) { Leave(); return; }
        if (!Editing)
        {
            if (key is KeyCode.Left or KeyCode.Right) book.Selected ^= 1;
            if (key is KeyCode.Up or KeyCode.Down) book.Selected ^= 2;
            if (key is KeyCode.Space or KeyCode.Return) Select(book.Selected);
            return;
        }
        if (key is KeyCode.Space or KeyCode.Return)
        {
            keyCursor = true;
            if (penDown) EndStroke(); else Start(cursor);
        }
        else if (key == KeyCode.Tab) SetColor((book.Color + 1) % Palette.Length);
        else if (key == (KeyCode)'F') SetPen(!book.Wide);
        else if (key == (KeyCode)'Z' || key == (KeyCode)'J') Undo();
        else if ((int)key >= '1' && (int)key <= '8') SetColor((int)key - '1');
    }

    internal void Aim(float x, float y)
    {
        if (!Editing || drawingGesture || (x == 0 && y == 0)) return;
        keyCursor = true;
        cursor = Vector2.Clamp(cursor + new Vector2(x,y), new(Paper.X,Paper.Y), new(Paper.X+Paper.Width-1,Paper.Y+Paper.Height-1));
        if (penDown) Add(cursor);
    }

    private void Select(int index)
    {
        book.Selected = index;
        if (level < Plates[index].Level) { notice = assets.Format($"庄园达到 {Plates[index].Level} 级可画这张画稿"); return; }
        book.Dirty = true;
        Editing = true;
        keyCursor = false;
        cursor = new(Paper.X + Paper.Width/2, Paper.Y + Paper.Height/2);
        notice = null;
        Rebuild();
    }

    private void Leave()
    {
        Cancel();
        notice = null;
        if (Editing) Editing = false; else Closed = true;
    }

    private void SetColor(int index) { EndStroke(); book.Color = index; book.Dirty = true; }
    private void SetPen(bool wide) { EndStroke(); book.Wide = wide; book.Dirty = true; }

    private void Start(Vector2 position)
    {
        var sheet = book.Sheets[book.Selected];
        if (sheet.Count >= PaintingBook.StrokeLimit || pointCount >= PaintingBook.PointLimit)
        { notice = "画纸已满，可撤销最后一笔"; return; }
        active = new((byte)book.Color, book.Wide, []);
        sheet.Add(active);
        penDown = true;
        Add(position);
    }

    private void Add(Vector2 pos)
    {
        if (active == null) return;
        var p = new InkPoint((short)Math.Clamp((int)(pos.X-Paper.X),0,Paper.Width-1),
            (short)Math.Clamp((int)(pos.Y-Paper.Y),0,Paper.Height-1));
        if (active.Points.Count > 0 && active.Points[^1] == p) return;
        if (pointCount >= PaintingBook.PointLimit) { EndStroke(); notice = "画纸已满，可撤销最后一笔"; return; }
        Raster(active.Points.Count == 0 ? p : active.Points[^1], p, active);
        active.Points.Add(p);
        pointCount++;
        upload = true;
    }

    private void EndStroke()
    {
        if (active != null) { book.Dirty = true; previewDirty[book.Selected] = true; }
        active = null;
        penDown = false;
    }

    private void Undo()
    {
        EndStroke();
        var sheet = book.Sheets[book.Selected];
        if (sheet.Count == 0) return;
        sheet.RemoveAt(sheet.Count-1);
        book.Dirty = true;
        previewDirty[book.Selected] = true;
        notice = null;
        Rebuild();
    }

    private void Rebuild()
    {
        pointCount = RenderInk(book.Sheets[book.Selected]);
        upload = true;
    }

    private int RenderInk(List<InkStroke> strokes)
    {
        Array.Fill(pixels,-1);
        int count = 0;
        foreach (var line in strokes)
        {
            var previous = line.Points[0];
            foreach (var p in line.Points) { Raster(previous,p,line); previous = p; }
            count += line.Points.Count;
        }
        return count;
    }

    private DeviceImage Preview(int index)
    {
        if (previews[index] is {} cached && !previewDirty[index]) return cached;
        const int w = PaintingBook.Width/4, h = PaintingBook.Height/4;
        RenderInk(book.Sheets[index]);
        var reduced = new int[w*h];
        for (int y=0; y<h; y++)
            for (int x=0; x<w; x++)
                reduced[y*w+x] = pixels[(y*4+2)*PaintingBook.Width + x*4+2];
        var image = previews[index] ??= driver.CreateImage(w,h);
        driver.SetImageData(image,reduced);
        previewDirty[index] = false;
        return image;
    }

    private void Raster(InkPoint from, InkPoint to, InkStroke line)
    {
        var color = Palette[line.Color];
        int value = unchecked((int)0xff000000) | color.Red | color.Green << 8 | color.Blue << 16;
        int dx = to.X-from.X, dy = to.Y-from.Y, radius = line.Wide ? 13 : 4;
        int steps = Math.Max(1, Math.Max(Math.Abs(dx),Math.Abs(dy)) / (radius / 2));
        for (int i=0; i<=steps; i++)
        {
            int cx = from.X + dx*i/steps, cy = from.Y + dy*i/steps;
            for (int y = Math.Max(0,cy-radius); y <= Math.Min(Paper.Height-1,cy+radius); y++)
            {
                int half = (int)Math.Sqrt(radius*radius - (y-cy)*(y-cy));
                int left = Math.Max(0,cx-half), right = Math.Min(Paper.Width-1,cx+half);
                Array.Fill(pixels,value,y*Paper.Width+left,right-left+1);
            }
        }
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, string? saveError)
    {
        g.SetColor(new Color(239,228,205)); g.FillRect(0,0,1024,768);
        g.DrawImage(content.Picture("PaintingTitle"),45,34,153,80);
        hud.Text(g,"单机补绘",222,49,26,ManorHud.Ink);
        hud.Button(g,Back,Editing ? "返回画册" : "返回庄园");
        if (!Editing)
        {
            hud.Text(g,"从庄园原图提取的四张画稿",51,131,23,ManorHud.Ink);
            for (int i=0; i<Plates.Length; i++)
            {
                var r = Card(i);
                ManorHud.Panel(g,r,i == book.Selected ? ManorHud.Orange : ManorHud.Brown,Color.White);
                if (book.Sheets[i].Count != 0) g.DrawImage(Preview(i),r.X+6,r.Y+13,236,174);
                g.DrawImage(content.Picture(Plates[i].Asset),r.X+6,r.Y+13,236,174);
                hud.Text(g,Plates[i].Name,r.X+236,r.Y+46,25,ManorHud.Ink);
                string state = level < Plates[i].Level ? content.Format($"庄园 {Plates[i].Level} 级解锁") :
                    book.Sheets[i].Count > 0 ? "继续上色" : "开始上色";
                hud.Text(g,state,r.X+236,r.Y+107,18,ManorHud.Ink);
            }
            hud.Text(g,saveError ?? notice ?? "选一张画稿，作品会保存在本机。",50,670,19,ManorHud.Ink);
            return;
        }
        var plate = Plates[book.Selected];
        g.DrawImage(content.Picture("PaintingGameIcon"), 56, 116, 48, 35);
        hud.Text(g, plate.Name, 116, 123, 25, ManorHud.Ink);
        g.SetColor(ManorHud.Brown); g.FillRect(Paper.X-3,Paper.Y-3,Paper.Width+6,Paper.Height+6);
        texture ??= driver.CreateImage(Paper.Width,Paper.Height);
        if (upload) { driver.SetImageData(texture,pixels); upload = false; }
        g.DrawImage(texture,Paper.X,Paper.Y);
        g.DrawImage(content.Picture(plate.Asset), Paper.X, Paper.Y);
        if (keyCursor)
        {
            g.SetColor(ManorHud.Brown); g.DrawRect((int)cursor.X-6,(int)cursor.Y-6,12,12);
        }
        ManorHud.Panel(g, ReferencePanel, ManorHud.Brown, Color.White);
        hud.Text(g, "彩色对照", 770, 163, 19, ManorHud.Ink);
        var reference = content.Picture(plate.Reference);
        float scale = Math.Min((float)ReferenceBounds.Width / reference.Width, (float)ReferenceBounds.Height / reference.Height);
        int width = (int)MathF.Round(reference.Width * scale), height = (int)MathF.Round(reference.Height * scale);
        g.DrawImage(reference, ReferenceBounds.X + (ReferenceBounds.Width - width) / 2,
            ReferenceBounds.Y + (ReferenceBounds.Height - height) / 2, width, height);
        hud.Button(g,Fine,"细笔",!book.Wide); hud.Button(g,Broad,"粗笔",book.Wide);
        hud.Text(g,"颜色",758,329,23,ManorHud.Ink);
        for (int i=0; i<Palette.Length; i++)
        {
            Rect r = Swatch(i);
            ManorHud.Panel(g,r,i == book.Color ? ManorHud.Ink : new Color(181,160,135),Palette[i]);
            if (i == book.Color) { g.SetColor(Color.White); g.DrawRect(r.X+5,r.Y+5,r.Width-10,r.Height-10); }
        }
        hud.Button(g,UndoButton,"撤销一笔");
        hud.Text(g,saveError ?? notice ?? content.Format($"本机画册 · {StrokeCount} 笔"),758,606,17,ManorHud.Ink);
        hud.Text(g,"拖动画笔上色。方向键移动，回车落笔或抬笔，Tab 换色。",56,692,17,ManorHud.Ink);
    }

    public void Dispose()
    {
        texture?.Dispose();
        foreach (var preview in previews) preview?.Dispose();
    }
}
