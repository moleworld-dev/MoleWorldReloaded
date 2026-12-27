using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Profile;

internal sealed class PlayerPortraits
{
    internal sealed record Icon(int Id, string Name, int RequiredItem, int Rank, int Action, Rect Source);
    internal Icon[] Icons { get; }
    internal int SelectedId { get; private set; }
    internal const string DefaultNickname = "我的庄园";
    internal const int NicknameByteLimit = 15;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal string Nickname { get; private set; } = DefaultNickname;
    private readonly ManorContent content;
    internal string DisplayNickname => Nickname == DefaultNickname ? content.Text(DefaultNickname) : Nickname;
    private readonly Image sheet;
    private readonly ASpriteSheet expressions;
    private ulong unlocked;

    internal PlayerPortraits(ManorContent content)
    {
        this.content = content;
        using var info = JsonDocument.Parse(content.Data("ProfileIcons"));
        Icons = info.RootElement.EnumerateArray().Select(e =>
        {
            int N(string key) => e.GetProperty(key).GetInt32();
            return new Icon(N("id"), e.GetProperty("name").GetString()!, N("requiredItem"), N("rank"), N("action"),
                new Rect(N("x"), N("y"), 47, 47));
        }).ToArray();
        if (!Icons.Select(i => i.Id).SequenceEqual(Enumerable.Range(0, Icons.Length)) || Icons.Length > 64)
            throw new InvalidDataException("Unexpected portrait identifiers.");
        sheet = content.Picture("ProfilePortraits");
        using var metadata = new MemoryStream(content.Data("ProfileAnimation"), false);
        expressions = ASpriteSheet.Load(metadata, content.Picture("ProfileExpressions"));
        foreach (var icon in Icons)
            if (icon.RequiredItem == 0 && icon.Rank == 0) unlocked |= 1UL << icon.Id;
    }

    internal bool IsUnlocked(int id) => (unlocked & (1UL << id)) != 0;

    internal bool Unlock(FarmGame game)
    {
        ulong before = unlocked;
        foreach (var icon in Icons)
            if (!IsUnlocked(icon.Id) && game.Level >= icon.Rank * 5 &&
                (icon.RequiredItem == 0 || game.OwnedCount(icon.RequiredItem) > 0))
                unlocked |= 1UL << icon.Id;
        return before != unlocked;
    }

    internal bool Wear(int id)
    {
        if (id < 0 || id >= Icons.Length || !IsUnlocked(id)) return false;
        SelectedId = id;
        return true;
    }

    internal void Draw(DrawingContext g, int id, Rect destination, double time)
    {
        var entry = Icons[id];
        g.DrawImage(sheet, destination, entry.Source);
        if (entry.Action >= 0)
        {
            float scale = destination.Width / 47f;
            expressions.Draw(g, entry.Action, time, destination.X, destination.Y + 46 * scale, scale);
        }
    }

    internal bool Rename(string text)
    {
        // AvatarLayer's Return and end-edit paths both take the first 15 UTF-8 bytes.
        // Stop at a scalar boundary so a partial final CJK character never becomes invalid UTF-8.
        text = text.Trim();
        int length = 0, bytes = 0;
        while (length < text.Length)
        {
            if (!Rune.TryGetRuneAt(text, length, out var rune))
            {
                // WM_CHAR can deliver the two halves separately at the text field's UTF-16 limit.
                if (length == text.Length - 1 && char.IsHighSurrogate(text[length])) break;
                return false;
            }
            if (Rune.IsControl(rune)) return false;
            if (bytes + rune.Utf8SequenceLength > NicknameByteLimit) break;
            bytes += rune.Utf8SequenceLength;
            length += rune.Utf16SequenceLength;
        }
        var value = text[..length].TrimEnd();
        if (value.Length == 0 || value == Nickname) return false;
        Nickname = value;
        return true;
    }

    internal byte[] Save()
    {
        byte[] data = new byte[14 + Utf8.GetByteCount(Nickname)];
        "MWP2"u8.CopyTo(data);
        data[4] = (byte)SelectedId;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(5), unlocked);
        data[13] = (byte)Utf8.GetBytes(Nickname, data.AsSpan(14));
        return data;
    }

    internal sealed record SavedProfile(int Selected, ulong Unlocked, string Name);

    // GameSave validates both generations on write. Decoding must never mutate the live profile.
    internal SavedProfile? Decode(ReadOnlyMemory<byte> bytes)
    {
        var data = bytes.Span;
        if (data.Length < 13 || data[4] >= Icons.Length) return null;
        string name = DefaultNickname;
        if (data[..4].SequenceEqual("MWP2"u8))
        {
            if (data.Length < 14 || data[13] is 0 or > NicknameByteLimit || data.Length != 14 + data[13]) return null;
            try { name = Utf8.GetString(data[14..]); }
            catch (DecoderFallbackException) { return null; }
            if (name != name.Trim() || name.Any(char.IsControl)) return null;
        }
        else if (data.Length != 13 || !data[..4].SequenceEqual("MWP1"u8)) return null;
        ulong stored = BinaryPrimitives.ReadUInt64LittleEndian(data[5..]);
        if ((stored & (1UL << data[4])) == 0) return null;
        return new(data[4], stored, name);
    }

    internal void Restore(SavedProfile state)
    {
        unlocked |= state.Unlocked;
        SelectedId = state.Selected;
        Nickname = state.Name;
    }
}
