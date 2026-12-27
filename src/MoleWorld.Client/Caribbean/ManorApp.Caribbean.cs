using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Core;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum CaribPanel { Chart, Rules, Donate, Receipt, Maintenance, Destination, Depths, Pay, Beans, Shells, Radar }
    private CaribPanel caribPanel;
    private CaribPanel caribFundsReturn;
    private int caribSite, caribDepth, caribDonation;
    private double caribScanEnd, caribMoveStart;
    private float caribMoveFrom, caribMoveTo;
    private bool divineFromCaribbean;
    private MiniGameSoundBank? caribSound;
    private Page caribReturn;
    private string caribHint = "";

    private static readonly Rect CaribBack = new(858, 66, 68, 68), CaribClose = new(755, 165, 68, 68);
    private static readonly Rect CaribRules = new(160, 569, 160, 77), CaribAdvance = new(708, 569, 160, 77);
    private static readonly Rect CaribFive = new(342, 427, 131, 51), CaribTen = new(551, 427, 131, 51);
    private static readonly Rect CaribDivine = new(417, 499, 190, 45);
    private static readonly Rect CaribNo = new(347, 447, 143, 49), CaribYes = new(534, 447, 143, 49);
    private static readonly Rect CaribOk = new(447, 446, 131, 51), CaribClaim = new(453, 475, 118, 47);
    private static Rect CaribDepth(int i) => new(279 + i * 168, 499, 131, 51);

    // CaribbeanMainLayer.addTreasureHuntMenu: places each center in the original
    // 869 x 596 chart. Cocos measured y from the bottom of its parent.
    private static readonly Rect CaribChart = new(78, 86, 869, 596);
    private static readonly Rect[] CaribPorts =
    [
        Port(.387, .660), Port(.553, .556), Port(.369, .384), Port(.576, .217), Port(.787, .391)
    ];
    private static Rect Port(double x, double y) => new(CaribChart.X + (int)Math.Round(CaribChart.Width * x) - 36,
        CaribChart.Y + (int)Math.Round(CaribChart.Height * (1 - y)) - 16, 72, 33);

    private Rect CaribPortBounds(int index)
    {
        var rect = CaribPorts[index];
        // The English chart prints Treasure Bay on two lines.
        return index == 4 && language.Culture == ManorLanguage.English
            ? new(rect.X, rect.Y + 16, rect.Width, rect.Height) : rect;
    }

    internal void OpenCaribbean()
    {
        caribReturn = page is Page.Tasks or Page.ActivityCenter ? page : Page.Travel;
        Game.EnterCaribbean();
        caribSite = Game.CaribbeanReached;
        caribPanel = Game.CaribbeanPrizeId == 0 ? CaribPanel.Chart : CaribPanel.Radar;
        caribHint = "";
        caribDepth = -1;
        caribMoveStart = -2;
        caribScanEnd = 0;
        page = Page.Caribbean;
        SaveProgress();
    }

    private bool CaribbeanScanning => Game.CaribbeanPrizeId != 0 && animationTime < caribScanEnd;
    private bool CaribbeanModal => caribPanel != CaribPanel.Chart;
    private CaribPanel ActiveCaribPanel => caribPanel == CaribPanel.Maintenance && Game.CaribbeanRestSeconds(CurrentTime) == 0
        ? CaribPanel.Donate : caribPanel;

    private int CaribbeanControlsVariant
    {
        get
        {
            var current = ActiveCaribPanel;
            int variant = ((int)current * 6 + Game.CaribbeanReached) << 3;
            // Funding can change while this page is still visible, and depths
            // may become available at midnight without reopening the chart.
            if (current == CaribPanel.Depths)
                for (int i = 0; i < 3; ++i)
                    if (Game.CaribbeanAttempts(caribSite, i, CurrentTime) > 0) variant |= 1 << i;
            if (current == CaribPanel.Donate) variant |= Math.Min(2, Game.SeaSouls / 5);
            if (current == CaribPanel.Radar && CaribbeanScanning) variant |= 1;
            return variant;
        }
    }

    private void BackCaribbean()
    {
        caribHint = "";
        switch (ActiveCaribPanel)
        {
            case CaribPanel.Radar:
            case CaribPanel.Chart: page = caribReturn; break;
            case CaribPanel.Pay: caribPanel = CaribPanel.Depths; break;
            case CaribPanel.Beans:
            case CaribPanel.Shells: caribPanel = caribFundsReturn; break;
            case CaribPanel.Receipt:
                caribMoveStart = animationTime;
                caribPanel = CaribPanel.Chart;
                break;
            default: caribPanel = CaribPanel.Chart; break;
        }
    }

    private void BuildCaribbeanControls(UiNode parent)
    {
        List<ArtControl> focusOrder = [];
        void Add(Rect area, string name, Action action)
        {
            focusOrder.Add(AddDialogButton(parent, area, name, () =>
            {
                PlayFarmSound(action == BackCaribbean ? 38 : 37);
                action();
            }, focusable: true, drawFocus: true));
        }

        switch (ActiveCaribPanel)
        {
            case CaribPanel.Chart:
                for (int i = 0; i < Game.CaribbeanReached; ++i)
                {
                    int port = i;
                    Add(CaribPortBounds(i), FarmGame.CaribbeanSites[i].Name, () =>
                    {
                        caribSite = port + 1;
                        caribPanel = CaribPanel.Depths;
                    });
                }
                Add(CaribAdvance, "全速前进", () =>
                    caribPanel = Game.CaribbeanLegMiles == 0 ? CaribPanel.Destination :
                        Game.CaribbeanRestSeconds(CurrentTime) == 0 ? CaribPanel.Donate : CaribPanel.Maintenance);
                Add(CaribRules, "活动说明", () => caribPanel = CaribPanel.Rules);
                Add(CaribBack, "返回", BackCaribbean);
                break;
            case CaribPanel.Donate:
                if (Game.SeaSouls >= 5) Add(CaribFive, "投入 5 颗海之魂", () => AdvanceCaribbean(5));
                if (Game.SeaSouls >= 10) Add(CaribTen, "投入 10 颗海之魂", () => AdvanceCaribbean(10));
                Add(CaribDivine, "前往占卜屋", () =>
                {
                    divineFromCaribbean = true;
                    caribPanel = CaribPanel.Donate;
                    OpenDivine();
                });
                Add(CaribClose, "返回海图", BackCaribbean);
                break;
            case CaribPanel.Depths:
                string[] labels = ["浅海寻宝", "中海寻宝", "深海寻宝"];
                for (int i = 0; i < labels.Length; i++)
                {
                    if (Game.CaribbeanAttempts(caribSite, i, CurrentTime) <= 0) continue;
                    int depth = i;
                    Add(CaribDepth(i), labels[i], () => DiveCaribbean(depth));
                }
                Add(CaribClose, "返回海图", BackCaribbean);
                break;
            case CaribPanel.Pay:
            case CaribPanel.Maintenance:
                Add(CaribNo, "取消", BackCaribbean);
                Add(CaribYes, caribPanel == CaribPanel.Pay ? "确认寻宝" : "立即启程", ConfirmCaribbeanPayment);
                break;
            case CaribPanel.Beans:
            case CaribPanel.Shells:
                Add(CaribNo, "取消", BackCaribbean);
                Add(CaribYes, "确认", () =>
                {
                    LeaveCaribbean();
                    if (caribPanel == CaribPanel.Beans) OpenBeanExchange();
                    else OpenShellStore();
                });
                break;
            case CaribPanel.Receipt:
            case CaribPanel.Destination:
                Add(CaribOk, "确认", BackCaribbean);
                break;
            case CaribPanel.Radar:
                if (!CaribbeanScanning) Add(CaribClaim, "取走宝物", ClaimCaribbeanPrize);
                Add(CaribBack, "返回", BackCaribbean);
                break;
            default:
                Add(CaribClose, "返回海图", BackCaribbean);
                break;
        }
        parent.Navigation.DefaultFocus = focusOrder[0];
        for (int i = 0; i < focusOrder.Count; i++)
        {
            var nav = focusOrder[i].Navigation;
            nav.TabIndex = i;
            nav.Left = nav.Up = focusOrder[(i + focusOrder.Count - 1) % focusOrder.Count];
            nav.Right = nav.Down = focusOrder[(i + 1) % focusOrder.Count];
        }
    }

    private void AdvanceCaribbean(int souls)
    {
        int whole = Game.CaribbeanLegMiles;
        int before = Game.CaribbeanMiles;
        if (whole == 0 || !Game.AdvanceCaribbean(souls, CurrentTime)) return;
        // Commit on acknowledgement from the model. Dismissing the receipt only
        // drives the two-second ruler animation, even across a port boundary.
        caribDonation = souls;
        caribMoveFrom = (float)before / whole;
        caribMoveTo = Math.Min(1f, (float)(before + souls * 100) / whole);
        caribPanel = CaribPanel.Receipt;
        SaveProgress();
    }

    private void ConfirmCaribbeanPayment()
    {
        if (caribPanel == CaribPanel.Pay) StartCaribbeanDive();
        else if (caribPanel == CaribPanel.Maintenance)
        {
            if (Game.CaribbeanRestSeconds(CurrentTime) == 0) { caribPanel = CaribPanel.Donate; return; }
            if (!Game.ResumeCaribbean(CurrentTime))
            {
                caribFundsReturn = CaribPanel.Chart;
                caribPanel = CaribPanel.Shells;
                return;
            }
            caribPanel = CaribPanel.Donate;
            SaveProgress();
        }
    }

    private void DiveCaribbean(int depth)
    {
        if (Game.CaribbeanAttempts(caribSite, depth, CurrentTime) == 0) return;
        caribDepth = depth;
        if (depth == 0 ? Game.Coins < 500 : Game.BonusCurrency < depth * 5)
        {
            caribFundsReturn = CaribPanel.Depths;
            caribPanel = depth == 0 ? CaribPanel.Beans : CaribPanel.Shells;
        }
        else if (depth == 0) StartCaribbeanDive();
        else caribPanel = CaribPanel.Pay;
    }

    private void StartCaribbeanDive()
    {
        if (!Game.DiveCaribbean(caribSite, caribDepth, CurrentTime))
        {
            caribPanel = CaribPanel.Depths;
            return;
        }
        caribPanel = CaribPanel.Radar;
        caribScanEnd = animationTime + 4;
        SaveProgress();
        if (Audio != null && !SoundMuted)
        {
            caribSound ??= new MiniGameSoundBank(Resources, null, [(200, "CaribbeanScan")]);
            caribSound.Play();
            caribSound.Effect(200);
        }
    }

    private void LeaveCaribbean()
    {
        if (caribReturn == Page.ActivityCenter) { activityCenter?.Dispose(); activityCenter = null; }
        page = Page.Manor;
    }

    private void ClaimCaribbeanPrize()
    {
        if (CaribbeanScanning) return;
        if (!Game.ClaimCaribbean()) { caribHint = Game.Status; return; }
        if (Game.PlacingCaribbeanPrize)
        {
            LeaveCaribbean();
            BeginEdit(true);
        }
        else page = caribReturn;
        SaveProgress();
    }
}
