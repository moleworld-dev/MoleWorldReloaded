"""NewSceneAchievementData.initWithDict: (0x3343A0) and the localized Golden Island medals."""
from import_story.table_reader import read_table


def island_achievements(archive):
    flags = {"enter_island": 1, "restaurant_level": 2, "map": 4, "build": 16,
             "build_shop": 32, "own": 64, "own_shop": 128, "upgrade_shop": 256,
             "harvest": 2048, "vip_level": 4096}
    result = []
    for row in read_table(archive, "zh-Hans.lproj/200_0.dat"):
        ident = int(row["ID"])
        if ident == 1:
            # The first record omits req_enter_island. The constructor explicitly checks its ID.
            kind, value = "enter_island", "1"
        else:
            key, = (key for key in row if key.startswith("req_"))
            kind, value = key[4:], row[key]
        if "/" in value:
            targets, amounts = zip(*(map(int, part.split("/")) for part in value.split(";")))
        else:
            targets, amounts = [], [int(value)]
        result.append(dict(id=ident, name=row["name"], description=row["description"], type=flags[kind],
                           targets=list(targets), amounts=list(amounts), xp=int(row["rew_exp"]),
                           gold=int(row["rew_gold"]), shells=int(row["rew_potato"]),
                           popularity=int(row["rew_buildvalue"])))
    if [row["id"] for row in result] != list(range(1, 30)):
        raise ValueError("Expected the 29 ordered Golden Island medals")
    return result
