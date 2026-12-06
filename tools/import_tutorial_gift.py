"""Export the iPad GiftLayer's shared present animation and Simplified Chinese labels."""
import argparse
import json
from pathlib import Path
import plistlib
from zipfile import ZipFile

from import_scenery.import_scenery import ROOT, Sources, compact_sheet, write_json


def export(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        source = Sources(archive)
        sheet, action = source.actions["18001"]
        compact_sheet(source, sheet, [("18001", action, None)], output, "TutorialGiftSheet")
        path = output / "TutorialGiftSheetMotion.json"
        animation = json.loads(path.read_text(encoding="utf-8"))
        strings = plistlib.loads(source.read("zh-Hans.lproj/Localizable.strings"))
        animation["messages"] = {key: strings[key] for key in ("GIFT_MESSAGE", "GIFT_MESSAGE_VIPGOLD")}
        write_json(path, animation)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets/ui/tutorial")
    args = parser.parse_args()
    export(args.ipa, args.output)
