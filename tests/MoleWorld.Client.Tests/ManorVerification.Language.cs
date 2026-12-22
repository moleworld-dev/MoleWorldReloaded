using WindEngine.Input;
using System.Reflection;
using MoleWorld.Client;
using MoleWorld.Client.Story;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyLanguages(bool resumed)
    {
        var content = (ManorContent)typeof(ManorApp).GetField("content", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(this)!;
        Require(ManorLanguage.Match("en_GB") == "en" && ManorLanguage.Match("zh-Hans-HK") == "zh-Hans" &&
            ManorLanguage.Match("zh-Hant-CN") == "zh-Hant" && ManorLanguage.Match("und") == "zh-Hans", "host locale matching");
        Require(Localization.Culture == (resumed ? "en" : "zh-Hant"), "saved preference takes precedence over the host");
        Tap(new(985,724)); yield return true;
        Tap(new(905,596)); yield return true;
        if (!resumed)
        {
            CheckText("zh-Hant", "沒有空閒摩爾");
            Capture("settings-traditional", 64);
            Tap(new(437,649)); yield return true;
            CheckText("zh-Hans", "没有空闲摩尔");
            Tap(new(735,649)); yield return true;
            CheckText("en", "No available Moles");
            MatchScreenArt(Capture("settings-english", 64), "TitleSettingsHeading", 447, 28, 5);
            Require(content.Format($"第 {7} 章") == "Chapter 7", "English format order");
            Require(ManorApp.FormatRemainingTime(3661, content.Strings("FieldStrings")["TIME_LEFT"]) ==
                "1 h 1 min 1 sec left", "localized crop timer");
        }
        else
        {
            Tap(new(287,649)); yield return true;
            CheckText("zh-Hant", "沒有空閒摩爾");
        }
        Tap(new(975,39)); yield return true;
        const string titleAsset = "TitleScreen";
        Require(Resources.Match(new("mole", titleAsset)).Variant?.Locale == (resumed ? "zh-hant" : "en"),
            "selected title source");
        int[] title = Capture(resumed ? "title-traditional" : "title-english");
        MatchScreenArt(title, titleAsset, 32, 22, 5, new Rect(32, 22, 568, 254));
        Tap(new(985,574)); yield return true;
        Capture(resumed ? "handbook-traditional" : "handbook-english", 64);
        Tap(new(975,39)); yield return true;
        Tap(new(512,614)); yield return true;
        Require(InCampaign, "opening chapter plays with the selected language");
        int SavedStep() => BitConverter.ToInt32(Storage!.UserData.Read("manor/home-story.bin")!, 8);
        Require(SavedStep() == (resumed ? 1 : 0), "campaign position survives changing language across launches");
        Key(KeyCode.Return);
        yield return true;
        Capture(resumed ? "story-traditional" : "story-english", 64);
        if (!resumed)
        {
            Tap(new(400,100));
            Require(SavedStep() == 1, "English progress was written to the regular campaign save");
        }
        else
        {
            for (int i = 0; i < 16 && InCampaign; i++) Tap(new(400,100));
            yield return true;
            if (InMainQuestDialog) Key(KeyCode.Escape);
            Require(InManor, "resumed campaign continues into the manor");
            Key((KeyCode)'B'); yield return true;
            Require(!InManor, "localized construction shop opens");
            Capture("shop-traditional", 64);
        }

        void CheckText(string culture, string expected)
        {
            Require(Localization.Culture == culture && content.Strings("FieldStrings")["NO_IDLE_FARMER"] == expected,
                $"field strings in {culture}");
            var journal = StoryJournal.Load(content.Data("StoryJournal"));
            Require(journal.Chapters.Count == 168 && journal.FindQuest("farm",386) != null, "localized journal has the last quest");
            if (culture == "en")
                Require(journal.Current.Text.Contains("Watch out Moles") && journal.FindQuest("farm",1)?.Title == "BUILD A GARDEN",
                    "opening line and quest title from the English archive");
        }
    }
}
