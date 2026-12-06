namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private void WriteWaitingCandy(BinaryWriter writer)
    {
        writer.Write(waitingCandies.Count);
        foreach (var (site,candy) in waitingCandies.OrderBy(p=>p.Value.Key))
        {
            writer.Write(site.X); writer.Write(site.Y);
            writer.Write(candy.Key); writer.Write(candy.Id); writer.Write(candy.DroppedAt); writer.Write(candy.Flipped);
        }
    }

    private bool ReadWaitingCandy(BinaryReader reader, long timestamp)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining < sizeof(int)) return false;
        int count = reader.ReadInt32();
        if (count < 0 || count > Map.Width * Map.Height || count > (remaining-sizeof(int))/25 ||
            count > lastCandyKey-candyDrops.Count-candyEffects.Count-candyForms.Count) return false;
        if (count == 0) return true;
        var keys = CandyJourneys.Select(j=>j.Value.Key).Concat(candyForms.Select(f=>f.Key)).ToHashSet();
        var occupiedSites = candyDrops.Keys.Concat(candyEffects.Where(e=>e.Value.Id is 1203 or 1208).Select(e=>e.Key))
            .Concat(candyForms.Where(f=>!f.Mobile && timestamp < f.EndsAt).Select(f=>f.Site)).ToHashSet();
        for (int i=0; i<count; i++)
        {
            var site = new Tile(reader.ReadInt32(),reader.ReadInt32());
            int key = reader.ReadInt32(), id = reader.ReadInt32();
            long placed = reader.ReadInt64();
            byte flipped = reader.ReadByte();
            if (!Map.Contains(site) || !occupiedSites.Add(site) || key <= 0 || key > lastCandyKey || !keys.Add(key) ||
                id is < 1201 or > 1208 || !ValidTime(placed) || placed > timestamp || flipped > 1) return false;
            waitingCandies.Add(site,new(key,id,placed,flipped == 1));
        }
        return true;
    }

    // The orchard section in saves since v13 already holds all uneaten candy and its payment clock.
    // v34 adds the assigned resident, the actual route, paid expressions and independent movable forms.
    private void WriteCandyResidents(BinaryWriter writer)
    {
        writer.Write(lastCandyKey);
        writer.Write(candyDrops.Count);
        foreach (var (site, drop) in candyDrops.OrderBy(p => p.Value.Key))
            WriteCandyRoute(writer, site, drop);
        writer.Write(candyEffects.Count);
        foreach (var (site, drop) in candyEffects.OrderBy(p => p.Value.Key))
        {
            writer.Write(drop.Id);
            writer.Write(drop.DroppedAt);
            writer.Write(drop.EatsAt);
            WriteCandyRoute(writer, site, drop);
        }
        writer.Write(candyForms.Count);
        foreach (var form in candyForms.OrderBy(f => f.Key))
        {
            writer.Write(form.Key);
            writer.Write(form.Id);
            writer.Write(form.Site.X); writer.Write(form.Site.Y);
            writer.Write(form.Position.X); writer.Write(form.Position.Y);
            writer.Write(form.StartedAt); writer.Write(form.Flipped);
        }
    }

    private static void WriteCandyRoute(BinaryWriter writer, Tile site, CandyDrop drop)
    {
        writer.Write(site.X); writer.Write(site.Y);
        writer.Write(drop.Key); writer.Write(drop.StartsEatingAt);
        writer.Write(drop.Flipped);
        writer.Write(drop.Route.Count);
        foreach (var tile in drop.Route)
        {
            writer.Write(tile.X); writer.Write(tile.Y);
        }
    }

    private bool ReadCandyResidents(BinaryReader reader, long timestamp)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (Remaining() < 16) return false;
        lastCandyKey = reader.ReadInt32();
        int pending = reader.ReadInt32();
        if (lastCandyKey < 0 || pending != candyDrops.Count || pending > lastCandyKey) return false;
        var keys = new HashSet<int>();
        var pendingSites = new HashSet<Tile>();
        var blocked = new HashSet<Tile>();
        for (int phase = 0; phase < 2; phase++)
        {
            if (Remaining() < 4) return false;
            int count = phase == 0 ? pending : reader.ReadInt32();
            if (count < 0 || count > lastCandyKey - keys.Count || count > Remaining() / 32) return false;
            for (int i = 0; i < count; i++)
            {
                bool paid = phase == 1;
                if (Remaining() < (paid ? 53 : 33)) return false;
                int id = paid ? reader.ReadInt32() : 0;
                long placed = paid ? reader.ReadInt64() : 0, eaten = paid ? reader.ReadInt64() : 0;
                Tile site = new(reader.ReadInt32(), reader.ReadInt32());
                var drop = new CandyDrop(id, placed, eaten, true);
                if (paid)
                {
                    if (!Map.Contains(site) || id is < 1201 or > 1208 || !ValidTime(placed) || !ValidTime(eaten) ||
                        eaten < placed || eaten > timestamp || drop.EffectEndsAt <= timestamp) return false;
                }
                else if (!pendingSites.Add(site) || !candyDrops.TryGetValue(site, out drop) || drop.Eaten || drop.EatsAt <= timestamp)
                    return false;
                if ((!paid || drop.Id is 1203 or 1208) && !blocked.Add(site)) return false;
                int key = reader.ReadInt32();
                long start = reader.ReadInt64();
                byte flipped = reader.ReadByte();
                int length = reader.ReadInt32();
                if (flipped > 1 || key <= 0 || key > lastCandyKey || !keys.Add(key) || start < drop.DroppedAt || start > drop.EatsAt ||
                    length < 1 || length > Map.Width * Map.Height || length > Remaining() / 8) return false;
                var path = new Tile[length];
                for (int j = 0; j < length; j++)
                {
                    path[j] = new(reader.ReadInt32(), reader.ReadInt32());
                    if (!Map.Contains(path[j]) || j > 0 && FarmMap.Distance(path[j-1], path[j]) != 1) return false;
                }
                if (FarmMap.Distance(path[^1], site) > 1) return false;
                drop = drop with { Key = key, StartsEatingAt = start, Route = Array.AsReadOnly(path), Flipped = flipped == 1 };
                if (paid) candyEffects.Add(new(site, drop));
                else candyDrops[site] = drop;
            }
        }
        if (Remaining() < 4) return false;
        int forms = reader.ReadInt32();
        if (forms < 0 || forms > lastCandyKey - keys.Count || forms > Remaining() / 33) return false;
        for (int i = 0; i < forms; i++)
        {
            int key = reader.ReadInt32(), id = reader.ReadInt32();
            Tile site = new(reader.ReadInt32(), reader.ReadInt32()), position = new(reader.ReadInt32(), reader.ReadInt32());
            long start = reader.ReadInt64();
            byte flipped = reader.ReadByte();
            if (flipped > 1 || key <= 0 || key > lastCandyKey || !keys.Add(key) || id is < 1301 or > 1304 || !Map.Contains(site) ||
                !Map.Contains(position) || !ValidTime(start) || start > timestamp) return false;
            var form = MakeCandyForm(key, id, site, start) with { Position = position, Flipped = flipped == 1 };
            if (timestamp >= form.ReleasedAt || !form.Mobile && (position != site || timestamp < form.EndsAt && !blocked.Add(site)))
                return false;
            candyForms.Add(form);
        }
        return true;
    }
}
