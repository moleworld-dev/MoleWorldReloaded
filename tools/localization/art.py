"""Recover language variants of the retail frames used by the offline client."""
import hashlib
import json
import plistlib
import re
import shutil
import subprocess
from pathlib import Path

from PIL import Image, ImageOps
from legacy_textures import atlas_frame, decode_texture
from import_story.table_reader import APP_ROOT

ASSETS = Path(__file__).resolve().parents[2] / "assets"
ARTWORK = Path(__file__).with_name("artwork")


def fingerprint(image):
    return image.size, hashlib.sha256(image.tobytes()).digest()


def retail_frames(archive, culture):
    frames = {}
    prefix = APP_ROOT + culture + ".lproj/"
    for filename in sorted(archive.namelist()):
        if not filename.startswith(prefix) or not filename.endswith(".plist"):
            continue
        data = plistlib.loads(archive.read(filename))
        if not isinstance(data, dict) or "frames" not in data:
            continue
        texture = decode_texture(archive.read(prefix + data["metadata"]["textureFileName"]))
        for key, entry in data["frames"].items():
            frames[Path(filename).stem, key] = atlas_frame(texture, entry)
    return frames


def fitted(frame, size):
    if frame.size == size:
        return frame
    # The game's touch areas and packed frame rectangles use the iPad layout.
    return ImageOps.pad(frame, size, Image.Resampling.LANCZOS, color=(0, 0, 0, 0))


def packed_regions(source):
    for path in source.parent.glob("*.json"):
        data = json.loads(path.read_bytes())
        if not isinstance(data, dict):
            continue
        frames = data.get("frames", data)
        if isinstance(frames, dict):
            for key, box in frames.items():
                if isinstance(box, list) and len(box) == 4 and all(type(n) is int for n in box):
                    yield key, box


def apply_frame(sheet, frame, bounds, name):
    x, y, right, bottom = bounds
    if not (0 <= x < right <= sheet.width and 0 <= y < bottom <= sheet.height):
        raise ValueError(f"{name}: frame outside the source atlas: {bounds}")
    if frame.size != (right - x, bottom - y):
        raise ValueError(f"{name}: expected {(right - x, bottom - y)}, got {frame.size}")
    # Copy alpha too. Blending here would leave strokes from the source language.
    sheet.paste(frame, (x, y))


def apply_overrides(sheet, source, culture, overrides):
    regions = None
    for key, bounds in overrides:
        # Named regions track the layout when the importer repacks an atlas.
        if isinstance(bounds, str):
            if regions is None:
                regions = dict(packed_regions(source))
            x, y, w, h = regions[bounds]
            bounds = (x, y, x + w, y + h)
        with Image.open(ARTWORK / culture / (key + ".png")) as frame:
            apply_frame(sheet, frame.convert("RGBA"), bounds, key)


def export_art(archive, entries, culture, dest):
    artwork = json.loads((ARTWORK / "frames.json").read_bytes())[culture]
    original = retail_frames(archive, "zh-Hans")
    localized = retail_frames(archive, culture)
    # Some device atlases omitted entire frames. Supply those frames at the
    # original device resolution before matching them to game resources.
    for path in (ARTWORK / "legacy" / culture).glob("*/*.png"):
        key = path.parent.name, path.name
        if key in original and key not in localized:
            with Image.open(path) as frame:
                if frame.size != original[key].size:
                    raise ValueError(f"{path}: expected {original[key].size}, got {frame.size}")
                localized[key] = frame.convert("RGBA")
    by_pixels = {fingerprint(frame): key for key, frame in original.items()}
    sizes = {size for size, _ in by_pixels}

    def retail_variant(image):
        key = by_pixels.get(fingerprint(image)) if image.size in sizes else None
        if key in localized:
            translated = fitted(localized[key], image.size)
            if translated.tobytes() != image.tobytes():
                return translated
        return None

    for entry in entries:
        if entry["type"] != "wind.image":
            continue
        name = entry["id"]
        source = ASSETS / entry["source"]
        output = dest / (name + ".png")
        with Image.open(source) as file:
            if name in artwork["images"]:
                # Edited standalone images are source assets in the language pack.
                authored_path = ASSETS / "localization" / culture / (name + ".png")
                with Image.open(authored_path) as authored:
                    if authored.size != file.size:
                        raise ValueError(f"{authored_path}: expected {file.size}, got {authored.size}")
                if authored_path.resolve() != output.resolve():
                    shutil.copyfile(authored_path, output)
                continue
            overrides = artwork["atlases"].get(name, [])
            is_atlas = "atlas" in source.stem.lower() or source.stem in (
                "bugs", "mining", "washroom", "plow", "cutfruit", "fishing", "IslandStoreOffers")
            if not (is_atlas or overrides):
                translated = retail_variant(file.convert("RGBA")) if file.size in sizes else None
                if name in ("HomeVipTutorial1", "HomeVipTutorial2", "HomeVipTutorial3"):
                    path = APP_ROOT + culture + ".lproj/VIP_tutorials_" + name[-1] + ".png"
                    translated = decode_texture(archive.read(path))
                if translated is not None:
                    translated.save(output)
                continue
            sheet = file.convert("RGBA")
            changed = False
            # Local frame names can repeat between atlases. Match their original
            # pixels and take crops from the unmodified source image.
            for key, (x, y, w, h) in packed_regions(source) if is_atlas else ():
                if (w, h) not in sizes or x < 0 or y < 0 or x + w > file.width or y + h > file.height:
                    continue
                bounds = (x, y, x + w, y + h)
                translated = retail_variant(file.crop(bounds).convert("RGBA"))
                if translated is not None:
                    apply_frame(sheet, translated, bounds, key)
                    changed = True
            if overrides:
                apply_overrides(sheet, source, culture, overrides)
                changed = True

            if changed:
                sheet.save(output)

    html = archive.read(APP_ROOT + culture + ".lproj/mole_help.html")
    encoding = re.search(br'charset=([\w-]+)', html, re.I)[1].decode()
    if encoding.lower() == "gb2312":
        encoding = "gb18030"
    subprocess.run(["node", ASSETS.parent / "tools/render_title_help.mjs", dest],
                   input=html.decode(encoding).encode("utf8"), check=True)
