using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool NativeStorySession { get; init; }

    private IEnumerable<bool> VerifyNativeStory()
    {
        Tap(new(512,686));
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        yield return true;
        Require(InCampaign,"Fresh manor did not open its seven-line prologue.");
        int Line()=>BitConverter.ToInt32(Storage!.UserData.Read("manor/home-story.bin")!,8);
        void Finger(InputTouchState state,int x,int y)
        {
            InputPoint p=new(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(77,p,p,state!=InputTouchState.Pressed,state)));
        }
        // Tap the sky at the former skip position. The first release finishes the
        // typewriter, the second one anywhere in the scene moves to the next speaker.
        Finger(InputTouchState.Pressed,919,41);
        Finger(InputTouchState.Released,919,41);
        yield return true;
        Require(InCampaign && Line()==0,"The first full-screen release should reveal the current line.");
        int[] first=Capture("story-original-left");
        Require(HoldingPicture("StoryTheme_"), "The active dialogue binds its scene.");
        VerifyStoryPixels(first,"StoryTheme_1",0,0,false,425);
        VerifyStoryPixels(first,"StoryFace_kula",62,507,false,231);
        VerifyStoryPixels(first,"StoryFace_shaizi",842,586,true,152);
        VerifyStoryPixels(first,"StoryTalkLeft",204,598,false,35);
        Finger(InputTouchState.Pressed,38,102);
        Require(Line()==0,"Touch-down advanced before the original release event.");
        Finger(InputTouchState.Released,38,102);
        Finger(InputTouchState.Pressed,590,47);
        Finger(InputTouchState.Released,590,47);
        yield return true;
        Require(Line()==1,"Full-screen advance and reveal should reach line two.");
        int[] second=Capture("story-original-right");
        VerifyStoryPixels(second,"StoryTalkRight",804,605,false,32);
        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        CheckStretchedBackdrop(CaptureWidescreenClient("story-prologue-wide"), "StoryTheme_1");
        foreach(int i in Enumerable.Range(2,5)) { Tap(new(-120,82)); Tap(new(1140,82)); Require(Line()==i,"Skipped an original line"); }
        Tap(new(120,130));
        Require(InManor,"Last full-screen release should return to the manor.");
        yield return true;
        Require(!HoldingPicture("StoryTheme_"), "The first chapter releases its scenery on return.");
        foreach (bool frame in ResizeWidescreenClient(ClassicWindowWidth)) yield return frame;
        if (InMainQuestDialog) Key(KeyCode.Escape);
        Key((KeyCode)'J'); yield return true;
        Tap(new(440,145)); yield return true;
        Capture("story-archive");
        Tap(new(88,39)); yield return true;
        Capture("story-archive-contents");
        for (int page = 0; page < 3; page++) Tap(new(780, 645));
        Tap(new(470, 262)); yield return true;
        VerifyStoryPixels(Capture("story-archive-chapter-20"), "StoryTheme_1", 0, 0, false, 425);
        Require(Audio == null || PlayingStoryAsset == "STORY_002", "Chapter 20 replays Kula's theme even without a music field.");
        Console.WriteLine($"Chapter 20 archive playback: {PlayingStoryAsset ?? "<no audio device>"}");
        Key(KeyCode.Next); yield return true;
        Require(Audio == null || PlayingStoryAsset == "STORY_001", "The next chapter switches back to the manor theme.");
        Tap(new(88,39));
        Tap(new(780,645)); Tap(new(780,645));
        Tap(new(440,190)); yield return true;
        VerifyStoryPixels(Capture("story-archive-buduoduo"), "StoryFace_buduoduo", 848, 535, true, 195);
        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        CheckStretchedBackdrop(CaptureWidescreenClient("story-archive-buduoduo-wide"), "StoryTheme_5");
        int left = Viewport.EnclosingLogicalBounds.X;
        int right = (int)MathF.Ceiling(Viewport.Transform.PixelsToLogical(WideWindowWidth, 0).X);
        Tap(new(left + 75,39)); yield return true;
        Key(KeyCode.Escape);
        Require(!InManor, "Left-edge archive button should open the contents.");
        Tap(new(1140,180)); Tap(new(-120,180));
        Tap(new(right - 90,39));
        Require(InManor,"Offline archive navigation did not restore the manor.");
        using var bookmark = System.Text.Json.JsonDocument.Parse(Storage!.UserData.Read("manor/story-bookmark.json")!);
        Require(bookmark.RootElement.GetProperty("chapter").GetInt32() == 31 &&
            bookmark.RootElement.GetProperty("step").GetInt32() == 2, "Wide-edge taps advance the saved archive bookmark.");
        Console.WriteLine("D3D11 story: 4:3 portraits and arrows, widescreen prologue and chapter 31, edge input and saved bookmark verified.");
    }

    private void VerifyStoryPixels(int[] screen,string id,int x,int y,bool flipped,int rows)
    {
        using var image=Resources.Get<Image>(new("mole",id)).Load();
        int w=image.Value.Width,h=image.Value.Height;
        var pixels=new int[w*h];
        Render.GraphicsDriver.GetImageData(image.Value,pixels);
        int compared=0,matched=0;
        for(int iy=1;iy<Math.Min(rows,h)-1;iy+=3)
        for(int ix=1;ix<w-1;ix+=3)
        {
            int expected=pixels[iy*w+ix];
            if ((uint)expected>>24!=255) continue;
            int actual=screen[(y+iy)*Width+x+(flipped ? w-1-ix : ix)];
            compared++;
            bool near=true;
            for (int channel=0;channel<24;channel+=8)
                near &= Math.Abs(((expected>>channel)&255)-((actual>>channel)&255))<=8;
            if(near) matched++;
        }
        Require(compared>40 && matched*100>=compared*95,$"Native story placement {id} matched {matched}/{compared} pixels.");
    }
}
