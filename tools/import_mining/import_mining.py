"""Extract MinerGame's original mine, mineral, tool and sound assets."""
import argparse
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "import_bugs"))
from import_bugs import import_game
from board_digits import add_counters

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    import_game(args.ipa, ROOT / "assets" / "mining", "mineriPad", "mining",
                [85, 86, 87], 3, "minigame4_backiPad.png")
    add_counters(args.ipa, ROOT / "assets" / "mining", "mining")
