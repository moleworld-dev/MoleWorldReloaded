"""Import the main manor's medal definitions from the original Chinese achievement table."""

import argparse
import json
from pathlib import Path
from zipfile import ZipFile

from import_story.table_reader import read_table


TYPES = {
    "req_level": 1, "req_gold": 2, "req_map": 4, "req_quest": 8,
    "total_online": 16, "continue_login": 32, "req_building": 64,
    "req_speedup": 128, "req_flowertypenum": 256, "req_harvest": 512,
    "req_game": 1024, "req_vip_level": 2048,
}


def convert(row):
    kind, = TYPES.keys() & row.keys()
    value = row[kind]
    pairs = [[int(n) for n in part.split("/")] for part in value.split(";")] if "/" in value else []
    if any(len(pair) != 2 or min(pair) <= 0 for pair in pairs):
        raise ValueError(f"Invalid requirement in medal {row['ID']}")
    return dict(id=int(row["ID"]), type=TYPES[kind], name=row["name"], description=row["description"],
                experience=int(row["rew_exp"]), gold=int(row["rew_gold"]), shells=int(row["rew_potato"]),
                threshold=0 if pairs else int(value), items=pairs)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        medals = sorted(map(convert, read_table(archive, "zh-Hans.lproj/115_0.dat")), key=lambda m: m["id"])
    if len({m["id"] for m in medals}) != len(medals):
        raise ValueError("Duplicate achievement ID")
    output = Path(__file__).resolve().parents[1] / "src/MoleWorld.Simulation/Data/ManorAchievements.json"
    output.write_text(json.dumps(medals, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
