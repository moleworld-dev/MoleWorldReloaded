"""Read the texture variants used in the MoleWorld 5.5.0 IPA into straight-alpha RGBA."""

import io
import re
import struct
import zlib

from PIL import Image


def _chunk(kind, payload):
    return (struct.pack(">I", len(payload)) + kind + payload
            + struct.pack(">I", zlib.crc32(kind + payload)))


def _cgbi(data):
    # Let libpng/Pillow undo the scanline filters and any Adam7 interlacing.
    offset = 8
    header = None
    pixels = bytearray()
    while offset + 12 <= len(data):
        size, kind = struct.unpack_from(">I4s", data, offset)
        payload = data[offset + 8:offset + 8 + size]
        if kind == b"IHDR":
            header = payload
        elif kind == b"IDAT":
            pixels.extend(payload)
        offset += size + 12
    if header is None or header[8:10] != bytes((8, 6)):
        raise ValueError("Unsupported CgBI PNG header")
    raw = zlib.decompress(pixels, -15)
    png = data[:8] + _chunk(b"IHDR", header) + _chunk(b"IDAT", zlib.compress(raw, 1)) + _chunk(b"IEND", b"")
    with Image.open(io.BytesIO(png)) as image:
        b, g, r, a = image.split()
        return Image.merge("RGBa", (r, g, b, a)).convert("RGBA")


def decode_texture(data):
    if data[:4] == b"CCZ!":
        method, version, _, size = struct.unpack_from(">HHII", data, 4)
        if method != 0 or version > 2:
            raise ValueError("Unsupported CCZ container")
        data = zlib.decompress(data[16:])
        if len(data) != size:
            raise ValueError("CCZ length mismatch")
    if data[44:48] == b"PVR!":
        offset, height, width, _, flags = struct.unpack_from("<5I", data)
        fmt = flags & 255
        if fmt == 0x10:  # RGBA4444 stored as little-endian 16-bit words
            body = data[offset:offset + width * height * 2]
            lo = Image.frombytes("L", (width, height), body[::2])
            hi = Image.frombytes("L", (width, height), body[1::2])
            high = [(i >> 4) * 17 for i in range(256)]
            low = [(i & 15) * 17 for i in range(256)]
            return Image.merge("RGBa", (hi.point(high), hi.point(low), lo.point(high), lo.point(low))).convert("RGBA")
        if fmt == 0x12:
            return Image.frombytes("RGBa", (width, height), data[offset:offset + width * height * 4]).convert("RGBA")
        raise ValueError(f"Unsupported PVR pixel format 0x{fmt:02x}")
    if data[12:16] == b"CgBI":
        return _cgbi(data)
    with Image.open(io.BytesIO(data)) as image:
        return image.convert("RGBA")


def _numbers(value):
    return [int(float(s)) for s in re.findall(r"-?\d+(?:\.\d+)?", value)]


def atlas_frame(sheet, entry, *, trimmed=False):
    x, y, width, height = _numbers(entry["frame"])
    rotated = bool(entry.get("rotated", False))
    region = sheet.crop((x, y, x + (height if rotated else width), y + (width if rotated else height)))
    if rotated:
        region = region.transpose(Image.Transpose.ROTATE_90)
    if trimmed:
        return region
    canvas = Image.new("RGBA", _numbers(entry["sourceSize"]))
    left, top, _, _ = _numbers(entry["sourceColorRect"])
    canvas.paste(region, (left, top))
    return canvas
