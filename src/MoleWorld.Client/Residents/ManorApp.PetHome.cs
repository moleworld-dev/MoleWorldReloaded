using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // AnimalsRecyclerView.initData uses 3.5 CropCell rows on iPad.
    private const int PetHomeTop = 141;
    private bool petHomeOpen, petHomeRelease, petHomeKeyFocus;
    private int petHomeFocus;
    private readonly ManorListScroll petHomeList = new(new(ListLeft, PetHomeTop, Width - ListLeft, Height - PetHomeTop));
    private PetStock[] petHomeRows = [];
    internal bool InPetHome => InBuildingInfo && petHomeOpen;

    private void OpenPetHome()
    {
        PlayFarmSound(33);
        RefreshPetHomeRows();
        petHomeList.ScrollTo(0);
        petHomeFocus = 0;
        petHomeRelease = petHomeKeyFocus = false;
        petHomeOpen = true;
    }

    private void ClosePetHome()
    {
        PlayFarmSound(38);
        petHomeOpen = false;
        page = Page.Manor;
    }

    private void RefreshPetHomeRows()
    {
        petHomeRows = Game.PetHomeStock();
        petHomeList.SetContentLength(petHomeRows.Length * RowHeight);
        petHomeList.SetButtons(Enumerable.Range(0, petHomeRows.Length).SelectMany(i => new ManorListButton[]
        {
            new(PetButton(i, false), "收回拉姆", _ => MovePet(i, false)),
            new(PetButton(i, true), "放出拉姆", _ => MovePet(i, true))
        }));
        petHomeFocus = Math.Clamp(petHomeFocus, 0, Math.Max(0, petHomeRows.Length - 1));
    }

    private Rect PetButton(int index, bool release) => new(ListLeft + (release ? 286 : 221) - 26,
        PetHomeTop + index * RowHeight + 143 - 26, 52, 52);

    private void MovePet(int index, bool release)
    {
        int id = petHomeRows[index].Id;
        bool moved = release ? Game.ReleasePet(id, CurrentTime) : Game.StorePet(id);
        PlayFarmSound(moved ? 37 : 58);
        if (moved)
        {
            RefreshPetHomeRows();
            SaveProgress();
        }
    }

    private void KeyPetHome(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) { ClosePetHome(); return; }
        if (petHomeRows.Length == 0) return;
        petHomeKeyFocus = true;
        if (key == KeyCode.Left) petHomeRelease = false;
        if (key == KeyCode.Right) petHomeRelease = true;
        if (key is KeyCode.Return or KeyCode.Space) MovePet(petHomeFocus, petHomeRelease);
        if (key is KeyCode.Up or KeyCode.Down)
        {
            petHomeFocus = Math.Clamp(petHomeFocus + (key == KeyCode.Up ? -1 : 1), 0, petHomeRows.Length - 1);
            petHomeList.Reveal(petHomeFocus * RowHeight, (petHomeFocus + 1) * RowHeight);
        }
    }

    private void DrawPetHomeCorner(DrawingContext g)
    {
        var corner = content.Picture("PetHomeCorner");
        g.DrawImage(corner, Width - corner.Width, Height - corner.Height);
    }

    private void DrawPetHome(DrawingContext g)
    {
        BeginManorSidePane(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), FieldLeft, 0);
        DrawPetHomeCorner(g);
        petHomeList.Draw(g, DrawPetHomeRows);
        var header = content.Picture("FieldHeader");
        g.DrawImage(header, Width - header.Width, 0);
        var titleArt = content.Picture("PetHomeTitle");
        g.DrawImage(titleArt, Width - header.Width + (int)(header.Width * .4) - titleArt.Width / 2,
            (int)(header.Height * .4) - titleArt.Height / 2);
        g.DrawImage(content.Picture("FieldClose"), FieldClose.X, FieldClose.Y);
        g.PopState();
    }

    private void DrawPetHomeRows(DrawingContext g)
    {
        float offset = petHomeList.Offset;
        for (int i = (int)(offset / RowHeight); i < petHomeRows.Length; i++)
        {
            int y = PetHomeTop + i * RowHeight;
            if (y - offset >= Height) break;
            var row = petHomeRows[i];
            int x = ListLeft + 104;
            FieldArt(g, "Item", x, y + 90);
            var card = content.Picture("FieldItem");
            int petBottom = y + 90 + (int)(card.Height * (row.Id is >= 16012 and <= 16016 ? .35 : .25));
            if (!content.PetArt.DrawPreview(g, row.Id, new(x - 68, petBottom - 106, 136, 106), animationTime))
                FieldIcon(g, row.Id, x, petBottom - 50, 106);
            FieldLabel(g, ManorCatalog.Default.FindItem(row.Id)!.Name, x, y + 90 - (int)(card.Height * .35), new Color(102,0,0));
            var count = content.Picture("PetHomeCount");
            g.DrawImage(count, ListLeft + 254 - count.Width / 2, y + 72 - count.Height / 2);
            FieldLabel(g, $"{row.Stored}/{row.Total}", ListLeft + 254, y + 72, StockQuantityColor);
            var store = PetButton(i, false);
            var release = PetButton(i, true);
            g.DrawImage(content.Picture("PetHomeStore"), store.X, store.Y);
            g.DrawImage(content.Picture("PetHomeRelease"), release.X, release.Y);
            if (petHomeKeyFocus && i == petHomeFocus) DrawArcadeFocus(g, petHomeRelease ? release : store);
        }
    }
}
