"""Check the two original playable-character registrations and the item-table fields."""
import argparse
from pathlib import Path
import plistlib
import struct
import sys
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "import_story"))
from table_reader import read_table
from import_asprite import decode


def registrations(data):
    if data[:4] != bytes.fromhex("cefaedfe"):
        raise ValueError("Expected the 32-bit little-endian 5.5.0 Mach-O")
    sections = []
    pos = 28
    for _ in range(struct.unpack_from("<I", data, 16)[0]):
        command, size = struct.unpack_from("<II", data, pos)
        if command == 1:
            count = struct.unpack_from("<I", data, pos + 48)[0]
            for i in range(count):
                sections.append(struct.unpack_from("<III", data, pos + 56 + i * 68 + 32))
        pos += size

    def offset(address):
        for addr, size, file in sections:
            if file and addr <= address < addr + size:
                return file + address - addr
        raise ValueError(f"Unmapped address {address:#x}")

    def word(address):
        return struct.unpack_from("<I", data, offset(address))[0]

    def string(cf):
        start = offset(word(cf + 8))
        return data[start:data.index(b"\0", start)].decode("ascii")

    for table, count, actor, asset in ((0x9CA528, 23, "100", "mole02_asprite"),
                                        (0x9C9B20, 13, "102", "mole_asprite"),
                                        (0x9CA63C, 4, "94", "npc_asprite")):
        for i in range(count):
            entry = tuple(string(word(table + 12 * i + 4 * k)) for k in range(3))
            if entry != (actor, str(i), asset):
                raise ValueError(f"Unexpected original registration {entry}")
        print(f"{table:#x}  actor {actor},  {asset},  actions 0..{count - 1}")


def audit(ipa):
    with zipfile.ZipFile(ipa) as z:
        root = "Payload/MoleWorld.app/"
        registrations(z.read(root + "MoleWorld"))
        icons = plistlib.loads(z.read(root + "AvatarIcons.plist"))
        print(f"{len(icons)} avatar records")
        items = read_table(z, "property.dat")
        island_items = read_table(z, "propertyHV.dat")
        for label, rows in (("manor", items), ("holiday village", island_items)):
            fields = {key for row in rows for key in row}
            terms = ("cloth", "equip", "wear", "costume", "skin", "wardrobe", "outfit")
            candidates = sorted(key for key in fields if any(term in key.lower() for term in terms))
            print(f"{label}: {len(rows)} item rows, {len(fields)} fields, equipment fields: {candidates}")
            for candy in ("16419", "16420"):
                row = next(r for r in rows if r["ID"] == candy)
                print(f"  {candy}: type {row['type']}, shop {row['shop_type']}, "
                      f"footprint {row['length_x']}x{row['length_y']}, warehouse {row['store_able']}")
        for model in ("mole02_aspriteiPad", "mole_aspriteiPad"):
            _, frames, actions = decode(z.read(root + model + ".dat"))
            for action in (0, 2, 4, 6):
                counts = [len(frames[key[0]]) for key in actions[action]]
                print(f"{model} action {action}: {len(counts)} keys, frame part counts {sorted(set(counts))}")
        for item in ("19001", "23001", "24001", "20101"):
            row = next(r for r in items if r["ID"] == item)
            print(f"{item}: type={row['type']}, shop_type={row.get('shop_type','0')}, "
                  f"cost_vip_gold={row.get('cost_vip_gold','0')}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    audit(parser.parse_args().ipa)
