"""Builds the par can model (OBJ) and its build-menu icon.

Usage: python3 tools/build_parcan.py [preview.png]     (needs numpy and pillow)

Units are metres, +Z is the way the light shines and the mount is at z = -0.5.
The yoke rolls around Z and the head tilts around X, both about the origin, so
every part of the head stays inside a 0.46 m sphere to clear the yoke.
"""
import math, os, sys
import numpy as np
from PIL import Image

ASSETS = os.path.join(os.path.dirname(__file__), "..", "src", "StageLighting", "Assets")
SEG = 48


class Part:
    def __init__(self, name):
        self.name, self.v, self.n, self.c, self.t = name, [], [], [], []

    def tri(self, pts, normals, colors=None):
        pts, normals = np.array(pts, float), np.array(normals, float)
        face = np.cross(pts[1] - pts[0], pts[2] - pts[0])
        if np.linalg.norm(face) < 1e-10:
            return
        order = [0, 1, 2] if face @ normals.sum(0) >= 0 else [0, 2, 1]
        base = len(self.v)
        for i in order:
            self.v.append(pts[i])
            self.n.append(normals[i] / np.linalg.norm(normals[i]))
            self.c.append(colors[i] if colors else (1, 1, 1))
        self.t.append((base, base + 1, base + 2))

    def quad(self, p, n, c=None):
        for i in ((0, 1, 2), (0, 2, 3)):
            self.tri([p[k] for k in i], [n[k] for k in i], [c[k] for k in i] if c else None)

    def lathe(self, profile, center=(0, 0, 0), axis="z", seg=SEG, radius=None, colors=None):
        """Revolve (height, radius) points; the outside is to the right of the path."""
        radius = radius or (lambda a: 1.0)
        def put(h, r, a):
            r *= radius(a)
            p = (r * math.cos(a), r * math.sin(a), h)
            return np.array(p if axis == "z" else (p[2], p[0], p[1])) + center
        def nrm(nh, nr, a):
            p = (nr * math.cos(a), nr * math.sin(a), nh)
            return p if axis == "z" else (p[2], p[0], p[1])
        for k, ((h0, r0), (h1, r1)) in enumerate(zip(profile, profile[1:])):
            nh, nr = -(r1 - r0), h1 - h0
            for s in range(seg):
                a, b = 2 * math.pi * s / seg, 2 * math.pi * (s + 1) / seg
                cc = [colors[k], colors[k], colors[k + 1], colors[k + 1]] if colors else None
                self.quad([put(h0, r0, a), put(h0, r0, b), put(h1, r1, b), put(h1, r1, a)],
                          [nrm(nh, nr, a), nrm(nh, nr, b), nrm(nh, nr, b), nrm(nh, nr, a)], cc)

    def prism(self, outline, x0, x1):
        """Extrude a convex (z, y) outline along x."""
        c = np.mean(outline, 0)
        for x, nx in ((x0, -1), (x1, 1)):
            for i in range(1, len(outline) - 1):
                self.tri([(x, outline[k][1], outline[k][0]) for k in (0, i, i + 1)], [(nx, 0, 0)] * 3)
        for a, b in zip(outline, outline[1:] + outline[:1]):
            n = np.array([b[1] - a[1], -(b[0] - a[0])])
            if n @ ((np.array(a) + b) / 2 - c) < 0:
                n = -n
            self.quad([(x0, a[1], a[0]), (x1, a[1], a[0]), (x1, b[1], b[0]), (x0, b[1], b[0])], [(0, n[1], n[0])] * 4)

    def box(self, lo, hi, angle=0.0):
        """Axis-aligned box, then turned around Z by angle."""
        p = Part("")
        (x0, y0, z0), (x1, y1, z1) = lo, hi
        p.prism([(z0, y0), (z1, y0), (z1, y1), (z0, y1)], x0, x1)
        ca, sa = math.cos(angle), math.sin(angle)
        rot = np.array([[ca, -sa, 0], [sa, ca, 0], [0, 0, 1]])
        for t in p.t:
            self.tri([rot @ p.v[i] for i in t], [rot @ p.n[i] for i in t])


def build():
    yoke, head, lens = Part("yoke"), Part("head"), Part("lens")

    # Yoke: back strap, mounting pad and two arms with rounded ends.
    yoke.box((-.47, -.08, -.495), (.47, .08, -.46))
    yoke.box((-.13, -.13, -.5), (.13, .13, -.475))
    arc = [(.08 * math.sin(math.pi * i / 12), -.08 * math.cos(math.pi * i / 12)) for i in range(13)]
    for side in (-1, 1):
        x = sorted((side * .435, side * .47))
        yoke.prism([(-.495, -.08)] + arc + [(-.495, .08)], *x)
    for side in (-1, 1):  # star knobs
        knob = [(.468, .04), (.476, .062), (.494, .062), (.5, .052), (.5, 0)]
        start = len(yoke.v)
        yoke.lathe(knob, axis="x", seg=40, radius=lambda a: 1 + .16 * math.cos(5 * a))
        if side < 0:
            for i in range(start, len(yoke.v)):
                yoke.v[i] = yoke.v[i] * (-1, 1, 1)
                yoke.n[i] = yoke.n[i] * (-1, 1, 1)
            yoke.t = [(a, c, b) if a >= start else (a, b, c) for a, b, c in yoke.t]

    # Head: housing, flared bezel, recessed face plate.
    head.lathe([(-.24, 0), (-.24, .22), (-.215, .25), (-.03, .30), (.09, .33), (.09, .365), (.105, .383),
                (.215, .383), (.235, .365), (.235, .325), (.205, .318), (.205, 0)])
    for i in range(28):
        a = 2 * math.pi * (i + .5) / 28
        head.box((.23, -.008, -.225), (.315, .008, .02), a)
    for side in (-1, 1):
        prof = [(.29, .06), (.40, .06), (.40, .045), (.436, .045)]
        start = len(head.v)
        head.lathe(prof, axis="x", seg=24)
        if side < 0:
            for i in range(start, len(head.v)):
                head.v[i] = head.v[i] * (-1, 1, 1)
                head.n[i] = head.n[i] * (-1, 1, 1)
            head.t = [(a, c, b) if a >= start else (a, b, c) for a, b, c in head.t]
    for i in range(12):
        a = 2 * math.pi * (i + .5) / 12
        head.lathe([(.23, .011), (.241, .011), (.243, .008), (.243, 0)],
                   (.346 * math.cos(a), .346 * math.sin(a), 0), seg=8)

    spots = [(0, 0)] + [(.207 * math.cos(math.pi * i / 3 + math.pi / 6),
                         .207 * math.sin(math.pi * i / 3 + math.pi / 6)) for i in range(6)]
    for x, y in spots:
        head.lathe([(.2, .1), (.222, .1), (.226, .096), (.226, .09), (.2, .088)], (x, y, 0), seg=32)
        hot = [(.42,) * 3, (.6,) * 3, (.62,) * 3, (.85,) * 3, (1,) * 3, (1,) * 3]
        lens.lathe([(.212, .0895), (.216, .072), (.219, .06), (.222, .04), (.224, .018), (.2245, 0)], (x, y, 0), seg=24, colors=hot)
    return [yoke, head, lens]


def write_obj(parts, path):
    """Shared vertices are merged. Lens brightness goes in the 'v x y z r g b' extension."""
    with open(path, "w", newline="\n") as f:
        f.write("# Generated by tools/build_parcan.py\n")
        base = 1
        for p in parts:
            seen, remap, rows = {}, [], []
            for v, n, c in zip(p.v, p.n, p.c):
                key = tuple(round(float(q), 4) + 0.0 for q in (*v, *n, *c))
                if key not in seen:
                    seen[key] = len(rows)
                    rows.append(key)
                remap.append(seen[key])
            f.write(f"o {p.name}\n")
            for r in rows:
                f.write("v " + " ".join(f"{q:g}" for q in (r[:3] + (r[6:] if p.name == "lens" else ()))) + "\n")
            for r in rows:
                f.write("vn " + " ".join(f"{q:g}" for q in r[3:6]) + "\n")
            for t in p.t:
                f.write("f " + " ".join(f"{base + remap[i]}//{base + remap[i]}" for i in t) + "\n")
            base += len(rows)


def render(parts, size, pitch, roll=0.0, view=(-.62, .38, .75), lens=(1.0, .62, .25), scale=.72):
    """Small z-buffer renderer, for the icon and for previews."""
    ss = size * 3
    f = np.array(view) / np.linalg.norm(view)
    r = np.cross((0, 1, 0), f); r /= np.linalg.norm(r)
    cam = np.array([r, np.cross(f, r), f])
    img, zb = np.zeros((ss, ss, 4)), np.full((ss, ss), -9.0)
    key, rim = np.array([-.3, .75, .6]), np.array([.9, .3, .1])
    key /= np.linalg.norm(key); rim /= np.linalg.norm(rim)
    cr, sr, cp, sp = math.cos(roll), math.sin(roll), math.cos(pitch), math.sin(pitch)
    rollm = np.array([[cr, -sr, 0], [sr, cr, 0], [0, 0, 1]])
    tilt = np.array([[1, 0, 0], [0, cp, sp], [0, -sp, cp]])
    for p in parts:
        m = rollm if p.name == "yoke" else rollm @ tilt
        V, N, C = np.array(p.v) @ m.T, np.array(p.n) @ m.T, np.array(p.c)
        S = V @ cam.T
        S[:, :2] = (S[:, :2] / scale + 1) * ss / 2
        if p.name == "lens":
            col = C ** 1.5 * np.array(lens) + np.clip(C - .8, 0, 1) * 1.5
        else:
            h = (key + f) / np.linalg.norm(key + f)
            d = np.clip(N @ key, 0, 1)[:, None] * .2 + np.clip(N @ rim, 0, 1)[:, None] * .12 + .045 + np.zeros((len(N), 3))
            d *= .4
            col = d + (np.clip(N @ h, 0, 1) ** 24)[:, None] * .3
        for t in p.t:
            a, b, c = S[list(t)]
            area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
            if area <= 1e-9:
                continue  # back face, which also proves the winding is right
            x0, x1 = max(int(min(a[0], b[0], c[0])), 0), min(int(max(a[0], b[0], c[0])) + 2, ss)
            y0, y1 = max(int(min(a[1], b[1], c[1])), 0), min(int(max(a[1], b[1], c[1])) + 2, ss)
            if x0 >= x1 or y0 >= y1:
                continue
            X, Y = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
            w1 = ((X - a[0]) * (c[1] - a[1]) - (Y - a[1]) * (c[0] - a[0])) / area
            w2 = ((b[0] - a[0]) * (Y - a[1]) - (b[1] - a[1]) * (X - a[0])) / area
            w0 = 1 - w1 - w2
            z = w0 * a[2] + w1 * b[2] + w2 * c[2]
            ok = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6) & (z > zb[y0:y1, x0:x1])
            if ok.any():
                zb[y0:y1, x0:x1][ok] = z[ok]
                cc = w0[..., None] * col[t[0]] + w1[..., None] * col[t[1]] + w2[..., None] * col[t[2]]
                img[y0:y1, x0:x1][ok] = np.concatenate([np.clip(cc[ok], 0, 1) ** (1 / 2.2), np.ones((ok.sum(), 1))], 1)
    img = img[::-1].reshape(size, 3, size, 3, 4)
    alpha = img[..., 3].mean((1, 3))
    rgb = img[..., :3].sum((1, 3)) / np.maximum(img[..., 3].sum((1, 3)), 1)[..., None]
    return Image.fromarray((np.concatenate([rgb, alpha[..., None]], 2) * 255).round().astype("uint8"))


if __name__ == "__main__":
    parts = build()
    for p in parts:
        print(p.name, "triangles", len(p.t), "min", np.min(p.v, 0).round(3), "max", np.max(p.v, 0).round(3))
    print("head reach from pivot:", np.linalg.norm(np.array(parts[1].v)[np.abs(np.array(parts[1].v)[:, 0]) < .4], axis=1).max().round(3))
    write_obj(parts, os.path.join(ASSETS, "parcan.obj"))
    render(parts, 128, math.radians(12)).save(os.path.join(ASSETS, "parcan_icon.png"))
    render(parts, 256, math.radians(12)).save(os.path.join(ASSETS, "..", "..", "..", "package", "icon.png"))
    if len(sys.argv) > 1:
        sheet = Image.new("RGB", (1200, 600), (96, 104, 112))
        for i, args in enumerate([dict(pitch=math.radians(15)), dict(pitch=math.radians(-40), view=(.8, .45, -.6))]):
            im = render(parts, 600, **args)
            sheet.paste(im, (600 * i, 0), im)
        sheet.save(sys.argv[1])
