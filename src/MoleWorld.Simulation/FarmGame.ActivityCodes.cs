namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // The retail issuer and referral list were server-side. These codes belong to the offline main estate.
    public const string LocalManorInvitation = "550000", LocalSilkInvitation = "550005", LocalFestivalCode = "MOLE550";
    public const int FestivalGiftId = 14001;
    private bool usedSilkInvitation, usedFestivalCode;
    private ushort claimedLocalInvites;
    public bool UsedSilkInvitation => usedSilkInvitation;
    public bool UsedFestivalCode => usedFestivalCode;
    public int LocalInviteCount => Math.Min(RecruitedResidentCount, 10);
    public int LocalInviteShells => System.Numerics.BitOperations.PopCount((uint)claimedLocalInvites) * 10;
    public bool HasCollectedLocalInvite(int index) =>
        index is >= 0 and < 10 && (claimedLocalInvites & (1 << index)) != 0;

    public bool AcceptSilkInvitation(string code)
    {
        if (!string.Equals(code?.Trim(), LocalSilkInvitation, StringComparison.Ordinal) ||
            usedSilkInvitation || !HasVisitedNpcManor || Level < 5 || BonusCurrency > int.MaxValue - 10) return false;
        usedSilkInvitation = true;
        BonusCurrency += 10;
        Revision++;
        return true;
    }

    public bool CollectLocalInvite(int index)
    {
        if (Level < 5 || (uint)index >= (uint)LocalInviteCount || HasCollectedLocalInvite(index) ||
            BonusCurrency > int.MaxValue - 10) return false;
        claimedLocalInvites |= (ushort)(1 << index);
        BonusCurrency += 10;
        Revision++;
        return true;
    }

    public bool RedeemLocalFestivalCode(string code)
    {
        if (usedFestivalCode || !string.Equals(code?.Trim(), LocalFestivalCode, StringComparison.OrdinalIgnoreCase)) return false;
        usedFestivalCode = true;
        storedStructures.Add(new(FestivalGiftId, 0, false, null));
        Revision++;
        return true;
    }

    private void WriteActivityCodes(BinaryWriter writer)
    {
        writer.Write((byte)((usedSilkInvitation ? 1 : 0) | (usedFestivalCode ? 2 : 0)));
        writer.Write(claimedLocalInvites);
    }

    private bool ReadActivityCodes(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 3 + sizeof(uint)) return false;
        byte flags = reader.ReadByte();
        ushort claimed = reader.ReadUInt16();
        if (flags > 3 || claimed >= (1 << LocalInviteCount)) return false;
        usedSilkInvitation = (flags & 1) != 0;
        usedFestivalCode = (flags & 2) != 0;
        claimedLocalInvites = claimed;
        return true;
    }
}
