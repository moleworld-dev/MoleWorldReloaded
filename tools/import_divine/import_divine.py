"""Recreate DivineGame's iPad stage from the shipped layout and matched Chinese atlases."""
import argparse
import base64
import io
import plistlib
import subprocess
import sys
import zipfile
import zlib
from pathlib import Path

import imageio_ffmpeg
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def generate(ipa, out):
    out.mkdir(parents=True, exist_ok=True)
    art = {}
    with zipfile.ZipFile(ipa) as z:
        def read(path):
            return z.read("Payload/MoleWorld.app/" + path)

        for source, names in {
            "divineiPad": ["divine_magic","divine_fog","divine_kula1","divine_play","divine_play_free","divine_ticket","divine_click"],
            "buttonsiPad": ["storeback","game_icon_7"],
            "zh-Hans.lproj/buttons_localiPad": ["title_divine","divine_continue","divine_keep_all"],
            "uncompressUIiPhone-hd": ["divine_crystal1","divine_crystal2","divine_rotation"],
            "commonui": ["gold","xpicon","vipgold"],
        }.items():
            obj = plistlib.loads(read(source + ".plist"))
            texture = (Path(source).parent / obj["metadata"]["textureFileName"]).as_posix()
            sheet = decode_texture(read(texture))
            for name in names:
                art[name] = atlas_frame(sheet, obj["frames"][name + ".png"])
        # CCLayerGradient colors from -[DivineGame setBg], followed by the native iPad layout.
        scene = Image.new("RGBA", (1024,768))
        gradient = Image.new("RGB", (1,768))
        a, b = (32,22,98), (193,122,226)
        for y in range(768):
            color = tuple(round(c+(d-c)*y/767) for c,d in zip(a,b)) + (255,)
            gradient.putpixel((0,y), color[:3])
        gradient.save(out/"DivineSky.png")
        data = plistlib.loads(read("divineBkg@iPad.plist"))
        for node in sorted(data["children"], key=lambda n:n["posZ"]):
            key = Path(node["filename"]).stem
            if key not in art or key in ("divine_rotation","divine_crystal1","divine_fog"):
                continue
            im = art[key]
            size = (round(im.width * node["scaleX"]), round(im.height * node["scaleY"]))
            im = im.resize(size, Image.Resampling.LANCZOS)
            if node["flipX"]: im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            if node["flipY"]: im = im.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
            if node["rotation"]: im = im.rotate(-node["rotation"], Image.Resampling.BICUBIC)
            if node["opacity"] < 255:
                im.putalpha(im.getchannel("A").point(lambda x: round(x*node["opacity"]/255)))
            x = round(node["posX"] - node["anchorX"]*im.width)
            y = round(768 - node["posY"] - (1-node["anchorY"])*im.height)
            scene.alpha_composite(im, (x,y))
        # The iPad layout's foreground table is missing from this distribution. Use the
        # packaged full-width mist along the floor so the two offset strips have no exposed seams.
        fog = art["divine_fog"]
        scene.alpha_composite(fog, ((scene.width - fog.width)//2, scene.height-fog.height))
        scene.save(out/"DivineStage.png")
        for dest, src in {
            "DivineGameIcon":"game_icon_7","DivineCrystal":"divine_crystal1","DivineGlow":"divine_rotation",
            "DivineFinger":"divine_click","DivineStart":"divine_play","DivineFree":"divine_play_free",
            "DivineCoin":"gold","DivineXp":"xpicon","DivineShell":"vipgold","DivineTicket":"divine_ticket",
        }.items():
            art[src].save(out/(dest+".png"))
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(read("sound.plist"))}
        for sid in [37,119,120]:
            music = sid == 119
            name = "DivineMusic.ogg" if music else f"DivineSound{sid}.wav"
            codec = "libvorbis" if music else "pcm_s16le"
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),"-nostdin","-loglevel","error","-y","-i","pipe:0",
                            "-map_metadata","-1","-c:a",codec,str(out/name)],input=read(sounds[sid]),check=True)


def import_classic(ipa, out):
    """Import the 3.2.0 first-visit guide and the grouped background emitter."""
    base = "Payload/MoleWorld.app/"
    with zipfile.ZipFile(ipa) as z:
        if plistlib.loads(z.read(base + "Info.plist")).get("CFBundleVersion") != "3.2.0":
            raise ValueError("Use the 3.2.0 IPA for the classic presentation")
        for source, frames in {
            "divineiPad": {"divine_new_infomation": "DivineGuideBoard", "divine_info_back": "DivineMessageBoard",
                          "divine_play_back": "DivineCrystalBoard", "divine_kula1": "DivineKula",
                          "divine_button_back": "DivineActionBoard", "divine_close": "DivineClose",
                          "divine_fog": "DivineFloorFog", "divine_magic": "DivineMagic"},
            "uncompressUIiPhone-hd": {"divine_crystal2": "DivineCrystalCover"},
            "zh-Hans.lproj/buttons_localiPad": {
                "divine_new_content_left": "DivineGuideLeft",
                "divine_new_content_right": "DivineGuideRight",
                "divine_keep_all": "DivineKeepAll", "divine_keep_random": "DivineKeepRandom",
                "divine_continue": "DivineContinue", "divine_confirm": "DivineConfirm",
                "divine_info": "DivineInstructions", "divine_big_gift": "DivineGrandPrizeLabel",
            },
        }.items():
            index = plistlib.loads(z.read(base + source + ".plist"))
            texture = (Path(source).parent / index["metadata"]["textureFileName"]).as_posix()
            image = decode_texture(z.read(base + texture))
            for frame, identifier in frames.items():
                atlas_frame(image, index["frames"][frame + ".png"]).save(out / (identifier + ".png"))
        emitter = plistlib.loads(z.read(base + "divineStareEffect@iPad.plist"))
        raw = zlib.decompress(base64.b64decode(emitter.pop("textureImageData")), wbits=47)
        stars = Image.open(io.BytesIO(raw)).convert("RGBA")
        existing = Image.open(ROOT / "assets/ui/seabed/SeabedStars.png").convert("RGBA")
        if stars.size != existing.size or stars.tobytes() != existing.tobytes():
            raise ValueError("Unexpected texture for the classic star emitter")
        emitter["textureFileName"] = "SeabedStars.png"
        (out / "DivineStars.plist").write_bytes(plistlib.dumps(emitter))


if __name__ == "__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("ipa",type=Path)
    p.add_argument("--classic", action="store_true", help="import the 3.2.0 presentation from this IPA")
    args = p.parse_args()
    output = ROOT / "assets/divine"
    output.mkdir(parents=True, exist_ok=True)
    if args.classic:
        import_classic(args.ipa, output)
    else:
        generate(args.ipa, output)
