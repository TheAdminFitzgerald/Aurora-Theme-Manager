# Aurora Theme Manager (ATM)

A theme editor for [Aurora 4X](https://aurora4x.com/).

Aurora Theme Manager provides:

- A clickable editor for every color in `AuroraConfig.xml`, with a live preview.
- Saved themes: keep, switch between and share any number of them.
- Toolbar icons from the 4,000+ at [game-icons.net](https://game-icons.net), or your own `.svg` files.
- Event colors, exported as a CSV to import in-game.
- Medals: a ribbon, name and points for each of Aurora's medal conditions, with a ribbon generator and name generator, exported as a CSV to import in-game.
- Flag, medal, race, ship and station image management.

![The General Colors tab](docs/screenshots/general.png)

## Getting started

1. Copy `ATM.exe` into your Aurora folder.
2. Run `ATM.exe`. If there is no `AuroraConfig.xml` yet, one is created with Aurora's default colors.
3. Changes are written to `AuroraConfig.xml` straight away; the file as it was before your first change each session is kept as `AuroraConfig.xml.bak`.

ATM keeps its settings, saved themes, backups and caches in an `ATM` folder beside it, so your Aurora folder stays tidy.  A new `ATM.exe` simply replaces the old one.

On first run ATM backs up Aurora's `Flags`, `Medals`, `Races`, `ShipIcons` and `StationIcons` folders into `ATM\Backups`, and zips them into `ATM\Backups\Originals.zip`, which is never changed, so the original images can always be recovered.

## Editing colors

The **General Colors** and **Map Colors** tabs hold every color in `AuroraConfig.xml`, grouped by the part of the game that uses it.

- Click a swatch to open the color picker.
- Turn on **Show transparency selectors** to set an alpha value (0 to 255) beside each color, except the main background color (Aurora throws an error if it has one).
- **Button styles** (flat/standard, and border width) and **map font** can be modified.
- The **minimum days of event logs** saved to the database can be changed here as well.

![The Map Colors tab](docs/screenshots/maps.png)

## Event colors

Aurora stores event colors in each saved game, not `AuroraConfig.xml`, so the **Event Colors** tab edits a set of colors and exports it as a CSV for the player to import into Aurora's **Events** window.

- Events are grouped by category, each drawn in its own colors.
- Click to select an event, Ctrl+Click to multi-select, and Shift+Click to select a range of items.
- **Foreground** and **Background** change the colors of the selected event(s).
- Right-click an event to copy, paste or reset colors; right-click a category to select all items in that category.
- **Import CSV** loads an already-existing events CSV file.
- **Start From Scratch** resets every event to the theme's colors.
- **Export CSV** saves the current event colors.

![The Event Colors tab](docs/screenshots/events.png)

## Live preview

**Preview** opens a second window that draws your current colors the way Aurora uses them. Hover anything to see which color it is, and click it to change that color.

**Game Windows** shows the toolbar and buttons, every text color written in its own color on the window background, and the Order of Battle unit boxes.

![Preview: game windows](docs/screenshots/preview-windows.png)

**Tactical Map** draws a sample system with bodies, orbits, fleets, contacts, sensor and weapon range rings, jump points and the other map markers.

![Preview: tactical map](docs/screenshots/preview-tactical.png)

**Galactic Map** draws a small network of systems with their survey, naval HQ, maintenance and restricted markers, and jump point connections.

![Preview: galactic map](docs/screenshots/preview-galactic.png)

## Themes

A theme is a full set of colors, button styles and the map font. Pick one from **Saved Themes** at the top of the window to apply it.

- **Save As** stores the current settings as a new theme, and **Save** updates the selected one.
- **Reset** throws away unsaved changes, and **Delete** removes a theme.
- Themes are saved in `ATM\Presets` as `.xml` files in exactly the same format as `AuroraConfig.xml`.
- On first run, if `AuroraConfig.xml` already holds settings other than Aurora's defaults, it is saved as a theme named `Backup - ` and the time it was copied (for example `Backup - 2026-11-10_03-13-40`), so your existing colors are never lost.
- If you switch themes with unsaved changes, including changes made to `AuroraConfig.xml` outside ATM, you are asked whether to save them first.

## Toolbar icons

The **Toolbar Icons** tab replaces the SVG toolbar icons in Aurora's `Icons` folder.

- The list on the left is Aurora's current icons. The grid on the right holds the game-icons.net catalogue, which you can filter by name. Hover an icon to see its name and author.
- Pick an Aurora icon and a replacement, then click **Update**. **Select Custom Icon** uses an `.svg` file of your own instead.
- The originals are backed up in `ATM\Backups\Icons` the first time you replace them. **Restore original** and **Restore all** put them back.  Backups made by earlier versions of ATM in `ATM\IconBackups` are moved there automatically.

![The Toolbar Icons tab](docs/screenshots/icons.png)

## Flags, Medals, Races, Ships and Stations

These five tabs each show thumbnails of one of Aurora's image folders (`Flags`, `Medals`, `Races`, `ShipIcons`, `StationIcons`).

- **Add Image** and **Add Folder** copy images in, converted to the type Aurora expects (`.bmp` races, `.jpg` flags, `.png` ships, stations and medals).  New images fill placeholders first, then take the lowest free number.
- **Randomize** shuffles the images.  Aurora uses fixed files for the spoiler races, so this lets them look different each game.
- **Set Player Default** (Races and Flags) picks the image a new game gives the player.  It is outlined in gold, and Randomize leaves it alone.
- **Backup** and **Restore** copy the folder to and from `ATM\Backups\<folder>`.

![The Flags tab](docs/screenshots/flags.png)
![The Races tab](docs/screenshots/races.png)
![The Ships tab](docs/screenshots/ships.png)
![The Stations tab](docs/screenshots/stations.png)

### Placeholder images

Aurora throws an error when an image it expects is missing.  ATM reads `AuroraDB.db` (read only) to learn which file names are in use, and keeps them:

- Randomize and Delete never lose a name in use: a spare image takes its place, or, with none spare, a placeholder drawn in the theme's colors (a new generated ribbon, for medals).
- The same check runs at startup and when files change outside ATM.  Fixes are noted in `ATM.log`.

## Medals

Aurora awards a medal for each of its medal conditions (Destroy Hostile Ship, Discover 10 Jump Points, Ten Years of Service and so on).  The **Medals** tab sets the ribbon, name, abbreviation and points of each one, and exports them as a CSV to import with **Import** in Aurora's **Medals** window.

![The Medals tab](docs/screenshots/medals.png)

**Active Medals** (left) lists every condition, grouped by kind, with its medal.  **Available Medals** (right) holds the ribbons, your **Favorite Medals** first.

- **Give a medal a ribbon:** Drag a ribbon from the **Available Medals** panel on to the desired medal condition, or right-click a ribbon and pick **Use for Selected Medals**.
- **Generate Names** will randomly generate thematic names for the medals  Right-click medals for **New Name** or **Undo Names**.
- **Modify a ribbon:** right-click a medal to **Randomize Colors**, **Re-roll Ribbon**, add **Devices** (stars, oak leaf clusters, letters, numerals, frames and more, each shown in the menu) and **Undo**.  Double-click to randomize colors.
- **Favorites:** right-click a ribbon and pick **Set as Favorite** to keep it in `ATM\Extra Graphics\Medals\Favorites`.  Favorite medals will not get overwritten when new medals are generated.
- **Read Medals from Game** shows the medals a saved game already uses.  Once you do this, you can giving a medal a new ribbon image.  Modifying the names, points, abbreviateions, etc, will still require creating a .csv file and importing it into the game.
- **Import CSV** and **Export CSV** load and save medals in Aurora's format.

### Medal Generator

**Medal Generator** makes random ribbons in the style of US military ribbons: about half take the stripe layout of one of the 702 MIL-DTL-11589 specification ribbons in new colors, the rest are built from scratch.  Options allow asymmetrical colors, diagonal, horizontal and dashed lines, weave and a 3D effect, with a live preview.  **Generate** saves them into Aurora's `Medals` folder, optionally in place of pictures no medal uses.  Every ribbon keeps a **seed** that rebuilds it exactly.

![The Medal Generator](docs/screenshots/medal-generator.png)

## Building

ATM is an SDK-style `net48` project that builds on Windows and Linux with the .NET SDK 6.0 or later. The .NET Framework reference assemblies come from NuGet, so no targeting pack or Mono install is needed.

```sh
dotnet build AuroraThemeManager.csproj -c Release
```

Visual Studio 2019 or later opens `AuroraThemeManager.sln`.

## Ribbon tools

`tools/` holds Python scripts that draw US ribbons as `.svg` files from their official MIL-DTL-11589 specification sheets. The sheets give each stripe's width and its color's cable number. The scripts use the [us-military-insignia](https://github.com/ross-code/us-military-insignia) repository's sheet reader and drawing code. They look for it checked out beside this repository; `--repo` gives another location.

- `assemble_all.py CACHE OUT.json` collects every sheet that repository's `specs/fetch.mjs` and `specs/parse.py` could read into one ribbons file. That repository itself draws only the ribbons it had no picture of.
- `special_ribbons.py` holds 38 sheets read by hand, because the reader can't use them. Each has a note saying what was read or corrected:
  - skip stripes (shown as dotted lines), checks, the Medal of Honor's woven stars, a diagonal weave and crosswise stripes;
  - colors given by thread count;
  - a scanned sheet and sheets with misprints.
- `draw_ribbons.py OUT [--ribbons FILE] [--names slug|title] [--size WxH] [--source specs,written,pictured,special]` draws them, with an `index.csv` listing each file and its source.

Nine sheets are left out because they are campaign streamers, a guidon or a neck band, not ribbons.

## Notes

- Icons are drawn with the `Svg.dll` that ships with Aurora, loaded from the Aurora folder.
- `Standard Symbols PS` is left out of the map font list, because Wine crashes drawing one of its characters.
- Transparency does not suit every color in Aurora. An alpha value is only written for colors that already have one or are set below 255.

## License

- Aurora Theme Manager is released under the [MIT License](LICENSE).

- The Medal Generator's letters and numerals are Courier Prime Bold, © 2015 The Courier Prime Project Authors, under the SIL Open Font License 1.1 (`Resources/MedalGenerator/CourierPrime-OFL.txt`), built into ATM.exe.

- Aurora Theme Manager was developed with the help of Claude (Anthropic) via Claude Code.


## Credits

- Aurora 4X is written by Steve Walmsley.

- Replacement icons come from [game-icons.net](https://game-icons.net), licensed under
[CC BY 3.0](https://creativecommons.org/licenses/by/3.0/).
