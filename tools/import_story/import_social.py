"""Export the original Molele, Leleman, Mason and Oscar map animations."""

import argparse
import json
from pathlib import Path
import shutil
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "tools" / "import_manor"))
from import_manor import Sources
from import_scenery.import_scenery import compact_sheet


def import_social(archive, output):
    src = Sources(archive)
    # NpcActor.enterGiftMode uses tag 95 and offset 4. The gift interaction uses
    # offset 3 in NWanderTask.setSayHello. The table in this IPA maps 95 to 0.
    sheet, base = src.actions["95"]
    mason_sheet, mason_base = src.actions["98"]
    oscar_sheet, oscar_base = src.actions["103"]
    assert mason_sheet == sheet and mason_base == 7
    assert oscar_sheet == sheet and oscar_base == 10
    bindings = [("present", base + 3, None), ("wait", base + 4, None),
                ("masonFront", mason_base, None), ("masonGreet", mason_base + 1, None),
                ("masonBack", mason_base + 2, None), ("oscarFront", oscar_base, None),
                ("oscarGreet", oscar_base + 1, None), ("oscarBack", oscar_base + 2, None)]
    with TemporaryDirectory() as folder:
        temp = Path(folder)
        (temp / "data").mkdir()
        clips = compact_sheet(src, sheet, bindings, temp)
        assert clips["present"]["action"] == 0 and clips["wait"]["action"] == 1
        stem = clips["present"]["sheet"]
        (output / "Images").mkdir(parents=True, exist_ok=True)
        shutil.copyfile(temp / (stem + ".png"), output / "Images/SocialLeleSheet.png")
        data = json.loads((temp / "data" / (stem + ".json")).read_text(encoding="utf-8"))
        # Match the center of the first key's painted shadow to the world ground point.
        for key, ground in [("masonFront", (3, 62)), ("masonGreet", (-3, 62)), ("masonBack", (-4, 62)),
                            ("oscarFront", (1, 59)), ("oscarGreet", (1, 56)), ("oscarBack", (1, 57))]:
            data["grounds"][clips[key]["action"]] = ground
        (output / "SocialLeleAnimation.json").write_text(json.dumps(data, separators=(",", ":")) + "\n", encoding="utf-8")
        # NpcActor.initNpcActor starts ordinary Molele (96) at animation 0, direction 0.
        normal_sheet, normal_base = src.actions["96"]
        clips = compact_sheet(src, normal_sheet, [("normal", normal_base, None)], temp)
        stem = clips["normal"]["sheet"]
        shutil.copyfile(temp / (stem + ".png"), output / "Images/SocialMoleleSheet.png")
        shutil.copyfile(temp / "data" / (stem + ".json"), output / "SocialMoleleAnimation.json")

    # NpcPrompt uses this frame for Oscar during the original server's high-price offer.


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=ROOT / "assets/story")
    opts = parser.parse_args()
    with ZipFile(opts.ipa) as bundle:
        import_social(bundle, opts.out)
