namespace MoleWorld.Client.Painting;

internal readonly record struct InkPoint(short X, short Y);
internal sealed record InkStroke(byte Color, bool Wide, List<InkPoint> Points);

internal sealed class PaintingBook
{
    internal const int Width = 652, Height = 480, Count = 4, Colors = 8;
    internal const int StrokeLimit = 512, PointLimit = 48_000;
    internal readonly List<InkStroke>[] Sheets = [[], [], [], []];
    internal int Selected, Color;
    internal bool Wide;
    internal bool Dirty;

    internal byte[] Serialize()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write("MWP1"u8);
        writer.Write((byte)Selected);
        writer.Write((byte)Color);
        writer.Write(Wide);
        foreach (var sheet in Sheets)
        {
            writer.Write((ushort)sheet.Count);
            foreach (var line in sheet)
            {
                writer.Write(line.Color);
                writer.Write(line.Wide);
                writer.Write((ushort)line.Points.Count);
                foreach (var point in line.Points) { writer.Write(point.X); writer.Write(point.Y); }
            }
        }
        return buffer.ToArray();
    }

    internal static PaintingBook Restore(byte[] bytes)
    {
        if (bytes.Length > Count * (PointLimit * 4 + StrokeLimit * 4 + 2) + 7)
            throw new InvalidDataException("Painting book exceeds its maximum size.");
        using var reader = new BinaryReader(new MemoryStream(bytes, false));
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("MWP1"u8))
            throw new InvalidDataException("Unknown painting book version.");
        var book = new PaintingBook { Selected = reader.ReadByte(), Color = reader.ReadByte(), Wide = reader.ReadBoolean() };
        if (book.Selected >= Count || book.Color >= Colors) throw new InvalidDataException("Invalid painting preferences.");
        foreach (var sheet in book.Sheets)
        {
            int count = reader.ReadUInt16(), totalPoints = 0;
            if (count > StrokeLimit) throw new InvalidDataException("Too many strokes.");
            for (int s = 0; s < count; s++)
            {
                byte color = reader.ReadByte();
                bool wide = reader.ReadBoolean();
                int length = reader.ReadUInt16();
                totalPoints += length;
                if (color >= Colors || length == 0 || totalPoints > PointLimit) throw new InvalidDataException("Invalid stroke.");
                List<InkPoint> points = new(length);
                for (int i = 0; i < length; i++)
                {
                    InkPoint p = new(reader.ReadInt16(), reader.ReadInt16());
                    if (p.X < 0 || p.Y < 0 || p.X >= Width || p.Y >= Height) throw new InvalidDataException("Point outside paper.");
                    points.Add(p);
                }
                sheet.Add(new(color, wide, points));
            }
        }
        if (reader.BaseStream.Position != bytes.Length) throw new InvalidDataException("Extra painting data.");
        return book;
    }
}
