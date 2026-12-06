"""Build offline colouring sheets from identifiable frames in the original IPA."""
import argparse
from pathlib import Path, PurePosixPath
import plistlib
import sys
import zipfile

from PIL import Image, ImageChops, ImageFilter, ImageOps

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture

FRAMES = (
    ("PaintingGameIcon", "buttonsiPad", "game_icon_6.png", False),
    ("PaintingTitle", "zh-Hans.lproj/buttons_localiPad", "game_name_6.png", False),
    ("PaintingVisitor", "hv_miniGameWRiPad", "boy1.png", True),
    ("PaintingBowl", "BugiPad", "huomian.png", True),
    ("PaintingCrate", "mineriPad", "minigame4_box.png", True),
    ("PaintingGirl", "hv_miniGameWRiPad", "girl1.png", True),
)


def outline(im):
    paper = Image.new("RGBA", (652, 480))
    scale = min(544 / im.width, 408 / im.height)
    im = im.resize((round(im.width * scale), round(im.height * scale)), Image.Resampling.LANCZOS)
    im = ImageOps.expand(im, 6, (255, 255, 255, 0))
    alpha = im.getchannel("A")
    # Retain the silhouette even where two sides have the same luminance.
    silhouette = ImageChops.subtract(alpha.filter(ImageFilter.MaxFilter(3)), alpha.filter(ImageFilter.MinFilter(3)))
    flat = Image.new("RGBA", im.size, "white")
    flat.alpha_composite(im)
    grey = flat.convert("L").filter(ImageFilter.GaussianBlur(.5))
    # Trace the darker side of a tonal boundary so a dark contour stays one line.
    local_contrast = ImageChops.subtract(grey.filter(ImageFilter.GaussianBlur(4.5)), grey)
    internal = local_contrast.point(lambda x: min(255, max(0, (x - 7) * 9)))
    edge = ImageChops.lighter(silhouette, internal)
    lines = Image.new("RGBA", im.size, (77, 65, 70, 0))
    lines.putalpha(edge)
    paper.alpha_composite(lines, ((paper.width - im.width) // 2, (paper.height - im.height) // 2))
    return paper


def generate(ipa):
    out = ROOT / "assets" / "painting"
    out.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(ipa) as package:
        atlases = {}
        for name, atlas, frame, redraw in FRAMES:
            if atlas not in atlases:
                prefix = PurePosixPath("Payload/MoleWorld.app") / atlas
                plist = plistlib.loads(package.read(str(prefix) + ".plist"))
                texture = prefix.parent / plist["metadata"]["textureFileName"]
                atlases[atlas] = plist["frames"], decode_texture(package.read(str(texture)))
            frames, sheet = atlases[atlas]
            source = atlas_frame(sheet, frames[frame])
            source = source.crop(source.getbbox())
            image = outline(source) if redraw else source
            image.save(out / (name + ".png"), optimize=True)
            if redraw:
                # The editor displays this colour swatch inside a 104 × 108 logical-pixel panel.
                scale = min(1, 104 / source.width, 108 / source.height)
                reference = source.resize((round(source.width * scale), round(source.height * scale)),
                                          Image.Resampling.LANCZOS)
                reference.save(out / (name + "Reference.png"), optimize=True)
            print(f"{name} <- {atlas}/{frame}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    generate(parser.parse_args().ipa)
