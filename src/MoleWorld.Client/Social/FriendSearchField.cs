using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Layout;

namespace MoleWorld.Client.Social;

internal sealed class FriendSearchField : IDisposable
{
    private readonly UiTextInputNode field;
    private readonly UiRootHandle handle;
    private readonly TrueTypeFont font;
    private readonly ITextInputHandler? input;
    internal string Text => this.field.Text;
    internal bool Composing { get; private set; }
    internal bool Submitted { get; private set; }

    internal FriendSearchField(UiManager ui, FontCatalog fonts, Rect rect, string query, string accessibleName = "米米号或昵称",
        int fontSize = 17, bool transparent = false, string placeholder = "", bool selectAll = false, bool blocksPointerInput = true)
    {
        font = fonts.Create(Math.Max(1, fontSize));
        field = new()
        {
            Font = font, Text = query, MaxLength = 40, AccessibleName = ui.Services.Localization.Translate(accessibleName), Placeholder = ui.Services.Localization.Translate(placeholder),
            TextColor = new(48,36,24), FillColor = Color.White, CursorColor = new(72,45,30),
            Layout = UiLayoutSpec.Absolute(rect.X,rect.Y,rect.Width,rect.Height), Padding = new UiThickness(6,2)
        };
        if (transparent)
        {
            field.FillColor = field.BorderColor = field.FocusColor = new Color(0, 0, 0, 0);
            field.TextColor = field.CursorColor = Color.Black;
            field.PlaceholderColor = new Color(104, 99, 91);
            field.Padding = new UiThickness(5, 0);
        }
        var panel = new UiPanelNode();
        panel.AddChild(field);
        var root = new UiRoot(panel) { AutoUpdateViewportFromScreen = false, UpdateWithManager = true, BlocksPointerInput = blocksPointerInput };
        handle = ui.AddRoot(root);
        root.UpdateViewport(ManorApp.Width, ManorApp.Height);
        field.Submitted += OnSubmitted;
        input = ui.Services.TextInput;
        if (input != null) { input.TextComposition += OnComposition; input.TextInput += OnText; }
        handle.SetFocused();
        handle.InputRouter.SetFocus(field);
        if (selectAll) field.SetSelection(0, query.Length);
        else field.SetCursorIndex(query.Length);
    }

    private void OnSubmitted(UiTextInputNode _, string text) => Submitted = !Composing;
    private void OnComposition(object? _, TextCompositionEventArgs args) => Composing = args.Text.Length > 0;
    private void OnText(object? _, TextInputReceivedEventArgs args)
    {
        if (args.Text is "\r" or "\n" or "\r\n") Submitted = !Composing;
        else Composing = false;
    }

    internal void SetViewport(Rect viewport, Rect bounds)
    {
        field.Layout = UiLayoutSpec.Absolute(bounds.X - viewport.X, bounds.Y - viewport.Y, bounds.Width, bounds.Height);
        handle.Root.UpdateViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
    }

    internal void Draw(DrawingContext graphics) => handle.Root.Draw(graphics);
    public void Dispose()
    {
        if (input != null) { input.TextComposition -= OnComposition; input.TextInput -= OnText; }
        field.Submitted -= OnSubmitted;
        handle.Dispose();
        font.Dispose();
    }
}
