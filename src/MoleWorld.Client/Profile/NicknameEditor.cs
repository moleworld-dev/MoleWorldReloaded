using System.Text;
using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;

namespace MoleWorld.Client.Profile;

internal sealed class NicknameEditor : IDisposable
{
    private sealed class NicknameButton(Func<UiPointerEvent, bool> acceptsPointer) : UiButtonNode
    {
        protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent e) =>
            e.Button != UiPointerButton.Secondary && acceptsPointer(e) && base.OnPointerEvent(router, e);

        protected override void DrawSelf(DrawingContext graphics) { }
    }

    private readonly UiRootHandle handle;
    private readonly UiTextInputNode field;
    private readonly TrueTypeFont font;
    private string? feedback;
    private readonly Rect bounds, cancel, done;
    private bool? pointerChoice;
    internal bool Submitted { get; private set; }
    internal bool Composing => this.field.IsComposing;
    internal string Text => this.field.Text;

    internal NicknameEditor(UiManager ui, FontCatalog fonts, Rect bounds, string nickname,
        Func<UiPointerEvent, bool> acceptsPointer)
    {
        this.bounds = bounds;
        int right = bounds.X + bounds.Width;
        cancel = new(right - 132, bounds.Y + bounds.Height + 2, 64, 44);
        done = new(right - 64, cancel.Y, 64, 44);
        font = fonts.Create(17);
        field = new()
        {
            Layout = UiLayoutSpec.Absolute(bounds.X, bounds.Y, bounds.Width, bounds.Height),
            Font = font, Text = nickname, MaxLength = PlayerPortraits.NicknameByteLimit,
            AccessibleName = ui.Services.Localization.Translate("庄园昵称"),
            KeyboardType = TextKeyboardType.Text, ReturnKeyType = TextReturnKeyType.Done,
            AutoCorrect = false, AutoCapitalize = false, SubmitOnEnter = true,
            Validator = value => value.Any(char.IsControl) ? ui.Services.Localization.Translate("昵称含无效字符") : null,
            TextColor = new(44, 32, 24), FillColor = new(255, 255, 255),
            FocusColor = new(135, 97, 58), CursorColor = new(66, 43, 34),
            Padding = new UiThickness(6, 2)
        };
        var panel = new UiPanelNode();
        panel.AddChild(field);
        AddButton(cancel, "取消", false);
        AddButton(done, "完成", true);
        var root = new UiRoot(panel) { AutoUpdateViewportFromScreen = false, UpdateWithManager = true, BlocksPointerInput = true };
        handle = ui.AddRoot(root);
        root.UpdateViewport(ManorApp.Width, ManorApp.Height);
        field.InputFilter = AcceptEdit;
        field.TextChanged += OnChanged;
        field.TextRejected += OnRejected;
        field.Submitted += OnSubmitted;

        handle.SetFocused();
        handle.InputRouter.SetFocus(field);
        field.SetCursorIndex(nickname.Length);

        void AddButton(Rect area, string label, bool save) => panel.AddChild(new NicknameButton(acceptsPointer)
        {
            Layout = UiLayoutSpec.Absolute(area.X, area.Y, area.Width, area.Height),
            AccessibleName = ui.Services.Localization.Translate(label),
            Focusable = false,
            Activated = _ => pointerChoice = save
        });
    }

    private void OnSubmitted(UiTextInputNode _, string value) => Submitted = true;

    // The original delegate rejects only a whitespace-only insertion. A mixed paste and a deletion are valid.
    private bool AcceptEdit(string next)
    {
        string current = field.Text;
        int start = Math.Min(field.SelectionStart, field.CursorIndex);
        int tail = current.Length - Math.Max(field.SelectionStart, field.CursorIndex);
        if (next.Length < start + tail || !next.AsSpan().StartsWith(current.AsSpan(0, start)) ||
            !next.AsSpan().EndsWith(current.AsSpan(current.Length - tail)))
        {
            // A native range edit need not target the current selection.
            int common = Math.Min(next.Length, current.Length);
            start = tail = 0;
            while (start < common && next[start] == current[start]) start++;
            while (tail < common - start && next[^(tail + 1)] == current[^(tail + 1)]) tail++;
        }
        var inserted = next.AsSpan(start, next.Length - tail - start);
        return inserted.IsEmpty || !inserted.IsWhiteSpace();
    }

    // This is a preview, so a too-long CJK name can still be committed via the native Done button.
    private void OnChanged(UiTextInputNode _, string text) =>
        feedback = Encoding.UTF8.GetByteCount(text.AsSpan().Trim()) > PlayerPortraits.NicknameByteLimit
            ? "仅保存前 15 字节" : null;

    private void OnRejected(UiTextInputNode _, TextRejection reason) => feedback = reason switch
    {
        TextRejection.Filter => "不能单独输入空白",
        TextRejection.LineBreak => "不支持换行",
        _ => "已达到输入上限"
    };

    // The buttons activate through the UI root. Clicking elsewhere still commits on blur.
    internal bool TappedOutsideField(Vector2 point) => !ManorHud.Inside(bounds, point);

    internal bool? TakePointerChoice()
    {
        bool? choice = pointerChoice;
        pointerChoice = null;
        return choice;
    }

    internal void Draw(DrawingContext graphics, ManorHud hud)
    {
        handle.Root.Draw(graphics);
        if (!Composing && (field.ValidationError ?? feedback) is { } message)
            hud.Wrap(graphics, message, new(bounds.X, bounds.Y - 26, bounds.Width, 26), 16, ManorHud.Ink);
        hud.Button(graphics, cancel, "取消");
        hud.Button(graphics, done, "完成", true);
    }

    public void Dispose()
    {
        field.TextRejected -= OnRejected;
        field.TextChanged -= OnChanged;
        field.Submitted -= OnSubmitted;
        handle.Dispose();
        font.Dispose();
    }
}
