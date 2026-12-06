"""Import the 5.5.0 personal profile portraits and the original animated expressions."""
import argparse
import json
from pathlib import Path
import sys
from zipfile import ZipFile

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from import_asprite.import_asprite import decode
from import_story.table_reader import APP_ROOT, read_table
from legacy_textures import decode_texture


def save_data(path, data):
    path.write_text(json.dumps(data, separators=(",", ":")) + "\n", encoding="utf-8")


def export(ipa):
    out = ROOT / "assets" / "profile"
    out.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        rows = sorted(read_table(archive, "250_0.dat"), key=lambda row: int(row.get("iconid", 0)))
        sheet = Image.new("RGBA", (8 * 47, (len(rows) + 7) // 8 * 47))
        icons = []
        for slot, row in enumerate(rows):
            icon = decode_texture(archive.read(APP_ROOT + row["iconname"] + ".png"))
            if icon.size != (47, 47):
                raise ValueError(f"Unexpected profile image dimensions for {row}")
            x, y = slot % 8 * 47, slot // 8 * 47
            sheet.paste(icon, (x, y))
            # TMAManagerInstance maps 40000..40014 consecutively to vipface actions 0..14.
            action = int(row["animation"]) - 40000 if "animation" in row else -1
            icons.append(dict(id=int(row.get("iconid", 0)), name=row["iconname"],
                              requiredItem=int(row.get("requireid", 0)), rank=int(row.get("requireVip", 0)),
                              action=action, x=x, y=y))
        sheet.save(out / "ProfilePortraits.png")
        save_data(out / "ProfileIcons.json", icons)
        sprite = APP_ROOT + "vipface_aspriteiPad"
        modules, frames, actions = decode(archive.read(sprite + ".dat"))
        if {r["action"] for r in icons if r["action"] >= 0} != set(range(len(actions))):
            raise ValueError("The animated profile icon table does not match vipface actions")
        decode_texture(archive.read(sprite + ".png")).save(out / "ProfileExpressions.png")
        save_data(out / "ProfileAnimation.json", dict(tickRate=24, modules=modules, frames=frames,
                  actions=actions, grounds=[[0, 0]] * len(actions)))
        print(f"Exported {len(icons)} profile icons and {len(actions)} expressions.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
