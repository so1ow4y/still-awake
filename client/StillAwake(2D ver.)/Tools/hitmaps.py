"""Extract collision data from Krita v2 tiles. Run from the Unity project with Python + numpy."""
import io
import struct
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZipFile

import numpy as np

ROOT = Path("Assets/Art/Sources/Rooms")


def unpack(data):
    # Krita uses channel planes for LZF blocks and interleaved BGRA for raw tiles.
    if not data[0]:
        return np.frombuffer(data[1:], np.uint8).reshape(64, 64, 4)
    out = bytearray()
    n = 1
    while n < len(data):
        tag = data[n]
        n += 1
        if tag < 32:
            out.extend(data[n:n + tag + 1])
            n += tag + 1
        else:
            length = tag >> 5
            if length == 7:
                length += data[n]
                n += 1
            distance = (tag & 31) * 256 + data[n] + 1
            n += 1
            count = length + 2
            block = out[-distance:]
            out.extend((block * ((count + distance - 1) // distance))[:count])
    assert len(out) == 16384
    return np.frombuffer(out, np.uint8).reshape(4, 64, 64).transpose(1, 2, 0)


class Drawing:
    def __init__(self, name):
        self.zip = ZipFile(next(ROOT.rglob(name + ".kra")))
        image = ET.fromstring(self.zip.read("maindoc.xml")).find("{*}IMAGE")
        self.w, self.h = int(image.get("width")), int(image.get("height"))
        self.layers = {e.get("filename"): e for e in image.iter() if e.get("filename")}

    def layer(self, number, shift=None):
        key = "layer" + str(number)
        meta = self.layers[key]
        dx, dy = shift if shift is not None else (int(meta.get("x")), int(meta.get("y")))
        stream = io.BytesIO(self.zip.read(next(n for n in self.zip.namelist() if n.endswith("/layers/" + key))))
        for _ in range(4):
            stream.readline()
        result = np.zeros((self.h, self.w, 4), np.uint8)
        for _ in range(int(stream.readline().split()[1])):
            x, y, _, size = stream.readline().split(b",")
            x, y = int(x) + dx, int(y) + dy
            chunk = stream.read(int(size))
            a, b, c, d = max(0, x), max(0, y), min(x + 64, self.w), min(y + 64, self.h)
            if c > a and d > b:
                result[b:d, a:c] = unpack(chunk)[b-y:d-y, a-x:c-x]
        return result


def write_map(file, key, mask, drawing):
    # The older close-ups used a centred 3:2 crop. New ones fill the entire frame.
    h, w = mask.shape
    sx, sy = 3000 / w, 2000 / h
    if drawing in ("door", "window"):
        sx = sy = max(sx, sy)
    dx, dy = (3000 - w * sx) / 2, (2000 - h * sy) / 2
    ys, xs = np.nonzero(mask)
    # Discard isolated paint flecks outside the object.
    x, right = np.quantile(xs, [.001, .999]).astype(int)
    y, bottom = np.quantile(ys, [.001, .999]).astype(int)
    x, y = max(x - 3, 0), max(y - 3, 0)
    crop = mask[y:bottom + 4, x:right + 4]
    bh, bw = crop.shape
    pixels = crop[::-2, ::2]
    label = key.encode()
    file.write(struct.pack("<B", len(label)) + label)
    file.write(struct.pack("<4fHH", x*sx+dx, y*sy+dy, bw*sx, bh*sy, pixels.shape[1], pixels.shape[0]))
    file.write(np.packbits(pixels, bitorder="little").tobytes())


def bake(file, name):
    d = Drawing(name)
    occupied = np.zeros((d.h, d.w), bool)
    overview = name.startswith("overview")

    def layer(n):
        # Imported room sprites use raw tiles. Unity applies the live Transform.
        return d.layer(n, (0, 0)) if overview else d.layer(n)

    def add(key, *numbers):
        if overview and name != "overview":
            return  # All curtain states share the same movable furniture.
        solid = np.zeros_like(occupied)
        for n in numbers:
            solid |= layer(n)[:, :, 3] >= (25 if key == "mirror" else 80)
        if overview:
            # Keep the full silhouette. Draw order handles moving occluders.
            write_map(file, "art/" + key, solid, name)
            return
        if key:
            write_map(file, name + "/" + key, solid & ~occupied, name)
        occupied[solid] = True

    if name == "door":
        add("laptop", 2, 3, 4)
        add("desk", 5)
        add("light_switch", 6)
        add("door", 7)
        add("picture", 9)
        add("hanger", 10)
    elif name == "wardrobe":
        add(None, 2)
        add("wardrobe", 3)
        add("vase", 4)
        add("book", 5)
        add("nightstand", 6)
        add("fridge", 7)
        add("mirror", 8)
    else:
        if overview:
            add("laptop", 3, 4, 5)
            add("desk", 6)
            add("vase", 16)
            add("book", 17)
            add("nightstand", 18)
            add("mirror", 20)
        add("window_table", 7)
        add("light_switch", 8)
        if overview:
            add("door", 10)
        add("picture", 12)
        add("fridge", 19)
        add("chair", 23)
        window = layer(27 if name.endswith("half") else 26)
        blue, green, red, alpha = window.transpose(2, 0, 1)
        available = (alpha > 55) & ~occupied
        cloth = (green.astype(int) - red > 70) & (blue > red)
        # Trace the two fabric edges per scanline, excluding the rail and foreground.
        rows = np.where(cloth.any(axis=1))[0]
        middle = 1683 if overview else 1683 + int(d.layers["layer26"].get("x"))
        left = np.zeros_like(available)
        right = np.zeros_like(available)
        for y in rows:
            x = np.where(cloth[y])[0]
            a, b = x[x < middle], x[x >= middle]
            if a.size:
                left[y, a[0]:a[-1]+1] = True
            if b.size:
                right[y, b[0]:b[-1]+1] = True
        if name.endswith("closed"):
            write_map(file, name + "/curtain_left", available & (left | right), name)
        else:
            write_map(file, name + "/curtain_left", available & left, name)
            write_map(file, name + "/curtain_right", available & right, name)
            glass = available & ~(left | right)
            glass[:rows[0]+12] = False
            write_map(file, name + "/window", glass, name)


if __name__ == "__main__":
    with Path("Assets/Art/Resources/Rooms/hitmaps.bytes").open("wb") as output:
        for view in ("door", "wardrobe", "window", "window_half", "window_closed",
                     "overview", "overview_half", "overview_closed"):
            bake(output, view)
