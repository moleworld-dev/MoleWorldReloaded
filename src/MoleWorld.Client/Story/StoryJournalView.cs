using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client.Story;

internal sealed class StoryJournalView(StoryJournal journal, bool campaign = false, string? eventTitle = null)
{
    static Rect ContentsButton(Rect view) => new(view.X + 22, view.Y + 16, 115, 45);
    static Rect CloseButton(Rect view) => new(view.X + view.Width - 163, view.Y + 16, 140, 45);
    static readonly Rect PrevPage = new(400, 627, 106, 38);
    static readonly Rect NextPage = new(719, 627, 106, 38);
    static readonly string[] Series = ["farm", "holiday", "time", "vip"];
    const int PageSize = 6;

    readonly StoryChapter[][] contents = Series
        .Select(series => journal.Chapters.Where(ch => ch.Series == series).ToArray()).ToArray();
    private bool IsArchive => !campaign && eventTitle==null;
    bool indexOpen;
    int category;
    int selection;

    private JournalLine? displayedLine;
    private long started;
    private bool revealed;

    private double LineSeconds()
    {
        if (!ReferenceEquals(displayedLine,journal.Current))
        {
            displayedLine=journal.Current;
            started=System.Diagnostics.Stopwatch.GetTimestamp();
            revealed=false;
        }
        return System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds;
    }

    private static string SpokenText(string text) => text.Trim(' ', '\t', '\u00a0', '\u3000');

    // ccTouchesEnded completes a running label first, then advances on the next release.
    internal bool Advance()
    {
        double elapsed=LineSeconds();
        if (!revealed && elapsed*10 < SpokenText(journal.Current.Text).Length) { revealed=true; return false; }
        return !journal.Next();
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, Rect? controlsViewport = null)
    {
        JournalLine line=journal.Current;
        double elapsed=LineSeconds();
        g.SetColorizeImages(false);
        void At(string id,IpadUi.Placement p,bool bottom=false,bool mirror=false)
        {
            var image=content.Picture(id);
            int x=(int)MathF.Round(p.X-image.Width*.5f);
            int y=(int)MathF.Round(768-p.Y-image.Height*(bottom ? 1f : .5f));
            g.DrawImageMirror(image,x,y,mirror);
        }
        Rect view = ManorHud.CanvasBounds(g);
        if (journal.Chapter.Series == "holiday")
            At(line.Backdrop,IpadUi.StoryBackground);
        else
            g.DrawImage(content.Picture(line.Backdrop), view.X, view.Y, view.Width, view.Height);
        if (indexOpen) { DrawIndex(g,hud); return; }

        // StoryLayer.nextStep installs each node using its tag as its draw order.
        At("StoryTalkBack",IpadUi.StoryDialogBox);
        for (int i=0;i<Math.Min(2,line.Cast.Count);i++)
        {
            string picture=line.Cast[i].Portrait;
            if (!string.IsNullOrEmpty(picture))
                At(picture,i==0 ? IpadUi.StoryLeftNpc : IpadUi.StoryRightNpc,bottom:true,mirror:i==1);
        }
        var step=journal.Chapter.Steps[journal.StepIndex];
        bool left=step.Cast.Length>0 && step.Speaker==step.Cast[0];
        var text=IpadUi.StoryContent;
        string words=SpokenText(line.Text);
        int length=revealed ? words.Length : (int)Math.Min(words.Length,elapsed*10);
        hud.Wrap(g,words[..length],new(text.X,768-text.Y,text.Width,text.Height),IpadUi.StoryFontSize,
            left ? new Color(0x79,0x27,0x04) : new Color(0x66,0x33,0x66), literal: true);
        At(left ? "StoryTalkLeft" : "StoryTalkRight",left ? IpadUi.StoryLeftArrow : IpadUi.StoryRightArrow);
        var paw=content.Picture("DialogPaw");
        double phase=elapsed%.4;
        int w=(int)Math.Round(paw.Width*(1+.5*phase)),h=(int)Math.Round(paw.Height*(1+.5*phase));
        var anchor=IpadUi.StoryTouchHint;
        g.SetColorizeImages(true);g.SetColor(new Color(255,255,255,255-(int)(127.5*phase)));
        g.DrawImage(paw,anchor.X-w/2,768-anchor.Y-h/2,w,h);
        g.SetColorizeImages(false);

        // The offline archive keeps explicit touch navigation outside the spoken line.
        if (IsArchive)
        {
            Rect controls = controlsViewport ?? view;
            hud.Button(g,ContentsButton(controls),"章节目录");
            hud.Button(g,CloseButton(controls),"返回庄园");
        }
    }

    private void DrawIndex(DrawingContext g, ManorHud hud)
    {
        ManorHud.ShadeViewport(g, new(32, 28, 26, 150));
        ManorHud.Panel(g, new Rect(107, 76, 810, 615), ManorHud.Brown, ManorHud.Cream);
        hud.Text(g, "故事手记", 150, 111, 29, ManorHud.Ink);
        hud.Button(g, new Rect(744, 102, 127, 41), "返回对话");
        for (int i = 0; i < Series.Length; i++)
            hud.Button(g, CategoryRect(i), StoryJournal.SeriesName(Series[i]), i == category);

        StoryChapter[] list = contents[category];
        int page = selection / PageSize;
        int start = page * PageSize;
        for (int i = start; i < Math.Min(start + PageSize, list.Length); i++)
        {
            var section = list[i];
            var rect = ChapterRect(i - start);
            if (i == selection)
                ManorHud.Panel(g, rect, new Color(199, 137, 71), new Color(255, 225, 162));
            hud.Text(g, hud.Format($"第 {section.Id} 章"), rect.X + 13, rect.Y + 7, 21, ManorHud.Ink);
            string preview = section.Steps[0].Text.Trim();
            if (preview.Length > 22) preview = preview[..21] + "…";
            hud.Text(g, preview, rect.X + 13, rect.Y + 36, 17, ManorHud.Brown);
        }
        if (page > 0) hud.Button(g, PrevPage, "上一页");
        int pages = (list.Length + PageSize - 1) / PageSize;
        hud.Text(g, $"{page + 1} / {pages}", 568, 636, 19, ManorHud.Ink);
        if (page + 1 < pages) hud.Button(g, NextPage, "下一页");
    }

    internal int ContentsPage => indexOpen ? 1 + Series.Length * (selection / PageSize) + category : 0;

    internal void AddArchiveControls(ManorContent content, Rect view, Action<Rect, string, Action> add, Action close)
    {
        if (!indexOpen)
        {
            add(view, "继续阅读", () => { if (Advance()) ShowIndex(); });
            add(ContentsButton(view), "章节目录", ShowIndex);
            add(CloseButton(view), "返回庄园", close);
            return;
        }
        add(new(744, 102, 127, 41), "返回阅读", () => indexOpen = false);
        for (int i = 0; i < Series.Length; i++)
        {
            int index = i;
            add(CategoryRect(i), StoryJournal.SeriesName(Series[i]), () => SetCategory(index));
        }
        int start = selection / PageSize * PageSize;
        for (int i = start; i < Math.Min(start + PageSize, contents[category].Length); i++)
        {
            int index = i;
            add(ChapterRect(i - start), content.Format($"第 {contents[category][i].Id} 章"), () => OpenSelection(index));
        }
        if (start > 0) add(PrevPage, "上一页", () => MovePage(-1));
        if (start + PageSize < contents[category].Length) add(NextPage, "下一页", () => MovePage(1));
    }

    internal bool Key(KeyCode key)
    {
        if (!IsArchive)
        {
            if (key is KeyCode.Escape or KeyCode.Back) return true;
            if (key == KeyCode.Left) journal.Previous();
            if (key==KeyCode.Right) return !journal.Next();
            return key is KeyCode.Space or KeyCode.Return && Advance();
        }
        if (indexOpen)
        {
            switch (key)
            {
                case KeyCode.Escape:
                case KeyCode.Back: indexOpen = false; break;
                case KeyCode.Left:
                case KeyCode.Prior: MovePage(-1); break;
                case KeyCode.Right:
                case KeyCode.Next: MovePage(1); break;
                case KeyCode.Up: selection = Math.Max(0, selection - 1); break;
                case KeyCode.Down: selection = Math.Min(contents[category].Length - 1, selection + 1); break;
                case KeyCode.Tab: SetCategory((category + 1) % Series.Length); break;
                case KeyCode.Return:
                case KeyCode.Space: OpenSelection(selection); break;
            }
        }
        else
        {
            switch (key)
            {
                case KeyCode.Escape:
                case KeyCode.Back: return true;
                case KeyCode.Tab: ShowIndex(); break;
                case KeyCode.Prior: journal.PreviousChapter(); break;
                case KeyCode.Next: journal.NextChapter(); break;
                case KeyCode.Left: journal.Previous(); break;
                case KeyCode.Right: if (!journal.Next()) ShowIndex(); break;
                case KeyCode.Space:
                case KeyCode.Return: if (Advance()) ShowIndex(); break;
            }
        }
        return false;
    }

    private void ShowIndex()
    {
        category = Array.IndexOf(Series, journal.Chapter.Series);
        selection = Array.FindIndex(contents[category], section => section.Id == journal.Chapter.Id);
        indexOpen = true;
    }

    private void SetCategory(int index)
    {
        category = index;
        selection = 0;
    }

    private void OpenSelection(int index)
    {
        StoryChapter section = contents[category][index];
        journal.SelectChapter(section.Series, section.Id);
        indexOpen = false;
    }

    private void MovePage(int delta)
    {
        int start = (selection / PageSize + delta) * PageSize;
        if (start >= 0 && start < contents[category].Length) selection = start;
    }

    private static Rect CategoryRect(int index) => new(145, 182 + 58 * index, 152, 48);
    private static Rect ChapterRect(int row) => new(330, 161 + row * 75, 534, 68);
}
