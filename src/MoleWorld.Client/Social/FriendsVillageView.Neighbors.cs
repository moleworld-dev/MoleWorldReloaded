using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using WindEngine;

namespace MoleWorld.Client.Social;

internal sealed partial class FriendsVillageView
{
    private ResidentMessageBox? plaqueDialog;
    private Sign pendingNeighbor;
    private string deleteFriendText = "";

    private (string Art, Rect Bounds)? NeighborButton(int index)
    {
        var sign = signs[index];
        if (sign < Sign.Neighbor1) return null;
        bool added = player.IsNeighborFriend(Neighbor(sign).Key);
        var rect = SignBounds(index);
        int left = rect.X + rect.Width - 34;
        if (section == Section.Friends && added) return ("FriendRemove",new(left,rect.Y+51,43,43));
        if (section is Section.Recommended or Section.Search && !added) return ("FriendRecommendAdd",new(left,rect.Y+38,56,56));
        return null;
    }

    private void OpenPlaqueDialog(int index)
    {
        pendingNeighbor = signs[index];
        var person = Neighbor(pendingNeighbor);
        if (section == Section.Friends)
        {
            playSound(38);
            plaqueDialog = ResidentMessageBox.Confirm(deleteFriendText.Replace("%@",person.Name));
        }
        else if (player.AddNeighborFriend(person.Key))
        {
            playSound(37);
            // MessageBox type 8 enlarges the whole notice about the iPad screen centre.
            plaqueDialog = ResidentMessageBox.Notice(InvitationSent, 1.2f);
            save();
        }
    }

    private void DrawPlaqueDialog(DrawingContext g, ManorHud hud, ManorContent content)
    {
        ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
        plaqueDialog!.Draw(g,hud,content);
    }

    private void FinishPlaqueDialog(bool? choice)
    {
        if (!choice.HasValue || plaqueDialog == null) return;
        bool deleting = !plaqueDialog.IsNotice;
        plaqueDialog = null;
        playSound(deleting && !choice.Value ? 38 : 37);
        if (deleting && choice.Value && player.RemoveNeighborFriend(Neighbor(pendingNeighbor).Key))
        {
            Show(Section.Friends);
            save();
        }
    }
}
