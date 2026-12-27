using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Social;
using MoleWorld.Client.Profile;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Core;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Tasks;

internal sealed class ActivityCodePages(UiManager ui, FontCatalog fonts, ManorContent content) : IDisposable
{
    private enum Dialog { None, Rules, Validate, Copy }
    private Dialog dialog;
    private FriendSearchField? entry;
    private PlayerPortraits? portraits;
    private int listPage;
    private string draft = "", notice = "";
    private const int RowsPerPage = 3, VisitX = 599, RewardX = 744;
    private static readonly Rect RedeemInput = new(422,465,180,32), ValidateInput = new(300,320,400,45);
    private static readonly Color Ink = new(1,103,154), RewardInk = new(161,18,110), CodeInk = new(119,27,113);
    private const string RedeemPlaceholder = "输入一个活动编码", InvitePlaceholder = "输入自己的无效哦";
    internal bool ModalOpen => dialog != Dialog.None || entry != null;
    internal bool Typing => entry != null;

    internal void Reset()
    {
        StopTyping();
        draft = notice = "";
        dialog = Dialog.None;
        listPage = 0;
    }
    private void StopTyping()
    {
        if (entry == null) return;
        draft = entry.Text;
        entry.Dispose();
        entry = null;
    }
    private void StartTyping(bool invite)
    {
        if (entry != null) return;
        string? ValidateCode(string text)
        {
            var code = text.Trim();
            if (invite)
                return code.Length == 6 && code.All(char.IsAsciiDigit) ? null : content.Text("请输入 6 位数字");
            return code.Length > 0 && code.All(char.IsAsciiLetterOrDigit) ? null : content.Text("活动编码仅含字母和数字");
        }
        entry = new(ui, fonts, invite ? ValidateInput : RedeemInput, draft,
            invite ? "好友邀请码" : "活动编码", invite ? 22 : 18, transparent: true,
            placeholder: invite ? InvitePlaceholder : RedeemPlaceholder, selectAll: dialog == Dialog.Copy,
            blocksPointerInput: false, returnKey: TextReturnKeyType.Done,
            keyboard: invite ? TextKeyboardType.Number : TextKeyboardType.Text, validate: ValidateCode);
    }
    public void Dispose() => StopTyping();

    private void Picture(DrawingContext g, string name, int x, int y, bool flip = false, float scale = 1)
    {
        var image = content.Activities.Get(name);
        int w = (int)MathF.Round(image.Width * scale), h = (int)MathF.Round(image.Height * scale);
        var target = new Rect(x - w / 2, y - h / 2, w, h);
        if (flip) g.DrawImageMirror(image, target, new Rect(0, 0, image.Width, image.Height), true);
        else g.DrawImage(image, target.X, target.Y, w, h);
    }
    private Rect Bounds(string name, int x, int y)
    {
        var image = content.Activities.Get(name);
        return new(x - image.Width / 2, y - image.Height / 2, image.Width, image.Height);
    }
    private static void Label(DrawingContext g, ManorHud hud, string text, int x, int y, int size, Color color)
        => hud.Text(g, text, x - hud.TextWidth(text, size) / 2, y - hud.LineHeight(size) / 2, size, color);

    internal void Draw(DrawingContext g, ManorHud hud, FarmGame game, bool invite)
    {
        if (!invite)
        {
            Picture(g,"ActivityCodeBoard",512,384);
            Picture(g,"ActivityCodeTitle",512,182);
            Picture(g,"ActivityCodeTip",512,392);
            DrawInput(g,hud,false);
            Picture(g,"ActivityCodeGet",512,557);
            Label(g,hud,entry?.Feedback ?? (notice.Length > 0 ? notice : "本期活动码可在活动公告中查看"),512,649,20,Color.Black);
            return;
        }
        Picture(g,"InviteBoard",512,384);
        hud.Text(g,"成功邀请一个好友获得",160,254,26,Ink);
        hud.Text(g,"点选下方复制邀请码",556,254,26,Ink);
        Picture(g,"InviteShell",468,267);
        hud.Text(g,"x10",512,254,26,RewardInk);
        hud.Text(g,"你的邀请码：",160,319,26,Ink);
        hud.Text(g,FarmGame.LocalManorInvitation,312,342-hud.LineHeight(22)/2,22,CodeInk);
        Picture(g,"InviteShareWeibo",653,332);
        Picture(g,"InviteShareWechat",741,332);
        Picture(g,"InviteList",503,469);
        hud.Text(g,"以下居民使用了你的邀请码",160,384,26,Ink);
        hud.Text(g,"你累计获得",556,384,26,Ink);
        Picture(g,"InviteShell",723,397,scale:.6f);
        int totalShells = game.LocalInviteShells + (game.UsedSilkInvitation ? 10 : 0);
        hud.Text(g,$"x{totalShells}",759,384,26,RewardInk);
        int start = listPage * RowsPerPage;
        for (int i = start; i < Math.Min(start + RowsPerPage,game.LocalInviteCount); i++)
        {
            int y = RowY(i);
            portraits ??= new(content);
            // Offline recruits have no server iconIndex. Use the original default resident portrait.
            portraits.Draw(g,0,new(194,y-20,40,40),0);
            hud.Text(g,game.FormatMessage($"新居民 {i+1}"),279,y-2-hud.LineHeight(16)/2,16,Color.Black);
            hud.Text(g,$"LV:{game.Level}",413,y-2-hud.LineHeight(16)/2,16,Color.Black);
            Picture(g,"InviteVisit",VisitX,y);
            if (!game.HasCollectedLocalInvite(i)) Picture(g,game.Level<5 ? "InviteCollected" : "InviteCollect",RewardX,y);
        }
        if (listPage > 0) Picture(g,"InviteArrow",160,475);
        if (start + RowsPerPage < game.LocalInviteCount) Picture(g,"InviteArrow",829,475,true);
        Picture(g,"InviteRulesButton",248,599);
        Picture(g,game.UsedSilkInvitation ? "InviteVerified" : "InviteVerify",600,599);
        if (dialog == Dialog.None && notice.Length > 0)
            Label(g,hud,notice,500,218,16,Ink);
        else if (dialog == Dialog.None && game.LocalInviteCount == 0)
            Label(g,hud,"在商店招募居民后，可在这里领取邀请奖励。",503,474,18,Ink);
        if (dialog == Dialog.None) return;
        QuestBulletin.Shade(g);
        Picture(g,"InviteDialog",512,384);
        Picture(g,dialog == Dialog.Rules ? "InviteRulesTitle" : "InviteCodeTitle",512,dialog == Dialog.Rules ? 234 : 243);
        Picture(g,"InviteClose",767,200);
        if (dialog == Dialog.Rules)
        {
            hud.Wrap(g,"1、每个庄园有一个邀请码。\n\n2、在庄园商店招募居民，可在名单中查看。\n\n3、每个庄园最多可邀请十位居民。\n\n4、庄园达到 5 级后，每招募一位居民\n　 可领 10 个超级贝壳。\n\n5、拜访丝尔特的庄园并验证她的邀请码，\n　 也可领取 10 个超级贝壳。",new(250,275,500,260),20,Ink,23);
        }
        else
        {
            string hint = dialog == Dialog.Copy ? "你的庄园邀请码" : game.HasVisitedNpcManor ?
                game.FormatMessage($"丝尔特的邀请码：{FarmGame.LocalSilkInvitation}") : "到好友庄园拜访丝尔特，可取得她的邀请码";
            Label(g,hud,hint,512,292,20,Ink);
            DrawInput(g,hud,true);
            if (entry?.Feedback is { } message) Label(g,hud,message,500,388,20,RewardInk);
            else if (notice.Length > 0) Label(g,hud,notice,500,388,20,Ink);
            Picture(g,"InviteOK",433,435);
            Picture(g,"InviteCancel",573,435);
        }
    }

    private static int RowY(int index) => 432 + (int)Math.Floor((index % RowsPerPage) * 55.5);

    private void DrawInput(DrawingContext g, ManorHud hud, bool invite)
    {
        var r = invite ? ValidateInput : RedeemInput;
        var bg = content.Activities.Get(invite ? "InviteInput" : "ActivityCodeInput");
        g.DrawImage(bg, r.X, r.Y, r.Width, r.Height);
        if (entry != null) { entry.Draw(g); return; }
        int size = invite ? 22 : 18;
        string text = draft.Length > 0 ? draft : content.Text(invite ? InvitePlaceholder : RedeemPlaceholder);
        hud.LiteralText(g,text,r.X+5,r.Y+(r.Height-hud.LineHeight(size))/2,size,draft.Length>0 ? Color.Black : new(104,99,91));
    }

    private void CopyInvitation()
    {
        if (ui.Services.TextInput is IClipboardHandler clipboard)
        {
            clipboard.SetClipboardText(FarmGame.LocalManorInvitation);
            notice = "已复制庄园邀请码。";
            return;
        }
        dialog = Dialog.Copy;
        draft = FarmGame.LocalManorInvitation;
        notice = "";
        StartTyping(true);
    }

    private void Submit(FarmGame game, bool invite)
    {
        if (entry != null && dialog != Dialog.Copy && !entry.ValidateSubmission()) return;
        StopTyping();
        if (dialog == Dialog.Copy) { dialog = Dialog.None; notice = ""; return; }
        if (!invite)
        {
            notice = game.RedeemLocalFestivalCode(draft) ? "小花丛已送到仓库。" :
                game.UsedFestivalCode ? "本庄园已领取这份礼物。" : "活动编码无效。";
            return;
        }
        if (game.AcceptSilkInvitation(draft))
        {
            notice = "验证成功，获得 10 个超级贝壳。";
            dialog = Dialog.None;
        }
        else notice = game.Level < 5 ? "达到庄园 5 级即可验证。" : !game.HasVisitedNpcManor ? "请先拜访丝尔特的庄园。" :
            draft.Trim() == FarmGame.LocalManorInvitation ? "不能输入自己的邀请码。" : "邀请码无效或已使用。";
    }

    internal void Update(FarmGame game, bool invite)
    {
        if (entry?.Submitted == true) Submit(game, invite);
    }

    internal object ControlState(FarmGame game, bool invite)
    {
        if (!invite) return Typing;
        int collected = 0;
        int start = listPage * RowsPerPage;
        for (int i = start; i < Math.Min(start + RowsPerPage, game.LocalInviteCount); i++)
            if (game.HasCollectedLocalInvite(i)) collected |= 1 << (i - start);
        return (dialog, Typing, listPage, game.LocalInviteCount, game.UsedSilkInvitation, collected);
    }

    internal IEnumerable<QuestControl> Controls(FarmGame game, bool invite)
    {
        if (!invite)
        {
            if (!Typing) yield return QuestControl.Command(RedeemInput, "输入活动编码", () => StartTyping(false));
            yield return QuestControl.Command(Bounds("ActivityCodeGet", 512, 557), "兑换", () => Submit(game, false));
            yield break;
        }
        if (dialog != Dialog.None)
        {
            yield return QuestControl.Command(Bounds("InviteClose", 767, 200), "关闭", CloseDialog);
            if (dialog != Dialog.Rules)
            {
                yield return QuestControl.Command(Bounds("InviteCancel", 573, 435), "取消", CloseDialog);
                if (!Typing) yield return QuestControl.Command(ValidateInput, "输入好友邀请码", () => StartTyping(true));
                yield return QuestControl.Command(Bounds("InviteOK", 433, 435), "确定", () => Submit(game, true));
            }
            yield break;
        }
        yield return QuestControl.Command(Bounds("InviteRulesButton", 248, 599), "规则", () =>
        {
            dialog = Dialog.Rules;
            notice = "";
        });
        yield return QuestControl.Command(Bounds("InviteShareWeibo", 653, 332), "复制邀请码", CopyInvitation);
        yield return QuestControl.Command(Bounds("InviteShareWechat", 741, 332), "复制邀请码", CopyInvitation);
        if (!game.UsedSilkInvitation)
            yield return QuestControl.Command(Bounds("InviteVerify", 600, 599), "验证好友邀请码", OpenValidation);
        int start = listPage * RowsPerPage;
        if (listPage > 0)
            yield return QuestControl.Command(Bounds("InviteArrow", 160, 475), "上一页居民", () => listPage--);
        if (start + RowsPerPage < game.LocalInviteCount)
            yield return QuestControl.Command(Bounds("InviteArrow", 829, 475), "下一页居民", () => listPage++);
        for (int i = start; i < Math.Min(start + RowsPerPage, game.LocalInviteCount); i++)
        {
            int row = i;
            yield return new(Bounds("InviteVisit", VisitX, RowY(row)), game.FormatMessage($"查看新居民 {row + 1}"), () => QuestBookAction.OpenResidents);
            if (!game.HasCollectedLocalInvite(row))
                yield return QuestControl.Command(Bounds("InviteCollect", RewardX, RowY(row)), "领取邀请奖励", () => Collect(game, row));
        }
    }

    internal void BlurCodeInput(Vector2 p)
    {
        if (!ManorHud.Inside(RedeemInput, p)) StopTyping();
    }

    private void CloseDialog()
    {
        StopTyping();
        dialog = Dialog.None;
        notice = "";
    }

    private void OpenValidation()
    {
        dialog = Dialog.Validate;
        draft = notice = "";
        StartTyping(true);
    }

    private void Collect(FarmGame game, int row)
    {
        notice = game.CollectLocalInvite(row) ? "获得 10 个超级贝壳。" :
            game.Level < 5 ? "达到庄园 5 级即可领取。" : "这份奖励已领取。";
    }

    internal void Key(KeyCode key, FarmGame game, bool invite)
    {
        if (entry != null)
        {
            if (entry.Composing) return;
            if (key == KeyCode.Escape) CloseDialog();
            else if (key == KeyCode.Return && entry.Submitted) Submit(game, invite);
            return;
        }
        if (dialog == Dialog.None && invite && key is KeyCode.Left or KeyCode.Right)
            listPage = Math.Clamp(listPage + (key == KeyCode.Left ? -1 : 1),0,Math.Max(0,(game.LocalInviteCount-1)/RowsPerPage));
        else if (key is KeyCode.Escape or KeyCode.Back)
            CloseDialog();
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            if (dialog == Dialog.Rules) dialog = Dialog.None;
            else if (dialog == Dialog.Validate) Submit(game,invite);
            else if (!invite) StartTyping(false);
            else if (!game.UsedSilkInvitation) OpenValidation();
        }
    }
}
