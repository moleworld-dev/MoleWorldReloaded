"""Compare the missing painting/Caribbean frames and the imported island goods in two IPAs."""

import argparse
from functools import lru_cache
from hashlib import file_digest, md5, sha256
import json
from pathlib import Path, PurePosixPath
import plistlib
import re
from zipfile import ZipFile

from PIL import Image
from import_golden_island import ROOT, Sources, read_table
from import_spring_poem import FRAMES as SPRING_POEM_FRAMES
from legacy_textures import atlas_frame, decode_texture


PREFIX = "Payload/MoleWorld.app/"
HISTORICAL_SHOP_DECOR = {
    32011, 32019, *range(32022, 32031), 32036, 32041, 32042, 32048, 32049,
    33002, 33004, 33005, 33007, 33008, 33009, 33010,
}
PAINTING_NAME = re.compile(
    r"(?:line\d+|object\d+|penholder\d+|fixedpen\d+|brush\d+_\d+|background6)"
    r"(?:@ipad|@2x|ipad|iphone|-hd)?\.png$", re.I)


def audit_missing(archive):
    files = archive.namelist()
    atlases = {}
    for path in files:
        if not path.startswith(PREFIX) or not path.endswith(".plist"):
            continue
        plist = plistlib.loads(archive.read(path))
        frames = plist.get("frames") if isinstance(plist, dict) else None
        if isinstance(frames, dict):
            atlases[path.removeprefix(PREFIX)] = frames

    executable = archive.read(PREFIX + "MoleWorld")
    voyage = sorted({m.decode("ascii") for m in re.findall(rb"voyage_\w+\.png", executable)})
    paint = {"background6.png", "penholder1.png", "penholder2.png", "fixedpen1.png", "fixedpen2.png"}
    paint.update(f"{layer}{i}.png" for layer in ("line", "object") for i in range(1, 5))
    paint.update(f"brush{i}_{j}.png" for i in (1, 2) for j in (1, 2))

    def matches(names, pattern=None):
        alias = {md5(key.encode("ascii")).hexdigest() + ".png": name
                 for name in names for key in (name, name.removesuffix(".png"))}
        paths = {}
        for path, entry in [(f, PurePosixPath(f).name) for f in files] + [
                (f"{atlas}#{frame}", frame) for atlas, frames in atlases.items() for frame in frames]:
            key = entry.lower()
            if key in names or key in alias or pattern and pattern.fullmatch(key):
                paths.setdefault(alias.get(key, key), []).append(path.removeprefix(PREFIX))
        return paths

    caribbean = matches(voyage)
    info = plistlib.loads(archive.read(PREFIX + "Info.plist"))
    return dict(version=info.get("CFBundleShortVersionString", info.get("CFBundleVersion")),
                entries=len(files), atlases=len(atlases), frames=sum(map(len, atlases.values())),
                caribbeanFound=caribbean, caribbeanMissing=sorted(set(voyage) - caribbean.keys()),
                paintingFound=matches(paint, PAINTING_NAME),
                paintingAtlasFiles=[name.removeprefix(PREFIX) for name in files if "paint" in PurePosixPath(name).name.lower()],
                paintingBinding=plistlib.loads(archive.read(PREFIX + "resources.plist"))["painting"],
                atlasNames=sorted(atlases))


def audit_goods(older, newer):
    directory = ROOT / "assets/regions/golden-island"
    decorations = {row["id"]: row for row in json.loads((directory / "GoldenIslandMap.json").read_bytes())["economy"]["decor"]}
    catalog = ROOT / "assets/regions/island-store/IslandStoreCatalog.json"
    offers = {row["id"]: row for row in json.loads(catalog.read_bytes())["offers"]}
    props = [{int(row["ID"]): row for row in read_table(package, "propertyHV.dat")} for package in (older, newer)]
    source = Sources(newer)
    for page in ("hv_store1iPad", "hv_store2iPad", "hv_goodsiPad"):
        source.frames[page] = plistlib.loads(source.read(page + ".plist"))

    @lru_cache(maxsize=None)
    def old_atlas(name):
        plist = plistlib.loads(older.read(PREFIX + name))
        return plist["frames"], decode_texture(older.read(PREFIX + plist["metadata"]["textureFileName"]))

    verified = []
    for ident in sorted(HISTORICAL_SHOP_DECOR):
        old_row, new_row = (table[ident] for table in props)
        assert old_row == new_row, ident
        decoration, offer = decorations[ident], offers[ident]
        assert decoration["art"] == offer["art"], ident
        for key, original_key in (("level", "level"), ("coins", "cost_gold"), ("shells", "cost_vip_gold"), ("kind", "type")):
            assert decoration[key] == offer[key] == int(new_row.get(original_key, 0)), ident
        assert offer["group"] == 6 * int(new_row["shop_type"]) - 2 + int(new_row["shop_sub_type"]), ident
        assert (decoration["width"], decoration["height"]) == (int(new_row["length_y"]), int(new_row["length_x"])), ident
        image, locator = source.object_image(ident, new_row)
        assert locator == decoration["source"], ident
        path, frame = locator.split("#", 1)
        if path.endswith(".plist"):
            frames, sheet = old_atlas(path)
            historic = atlas_frame(sheet, frames[frame])
            assert historic.size == image.size and historic.tobytes() == image.tobytes(), ident
            method = "decoded RGBA equal"
        else:
            for member in (path, path.removesuffix(".dat") + ".png"):
                assert older.read(PREFIX + member) == newer.read(PREFIX + member), ident
            method = "ASprite data and texture byte-identical"
        with Image.open(directory / (decoration["art"] + ".png")) as exported:
            assert exported.size == image.size and exported.convert("RGBA").tobytes() == image.tobytes(), ident
        verified.append({**decoration, "group": offer["group"], "comparison": method,
                         "pixelSha256": sha256(image.tobytes()).hexdigest()})

    omitted = [{"id": ident, "type": int(row["type"]), "group": int(row["shop_type"]),
                "subgroup": int(row.get("shop_sub_type", 0)),
                "width": int(row.get("length_y", 0)), "height": int(row.get("length_x", 0))}
               for ident, row in props[1].items() if ident not in offers and row.get("shop_type") in ("1", "2", "3")]
    return dict(islandOffers=len(offers), islandDecorations=len(decorations), goods=verified, otherShopRows=omitted)


def audit_spring_poem(older):
    atlas = plistlib.loads(older.read(PREFIX + "SpringPoem.plist"))
    texture = decode_texture(older.read(PREFIX + atlas["metadata"]["textureFileName"]))
    exported = []
    for frame, resource in SPRING_POEM_FRAMES.items():
        name = frame + ".png"
        original = atlas_frame(texture, atlas["frames"][name])
        with Image.open(ROOT / "assets/ui/spring-poem" / (resource + ".png")) as restored:
            assert original.size == restored.size and original.tobytes() == restored.convert("RGBA").tobytes(), resource
        exported.append(dict(frame=name, resource=resource, width=original.width, height=original.height,
                             pixelSha256=sha256(original.tobytes()).hexdigest()))
    return dict(atlas="SpringPoem.plist", atlasFrames=len(atlas["frames"]), exported=exported)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("older", type=Path)
    parser.add_argument("newer", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    with ZipFile(args.older) as older, ZipFile(args.newer) as newer:
        older_report, newer_report = (audit_missing(archive) for archive in (older, newer))
        assert (older_report["version"], newer_report["version"]) == ("5.0.0", "5.5.0")
        report = dict(ipa500=older_report, ipa550=newer_report, springPoem=audit_spring_poem(older), **audit_goods(older, newer))
    for path, key in ((args.older, "ipa500"), (args.newer, "ipa550")):
        with path.open("rb") as stream:
            report[key]["sha256"] = file_digest(stream, "sha256").hexdigest()
    args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{len(report['goods'])} island goods and {len(report['springPoem']['exported'])} Spring Poem frames checked. Results are in {args.output}.")
