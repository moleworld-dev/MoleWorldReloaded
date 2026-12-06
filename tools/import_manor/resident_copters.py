"""Import the four ObjectColor rows and the iPad copterfly frames."""
import json
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

from PIL import Image, ImageChops


def add_resident_copters(source, document, output):
    from legacy_textures import atlas_frame

    ui = plistlib.loads(source.read("commonui.plist"))
    sheet = source.sheet(ui["metadata"]["textureFileName"])
    motion = [atlas_frame(sheet, ui["frames"][f"1700_{i}.png"]) for i in (1, 2, 3)]
    base, origin = source.find_id("copter")
    frames = [base, *motion]
    atlas = Image.new("RGBA", (sum(im.width + 2 for im in frames), 4 * (max(im.height for im in frames) + 2)))
    path = "shop/resident-copters.png"
    for row, item_id in enumerate(range(17101, 17105)):
        item = document["items"][str(item_id)]
        tint = tuple(map(int, source.colors[str(item_id)]["RGB"].rstrip(",").split(","))) + (255,)
        x, y = 1, row * (atlas.height // 4) + 1
        for i, frame in enumerate(frames):
            atlas.paste(ImageChops.multiply(frame, Image.new("RGBA", frame.size, tint)), (x, y))
            region = dict(image=path, x=x, y=y, w=frame.width, h=frame.height)
            if i == 0:
                item["world"] = item["icon"] = region
                document["sources"][f"{origin}+ObjectColor.plist#{item_id}"] = region
            else:
                item["stages"][f"fly{i}"] = region
            x += frame.width + 2
    atlas.save(output / path)


if __name__ == "__main__":
    from import_manor import Sources

    output = Path(__file__).resolve().parents[2] / "assets/manor"
    path = output / "shop-art.json"
    catalog = json.loads(path.read_bytes())
    with ZipFile(sys.argv[1]) as archive:
        add_resident_copters(Sources(archive), catalog, output)
    path.write_text(json.dumps(catalog, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf8")
