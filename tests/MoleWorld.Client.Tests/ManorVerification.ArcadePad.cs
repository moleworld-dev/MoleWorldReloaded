using WindEngine.Input;
using System.Reflection;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vec = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal ArcadeGamepadSource? ArcadePad { get; init; }
    internal int ArcadePadGame { get; init; }

    private IEnumerable<bool> VerifyArcadePad()
    {
        int id = ArcadePadGame;
        var site = new Tile(94, 9);
        using var content = new ManorContent(Resources);
        var map = ManorScene.Load(content.Data("Manor_home")).Map;
        int room = ManorCatalog.Default.Items.First(i => i.Field("game_id") == id).Id;
        var estate = FarmGame.CreateEstate(map, CurrentTime, [new(site, room, 0, 4, 0)]);
        Require(estate.BeginFishing() && estate.CompleteFishing(0, 400_000), "Unlock every timed game stage");
        Storage!.UserData.Write("manor/home.bin", estate.Save());
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tap(ToScreen(site));
        Tap(new(854, 657));
        yield return true;

        var fruit = id == 1 ? ActiveFruitRound : null;
        var board = id == 1 ? null : WorkshopBoard<ArcadeBoard>();
        int Stage() => fruit?.StageNumber ?? board!.StageNumber;
        bool Paused() => fruit?.IsPaused ?? board!.IsPaused;
        double Clock() => fruit?.SecondsLeft ?? board!.SecondsLeft;
        var pointer = id == 1 ? fruit!.GetType().GetField("pointer", BindingFlags.NonPublic | BindingFlags.Instance) :
            typeof(ArcadeBoard).GetField("Pointer", BindingFlags.NonPublic | BindingFlags.Instance);
        Vec Aim() => (Vec)pointer!.GetValue((object?)fruit ?? board)!;

        var step = TimeSpan.FromSeconds(1.0 / 60);
        void Hold(InputGamePadButtons buttons, int frames = 1, InputPoint stick = default)
        {
            ArcadePad!.Set(buttons, stick);
            for (int i = 0; i < frames; i++)
            {
                Input.Poll(step);
                Require(Input.Gamepads[0].IsConnected && Input.Gamepads[0].DeviceId == 71 &&
                    Input.Gamepads[0].Buttons == buttons, "The game consumes the polled Xbox-format slot");
                base.OnUpdate(step);
            }
        }
        void Press(InputGamePadButtons button)
        {
            Hold(button);
            Hold(InputGamePadButtons.None);
        }

        Require(Stage() == 1,"The gallery starts on its first card");
        Hold(InputGamePadButtons.DPadRight, 36);
        Require(Stage() == 2,"Holding D-pad right across 36 game frames moves exactly one card");
        Hold(InputGamePadButtons.None);
        Press(InputGamePadButtons.DPadRight);
        Require(Stage() == 3,"Releasing and pressing again reaches the third card");
        Hold(InputGamePadButtons.DPadLeft, 36);
        Require(Stage() == 2,"Holding D-pad left moves back exactly one card");
        Hold(InputGamePadButtons.None);
        Hold(InputGamePadButtons.None, 18, new InputPoint(.95f,0));
        Hold(InputGamePadButtons.None);
        Require(Stage() == 2,"Continuous stick aiming must not race through the gallery");
        yield return true;
        Capture($"arcade-pad-{id}-stage2");
        Press(InputGamePadButtons.A);
        Require(fruit?.HasPlayed ?? board!.HasPlayed,"A starts the selected round");

        Vec start=Aim();
        Hold(InputGamePadButtons.None, 9, new InputPoint(.8f,.25f));
        Vec first=Aim();
        Hold(InputGamePadButtons.None, 9, new InputPoint(.8f,.25f));
        Vec second=Aim();
        Hold(InputGamePadButtons.None);
        Require(first.X-start.X>40 && second.X-first.X>40 && start.Y-first.Y>10 && first.Y-second.Y>10 &&
            Stage()==2,"The stick moves the reticle continuously on successive sets of nine game frames");
        yield return true;
        Capture($"arcade-pad-{id}-aim");

        Press(InputGamePadButtons.B);
        Require(Paused(),"B pauses the running game");
        double timer=Clock();
        Hold(InputGamePadButtons.DPadRight,36);
        Hold(InputGamePadButtons.None);
        Hold(InputGamePadButtons.None,18,new InputPoint(-.9f,.6f));
        Hold(InputGamePadButtons.None);
        Require(Paused() && Clock()==timer && Aim()==second,"Pause freezes the timer and aiming while navigation is held");
        yield return true;
        int[] exitFocus=Capture($"arcade-pad-{id}-pause-exit");
        Press(InputGamePadButtons.DPadLeft);
        yield return true;
        int[] resumeFocus=Capture($"arcade-pad-{id}-pause-resume");
        int ChangedButtonPixels(int left,int right)
        {
            int n=0;
            for(int y=423;y<495;y++)
                for(int x=left;x<right;x++)
                    if(exitFocus[y*Width+x]!=resumeFocus[y*Width+x]) n++;
            return n;
        }
        Require(ChangedButtonPixels(350,509)>300 && ChangedButtonPixels(513,678)>300,"The original resume and exit sprites reflect D-pad focus");
        Press(InputGamePadButtons.A);
        Require(!Paused() && Clock()<timer,"A on left resumes the timer");
        Press(InputGamePadButtons.B);
        Press(InputGamePadButtons.DPadRight);
        Press(InputGamePadButtons.A);
        Require(fruit?.IsClosed ?? board!.IsClosed,$"A on right closes the game (paused {Paused()}, timer {Clock()})");
        Require(!(fruit?.CompletedRound ?? board!.CompletedRound),"Early exit has no completed round");
        // The high-level estate can still have a queued original level banner when the manor reappears.
        yield return true;
        Require(InManor,"After any original level banner, the closed game returns to the manor");
        Console.WriteLine($"D3D11 game {id}: 36-frame directional holds 1->2->3->2, " +
            $"stick X {start.X:0.0}->{first.X:0.0}->{second.X:0.0}, pause/resume/leave OK.");
    }
}
