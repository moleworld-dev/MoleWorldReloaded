"""Export independently drawable iPad candy-house controls, shelves and affordances."""
import argparse
import hashlib
import json
import plistlib
import subprocess
from pathlib import Path
from zipfile import ZipFile

import imageio_ffmpeg
from PIL import Image
from legacy_textures import atlas_frame, decode_texture
from import_story.table_reader import read_table

ROOT = Path(__file__).resolve().parents[1]
PREFIX = "Payload/MoleWorld.app/"

# Resource IDs are also the exported filenames. Coordinates in CandyLayout use
# screen pixels measured from the upper-left; anchors there follow the same axes.
FRAMES = {
    "buttonsiPad": {
        **{f"candy_machine_bar{i}": f"CandyMachineBar{i}" for i in range(1, 5)},
        **{f"candy_machine_fruit{i}": f"CandyMachineFruit{i}" for i in range(1, 4)},
        "candy_machine_part1": "CandyMachinePart1", "candy_machine_part2": "CandyMachinePart2",
        "candy_machine_cover": "CandyMachineCover", "candy_machine_handleStop": "CandyHandleStop",
        "candy_machine_handleStart": "CandyHandleStart", "candy_cancel1": "CandyCancel1",
        "candy_cancel2": "CandyCancel2", "candy_basket1": "CandyBasketFront", "storeback": "CandyStoreBack"
    },
    "ShareUIAddtion": {
        "candy_infoboard": "CandyInfoBoard", "candy_chestback": "CandyChestBack",
        "candy_chest": "CandyChest", "candy_clapboard": "CandyClapboard",
        "candy_nameback": "CandyNameBack", "multiply": "CandyShelfMultiply",
    },
    "commonui": {"arrowdown": "CandyGuideArrow"},
    "zh-Hans.lproj/buttons_localiPad": {"title_candyhouse": "CandyTitle"},
    "cropsuiiPhone-hd": {str(i): f"CandyFruit{i}" for i in range(1101, 1107)},
    "store1iPad": {hashlib.md5(f"{i}_c".encode("ascii")).hexdigest(): f"CandySweet{i}" for i in range(1201, 1209)},
}


def export(ipa):
    output = ROOT / "assets/orchard"
    output.mkdir(exist_ok=True)
    with ZipFile(ipa) as z:
        rules = []
        for row in read_table(z, "140_0.dat"):
            low, high = map(int, row["score_range"].split("-"))
            rules.append([low, high, [[int(row[f"candy_id_{i}"]), int(row.get(f"candy_pro_{i}", 0))]
                         for i in range(1, int(row["candy_count"]) + 1)]])
        rules_file = ROOT / "src/MoleWorld.Simulation/Data/CandyRecipes.json"
        old_rules = json.loads(rules_file.read_bytes()) if rules_file.exists() else None
        if rules != old_rules:
            rules_file.write_text(json.dumps(rules, separators=(",", ":")) + "\n", encoding="utf8")

        layout = plistlib.loads(z.read(PREFIX + "candyBkg.plist"))
        scene_nodes = sorted(layout["children"], key=lambda node: node["posZ"])
        original_frames = {}
        frame_ids = {}
        for atlas, frames in FRAMES.items():
            data = plistlib.loads(z.read(PREFIX + atlas + ".plist"))
            texture = Path(atlas).parent / data["metadata"]["textureFileName"]
            sheet = decode_texture(z.read(PREFIX + texture.as_posix()))
            names = set(frames)
            if atlas == "buttonsiPad":
                names.update(Path(node["filename"]).stem for node in scene_nodes)
            for name in sorted(names):
                sprite = atlas_frame(sheet, data["frames"][name + ".png"])
                original_frames[name] = sprite
                if resource := frames.get(name):
                    sprite.save(output / (resource + ".png"), optimize=True)
                    frame_ids[name] = resource

        base = Image.new("RGBA", (1024, 768))
        nodes = []
        for node in scene_nodes:
            name = Path(node["filename"]).stem
            x, y = node["posX"], 768 - node["posY"]
            ax, ay = node["anchorX"], 1 - node["anchorY"]
            # Retail initCandyhousBkg queries "flip", unlike the editor's "flipX".
            flip = bool(node.get("flip", False))
            z_order = int(node["posZ"]) + 100
            baked = z_order <= 6
            if baked:
                sprite = original_frames[name]
                if flip:
                    sprite = sprite.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
                base.alpha_composite(sprite, (round(x - sprite.width * ax), round(y - sprite.height * ay)))
            nodes.append(dict(source=name, id=None if baked else frame_ids[name], x=x, y=y,
                              anchorX=ax, anchorY=ay, z=8 if name.startswith(("candy_cancel","candy_machine_handle")) else z_order,
                              tag=int(node.get("tag", 0)), flipX=flip, baked=baked))
        base.save(output / "CandyKitchen.png", optimize=True)

        # ResourceManager resolves the full-size sprite sheet for the original
        # 24 × 24 iPad label. Font 2 has no separately named iPad bitmap in this IPA.
        font_info = plistlib.loads(z.read(PREFIX + "fontiPad.plist"))
        digits = decode_texture(z.read(PREFIX + "font_2iPhone-hd.png"))
        assert digits.size == (10 * font_info["font2_width"], font_info["font2_height"])
        digits.save(output / "CandyShelfDigits.png", optimize=True)
        strings = plistlib.loads(z.read(PREFIX + "zh-Hans.lproj/Localizable.strings"))
        data = dict(size=[1024, 768], nodes=nodes, strings={k: v for k, v in strings.items() if k.startswith("CANDY_")})
        (output / "CandyLayout.json").write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf8")

        sounds = plistlib.loads(z.read(PREFIX + "sound.plist"))
        filename = next(row["Name"] for row in sounds if int(row["ID"]) == 124)
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                        "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le", str(output / "CandyCompose.wav")],
                       input=z.read(PREFIX + filename), check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa")
    export(parser.parse_args().ipa)
