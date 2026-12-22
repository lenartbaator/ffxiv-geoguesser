# GeoGuesser Plugin — Technical Design


## 1. Purpose and scope

A host-only Dalamud plugin for FFXIV that manages a "geoguesser" event. Players find a location shown in a Discord picture and `/tell` the host coordinates. The plugin parses and validates guesses, ranks the first three correct players per round, scores them, announces results and optionally replies to players.

In scope: event preparation, live monitoring, scoring, announcements, persistence, reply tells, screenshots and clipboard image copy.
Out of scope: player-side software, backend or multiplayer sync, posting to Discord automatically.

Platform priority: Windows 11 first, Linux (XIVLauncher.Core / Wine / Wayland) best effort.

## 2. Event flow

1. Prepare: the host builds an event in advance (rounds, answers, images, margin, points).
2. Live: the host stays at the start position, starts a round, and posts the image to Discord using Copy URL or Copy Image.
3. Players send tells; the plugin ranks the first 3 correct guesses; the host can override, reject or reply.
4. After about 10 rounds, the scoreboard gives per-round and total results, which the host announces or exports.

## 3. Technology

- C# / .NET 10, `Dalamud.NET.Sdk/15.0.0` (Dalamud API 15), ImGui via `WindowSystem`.
- xUnit tests for the Core library.

| Project | Role |
| --- | --- |
| `GeoGuesser.Core` | Pure logic with no Dalamud dependency: models, parser, scoring, session, announcer, storage |
| `GeoGuesser` | Plugin: DI services, chat, UI, screenshots, clipboard, chat sender |
| `GeoGuesser.Tests` | Unit tests |

## 4. Architecture

```
IChatGui.ChatMessage ──► Plugin (filter TellIncoming, resolve sender)
                              │ Submit(player, text)
                              ▼
                        Core.Session ── CoordParser ── Scoring
                              │
                              ▼
          MainWindow / SettingsWindow (ImGui) ──► EventLibrary ──► Storage (JSON)
                       │      │      │
          Announcer ◄──┘      │      └──► ScreenshotService / ClipboardImage
          (Discord text)      └──► ChatSender ──► UIModule.ProcessChatBoxEntry
```

### 4.1 Core

- **Models**: `EventDef` (name, rounds, `Margin`, `Points[3]`, `RequireZone`, `ReplyMode`, reply templates, `ReadyCheck()`), `RoundDef` (name, image link, notes, zone, X, Y), `Submission` (player, text, time, coordinates, distance, accepted, `Replied`), `RoundResult`, `StandingRow`, `ReplyMode { Off, Manual, Auto }`.
- **CoordParser**: tolerant parsing of `12.3, 14.5`, `x:12.3 y:14.5`, `(12.3 14.5)`, `Zone 9,5 11,2`; returns optional zone plus X/Y.
- **Scoring**: correct if the Euclidean distance is within `Margin` and the zone matches (when `RequireZone`). A given but wrong zone never counts.
- **Session**: round state machine and `Submit`/`Accept`/`Reject`/`PlaceOf`/`Standings`:
  - The first three correct submissions by arrival order take places 1 to 3.
  - A winner's later submissions in the same round are ignored.
  - Wrong guesses may be resubmitted.
  - Submissions while no round is open are ignored.
  - Host overrides recompute rankings.
- **Announcer**: Discord markdown for round and final results, CSV export, reply formatting with `{player} {place} {round} {rounds}`.
- **Session** additionally carries `Id` (Guid), `Created`, `Modified`, `RoundsPlayed` and `ResetResults()`.
- **EventLibrary**: the collection of events (`Session` objects). `Load`, `Add`, `Create` (from the defaults), `Copy` (settings and rounds, no results, name "X (copy)"), `Delete`, `UniqueName`, `Save`/`SaveAll`. One JSON file per event, `<id>.json`. A save only writes (and stamps `Modified`) when the serialized JSON changed. A null directory means in-memory (used by the preview tool).
- **Settings**: `Settings { EventDef Defaults }`, the defaults applied to new events (`settings.json`).
- **CropRect**: crop rectangle in image pixels: drag clamping to the image, optional fixed aspect ratio, move, UV conversion.
- **Storage**: atomic JSON read/write (`Serialize`, `Clone<T>`) in the plugin config directory.

### 4.2 Plugin

- **Chat capture**: `IChatGui.ChatMessage` filtered to `XivChatType.TellIncoming`. Every incoming tell updates `lastTellSender`.
- **Player resolution**: chat gives only an abbreviated name ("Lenart B.") with no world payload. The world is assumed to be the host's own, so cross-world players can't be resolved this way.
- **Reply routing** (`BuildTell`):
  1. If the target is the latest tell sender, use `/r <text>` (the game resolves the full name).
  2. Otherwise look for the full name among nearby players in `IObjectTable` (unreliable; players are out in the world).
  3. Otherwise print an error in game chat and send nothing.
  Routes are logged at Information level (`Tell sender: …`, `Reply route: …`).
- **ChatSender**: queue limited to 1 message per second, using `UIModule.ProcessChatBoxEntry` on the framework thread.
- **Map position**: `CurrentMapPosition` converts world to map coordinates (`Map` sheet `SizeFactor`/offsets) for "Use my position".

### 4.3 UI (`MainWindow`, `SettingsWindow`, `/geo`, `/geo settings`)

- **Shell** (`MainView`): header with New event, "< Events" back button and a cogwheel (drawn with `ImDrawList`, no icon font) that opens the Settings window. Shows the event list or, when `IUiHost.Current` is set, the `EventView`.
- **Event list**: sortable table (Name, Rounds, Progress, Created, Modified; default Modified descending; sort by clicking a header, marked ^/v), row click opens the event, Copy and Delete buttons per row, delete confirmation modal. Sorting is manual because ImGui's sort-spec API differs between the two bindings used.
- **Settings window** (`SettingsView`, hosted by `SettingsWindow`): edits either the open event or the defaults for new events: margin, require zone, points, reply mode and templates.
- **EventView, Prepare**: event name, settings summary, round editors (name, image link + Screenshot, notes, zone picker, X/Y, Use my position, Up, Remove), Add round, ready check; autosaves.
- **Live**: start/stop/next, answer, image link with **Copy URL** and **Copy Image**, elapsed time, podium, feed table (Time, Player, Text, Dist, OK as green Yes / red No, Reject/Accept, Send/Resend tell).
- **Scoreboard**: round × player matrix, totals, copy standings/final results, CSV export, reset.
- ✔/✘ glyphs are avoided in ImGui (missing from the default font); they appear only in Discord text.

### 4.4 Screenshots

`ScreenshotService.CaptureAsync` uses `ITextureProvider.CreateFromImGuiViewportAsync` (main viewport, captured before ImGui renders so the plugin UI is excluded) and returns an in-memory `IScreenshot`. The Screenshot button hides the window, captures, and opens a modal **crop dialog** (`CropView`): drag to select, drag inside to move, shapes Free/16:9/4:3/1:1, Save cropped / Save full image / Cancel. `IScreenshot.SaveAsync` writes the PNG; a crop is applied with `ITextureProvider.CreateFromExistingTextureAsync` (`Uv0`/`Uv1`) before `ITextureReadbackProvider.SaveToFileAsync`. Crop maths is in image pixels (`CropRect`), independent of UI scale.

- Output: `<FFXIV screenshot dir>/GeoGuesser/<event name>/`, with the dir read from `IGameConfig.System` key `ScreenShotDir`.
- The saved path is written to the round's "Image link".
- The game's native `ScreenShot` was rejected: under Wine it accepts requests but never writes a file.

### 4.5 Clipboard image

`ClipboardImage` copies the image for pasting into Discord.

- **Windows**: raw user32/kernel32 P/Invoke sets `CF_DIB` and the registered `PNG` format (WinForms `Clipboard` fails under Wine).
- **Wine/Linux** (detected via `ntdll!wine_get_version`): also pipes the PNG to `wl-copy` or `xclip`, since native Linux apps cannot see the Wine clipboard. Requires one of these tools.

## 5. Persisted data (simplified)

Files in `<plugin config>/`: `library/<id>.json` (one per event), `settings.json` (defaults for new events), `exports/` (CSV). On first start the older `session.json` and `events/*.json` templates are imported as events (`session.json` is renamed `session.json.imported`). Saving is deferred: `Save()` sets a dirty flag and `UiBuilder.Draw` flushes at most once per second; `Dispose` forces a flush.

```
EventDef { Name, Margin, Points[3], RequireZone, ReplyMode, ReplyTemplate, LateReplyTemplate,
           Rounds: [ RoundDef { Name, ImageLink, Notes, Zone, X, Y } ] }
Session  { Id, Created, Modified, Event, CurrentRound, Results: [ RoundResult { Submissions, Winners } ] }
```

## 6. Key decisions

| Decision | Rationale |
| --- | --- |
| Host-only, no backend | Players need nothing installed |
| Core separate from Dalamud | Unit-testable logic |
| Arrival order decides ranking | Matches event rules; deterministic |
| Margin in map units (default 2.0) | Matches in-game coordinates |
| Dalamud viewport capture, not native screenshot | Works on Windows and Wine |
| Raw clipboard P/Invoke plus Wine bridge | WinForms fails under Wine; Discord on Linux is native |
| `/r` preferred for replies | Full names are unobtainable from chat |
| Reply mode defaults to Off; sends rate-limited | Avoids spam and hint leakage |
| Event library, one file per event; Copy instead of templates | Events are reusable and a bad file loses only one event |
| Tells go to the event with an open round, even from the list view | Leaving the event view must not drop guesses |
| Screenshot captured in memory, then cropped on save | Host removes clutter and hints without an extra tool |

## 7. Known limitations and risks

- Replies to anyone but the latest sender rely on an unreliable nearby lookup; cross-world players can't be resolved.
- Chat sending uses unofficial game internals and may break on patches.
- Map-coordinate conversion is unverified on all maps (instances, housing).
- Windows 11 is untested; Linux testing covered screenshots, Copy Image and reply tells.
- Not implemented: map picker, `/mapflag` import, `/geo` subcommands (only `settings` exists), attempt limits.
- Only one live round at a time is supported across events.
- The crop dialog and the cropped save path are untested in-game.

## 8. Testing

- Unit: `dotnet test tests/GeoGuesser.Tests` (parser, scoring, session, announcer, event library, crop maths; 21 tests).
- UI: `dotnet run --project tools/UiPreview` (`--view list|event`, `--settings`, `--crop`, `--shot`).
- In-game (dev plugin, alt character): tell capture, sender resolution, coordinate accuracy, screenshot, clipboard, reply routing on Windows and Linux.

## 9. Build and distribution

- Build: `dotnet build src/GeoGuesser` (.NET 10 SDK).
- Custom plugin repo via `repo.json`; manifest `src/GeoGuesser/GeoGuesser.json`.
- CI (`.github/workflows/build.yml`): tests and a Release build on push to `master` and on pull requests; the packaged `latest.zip` is uploaded as an artifact. Pushing a tag `vMAJOR.MINOR.BUILD.REVISION` (Dalamud four-part version) also sets the build version from the tag and publishes `latest.zip` to a GitHub Release, which `repo.json` links to. `AssemblyVersion` in `repo.json` is bumped by hand per release.

## 10. Future work

Map picker, `/mapflag` import, `/geo start|stop|next|undo`, attempt limits, tie-breakers (more 1sts, then earliest time), Windows 11 verification.
