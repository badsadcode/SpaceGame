"""Render a labelled top-down map of Nadir from the Godot export.

Usage (after: godot --headless --path . -- --export-terrain=docs/map):
    python3 tools/render_map.py docs/map

Reads heights.bin/heights.json (float32 grid) and pois.json, writes map.png.
Coordinates are Godot's: x to the right (east), -z is "north" (toward the basin), metres.
"""
import json, math, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

PAL = dict(charcoal=(20, 27, 33), petrol=(38, 54, 61), slate=(82, 102, 109), faded=(137, 148, 146),
           parch=(233, 204, 160), burnt=(185, 77, 32), vivid=(244, 119, 50))


def font(size):
    for name in ("DejaVuSans.ttf", "DejaVuSans-Bold.ttf", "Arial.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def main(d):
    meta = json.load(open(f"{d}/heights.json"))
    nx, nz, step, x0, z0 = meta["nx"], meta["nz"], meta["step"], meta["x0"], meta["z0"]
    h = np.fromfile(f"{d}/heights.bin", dtype="<f4").reshape(nz, nx)   # row j = z, column i = x

    # hillshade: light from the north-west, a little exaggerated so the dunes read
    gz, gx = np.gradient(h, step)
    lx, ly, lz = -0.6, 0.55, -0.58          # light direction (x, up, z), roughly normalised
    shade = (-gx * lx - gz * lz + ly) / np.sqrt(gx * gx + gz * gz + 1.0)
    shade = np.clip(shade, 0, 1)

    # height tint through the palette: low basin petrol, highlands slate/faded, peaks parchment
    t = np.clip((h - h.min()) / (np.percentile(h, 99.5) - h.min() + 1e-6), 0, 1)[..., None]
    stops = np.array([PAL["charcoal"], PAL["petrol"], PAL["slate"], PAL["faded"], PAL["parch"]], dtype=float)
    pos = np.linspace(0, 1, len(stops))
    tint = np.zeros(h.shape + (3,))
    for k in range(len(stops) - 1):
        w = np.clip((t[..., 0] - pos[k]) / (pos[k + 1] - pos[k]), 0, 1)[..., None]
        seg = (t[..., 0] >= pos[k])[..., None]
        tint = np.where(seg, stops[k] * (1 - w) + stops[k + 1] * w, tint)
    rgb = np.clip(tint * (0.45 + 0.75 * shade[..., None]), 0, 255).astype(np.uint8)

    base = Image.fromarray(rgb, "RGB")
    pois = json.load(open(f"{d}/pois.json"))

    # overview: everything, 2 px per sample (2.5 m/px)
    over = base.resize((nx * 2, nz * 2), Image.BICUBIC)
    draw_layer(over, 2.0 / step, x0, z0, pois, close_up=False,
               title=f"NADIR  ·  overview  ·  x {x0:.0f}..{x0 + nx * step:.0f}, z {z0:.0f}..{z0 + nz * step:.0f}  ·  2.5 m/px")
    over.save(f"{d}/map.jpg", quality=88, optimize=True)

    # close-up of the plateau and the cliff: the start, the station, the footprint, the gate (0.4 m/px)
    cx0, cz0, cx1, cz1 = -460.0, -170.0, 160.0, 110.0
    i0, j0 = int((cx0 - x0) / step), int((cz0 - z0) / step)
    i1, j1 = int((cx1 - x0) / step), int((cz1 - z0) / step)
    zoom = base.crop((i0, j0, i1, j1)).resize(((i1 - i0) * 12, (j1 - j0) * 12), Image.BICUBIC)
    draw_layer(zoom, 12.0 / step, x0 + i0 * step, z0 + j0 * step, pois, close_up=True,
               title=f"NADIR  ·  plateau close-up  ·  x {cx0:.0f}..{cx1:.0f}, z {cz0:.0f}..{cz1:.0f}  ·  0.4 m/px")
    zoom.save(f"{d}/map_plateau.jpg", quality=88, optimize=True)
    print("wrote", f"{d}/map.jpg", over.size, "and", f"{d}/map_plateau.jpg", zoom.size)


def draw_layer(img, s, ox, oz, pois, close_up, title):
    """Draw the cliff edge, places of interest, scale bar and north arrow onto img (s = px per metre)."""
    W, H = img.size
    dr = ImageDraw.Draw(img, "RGBA")
    P = lambda x, z: ((x - ox) * s, (z - oz) * s)
    fs = 26 if close_up else 22

    edge = [P(x, z) for x, z in pois["cliff_edge"]]
    dr.line(edge, fill=PAL["vivid"] + (230,), width=6 if close_up else 3)
    ex, ey = edge[len(edge) // 2] if not close_up else edge[len(edge) // 2 - 6]
    dr.text((ex + 8, ey - 34), "cliff edge (plateau ~110 m above the basin)", fill=PAL["vivid"], font=font(fs),
            stroke_width=3, stroke_fill=PAL["charcoal"])

    colours = dict(start=PAL["vivid"], station=PAL["burnt"], story=PAL["parch"], landmark=PAL["burnt"],
                   crag=PAL["faded"], anomaly=(210, 210, 255))
    for p in pois["pois"]:
        x, y = P(p["x"], p["z"])
        if not (-200 < x < W + 200 and -200 < y < H + 200):
            continue
        r = max(p["radius"] * s, 6)
        col = colours.get(p["kind"], PAL["parch"])
        if p["name"].startswith("Giant ring"):
            rr = p["radius"] * 0.8 * s   # stands vertically: its footprint is the line between its feet
            dr.line([(x - rr, y), (x + rr, y)], fill=PAL["burnt"] + (255,), width=10)
        elif p["name"].startswith("Ring gate"):
            yaw = math.radians(p["yaw_deg"])   # base footprint: local x -115..146, z -47..107
            c, sn = math.cos(yaw), math.sin(yaw)
            corners = [(-115, -47), (146, -47), (146, 107), (-115, 107)]
            pts = [P(p["x"] + lx_ * c + lz_ * sn, p["z"] - lx_ * sn + lz_ * c) for lx_, lz_ in corners]
            dr.polygon(pts, outline=PAL["burnt"] + (255,), fill=PAL["burnt"] + (60,), width=4)
        else:
            dr.ellipse([x - r, y - r, x + r, y + r], outline=col + (255,), width=3, fill=col + (40,))
        show = close_up or p["kind"] not in ("crag", "station", "story") or p["name"] in ("Crag 0", "Crag 1")
        if close_up and p["kind"] == "crag":
            show = False
        if show:
            dr.ellipse([x - 5, y - 5, x + 5, y + 5], fill=col + (255,))
            label = p["name"] if p["kind"] != "crag" else p["name"] + " (crags: grey rings)"
            if p["kind"] == "start" and not close_up:
                label = "Plateau: landing site, Station 06, footprint (see map_plateau.jpg)"
            dr.text((x + 12, y + 8), label, fill=PAL["parch"], font=font(fs), stroke_width=3, stroke_fill=PAL["charcoal"])

    metres = 50 if close_up else 500
    bar = metres * s
    dr.rectangle([40, H - 70, 40 + bar, H - 58], fill=PAL["parch"])
    dr.text((40, H - 104), f"{metres} m", fill=PAL["parch"], font=font(26), stroke_width=3, stroke_fill=PAL["charcoal"])
    dr.polygon([(W - 70, 60), (W - 90, 110), (W - 50, 110)], fill=PAL["parch"])
    dr.text((W - 98, 118), "-Z", fill=PAL["parch"], font=font(22), stroke_width=3, stroke_fill=PAL["charcoal"])
    dr.text((40, 30), title, fill=PAL["parch"], font=font(28), stroke_width=4, stroke_fill=PAL["charcoal"])
    dr.text((40, 70), "Godot coordinates: x right, -z up (toward the basin), metres. Positions: pois.json",
            fill=PAL["faded"], font=font(20), stroke_width=3, stroke_fill=PAL["charcoal"])


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "docs/map")
