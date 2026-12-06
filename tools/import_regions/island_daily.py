"""Import the 15 commissions read from DailyQuestHV by NewSceneData."""
from import_story.table_reader import read_table


def daily_jobs(archive):
    descriptions = {int(row["ID"]): row for row in read_table(archive, "zh-Hans.lproj/dailyquest_descriptionHV.dat")}
    result = []
    for row in read_table(archive, "DailyQuestHV.dat"):
        ident = int(row["ID"])
        key = next(k for k in row if k.startswith("req_"))
        targets, amount = row[key].split("/")
        text = descriptions[ident]
        result.append(dict(id=ident, kind=key[4:], targets=[int(k) for k in targets.split(";")], count=int(amount),
                           level=int(row["take_level"]), xp=int(row.get("rew_exp", 0)), gold=int(row.get("rew_potato", 0)),
                           title=text["title"], offer=text["take_content"], tip=text["take_tips"], complete=text["fin_content"]))
    return result
