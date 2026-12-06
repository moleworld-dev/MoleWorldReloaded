"""Extract the iPad Holiday Village achievement badges and construction-value icon."""
import argparse
import json
import plistlib
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from PIL import Image
from legacy_textures import atlas_frame, decode_texture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=Path(__file__).resolve().parents[1] / "assets/regions/island-medals")
    args = parser.parse_args()
    bundle = PurePosixPath("Payload/MoleWorld.app")
    with ZipFile(args.ipa) as archive:
        table = plistlib.loads(archive.read(str(bundle / "hv_ui1iPad.plist")))
        original = decode_texture(archive.read(str(bundle / table["metadata"]["textureFileName"])))
    names = [f"achievement_badge_hv_{i}" for i in range(1, 30)] + ["star"]
    frames = [atlas_frame(original, table["frames"][name + ".png"]) for name in names]
    cell_w = max(f.width for f in frames) + 2
    cell_h = max(f.height for f in frames) + 2
    atlas = Image.new("RGBA", (6 * cell_w, 5 * cell_h))
    regions = {}
    for i, (name, frame) in enumerate(zip(names, frames)):
        x, y = i % 6 * cell_w + 1, i // 6 * cell_h + 1
        atlas.paste(frame, (x, y))
        regions[name] = [x, y, frame.width, frame.height]
    args.out.mkdir(parents=True, exist_ok=True)
    atlas.save(args.out / "IslandMedalAtlas.png")
    (args.out / "IslandMedalFrames.json").write_text(json.dumps(regions,indent=2) + "\n",encoding="utf8")
    with Image.open(args.out / "IslandMedalAtlas.png") as saved:
        for name, expected in zip(names, frames):
            x,y,w,h = regions[name]
            assert saved.crop((x,y,x+w,y+h)).tobytes() == expected.tobytes(), name
    print(f"{len(frames)} iPad frames verified against hv_ui1iPad.plist")


if __name__ == "__main__":
    main()
