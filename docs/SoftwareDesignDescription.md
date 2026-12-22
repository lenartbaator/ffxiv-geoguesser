# Software Design Description — GeoGuesser Plugin


Structure follows IEEE 1016. Status: **draft for review**. Complements `docs/TechnicalDesign.md` (which is shorter and more narrative).

## 1. Introduction

### 1.1 Purpose
Describes the design of the GeoGuesser plugin so it can be reviewed before further development. Audience: the plugin author and reviewers.

### 1.2 Scope
A host-only Dalamud plugin for Final Fantasy XIV. It manages a "geoguesser" event: players find a location shown in a Discord picture and `/tell` the host coordinates. The plugin captures the tells, validates them, ranks the first three correct players per round, scores rounds, produces announcement text, and optionally replies to players.

Out of scope: any player-side software, a backend or network service, automatic posting to Discord.

### 1.3 Definitions
| Term | Meaning |
|---|---|
| Dalamud | Plugin framework injected into FFXIV by XIVLauncher |
| Host | The person running the event (the only plugin user) |
| Round | One location to find |
| Margin | Allowed distance (map units) between a guess and the answer |
| Podium | The first three correct players in a round |
| Map units | The coordinates shown in-game (for example 12.3, 14.5) |
| Wine | Windows compatibility layer used by XIVLauncher.Core on Linux |

### 1.3 References
- Dalamud API 15 (`Dalamud.NET.Sdk/15.0.0`), .NET 10
- `docs/TechnicalDesign.md`, `README.md`

## 2. Context and constraints

### 2.1 Event rules (requirements source)
1. Players gather at a start position (normally an FC house).
2. The host posts a picture of the target place in Discord.
3. Players search and send coordinates to the host in a tell.
4. The first three players with correct coordinates (within a margin) win 1st, 2nd and 3rd for that round.
5. Normally 10 rounds are played.
6. Total score and per-round score are calculated at the end and winners are announced.

### 2.2 Functional requirements
| ID | Requirement |
|---|---|
| FR0 | Keep a sortable list of events; create, copy (without results) and delete them; open an event to prepare and run it. |
| FR1 | Prepare an event in advance: name, margin, points, rounds (name, image link, notes, zone, X/Y). |
| FR2 | Take an in-game screenshot for a round, optionally crop it before saving, save it to `<screenshot folder>/GeoGuesser/<event name>/`, and put the path in "Image link". |
| FR3 | Set a round's answer from the host's current position and/or a zone list. |
| FR4 | Check that all rounds are ready (answer and image present). |
| FR5 | Reuse an earlier event by copying it. |
| FR6 | Start, restart and stop rounds; monitor incoming tells live. |
| FR7 | Parse coordinates from free-text tells. |
| FR8 | Rank the first three correct players per round; the host can accept or reject manually. |
| FR9 | Live view offers Copy URL and Copy Image (image to clipboard, pasteable into Discord). |
| FR10 | Optionally reply to a correct guesser by tell, automatically or manually, with editable templates. |
| FR11 | Show per-round and total scores; copy standings and final results; export CSV. |
| FR12 | State survives game and plugin restarts. |
| FR13 | Settings (margin, zone requirement, points, reply tells) are edited in a separate window opened by a cogwheel; defaults for new events can be set there. |

### 2.3 Non-functional requirements and constraints
- **NFR1 Platform:** Windows 11 is the priority target; Linux (XIVLauncher.Core under Wine, Wayland, native Discord) must work where possible.
- **NFR2 Safety:** chat sending is rate-limited and off by default.
- **NFR3 Testability:** scoring and parsing have no Dalamud dependency and are unit-tested.
- **NFR4 Iteration speed:** the UI can be previewed outside the game.
- **NFR5 Privacy:** no network access except fetching an image URL for Copy Image; no data leaves the machine.
- **Constraint:** chat provides only an abbreviated sender name for tells (see 6.3).

## 3. Architecture

### 3.1 Decomposition
```
┌────────────────────────────── GeoGuesser (plugin, Dalamud) ──────────────────────────────┐
│ Plugin ─ implements IUiHost ─ chat capture, reply routing, map position, persistence      │
│ MainWindow, SettingsWindow (Dalamud Windows) ──► Ui/MainView, SettingsView (ImGui)        │
│        MainView ► EventView ► CropView                    ◄── Ui/IUiHost                  │
│ ScreenshotService   ClipboardImage   ChatSender                                          │
└───────────────────────────────────────┬──────────────────────────────────────────────────┘
                                        ▼
┌──────────────── GeoGuesser.Core (no Dalamud dependency) ────────────────┐
│ Models  CoordParser  Scoring  Session  Announcer  Storage               │
│ EventLibrary  Settings  CropRect                                         │
└──────────────────────────────────────────────────────────────────────────┘

tools/UiPreview: FakeHost : IUiHost + MainView/SettingsView (compiled against Hexa.NET.ImGui)
tests/GeoGuesser.Tests: xUnit tests of Core
```

### 3.2 Module responsibilities
| Module | Responsibility |
|---|---|
| `GeoGuesser.Core` | Domain model, parsing, scoring, round state machine, text generation, event library, crop maths, JSON persistence |
| `GeoGuesser/Plugin.cs` | Dalamud wiring, `/geo` command, chat events, sender resolution, reply routing, map-coordinate conversion, library and settings persistence (throttled), implements `IUiHost` |
| `GeoGuesser/Ui/MainView.cs` | Shell: header, cogwheel, sortable event list, delete confirmation |
| `GeoGuesser/Ui/EventView.cs` | Prepare, Live and Scoreboard tabs of the open event, and the crop dialog host |
| `GeoGuesser/Ui/SettingsView.cs` | Settings UI for the open event or the defaults |
| `GeoGuesser/Ui/CropView.cs` | Crop selection UI over a captured screenshot |
| `GeoGuesser/Ui/IUiHost.cs` | Boundary between UI and environment |
| `GeoGuesser/MainWindow.cs`, `SettingsWindow.cs` | Thin Dalamud `Window`s hosting `MainView` and `SettingsView` |
| `ScreenshotService` | Captures the game scene into memory (`IScreenshot`); saves it as PNG, optionally cropped |
| `ClipboardImage` | Puts an image on the clipboard (Windows and Wine/Linux paths) |
| `ChatSender` | Rate-limited queue that sends chat commands on the framework thread |
| `tools/UiPreview` | Desktop harness to see and interact with the UI without the game |

### 3.3 Technology choices
| Choice | Reason |
|---|---|
| C# / .NET 10, Dalamud SDK 15 | Required by the framework |
| Core separate from plugin | Unit-testable logic |
| `IUiHost` interface | The UI can run in the preview tool and in the game |
| System.Text.Json | Simple, human-readable persistence |
| Raw Win32 clipboard P/Invoke | WinForms clipboard fails under Wine |

## 4. Data design

### 4.1 Entities
| Entity | Key fields |
|---|---|
| `EventDef` | `Name`, `Margin` (2.0), `Points[3]` (3/2/1), `RequireZone` (true), `ReplyMode` (Off), `ReplyTemplate`, `LateReplyTemplate`, `Rounds` |
| `RoundDef` | `Name`, `Zone`, `TerritoryId`, `X`, `Y`, `ImageUrl`, `Notes`, `MarginOverride` (not exposed in the UI) |
| `Session` | `Id`, `Created`, `Modified`, `Event`, `Results[]`, `CurrentRound` |
| `EventLibrary` | `Events` (list of `Session`); create, copy, delete, unique names, save |
| `Settings` | `Defaults` (`EventDef` applied to new events) |
| `CropRect` | `X`, `Y`, `W`, `H` in image pixels |
| `RoundResult` | `Started`, `Closed`, `StartedAt`, `Submissions`, `Winners` (ordered) |
| `Submission` | `Player`, `Raw`, `X`, `Y`, `Zone`, `Distance`, `Correct`, `ZoneMismatch`, `Overridden`, `Replied`, `Time` |
| `StandingRow` | `Player`, `Total`, `PerRound[]`, `Firsts` |
| `ReplyMode` | `Off`, `Manual`, `Auto` |

### 4.2 Persistence
Location: Dalamud plugin config directory.
- `library/<id>.json`: one `Session` (event definition plus results) per event.
- `settings.json`: `Settings` (defaults for new events).
- `exports/<event>-results.csv`: CSV export.
- Migration on first start (no `library` folder): `session.json` becomes an event and is renamed `session.json.imported`; each `events/*.json` template with rounds becomes an event.

Saving is deferred: edits call `Save()`, which sets a dirty flag; a flush at most once per second writes only events whose JSON changed (stamping `Modified`) and `settings.json` if changed. Dispose forces a flush.

Writes go to a `.tmp` file that is then moved over the target to avoid half-written files. Loading falls back to an empty object on missing files. A corrupt event file is logged and skipped; the other events still load.

## 5. Component design

### 5.1 CoordParser
Input: free text. Output: optional zone plus X and Y. Accepts decimal points or commas, parentheses, `x:`/`y:` labels, and surrounding text. Text without two numbers is not a submission.

### 5.2 Scoring
A submission is correct when:
1. distance = sqrt((x−X)² + (y−Y)²) ≤ margin, and
2. the zone matches (case-insensitive) when `RequireZone` is set and the player gave a zone. A zone that is given but wrong is never correct (`ZoneMismatch`).

### 5.3 Session (round state machine)
```
Idle ──StartRound(i)──► Open ──StopRound / StartRound(j)──► Closed
              ▲                    │
              └──── restart ◄──────┘
```
- `Submit(player, text, now)`:
  - ignored if no round is open or the text has no coordinates;
  - ignored if the player already has a podium place this round;
  - otherwise a `Submission` is recorded; if correct, the player is appended to `Winners`, capped at the number of point slots;
  - wrong answers may be resubmitted.
- `Accept` / `Reject` override a result; winners are recomputed in arrival order.
- `PlaceOf` returns the 1-based place or 0.
- `Standings` sums points per player; ties break on number of 1st places, then name.
- Starting a round replaces that round's earlier results.

### 5.4 Announcer
Generates Discord markdown for a round result, current standings, final results (with medals), CSV, and the reply text. Reply placeholders: `{player}` (name without world), `{place}` (1st/2nd/3rd), `{round}` (1-based), `{rounds}`. Podium places use `ReplyTemplate`; a correct guess outside the podium uses `LateReplyTemplate`.

### 5.5 Plugin — chat capture
- Subscribes to `IChatGui.ChatMessage` for incoming tells (always on, even with the window closed).
- Resolves the sender (see 6.3), remembers it as `lastTellSender`, and submits to the session if a round is open.
- If the guess is correct and `ReplyMode` is `Auto`, queues a reply.

### 5.6 Plugin — reply routing and ChatSender
1. Target equals the latest tell sender: send `/r <text>`.
2. Otherwise look up the full name among nearby players and send `/tell Full Name@World <text>`.
3. Otherwise print an error in game chat and send nothing.

`ChatSender` runs at most one entry per second on the framework thread and marks the submission `Replied` after success. Routes are logged (`Reply route: …`).

### 5.7 ScreenshotService
`CaptureAsync` captures the main ImGui viewport texture before the plugin overlay renders and returns an in-memory `IScreenshot` (width, height, draw, `SaveAsync(event, name, crop)`). `EventView` hides the window for the capture and restores it afterwards, then opens the crop dialog (5.9). `SaveAsync` writes a PNG to `<ScreenShotDir>/GeoGuesser/<event>/round-N.png`; with a crop it first creates a cropped texture through UV coordinates. `ScreenShotDir` is read from the game configuration.

### 5.8 ClipboardImage
- Load bytes from a local file or an HTTP(S) URL.
- Windows: set `CF_DIB` and the registered `PNG` format through user32/kernel32.
- Wine/Linux (detected via `ntdll!wine_get_version`): additionally pipe the PNG to `wl-copy` or `xclip` so native apps can paste it.

### 5.9 UI (`MainView`, `EventView`, `SettingsView`, `CropView`)
See section 7. `CropView` shows the image scaled to fit, tracks the drag in image pixels via `CropRect.FromDrag`/`Moved`, dims the outside area and offers shapes Free, 16:9, 4:3 and 1:1. Without a selection only "Save full image" is possible.

### 5.10 UI preview tool
`tools/UiPreview` compiles `src/GeoGuesser/Ui/*.cs` with the `UI_PREVIEW` define against Hexa.NET.ImGui. `FakeHost` implements `IUiHost` with an in-memory `EventLibrary` of sample events and simulated tells, plus fake screenshot, clipboard and position. A simulator panel injects tells and loads sample data. A `--shot` mode renders one frame offscreen to a PNG; `--view list|event`, `--tab`, `--scenario`, `--settings` and `--crop` select what is shown. Rule: UI code may reach the environment only via `IUiHost`.

## 6. Key design decisions and rationale

### 6.1 Host-only
Players need nothing installed. All state lives with the host.

### 6.2 Dalamud viewport capture instead of the game screenshot
The game's own screenshot call was accepted but never produced a file under Wine. Capturing the viewport works on both platforms.

### 6.3 Sender identity
Chat gives only an abbreviated sender ("Lenart B.") with no world payload, and players are usually far from the host, so a nearby lookup fails. The design therefore prefers `/r`, which the game resolves itself. Consequences:
- automatic replies work reliably only for the most recent sender;
- the world used for the display name is assumed to be the host's world;
- a reply to anyone else may be refused and the host is told in chat.

### 6.4 Arrival order ranks players
Matches the event rules; ties cannot occur.

### 6.5 Reply mode defaults to Off
Prevents unwanted chat output and accidental hints.

### 6.6 UI behind `IUiHost`
Enables the preview tool and keeps game-specific code out of the layout code.

### 6.7 Event library instead of one session plus templates
A single live session made it awkward to keep several events. Each event now owns its definition and results, and Copy replaces templates (copy keeps settings and rounds but not results). Tells go to the event with an open round, so leaving the event view during play does not lose guesses.

### 6.8 Settings in their own window
Keeps the event view focused on preparing and running rounds. The window edits either the open event or the defaults for new events. The cogwheel is drawn with `ImDrawList` because the default font has no icon glyphs. Event list sorting is implemented manually because the sort-spec API differs between the Dalamud and Hexa bindings.

### 6.9 Crop before saving
The capture is held in memory so the host can remove clutter and hints before the image is stored. Crop maths is in image pixels, so it is independent of UI scale.

## 7. User interface design

### 7.1 Windows
"GeoGuesser", opened with `/geo` or the plugin main-UI button; default 760×520. "GeoGuesser Settings", opened with the cogwheel, the plugin config button or `/geo settings`. The window inherits the user's Dalamud theme. Only explicit colours are used: green "Yes" and red "No". Symbol glyphs are avoided because the default ImGui font lacks them.

### 7.2 Views
**Event list** (start page): header with New event and the cogwheel; table with Name, Rounds, Progress, Created, Modified (click a header to sort, default Modified descending); clicking a row opens the event; Copy and Delete buttons per row (Delete asks for confirmation). Inside an event a "< Events" button returns to the list.

**Settings window**: choose between the open event and the defaults for new events; margin, require zone, points for 1st–3rd, reply mode (Off/Manual/Automatic) with two text templates and a placeholder hint.

**Crop dialog**: modal over the event view after Screenshot; image preview with drag selection, shape radio buttons, selection size text, Save cropped, Save full image, Cancel.

**Prepare**: event name; settings summary line; Add round, Ready check; status text; one collapsible editor per round (name, image link plus Screenshot, notes, zone plus Pick zone, X/Y, Use my position, Up, Remove, filterable zone list). Changes autosave.

**Live**: Start/Restart/Stop round; header (round n/N, open/closed, answer); image link with Copy URL and Copy Image; status; elapsed time; podium; Copy round result; feed table with columns Time, Player, Text, Dist, OK (Yes/No), and actions (Reject or Accept, Send/Resend tell, "replied").

**Scoreboard**: matrix of players × rounds with totals; Copy standings, Copy final results, Export CSV, Reset results.

### 7.3 Typical flow
Event list → New or Copy event (or open one) → Prepare rounds (Screenshot → crop → save) → Ready check → Live: start round → Copy Image or Copy URL → post in Discord → watch tells → Stop → Copy round result → repeat → Scoreboard → Copy final results.

### 7.4 Known layout issues (from previews)
- Live feed: Text and Player columns are truncated.
- Scoreboard: player names truncated.
- Prepare: input labels appear to the right of fields.

## 8. Error handling
| Situation | Behaviour |
|---|---|
| Screenshot folder not configured, capture or save fails | Status message in the UI and an error log |
| Copy Image fails | Status message and an error log |
| Reply target unknown | Chat error line, nothing sent |
| Event file unreadable | Error logged; that file is skipped |
| Tell not parseable as coordinates | Ignored silently |
| Persist failure | Logged; the UI continues |

## 9. Platform considerations
| Area | Windows 11 | Linux (Wine) |
|---|---|---|
| Screenshot | Dalamud viewport capture | Same (verified) |
| Clipboard image | Win32 DIB + PNG | Plus `wl-copy`/`xclip` bridge (verified with discord-canary) |
| Reply tell | `/r` or `/tell` | Same (verified at user level) |
| Paths | Windows paths from game config | Wine paths from game config |
| Preview tool | Should work (GLFW/OpenGL), untested | Verified on Sway/Wayland |

## 10. Testing and verification
- **Unit tests** (21): parser, scoring, session, announcer, event library, crop maths.
- **UI**: preview tool for interactive and screenshot checks.
- **In-game**: dev plugin with an alt character: tell capture, map coordinates, screenshot, clipboard, reply routing.
- **Not yet verified:** the event list and Settings flow in-game, the crop dialog and cropped save in-game, Windows 11 behaviour, map-coordinate accuracy on all maps (instances, housing), `/r`-first routing after the latest change, tell capture from several players.

## 11. Risks and open points
| # | Item | Impact |
|---|---|---|
| 1 | Chat sending uses game internals that may change in patches | Replies stop working |
| 2 | Replies to non-latest senders unreliable; cross-world players unresolvable | Manual reply needed |
| 3 | Map-coordinate conversion unverified in all zones | Wrong "Use my position" |
| 4 | No Windows 11 test yet | Unknown regressions |
| 5 | Only one live round at a time across events | A second open round is stopped when another starts |
| 6 | Unused `MarginOverride` in the model | Dead field |
| 7 | UI layout issues listed in 7.4 | Usability |

Not implemented: clickable map picker, `/mapflag` import, `/geo` subcommands, attempt limits.

## 12. Traceability
| Requirement | Design element |
|---|---|
| FR0, FR5 | `MainView`, `EventLibrary` (`Create`, `Copy`, `Delete`) |
| FR1, FR4 | `EventView` Prepare tab, `EventDef.ReadyCheck`, `Storage` |
| FR13 | `SettingsView`, `SettingsWindow`, `Settings` |
| FR2 | `ScreenshotService`, `IUiHost.CaptureAsync`, `IScreenshot`, `CropView`, `CropRect` |
| FR3 | `Plugin.CurrentMapPosition`, `IUiHost.Zones` |
| FR6, FR8 | `Session`, EventView Live tab |
| FR7 | `CoordParser` |
| FR9 | `ClipboardImage`, EventView Live tab |
| FR10 | `Announcer.Reply`, `Plugin` routing, `ChatSender` |
| FR11 | `Session.Standings`, `Announcer`, EventView Scoreboard tab |
| FR12 | `Storage`, `EventLibrary`, `Plugin.Save`/flush |
| NFR1 | Section 9 |
| NFR3, NFR4 | Core separation, `IUiHost`, `tools/UiPreview` |

## 13. Review questions
1. Should the margin be configurable per round (the model already has `MarginOverride`)?
2. Is the tie-break (more 1st places, then name) acceptable?
3. Is Copy (settings and rounds, no results) enough, or are separate reusable templates still wanted? Should events be archivable instead of deleted?
4. Is `/r`-only reliability acceptable, or should a full-name fallback exist (for example the host typing the full name)?
5. Should the plugin stay out of the Dalamud theme, or get its own style?
