"""Import the Simplified Chinese text used by the retail recruitment and staffing prompts."""
import argparse
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from wind_strings import write_strings

KEYS = ("USE_VIPGOLD_TITLE", "USE_VIPGOLD_BUY", "NO_VIPGOLD_TITLE", "NO_VIPGOLD_MESSAGE",
        "EXCEED_MAX_WORKERS", "EXCEED_MAX_WORKERS_MESSAGE", "NOT_ENOUGH_MOLE_TITLE", "NOT_ENOUGH_MOLE_MESSAGE")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=ROOT / "assets/ui/residents")
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        text = plistlib.loads(archive.read("Payload/MoleWorld.app/zh-Hans.lproj/Localizable.strings"))
    args.out.mkdir(parents=True, exist_ok=True)
    write_strings(args.out / "ResidentMessages.txt", {key: text[key] for key in KEYS})
