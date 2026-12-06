"""Restore the engineering house's 打木桩 game (Objective-C class Plow)."""
import argparse
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "import_bugs"))
from import_bugs import import_game
sys.path.insert(0, str(ROOT / "tools" / "import_mining"))
from board_digits import add_counters

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    import_game(args.ipa, ROOT / "assets" / "plow", "plowiPad", "plow",
                [89, 90, 91], 4, "plow_backgroundiPad.png")
    add_counters(args.ipa, ROOT / "assets" / "plow", "plow")
