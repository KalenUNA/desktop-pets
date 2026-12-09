"""Rebuild eyes.bin after editing the 96 x 72 sprites. Requires Pillow."""
from pathlib import Path
from statistics import mean
from PIL import Image, ImageChops

root = Path(__file__).resolve().parent

def components(points):
    points = set(points)
    while points:
        stack = [points.pop()]
        group = []
        while stack:
            x, y = stack.pop()
            group.append((x, y))
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    neighbour = (x + dx, y + dy)
                    if neighbour in points:
                        points.remove(neighbour)
                        stack.append(neighbour)
        yield group

def center(group):
    return tuple(map(mean, zip(*group)))

def pupils(cell, kind):
    # Dark pupil islands are distinct from the coat and beak in the uncoloured artwork.
    values = cell.tobytes()
    groups = sorted(components((i % 96, i // 96) for i, on in enumerate(values) if on), key=len, reverse=True)
    if kind == "cat":
        joined = []
        for group in groups:
            if len(group) < 2:
                continue
            x, y = center(group)
            for other in joined:
                u, v = center(other)
                if (x-u)**2 + (y-v)**2 < 15:
                    other.extend(group)  # The catchlight may split a single pupil.
                    break
            else:
                joined.append(group)
        groups = joined
    return [center(g) for g in sorted(groups, key=len, reverse=True) if len(g) >= (4 if kind == "cat" else 2)]

def build():
    data = bytearray()
    for kind in ("rat", "cat", "crow"):
        with Image.open(root / (kind + ".png")) as image:
            red, _, _, alpha = image.convert("RGBA").split()
        mask = ImageChops.multiply(red.point(lambda v: 255 if v < (29 if kind == "crow" else 78) else 0),
                                   alpha.point(lambda v: 255 if v > 160 else 0))
        for row in range(18):
            for col in range(32):
                x, y = col*96, row*72
                eyes = pupils(mask.crop((x,y,x+96,y+72)),kind)
                if len(eyes) > 2:
                    raise ValueError((kind, row, col, eyes))
                for u, v in eyes:
                    data.extend((round(2*u+1), round(2*v+1)))
                data.extend((255,255)*(2-len(eyes)))
    (root / "eyes.bin").write_bytes(data)

if __name__ == "__main__":
    build()

