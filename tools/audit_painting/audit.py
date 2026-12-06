"""Inventory painting source art in an IPA, including plist frame names and localization directories."""
import argparse
from hashlib import md5
import plistlib
import re
import zipfile
from pathlib import PurePosixPath

NATIVE = re.compile(
    r"(?:line\d+|object\d+|penholder\d+|fixedpen\d+|brush\d+_\d+|background6)"
    r"(?:@ipad|@2x|ipad|iphone|-hd)?\.png$", re.I,
)
PAINTING_FILES = {
    "background6", "penholder1", "penholder2", "fixedpen1", "fixedpen2",
    "brush1_1", "brush1_2", "brush2_1", "brush2_2",
    *(f"{layer}{level}" for layer in ("line", "object") for level in range(1, 5)),
}
IMAGE_ALIASES = {
    md5(key.encode("ascii")).hexdigest() + ".png"
    for stem in PAINTING_FILES for key in (stem, stem + ".png")
}
ATLAS_NAMES = {"painting", "paintingipad", "paintingiphone", "paintingiphone-hd"}
ATLAS_EXTENSIONS = (".plist", ".png", ".pvr.ccz", ".pvr")
ATLAS_FILES = {stem + ext for stem in ATLAS_NAMES for ext in ATLAS_EXTENSIONS}
ATLAS_ALIASES = {
    md5(key.encode("ascii")).hexdigest() + ext
    for stem in ATLAS_NAMES for ext in ATLAS_EXTENSIONS for key in (stem, stem + ext)
}


def native_art(name):
    return bool(NATIVE.fullmatch(name) or name.lower() in IMAGE_ALIASES)


def painting_atlas(name):
    name = name.lower()
    return name in ATLAS_FILES or name in ATLAS_ALIASES


def audit(path):
    with zipfile.ZipFile(path) as archive:
        names = archive.namelist()
        bundles = [name for name in names if re.fullmatch(r"Payload/[^/]+\.app/Info\.plist", name)]
        if len(bundles) != 1:
            raise ValueError("Expected one main iOS app bundle")
        prefix = bundles[0].removesuffix("Info.plist")
        app_files = [name for name in names if name.startswith(prefix)]
        atlas_count = frame_count = 0
        matched_files = [name for name in app_files if native_art(PurePosixPath(name).name)]
        matched_frames = []
        unread_plists = []
        ui = []
        for name in app_files:
            if not name.endswith(".plist"):
                continue
            try:
                data = plistlib.loads(archive.read(name))
            except (plistlib.InvalidFileException, ValueError):
                unread_plists.append(name)
                continue
            frames = data.get("frames") if isinstance(data, dict) else None
            if not isinstance(frames, dict):
                continue
            atlas_count += 1
            frame_count += len(frames)
            for frame in frames:
                if native_art(PurePosixPath(frame).name):
                    matched_frames.append((name, frame))
                if frame in ("game_icon_6.png", "game_name_6.png"):
                    ui.append((name, frame))
        config_path = prefix + "resources.plist"
        config = plistlib.loads(archive.read(config_path)).get("painting") if config_path in app_files else None
        print(f"{len(names)} ZIP entries, {atlas_count} sprite atlases, {frame_count} frames")
        print("Native artwork files", matched_files)
        print("Native artwork frames", matched_frames)
        print("Painting atlas files", [name for name in app_files if painting_atlas(PurePosixPath(name).name)])
        print("Native painting resource binding", config)
        print("Preserved menu art", ui)
        if unread_plists:
            print("Unread plists", unread_plists)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("ipa")
    audit(p.parse_args().ipa)
