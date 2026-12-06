"""Import the five iPad clips and the food prompt used by main-village NPC 93."""
import argparse
import json
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools/import_manor"))
from import_manor import Sources
from import_scenery.import_scenery import compact_sheet
from legacy_textures import atlas_frame


def export(ipa: Path, actors: Path, ui: Path) -> None:
    actors.mkdir(parents=True, exist_ok=True)
    ui.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        sources = Sources(archive)
        sheet, first = sources.actions["93"]
        assert (sheet, first) == ("yali_asprite", 0)
        compact_sheet(sources, sheet, [(str(i), first + i, None) for i in range(5)], actors, "yali")
        atlas = plistlib.loads(sources.read("commonui.plist"))
        texture = sources.sheet(atlas["metadata"]["textureFileName"])
        atlas_frame(texture, atlas["frames"]["npcchifan.png"]).save(ui / "YaliGiftPrompt.png")

    original = actors / "yaliMotion.json"
    motion = json.loads(original.read_text(encoding="utf-8"))
    # The painted ground shadows are centered under each clip's first pose.
    motion["grounds"] = [[0, 76], [0, 76], [0, 78], [0, 77], [0, 77]]
    (actors / "yali.json").write_text(json.dumps(motion, separators=(",", ":")) + "\n", encoding="utf-8")
    original.unlink()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--actors", type=Path, default=ROOT / "assets/asprite")
    parser.add_argument("--ui", type=Path, default=ROOT / "assets/ui")
    arguments = parser.parse_args()
    export(arguments.ipa, arguments.actors, arguments.ui)
