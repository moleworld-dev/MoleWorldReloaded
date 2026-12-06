using WindEngine;

namespace MoleWorld.Client.Tasks;

internal readonly record struct QuestControl(Rect Bounds, string Label, Func<QuestBookAction> Activate)
{
    internal static QuestControl Command(Rect bounds, string label, Action run) =>
        new(bounds, label, () => { run(); return QuestBookAction.None; });

    internal QuestControl Then(Func<QuestBookAction, QuestBookAction> after)
    {
        var activate = Activate;
        return this with { Activate = () => after(activate()) };
    }
}
