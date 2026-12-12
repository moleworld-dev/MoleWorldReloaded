using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private static readonly Rect ApartmentClose = new(941, 14, 69, 69);
    private static readonly Rect ApartmentCall = new(796, 507, 125, 76);
    private static readonly Rect ApartmentQuick = new(700, 627, 132, 104);
    private static readonly Rect ApartmentShop = new(862, 627, 132, 104);
    private enum ApartmentPrompt { Notice, Accelerate, NeedShells, Exchange }
    private ResidentMessageBox? apartmentDialog;
    private ApartmentPrompt apartmentPrompt;
    private long confirmedHireReady;
    internal bool InApartment { get; private set; }

    private string ApartmentText(string key) => content.Strings("IslandApartmentText")[key];

    private void OpenApartment()
    {
        game.Cancel();
        game.AdvanceTimers(Now());
        playUi(30001);
        InApartment = true;
        apartmentDialog = null;
    }

    private void CloseApartment()
    {
        InApartment = false;
        apartmentDialog = null;
        playUi(38);
    }

    private void RecruitInApartment()
    {
        long now = Now();
        game.AdvanceTimers(now);
        string? error = game.State.Hiring >= 5 ? "EXCEED_MAX_MOLES" :
            game.State.Staff + game.State.Hiring >= game.House.Workers ? "EXCEED_RESTAURANT_LIMIT" : null;
        if (error != null)
        {
            apartmentPrompt = ApartmentPrompt.Notice;
            apartmentDialog = ResidentMessageBox.Notice(ApartmentText(error));
            return;
        }
        game.Hire(now);
        playUi(32);
    }

    private void OfferApartmentSpeed()
    {
        long now = Now();
        game.AdvanceTimers(now);
        int cost = game.HireSpeedCost(now);
        if (cost == 0) return;
        confirmedHireReady = game.State.HireReady;
        playUi(37);
        bool affordable = game.State.Potatoes >= cost;
        apartmentPrompt = affordable ? ApartmentPrompt.Accelerate : ApartmentPrompt.NeedShells;
        apartmentDialog = ResidentMessageBox.Confirm(ApartmentText(affordable ? "USE_VIPGOLD_CONTENT" : "NO_VIPGOLD_CONTENT")
            .Replace("%d", cost.ToString(CultureInfo.InvariantCulture)));
    }

    private void OfferApartmentExchange()
    {
        int price = game.Map.Rules.HouseGold;
        playUi(37);
        if (game.State.Coins < price)
        {
            apartmentPrompt = ApartmentPrompt.Notice;
            apartmentDialog = ResidentMessageBox.Notice(content.Format($"兑换一枚超级贝壳需要 {price} 摩尔豆。"));
            return;
        }
        apartmentPrompt = ApartmentPrompt.Exchange;
        apartmentDialog = ResidentMessageBox.Confirm(content.Format($"用 {price} 摩尔豆兑换一枚超级贝壳？"));
    }

    private void AnswerApartment(bool? accepted)
    {
        if (accepted == null) return;
        apartmentDialog = null;
        if (accepted == false) return;
        switch (apartmentPrompt)
        {
            case ApartmentPrompt.Accelerate: game.SpeedHire(Now(), confirmedHireReady); break;
            case ApartmentPrompt.NeedShells: OfferApartmentExchange(); break;
            case ApartmentPrompt.Exchange: game.ExchangeShell(); break;
        }
    }

    private void AddApartmentControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(apartmentDialog, AnswerApartment, add)) return;
        add = AddSidePanelControls(add, 673, "关闭公寓", CloseApartment);
        add(ApartmentClose, "关闭公寓", CloseApartment);
        add(ApartmentCall, "招募摩尔", RecruitInApartment);
        if (game.State.Hiring > 0) add(ApartmentQuick, "加速招募", OfferApartmentSpeed);
        add(ApartmentShop, "兑换贝壳", OfferApartmentExchange);
    }

    internal bool ApartmentKey(KeyCode key)
    {
        if (!InApartment) return false;
        if (apartmentDialog != null) AnswerApartment(apartmentDialog.Key(key));
        else if (key is KeyCode.Escape or KeyCode.Back) CloseApartment();
        else if (key is KeyCode.Space or KeyCode.Return) RecruitInApartment();
        return true;
    }

    private void DrawApartment(DrawingContext g, ManorHud hud)
    {
        // ApartmentView.init uses bottom-left local coordinates relative to (screenWidth-351, 0).
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), 673, 0);
        g.DrawImage(content.Picture("FieldInfo"), 716, 57);
        var apartment = game.Buildings.Single(o => o.Id == 30001);
        var image = content.Picture(apartment.Art);
        float scale = Math.Min(1f, Math.Min(265f / image.Width, 265f * .9f / image.Height));
        int width = (int)MathF.Round(image.Width * scale), height = (int)MathF.Round(image.Height * scale);
        g.DrawImage(image, 849 - width / 2, 221 - height / 2, width, height);
        var ink = new Color(255, 255, 204);
        Label(apartment.Name, 849, 69, IpadUi.UiFontSize, ink);
        g.DrawImage(content.Picture("IslandApartmentSmall"), 859, 113);
        float numberX = 888;
        var numbers = content.Picture("HudNumbers");
        foreach (char digit in $"{game.State.Staff}/{game.House.Workers}")
        {
            int index = digit - 32;
            g.DrawImage(numbers, new Rect((int)MathF.Round(numberX), 113, 14, 24),
                new Rect(index % 16 * 16, index / 16 * 20, 16, 20));
            numberX += 14.4f;
        }
        long remaining = Math.Max(0, game.State.HireReady - Now());
        var slot = content.Picture("IslandApartmentSlot");
        var worker = content.Picture("IslandApartmentWorker");
        for (int i = 0; i < 5; i++)
        {
            int x = 687 + 67 * i;
            g.DrawImage(slot, x, 366);
            if (i >= game.State.Hiring) continue;
            g.DrawImage(worker, x + 8, 374);
            int shadeHeight = i == 0 ? (int)Math.Round(67 * Math.Clamp((double)remaining / game.Map.Economy.HireSeconds, 0, 1)) : 67;
            if (shadeHeight > 0)
            {
                g.SetColorizeImages(true);
                g.SetColor(new Color(101, 101, 101, 100));
                g.DrawImage(slot, x, 366, 67, shadeHeight);
                g.SetColorizeImages(false);
            }
        }
        g.DrawImage(content.Picture("FieldTimer"), 724, 450);
        g.DrawImage(content.Picture("IslandApartmentCall"), ApartmentCall.X, ApartmentCall.Y);
        g.DrawImage(content.Picture("IslandApartmentShop"), ApartmentShop.X, ApartmentShop.Y);
        if (game.State.Hiring > 0)
        {
            string time = ManorApp.FormatRemainingTime((int)remaining, ApartmentText("TIME_LEFT"));
            Label(time, 849, 462, 20, ink);
            g.DrawImage(content.Picture("FieldQuick"), ApartmentQuick.X, ApartmentQuick.Y);
            Label(game.HireSpeedCost(Now()).ToString(CultureInfo.InvariantCulture), 745, 696, IpadUi.UiFontSize, new Color(255, 0, 0));
        }
        g.DrawImage(content.Picture("FieldClose"), ApartmentClose.X, ApartmentClose.Y);
        g.PopState();
        apartmentDialog?.Draw(g, hud, content);

        void Label(string text, int x, int y, int fontSize, Color color) =>
            hud.Text(g, text, x - hud.TextWidth(text, fontSize) / 2f, y - hud.LineHeight(fontSize) / 2f, fontSize, color);
    }
}
