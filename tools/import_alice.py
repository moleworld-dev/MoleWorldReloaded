"""Read the three Alice tables from MoleWorld and normalize the board positions."""

import argparse
import json
from pathlib import Path
from zipfile import ZipFile

from import_story.table_reader import read_plist


# Activity_Alice_MainLayer.initLayer uses 51 pairs of normalized coordinates
# at 0xB3CAA4. All 102 values are multiples of one percent, origin at bottom left.
BOARD_PERCENT = [
    52, 66,  49, 62,  45, 60,  48, 58,  51, 56,  55, 54,  52, 51,  49, 48,  45, 51,
    41, 53,  38, 55,  35, 53,  32, 51,  35, 48,  38, 46,  35, 44,  31, 42,  28, 44,
    25, 46,  21, 44,  18, 42,  21, 39,  24, 37,  22, 35,  18, 32,  21, 31,  24, 28,
    28, 26,  31, 23,  34, 25,  37, 28,  35, 30,  38, 32,  41, 35,  44, 32,  47, 30,
    51, 28,  55, 30,  58, 33,  54, 35,  51, 37,  55, 39,  58, 42,  62, 39,  65, 42,
    68, 44,  65, 46,  69, 49,  71, 51,  69, 53,  65, 55,
]


def import_tables(archive):
    def rows(index, count):
        table = read_plist(archive, f"370_{index}.dat")
        if [int(row["id"]) for row in table] != list(range(1, count + 1)):
            raise ValueError(f"Unexpected ordering in 370_{index}.dat")
        return table

    def offers(index, count):
        return [[int(r[k]) for k in ("objectid", "number", "cost")] for r in rows(index, count)]

    return {
        "route": list(zip(BOARD_PERCENT[::2], BOARD_PERCENT[1::2])),
        "rewards": offers(0, 8),
        "treasures": [[list(map(int, item.split("/"))) for item in row["number"].split(";")]
                      for row in rows(1, 30)],
        "recycle": offers(2, 6),
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        data = import_tables(archive)
    destination = Path(__file__).resolve().parents[1] / "src/MoleWorld.Simulation/Data/Alice.json"
    destination.write_text(json.dumps(data, separators=(",", ":")) + "\n", encoding="utf-8")
    print({key: len(value) for key, value in data.items()})
