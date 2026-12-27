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
    private string? rejected;
    internal string Text => this.field.Text;
    internal bool Composing => this.field.IsComposing;
    internal bool ValidateSubmission()
    {
        if (Composing) return false;
        if (field.Validate()) return true;
        // The surrounding dialog may have taken focus for its submit button.
        handle.SetFocused();
        handle.InputRouter.SetFocus(field);
        return false;
    }
    internal string? Feedback => Composing ? null : this.field.ValidationError ?? rejected;
    internal bool Submitted { get; private set; }

    internal FriendSearchField(UiManager ui, FontCatalog fonts, Rect rect, string query, string accessibleName = "米米号或昵称",
        int fontSize = 17, bool transparent = false, string placeholder = "", bool selectAll = false, bool blocksPointerInput = true,
        TextReturnKeyType returnKey = TextReturnKeyType.Search, TextKeyboardType keyboard = TextKeyboardType.Text,
        Func<string, string?>? validate = null)
    {
        font = fonts.Create(Math.Max(1, fontSize));
        field = new()
        {
            Font = font, Text = query, MaxLength = 40, AccessibleName = ui.Services.Localization.Translate(accessibleName), Placeholder = ui.Services.Localization.Translate(placeholder),
            KeyboardType = keyboard, ReturnKeyType = returnKey, SubmitOnEnter = true,
            AutoCorrect = false, AutoCapitalize = false, Suggestions = returnKey == TextReturnKeyType.Search ? null : false,
            Validator = text => text.Any(char.IsControl) ? ui.Services.Localization.Translate("请移除无效字符") : validate?.Invoke(text),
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
        field.TextRejected += OnRejected;
        field.TextChanged += OnChanged;

        handle.SetFocused();
        handle.InputRouter.SetFocus(field);
        if (selectAll) field.SetSelection(0, query.Length);
        else field.SetCursorIndex(query.Length);
    }

    private void OnSubmitted(UiTextInputNode _, string text) => Submitted = true;
    private void OnChanged(UiTextInputNode _, string text) => rejected = null;
    private void OnRejected(UiTextInputNode _, TextRejection reason) =>
        rejected = reason == TextRejection.LineBreak ? "不支持换行" : "已达到输入上限";


    internal void SetViewport(Rect viewport, Rect bounds)
    {
        field.Layout = UiLayoutSpec.Absolute(bounds.X - viewport.X, bounds.Y - viewport.Y, bounds.Width, bounds.Height);
        handle.Root.UpdateViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
    }

    internal void Draw(DrawingContext graphics) => handle.Root.Draw(graphics);
    public void Dispose()
    {
        field.TextChanged -= OnChanged;
        field.TextRejected -= OnRejected;
        field.Submitted -= OnSubmitted;
        handle.Dispose();
        font.Dispose();
    }
}
