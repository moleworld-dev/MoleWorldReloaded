"""Import the retail iPad store motion overrides (requires Unicorn)."""
import argparse
from collections import defaultdict
import json
from pathlib import Path
import struct
from zipfile import ZipFile

from unicorn import UC_ARCH_ARM, UC_HOOK_CODE, UC_MODE_THUMB, Uc
from unicorn.arm_const import (UC_ARM_REG_C1_C0_2, UC_ARM_REG_FPEXC, UC_ARM_REG_LR,
                              UC_ARM_REG_PC, UC_ARM_REG_R0, UC_ARM_REG_R1,
                              UC_ARM_REG_R2, UC_ARM_REG_R3, UC_ARM_REG_SP)
from import_scenery import ROOT, Sources, compact_sheet, write_json

REGISTERS = UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_R3
FILE_BASE = 0x4000
HEAP = 0x01000000
RETURN = 0x02000000
MESSAGE = 0x885150
MESSAGE_STRUCT = 0x885180
SPRITE_ADJUST = 0x3BC5B8
ACTOR_ADJUST = 0xF7B90
TOUCHING_ANIMATION = 0x479FC
PRINCESS_VILLA = 6009  # StableAnimation.addAnimation attaches NPC 94 instead of a placed ASprite.
# The explicit iPad X displacements in StableAnimation.playASpriteAnimation (0xF8ACC).
ACTOR_X = {14129: 25, 14131: 25, 14141: 25, 14266: -35, 14272: -14, 14290: -60,
           14909: 12, 14910: -20, 14911: -20, 14936: 30, 16007: -24, 16118: -12,
           16121: -12, 16158: 30, 22022: -40, 22023: -40, 30102: 16,
           30103: 20, 30104: -16, 33002: -10}


def unpack(fmt, value):
    return struct.unpack(fmt, struct.pack('<I', value))[0]


class LayoutProbe:
    def __init__(self, binary):
        self.binary = binary
        self.cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB)
        self.cpu.mem_map(FILE_BASE, (len(binary) + 4095) & ~4095)
        self.cpu.mem_write(FILE_BASE, binary)
        self.cpu.mem_map(HEAP, 0x10000)
        self.cpu.mem_map(RETURN, 0x10000)
        # Bind the absent CoreGraphics export to a two-float zero in the scratch page.
        self.cpu.mem_write(0x9C804C, struct.pack('<I', HEAP + 64))
        self.cpu.reg_write(UC_ARM_REG_C1_C0_2, 0xF00000)
        self.cpu.reg_write(UC_ARM_REG_FPEXC, 0x40000000)
        for address in (MESSAGE, MESSAGE_STRUCT, RETURN):
            self.cpu.hook_add(UC_HOOK_CODE, self.dispatch, begin=address, end=address)

    def selector(self, address):
        offset = address - FILE_BASE
        return self.binary[offset:self.binary.index(b'\0', offset)].decode('ascii')

    def dispatch(self, cpu, address, size, user_data):
        if address == RETURN:
            cpu.emu_stop()
            return
        receiver, command, arg1, arg2 = (cpu.reg_read(register) for register in REGISTERS)
        name = self.selector(arg1 if address == MESSAGE_STRUCT else command)
        if name in ('tag', 'objectId'):
            result = self.item['id']
        elif name in ('sharedDevice', 'sharedInstance'):
            result = HEAP
        elif name == 'isIpad':
            result = 1
        elif name == 'type':
            result = self.item['type']
        elif name == 'rest_place':
            result = int(self.item['fields'].get('rest_place', '0'))
        elif name == 'scale':
            result = struct.unpack('<I', struct.pack('<f', self.scale))[0]
        elif name == 'setScale:':
            self.scale = unpack('<f', arg1)
            result = receiver
        elif name == 'position':
            cpu.mem_write(receiver, struct.pack('<ff', *self.position))
            result = receiver
        elif name == 'setPosition:':
            self.position = unpack('<f', arg1), unpack('<f', arg2)
            result = receiver
        else:
            raise ValueError(f'unhandled selector {name} for {self.item["id"]}')
        cpu.reg_write(REGISTERS[0], result)
        cpu.reg_write(UC_ARM_REG_PC, cpu.reg_read(UC_ARM_REG_LR))

    def run(self, address, item):
        self.item, self.scale, self.position = item, 1.0, (0., 0.)
        self.cpu.reg_write(UC_ARM_REG_SP, HEAP + 0xF000)
        self.cpu.reg_write(UC_ARM_REG_LR, RETURN | 1)
        for index, register in enumerate(REGISTERS):
            self.cpu.reg_write(register, HEAP + 4 * index)
        if address == TOUCHING_ANIMATION:
            self.cpu.reg_write(UC_ARM_REG_R2, item['id'])
        self.cpu.emu_start(address | 1, RETURN + 2, count=10000)
        if self.cpu.reg_read(UC_ARM_REG_PC) != RETURN:
            raise RuntimeError(f'iPad helper {address:#x} did not return for {item["id"]}')
        return unpack('<i', self.cpu.reg_read(REGISTERS[0])), self.scale, self.position


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('ipa', type=Path)
    cli.add_argument('--output', type=Path, default=ROOT / 'assets/scenery')
    args = cli.parse_args()
    items = json.loads((ROOT / 'src/MoleWorld.Simulation/Data/ManorCatalog.json').read_text(encoding='utf-8-sig'))['items']
    placed = json.loads((ROOT / 'assets/scenery/presentation.json').read_text(encoding='utf-8-sig'))['placed']
    args.output.mkdir(parents=True, exist_ok=True)
    rows, animations = {}, {}
    grouped = defaultdict(list)
    with ZipFile(args.ipa) as archive:
        source = Sources(archive)
        probe = LayoutProbe(source.read('MoleWorld'))
        for item in items:
            number = item['id']
            key = str(number)
            rest = item['fields'].get('rest_place')
            if rest not in ('3', '4') or (item['shopType'] not in (1, 2) and key not in placed):
                continue
            is_actor = rest == '4' and number != 14183
            if is_actor and key in source.actions:
                sheet, action = source.actions[key]
                touches = number in (14266, 14940) or probe.run(TOUCHING_ANIMATION, item)[0]
                if touches or key not in placed:
                    # The shop plays a moving interaction for goods whose default map pose
                    # is a single frame. Keep the original cropped map origin for those clips.
                    binding = None
                    if touches and key not in placed:
                        x, y = source.action_still(key)[2]
                        binding = dict(mapOrigin=[-x, -y])
                    grouped[sheet].append((key, action + int(bool(touches)), binding))
            elif key not in placed and number != PRINCESS_VILLA:
                continue
            _, outer_scale, (x, y) = probe.run(SPRITE_ADJUST, item)
            inner_y, inner_scale, _ = probe.run(ACTOR_ADJUST, item) if is_actor else (0, 1., None)
            # At 0xF8FE8 the holiday miniatures override the preceding scale.
            if 30101 <= number <= 30105:
                inner_scale = .6
            row = [x, -y, outer_scale, ACTOR_X.get(number, 0), -inner_y, inner_scale]
            if row != [0, 0, 1, 0, 0, 1]:
                rows[key] = [round(value, 4) if value else 0 for value in row]
        for sheet, bindings in sorted(grouped.items()):
            animations.update(compact_sheet(source, sheet, bindings, args.output, 'store_' + sheet.removesuffix('_asprite')))
    write_json(args.output / 'store_motion.json', dict(layouts=rows, animations=animations))
    print(f'{len(rows)} source layout overrides, {len(animations)} shop-specific clips')


if __name__ == '__main__':
    main()
