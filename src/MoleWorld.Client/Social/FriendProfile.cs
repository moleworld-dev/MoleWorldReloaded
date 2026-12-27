namespace MoleWorld.Client.Social;

// A returned like and its visitor entry are committed in one profile write.
internal sealed class FriendProfile
{
    internal FriendPraises Praises { get; } = new();
    internal FriendVisitors Visitors { get; private set; } = new();
    internal bool Dirty => Praises.Dirty || Visitors.Dirty;

    internal byte[] Save()
    {
        byte[] visits = Visitors.Save();
        byte[] profile = new byte[4 + FriendPraises.RecordBytes + visits.Length];
        "MWL3"u8.CopyTo(profile);
        Praises.Write(profile.AsSpan(4, FriendPraises.RecordBytes));
        visits.CopyTo(profile, 4 + FriendPraises.RecordBytes);
        return profile;
    }

    internal static FriendProfile? Decode(ReadOnlyMemory<byte> bytes)
    {
        var profile = new FriendProfile();
        return profile.Restore(bytes.Span) ? profile : null;
    }

    internal bool Restore(ReadOnlySpan<byte> profile)
    {
        int records = profile.StartsWith("MWL3"u8) ? FriendPraises.RecordBytes : FriendPraises.LegacyBytes;
        int prefix = 4 + records;
        if (profile.Length < prefix) return false;
        FriendVisitors? visitors;
        if (profile.Length == prefix && profile.StartsWith("MWL1"u8)) visitors = new();
        else if (profile.StartsWith("MWL2"u8) || profile.StartsWith("MWL3"u8)) visitors = FriendVisitors.Read(profile[prefix..]);
        else return false;
        if (visitors == null || !Praises.Restore(profile.Slice(4, records))) return false;
        Visitors = visitors;
        return true;
    }

    internal void MarkSaved()
    {
        Praises.MarkSaved();
        Visitors.MarkSaved();
    }
}
