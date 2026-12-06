"""Import the original simplified-Chinese dialogue and quest tables into MoleWorld."""

import argparse
import json
from pathlib import Path
import plistlib
import subprocess
import sys
from zipfile import ZipFile
import imageio_ffmpeg

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from legacy_textures import decode_texture
from import_story.table_reader import APP_ROOT, read_table
from import_story.import_dialogue_art import import_dialogue_art


STORY_FILES = {
    "farm": "farmstory",
    "holiday": "farmstoryHV",
    "time": "timestory",
    "vip": "vipstory",
}
QUEST_FILES = {
    "farm": ("farmquest", "farmquest_description"),
    "holiday": ("farmquestHV", "farmquest_descriptionHV"),
    "daily": ("DailyQuest", "dailyquest_description"),
    "holidayDaily": ("DailyQuestHV", "dailyquest_descriptionHV"),
    "cafe": ("cafeQuestHV", "cafeQuest_descriptionHV"),
    "time": ("timequest", "timequest_description"),
    "holidayTime": ("timequestHV", "timequest_descriptionHV"),
    "vip": ("vipquest", "vipquest_description"),
}
CHARACTERS = {
    "abby": "艾比", "anzhuo": "安卓", "buduoduo": "布多多", "bulan": "布兰",
    "bushaoshao": "布少少", "doris": "朵粒", "jieke": "捷克", "kula": "库拉",
    "meisen": "梅森", "mole": "小摩尔", "mole2": "小摩尔", "molele": "摩乐乐",
    "molele1": "摩乐乐", "oscar": "奥斯卡", "osman": "奥斯曼", "puti": "菩提大伯",
    "shaizi": "骰子", "shala": "沙拉", "wensente": "文森特", "yali": "丫丽",
    "youna": "尤那", "momo": "么么公主",
}
# Misspellings in farmstory.plist. Keep the original keys in each step and only
# apply the aliases when resolving a display name or a character sprite.
ALIASES = {"mensen": "meisen", "buduoudo": "buduoduo", "buduouo": "buduoduo", "布多多": "buduoduo"}


def read_chapters(archive: ZipFile) -> list[dict]:
    chapters = []
    for series, file in STORY_FILES.items():
        rows = plistlib.loads(archive.read(f"{APP_ROOT}zh-Hans.lproj/{file}.plist"))
        sections = {}
        for row in rows:
            chapter_id = int(row["ID"])
            steps = sections.setdefault(chapter_id, [])
            speaker, expression, line = row["content"].split("/", 2)
            # StorySectionData.addStep: appends in source order (0x113880).
            # Sections 51 and 53 have gaps in their authored step numbers.
            step = {
                "sourceStep": int(row["step"]), "speaker": speaker, "expression": expression, "text": line,
                "cast": row["npc"].split(";"), "theme": int(row["theme"]),
            }
            if row.get("music"):
                step["music"] = row["music"]
            steps.append(step)
            if len(steps) == 1:
                chapter = {"series": series, "id": chapter_id, "steps": steps}
                if "level" in row:
                    chapter["level"] = int(row["level"])
                chapters.append(chapter)
    return chapters


def read_quests(archive: ZipFile) -> list[dict]:
    quests = []
    for series, (config, localized) in QUEST_FILES.items():
        rows = read_table(archive, config + ".dat")
        descriptions = {
            row["ID"]: row for row in read_table(archive, "zh-Hans.lproj/" + localized + ".dat")
        }
        for row in rows:
            text = descriptions[row["ID"]]
            quest = {
                "series": series, "id": int(row["ID"]), "title": text.get("title", ""),
                "speaker": row.get("npc", ""), "offer": text.get("take_content", ""),
                "hint": text.get("take_tips", ""), "progressHint": text.get("do_tips", ""),
                "completion": text.get("fin_content", ""),
                "rules": {k: v for k, v in row.items() if k not in ("ID", "npc")},
            }
            quests.append(quest)
    return quests


def import_journal(archive: ZipFile, output: Path, manor_backgrounds: ZipFile | None = None) -> None:
    chapters = read_chapters(archive)
    quests = read_quests(archive)
    steps = [step for chapter in chapters for step in chapter["steps"]]
    speakers = {key for step in steps for key in [step["speaker"], *step["cast"]]}
    speakers.update(quest["speaker"] for quest in quests if quest["speaker"])
    output.mkdir(parents=True, exist_ok=True)
    image_directory = output / "Images"
    image_directory.mkdir(exist_ok=True)
    import_dialogue_art(archive,image_directory)
    characters = {}
    for key in sorted(speakers):
        canonical = ALIASES.get(key, key)
        if canonical not in CHARACTERS:
            raise ValueError(f"Missing Chinese speaker name for {canonical}")
        original = APP_ROOT + canonical + "iPhone-hd.png"
        picture = ""
        if original in archive.NameToInfo:
            picture = "StoryFace_" + canonical
            if key == canonical:
                decode_texture(archive.read(original)).save(image_directory / (picture + ".png"))
        characters[key] = {"name": CHARACTERS[canonical], "portrait": picture}

    manor_themes = {step["theme"] for chapter in chapters if chapter["series"] == "farm"
                    for step in chapter["steps"]}
    for theme in sorted({step["theme"] for step in steps}):
        name = f"{APP_ROOT}story{theme}iPhone-hd.png"
        source = archive.read(name)
        if source[12:16] != b"IHDR":
            raise ValueError(f"Unexpected original story background format in theme {theme}")
        destination = image_directory / f"StoryTheme_{theme}.png"
        if manor_backgrounds is not None and theme in manor_themes:
            # The earlier iPad backgrounds retain the full colors in standard iOS CgBI textures.
            image = decode_texture(manor_backgrounds.read(name))
            if image.size != decode_texture(source).size:
                raise ValueError(f"Incompatible manor story background size in theme {theme}")
            image.save(destination)
        else:
            destination.write_bytes(source)

    audio = output / "Music"
    audio.mkdir(parents=True, exist_ok=True)
    for key in ("STORY_001", "STORY_002"):
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y", "-i", "pipe:0",
                        "-c:a", "libvorbis", "-q:a", "5", str(audio / (key + ".ogg"))],
                       input=archive.read(APP_ROOT + key + ".mp3"), check=True)
    journal = {"format": 1, "characters": characters, "chapters": chapters, "quests": quests}
    (output / "Journal.json").write_text(
        json.dumps(journal, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8"
    )
    print(f"{len(chapters)} chapters, {len(steps)} steps, {len(quests)} quests")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--manor-background-ipa", type=Path,
                        help="Earlier IPA with full-color backgrounds for the manor campaign (5.0.0).")
    parser.add_argument("--out", type=Path, default=Path(__file__).resolve().parents[2] / "assets/story")
    options = parser.parse_args()
    with ZipFile(options.ipa) as bundle:
        if options.manor_background_ipa is None:
            import_journal(bundle, options.out)
        else:
            with ZipFile(options.manor_background_ipa) as backgrounds:
                import_journal(bundle, options.out, backgrounds)
