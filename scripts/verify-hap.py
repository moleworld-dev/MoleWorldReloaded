"""Compare a MoleWorld ARM64 HAP with the DevEco project used to assemble it."""

import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import struct
import zipfile
import zlib


def check(condition, message):
    if not condition:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def native_sections(data):
    check(data[:6] == b'\x7fELF\x02\x01' and struct.unpack_from('<H', data, 18)[0] == 183,
          'Expected a little-endian AArch64 ELF64 library')
    table = struct.unpack_from('<Q', data, 40)[0]
    stride, count, string_index = struct.unpack_from('<HHH', data, 58)
    names = struct.unpack_from('<Q', data, table + stride * string_index + 24)[0]
    sections = {}
    for i in range(count):
        name, kind, flags, _, offset, size = struct.unpack_from('<IIQQQQ', data, table + stride * i)
        if flags & 2 and kind != 8:  # Allocated sections with file contents.
            label = data[names + name:data.index(b'\x00', names + name)].decode()
            sections[label] = sha(data[offset:offset + size])
    check('.text' in sections or '.rodata' in sections, 'Missing native code or data section')
    return sections


def verify(hap, project):
    with zipfile.ZipFile(hap) as app, zipfile.ZipFile(project) as src:
        check(app.testzip() is None, 'HAP ZIP checksum mismatch')
        manifest = json.loads(app.read('module.json'))
        module = manifest['module']
        check(manifest['app']['bundleName'] == 'org.moleworld.manor' and
              module['mainElement'] == 'EntryAbility' and module['type'] == 'entry', 'Wrong HAP entry')
        check(json.loads(app.read('resources/base/profile/main_pages.json'))['src'] == ['pages/Index'],
              'Unexpected startup page')
        abc = app.read('ets/modules.abc')
        check(abc[:8] == b'PANDA\0\0\0' and len(abc) == struct.unpack_from('<I', abc, 16)[0] and
              zlib.adler32(abc[12:]) == struct.unpack_from('<I', abc, 8)[0], 'Invalid Ark bytecode')
        for identifier in (b'EntryAbility', b'pages/Index', b'WindSession', b'WindSurface'):
            check(identifier in abc, 'Missing bytecode entry ' + identifier.decode())
        assets = {}
        native = {}
        for item in src.namelist():
            name = item.removeprefix('entry/src/main/')
            if name.startswith('resources/resfile/wind-assets/') and not name.endswith('/'):
                actual = app.read(name)
                check(actual == src.read(item), 'Changed packaged asset ' + name)
                assets[PurePosixPath(name).name] = sha(actual)
            if item.startswith('entry/libs/arm64-v8a/') and not item.endswith('/'):
                library = item.removeprefix('entry/')
                data = app.read(library)
                sections = native_sections(data)
                check(sections == native_sections(src.read(item)), 'Changed native library ' + library)
                native[PurePosixPath(library).name] = sha(data)
        bridge = app.read('libs/arm64-v8a/libentry.so')
        native_sections(bridge)
        check(b'napi_module_register\0' in bridge and b'wind_oh_initialize\0' in bridge,
              'Missing N-API registration or NativeAOT initialization')
        check('mole.catalog' in assets and 'libgame.so' in native, 'Project is missing game content')
        native['libentry.so'] = sha(bridge)
        return {'file': hap.name, 'sha256': sha(hap.read_bytes()), 'bytes': hap.stat().st_size,
                'devEcoProject': project.name, 'projectSha256': sha(project.read_bytes()),
                'compileSdk': manifest['app']['compileSdkVersion'], 'minApi': manifest['app']['minAPIVersion'],
                'targetApi': manifest['app']['targetAPIVersion'], 'arkBytecodeSha256': sha(abc),
                'arkBytecodeBytes': len(abc), 'nativeLibraries': native, 'assets': assets}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('hap', type=Path)
    parser.add_argument('project', type=Path)
    print(json.dumps(verify(**vars(parser.parse_args())), indent=2))
