#!/usr/bin/env python3
"""The MIL-DTL-11589 ribbons assemble_all.py leaves out, read by hand from their sheets (2026-12-10).

These are the 38 sheets that are ribbons but that the us-military-insignia repository's reader can't use as they stand:
  - skip stripes: a thin stripe woven over 4 picks and under 4, which shows as a dotted line (the civilian service
    awards), drawn as the repository draws skip ends: a dashed line on the ground color;
  - checks (the ROTC Superior Cadet Awards), the Medal of Honor's woven stars, the Air Force Combat Action Medal's
    diagonal stripes and the Navy Presidential Unit Citation's crosswise stripes;
  - sheets that give the colors by thread count (World War I and II Victory, Vietnamese Gallantry Cross), sheets the
    reader couldn't read (a scan, misaligned columns), and sheets with a misprint, whose fix `why` gives.

draw_ribbons.py draws them with the others (its source "special").  Widths are inches as on the sheet; a ribbon whose
widths don't add up to 1-3/8 inch is drawn to scale across the full width, as all of them are.

Stripe lists are written "WIDTH CABLE" separated by commas; a "*" after the width marks a skip stripe (drawn as a
dashed line of its color on the stripe before it).  A cable can be a #RRGGBB screen color where the sheet gives no
cable (Silver Metallic).
"""
from fractions import Fraction

SILVER = "#A8A9AD"  # Silver Metallic: no cable number; a flat metallic-silver screen value.

# Cable numbers (MIL-DTL-11589 / Standard Color Reference of America) used below.
BLUEBIRD, ULTRAMARINE, GOLDENLIGHT, GOLDEN_ORANGE, WHITE = "67117", "67118", "67107", "67109", "67101"
AF_YELLOW, PURPLE, OG_RED, SILVER_GRAY, SCARLET, OG_BLUE = "67103", "67115", "67156", "67137", "67111", "67178"


def stripes(text):
    """'1/32 67117, 1/32* 67107, ...' as (stripes, skips): a skip stripe is merged into the stripe before it and its
    center kept as a skip end."""
    out, skips, at = [], [], Fraction(0)
    for part in text.split(","):
        w, cable = part.split()
        skip = w.endswith("*")
        w = Fraction(w.rstrip("*"))
        if skip:
            skips.append({"at": str(at + w / 2), "cable": cable})
            out[-1]["in"] = str(Fraction(out[-1]["in"]) + w)
        else:
            out.append({"in": str(w), "cable": cable})
        at += w
    # Neighbors left of one color by a merged skip stripe are joined.
    joined = []
    for s in out:
        if joined and joined[-1]["cable"] == s["cable"]:
            joined[-1]["in"] = str(Fraction(joined[-1]["in"]) + Fraction(s["in"]))
        else:
            joined.append(dict(s))
    return joined, skips


def ends(counts, width):
    """A stripe pattern given as thread counts [(ends, cable), ...] across `width` inches."""
    total = sum(n for n, _ in counts)
    return [{"in": str(Fraction(width) * n / total), "cable": c} for n, c in counts]


def ribbon(ident, sheet, name, branch, why, text=None, **extra):
    r = {"sheet": "MIL-DTL-11589/" + sheet, "ident": ident, "name": name, "branch": branch, "named": "by hand",
         "drawn_by_repository": False, "notes": [why]}
    if text:
        r["stripes"], skips = stripes(text)
        if skips:
            r["skips"], r["picks"] = skips, 4
    r.update(extra)
    return r


SKIP_WHY = "its skip stripes (each over 4 picks and under 4, all starting on the same pick) drawn as dashed lines"

# World War I Victory Medal (/148J): the sheet lists the regular size's 420 ends by thread count from the edge to the
# center (210); the other half is the same reversed.
WWI_HALF = [(2, c) for c in ["67136", "67115"] * 10] + [(6, "67115")] + [
    (2, c) for c in ["67175", "67115", "67175", "67115"]] + [(10, "67175")] + [
    (2, c) for c in "67174 67175 67174 67175 67174 67175 67174 67175 67171 67175 67171 67175 67170 67128 67171 67128 67175".split()
] + [(12, "67128")] + [
    (2, c) for c in ("67127 67128 67127 67128 67127 67184 67127 67184 67127 67184 67146 67184 67146 67184 67146 67184 "
                     "67146 67144 67146 67144 67146 67144 67146 67104 67146 67104 67146 67104 67108 67109 67108 67109 "
                     "67108 67109 67110 67109 67110 67109 67110 67151 67110 67151 67110 67151 67110 67151").split()
] + [(4, "67151")]

# World War II Victory Medal (/149G): 3/8 inch of "rainbow pattern" (its ends from the edge in), 1/32 white, 9/16 Old
# Glory Red, 1/32 white, and the rainbow reversed.
WWII_RAINBOW = [(4, "67136"), (4, "67115"), (4, "67136"), (8, "67115"), (4, "67136"), (2, "67115")] + [
    (2, c) for c in "67175 67115 67174 67175 67173 67175 67173 67171 67170".split()] + [(4, "67128")] + [
    (2, c) for c in "67127 67184 67146 67104".split()] + [(4, "67146")] + [
    (2, c) for c in "67108 67109 67108 67109 67110 67151 67110 67109 67108 67109 67108".split()] + [(4, "67146")] + [
    (2, c) for c in "67104 67146 67184 67127".split()] + [(4, "67128"), (2, "67170"), (3, "67171")] + [
    (2, c) for c in "67173 67175 67173 67175 67174 67115 67175 67115 67136".split()] + [(4, "67115"), (4, "67136")]
WWII = (ends(WWII_RAINBOW, "3/8") + [{"in": "1/32", "cable": WHITE}, {"in": "9/16", "cable": OG_RED},
                                      {"in": "1/32", "cable": WHITE}] + ends(WWII_RAINBOW[::-1], "3/8"))

# Vietnamese Gallantry Cross (/173F): the center 5/8 inch is 194 ends of Golden Yellow and Old Glory Red.
VGC_CENTER = [(12, "67104")] + [(2, OG_RED), (5, "67104"), (2, OG_RED), (14, "67104")] * 7 + [
    (2, OG_RED), (5, "67104"), (2, OG_RED), (12, "67104")]

RIBBONS = [
    ribbon("8954", "44H", "DoD Distinguished Civilian Service Award", "all", SKIP_WHY,
           f"1/32 {BLUEBIRD}, 1/2 {BLUEBIRD}, 1/32* {GOLDENLIGHT}, 7/64 {BLUEBIRD}, 1/32* {GOLDENLIGHT}, 7/64 {BLUEBIRD}, "
           f"1/32* {GOLDENLIGHT}, 1/2 {BLUEBIRD}, 1/32 {BLUEBIRD}"),
    ribbon("8964", "54H", "Army and Air Force Presidential Unit Citation", "army,air-force,space-force",
           "solid Ultramarine Blue; the sheet's 1-15/16 inch ground is a misprint for 1-5/16 (with its two 1/32 inch "
           "edges, 1-3/8). The gold frame worn around it is the bar's, not the ribbon's",
           f"1/32 {ULTRAMARINE}, 21/16 {ULTRAMARINE}, 1/32 {ULTRAMARINE}"),
    ribbon("8969", "59G", "Air Force Exceptional Civilian Service Award", "air-force,space-force", SKIP_WHY,
           f"1/32 {ULTRAMARINE}, 1/2 {ULTRAMARINE}, 1/32* {GOLDEN_ORANGE}, 7/64 {ULTRAMARINE}, 1/32* {GOLDEN_ORANGE}, "
           f"7/64 {ULTRAMARINE}, 1/32* {GOLDEN_ORANGE}, 1/2 {ULTRAMARINE}, 1/32 {ULTRAMARINE}"),
    ribbon("8970", "60H", "Army Distinguished Civilian Service Award", "army", SKIP_WHY,
           f"1/32 {ULTRAMARINE}, 1/2 {ULTRAMARINE}, 1/32* {WHITE}, 7/64 {ULTRAMARINE}, 1/32* {WHITE}, 7/64 {ULTRAMARINE}, "
           f"1/32* {WHITE}, 1/2 {ULTRAMARINE}, 1/32 {ULTRAMARINE}"),
    ribbon("8993", "83G", "Medal of Honor", "all",
           "Bluebird, woven with five white stars 7/64 inch across, 7/32 inch apart and the center one centered, "
           "placed as the sheet's layout shows them: a letter M, two rays of each pointing down",
           f"1/32 {BLUEBIRD}, 21/16 {BLUEBIRD}, 1/32 {BLUEBIRD}",
           stars={"cable": WHITE, "diameter": "7/64", "x": ["-7/16", "-7/32", "0", "7/32", "7/16"],
                  "y": ["1/32", "-1/16", "0", "-1/16", "1/32"]}),
    ribbon("8999", "89H", "OSD Meritorious Civilian Service Award", "all", SKIP_WHY,
           f"1/32 {AF_YELLOW}, 1/2 {AF_YELLOW}, 1/32* {BLUEBIRD}, 7/64 {AF_YELLOW}, 1/32* {BLUEBIRD}, 7/64 {AF_YELLOW}, "
           f"1/32* {BLUEBIRD}, 1/2 {AF_YELLOW}, 1/32 {AF_YELLOW}"),
    ribbon("9033", "125H", "Navy Presidential Unit Citation", "navy,marines",
           "a 1-1/4 inch ribbon mounted crosswise, the gold stripe horizontal (the sheet's note): Cobalt Blue above, "
           "Old Gold, Apple Red below",
           f"1/32 67122, 1/2 67122, 3/16 67105, 1/2 67153, 1/32 67153", crosswise=True),
    ribbon("9045", "140G", "ROTC Superior Cadet Award (Junior Division)", "all",
           "3/16 inch edges of White and Scarlet checks (one end of each alternating, a 3/3 weave: five of each in 3/8 "
           "inch), a 1 inch Ultramarine Blue center",
           f"3/16 {WHITE}, 1 {ULTRAMARINE}, 3/16 {WHITE}",
           checks=[{"from": "0", "to": "3/16", "colors": [WHITE, SCARLET], "cell": "3/40"},
                   {"from": "19/16", "to": "11/8", "colors": [WHITE, SCARLET], "cell": "3/40"}]),
    ribbon("9046", "141H", "ROTC Superior Cadet Award (Senior Division)", "all",
           "3/16 inch edges of White and Ultramarine Blue checks (a 2/2 weave: seven of each in 3/8 inch; the sheet's "
           "table gives the second edge Ultramarine Blue and Scarlet, its note White and Ultramarine Blue for both, "
           "followed here), a 1 inch Old Glory Red center",
           f"3/16 {WHITE}, 1 {OG_RED}, 3/16 {WHITE}",
           checks=[{"from": "0", "to": "3/16", "colors": [WHITE, ULTRAMARINE], "cell": "3/56"},
                   {"from": "19/16", "to": "11/8", "colors": [WHITE, ULTRAMARINE], "cell": "3/56"}]),
    ribbon("9048", "143G", "ROTC Superior Cadet Award (Military School Division)", "all",
           "Scarlet, with two 3/16 inch stripes of White and Ultramarine Blue checks (a 3/3 weave: five of each in "
           "3/8 inch)",
           f"3/16 {SCARLET}, 3/16 {WHITE}, 5/8 {SCARLET}, 3/16 {WHITE}, 3/16 {SCARLET}",
           checks=[{"from": "3/16", "to": "3/8", "colors": [WHITE, ULTRAMARINE], "cell": "3/40"},
                   {"from": "1", "to": "19/16", "colors": [WHITE, ULTRAMARINE], "cell": "3/40"}]),
    ribbon("9052", "148J", "World War I Victory Medal", "all",
           "the double rainbow by thread count: the sheet's 210 ends from the edge to the center, and the same "
           "reversed (420, its total)",
           stripes=ends(WWI_HALF + WWI_HALF[::-1], "11/8")),
    ribbon("9053", "149G", "World War II Victory Medal", "all",
           "3/8 inch of the sheet's rainbow pattern (by thread count) each side of a 9/16 inch Old Glory Red center "
           "between 1/32 inch White stripes; the parser read only the stripes, not the rainbow's own table",
           stripes=WWII),
    ribbon("9077", "173F", "Vietnam Gallantry Cross", "all",
           "Old Glory Red, its 5/8 inch center 194 ends of Golden Yellow with eight pairs of Old Glory Red ends (the "
           "sheet's thread list)",
           stripes=[{"in": "1/32", "cable": OG_RED}, {"in": "11/32", "cable": OG_RED}] + ends(VGC_CENTER, "5/8")
           + [{"in": "11/32", "cable": OG_RED}, {"in": "1/32", "cable": OG_RED}]),
    ribbon("9128", "226C", "National Intelligence Medal of Achievement", "all",
           "read off the scanned sheet",
           f"1/32 {WHITE}, 3/32 {WHITE}, 3/16 {SILVER_GRAY}, 1/4 {ULTRAMARINE}, 3/32 {WHITE}, 1/16 {ULTRAMARINE}, "
           f"3/32 {WHITE}, 1/4 {ULTRAMARINE}, 3/16 {SILVER_GRAY}, 3/32 {WHITE}, 1/32 {WHITE}"),
    ribbon("9221", "319E", "Prisoner of War Medal", "all",
           "read by hand: the sheet's cable numbers are misprinted (6715, 667 15, 867 10), its color names clear",
           f"1/32 {OG_RED}, 1/32 {OG_RED}, 3/32 {WHITE}, 1/16 {OG_BLUE}, 1/8 {WHITE}, 11/16 67138, 1/8 {WHITE}, "
           f"1/16 {OG_BLUE}, 3/32 {WHITE}, 1/32 {OG_RED}, 1/32 {OG_RED}"),
    ribbon("9223", "322D", "NOAA Pacific Service Medal", "all",
           "the sheet's stripes don't add up (1-7/16) and aren't symmetric; drawn as its right half mirrored, which "
           "adds up to 1-3/8 and matches the Commons picture of the NOAA Corps Pacific Sea Service Ribbon: Star "
           "Yellow, Ultramarine Blue, Forget-me-not, Cardinal Red, a 1/4 inch Star Yellow center",
           "1/32 67145, 11/32 67145, 1/16 67118, 1/16 67168, 1/16 67155, 1/4 67145, 1/16 67155, 1/16 67168, "
           "1/16 67118, 11/32 67145, 1/32 67145"),
    ribbon("71137", "324D", "Navy and Marine Corps Overseas Service Ribbon", "navy,marines",
           "the sheet's last edge stripe, 11/32 inch, is a misprint for 1/32 (as the first; then it adds up)",
           "1/32 67165, 3/32 67165, 1/16 67104, 5/16 67179, 1/16 67104, 1/4 67111, 1/16 67104, 5/16 67179, "
           "1/16 67104, 3/32 67165, 1/32 67165"),
    ribbon("117376", "443B", "Junior ROTC and NDCC Athletic Achievement Ribbon (N-2-3)", "army",
           "the sheet's stripes add up to 1-1/4 inch, not 1-3/8; drawn to scale across the full width",
           "1/32 67137, 1/32 67137, 1/8 67136, 1/4 67194, 1/16 67137, 1/4 67129, 1/16 67137, 1/4 67194, 1/8 67136, "
           "1/32 67137, 1/32 67137", group="ROTC and JROTC"),
    ribbon("122770", "489C", "Joint Distinguished Civilian Service Award", "all", SKIP_WHY,
           f"1/32 {WHITE}, 3/32 {WHITE}, 1/64* {PURPLE}, 5/64 {WHITE}, 1/64* {PURPLE}, 5/64 {WHITE}, 1/64* {PURPLE}, "
           f"7/64 {WHITE}, 1/2 {PURPLE}, 7/64 {WHITE}, 1/64* {PURPLE}, 5/64 {WHITE}, 1/64* {PURPLE}, 5/64 {WHITE}, "
           f"1/64* {PURPLE}, 3/32 {WHITE}, 1/32 {WHITE}"),
    ribbon("122774", "490C", "Joint Meritorious Civilian Service Award", "all", SKIP_WHY,
           f"1/32 {BLUEBIRD}, 3/32 {BLUEBIRD}, 1/64* {WHITE}, 5/64 {BLUEBIRD}, 1/64* {WHITE}, 5/64 {BLUEBIRD}, "
           f"1/64* {WHITE}, 7/64 {BLUEBIRD}, 1/2 {WHITE}, 7/64 {BLUEBIRD}, 1/64* {WHITE}, 5/64 {BLUEBIRD}, "
           f"1/64* {WHITE}, 5/64 {BLUEBIRD}, 1/64* {WHITE}, 3/32 {BLUEBIRD}, 1/32 {BLUEBIRD}"),
    ribbon("203495", "508E", "Army Superior Public Service Award", "army", SKIP_WHY,
           f"1/32 {OG_RED}, 25/128 {OG_RED}, 1/64* {SILVER_GRAY}, 27/128 {OG_RED}, 1/64* {SILVER_GRAY}, "
           f"27/128 {OG_RED}, 1/64* {SILVER_GRAY}, 27/128 {OG_RED}, 1/64* {SILVER_GRAY}, 27/128 {OG_RED}, "
           f"1/64* {SILVER_GRAY}, 25/128 {OG_RED}, 1/32 {OG_RED}"),
    ribbon("208426", "529B", "Joint Civilian Service Achievement Award", "all", SKIP_WHY,
           f"1/32 {BLUEBIRD}, 1/32 {BLUEBIRD}, 5/16 {GOLDENLIGHT}, 1/16 {BLUEBIRD}, 7/64 {WHITE}, 1/64* {PURPLE}, "
           f"15/128 {WHITE}, 1/64* {PURPLE}, 15/128 {WHITE}, 1/64* {PURPLE}, 7/64 {WHITE}, 1/16 {BLUEBIRD}, "
           f"5/16 {GOLDENLIGHT}, 1/32 {BLUEBIRD}, 1/32 {BLUEBIRD}"),
    ribbon("208427", "530B", "Joint Civilian Service Commendation Award", "all", SKIP_WHY,
           f"1/32 {GOLDENLIGHT}, 1/32 {GOLDENLIGHT}, 5/16 {BLUEBIRD}, 1/16 {GOLDENLIGHT}, 7/64 {WHITE}, "
           f"1/64* {PURPLE}, 15/128 {WHITE}, 1/64* {PURPLE}, 15/128 {WHITE}, 1/64* {PURPLE}, 7/64 {WHITE}, "
           f"1/16 {GOLDENLIGHT}, 5/16 {BLUEBIRD}, 1/32 {GOLDENLIGHT}, 1/32 {GOLDENLIGHT}"),
    ribbon("208779", "534B", "Border Patrol Commissioner's Excellence in Group Achievement Award", "all",
           "the sheet's stripes add up to 2-3/4 inch, twice 1-3/8 (every width doubled); drawn to scale",
           "1/32 67124, 9/32 67124, 1/8 67103, 11/16 67129, 1/8 67103, 1/4 67124, 1/8 67103, 11/16 67129, 1/8 67103, "
           "9/32 67124, 1/32 67124"),
    ribbon("209872", "560D", "DCMA Distinguished Civilian Service Award", "all", SKIP_WHY,
           f"1/32 {BLUEBIRD}, 17/32 {BLUEBIRD}, 1/32* {WHITE}, 3/16 {BLUEBIRD}, 1/32* {WHITE}, 17/32 {BLUEBIRD}, "
           f"1/32 {BLUEBIRD}"),
    ribbon("209875", "561D", "DCMA Civilian Career Service Award", "all",
           SKIP_WHY + " (the sheet's * marks them, its note is missing; as the others)",
           f"1/32 {AF_YELLOW}, 17/32 {AF_YELLOW}, 1/32* {WHITE}, 5/64 {AF_YELLOW}, 1/32* {WHITE}, 5/64 {AF_YELLOW}, "
           f"1/32* {WHITE}, 17/32 {AF_YELLOW}, 1/32 {AF_YELLOW}"),
    ribbon("275230", "602D", "Global War on Terrorism Civilian Service Medal", "all",
           "read as the sheet gives it (the repository used a Commons picture instead)",
           f"1/32 {BLUEBIRD}, 3/32 {BLUEBIRD}, 1/16 {OG_BLUE}, 1/16 {WHITE}, 1/16 {SCARLET}, 1/16 {BLUEBIRD}, "
           f"3/16 67138, 1/16 {SCARLET}, 1/8 67104, 1/16 {SCARLET}, 3/16 67138, 1/16 {BLUEBIRD}, 1/16 {SCARLET}, "
           f"1/16 {WHITE}, 1/16 {OG_BLUE}, 3/32 {BLUEBIRD}, 1/32 {BLUEBIRD}"),
    ribbon("275724", "612C", "NATO Non-Article 5 Medal (Balkans)", "all",
           "the sheet's regular table swaps the colors of its right-hand White and Ultramarine Blue stripes; its "
           "miniature table has them right (Ultramarine Blue, White, Silver Metallic, White, Ultramarine Blue)",
           f"1/32 {ULTRAMARINE}, 17/32 {ULTRAMARINE}, 3/32 {WHITE}, 1/16 {SILVER}, 3/32 {WHITE}, 17/32 {ULTRAMARINE}, "
           f"1/32 {ULTRAMARINE}"),
    *[ribbon(i, s, n, "all",
             "Silver Metallic has no cable number: drawn in a flat silver",
             f"1/32 {ULTRAMARINE}, 7/32 {ULTRAMARINE}, 1/16 {WHITE}, 1/16 {SILVER}, 1/16 {WHITE}, 1/2 {ULTRAMARINE}, "
             f"1/16 {WHITE}, 1/16 {SILVER}, 1/16 {WHITE}, 7/32 {ULTRAMARINE}, 1/32 {ULTRAMARINE}")
      for i, s, n in [("275725", "613C", "NATO Non-Article 5 Medal (ISAF)"),
                      ("275726", "614C", "NATO Non-Article 5 Medal (NTM-I)"),
                      ("275727", "615C", "NATO AMIS Medal")]],
    ribbon("275728", "616C", "NATO AMIS Medal (Skopje)", "all",
           "the sheet's regular stripes add up to 1-1/2 inch; drawn from its miniature table (which adds up) at "
           "twice the size",
           f"1/16 {WHITE}, 1/16 {WHITE}, 5/32 {ULTRAMARINE}, 1/8 {WHITE}, 9/16 {ULTRAMARINE}, 1/8 {WHITE}, "
           f"5/32 {ULTRAMARINE}, 1/16 {WHITE}, 1/16 {WHITE}"),
    ribbon("275843", "617C", "Air and Space Forces Combat Action Medal", "air-force,space-force",
           "woven on the bias: 1/8 inch Scarlet and 1/16 inch Air Force Yellow stripes at 50 degrees from upper right "
           "to lower left, the yellow stopping 1/32 inch from each edge",
           f"11/8 {SCARLET}",
           diagonal={"cable": AF_YELLOW, "width": "1/16", "gap": "1/8", "angle": 50, "margin": "1/32"}),
    ribbon("280385", "653A", "George Washington Spymaster Medal", "all",
           "the sheet names Old Glory Blue but gives Bluebird's cable (HR 67117); Old Glory Blue, as the Commons "
           "picture shows it",
           f"1/32 67142, 3/32 67142, 15/32 {OG_BLUE}, 3/16 67142, 15/32 {OG_BLUE}, 3/32 67142, 1/32 67142"),
    ribbon("279340", "656B", "Military Sealift Command Civilian Service Achievement Award", "all",
           "the sheet's regular table gives miniature widths (they add up to 11/16 inch); drawn to scale",
           "1/32 67138, 1/16 67138, 1/16 67137, 1/16 67117, 1/16 67104, 1/8 67137, 1/16 67104, 1/16 67117, "
           "1/16 67137, 1/16 67138, 1/32 67138"),
    ribbon("281647", "682A", "State Department Distinguished Honor Award", "all",
           "read by hand: the sheet spaces its fractions apart (3/3 2, 1/3 2)",
           f"1/32 {SCARLET}, 7/32 {SCARLET}, 3/32 {WHITE}, 3/32 {ULTRAMARINE}, 1/16 {WHITE}, 3/8 {ULTRAMARINE}, "
           f"1/16 {WHITE}, 3/32 {ULTRAMARINE}, 3/32 {WHITE}, 7/32 {SCARLET}, 1/32 {SCARLET}"),
    ribbon("284380", "717A", "Space Force Good Conduct Medal", "space-force",
           "the sheet's first Silver Gray ground, 2/16 inch, is a misprint for 5/16 (as the last; then it adds up)",
           f"1/32 {SILVER_GRAY}, 5/16 {SILVER_GRAY}, 1/8 67138, 1/8 67122, 1/16 {BLUEBIRD}, 1/16 67168, "
           f"1/16 {BLUEBIRD}, 1/8 67122, 1/8 67138, 5/16 {SILVER_GRAY}, 1/32 {SILVER_GRAY}"),
    ribbon("284589", "718", "Homeland Security Outstanding Unit Award", "all",
           "read by hand: the sheet writes one width 3.32 for 3/32",
           f"1/32 {SCARLET}, 3/32 {SCARLET}, 7/64 {WHITE}, 7/64 67179, 7/64 {BLUEBIRD}, 7/64 {WHITE}, 3/32 67179, "
           f"1/16 67190, 3/32 67179, 7/64 {WHITE}, 7/64 {BLUEBIRD}, 7/64 67179, 7/64 {WHITE}, 3/32 {SCARLET}, "
           f"1/32 {SCARLET}"),
]


def check():
    """Each ribbon's widths, against 1-3/8 inch (or the width its note says)."""
    for r in RIBBONS:
        total = sum(Fraction(s["in"]) for s in r["stripes"])
        flag = "" if total == Fraction(11, 8) else "  <- " + str(total)
        print(f'{r["sheet"]:22} {r["name"]}{flag}')


if __name__ == "__main__":
    check()
    print(len(RIBBONS), "ribbons")
