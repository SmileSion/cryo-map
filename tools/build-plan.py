"""Generate Delta-7 occupancy flags from the local installation's baked A* main graph."""
import gzip
import io
import json
from math import ceil, floor
import mmap
from pathlib import Path
import struct
import zipfile

import argparse

REPO = Path(__file__).resolve().parents[1]
N = 768
X0, Z0 = 397, 451
STEP = 0.2


def read_graph(game):
    with (game / 'Cryo_Data/sharedassets4.assets').open('rb') as f, mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ) as data:
        key = b'Astar-Station_Delta_7_AI'
        i = data.find(key)
        if i < 0:
            raise ValueError('Delta-7 A* data unavailable')
        start = i + len(key)
        length, = struct.unpack_from('<I', data, start)
        if not 0 < length < 16_000_000:
            raise ValueError('Unexpected A* archive size')
        with zipfile.ZipFile(io.BytesIO(data[start+4:start+4+length])) as z:
            if json.loads(z.read('graph0.json'))['name'] != 'Recast Graph - Main':
                raise ValueError('Main surface not found')
            return z.read('graph0_extra.binary')


def triangles(data):
    width, height = struct.unpack_from('<ii', data)
    if (width, height) != (13, 15):
        raise ValueError('Unexpected layout')
    offset = 8
    for i in range(width * height):
        # Tiles may contain variable-length cuts. Locate the next header
        # after the index and world vertex arrays instead of assuming a stride.
        header = struct.pack('<4i', i % width, i // width, 1, 1)
        p = data.find(header, offset)
        if p < 0:
            raise ValueError(f'Missing tile {i}')
        n, = struct.unpack_from('<i', data, p + 16)
        if not 0 <= n < 100000 or n % 3:
            raise ValueError('Unexpected index count')
        indices = struct.unpack_from(f'<{n}i', data, p + 20)
        count, = struct.unpack_from('<i', data, p + 20 + 4*n)
        if not 0 <= count < 100000 or any(k < 0 or k >= count for k in indices):
            raise ValueError('Bad vertex index')
        pos = p + 24 + 4*n
        verts = [((x - X0*1000) / 200, (z - Z0*1000) / 200, y/1000)
                 for x,y,z in struct.iter_unpack('<iii', data[pos:pos+12*count])]
        offset = pos + 24*count + 4
        for j in range(0, n, 3):
            yield (verts[indices[j]], verts[indices[j+1]], verts[indices[j+2]])


def rasterize(grid, a, b, c):
    x, z, y = a
    ux, uz = b[0]-x, b[1]-z
    vx, vz = c[0]-x, c[1]-z
    det = ux*vz - uz*vx
    if abs(det) < 1e-7:
        return
    for row in range(max(0, floor(min(z,b[1],c[1]))), min(N, ceil(max(z,b[1],c[1])))):
        dz = row + 0.5 - z
        for col in range(max(0, floor(min(x,b[0],c[0]))), min(N, ceil(max(x,b[0],c[0])))):
            dx = col + 0.5 - x
            u, v = (dx*vz-dz*vx)/det, (dz*ux-dx*uz)/det
            if min(u,v,1-u-v) < -1e-6:
                continue
            h = y + u*(b[2]-y) + v*(c[2]-y)
            # Shared stair landings remain visible on both levels.
            cell = row*N + col
            if h <= 2:
                grid[cell] |= 1
            if h >= -1:
                grid[cell] |= 2
            if -8.8 < h < 3.8:
                grid[cell] |= 4


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('game', type=Path, help='Directory containing Cryo.exe')
    args = parser.parse_args()
    grid = bytearray(N*N)
    total = 0
    for tri in triangles(read_graph(args.game)):
        rasterize(grid, *tri)
        total += 1
    print('Main graph triangles:', total)
    for bit in (1, 2):
        cells = [i for i, value in enumerate(grid) if value & bit]
        area = len(cells)*STEP*STEP
        print('L%d: %.1f m2' % (bit, area))
        if not 500 < area < 16000:
            raise ValueError('Unexpected surface area')
    target = REPO / 'data/Delta7.plan.gz'
    data = gzip.compress(b'CA41' + grid, mtime=0)
    target.write_bytes(data)
    print('Plan bytes:', len(data))
