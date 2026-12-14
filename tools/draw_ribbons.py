#!/usr/bin/env python3
"""Draw every ribbon the us-military-insignia repository has stripe data for, as .svg files.

The ribbons come from that repository's tools/library/specs:
  ribbons.json   drawn from their DLA MIL-DTL-11589 specification sheets
  written.json   described in words by an official regulation (Texas)
  pictured.json  read off a picture of them, stripe by stripe
And from this folder's special_ribbons.py: the 38 sheets those leave out that are ribbons but need reading by hand
(skip stripes, checks, woven stars, a diagonal weave, thread counts, scans and misprints; its notes say what was read).

They are drawn with the repository's own code (tools/library/drawn.py): flat stripes to scale, in each cable color's
screen value, skip ends as dashes, the plain devices some designs include, and the weave as fine dark lines.  Nothing
in the repository is changed: its library.json and gaps.json are not touched.

The ribbons it only has pictures of (from Wikimedia Commons) have no stripe data and can't be drawn here.

  python3 draw_ribbons.py OUT_DIR [--repo PATH] [--size WxH] [--names slug|title] [--source specs,written,pictured,special]

--size sets the drawing's size in pixels (default 218x60, the repository's).  A size of another shape stretches the
drawing to fill it, as Aurora's 105x30 ribbons would be (3.5:1 against 3.63:1, about 4%).
--ribbons FILE: draw the specification-sheet ribbons from FILE (made by assemble_all.py: every readable sheet, not only
the ones the repository draws) in place of the repository's specs/ribbons.json.
--names: file names as the repository makes them (air-force-cross.svg, the default) or as the ribbon's own name
(Air Force Cross.svg).
An index.csv beside the drawings lists each one: its file, name, group, branch and where its stripes came from.
"""
import argparse
import csv
from fractions import Fraction
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
# The repository checked out beside this one's folder: <Git Repos>/us-military-insignia.
DEFAULT_REPO = os.path.normpath(os.path.join(HERE, "..", "..", "..", "us-military-insignia"))


def load(repo):
    lib = os.path.join(repo, "tools", "library")
    if not os.path.exists(os.path.join(lib, "drawn.py")):
        sys.exit(f"No tools/library/drawn.py in {repo}: give the repository's folder with --repo.")
    sys.path.insert(0, lib)
    import drawn  # the repository's drawing code (it imports its own common.py)
    return drawn


def ribbons(drawn, sources, specs_file=None):
    """Each ribbon with its stripes, and the source it came from."""
    out = []
    if "specs" in sources:
        spec = json.load(open(specs_file or os.path.join(drawn.HERE, "specs", "ribbons.json")))["ribbons"]
        out += [(r, "specification sheet " + r["sheet"]) for r in spec]
    if "written" in sources:
        out += [(r, r["sheet"]) for r in drawn.written()]
    if "pictured" in sources:
        out += [(r, "read off " + r["sheet"]) for r in drawn.pictured()]
    if "special" in sources:
        sys.path.insert(0, HERE)
        import special_ribbons
        out += [(r, "specification sheet " + r["sheet"] + ", read by hand") for r in special_ribbons.RIBBONS]
    return out


def draw(drawn, r, screen):
    """A ribbon as the repository draws it, with what special_ribbons.py adds that stripes can't show, woven under the
    weave's lines: crosswise stripes, checks, a diagonal stripe and woven stars."""
    # A stripe with no cable number (Silver Metallic) gives its screen color itself.
    screen = {**screen, **{s["cable"]: s["cable"] for s in r["stripes"] if s.get("cable", "").startswith("#")}}
    svg = drawn.svg(r["stripes"], screen, r.get("skips", ()), r.get("picks", 4), r.get("devices", ()))
    total = sum(Fraction(s["in"]) for s in r["stripes"])
    px = drawn.W / float(total)  # pixels to an inch across the ribbon
    col = lambda c: screen.get(c, c)
    add = ""
    if r.get("crosswise"):
        # Mounted with its stripes across the bar: the first stripe at the top.
        at, bands = Fraction(0), ""
        for s in r["stripes"]:
            h = Fraction(s["in"]) / total * drawn.H
            bands += f'<path fill="{col(s["cable"])}" d="M0,{float(at):.3f}H{drawn.W}V{float(at + h):.3f}H0z"/>'
            at += h
        svg = re.sub(r'(viewBox="[^"]*">).*?(?=' + re.escape(drawn.WEAVE) + ")", lambda m: m.group(1) + bands, svg, 1)
    for i, c in enumerate(r.get("checks", ())):
        x0, x1, cell = (float(Fraction(c[k])) * px for k in ("from", "to", "cell"))
        a, b = (col(k) for k in c["colors"])
        add += (f'<pattern id="check{i}" width="{2 * cell:.3f}" height="{2 * cell:.3f}" patternUnits="userSpaceOnUse">'
                f'<rect width="{2 * cell:.3f}" height="{2 * cell:.3f}" fill="{a}"/><path fill="{b}" '
                f'd="M{cell:.3f},0h{cell:.3f}v{cell:.3f}h{-cell:.3f}zM0,{cell:.3f}h{cell:.3f}v{cell:.3f}h{-cell:.3f}z"/>'
                f'</pattern><rect x="{x0:.3f}" width="{x1 - x0:.3f}" height="{drawn.H}" fill="url(#check{i})"/>')
    d = r.get("diagonal")
    if d:
        w, period, m = (float(Fraction(d[k])) * px for k in ("width", "gap", "margin"))
        period += w
        # A stripe up the pattern, turned so it runs `angle` degrees from the horizontal, upper right to lower left.
        add += (f'<pattern id="bias" width="{period:.3f}" height="10" patternUnits="userSpaceOnUse" '
                f'patternTransform="rotate({90 - d["angle"]})"><rect width="{w:.3f}" height="10" fill="{col(d["cable"])}"/>'
                f'</pattern><rect x="{m:.3f}" width="{drawn.W - 2 * m:.3f}" height="{drawn.H}" fill="url(#bias)"/>')
    st = r.get("stars")
    if st:
        rad = float(Fraction(st["diameter"])) / 2 * px
        for x, y in zip(st["x"], st["y"]):
            add += drawn.device({"shape": "star", "x": drawn.W / 2 + float(Fraction(x)) * px,
                                 "y": drawn.H / 2 + float(Fraction(y)) * px, "r": rad, "color": st["cable"]}, screen)
    return svg.replace(drawn.WEAVE, add + drawn.WEAVE, 1)


def file_name(drawn, r, style):
    if style == "slug":
        return drawn.slug(r["name"])
    # The ribbon's own name, less what a file name can't hold.
    return re.sub(r'[<>:"/\\|?*]+', "-", r["name"]).strip(" .") or "ribbon"


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("out", help="folder to write the .svg files to (made if missing)")
    ap.add_argument("--repo", default=DEFAULT_REPO, help=f"the us-military-insignia repository (default {DEFAULT_REPO})")
    ap.add_argument("--size", default="218x60", help="drawing size in pixels, WxH (default 218x60)")
    ap.add_argument("--names", choices=("slug", "title"), default="slug", help="file names: slug (default) or the ribbon's name")
    ap.add_argument("--ribbons", help="a ribbons.json to draw the specification-sheet ribbons from in place of the "
                                      "repository's (as assemble_all.py makes, with every readable sheet)")
    ap.add_argument("--source", default="specs,written,pictured,special",
                    help="which data to draw from (default all four)")
    a = ap.parse_args()

    m = re.fullmatch(r"(\d+)x(\d+)", a.size)
    if not m:
        sys.exit("--size is WxH, such as 105x30")
    width, height = int(m.group(1)), int(m.group(2))
    sources = {s.strip() for s in a.source.split(",")}
    unknown = sources - {"specs", "written", "pictured", "special"}
    if unknown:
        sys.exit("--source takes specs, written, pictured and special; not " + ", ".join(sorted(unknown)))

    drawn = load(a.repo)
    screen = drawn.colors()
    os.makedirs(a.out, exist_ok=True)

    taken, rows = set(), []
    for r, source in ribbons(drawn, sources, a.ribbons):
        name = file_name(drawn, r, a.names)
        # Two ribbons of one name (another country's or state's) are told apart by their group, as the repository does,
        # and by a number if that still isn't enough.
        if name.lower() in taken and r.get("group"):
            name = file_name(drawn, {"name": f"{r['name']} ({r['group'].split(': ', 1)[-1]})"}, a.names)
        base, n = name, 2
        while name.lower() in taken:
            name, n = f"{base}-{n}" if a.names == "slug" else f"{base} ({n})", n + 1
        taken.add(name.lower())

        svg = draw(drawn, r, screen)
        if (width, height) != (drawn.W, drawn.H):
            # The same drawing at another size: the view box stays, and fills the new size whatever its shape.
            svg = svg.replace(f'width="{drawn.W}" height="{drawn.H}"',
                              f'width="{width}" height="{height}" preserveAspectRatio="none"', 1)
        file = name + ".svg"
        with open(os.path.join(a.out, file), "w", encoding="utf-8") as f:
            f.write(svg)
        rows.append({"file": file, "name": r["name"], "group": r.get("group", ""), "branch": r.get("branch", ""),
                     "devices": len(r.get("devices", ())), "source": source})

    with open(os.path.join(a.out, "index.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=["file", "name", "group", "branch", "devices", "source"])
        w.writeheader()
        w.writerows(rows)
    print(f"{len(rows)} ribbons drawn at {width}x{height} in {a.out} (index.csv lists them)")


if __name__ == "__main__":
    main()
