namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // saveMapData: promotes waiting crops in its output image only. A restored grower is
    // created at the field by loadData:, so a route from the previous session is never replayed.
    private void WriteFieldWorkers(BinaryWriter writer)
    {
        writer.Write(lastFieldKey);
        // The paid crop's backdated start is already in the map. The short
        // callback that releases its worker belongs only to the current scene.
        var active = fieldWorkers.Where(p => !p.Value.QuickRipening).OrderBy(p => p.Value.Key).ToArray();
        writer.Write(active.Length);
        foreach (var (tile, work) in active)
        {
            writer.Write(tile.X);
            writer.Write(tile.Y);
            writer.Write(work.Key);
            writer.Write(work.OrderedAt);
            writer.Write(work.WorkPoint);
        }
    }

    private bool ReadFieldWorkers(BinaryReader reader, long timestamp)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining < 8) return false;
        lastFieldKey = reader.ReadInt32();
        int count = reader.ReadInt32();
        if (count < 0 || count > lastFieldKey || count > crops.Count || count > (remaining - 8) / 24) return false;
        int previous = 0;
        for (int i = 0; i < count; i++)
        {
            Tile site = new(reader.ReadInt32(), reader.ReadInt32());
            int key = reader.ReadInt32();
            long ordered = reader.ReadInt64();
            int point = reader.ReadInt32();
            if (!crops.TryGetValue(site, out var crop) || crop.Stage != CropStage.Watered || !IsSeedBed(GetStructureId(site)) ||
                key <= previous || key > lastFieldKey || !ValidTime(ordered) || ordered > crop.PlantedAt || crop.PlantedAt > timestamp ||
                point < -1 || point >= (GetStructureId(site) == 2001 ? 6 : 8)) return false;
            long ends = crop.PlantedAt + GrowTime(crop.PlantId) * 1000L;
            if (!ValidTime(ends) || ends <= timestamp || !fieldWorkers.TryAdd(site,
                new(key, crop.PlantId, ordered, NoFieldTime, NoFieldTime, crop.PlantedAt, ends, Array.Empty<Tile>()) { WorkPoint = point })) return false;
            previous = key;
        }
        nextFieldTransition = count > 0 ? long.MinValue : NoFieldTime;
        return true;
    }

    private void RestoreFieldAttendants()
    {
        // Prior bookings take precedence when other jobs also consume residents.
        foreach (var (tile, job) in fieldWorkers.OrderBy(p => p.Value.WorkPoint < 0).ThenBy(p => p.Value.Key).ToArray())
        {
            if (job.Route.Count > 0 || job.EndsAt <= lastTime) continue;
            if (AvailableResidentCount == 0) break;
            int point = job.WorkPoint < 0 ? PickWorkPoint(GetStructureId(tile)) : job.WorkPoint;
            var target = FieldWorkPoints(tile)[point];
            var edges = FieldEdges(tile).ToArray();
            Tile edge = edges.Length == 0 ? tile : edges.MinBy(t => System.Numerics.Vector2.DistanceSquared(FieldCenter(t), target));
            fieldWorkers[tile] = job with { DispatchedAt = job.GrowsAt, ArrivesAt = job.GrowsAt, WorkPoint = point, Route = Array.AsReadOnly<Tile>([edge]) };
        }
    }
}
