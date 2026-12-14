# Medal Generator (once AMG)

The Aurora Medal Generator, built into ATM (Scott: no separate exe). Opened from the Medals tab's "Medal Generator"
button (`Settings.Medals.cs` `OpenMedalGenerator`). The design notes in the old AMG repo's CLAUDE.md
(`../../AMG/CLAUDE.md`) still hold for seeds, metadata, generation and rendering; read them before changing those.
Never change how an existing seed decodes.

Differences from AMG:
- Every medal picture written is named "Medal-<md5>.png" (Scott): the MD5 of the file's bytes, lower-case hex as
  md5sum prints it (`Exporter.Md5Name`/`SaveNamed`): generator saves, Save As's suggestion, Randomize Colors / Re-roll
  and decorated copies. Never the seed; the seed lives in the PNG's metadata. Old AMG-<seed>.png names still read.
- The Maltese cross (Scott's picture: a cross pattée, straight arm ends, sides curving in to a narrow waist;
  `DeviceArt.Cross`) is the first device added since the seed format froze: it is written as kind 7 with index 0
  in `RibbonCode.Later` and no data. The skull and crossbones (Scott; `SkullAndCrossbones`: bones then skull, each part's
  Rim drawn before its Fill so the parts join under one outline) is index 1. Numerals over 9 and Roman numerals over 31 are
  later devices 2 and 3 with the value in the data bits (Scott: numbers typed in, several digits one device;
  `DevicePrompt` types text or a Roman numeral; `DeviceArt.Fits` keeps
  `TextPad` clear at each end of a row with a multi-character numeral, shrinking such numerals to fit (Scott;
  `TextScale`, not below `MinTextScale` 0.6; `Shapes` draws them at that scale and needs `framed`)). A symbol typed in with Text (Scott: letters, numbers
  and symbols) is later device 4 (`DeviceKind.Symbol`), its character code in the data bits; the menu offers Text and Roman
  Numerals (typed, `DevicePrompt`) and the other devices 1 to 5 at a time (`MaxAtOnce`). Further devices append to `Later` the
  same way; never reorder it. An older AMG
  reads it as an Unknown device and draws it from the picture's kept shapes.
- Dashed lines (Scott's pictures: one color, columns of short dashes of another; `Ribbon.Dashes`, `Generator.Dashed`,
  `RibbonRenderer.DrawDashes`, option `Dashes`/"Allow dashed lines", rolled from a stream of its own, `DashedShare` 3%) are
  seed format 3: format 2 plus the dashes after the diagonals. Only a ribbon with dashes is written in format 3, so older
  seeds are unchanged; an older AMG refuses a format-3 seed. Remix recolors the dashes as a slot touching every stripe.
- Duplicates (Scott; `Settings.Medals.cs` "De-duplicating"): `DedupeAvailableMedals` runs in `LoadImageTab` for the
  Medals tab: pictures with the same pixels (`PixelHash`, cached by size and time) unused by ATM's medals and saved games are deleted, keeping one if none is used; never
  a used one, nothing if the saves can't be read. `DedupeExtraMedals` (each folder under Extra Graphics\Medals on its
  own, identical bytes only: Real Medals has 42 pixel-identical pairs of different awards; keeps the Medal-<md5> name) runs when the Medals tab is built and before the generator opens.
- `MainForm.DeviceMenu` (used by ATM): device type first, then metal; each click adds one device at the end of the
  row (Scott: devices are independent, no "how many"; order is kept in the seed). `Ribbon.Put` is no longer used by it.
- Game link (Scott; `Settings.Medals.cs` "The game's medals", `Medals.cs` `GameRaces`/`GameMedals`, read-only
  AuroraDB.db): `MedalGameLink` ("game:race" in ATM.config) set by Read Medals from Game. While linked, `SetRibbon`
  calls `SwapRibbon` (files trade pictures; Undo pairs them via `SwapWith` history names) and edits from Selected
  Medals use `GameFilesFor` (in place, warning on shared game files) instead of `OwnCopies`.
- Device edits from Available Medals (`ChangeDevices` with no owners) also change medals' copies of the same ribbon
  (`WithMedalCopies`, matched by `RibbonKey`: the AMG code, or plain-pixel MD5 plus devices), Scott's request.
- `Host.cs` replaces AMG's Program: data in ATM's folder, saves to `ATM\Extra Graphics\Medals`, config
  `ATM\Medal Generator.config`. No command line.
- "Locked" is "Selected" in the UI (code still says Locked). Clicks toggle, Shift range, drag box, Ctrl+A, arrows
  (`TileGrid`). Count may exceed 2,000 for selected ribbons (`Limit`).
- On opening, top-level PNGs of `Extra Graphics\Medals` come in selected (`ImportSaved`); on closing it offers to add
  the selected ribbons to Available Medals (`OfferToAvailable`, through ATM's `ImageFolder.Import`).
- Devices are not in the generator's menu: ATM's medal panels have them (`Settings.Medals.cs` "Changing ribbons"
  region: Randomize Colors, Re-roll Ribbon, Devices via `MainForm.DeviceMenu`, Undo), on both Active Medals and
  Available Medals; double-click remixes in both. Scott: every medal has its own picture (`SetRibbon` copies a picture
  another medal uses via `CopyMedalFile`; edits from Active Medals call `OwnCopies` first), and Randomize, Re-roll and
  devices change the picture IN PLACE (`WriteRibbon`); no de-duping. A picture with devices or a frame has a copy in
  `Extra Graphics\Medals\Decorated` as Medal-<md5>.png (`SyncDecorated`: the old content's copy goes unless another
  medal picture still has it). Undo is per picture, so per medal (Scott: undoing one medal's change must not need the
  others undone first): `ribbonUndo` maps each file to its earlier versions; a `RibbonStep` gathers the old bytes while
  a change runs and `FinishStep` files each altered picture's under its name. Undo re-syncs Decorated. `Decorator.cs`: an AMG picture is re-rendered
  whole; any other picture gets the frame and devices drawn over its opaque box, with the undecorated picture kept as
  "base" (base64 PNG) and "source" in the AMG metadata; removing the last device writes the base back byte for byte.
