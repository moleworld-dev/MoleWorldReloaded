using WindEngine.Input;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool FriendsSession { get; init; }
    private IEnumerable<bool> VerifyFriends()
    {
        Tap(new(81,710));
        yield return true;
        var home = Capture("visits");
        Require(HoldingPicture("FriendsGround"), "The friend directory holds its visible scenery.");
        MatchScreenArt(home, "FriendsRecommend",60,446,3);
        MatchScreenArt(home, "FriendsFeatured",450,434,3);
        MatchScreenArt(home, "FriendsVisitors",605,139,3);
        MatchScreenArt(home, "FriendsReturn",5,664,3);
        Tap(new(732,226));
        yield return true;
        var vacant = Capture("friends-visitors");
        Require(Changed(home,vacant,new(60,446,282,158))>6500,"visitor directory has its own empty landscape");
        Tap(new(66,720));
        Tap(new(201,515));
        yield return true; Capture("friends-recommended");
        Tap(new(341,148));
        yield return true;
        Capture("friends-lele");
        Tap(new(68,718)); Tap(new(68,718));
        Tap(new(585,512));
        yield return true; Capture("friends-featured");
        Tap(new(182,466));
        yield return true; Capture("visit-winter");
        Require(!Game.HasVisitedNpcManor,"a pending NPC visit is counted on departure");
        Tap(new(68,718));
        Require(Game.HasVisitedNpcManor,"return sign commits the local NPC visit");
        Tap(new(68,718));
        void Finger(int x, int y, InputTouchState state) => Input.Dispatch(InputEvent.Touch(new(9,
            new InputPoint(Viewport.Transform.LogicalToPixels(x, y)),default,false,state)));
        Finger(880,400,InputTouchState.Pressed); Finger(300,402,InputTouchState.Moved); Finger(300,402,InputTouchState.Released);
        yield return true; var panned=Capture("friends-panned");
        Require(Changed(home,panned,new(30,130,930,480))>30000,"drag scrolls the friend village without activating a sign");
        Tap(new(784,48));
        Require(UI.Services.TextInput is { Enabled: true }, "the original search plaque opens native text input");
        Require(UI.GetInputContext().TextInput is
            { ReturnKeyType: TextReturnKeyType.Search, KeyboardType: TextKeyboardType.Text, AutoCorrect: false },
            "Search opens the native mixed ID and nickname keyboard.");
        ReplaceName("摩乐乐");
        Tap(new(984,52));
        yield return true; var search = Capture("friends-search");
        Require(UI.Services.TextInput is { Enabled: false } && Changed(home,search,new(60,440,680,167))>12000,"the local nickname search filters the same village");
        Key(KeyCode.Return);
        yield return true;
        Key(KeyCode.Escape);
        Tap(new(784,52));
        Require(UI.GetInputContext().TextInput != null, "The search result can reopen its native input.");
        ReplaceName("8095066");
        Require(UI.GetInputContext().TextInput?.Text == "8095066", "Numeric search replaces the complete previous name.");
        Key(KeyCode.Return);
        yield return true; Capture("friends-search-by-id");
        Tap(new(341,148));
        yield return true;
        var foundWinter = Capture("friends-found-winter");
        MatchScreenArt(foundWinter,"ProfilePortraits",44,38,3,new Rect(47,235,47,47));
        Key(KeyCode.Escape); Key(KeyCode.Escape); Key(KeyCode.Escape);
        Require(InManor, "keyboard returns from a search result to the manor");
        yield return true;
        Require(!HoldingPicture("FriendsGround"), "Closing the directory releases all scrolled scenery.");
        Console.WriteLine("D3D11 friends village: native signs, local visits, panning, native input, keyboard and visit credit passed.");
    }
}
