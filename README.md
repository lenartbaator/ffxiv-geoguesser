# FFXIV GeoGuesser (Dalamud plugin)

Host-only plugin to run a geoguesser event: prepare in advance, then monitor from the starting spot.

- **Event list** (start page): sortable list of events (click a column title); New, Copy (keeps settings and rounds, drops results) and Delete (with confirmation). Click an event to open it; "< Events" returns to the list. The cogwheel opens the separate **Settings** window (margin, zone requirement, points, reply tells; for the open event or the defaults for new events). `/geo settings` also opens it.
- **Prepare** (inside an event): add rounds (zone, X/Y, image link, notes), set margin/points, ready check. The Screenshot button captures the scene and opens a crop dialog (drag to select, optional 16:9/4:3/1:1 shape, Save cropped / Save full image / Cancel). Fill answers with "Use my position" (while scouting), zone picker + manual X/Y.
- **Live**: start/stop rounds; incoming tells are parsed, checked against the margin and ranked (first 3 correct win 3/2/1). Accept/Reject overrides.
- **Scoreboard**: per-round + total; copy Discord-ready text; CSV export.

- **Screenshots**: in Prepare, each round has a *Screenshot* button. It captures the game screen (without Dalamud windows) via Dalamud, saves a PNG to `<game screenshot folder>/GeoGuesser/<event name>/` and fills `Image link` with the path. In Live, *Copy URL* copies the link and *Copy Image* puts the image itself on the clipboard.

State is saved automatically and survives restarts. Not yet implemented: map-flag import, clickable map picker, auto-send chat.

## Build / test
```
dotnet test tests/GeoGuesser.Tests
dotnet build src/GeoGuesser
```
Load `src/GeoGuesser/bin/Debug/GeoGuesser.dll` via Dalamud Settings → Experimental → Dev Plugin Locations. Commands: `/geo`, `/geo settings`. Events are stored one file each in `<plugin config>/library`; older `session.json` and template files are imported on first start.

## UI preview (no game needed)
`tools/UiPreview` runs the real UI code (`src/GeoGuesser/Ui/`) in a desktop window with a fake host, so layout changes can be checked without starting FFXIV. It uses Hexa.NET.ImGui, so fonts and theme differ slightly from Dalamud.
```
dotnet run --project tools/UiPreview
```
The right-hand panel simulates incoming tells (correct, within margin, wrong place, wrong zone, not coordinates), loads a sample or empty event, plays 10 rounds and switches theme. Screenshot, Copy Image and reply tells are faked.

Render a PNG without interaction:
```
dotnet run --project tools/UiPreview -- --shot out.png --tab Live --scenario demo --width 900 --height 520
```
`--view list|event` (default list; event when `--tab` is given), `--settings` shows the Settings window, `--crop` opens the screenshot crop dialog with a fake image. `--tab` is `Prepare`, `Live` or `Scoreboard`; `--scenario` is `demo`, `done` or `empty`; `--scale` scales the UI.
UI code must only talk to the game through `IUiHost` (`src/GeoGuesser/Ui/IUiHost.cs`) so it keeps compiling in the preview.

## Releasing

Versions use the four-part Dalamud/.NET format `MAJOR.MINOR.BUILD.REVISION` (for example `0.2.0.0`). Tag a commit `vX.Y.Z.W` (for example `v0.2.0.0`) and push the tag. CI runs the tests, builds the Release plugin with that version and publishes `latest.zip` to a GitHub Release. Also set `AssemblyVersion` in `repo.json` to the same version so testers are offered the update; it must be higher than the installed one.

Testers add `https://raw.githubusercontent.com/lenartbaator/ffxiv-geoguesser/master/repo.json` under Dalamud Settings > Experimental > Custom Plugin Repositories, then install "GeoGuesser". The repository and releases must be public.
