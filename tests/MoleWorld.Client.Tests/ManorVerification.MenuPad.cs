using WindEngine;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    internal bool MenuPadSession { get; init; }

    private IEnumerable<bool> VerifyMenuPad()
    {
        var tick = TimeSpan.FromSeconds(1.0 / 60);
        void Hold(InputGamePadButtons buttons, int frames = 1)
        {
            ArcadePad!.Set(buttons);
            for (int i = 0; i < frames; ++i)
            {
                Input.Poll(tick);
                base.OnUpdate(tick);
            }
        }
        void Press(InputGamePadButtons button)
        {
            Hold(button);
            Hold(InputGamePadButtons.None);
        }

        string? Focused() => UI.GetInputContext().FocusedNode?.AccessibleName;
        Hold(InputGamePadButtons.None);
        Press(InputGamePadButtons.DPadDown);
        Press(InputGamePadButtons.DPadRight);
        Require(Focused() == "设置", $"Direction opens the menu and focuses settings (got {Focused()}).");
        Press(InputGamePadButtons.A);
        Press(InputGamePadButtons.DPadLeft);
        Press(InputGamePadButtons.DPadLeft);
        Require(Focused() == "画面设置", "Open the display page from the title without a pointer.");
        Press(InputGamePadButtons.A);
        Press(InputGamePadButtons.DPadRight);
        Press(InputGamePadButtons.DPadDown);
        Press(InputGamePadButtons.DPadRight);
        Require(Focused() == "15 FPS", "Horizontal navigation stays in the background row.");
        Press(InputGamePadButtons.DPadUp);
        Require(Focused() == "30 FPS", "Returning to a row restores its last button.");
        string ControllerStatus() => $"{UI.LastInputMethod} {UI.GamepadHintType}, active={UI.IsGamepadInputActive}, hints={UI.GamepadHintsVisible}, connected={Input.Controller.ActiveGamepad.IsConnected}";
        Require(UI.IsGamepadInputActive, "The menu reports its last input method.");
        yield return true;
        Require(UI.GamepadHintsVisible && UI.GamepadHintType == InputGamePadType.Xbox, $"Show hints for the polled controller. After host draw: {ControllerStatus()}");
        var hintFrame = Capture("pad-display");
        ArcadePad!.Type = InputGamePadType.PlayStation;
        Press(InputGamePadButtons.DPadRight);
        yield return true;
        Require(UI.GamepadHintType == InputGamePadType.PlayStation &&
            Changed(hintFrame, Capture("pad-playstation"), new(430, 704, 164, 44)) > 35,
            "Changing controller families replaces the button symbols.");
        ArcadePad.Type = InputGamePadType.Xbox;
        Key(KeyCode.Left);
        Require(!UI.GamepadHintsVisible, "Switching to the keyboard hides controller hints.");
        yield return true;
        Require(Changed(hintFrame, Capture("keyboard-display"), new(352, 704, 320, 44)) > 700,
            "The controller strip is actually rendered.");
        Hold(InputGamePadButtons.None);
        Press(InputGamePadButtons.B);
        Require(Focused() == "画面设置", "Back restores the menu entry that opened the page.");
        Press(InputGamePadButtons.B);
        Press(InputGamePadButtons.B);
        Tap(new(512, 686));
        base.OnUpdate(TimeSpan.Zero);
        if (InMainQuestDialog) Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "Gamepad test starts on the map.");
        int wallet = Game.BonusCurrency;
        Tap(new(946, 711)); Tap(new(783, 142)); Tap(new(800, 145));
        Hold(InputGamePadButtons.None);
        Require(InShellStore, "Start on the first offline shell pack.");
        Press(InputGamePadButtons.DPadRight);
        var selected = UI.GetInputContext().FocusedNode;
        Require(SelectedShellOffer?.Id == 2 && selected != null && selected.Navigation.Group?.LastFocusedNode == selected,
            "One navigation event selects the second pack.");
        Hold(InputGamePadButtons.A, 20);
        Require(InShellPurchaseNotice && UI.HasModalInputScope && Game.BonusCurrency == wallet + 105,
            "Holding A credits a pack once and cannot dismiss the receipt.");
        yield return true;
        Capture("pad-receipt");
        Hold(InputGamePadButtons.None);
        Press(InputGamePadButtons.DPadRight);
        Require(SelectedShellOffer?.Id == 2, "The modal owns direction commands.");
        Press(InputGamePadButtons.B);
        Require(!InShellPurchaseNotice && !UI.HasModalInputScope && UI.GetInputContext().FocusedNode == selected &&
            Game.BonusCurrency == wallet + 105, "B restores the exact card without touching the account.");
        yield return true;
        Capture("pad-store");
        Press(InputGamePadButtons.RightShoulder);
        Require(SelectedShellOffer?.Id > 2, "The shoulder pages through a multi-column shelf.");
        Press(InputGamePadButtons.LeftShoulder);
        Press(InputGamePadButtons.B);
        Require(!InManor && !InFreeShells && SelectedShellOffer == null, "Back returns to the parent category.");
        yield return true;
        Capture("pad-category");
        Press(InputGamePadButtons.DPadRight);
        Hold(InputGamePadButtons.A, 20);
        Require(InFreeShells && Game.BonusCurrency == wallet + 105,
            "Restored category focus reaches the free sign in one step, with no held-button credit.");
        Hold(InputGamePadButtons.None);
        yield return true;
        Capture("pad-free");
        Press(InputGamePadButtons.B);
        Require(InManor && Game.BonusCurrency == wallet + 105, "Back cannot leak to the map.");
        Key((KeyCode)'G');
        Hold(InputGamePadButtons.None);
        Require(Focused() == "钓鱼", "The first game card is focused.");
        Press(InputGamePadButtons.DPadRight);
        Require(Focused() == "切水果", "One D-pad press moves exactly one column.");
        Press(InputGamePadButtons.DPadDown);
        Require(Focused() == "挖矿石", "Moving down preserves the column.");
        Press(InputGamePadButtons.RightShoulder);
        Require(Focused() == "打木桩", "The next page starts on its first card.");
        yield return true;
        Capture("pad-games");
        Press(InputGamePadButtons.X);
        Require(Focused() == "钓鱼", "X returns to page one.");
        Key(KeyCode.Right);
        Require(Focused() == "切水果", "The keyboard uses the same grid.");
        Key(KeyCode.Tab);
        Require(Focused() == "打木桩", "Tab pages forward exactly once.");
        // Switching from the keyboard requires one neutral poll before accepting controller actions.
        Hold(InputGamePadButtons.None);
        Press(InputGamePadButtons.B);
        Require(InManor, "The game list closes without starting a round.");
        Console.WriteLine("Controller navigation, modal ownership, category focus and neutral reset passed.");
    }
}
