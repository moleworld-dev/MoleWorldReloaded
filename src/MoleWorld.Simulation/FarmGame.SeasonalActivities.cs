namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // Version 46 ended with Alice. Later versions prefix optional activities
    // with presence bits. Alice stays last because it has a fixed-size footer.
    private void WriteSeasonalActivities(BinaryWriter writer)
    {
        int flags = (AliceStarted ? 1 : 0) | (SpringStarted ? 2 : 0) | (GreenRiceStarted ? 4 : 0) |
            (LahmStarted ? 8 : 0) | (KiteStarted ? 16 : 0);
        if (flags == 0) return;
        writer.Write((byte)flags);
        WriteSpringPoem(writer);
        WriteGreenRice(writer);
        WriteLahmSpring(writer);
        WriteKite(writer);
        WriteAlice(writer);
    }

    private bool ReadSeasonalActivities(BinaryReader reader, byte version, long timestamp)
    {
        if (version < 46) return true;
        long bytes = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (bytes == 0) return true;
        if (version == 46) return ReadAlice(reader, timestamp);
        if (bytes < 1) return false;
        int flags = reader.ReadByte();
        int allowed = version switch { 47 => 3, 48 => 15, _ => 31 };
        if (flags < 1 || flags > allowed) return false;
        if ((flags & 2) != 0 && !ReadSpringPoem(reader)) return false;
        if ((flags & 4) != 0 && !ReadGreenRice(reader)) return false;
        if ((flags & 8) != 0 && !ReadLahmSpring(reader, timestamp)) return false;
        if ((flags & 16) != 0 && !ReadKite(reader, timestamp)) return false;
        return (flags & 1) == 0 || ReadAlice(reader, timestamp);
    }
}
