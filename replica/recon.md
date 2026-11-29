# Recon map: LumaBooth for Windows, formerly dslrBooth (Windows desktop)

Scope: the core guest session loop (start, countdown with live view, capture,
review/retake, composed layout, print) plus the operator setup it needs
(events, capture settings, layout editor, camera, printer, kiosk lock).
For: the user's own photo booth business. In-house tool, not for sale.
Date: 2026-11-29

## How this was gathered, and its limits

- **Public sources only.** The `.exe` the user pointed to was not opened,
  inspected or decompiled.
- The vendor's site and help center (dslrbooth.com, lumabooth.com,
  support.lumasoft.co) are blocked by this cloud session's network policy.
  Everything below comes from search-engine summaries of those pages, so
  confirm details against the pages themselves.
- Settings the public docs don't describe are marked **confirm** and the
  matching feature rows `unknown`. Close these gaps by running your own
  licensed copy and saving screenshots to `replica/screens/` (see "Your
  screenshot list" at the end).
- **Terms.** Check the LumaBooth licence for a clause against reverse
  engineering or against using the software to build a competing product.
  Even if it has one, an in-house booth built from public docs plus your
  own observation of the screens is the low-risk route this map takes.

## Sources

| # | source | URL | notes |
| --- | --- | --- | --- |
| 1 | help: Getting started with v8 | https://support.lumasoft.co/en/articles/12831553-getting-start-with-version-8-lumabooth-for-windows-dslrbooth | v8 menu names: Settings > Print Layout, Settings > Screen Editor |
| 2 | help: Capture Settings v8 | https://support.lumasoft.co/en/articles/12831550-capture-settings-version-8 | countdown before photo 1, before the others, review time, GIF photo count |
| 3 | help: Capture Settings v7 | https://support.lumasoft.co/hc/en-us/articles/22162515961243-Capture-Settings-Version-7 | older equivalent |
| 4 | help: Creating a Photo Layout | https://support.lumasoft.co/en/articles/12831735-creating-a-photo-layout | Booth Photo placeholders (max 4), orientation, rotate, layers, secondary printer |
| 5 | help: Supported cameras | https://support.lumasoft.co/en/articles/12831559-lumabooth-for-windows-dslrbooth-supported-cameras | Canon, Nikon, Sony lists and caveats |
| 6 | help: Full screen and Windows key | https://support.lumasoft.co/en/articles/12831655-run-dslrbooth-full-screen-and-disable-windows-button-and-key | kiosk lock, PIN |
| 7 | help: Touchless booth | https://support.lumasoft.co/en/articles/12831644-touchless-booth-booth-guest-control | session types photo/GIF/boomerang/video (outside slice) |
| 8 | release notes index | https://dslrbooth.com/releases/lumabooth_windows/ | v8.5.1 is the latest, 2026-11-25 |
| 9 | release notes v8.1.24 | https://dslrbooth.com/releases/lumabooth_windows/v8.1.24/ | event names with any characters |
| 10 | release notes v8.1.26 / v8.1.27 | https://dslrbooth.com/releases/lumabooth_windows/v8.1.26/ | Canon reliability, capture stability |
| 11 | release notes v7.43 | https://dslrbooth.com/releases/lumabooth_windows/v7.43.0619.2/ | lock screen with message and auto-unlock countdown |
| 12 | release notes v5.x | https://dslrbooth.com/releases/lumabooth_windows/v5.27.0213.1/ | retake replaces cancel: retakes the previous photo only |
| 13 | dashboard release notes | https://dslrbooth.com/releases/lumabooth_dashboard/ | layout background colour, PNG/Canva placeholder detection |
| 14 | pricing | https://dslrbooth.com/pricing | one plan, US$17/month billed annually, 2 devices; Standard edition discontinued |
| 15 | blog: v7 subscriptions | https://blog.dslrbooth.com/dslrbooth-7-subscriptions/ | every subscription gets all Pro features |
| 16 | retailer listing (Pro) | https://www.bhphotovideo.com/c/product/1172572-REG/dslrbooth_dslrbooth_win_pro1_dslrbooth_windows_pro.html | custom print sizes up to 8x10, built-in template editor |
| 17 | third-party setup guide | https://bizbooth.eu/en/blogbooth/configurer-dslr-booth-part-1 | auto print with N copies or manual printing; DNP DS620 |
| 18 | third-party template guide | https://help.templatesbooth.com/tutorials/how-to-create-template-in-lumabooth-for-windows/ | template creation walkthrough |
| 19 | public API docs | https://documenter.getpostman.com/view/5516194/UVRBnmJ5 | exists; not needed for this slice |
| 20 | your own licensed copy | (local) | **not yet used**: screenshots to take are listed below |

## Core loop

A guest taps the screen, poses through a countdown for each of 1 to 4
shots, and walks away with a printed layout a few seconds later, while the
operator never has to touch the laptop.

## Screens

Guest-facing (full screen, touch):

| ID | screen | how to reach | purpose | key components | states seen |
| --- | --- | --- | --- | --- | --- |
| S01 | Welcome / start | idle state of a running event | invite the guest to start | full-screen background (custom), start button, hidden operator hotspot; Browse and Lock buttons | idle, camera not connected (**confirm**), locked by operator → S08 |
| S02 | Choose a layout | after start, only if the event has several layouts | pick a layout before shooting | layout thumbnails, back | 1 layout = skipped (**confirm**) |
| S03 | Countdown + live view | after start or after review | pose | live view (mirrored? **confirm**), big countdown digits, "photo 2 of 4" indicator (**confirm**) | first-photo countdown, later-photo countdown, camera error / autofocus fail (**confirm**) |
| S04 | Shot review | right after each capture | see the shot | captured photo, retake button, auto-advance timer | review timer counting down, retake pressed → S03 for that shot |
| S05 | Processing | after the last shot | compose the layout | progress indicator | composing, error (**confirm**) |
| S06 | End / sharing screen | after processing | show the result, print | composed layout preview, print button, copies (**confirm**), done; in v8 also email/SMS/Session Gallery (outside slice) | auto-printing, waiting for print tap, timeout → S01 (**confirm**) |
| S07 | Printing | after print (auto or tapped) | confirm printing | "printing" message | queued, printer error (**confirm**) |
| S08 | Lock screen | operator: Tools > Lock | close the booth between sessions or for a break | custom heading and message, optional auto-unlock countdown, PIN pad | locked, counting down to unlock, wrong PIN |

Operator (behind the PIN):

| ID | screen | how to reach | purpose | key components | states seen |
| --- | --- | --- | --- | --- | --- |
| S09 | Event management | app launch / Settings | create, rename, delete, pick the active event | event list, new, rename, delete, launch | empty (no events), filled |
| S10 | Capture settings | Settings > Capture Settings | session timing | countdown before photo 1 (s), countdown before other photos (s), review time (s) | defaults, invalid input (**confirm**) |
| S11 | Print layout editor | Settings > Print Layout | design the printed layout | canvas at print size, background/overlay image, Booth Photo placeholders (max 4), horizontal/vertical, resize by drag or exact values, rotate by angle, layer order, duplicate, delete, secondary printer toggle, background colour | empty layout, placeholders placed, overlay loaded |
| S12 | Screen editor | Settings > Screen Editor | brand the welcome, capture and sharing screens | per-screen background, text, button styling (**confirm**) | per screen |
| S13 | Camera settings | Settings (**confirm** where) | pick and set up the camera | camera picker (Canon / Nikon / Sony / webcam), connection status, live view preview, mirror (**confirm**) | none found, connected, disconnected |
| S14 | Print settings | Settings (**confirm** where) | printer and printing behaviour | printer picker, auto-print on/off, copies, max copies (**confirm**), print size / strip cut (**confirm**) | no printer, ready, error |
| S15 | Security / kiosk | Settings > Show Lock Screen / Security PIN | lock the booth down | full screen on, PIN set, Windows key disabled | PIN not set, set |
| S16 | Session gallery | Browse button (S01) | find and reprint past sessions | grid of sessions, open, reprint | empty, filled |

## Flows

```
F01 Guest takes a photo session (one layout, auto-print)
    S01 tap -> S03 countdown -> capture -> S04 review   (x N shots)
           -> S05 processing -> S06 end screen (auto-prints) -> S07 -> S01
    happy path taps: 1   (2 if print is manual, +1 if S02 layout choice)
    edge: camera disconnects mid-session; autofocus fails / shot never fires;
          guest walks away mid-session (session must time out and clean up);
          retake on the last shot; printer out of paper or ribbon;
          two sessions queued while the printer is still printing.

F02 Guest retakes a shot
    S04 retake -> S03 countdown for that shot only -> S04
    taps: 1. Edge: is there a retake limit? (confirm)

F03 Operator sets up an event
    S09 new event -> S11 design layout (overlay + N placeholders)
         -> S10 timings -> S13 camera -> S14 printer -> S15 PIN -> launch -> S01
    edge: layout with 0 placeholders; overlay image at the wrong resolution;
          camera not found; printer driver missing.

F04 Operator pauses the booth
    hotspot/PIN -> Tools > Lock -> S08 (message, auto-unlock timer) -> PIN -> S01

F05 Operator reprints a session
    S01 Browse -> PIN (confirm) -> S16 pick a session -> reprint -> S07

F06 Operator exits the kiosk
    hotspot -> PIN -> settings / desktop. Wrong PIN stays locked.
```

The number to beat: F01 with **1 tap** from walking up to holding a print.

## Components

| component | variants | states | used on |
| --- | --- | --- | --- |
| Big touch button | primary (start, print), secondary (retake, done), icon | default, pressed, disabled | S01, S04, S06, S16 |
| Countdown display | first-photo, later-photo | counting, "smile"/flash moment | S03 |
| Live view surface | mirrored / not | live, frozen at capture, no signal | S03, S13 |
| Shot counter | "n of N" | | S03, S04 |
| Auto-advance timer | ring or bar | running, paused | S04, S06, S08 |
| Layout preview | full, thumbnail | loading, ready | S02, S06, S16 |
| PIN pad | | empty, typing, wrong, ok | S08, S15, exit |
| Full-screen message | lock, printing, error | | S07, S08 |
| Layout canvas | | empty, editing, selected placeholder | S11 |
| Placeholder box | horizontal, vertical | selected, dragging, rotating | S11 |
| Number field with unit | seconds, inches/mm, degrees | valid, invalid | S10, S11, S14 |
| Device picker | camera, printer | none, list, connected, error | S13, S14 |
| Event list row | | active, normal | S09 |
| Session grid tile | | | S16 |

## Inferred data model

```
Event        id, name (any characters), created_at, folder_path,
             active_layout_ids[], capture_settings, print_settings, screen_theme
             evidence: S09, release notes v8.1.24, v6 event management
             confidence: high (fields), guess (folder_path name and layout)

Layout       id, event_id, width_in, height_in, dpi, background_color,
             overlay_image_path, cut_mode (none | 2x6 strip, confirm),
             secondary_printer (bool)
             evidence: S11, help "Creating a Photo Layout", dashboard notes
             confidence: high, except cut_mode: guess

Placeholder  id, layout_id, order (1-4), x, y, width, height, rotation_deg,
             orientation (horizontal | vertical), z_index
             evidence: S11 help article (max 4 booth photos)
             confidence: high

CaptureSettings  countdown_first_s, countdown_next_s, review_s,
                 retake_allowed (confirm), mirror_live_view (confirm)
                 evidence: S10 help article
                 confidence: high for the three timings, guess for the rest

PrintSettings    printer_name, auto_print (bool), copies, max_copies (confirm),
                 secondary_printer_name
                 evidence: third-party setup guide, layout article
                 confidence: medium

Session      id, event_id, layout_id, started_at, finished_at,
             status (in_progress | composed | printed | abandoned)
             evidence: F01, S16 browse/reprint
             confidence: medium (status values are a guess)

Photo        id, session_id, slot (1-4), original_path, retake_count, captured_at
             confidence: guess (shape), high (that originals are kept)

PrintJob     id, session_id, printer_name, copies, status (queued | done | error),
             created_at
             confidence: guess

Device       kind (camera | printer), model, connection_status
             evidence: S13, S14, supported-cameras article
             confidence: medium
```

Relationships: Event 1-n Layout, Layout 1-n Placeholder (max 4), Event 1-1
CaptureSettings, Event 1-1 PrintSettings, Event 1-n Session, Session 1-n Photo,
Session 1-n PrintJob. For one in-house booth this is all local: a SQLite file
or JSON per event, plus image folders. No server is needed.

## Feature matrix

See `features.csv`. 49 rows: must 20, should 9, could 20. 5 of the could rows
are `skip`. Run `python3 ~/.claude/skills/replica-diff/parity.py replica/features.csv`.
Rows marked `unknown` in the `original` column need confirming from your own copy.

## Out of scope (cannot or should not be cloned)

- AI portraits and caricature styles: their models and styles.
- LumaBooth Dashboard cloud and multi-device event sync: their service.
  Your single booth doesn't need it.
- LumaShare companion app: a separate product.
- The vendor's template library and TemplatesBooth's designs: their artwork.
  Design your own layouts.
- Their logo, screen artwork, sounds and wording.
- Outside this slice but cloneable later: email/SMS/QR sharing, GIF,
  boomerang, video, green screen, Virtual Attendant, touchless phone control.

## Size

Screens 16 (8 guest, 8 operator), flows 6, entities 9.

Hard parts:
1. **Camera tethering.** Canon needs Canon's EDSDK (free, but you register
   and accept Canon's terms) for remote shutter, live view at around 30 fps,
   and downloading each shot. It also has to recover when the camera drops
   mid-session, which the original's own release notes are still fixing.
   Nikon and Sony each need their own SDKs. Build Canon plus webcam only,
   for the camera you actually own.
2. **Printing.** Dye-sub printers (DNP DS620 or similar) are driven through
   the Windows driver: picking the paper size, 2x6 strips cut from 4x6 media
   via the driver's cut option, copies, and reading out-of-paper/ribbon status.
3. **Kiosk hardening and timing.** Full screen that survives the Windows key,
   alt-tab, sleep and updates; a PIN exit; a session that never gets stuck
   when a guest walks off; and a layout composed at 300 dpi in under a few seconds.

Size: **M** (a few weeks) for Windows, one Canon body plus a webcam, and one
DNP printer. L if you add Nikon, Sony and the sharing features.

## Your screenshot list

From your licensed copy, at the booth's real screen resolution, into
`replica/screens/`. Each one closes a **confirm** above:

- S01 start (idle), S02 layout choice, S03 countdown on the first and on a
  later photo, S04 review with retake, S05, S06 end screen (auto and manual
  print), S07, S08 locked and counting down
- S10, S11 (empty and with 4 placeholders), S12, S13, S14 (all print
  options open), S15, S16
- The folder an event writes to on disk, so the file naming can be matched
