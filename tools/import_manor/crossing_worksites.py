"""Extract the seven unfinished bridge/ladder frames without repacking the shop catalog."""
from pathlib import Path
import json
import sys
from zipfile import ZipFile

from PIL import Image


def add_crossing_worksites(source, document, output):
    rows = []
    row_width = 0
    for object_id in (15001, 15002, 15003, 15004, 15005, 15006, 16001):
        image, frame = source.find_id(f"{object_id}_0")
        if not rows or row_width + image.width + 2 > 640:
            rows.append([])
            row_width = 0
        rows[-1].append((object_id, image, frame))
        row_width += image.width + 2

    width = max(sum(image.width + 2 for _, image, _ in row) for row in rows)
    height = sum(max(image.height for _, image, _ in row) + 2 for row in rows)
    atlas = Image.new("RGBA", (width, height))
    path = "shop/crossing-worksites.png"
    y = 1
    for row in rows:
        x = 1
        for object_id, image, frame in row:
            region = dict(image=path, x=x, y=y, w=image.width, h=image.height)
            document["items"][str(object_id)]["variants"]["0"] = region
            document["sources"][frame] = region
            atlas.paste(image, (x, y))
            x += image.width + 2
        y += max(image.height for _, image, _ in row) + 2
    atlas.save(output / path, optimize=True)


if __name__ == "__main__":
    from import_manor import Sources

    output = Path(__file__).resolve().parents[2] / "assets/manor"
    path = output / "shop-art.json"
    catalog = json.loads(path.read_text("utf8"))
    with ZipFile(sys.argv[1]) as archive:
        add_crossing_worksites(Sources(archive), catalog, output)
    path.write_text(json.dumps(catalog, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf8")
