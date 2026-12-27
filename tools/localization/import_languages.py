"""Rebuild the two additional offline language packs from the iOS 5.5.0 archive."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import plistlib
import re
import sys
from zipfile import ZipFile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from import_story.table_reader import APP_ROOT, read_plist, read_table
from wind_strings import write_strings
from localization.art import ASSETS, export_art

ROOT = ASSETS.parent
HAN = re.compile(r"[\u3400-\u9fff]")
STORIES = {"farm": "farmstory", "holiday": "farmstoryHV", "time": "timestory", "vip": "vipstory"}
QUESTS = {"farm": "farmquest_description", "holiday": "farmquest_descriptionHV",
          "daily": "dailyquest_description", "holidayDaily": "dailyquest_descriptionHV",
          "cafe": "cafeQuest_descriptionHV", "time": "timequest_description",
          "holidayTime": "timequest_descriptionHV", "vip": "vipquest_description"}


def text_values(obj):
    if isinstance(obj, dict):
        for value in obj.values():
            yield from text_values(value)
    elif isinstance(obj, list):
        for value in obj:
            yield from text_values(value)
    elif isinstance(obj, str) and HAN.search(obj):
        yield obj


def inventory(entries):
    words = set()
    for path in [*(ROOT / "src/MoleWorld.Simulation/Data").glob("*.json"),
                 *(ASSETS / e["source"] for e in entries if e["type"] == "wind.binary")]:
        if path.suffix == ".json":
            words.update(text_values(json.loads(path.read_bytes())))
    for e in entries:
        if e["type"] == "wind.localization":
            words.update(parse_table(ASSETS / e["source"]).values())
    return {s.strip() for s in words if HAN.search(s)}


def parse_table(path):
    blocks = re.split(r"(?m)^\[([^\n]+)\]\n", path.read_text(encoding="utf8"))
    return dict(zip(blocks[1::2], (s.rstrip("\n") for s in blocks[2::2])))


def retail(ipa, culture):
    prefix = culture + ".lproj/"
    strings = plistlib.loads(ipa.read(APP_ROOT + prefix + "Localizable.strings"))
    stories, tables = {}, {}
    for series, filename in STORIES.items():
        rows = plistlib.loads(ipa.read(APP_ROOT + prefix + filename + ".plist"))
        stories[series] = {(int(r["ID"]), int(r["step"])): r.get("content", "").split("/", 2)[-1] for r in rows}
    for filename in [*QUESTS.values(), "property_description", "property_descriptionHV", "115_0", "200_0", "116_0", "260_0"]:
        rows = read_table(ipa, prefix + filename + ".dat")
        tables[filename] = {r["ID"]: r for r in rows}
    # Only pack names are used. The retail descriptions advertise a cash purchase.
    tables["100_0"] = {key: {"name": row["name"]} for key, row in read_plist(ipa, prefix + "100_0.dat").items()}
    return strings, stories, tables


def aligned(source, target, culture):
    choices = defaultdict(Counter)
    def add(a, b):
        if isinstance(a, str) and HAN.search(a) and usable(b, culture):
            choices[a.strip()][b.strip()] += 1
    for k, a in source[0].items():
        add(a, target[0].get(k))
    for series, rows in source[1].items():
        for k, a in rows.items():
            add(a, target[1][series].get(k))
    for table, rows in source[2].items():
        for k, row in rows.items():
            other = target[2][table].get(k, {})
            for field, value in row.items():
                add(value, other.get(field))
    return {k: counts.most_common(1)[0][0] for k, counts in choices.items()}


def usable(text, culture):
    return isinstance(text, str) and text.strip() and (culture != "en" or not HAN.search(text))


def translate_journal(target, culture, translate):
    journal = json.loads((ASSETS / "story/Journal.json").read_bytes())
    for person in journal["characters"].values():
        person["name"] = translate(person["name"])
    for chapter in journal["chapters"]:
        for row in chapter["steps"]:
            text = target[1][chapter["series"]].get((chapter["id"], row["sourceStep"]))
            row["text"] = text if usable(text, culture) else translate(row["text"])
    fields = dict(title="title", offer="take_content", hint="take_tips", progressHint="do_tips", completion="fin_content")
    for quest in journal["quests"]:
        row = target[2][QUESTS[quest["series"]]].get(str(quest["id"]), {})
        for field, original in fields.items():
            value = row.get(original)
            quest[field] = value if usable(value, culture) else translate(quest[field])
    return journal


def write_pack(ipa, entries, words, source, culture, art):
    dest = ASSETS / "localization" / culture
    dest.mkdir(parents=True, exist_ok=True)
    target = retail(ipa, culture)
    translations = aligned(source, target, culture)
    supplement = json.loads((HERE / "english.json").read_bytes())
    formats = json.loads((HERE / "formats.json").read_bytes())
    words = words | translations.keys() | supplement.keys()
    if culture == "en":
        translations.update(supplement)
    else:
        from opencc import OpenCC
        converter = OpenCC("s2t")
        for word in words - translations.keys():
            translations[word] = converter.convert(word)
    def translate(text):
        if not HAN.search(text):
            return text
        return translations[text.strip()]
    if art:
        export_art(ipa, entries, culture, dest)
    journal = translate_journal(target, culture, translate)
    (dest / "StoryJournal.json").write_text(json.dumps(journal, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf8")
    def label(key, value):
        original = target[0].get(key)
        result = original if usable(original, culture) and value == source[0].get(key) else translate(value)
        # Some retail revisions shortened a prompt and removed one of its arguments.
        if sorted(re.findall(r"%[@diuf]", value)) != sorted(re.findall(r"%[@diuf]", result)):
            result = supplement.get(value, result) if culture == "en" else converter.convert(value)
        if sorted(re.findall(r"%[@diuf]", value)) != sorted(re.findall(r"%[@diuf]", result)):
            raise ValueError(f"Changed format arguments in {culture}: {key}, {value!r}, {result!r}")
        return result

    for entry in entries:
        if entry["type"] == "wind.localization":
            result = {k: label(k, v) for k, v in parse_table(ASSETS / entry["source"]).items()}
            write_strings(dest / (entry["id"] + ".txt"), result)
        elif entry["type"] == "wind.binary" and entry["source"].endswith(".json"):
            # These tables are formatted before drawing, sometimes with several
            # different arguments. Keep their keys, atlas geometry and game IDs intact.
            data = json.loads((ASSETS / entry["source"]).read_bytes())
            changed = False
            for field in ("strings", "messages", "locks", "labels"):
                values = data.get(field) if isinstance(data, dict) else None
                if isinstance(values, dict):
                    for key, value in values.items():
                        if isinstance(value, str) and HAN.search(value):
                            values[key] = label(key, value)
                            changed = True
            if changed:
                (dest / (entry["id"] + ".json")).write_text(
                    json.dumps(data, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf8")
    # Preserve multiline keys using the same escaping as the presentation layer.
    labels = {s.replace("\\", "\\\\").replace("\n", "\\n"): translate(s) for s in sorted(words)}
    for template, english in formats.items():
        if sorted(re.findall(r"\{\d+[^}]*\}", template)) != sorted(re.findall(r"\{\d+[^}]*\}", english)):
            raise ValueError(f"Mismatched format arguments: {template}")
        labels[template.replace("\n", "\\n")] = english if culture == "en" else converter.convert(template)
    write_strings(dest / "Language.txt", labels)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--text-only", action="store_true")
    args = parser.parse_args()
    entries = [e for e in json.loads((ASSETS / "main.pack.json").read_bytes())["resources"] if e["group"] != "localization"]
    words = inventory(entries)
    with ZipFile(args.ipa) as ipa:
        source = retail(ipa, "zh-Hans")
        for culture in ("en", "zh-Hant"):
            write_pack(ipa, entries, words, source, culture, not args.text_only)


if __name__ == "__main__":
    main()
