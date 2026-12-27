using WindEngine.Input;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using MoleWorld.Client;
using MoleWorld.Client.Profile;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? NicknameSession { get; init; }
    internal nint NameWindow { get; init; }
    internal NicknameTestInput NameProbe { get; init; } = null!;
    private const string ProfilePath = "manor/profile.bin";
    private const string TestName = "桃花村🌙";

    private void PrepareLegacyProfile()
    {
        byte[] legacy = new byte[13];
        "MWP1"u8.CopyTo(legacy);
        legacy[4] = 1;
        BinaryPrimitives.WriteUInt64LittleEndian(legacy.AsSpan(5), (1UL << 52) | 3);
        Storage.UserData.Write(ProfilePath, legacy);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint NicknameMessage(nint window, uint message, nuint parameter, nint unused);

    private void ReplaceName(string value)
    {
        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([KeyCode.Control, (KeyCode)'A'])));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
        if (value.Length == 0) Key(KeyCode.Back);
        foreach (char character in value)
            NicknameMessage(NameWindow, char.IsAscii(character) ? 0x102u : 0x286u, character, 0); // WM_CHAR/WM_IME_CHAR
    }

    private IEnumerable<bool> VerifyNickname(bool resume)
    {
        if (NicknameSession == "nickname-recover")
        {
            var data = Storage!.UserData;
            var previous = data.Read(ProfilePath + ".bak")!;
            Require(data.Read(ProfilePath)!.SequenceEqual(previous) && AvatarId == previous[4] &&
                Nickname == Encoding.UTF8.GetString(previous.AsSpan(14)), "Recover the saved avatar, unlocks and nickname together.");
            Require(data.Enumerate("manor").Any(p => p.StartsWith(ProfilePath + ".corrupt-", StringComparison.Ordinal)),
                "Preserve the bad primary profile.");
            yield break;
        }
        Require(AvatarId == 1 && Nickname == (resume ? TestName : "我的庄园"), "profile migration or nickname reload");
        Tap(new(512, 686));
        yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "close any startup quest before opening the profile");
        Tap(new(66, 60));
        yield return true;
        Require(!InManor, "open the portrait page from the manor");
        if (resume)
        {
            Capture("profile-nickname-reloaded");
            Key((KeyCode)'N');
            Require(UI.Services.TextInput is { Enabled: true }, "editing reopens after restart");
            Key(KeyCode.Escape);
            yield break;
        }
        Key(KeyCode.Left);
        Key(KeyCode.Return);
        Require(AvatarId == 0, "keyboard selects the focused unlocked portrait");
        Key(KeyCode.Right);
        Key(KeyCode.Return);
        Require(AvatarId == 1, "keyboard can restore the original portrait");
        var original = ReadFrame();
        Tap(new(707, 160)); // alter.png next to the original four-character default name
        Require(UI.Services.TextInput is { Enabled: true } && NameWindow != 0, "original alter image activates native input");
        Require(NameProbe.State.Options is { ReturnKeyType: TextReturnKeyType.Done, AutoCorrect: false, SubmitOnEnter: true },
            "Nickname edits request a native Done key without automatic correction.");
        ReplaceName("新昵称");
        Require(NameProbe.State.Text == "新昵称", "WM_IME_CHAR reaches the focused WindEngine field");
        NameProbe.Compose("lin");
        Key(KeyCode.Return);
        yield return true;
        Require(NameProbe.Enabled && Nickname == "我的庄园", "confirming a candidate must not submit the nickname");
        NameProbe.Compose("");
        yield return true;
        Require(Changed(original, Capture("profile-nickname-edit"), new(550, 143, 300, 35)) > 3000,
            "the original nickname field appears at its 300-pixel anchor");
        Tap(new(752, 195));
        Require(UI.Services.TextInput is { Enabled: false } && Nickname == "我的庄园", "touch cancel preserves the former nickname");
        Key((KeyCode)'N');
        ReplaceName("春夏秋冬雪雨");
        yield return true;
        Require(NameProbe.State.Text == "春夏秋冬雪雨" && UI.GetInputContext().TextInput?.HasError == false,
            "The editable draft may exceed the UTF-8 storage limit.");
        Capture("nickname-byte-preview");
        Tap(new(820, 195));
        Require(Nickname == "春夏秋冬雪", "touch done applies the retail 15-byte CJK limit");
        Key((KeyCode)'N');
        ReplaceName("");
        Key(KeyCode.Return);
        Require(Nickname == "春夏秋冬雪", "empty input preserves the name");
        Key((KeyCode)'N');
        var edit = TextInputEdit.ReplaceRange(0, NameProbe.State.Text.Length, "小花园", 3, 3);
        Require(NameProbe.Edit(edit).Text == "小花园", "native range replacement and caret acknowledgement");
        NameProbe.Commit("\r");
        for (int frame = 0; frame < 60 && NameProbe.Enabled; frame++) yield return true;
        Require(!NameProbe.Enabled && Nickname == "小花园", "soft keyboard Done with no hardware Return");
        DispatchPadButtons(InputGamePadButtons.X);
        DispatchPadButtons(0);
        Require(UI.Services.TextInput is { Enabled: true }, "controller can open text entry");
        ReplaceName("ABCDEFGHIJKLMNOP");
        Key(KeyCode.Return);
        Require(Nickname == "ABCDEFGHIJKLMNO", "exact 15-byte ASCII nickname");
        Key((KeyCode)'N');
        ReplaceName(new string('a', 14) + "🌙");
        Key(KeyCode.Return);
        Require(Nickname == new string('a', 14), "a surrogate split between Win32 messages cannot invalidate the whole name");
        Key((KeyCode)'N');
        var paste = TextInputEdit.ReplaceRange(0, NameProbe.State.Text.Length, "A B", 3, 3);
        Require(NameProbe.Edit(paste).Text == "A B", "A mixed paste retains its interior space.");
        ReplaceName("A B");
        Key(KeyCode.Return);
        Require(Nickname == "AB", "retail delegate rejects a standalone space insertion");
        Key((KeyCode)'N');
        ReplaceName(TestName + "岛");
        Tap(new(310, 140));
        Require(UI.Services.TextInput is { Enabled: false } && Nickname == TestName, "blur commits without splitting a UTF-8 character");
        byte[] saved = Storage.UserData.Read(ProfilePath)!;
        Require(saved.AsSpan(0, 4).SequenceEqual("MWP2"u8) && saved[4] == 1 &&
            (BinaryPrimitives.ReadUInt64LittleEndian(saved.AsSpan(5)) & (1UL << 52)) != 0 &&
            Encoding.UTF8.GetString(saved.AsSpan(14)) == TestName, "save retains the old unlock mask and selected avatar");
        using var content = new ManorContent(Resources);
        var testProfile = new PlayerPortraits(content);
        testProfile.Restore(testProfile.Decode(saved)!);
        Require(Storage.UserData.Exists(ProfilePath + ".bak"), "Editing the nickname retains the previous profile.");
        foreach (var corrupt in new[] { saved[..12], saved[..^1], saved.Concat(new byte[] { 0 }).ToArray() })
        {
            Require(testProfile.Decode(corrupt) == null, "Truncated or extended profile rejected.");
            Require(testProfile.Nickname == TestName && testProfile.SelectedId == 1, "bad save mutated the profile");
        }
        saved[^1] = 0xff;
        Require(testProfile.Decode(saved) == null, "Invalid UTF-8 rejected.");
        Require(testProfile.Nickname == TestName, "invalid UTF-8 was loaded");
    }
}

// Preserve Windows' real IME and clipboard. These three injected callbacks exercise
// the preedit, range-replacement and soft Return contracts without changing the OS language.
internal sealed class NicknameTestInput : ITextInputEditHandler, IClipboardHandler
{
    private readonly ITextInputHandler windows;
    internal NicknameTestInput(ITextInputHandler windows)
    {
        this.windows = windows;
        windows.TextInput += (_, e) => TextInput?.Invoke(this, e);
        windows.TextComposition += (_, e) => TextComposition?.Invoke(this, e);
    }
    public bool Enabled => windows.Enabled;
    public int VirtualKeyboardHeight => windows.VirtualKeyboardHeight;
    internal TextInputState State { get; private set; } = TextInputState.CreateEmpty();
    public event EventHandler<TextInputEditEventArgs>? TextEdit;
    public event EventHandler<TextInputReceivedEventArgs>? TextInput;
    public event EventHandler<TextCompositionEventArgs>? TextComposition;
    public void StartTextInput(TextInputState state) { State = state; windows.StartTextInput(state); }
    public void UpdateTextInputState(TextInputState state) { State = state; windows.UpdateTextInputState(state); }
    public void StopTextInput() => windows.StopTextInput();
    public string GetClipboardText() => ((IClipboardHandler)windows).GetClipboardText();
    public void SetClipboardText(string value) => ((IClipboardHandler)windows).SetClipboardText(value);
    internal void Compose(string value) => TextComposition?.Invoke(this, new(value, value.Length, 0));
    internal void Commit(string value) => TextInput?.Invoke(this, new(value));
    internal TextInputState Edit(TextInputEdit value)
    {
        var edit = new TextInputEditEventArgs(value);
        TextEdit?.Invoke(this, edit);
        return edit.AcceptedState;
    }
}
