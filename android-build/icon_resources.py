"""Compile three launcher bitmaps and four XML resources while preserving PhoneBox IDs."""
import hashlib
import re
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path
from zipfile import ZipFile

HERE = Path(__file__).resolve().parent
RES = HERE.parent / 'upstream/android/app/src/main/res'
IDS = {int(key, 16): name.split(':')[1] for name, _, key in
       (line.split() for line in (HERE / 'icon-ids.txt').read_text().splitlines())}
DRAW = ['ic_launcher_fg', 'ic_tile', 'ic_launcher_bg', 'ic_launcher_mono']
FG = 'res/drawable-nodpi-v4/ic_launcher_fg.png'
BG = 'res/drawable-nodpi-v4/ic_launcher_bg.png'
LEGACY = 'res/mipmap-anydpi-v21/ic_launcher.png'
BITMAPS = {FG: ('drawable/ic_launcher_fg.png', 648), BG: ('drawable/ic_launcher_bg.png', 648),
           LEGACY: ('mipmap-anydpi/ic_launcher.png', 192)}
FILES = [FG, 'res/drawable/ic_tile.xml', BG, 'res/drawable/ic_launcher_mono.xml', LEGACY] + [
    'res/mipmap-anydpi-v%d/ic_launcher.xml' % version for version in (26, 33)]


def require(condition, msg):
    if not condition:
        raise ValueError(msg)


def check_bitmap(name, data):
    src, size = BITMAPS[name]
    require(data[:8] == b'\x89PNG\r\n\x1a\n' and data[12:16] == b'IHDR' and
            struct.unpack_from('>II', data, 16) == (size, size), 'Unexpected bitmap ' + name)
    require(data == (RES / src).read_bytes(), 'Launcher PNG differs from source: ' + name)
    print('PASS bitmap', name, size, 'px SHA-256', hashlib.sha256(data).hexdigest())


def u32(b, off):
    return struct.unpack_from('<I', b, off)[0]


def words(*nums):
    return struct.pack('<%dI' % len(nums), *nums)


def replace(b, off, val):
    return b[:off] + words(val) + b[off + 4:]


def chunk(b):
    return replace(b, 4, len(b))


def children(b):
    start = struct.unpack_from('<H', b, 2)[0]
    require(len(b) == u32(b, 4), 'Malformed resource container')
    while start < len(b):
        n = u32(b, start + 4)
        require(8 <= n <= len(b)-start, 'Bad resource chunk size')
        yield b[start:start+n]
        start += n


def pool_append(pool, strings):
    # The original global value and package key pools are unsorted, unstyled
    # UTF-8. Appending leaves every existing index (including localized text) intact.
    count, styles, flags, start = struct.unpack_from('<4I', pool, 8)
    require(pool[:4] == b'\x01\x00\x1c\x00' and not styles and flags == 0x100
            and start == 28 + 4 * count, 'Unsupported string pool')
    offsets, body = pool[28:start], pool[start:]
    for s in strings:
        require(len(s) < 128, 'Long icon resource path')
        offsets += words(len(body))
        body += bytes([len(s), len(s)]) + s.encode('ascii') + b'\0'
    body += b'\0' * (-len(body) % 4)
    return chunk(pool[:8] + words(count + len(strings), 0, flags, 28 + len(offsets), 0) + offsets + body)


def entry(key, value):
    # ResTable_entry plus a typed TYPE_STRING file reference.
    return words(8, key, 0x03000008, value)


def merge(original, icons):
    # Only this exact upstream APK is accepted. All unaffected resource chunks
    # stay byte-for-byte unchanged. AAPT2 supplies the platform-specific mipmap
    # configurations and binary XML, using the numeric IDs in icon-ids.txt.
    values, package = children(original)
    _, linked = children(icons)
    parts = list(children(package))
    types, keys = parts[:2]
    require(package[:4] == b'\x00\x02\x20\x01' and u32(package, 8) == 127
            and u32(package, 268) == 288 and u32(package, 276) == len(types) + 288,
            'Expected a single standard application package')
    first = u32(values, 8)
    key = u32(keys, 8)
    out = [types, pool_append(keys, DRAW[2:])]
    mipmaps = [b for b in children(linked) if b[:2] == b'\x01\x02' and b[8] == 9]
    require(len(mipmaps) == 3, 'Expected legacy and two adaptive icon configurations')
    # Copy AAPT2's nodpi configuration to prevent a second density upscale when
    # Android decodes the two full-resolution layers. Only their value indexes change.
    layers, = [b for b in children(linked) if b[:2] == b'\x01\x02' and b[8] == 5
               and b[34:36] == b'\xff\xff']
    require(len(layers) == 180 and u32(layers, 16) == 148 and
            u32(layers, 84) == 0 and u32(layers, 84 + 14 * 4) == 16,
            'Expected nodpi drawables at 0x7f050000 and 0x7f05000e')
    # Upstream has 14 drawables. Keep the existing foreground and tile slots,
    # add background and monochrome at the end, and remove old density PNGs.
    for b in parts[2:]:
        if b[:2] == b'\x02\x02' and b[8] == 5:
            require(u32(b, 12) == 14, 'Expected 14 drawable entries')
            spec = len(out)
            out.append(chunk(b[:12] + words(16, 0, 0) + b[24:] + words(0, 0)))
        elif b[:2] == b'\x01\x02' and b[8] == 5:
            require(b[9] == 0 and u32(b, 12) == 14 and u32(b, 16) == 140, 'Unexpected drawable table')
            offsets = struct.unpack_from('<14i', b, 84)
            entries = [b[140 + i:156 + i] if i >= 0 else b'' for i in offsets]
            require(len(b) == 140 + sum(map(len, entries)), 'Non-simple drawable')
            entries[1] = b''
            entries.extend((b'', b''))
            if entries[0]:
                entries[0] = b''
                entries[1] = entry(39, first + 1)
                entries[15] = entry(key + 1, first + 3)
            if not any(entries):
                continue
            offsets, data = b'', b''
            for v in entries:
                offsets += words(len(data) if v else 0xffffffff)
                data += v
            out.append(chunk(b[:12] + words(16, 148) + b[20:84] + offsets + data))
        elif b[:2] == b'\x02\x02' and b[8] == 9:
            out.append(layers[:148] + entry(38, first) + entry(key, first + 2))
            out[spec] = out[spec][:10] + struct.pack('<H', sum(
                d[:2] == b'\x01\x02' and d[8] == 5 for d in out)) + out[spec][12:]
            out.append(next(v for v in children(linked) if v[:2] == b'\x02\x02' and v[8] == 9))
        elif b[:2] == b'\x01\x02' and b[8] == 9:
            for index, linked_mip in enumerate(mipmaps):
                require(u32(linked_mip, 16) == 88 and len(linked_mip) == 104, 'Unexpected mipmap')
                out.append(linked_mip[:88] + entry(129, first + 4 + index))
        else:
            out.append(b)
    return chunk(original[:12] + pool_append(values, FILES) + chunk(package[:288] + b''.join(out)))


def dump(*args):
    return subprocess.check_output([aapt, 'dump', *args]).decode('utf-8', errors='strict')


def resources(path):
    rows = {}
    for line in dump('resources', path).splitlines():
        if line.startswith('    resource '):
            rid = int(line.split()[1], 16)
            require(rid not in rows, 'Duplicate ID')
            rows[rid] = [line]
        elif line.startswith('      '):
            rows[rid].append(line)
    return rows


def check(table, icons):
    # Compare the platform decoder's full list of names, values, locales and
    # qualifiers, including the notification resources referenced by classes.dex.
    expected = resources(upstream)
    changed = resources(icons)
    require(set(changed) == set(IDS), 'Unexpected linked IDs')
    for rid, name in IDS.items():
        require(changed[rid][0].endswith(' ' + name), 'Unexpected icon ID: ' + name)
        if rid in expected:
            require(changed[rid][0] == expected[rid][0], 'Existing ID moved')
    expected.update(changed)
    result = resources(table)
    require(result == expected, 'Unexpected resource difference: ' +
            str([hex(k) for k in result.keys() | expected.keys() if result.get(k) != expected.get(k)]))
    with ZipFile(table) as target, ZipFile(icons) as linked:
        for name in FILES:
            require(target.read(name) == linked.read(name), 'Incorrect icon ' + name)
            if name in BITMAPS:
                check_bitmap(name, target.read(name))
                continue
            tree = dump('xmltree', table, '--file', name)
            if 'v26/' in name or 'v33/' in name:
                layers = ['0x7f05000e', '0x7f050000']
                if 'v33/' in name:
                    layers.append('0x7f05000f')
                require('E: adaptive-icon' in tree and re.findall(r'=@(0x[0-9a-f]+)',tree) == layers,
                        'Missing adaptive icon layer: ' + name)
            else:
                require('E: vector' in tree and 'E: path' in tree, 'Invalid vector: ' + name)
    print('PASS AAPT2:', len(result)-len(IDS), 'non-icon resources unchanged, 5 icon IDs, 4 XML files, 3 PNGs')


def build(overlay):
    for src, _ in BITMAPS.values():
        require(not (RES / src).with_suffix('.xml').exists(), 'Conflicting legacy vector: ' + src)
    with tempfile.TemporaryDirectory(dir=overlay.parent) as scratch:
        tmp = Path(scratch)
        manifest = tmp / 'AndroidManifest.xml'
        manifest.write_text('<manifest package="net.oxog.phonebox.deskpanel"/>', encoding='utf-8')
        for name in FILES:
            rel = BITMAPS[name][0] if name in BITMAPS else name.removeprefix('res/')
            src = RES / rel
            dest = tmp / 'res' / ('drawable-nodpi/' + src.name if name in (FG, BG) else rel)
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, dest)
        assets, icons = tmp / 'compiled.zip', tmp / 'icons.zip'
        subprocess.run([aapt,'compile','--no-crunch','--dir',tmp / 'res','-o',assets],check=True)
        subprocess.run([aapt,'link','--no-auto-version','--no-version-vectors','--min-sdk-version','21',
                        '--stable-ids', HERE / 'icon-ids.txt','-I', platform,
                        '-o', icons,'--manifest',manifest,assets],check=True)
        with ZipFile(upstream) as old, ZipFile(icons) as linked, ZipFile(overlay, 'w') as out:
            out.writestr('resources.arsc', merge(old.read('resources.arsc'), linked.read('resources.arsc')))
            for name in old.namelist():
                if name == 'AndroidManifest.xml' or name.startswith('res/'):
                    out.writestr(name, old.read(name))
            for name in FILES:
                out.writestr(name, linked.read(name))
        check(overlay, icons)


def verify_signed(path, overlay):
    with ZipFile(path) as apk, ZipFile(overlay) as checked:
        for name in FILES + ['resources.arsc']:
            require(apk.read(name) == checked.read(name), 'Wrong signed resource ' + name)
        for name in BITMAPS:
            check_bitmap(name, apk.read(name))
    require(resources(path) == resources(overlay), 'APK lost resources during signing')
    manifest = dump('xmltree', path, '--file', 'AndroidManifest.xml')
    require(manifest.count('=@0x7f090000') == 2 and manifest.count('=@0x7f050001') == 2,
            'Unexpected icon IDs in AndroidManifest.xml')
    for name in FILES:
        if name not in BITMAPS:
            require(dump('xmltree', path, '--file', name) == dump('xmltree', overlay, '--file', name),
                    'Wrong icon after signing')
    print('PASS signed APK launcher and roundIcon, legacy / adaptive / monochrome, both tile references')


if __name__ == '__main__':
    aapt, platform, upstream, overlay, *signed = map(Path, sys.argv[1:])

    require(hashlib.sha256(upstream.read_bytes()).hexdigest() ==
            'dda08826c86625eff5213d93812aa7274a159c9dd9ee50ccf976eeb94280a888', 'Unexpected upstream APK')
    if not signed:
        build(overlay)
    else:
        verify_signed(signed[0], overlay)
