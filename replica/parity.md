# Parity: Booth vs LumaBooth for Windows (core session loop)

Date: 2026-11-29. Build: `d0f6a20` (milestone 2 plus two test rounds).
Previous report: 51.6 at `da895ca`.

## Verdict: not shippable

11 of the 20 must-haves are only partial. Ten of those are built but have
never run on Windows; the eleventh needs the screen editor. There are no open
S1 or S2 bugs: 10 found across two rounds, all fixed. It's closer than it
looks, though: see the projection below.

## Scores

| score | value | change | notes |
| --- | --- | --- | --- |
| **Overall** | **60.2 / 100** | +8.6 | features only; still no layout score |
| Features, all rows | 60.2 | +8.6 | 44 rows counted; must-haves 9 done, 11 partial, 0 missing |
| Features, chosen slice only | 66.7 | +9.6 | for context: leaves out the 9 sharing/effects rows scoped out in the recon |
| **If the Windows pass succeeds** | **81.7** | projection | 15 rows (10 must-haves) flip from partial to done; 19 of 20 must-haves done |
| Layout | not measured | | no screenshots on either side yet |

The official number is **60.2**. The projection isn't a score: it assumes
every built-but-unverified feature works on the first try. Canon support is
the least likely to, because it was written without the SDK or a camera.
Even if everything passes, one must-have is left: the welcome screen's custom
background (screen editor, S12). So the best case after the Windows pass is
**81.7 with 1 must-have to go**.

### Getting a layout score

Unchanged from the last report. On the booth laptop at 1920x1080:

1. Screenshot S01, S03, S04 and S06 of your licensed LumaBooth into
   `replica/screens/`.
2. Screenshot the same screens in the same state of Booth into
   `replica/clone-screens/`.
3. Run:

```bash
for s in S01 S03 S04 S06; do python3 ~/.claude/skills/replica-diff/imgdiff.py replica/screens/$s.png replica/clone-screens/$s.png --out replica/diffs/$s.png --json > replica/diffs/$s.json; done
python3 ~/.claude/skills/replica-diff/parity.py replica/features.csv --visual replica/diffs/*.json --markdown
```

## By area (all rows)

| area | now | before | rows |
| --- | --- | --- | --- |
| reliability | 100.0 | 50.0 | 1 |
| guest session | 80.0 | 80.0 | 10 |
| events | 78.6 | 78.6 | 3 |
| printing | 68.2 | 68.2 | 5 |
| layout | 58.8 | 35.3 | 7 |
| camera | 50.0 | 35.0 | 5 |
| kiosk | 50.0 | 50.0 | 2 |
| operator | 40.0 | 20.0 | 3 |
| branding | 0.0 | 0.0 | 1 |
| sharing | 0.0 | 0.0 | 4 (outside the slice) |
| effects | 0.0 | 0.0 | 3 (outside the slice) |

## Must-haves not done

| must-have | now | what flips it |
| --- | --- | --- |
| Canon tethering with live view | partial | first real test with EDSDK and your camera (check `Edsdk.cs` against Canon's headers first) |
| Webcam | partial | Windows pass |
| Live view during the session | partial | Windows pass |
| Print layout editor | partial | Windows pass |
| Placeholders: move, resize, exact size, rotate, orientation | partial | Windows pass |
| Events: create, rename, delete, select | partial | Windows pass |
| PIN to leave or open settings | partial | Windows pass |
| Full-screen kiosk | partial | Windows pass with a keyboard plugged in |
| 4x6 and 2x6 strip | partial | test print on your printer with the 2-inch cut |
| Auto-print N copies | partial | a session on your printer |
| Welcome screen with a custom background | partial | **build** the screen editor (S12) |

## Behaviour differences

Same method as before: the original's side comes from public docs. Rows
marked ▲ changed since the last report.

| flow | original does | Booth does | fix or keep |
| --- | --- | --- | --- |
| F01 taps to a print | tap start, optionally pick a template, auto or manual print | 1 tap with auto-print | keep |
| F01 camera drops | unknown; release notes keep fixing Canon reliability | ▲ reconnects by itself (1/2/5/10 s); a drop during the countdown is healed before the shot; guests see "one moment"; you get one "lost" and one "back" alert | keep; consider waiting a few seconds before the retry at the shot itself (TC-06) |
| F01 printer problem | unknown | ▲ the printer is checked before each job; nothing is sent to an empty printer; the guest's copies are kept for when it's fixed | keep |
| F01 crash mid-session | unknown | ▲ sessions with every photo are rebuilt at the next start, ready to reprint | keep |
| F02 retake | retake the previous photo | same, with a per-event limit; double taps can't waste retakes | keep |
| F03 layout editor | template editor: booth photo placeholders (max 4), orientation, rotate, layers, secondary printer | ▲ the same, plus snapping, aspect presets, keyboard nudge, overlay size check, paper size per layout, print preview; no secondary printer and no rotate handle | build the secondary printer only if you have two printers |
| F03 new event | starts empty (unknown) | ▲ copies the running event's layouts and settings | keep |
| F04 pause the booth | lock screen with a message and auto-unlock timer | ▲ same; can't lock mid-session; forgotten on restart (TC-07) | decide on TC-07 |
| F05 reprint | Browse button on the start screen | ▲ gallery with thumbnails and reprint, behind the PIN | keep (guests can't reprint everyone's photos) |
| F06 kiosk lock | blocks the Windows key from v7.47 | ▲ blocks the Windows keys, Alt+Tab, Alt+Esc, Ctrl+Esc and Alt+F4; off while the operator screen is open; `kiosk-setup.md` covers the rest | keep; verify on Windows |
| F01 end screen | sharing screen with email, SMS and a gallery | print, copies, Done, More time | keep for now (outside the slice) |

## Top five next

1. **The Windows pass** (`test-plan.md`: 38 manual checks plus the
   screenshots). This is the biggest move available, from 60.2 to up to 81.7,
   and it gives you the layout score.
2. **The first Canon test.** Check the declarations in `Edsdk.cs`, put the
   DLLs next to `Booth.exe`, then do a test shot, live view and the
   unplug-replug check. This is the riskiest item.
3. **The screen editor (S12).** It's the last must-have that needs building:
   a welcome background image, plus colours and wording for the welcome,
   countdown and end screens, kept in `event_settings.theme_json`.
4. **Two small decisions:** wait for the camera before the retry at the shot
   (TC-06), and keep the lock across restarts (TC-07). Each is under an hour
   once decided.
5. **Choose a layout at the start (S02)**, if your events offer more than one
   layout. The engine already accepts a layout id; only the screen is
   missing.

After the Windows pass and the screen editor, the verdict should flip to
shippable. Then `/replica-entrepreneur` is worth running, to decide what's
worth building beyond parity for your own events.
