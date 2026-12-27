using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Core;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Tasks;

internal sealed class ActivityCenterView(StoryJournal journal, ManorContent content, UiManager ui, FontCatalog fonts, Action<int> sound) : IDisposable
{
    internal enum Leaf { Forecast = 1, Seabed, Invitations, Calendar, Bulletin, Codes, Gifts }
    internal Leaf Current { get; private set; } = Leaf.Forecast;
    private readonly DailyQuestView calendar = new(journal);
    private readonly EventQuestView bulletin = new(journal, content);
    private readonly LevelGiftView gifts = new();
    private readonly ActivityCodePages codes = new(ui, fonts, content);
    private SeabedView? seabed;
    private double arrowTime;
    internal int StampGiftId => calendar.StampGiftId;
    internal ManorLevelGift? LastLevelGift => gifts.LastClaimed;
    internal StoryJournal? FestivalReader => Current == Leaf.Bulletin ? bulletin.Festivals.ActiveReader : null;
    internal SpringPoemView? ActiveSpring => Current == Leaf.Bulletin ? bulletin.Festivals.ActiveSpring : null;
    internal bool UsesLegacyPointer => Current == Leaf.Seabed && seabed?.CanDig == true ||
        (Current is Leaf.Codes or Leaf.Invitations) && codes.Typing;
    internal ResidentMessageBox? Prompt => Current switch
    {
        Leaf.Calendar => calendar.Prompt,
        Leaf.Bulletin => bulletin.Prompt,
        Leaf.Seabed => seabed?.Prompt,
        _ => null
    };
    private int Inset => (int)Math.Round(10 * (1 - Math.Abs(arrowTime % 1 * 2 - 1)));
    private bool Modal => Current switch
    {
        Leaf.Seabed => seabed?.ModalOpen == true,
        Leaf.Invitations or Leaf.Codes => codes.ModalOpen,
        Leaf.Calendar => calendar.CalendarPromptOpen || calendar.StampShelfOpen,
        Leaf.Bulletin => !bulletin.ShowingBulletin || bulletin.Festivals.Reading,
        _ => false
    };

    internal void Update(FarmGame game, double seconds)
    {
        arrowTime = (arrowTime + seconds) % 1;
        if (Current is Leaf.Codes or Leaf.Invitations) codes.Update(game, Current == Leaf.Invitations);
    }

    private void Show(Leaf leaf, FarmGame game, DateTimeOffset now)
    {
        codes.Reset();
        Current = leaf;
        arrowTime = 0;
        seabed = leaf == Leaf.Seabed ? new(content, sound) : null;
        seabed?.Open(game, now);
        if (leaf == Leaf.Calendar) { calendar.Open(game,now); calendar.OpenCalendar(game); }
        if (leaf == Leaf.Bulletin) bulletin.Open(false);
        if (leaf == Leaf.Gifts) gifts.Open();
    }

    internal void Draw(DrawingContext g, ManorHud hud, FarmGame game, DateTimeOffset now)
    {
        if (Current == Leaf.Bulletin && bulletin.Festivals.Reading) { bulletin.Festivals.DrawStory(g,hud,content,game,now); return; }
        QuestBulletin.Shade(g);
        switch (Current)
        {
            case Leaf.Forecast:
                var poster = content.Activities.Get("ActivityForecast");
                g.DrawImage(poster,(ManorApp.Width - poster.Width) / 2,(ManorApp.Height - poster.Height) / 2);
                break;
            case Leaf.Seabed: seabed!.Draw(g,hud,game,now); break;
            case Leaf.Invitations or Leaf.Codes: codes.Draw(g,hud,game,Current == Leaf.Invitations); break;
            case Leaf.Calendar: calendar.Draw(g,hud,content,game,now,true,embedded:true); break;
            case Leaf.Bulletin: bulletin.Draw(g,hud,content,game,now,true,embedded:true); break;
            case Leaf.Gifts: gifts.Draw(g,hud,content,game,embedded:true); break;
        }
        if (!Modal) QuestBulletin.Controls(g,content,Current != Leaf.Forecast,Current != Leaf.Gifts,Inset);
    }

    private void Turn(int direction, FarmGame game, DateTimeOffset now)
    {
        int index = (int)Current + direction;
        if (index < (int)Leaf.Forecast || index > (int)Leaf.Gifts) return;
        Show((Leaf)index,game,now);
        sound(37);
    }

    private QuestBookAction AfterBulletin(QuestBookAction result, FarmGame game, DateTimeOffset now)
    {
        if (bulletin.GiftsOpen) Show(Leaf.Gifts,game,now);
        else if (result == QuestBookAction.OpenLocalCode) Show(Leaf.Codes,game,now);
        else if (result == QuestBookAction.OpenSign) Show(Leaf.Calendar,game,now);
        else return result;
        return QuestBookAction.None;
    }

    internal object ControlState(FarmGame game) => (Current, Modal, Current switch
    {
        Leaf.Calendar => calendar.ControlState(game),
        Leaf.Bulletin => bulletin.ControlState(game),
        Leaf.Gifts => gifts.ControlState(game),
        Leaf.Seabed => seabed!.ControlState,
        Leaf.Codes or Leaf.Invitations => codes.ControlState(game, Current == Leaf.Invitations),
        _ => null
    });

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Rect viewport)
    {
        if (Current == Leaf.Calendar)
        {
            foreach (var button in calendar.Controls(game, clock, embedded: true))
                yield return button;
        }
        else if (Current == Leaf.Bulletin)
        {
            foreach (var button in bulletin.Controls(game, clock, viewport, mainVillage: true, embedded: true))
                yield return button.Then(result => AfterBulletin(result, game, clock()));
        }
        else if (Current == Leaf.Gifts)
        {
            foreach (var button in gifts.Controls(game)) yield return button;
        }
        else if (Current == Leaf.Seabed)
        {
            foreach (var button in seabed!.Controls(game, clock)) yield return button;
        }
        else if (Current is Leaf.Codes or Leaf.Invitations)
        {
            foreach (var button in codes.Controls(game, Current == Leaf.Invitations)) yield return button;
        }
        if (!Modal)
        {
            yield return new(QuestBulletin.Back, "关闭活动中心", () => QuestBookAction.Close);
            var previous = QuestBulletin.Previous;
            var next = QuestBulletin.Next;
            if (Current != Leaf.Forecast)
                yield return QuestControl.Command(previous with { Width = previous.Width + 10 }, "上一页", () => Turn(-1, game, clock()));
            if (Current != Leaf.Gifts)
                yield return QuestControl.Command(next with { X = next.X - 10, Width = next.Width + 10 }, "下一页", () => Turn(1, game, clock()));
        }
    }

    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now)
    {
        if (Current == Leaf.Calendar) return calendar.AnswerPrompt(accepted, game, now);
        if (Current == Leaf.Bulletin) return bulletin.AnswerPrompt(accepted, game, now);
        seabed!.AnswerPrompt(accepted, game, now);
        return QuestBookAction.None;
    }

    internal void TapLegacy(Vector2 p, FarmGame game, DateTimeOffset now)
    {
        switch (Current)
        {
            case Leaf.Seabed: seabed!.TapShell(p, game, now); break;
            case Leaf.Codes when codes.Typing: codes.BlurCodeInput(p); break;
        }
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (!Modal)
        {
            if (key is KeyCode.Back or KeyCode.Escape) return QuestBookAction.Close;
            if (key is KeyCode.Prior or KeyCode.Next or KeyCode.Tab)
            { Turn(key == KeyCode.Prior ? -1 : 1,game,now); return QuestBookAction.None; }
            if (key is KeyCode.Left or KeyCode.Right && Current == Leaf.Forecast)
            { Turn(key == KeyCode.Left ? -1 : 1,game,now); return QuestBookAction.None; }
        }
        switch (Current)
        {
            case Leaf.Seabed: return seabed!.Key(key, game, now);
            case Leaf.Codes or Leaf.Invitations: codes.Key(key,game,Current == Leaf.Invitations); break;
            case Leaf.Calendar:
                if (calendar.StampShelfOpen) return calendar.KeyStampShelf(key,game,now);
                calendar.Key(key,game,now);
                break;
            case Leaf.Bulletin:
                if (bulletin.Festivals.Reading) return bulletin.Festivals.StoryKey(key, game, now);
                else if (key is KeyCode.Escape or KeyCode.Back) bulletin.Open(false);
                else return AfterBulletin(bulletin.Key(key,game,now,true),game,now);
                break;
            case Leaf.Gifts: if (gifts.Key(key,game)) return QuestBookAction.SaveGift; break;
        }
        return QuestBookAction.None;
    }

    public void Dispose() => codes.Dispose();
}
