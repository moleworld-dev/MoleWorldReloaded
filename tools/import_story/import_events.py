"""Import the two retail event chains loaded by GameData.loadTimeQuest/loadVipQuest."""
import argparse
import json
from pathlib import Path
from zipfile import ZipFile

from table_reader import read_table


def export(ipa):
    events = {}
    with ZipFile(ipa) as archive:
        for series, table in (("whale", "timequest.dat"), ("club", "vipquest.dat")):
            level = 1
            tasks = []
            for row in read_table(archive, table):
                level = int(row.get("take_level", level))
                (action, value), = [(k[4:], v) for k, v in row.items() if k.startswith("req_")]
                entity, amount = map(int, value.split("/"))
                tasks.append(dict(id=int(row["ID"]), level=level, action=action, entity=entity,
                                  amount=amount, xp=int(row.get("rew_exp", 0)), shells=int(row.get("rew_potato", 0))))
            assert [r["id"] for r in tasks] == list(range(1, len(tasks) + 1))
            events[series] = tasks
    path = Path(__file__).resolve().parents[2] / "src/MoleWorld.Simulation/Data/ManorEvents.json"
    path.write_text(json.dumps(events, indent=2) + "\n", encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
