"""Import the four npc_asprite actions registered for main-village actor 94."""
import argparse
import json
from pathlib import Path
import sys
from zipfile import ZipFile

from PIL import Image

from import_asprite import decode

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import decode_texture


def export(ipa: Path, out: Path) -> None:
    with ZipFile(ipa) as archive:
        stem = "Payload/MoleWorld.app/npc_aspriteiPad"
        modules, frames, actions = decode(archive.read(stem + ".dat"))
        sheet = decode_texture(archive.read(stem + ".png"))
    actions = actions[:4]
    frame_ids = sorted({key[0] for action in actions for key in action})
    module_ids = sorted({part[0] for fi in frame_ids for part in frames[fi]})
    used = {module: i for i, module in enumerate(module_ids)}
    frame_index = {frame: i for i, frame in enumerate(frame_ids)}
    # Repack the source rectangles verbatim. The remaining original actions belong to NPC 97.
    rects = []
    x = y = row_height = 0
    for index in module_ids:
        _, _, width, height = modules[index]
        if x + width > 512:
            x, y, row_height = 0, y + row_height, 0
        rects.append((x, y, width, height))
        x += width
        row_height = max(row_height, height)
    atlas = Image.new("RGBA", (512, y + row_height))
    for module, (x, y, w, h) in zip(module_ids, rects):
        u, v, _, _ = modules[module]
        atlas.paste(sheet.crop((u, v, u + w, v + h)), (x, y))
    metadata = dict(tickRate=24, modules=rects,
                    frames=[[(used[mi], *part) for mi, *part in frames[i]] for i in frame_ids],
                    actions=[[(frame_index[fi], *key) for fi, *key in action] for action in actions],
                    grounds=[(0, 74), (0, 87), (-2, 72), (-1, 101)])
    out.mkdir(parents=True, exist_ok=True)
    atlas.save(out / "princess.png")
    (out / "princess.json").write_text(json.dumps(metadata, separators=(",", ":")) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "asprite")
    args = parser.parse_args()
    export(args.ipa, args.output)
