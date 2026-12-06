"""Convert the original MoleWorld ASprite assets to portable WindEngine inputs."""

import argparse
import json
from pathlib import Path
import struct
import sys
import zipfile


ROOT = Path(__file__).resolve().parents[2]
APP = "Payload/MoleWorld.app/"


class Reader:
    def __init__(self, data):
        self.data = data
        self.offset = 0

    def read(self, layout):
        size = struct.calcsize("<" + layout)
        values = struct.unpack_from("<" + layout, self.data, self.offset)
        self.offset += size
        return values

    def count(self):
        return self.read("H")[0]


def reference(low, flags):
    return low | ((flags & 0xC0) << 2)


def select(table, first, count):
    if first + count > len(table):
        raise ValueError(f"ASprite range {first}+{count} exceeds {len(table)}")
    return table[first:first + count]


def decode(data):
    # ASprite Load:startPos: @ 20C2CC, loadASprite:startPos: @ 20BC50.
    r = Reader(data)
    version, flags = r.read("HI")
    if version != 0x05DF or flags & 0x30 != 0x30:
        raise ValueError(f"Unexpected ASprite header {version:04x}/{flags:08x}")
    modules = []
    for _ in range(r.count()):
        kind, = r.read("B")
        if kind in (254, 255):
            r.read("I")
        if flags & 2:
            r.read("HH")
        modules.append(r.read("HHHH"))
    parts = []
    for _ in range(r.count()):
        low, x, y, transform = r.read("BhhB" if flags & 0x400 else "BBBB")
        module = reference(low, transform)
        if module >= len(modules):
            raise ValueError(f"Missing module {module}")
        parts.append((module, x, y, transform & 0xF))
    frame_count = r.count()
    frames = []
    for _ in range(frame_count):
        count, first = r.read("BxH")
        frames.append(select(parts, first, count))
    # The original skips one rectangle per frame before the optional collision boxes.
    for _ in range(frame_count):
        r.read("hhhh")
    if flags & 0x2000:
        for _ in range(frame_count):
            r.read("hhhh" if flags & 0x400 else "BBBB")
    keys = []
    blank_frame = None
    for _ in range(r.count()):
        low, ticks, x, y, transform = r.read("BBhhB" if flags & 0x40000 else "BBBBB")
        frame = reference(low, transform)
        # PaintFrame checks the frame index against m_nFrames. Some village
        # sheets deliberately reference 0xFF for an invisible interval.
        if frame == 255 and frame >= frame_count:
            if blank_frame is None:
                blank_frame = len(frames)
                frames.append([])
            frame = blank_frame
        elif frame >= frame_count:
            raise ValueError(f"Missing frame {frame}")
        keys.append((frame, ticks, x, y, transform & 0xF))
    actions = []
    for _ in range(r.count()):
        count, first = r.read("BxH")
        actions.append(select(keys, first, count))
    return modules, frames, actions


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "asprite")
    args = parser.parse_args()
    sys.path.insert(0, str(ROOT / "tools"))
    from legacy_textures import decode_texture

    args.output.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(args.ipa) as archive:
        # TMAManagerInstance maps main-village ID 100 to mole02 and island ID 102 to mole.
        for out_name, name in (("mole", "mole02"), ("island_mole", "mole"), ("watering", "watering")):
            base = f"{APP}{name}_aspriteiPad"
            modules, frames, actions = decode(archive.read(base + ".dat"))
            atlas = decode_texture(archive.read(base + ".png"))
            for x, y, width, height in modules:
                if x + width > atlas.width or y + height > atlas.height:
                    raise ValueError(f"Out of bounds module in {name}: {(x, y, width, height)}")
            # In-game Draw() uses a foot position for the actor. The walk strips
            # and standing strips use different authored origins. These points
            # are the centers of the painted ground shadows in atlas-pixel space.
            grounds = [(-1, 58)] * len(actions) if out_name == "mole" else [(0, 0)] * len(actions)
            if out_name == "mole":
                for action, point in {0: (-1, 58), 2: (-26, 60), 4: (2, 59),
                                      6: (-34, 62), 7: (36, 55), 12: (-8, 61)}.items():
                    grounds[action] = point
            elif out_name == "island_mole":
                # Centers of this sheet's own alpha=63 ground shadows at the first key.
                grounds = [(-1,63), (-1,65), (-1,65), (-1,63), (-6,60), (-6,62),
                           (-6,61), (16,62), (-1,63), (-1,63), (10,57), (-4,63), (-1,66)]
                if len(grounds) != len(actions):
                    raise ValueError("Unexpected island actor action count")
            metadata = {"tickRate": 24, "modules": modules, "frames": frames,
                        "actions": actions, "grounds": grounds}
            (args.output / (out_name + ".json")).write_text(
                json.dumps(metadata, separators=(",", ":")) + "\n", encoding="utf-8")
            atlas.save(args.output / (out_name + ".png"))
            print(f"{name}: {len(modules)} modules, {len(frames)} frames, {len(actions)} actions")


if __name__ == "__main__":
    main()
