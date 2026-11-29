# Architecture: your booth app (a rebuild of LumaBooth for Windows' core session loop)

Working name until `/replica-brand`: **Booth**.

This is an offline Windows kiosk app for one booth, run by one operator. The
pack's default stack (Next.js, Supabase, Stripe, Vercel) doesn't fit a kiosk
that drives a camera and a printer. There are no users to sign in, no payments,
no email and no server. So every web layer is either replaced with its desktop
equivalent or dropped.

## Stack

| layer | choice | why |
| --- | --- | --- |
| runtime | .NET 10 (LTS) + C# | first-class Windows printing and P/Invoke for Canon's C SDK, one language for everything |
| UI | WPF, full-screen borderless window | mature, touch-capable, GPU-composited, so live view at 30 fps is easy with `WriteableBitmap` |
| styling | XAML resource dictionaries generated from replica-design's tokens | the desktop version of "tokens only" |
| camera: Canon | Canon EDSDK via P/Invoke, under your own Canon developer registration | official, free SDK: remote shutter, live view, download to PC |
| camera: webcam | FlashCap (MIT, Media Foundation / DirectShow) | lets you build and test the whole loop without a DSLR |
| imaging | SkiaSharp | fast compositing at 300 dpi, PNG overlays with alpha, rotation |
| database | SQLite (`Microsoft.Data.Sqlite` + Dapper), WAL mode | one local file, no service to run, survives power loss |
| printing | `System.Drawing.Printing.PrintDocument` to the Windows driver, `System.Printing.PrintQueue` for status | the DNP/Citizen dye-sub drivers expose paper sizes, including the 2-inch cut, through the standard driver |
| auth | operator PIN, PBKDF2-hashed in `app_settings` | the only "user" is you |
| kiosk lock | topmost borderless window + low-level keyboard hook (Windows key, Alt+Tab, Alt+F4) + dedicated Windows account that signs in automatically and launches the app | an in-app lock covers the guests; the OS account covers everything else |
| jobs | in-process `PeriodicTimer` services | no queue infrastructure for one machine |
| logs | Serilog, rolling files in `%ProgramData%\snapYOshot\logs` | needed when a camera drops at 11 pm |
| tests | xUnit; camera and printer behind interfaces with fakes | the session state machine can be tested with no hardware |
| packaging | `dotnet publish` self-contained, single file, plus an Inno Setup installer | copy to the booth laptop, no runtime install |
| payments, email, hosting | none | out of scope for an in-house, offline booth |

**Solution layout**

```
Booth.Core      session state machine, compositor, settings rules. No Windows UI or SDK types.
Booth.Devices   ICamera (CanonCamera, WebcamCamera, FakeCamera), IPrinter (WindowsPrinter, FakePrinter)
Booth.Data      SQLite repositories, migrations (schema.sql is migration 001), file store
Booth.App       WPF shell, guest screens S01-S08, operator screens S09-S16, kiosk lock
Booth.Tests     state machine, compositor golden images, repositories, settings validation
```

**Files on disk**, one folder per event under `app_settings.data_root`:

```
D:\BoothData\2026-11-29_smith-wedding\
  originals\  {session}_{slot}_{take}.jpg     every take, retakes included
  prints\     {session}.jpg                    the composed layout, print-ready at 300 dpi
  layouts\    {layout}.png                     overlays
  booth.db.bak                                 copy of the database at event close
```

## Schema

Tables: 8. Access rules: none in the database. There is one local operator,
so the app checks the PIN before any operator command (see API). Full SQL is
in `replica/schema.sql`. It has been loaded into SQLite 3.53 and tested: every
constraint below rejects bad data.

| table | holds |
| --- | --- |
| app_settings | singleton: PIN hash, camera, printer, data folder |
| events | name (any characters), folder slug, which one is active |
| event_settings | countdowns, review time, retakes, mirror, auto-print, copies, timeouts, theme |
| layouts | size, dpi, cut mode, background colour, overlay |
| placeholders | slot 1-4, position, size, rotation, z-order |
| sessions | one guest run: status, shots needed, retakes used, composite path |
| photos | each take of each slot, with which take is current |
| print_jobs | auto / guest / reprint, copies, Windows job id, status |

Constraints the recon calls for, enforced by the database rather than the UI:

- **One active event:** partial unique index `events_one_active`.
- **At most 4 photos per layout:** `slot between 1 and 4` + `unique (layout_id, slot)`.
- **One live session at a time:** partial unique index `sessions_one_live`.
  A double tap on Start cannot begin two sessions.
- **One current take per slot:** `photos_current`. Retakes keep the earlier
  file but only one take counts.
- **A session is auto-printed once:** `print_jobs_one_auto`. If the end screen
  fires twice, you still get one print.
- **No ready session without a composite file:** a check on `sessions`.
- **Strip cut only on 4x6 media:** a check on `layouts`.
- **Deleting an event never silently deletes guest photos:**
  `sessions.event_id ... on delete restrict`. Deleting an event is an explicit
  command that removes the sessions and the folder after a confirmation.

Times are stored as UTC ISO-8601 text. Foreign keys are switched on for every
connection (`PRAGMA foreign_keys = ON`).

## API

There is no HTTP API. These are in-process commands on `Booth.Core` services,
the desktop version of routes. "Operator" means the PIN was entered in the
last 10 minutes; "guest" means anyone at the screen.

| command | does | who | input | output | flow |
| --- | --- | --- | --- | --- | --- |
| `Session.Start` | creates a session for the active event and layout, starts countdown 1 | guest | layout id (optional) | session | F01 |
| `Session.Capture` | fires the shutter for the current slot, downloads, saves the original | system (countdown end) | session, slot | photo | F01 |
| `Session.Advance` | after the review time, moves to the next slot or to composing | system | session | next state | F01 |
| `Session.Retake` | marks the current take not current, restarts that slot's countdown | guest | session | state | F02 |
| `Session.Compose` | renders the layout at its dpi (strip duplicated if cut), writes the print file | system | session | composite path | F01 |
| `Session.Finish` | ends the session, returns to S01 | guest / timeout | session | | F01 |
| `Session.Abandon` | idle timeout or crash recovery: keeps the photos, marks the session abandoned | system | session, reason | | F01 |
| `Print.Queue` | sends the composite to the Windows printer with the copy count | system (auto) / guest / operator | session, reason, copies | print job | F01, F05 |
| `Print.Cancel` | cancels a queued job | operator | job | | F05 |
| `Gallery.List` | sessions of an event, newest first | operator | event, page | sessions | F05 |
| `Events.Create` / `Rename` / `Delete` / `Activate` | event management; delete asks for confirmation and removes the folder | operator | name / id | event | F03 |
| `EventSettings.Save` | validates and saves timings, print and timeout settings | operator | settings | settings or errors | F03 |
| `Layouts.Create` / `Save` / `Duplicate` / `Delete` | layout editor; Save replaces placeholders in one transaction | operator | layout + placeholders | layout | F03 |
| `Layouts.ImportOverlay` | copies a PNG into the event folder, checks its size matches the layout at its dpi | operator | file | overlay path, warnings | F03 |
| `Layouts.Preview` | composes the layout with sample photos | operator | layout | image | F03 |
| `Camera.List` / `Select` / `Test` | find cameras, pick one, test shot | operator | kind, id | status, test image | F03 |
| `Printer.List` / `Select` / `TestPrint` | Windows printers, pick one, print the layout preview | operator | name | status | F03 |
| `Security.SetPin` / `VerifyPin` | set or check the operator PIN; 5 wrong tries = 60 s wait | operator / anyone | PIN | ok | F03, F06 |
| `Booth.Lock` / `Unlock` | lock screen with heading, message, optional auto-unlock time | operator / PIN | message, seconds | | F04 |
| `Kiosk.Exit` | leaves full screen and the keyboard hook | operator | | | F06 |

That's 32 commands across 20 rows.

Device events in (the desktop version of webhooks): `Camera.Connected`,
`Camera.Disconnected`, `Camera.LiveViewFrame`, `Camera.ShotDownloaded`,
`Printer.JobStatusChanged`, `Printer.Error` (out of paper or ribbon, offline).
Events out: none.

Jobs:

| job | schedule | does |
| --- | --- | --- |
| print-status | every 2 s while a job is open | polls `PrintQueue`, updates `print_jobs`, raises a printer error on S06/S07 and alerts the operator |
| camera-watchdog | every 1 s while an event runs | detects a dropped camera, reconnects with backoff, pauses S01 with a "one moment" screen |
| idle-timeout | per screen | S03-S06 return to S01 after `idle_timeout_s` / `end_screen_s` |
| startup-recovery | at launch | sessions left `capturing`/`composing` become `abandoned` (recomposed if every slot has a photo); `queued` print jobs are checked against the spooler |
| disk-space | every 5 min | warns the operator below 5 GB free on the data drive |
| backup | at event close and every 2 h | copies `booth.db` into the event folder |

## The parts that bite

- **Camera disconnects mid-session:** the most common failure in the
  original's own release notes. The state machine must treat "no image within
  N seconds of the shutter" as a normal state. Retry once, then offer a retake
  or abandon. Never hang on a black screen.
- **EDSDK threading:** Canon's SDK calls must run on one thread with a message
  loop. Wrap it in a dedicated STA thread with a command queue. Live view
  frames are copied out and handed to the UI thread.
- **Printing:** dye-sub drivers name their sizes differently per model (the
  2-inch cut is a paper size or a driver option). Pick the size by name from
  `PrinterSettings.PaperSizes` on the operator screen and store it; never
  hard-code it. Spooler status is coarse, so detect out-of-ribbon from the
  queue's error state, and test with the real printer early.
- **Idempotency:** a double tap on Start, Print or Retake must be a no-op. The
  database indexes above are the backstop; the buttons also disable on the
  first tap.
- **Races:** a guest taps Retake while the shot is still downloading; a new
  session starts while the previous one is still printing. One session state
  machine, one live session (enforced), and a print queue that runs separately.
- **Time zones:** store UTC, name event folders by local date. A wedding that
  runs past midnight stays in one folder because the folder belongs to the
  event, not to the day.
- **File sizes:** shoot JPEG, not RAW (about 8-12 MB a shot at 24 MP, so
  4 shots and 1 composite is about 50 MB a session). 300 sessions is about
  15 GB. Hence the disk-space job.
- **Offline:** everything works with no network. Nothing in the loop calls
  the internet.
- **Kiosk escapes:** Windows key, Alt+Tab, Ctrl+Alt+Del, edge swipes, the
  touch keyboard, Windows Update restarts, sleep. The app covers the first
  few; the booth's Windows account settings (no sleep, active hours, edge
  swipes off) cover the rest. Make this a checklist for replica-deploy.
- **Guest photos are personal data:** keep them in the event folder only,
  delete the event folder when you no longer need it, and say in your client
  contract how long you keep them.
- Not applicable: rate limits, search, realtime, email deliverability,
  multi-tenancy.

## Build order

1. **Vertical slice: one tap to a print, with a webcam.**
   Screens S01, S03, S04, S05, S06. Tables: all 8 (one seeded event, one
   hard-coded 4x6 layout with 4 placeholders). Commands: `Session.Start`,
   `Capture`, `Advance`, `Compose`, `Finish`, `Print.Queue` (auto) to the
   default printer or Microsoft Print to PDF. Ugly is fine. This proves the
   state machine, compositing and printing.
2. **Must-haves.**
   - Devices: Canon EDSDK camera with live view (S13), camera-watchdog,
     startup-recovery.
   - Operator: S09 events, S10 capture settings, S11 layout editor (overlay,
     placeholders, rotate, exact sizes), S14 print settings with the strip cut.
   - Kiosk: S15 PIN, full screen, keyboard hook, `Kiosk.Exit`.
   - Idle timeouts, end screen back to start.
3. **Should-haves.** Retake with a per-session limit (F02), guest copies with a
   max, S16 gallery and reprint (F05), S08 lock screen (F04), print-status
   errors shown to the operator, S12 screen editor (theme_json), layer order
   and duplicate in the editor, overlay import checks, mirror options.
4. **Could-haves.** S02 layout choice for events with several layouts,
   layout background colour, event names with any characters (already in the
   schema), then the out-of-slice items if you want them later: QR/email
   sharing, GIF/boomerang.
5. **Fixes from replica-entrepreneur:** to be added once it has run.

## Questions to settle before building

- Your camera model and printer model. They decide the SDK and the paper
  sizes you need to test first.
- Whether you know C#. If you would rather stay in JavaScript, the fallback is
  Electron with a small C++ addon for EDSDK. It's possible, but you'd spend
  the time you saved on languages fighting the native addon.
