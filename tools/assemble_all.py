#!/usr/bin/env python3
"""Every ribbon a MIL-DTL-11589 specification sheet gives the stripes of, as a ribbons.json for draw_ribbons.py.

The us-military-insignia repository reads all the sheets (its specs/fetch.mjs and specs/parse.py) but draws only the
ones it had no picture of (its specs/review.json `draw`).  This takes every sheet parse.py (or the repository's
hand.json) read, the same way its specs/assemble.py does, and leaves out only what its review says isn't a ribbon to
draw: branch colors, guidons, lanyards and streamers (`not_worn`), weaves stripes can't show (`special_weave`), sheets
whose stripes don't add up or have no screen color (`held`), and sheets cancelled for another (`replaced`).

  python3 assemble_all.py CACHE OUT.json [--repo PATH]

CACHE is the folder fetch.mjs and parse.py wrote (its stripes.json).  Names are the repository's (specs/names.py, or
its review's name for a sheet it already had); a sheet it never named is named from its title.
"""
import argparse
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_REPO = os.path.normpath(os.path.join(HERE, "..", "..", "..", "us-military-insignia"))
SKIP = ("not_worn", "special_weave", "held", "replaced")
# The department a sheet's title names, as the repository's branches.
BRANCHES = [("air force", "air-force,space-force"), ("space force", "space-force"), ("coast guard", "coast-guard"),
            ("marine", "marines"), ("navy", "navy"), ("naval", "navy"), ("army", "army")]


def title_name(title):
    """'Ribbon, Distinguished Service Medal, Department of the Navy' as 'Navy Distinguished Service Medal'; the title
    tidied when it isn't in that shape."""
    t = re.sub(r"\s+", " ", re.sub(r"\s*\((No S/S Document|S/S by [^)]*)\)", "", title, flags=re.I)).strip()
    t = re.sub(r"^(Ribbons?|Ribbon Bar|Ribbon, Service)\s*,\s*", "", t, flags=re.I)
    parts = [p.strip() for p in t.split(",") if p.strip()]
    dept = None
    if len(parts) > 1 and re.match(r"(Department of (the )?|U\.?S\.? )", parts[-1], re.I):
        dept = re.sub(r"^(Department of (the )?|U\.?S\.? )", "", parts.pop(), flags=re.I)
    name = " ".join(reversed(parts)) if len(parts) == 2 and len(parts[1].split()) <= 3 else " ".join(parts)
    if dept and dept.lower() not in name.lower():
        name = f"{dept} {name}"
    # "Good Conduct Medal U. S. Air Force" as "Air Force Good Conduct Medal"; "U.S. Navy Expert Pistol Shot" as
    # "Navy Expert Pistol Shot".
    svc = r"U\.?\s*S\.?\s*(Army|Navy|Air Force|Marine Corps|Coast Guard)"
    m = re.match(rf"(.+?)\s+{svc}$", name)
    if m:
        name = f"{m.group(2)} {m.group(1)}"
    name = re.sub(rf"^{svc}\s+", r"\1 ", name)
    name = re.sub(r"\s+", " ", name).strip()
    return name.title() if name.isupper() else name


def branch_of(title):
    t = title.lower()
    for word, branch in BRANCHES:
        if word in t:
            return branch
    return "all"


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("cache", help="the folder fetch.mjs and parse.py wrote (stripes.json)")
    ap.add_argument("out", help="the ribbons.json to write")
    ap.add_argument("--repo", default=DEFAULT_REPO)
    a = ap.parse_args()

    specs = os.path.join(a.repo, "tools", "library", "specs")
    sys.path.insert(0, specs)
    import assemble  # the repository's: usual() and fixed(), its misprint fixes
    from names import name

    st = json.load(open(os.path.join(a.cache, "stripes.json")))
    review = json.load(open(os.path.join(specs, "review.json")))
    hand = json.load(open(os.path.join(specs, "hand.json")))["sheets"]
    yarn, names = assemble.usual({k: v for k, v in st.items() if v.get("stripes") and not v.get("error")})
    number = lambda sheet: (re.search(r"/(\d+)", sheet or "") or [None, None])[1]
    skip = {no: (k, why) for k in SKIP for no, why in review[k].items()}

    out, left = [], {}
    for ident, s in sorted(st.items(), key=lambda kv: int(number(kv[1].get("sheet")) or 0)):
        no = number(s.get("sheet"))
        if not no:
            left[ident] = "no sheet number"
            continue
        if no in skip:
            left[f"/{no}"] = f"{skip[no][0]}: {skip[no][1]}"
            continue
        weave, notes = {}, []
        if ident in hand:
            stripes, notes = hand[ident]["stripes"], [hand[ident]["why"]]
            weave = {f: hand[ident][f] for f in ("skips", "picks") if f in hand[ident]}
        elif s.get("error") or not s.get("stripes"):
            left[f"/{no}"] = s.get("error") or "no stripes read"
            continue
        else:
            stripes, notes = assemble.fixed(s["stripes"], yarn, names)
            if s.get("by") == "ends":
                notes.append("woven by thread count: each stripe is drawn to its share of the threads")
        if re.search(r"\(No S/S Document\)", s["title"], re.I):
            notes.append("its sheet was cancelled with none in its place; this is its last revision")
        if no in review["differs_from_official_photos"]:
            notes.append("drawn as its sheet says, which the repository found differs from official photos: "
                         + review["differs_from_official_photos"][no])
        try:
            n, group, branch = name(no, s["title"])
            named = "repository"
        except KeyError:
            if no in review["in_library"]:
                n, group, branch, named = review["in_library"][no], None, branch_of(s["title"]), "repository review"
            else:
                n, group, branch, named = title_name(s["title"]), None, branch_of(s["title"]), "sheet title"
        rev = re.search(r"(\d{2}-[A-Z]{3}-\d{4})", s.get("revision") or "")
        out.append({"sheet": re.sub(r"\s+NOT\s+\d+$", "", s["sheet"]).strip(), "ident": ident,
                    "dated": rev.group(1) if rev else None,
                    "title": re.sub(r"\s+", " ", re.sub(r"\s*\((No S/S Document|S/S by [^)]*)\)", "", s["title"], flags=re.I)),
                    "name": n, **({"group": group} if group else {}), "branch": branch, "named": named,
                    "drawn_by_repository": no in review["draw"],
                    "stripes": [{"in": x["in"], "cable": x["cable"]} for x in stripes], **weave,
                    **({"notes": notes} if notes else {})})

    lines = ",\n".join(json.dumps(o, ensure_ascii=False) for o in out)
    about = "Every readable MIL-DTL-11589 sheet's ribbon, by assemble_all.py (Aurora Theme Manager tools)."
    with open(a.out, "w", encoding="utf-8") as f:
        f.write(f'{{"about": {json.dumps(about)},\n"ribbons": [\n{lines}\n],\n"left_out": {json.dumps(left, indent=0)}}}\n')
    new = sum(1 for o in out if not o["drawn_by_repository"])
    print(f"{len(out)} ribbons ({len(out) - new} the repository draws, {new} more); {len(left)} sheets left out")
    print("named from the sheet title:", sum(1 for o in out if o["named"] == "sheet title"))


if __name__ == "__main__":
    main()
