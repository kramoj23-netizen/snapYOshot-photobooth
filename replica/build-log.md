# Build log

Milestone 1 (the vertical slice) was built on 2026-11-29 in a Linux cloud
session. Everything outside WPF is built and tested here. The WPF app
**compiles** here but has **not been run**: WPF needs Windows. Treat every
screen as unverified until it has been opened on your booth laptop.

Feature parity after this milestone: 51.6 / 100. 8 of 20 must-haves are done,
and 12 are partial or not started (`parity.py replica/features.csv`).

## What runs and is tested here

- **Session engine** (Booth.Core): countdown → capture (one automatic retry)
  → review/retake → compose → auto-print → guest copies → end screen → back to
  start. There are 24 tests on a simulated clock: full session, countdown
  lengths, retake limit, camera failure, a single dropped shot, double tap on
  Start, guest copies capped, printer error, operator cancel, and the strip
  layout.
- **Compositor**: 300 dpi output, cover crop, rotation, mirror, EXIF
  orientation, and the 2x6 strip drawn twice on 4x6. Sample prints made by
  `Booth.Cli` are in `replica/sample-four-up.jpg` and
  `replica/sample-strip.jpg`.
- **SQLite store**: `schema.sql` is migration 001. It adds a demo seed (a
  four-up 6x4 layout and a 2x6 strip), crash recovery, the
  one-live-session rule, and auto-print at most once. The SQLite native
  library was upgraded to 3.53.3 because the default one has a published
  high-severity vulnerability.
- **Booth.Cli**: a headless booth with the test camera and a folder printer.

## Screens

| ID | date | status | missing | harder than expected |
| --- | --- | --- | --- | --- |
| S01 Welcome | 2026-11-29 | partial | custom background (screen editor); unverified on Windows | |
| S02 Choose layout | | not started | everything; the engine already accepts a layout id | |
| S03 Countdown + live view | 2026-11-29 | partial | shot dots (text "Photo 2 of 4" for now); unverified on Windows | live view must drop frames rather than queue them, or it lags behind the guests |
| S04 Review | 2026-11-29 | partial | auto-advance ring (seconds shown as text); unverified | |
| S05 Composing | 2026-11-29 | done (unverified) | | |
| S06 End / print | 2026-11-29 | partial | auto-advance ring; unverified | the guest's copy limit has to be enforced in the engine, not just by the button |
| S07 Printing | 2026-11-29 | partial | shown as a line on S06; no real spooler status | Windows spooler status needs polling (milestone 2) |
| S08 Lock screen | | not started | | |
| S09 Events | 2026-11-29 | partial | rename and delete in the UI | |
| S10 Capture settings | 2026-11-29 | partial | read-only; editing next | |
| S11 Layout editor | | not started | the biggest operator screen | |
| S12 Screen editor | | not started | | |
| S13 Camera | | stub | Canon EDSDK, device picker, test shot | |
| S14 Printing | | stub | printer and paper-size picker, test print, spooler status | |
| S15 Security | 2026-11-29 | partial | Windows key / Alt+Tab blocking | |
| S16 Gallery | 2026-11-29 | partial | thumbnails, reprint | |
| Design check window | 2026-11-29 | done (unverified) | run `Booth.exe --design` and screenshot it | |

## Not done from the skill's checklist, and why

- **Screenshots in `replica/clone-screens/`:** there's no Windows here to run
  WPF on. Take them on the booth laptop at 1920x1080.
- **"Works at 390px and 1440px":** doesn't apply to a kiosk. The checks that
  matter are 1920x1080 and 1080x1920 (portrait) for the guest screens and
  1366x768 for the operator screen. Portrait isn't built yet: the guest canvas
  is landscape only.
- **Keyboard-only run-through:** the buttons are standard focusable controls
  with names for screen readers, but nobody has done the run-through.

## Things that were bigger than they looked

- **Canon camera control was deferred to milestone 2.** It needs Canon's EDSDK.
  It's free, but you register with Canon and download it yourself, and its
  DLLs can't be put in the repository.
- **The Windows printer adapter is written but has never printed.** Dye-sub
  drivers each name their paper sizes differently, so the paper-size picker
  (S14) has to come before strip printing can be trusted.

## Next (milestone 2, from architecture.md)

1. Canon EDSDK camera with live view and a reconnect watchdog (S13)
2. Print settings: printer, paper size including the 2-inch cut, spooler
   status (S14)
3. Capture settings editing (S10) and the layout editor (S11)
4. Kiosk hardening: block the Windows key and Alt+Tab, set up a dedicated
   Windows account
