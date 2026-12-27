"""Build the WindEngine inventory from assets emitted by the game importers."""
import json
import plistlib
import re
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "assets"


def identifier(group, path):
    if group == "particles":
        return {"snow.png": "Snowflake", "snow.plist": "Snow", "snowBig.plist": "SnowBig",
                "pugongying.plist": "Dandelion", "star_05.png": "DandelionTexture",
                "bubble.plist": "BlowingBubbles", "bubble.png": "BlowingBubblesTexture",
                "flogeffect.plist": "SpringSteam", "smokeBarbecueEffect.plist": "BarbecueSmoke",
                "flog.png": "ManorMistTexture"}[path.name]
    if group == "scenery":
        return "Scenery_" + path.stem + ("_data" if path.parent.name == "data" else "")
    if group in ("bugs", "mining", "plow", "divine", "washroom") and path.stem == group:
        return group.title() + ("_data" if path.suffix == ".json" else "_sheet")
    if group == "manor":
        return "Manor_" + re.sub(r"[^a-zA-Z0-9]", "_", path.with_suffix("").as_posix())
    if group == "asprite":
        return "Actor_" + path.stem + ("_data" if path.suffix == ".json" else "")
    if group == "fishing" and path.suffix in (".json", ".png"):
        return "Fishing_" + path.stem + ("_data" if path.suffix == ".json" else "")
    if group == "cutfruit" and path.stem == "cutfruit":
        return "CutFruit_data" if path.suffix == ".json" else "CutFruit_sheet"
    if group == "story" and path.name == "Journal.json":
        return "StoryJournal"
    return path.stem


def add_background_variants(items):
    # Only whole-image backgrounds. Never rescale a sprite sheet, an editable canvas or a UI atlas.
    terrain = {row["id"] for row in items if row["id"].startswith("Manor_terrain_")}
    presentation = ROOT / "scenery" / "presentation.json"
    if presentation.exists():
        for source, clean in json.loads(presentation.read_text(encoding="utf-8"))["cleanBackgrounds"].items():
            terrain.discard(source)
            terrain.add("Scenery_" + clean)
    for row in items:
        name = row["id"]
        if name not in terrain and not re.fullmatch(r"FriendsGround\d+|GoldenIslandTerrain\d+_\d+|StoryTheme_\d+", name):
            continue
        if row["type"] != "wind.image" or row.get("variants"):
            raise ValueError(f"Expected a non-localized standalone background: {name}")
        with (ROOT / row["source"]).open("rb") as image:
            header = image.read(24)
        if not header.startswith(b"\x89PNG\r\n\x1a\n") or header[12:16] != b"IHDR":
            raise ValueError(f"Expected a PNG background: {name}")
        width, height = struct.unpack_from(">II", header, 16)
        # WindPack's maxSize must be a power of two. It resamples the same source before encoding.
        limit = 512 if max(width, height) > 512 else 256
        small = dict(source=row["source"], scale=limit / max(width, height), maxSize=limit, oversize="resize")
        row["properties"] = dict(logicalWidth=width, logicalHeight=height)
        row["variants"] = [small, dict(small, quality="low"), dict(source=row["source"], quality="original")]


def main():
    items = []
    seen = set()
    localized = []
    for group in ("home_hud", "contacts", "ui", "asprite", "manor", "scenery", "story", "fishing", "cutfruit", "bugs", "mining", "plow", "divine", "washroom", "painting", "profile", "particles", "regions", "orchard", "whale", "farm_audio", "music_hall", "localization"):
        folder = ROOT / group
        for path in sorted(folder.rglob("*")):
            kind = {".json": "binary", ".png": "image", ".ogg": "music", ".wav": "sound", ".txt": "localization"}.get(path.suffix)
            night_emitter = path.suffix == ".plist" and path.parent.name == "night_particles"
            if path.suffix == ".plist" and (group == "particles" or path.stem in ("GreenhouseBurst", "SeabedContinuousStar", "DivineStars") or night_emitter):
                kind = "cocos-particle"
            if not kind or path.name.startswith("."):
                continue
            if group == "localization":
                localized.append((path, "wind." + kind))
                continue
            name = identifier(group, path.relative_to(folder))
            if name in seen:
                raise ValueError(f"Duplicate game resource ID {name} at {path}")
            seen.add(name)
            item = dict(id=name, group=group, type="wind." + kind, source=path.relative_to(ROOT).as_posix())
            if kind == "cocos-particle":
                texture_id = {"GreenhouseBurst": "GreenhouseStars", "SeabedContinuousStar": "SeabedStars", "DivineStars": "SeabedStars"}.get(name, "Snowflake")
                item["properties"] = {"texture": texture_id}
                if group == "particles":
                    texture = plistlib.loads(path.read_bytes())["textureFileName"]
                    item["properties"] = {"texture": identifier(group, Path(texture))}
                if night_emitter:
                    texture = plistlib.loads(path.read_bytes())["textureFileName"]
                    item["properties"] = {"texture": "Scenery_night_tex_" + Path(texture).stem}
            items.append(item)
    touch_map = ROOT / "farm_audio" / "FarmObjectTouchSounds.json"
    if touch_map.exists():
        sound_ids = {item["id"] for item in items if item["type"] == "wind.sound"}
        missing = set(json.loads(touch_map.read_text(encoding="utf-8")).values()) - sound_ids
        if missing:
            raise ValueError("Missing object touch sound resources: " + ", ".join(sorted(missing)))
    # Only the text translation table lacks a Simplified Chinese source file.
    by_id = {item["id"]: item for item in items}
    for path, asset_type in localized:
        if path.stem == "Language" and path.stem not in by_id:
            by_id[path.stem] = dict(id=path.stem, group="localization", type="wind.localization")
            items.append(by_id[path.stem])
        item = by_id.get(path.stem)
        if item is None or item["type"] != asset_type:
            raise ValueError(f"Missing or incompatible base asset for {path}")
        item.setdefault("variants", []).append(dict(locale=path.parent.name,
            source=path.relative_to(ROOT).as_posix(), bundle="localization"))
    add_background_variants(items)
    manifest = dict(package="mole", namespace="MoleWorld.Client", **{"class": "ManorResources"},
                    bundles=dict(startup=sorted({i["group"] for i in items}),
                                 rules=[dict(match="^(.+)$", name="$1")]), resources=items)
    (ROOT / "main.pack.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{len(items)} resources")


if __name__ == "__main__":
    main()
