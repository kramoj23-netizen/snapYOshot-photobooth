# Parity: Booth vs LumaBooth for Windows (core session loop)

Date: 2026-11-29. Build: `da895ca`.

## Verdict: not shippable

12 of the 20 must-have features are missing or only partly built. There are
no open S1 or S2 bugs (all 7 found are fixed). The WPF app hasn't been run on
Windows yet, so every screen-level feature counts as partial at best.

Don't take it to a paid event yet. It's ready for a dry run at home with the
test camera, or a webcam, and "Microsoft Print to PDF".

## Scores

| score | value | notes |
| --- | --- | --- |
| **Overall** | **51.6 / 100** | features only; no layout score (see below) |
| Features, all rows | 51.6 | 44 rows counted, must-haves 8 / 20 |
| Features, chosen slice only | 57.1 | for context: leaves out the 9 sharing/effects rows scoped out in `recon.md` |
| Layout | not measured | no screenshots on either side: `replica/screens/` and `replica/clone-screens/` are empty |

The official number is **51.6**. The slice-only number is shown so you can see
how much of the gap is in the scope you actually chose. It doesn't replace the
official number.

### Why there's no layout score

`imgdiff.py` needs two screenshots of each key screen at the same resolution
and in the same state. There are none of LumaBooth (recon worked from public
docs only) and none of Booth (WPF can't run in this Linux session). To get
one, on the booth laptop at 1920x1080:

1. In your licensed LumaBooth, screenshot S01, S03, S04 and S06 into
   `replica/screens/` (S01.png …).
2. In Booth, screenshot the same screens in the same state into
   `replica/clone-screens/`.
3. Run:

```bash
for s in S01 S03 S04 S06; do python3 ~/.claude/skills/replica-diff/imgdiff.py replica/screens/$s.png replica/clone-screens/$s.png --out replica/diffs/$s.png --json > replica/diffs/$s.json; done
python3 ~/.claude/skills/replica-diff/parity.py replica/features.csv --visual replica/diffs/*.json --markdown
```

A layout score only measures structure, not colour. The design system is
original on purpose, so expect "partly", not "matches", and that's fine.

## By area (all rows)

| area | score | rows |
| --- | --- | --- |
| guest session | 80.0 | 10 |
| events | 78.6 | 3 |
| printing | 68.2 | 5 |
| kiosk | 50.0 | 2 |
| reliability | 50.0 | 1 |
| layout | 35.3 | 7 |
| camera | 35.0 | 5 |
| operator | 20.0 | 3 |
| branding | 0.0 | 1 |
| sharing | 0.0 | 4 (outside the slice) |
| effects | 0.0 | 3 (outside the slice) |

## Must-haves not done (build order)

| must-have | now | what's missing |
| --- | --- | --- |
| Canon tethering with live view | no | EDSDK adapter (milestone 2) |
| Print layout editor | no | S11 |
| Placeholders: move, resize, exact size, rotate, orientation | no | S11 (the data and the compositor already support it) |
| Webcam | partial | never run against a real webcam |
| Events: create, rename, delete, select | partial | rename and delete in the UI |
| Live view during the session | partial | unverified on Windows |
| Welcome screen with a custom background | partial | screen editor |
| PIN to leave or open settings | partial | unverified on Windows |
| Full-screen kiosk | partial | Windows key and Alt+Tab not blocked; Alt+F4 guard unverified |
| 4x6 and 2x6 strip | partial | printer paper-size picker (S14) |
| Auto-print N copies | partial | the Windows printer has never printed |
| Survive camera disconnect | partial | reconnect watchdog |

Several "partial" rows flip to "yes" with nothing more than a successful
Windows pass of `test-plan.md`, because the code exists and only the
verification is missing.

## Behaviour differences

The original's side comes from its public docs and release notes (see
`recon.md` sources). "Unknown" means the docs don't say. Check it in your own
copy.

| flow | original does | Booth does | fix or keep |
| --- | --- | --- | --- |
| F01 taps to a print | tap start, optionally pick a template, then auto or manual print | 1 tap with auto-print (2 with manual print) | keep: matches at best |
| F01 extra copies | guest chooses copies (limit: unknown) | stepper capped at the event's maximum, enforced in the engine | keep |
| F01 camera drops a shot | unknown; recent releases keep fixing capture stability | retries once silently, then a friendly screen, back to start, operator alert | keep; add the reconnect watchdog |
| F01 printer problem | unknown | guest told "the printer needs the host, your photo is saved"; operator alert dot | keep; add real spooler status |
| F01 end screen | sharing screen with print, email, SMS and a gallery button | print, copies, Done, More time | keep for now (sharing is outside the slice) |
| F01 double taps | unknown | every repeated tap is harmless (tested) | keep |
| F02 retake | retake button retakes the previous photo, not the whole session | same, with a per-event retake limit; the replaced take is kept on disk | keep |
| F03 event names | any characters (v8.1.24) | any characters, safe folder names, up to 200 characters | keep |
| F04 pause the booth | lock screen with a message and auto-unlock timer | not built | build (should-have) |
| F05 reprint | Browse button on the start screen | gallery list behind the PIN, no reprint yet | build reprint |
| F06 operator access | PIN on the lock screen and full-screen exit | 5 taps in a hidden corner (or F12), then the PIN; 5 wrong tries lock it for 60 s | keep |
| F06 kiosk lock | blocks the Windows key from v7.47 | full screen, always on top, Alt+F4 refused (unverified) | fix: add the keyboard hook |
| crash recovery | unknown | interrupted sessions kept and flagged at the next start | keep; recompose complete ones (TC-05) |

## Top five to build next

1. **Canon camera (S13) with a reconnect watchdog.** This closes 1 must-have
   and finishes "survive camera disconnect". It needs Canon's EDSDK, which you
   download after registering with Canon.
2. **Layout editor (S11).** This closes 2 must-haves and moves overlay
   import, layer order and background colour forward. Without it, every new
   event has no layout.
3. **Print settings (S14).** Printer, paper size including the 2-inch cut,
   test print and spooler status. This finishes the strip and auto-print
   must-haves and printer status.
4. **Kiosk hardening.** Block the Windows key and Alt+Tab, verify the Alt+F4
   guard, and write the dedicated Windows account checklist. This finishes
   both kiosk must-haves.
5. **A Windows verification pass** (`test-plan.md`, 31 checks) plus event
   rename and delete in the UI. This confirms webcam, live view, PIN and the
   welcome screen, and gives you the screenshots for a layout score.

Then run `/replica-build` again for milestone 2. `/replica-entrepreneur` comes
after the must-haves are done. Since this booth is for your own business, its
review research mostly tells you which fixes are worth building beyond parity.
