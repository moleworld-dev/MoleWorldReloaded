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
    private readonly ITextInputHandler? input;
    private readonly Rect bounds, cancel, done;
    private string previousText;
    private bool? pointerChoice;
    internal bool Submitted { get; private set; }
    internal bool Composing { get; private set; }
    internal string Text => this.field.Text;

    internal NicknameEditor(UiManager ui, FontCatalog fonts, Rect bounds, string nickname,
        Func<UiPointerEvent, bool> acceptsPointer)
    {
        this.bounds = bounds;
        previousText = nickname;
        int right = bounds.X + bounds.Width;
        cancel = new(right - 132, bounds.Y + bounds.Height + 2, 64, 44);
        done = new(right - 64, cancel.Y, 64, 44);
        font = fonts.Create(17);
        field = new()
        {
            Layout = UiLayoutSpec.Absolute(bounds.X, bounds.Y, bounds.Width, bounds.Height),
            Font = font, Text = nickname, MaxLength = 15, AccessibleName = ui.Services.Localization.Translate("庄园昵称"),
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
        field.TextChanged += OnChanged;
        field.Submitted += OnSubmitted;
        input = ui.Services.TextInput;
        if (input != null)
        {
            input.TextComposition += OnComposition;
            input.TextInput += OnNativeText;
        }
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

    private void OnSubmitted(UiTextInputNode _, string value) => Submitted = !Composing;
    private void OnComposition(object? _, TextCompositionEventArgs e) => Composing = e.Text.Length > 0;
    private void OnNativeText(object? _, TextInputReceivedEventArgs e)
    {
        // UIKit's Done emits a committed CR without a hardware Return key event.
        if (e.Text is "\r" or "\n" or "\r\n") Submitted = !Composing;
        else Composing = false;
    }

    // AvatarLayer's change delegate accepts deletions and mixed-text paste, but rejects a whitespace-only insertion.
    private void OnChanged(UiTextInputNode editor, string text)
    {
        int start = 0, common = Math.Min(text.Length, previousText.Length);
        while (start < common && text[start] == previousText[start]) start++;
        int tail = 0;
        while (tail < common - start && text[^(tail + 1)] == previousText[^(tail + 1)]) tail++;
        var inserted = text.AsSpan(start, text.Length - tail - start);
        if (!inserted.IsEmpty && inserted.IsWhiteSpace())
        {
            editor.SetText(previousText, false);
            editor.SetSelection(start, previousText.Length - tail);
            return;
        }
        previousText = text;
    }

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
        hud.Button(graphics, cancel, "取消");
        hud.Button(graphics, done, "完成", true);
    }

    public void Dispose()
    {
        if (input != null)
        {
            input.TextComposition -= OnComposition;
            input.TextInput -= OnNativeText;
        }
        field.TextChanged -= OnChanged;
        field.Submitted -= OnSubmitted;
        handle.Dispose();
        font.Dispose();
    }
}
