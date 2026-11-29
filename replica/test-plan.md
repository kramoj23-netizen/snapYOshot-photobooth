# Test plan: Booth

Flows come from `recon.md`. This is a Windows kiosk, not a website, so the
skill's web defaults are adapted:

- **Automated:** xUnit tests on the session engine, store and compositor,
  running on a simulated clock (`tests/Booth.Tests`). They play the role the
  Playwright specs would. A session runs in about half a second instead of
  30 s, with no hardware.
- **Manual on Windows:** everything WPF draws, plus the real camera and
  printer. The checklist is at the end.
- **Not applicable**, with the reason given: two browser tabs, the back
  button, slow networks, expired logins, a second user's data, card
  payments.

Status: ✅ automated and passing · 🖐 manual on Windows (not run yet) · — not applicable

Run 2026-11-29 (milestone 2, after round 2 fixes, `36eb318`): **70 automated cases, 70 passed, 0 failed**, stable over 4 runs.
Manual: 0 of 38 run (needs Windows).

## F01 Guest takes a photo session

| case | what | expected | status |
| --- | --- | --- | --- |
| F01-H1 | tap Start, 4 shots, auto-print | 4 photos, 1 print, end screen, back to start | ✅ `Full_session_captures_every_slot...` |
| F01-H2 | first and later countdowns differ | 5-4-3-2-1 then 2-1 | ✅ `First_countdown_uses_its_own_length...` |
| F01-H3 | strip layout | 3 shots, strip printed twice on 4x6 | ✅ `Strip_layout_uses_three_shots`, `Strip_mode_prints...` |
| F01-H4 | guest prints extra copies | capped at the event's max | ✅ `Guest_can_print_extra_copies...` |
| F01-E1 | double tap "Keep it" on the last photo | end screen still shows for its full time | ✅ BUG-002 |
| F01-E2 | operator stops the booth on the end screen | session stays Finished | ✅ BUG-004 |
| F01-E3 | taps during the countdown | ignored | ✅ BUG-007 |
| F01-E4 | countdown 0 and review 0 | every shot still taken | ✅ |
| F01-E5 | auto-print off, guest doesn't print | no print jobs, session Finished | ✅ |
| F01-E6 | next guest arrives | start screen holds no previous photos | ✅ |
| F01-E7 | 50 sessions in a row | 50 Finished, 50 prints, no leaks in state | ✅ |
| F01-E8 | double tap Start | one session | ✅ `A_second_tap_on_start...` |
| F01-E9 | portrait screen (1080x1920) | guest screens fit | 🖐 not built yet: landscape only |
| F01-E10 | screen reader names | Start, Retake, Keep it, Print, Done, copies and the photo all announce | 🖐 |
| F01-E11 | crash mid-session, then restart | session marked incomplete, booth usable | ✅ `Recovery_marks_interrupted_sessions...` |
| F01-E12 | event runs past midnight / DST change | photos stay in the event's folder; timers use UTC | ✅ by design (folder belongs to the event); 🖐 check on a real clock change |
| F01-N1 | camera never answers | retry, failure screen, back to start | ✅ BUG-001 |
| F01-N1b | camera drops one shot | retried, session succeeds | ✅ `One_dropped_capture...` |
| F01-N1c | camera fails twice | Failed, operator alert, back to start | ✅ `Camera_that_fails_twice...` |
| F01-N2 | photo folder unwritable | guest told to ask the host, operator alerted, booth not jammed | ✅ BUG-006 |
| F01-N2b | disk fails mid-session | session Failed, booth ready again | ✅ |
| F01-N3 | no event or no layout | Start explains why | ✅ |
| F01-N4 | printer error (out of ribbon) | guest told gently, operator alerted, session still Finished | ✅ `Printer_error_is_shown...` |
| — | two tabs, back button, refresh, slow network, expired session | — | — no browser; "refresh" is the crash case F01-E11 |
| — | card declined | — | — no payments |

## F02 Guest retakes a shot

| case | what | expected | status |
| --- | --- | --- | --- |
| F02-H1 | Retake on photo 2 | photo 2 replaced; old file kept on disk; one retake used | ✅ `Retake_replaces_the_shot...` |
| F02-E1 | double tap Retake | one retake | ✅ BUG-003 |
| F02-E2 | retakes used up | Retake button hidden, no gap left | ✅ (engine: `CanRetake: false`); 🖐 layout |
| F02-N1 | retakes set to 0 | no Retake button at all | ✅ engine; 🖐 screen |

## F03 Operator sets up an event

| case | what | expected | status |
| --- | --- | --- | --- |
| F03-H1 | create an event, run it | it becomes the only active event | ✅ `Activating_an_event...` |
| F03-E1 | accents and emoji in the name | name kept; folder name safe | ✅ |
| F03-E2 | same name, same day | different folders | ✅ |
| F03-E3 | 200-character name | kept; folder shortened | ✅ |
| F03-N1 | 201-character name | clear message | ✅ BUG-005 |
| F03-N2 | invalid timing values | rejected with the field name; nothing saved | ✅ |
| F03-N3 | empty name | "An event needs a name" | ✅ by code; 🖐 message on screen |
| F03-H2 | layout editor, camera and printer pickers | — | not built (milestone 2) |

## F04 Operator pauses the booth

| case | what | expected | status |
| --- | --- | --- | --- |
| F04-H1 | lock with a message | guests see it; Start does nothing | ✅ `Locked_booth_shows_the_message...` |
| F04-H2 | auto-unlock after N minutes | reopens by itself, not before | ✅ `Auto_unlock_reopens...` |
| F04-E1 | unlock early, then lock again with no timer | the old timer doesn't reopen the new lock | ✅ `An_early_manual_unlock...` |
| F04-N1 | lock during a session | refused with a message | ✅ `Cannot_lock_in_the_middle...` |
| F04-E2 | camera status changes while locked | stays locked | ✅ |

## Milestone 2 additions

| case | what | expected | status |
| --- | --- | --- | --- |
| F01-N5 | camera drops during a countdown | back before the shot; session finishes; operator told lost and back | ✅ |
| F01-N6 | camera still gone at the shot | session Failed; start screen says "one moment"; booth recovers when the camera returns | ✅ |
| F01-N7 | camera gone between sessions | Start refused with a message | ✅ |
| F01-N8 | printer reports out of paper | no job sent; guest told gently; operator alerted; job recorded as error | ✅ |
| F01-H5 | layout has a paper size | the printer receives it | ✅ |
| F01-N9 | camera connection attempt hangs | retried after the timeout | ✅ BUG-008 |
| F01-N10 | guest prints while the printer is out of paper | copies given back; printing works once fixed | ✅ BUG-009 |
| F01-N11 | camera never connected at startup | "No camera yet", then "Camera connected" | ✅ BUG-010 |
| F01-E13 | crash after all photos were taken | print rebuilt at the next start, available for reprint | ✅ |
| F03-H3 | layout editor rules | 4-slot limit, renumbering, snapping, clamping, rotation, orientation, layer and shot order, presets, overlay check, round trip | ✅ 10 tests |
| F03-H4 | delete an event | records removed; the running event can't be deleted | ✅ store; 🖐 folder removal and the typed confirmation |
| F03-E4 | a milestone 1 database | upgrades in place, data kept | ✅ |

Manual pass additions (Windows): 32. Build a strip layout in the editor:
drag, resize, arrows, Ctrl+D, Delete, overlay import, preview. 33. Choose the
2-inch-cut paper size and print a test page. 34. Lock with a 1-minute
auto-unlock and watch it reopen. 35. Reprint from the gallery. 36. Rename an
event, then delete another (type its name). 37. Unplug the Canon mid-countdown
and plug it back in. 38. With no EDSDK DLLs, the booth starts and says what's
missing.

## F05 Operator reviews and reprints

| case | what | expected | status |
| --- | --- | --- | --- |
| F05-H1 | gallery lists sessions | newest first, with status and copies printed | ✅ store; 🖐 screen |
| F05-H2 | reprint | — | not built |

## F06 Operator gets in and out

| case | what | expected | status |
| --- | --- | --- | --- |
| F06-H1 | 5 taps in the corner, right PIN | operator screen opens | 🖐 |
| F06-N1 | 5 wrong PINs | locked for 60 s, even with the right PIN | ✅ `Five_wrong_pins...`, `F06_N1_pin_lockout` |
| F06-N2 | Alt+F4 on the full-screen booth | stays open | 🖐 TC-01 |
| F06-N3 | Windows key, Alt+Tab, edge swipe | stays in the booth | 🖐 TC-02, milestone 2 |
| F06-H2 | "Close the app" behind the PIN | app closes | 🖐 |

## Manual pass on Windows (31 checks)

Run on the booth laptop at its real resolution. Start with
`--windowed --camera fake --print-to-folder`, then repeat with your camera and
printer. Screenshot each screen into `replica/clone-screens/S01.png` etc. for
`/replica-diff`. Note anything wrong in `bugs.md`.

Booth screens
1. S01 shows the event name, the line under it, and Tap to start. The Inter font is used, not Segoe UI.
2. Tap to start: the countdown appears over the live view, which is mirrored.
3. The digits scale in each second; "Photo 1 of 4" is at the bottom.
4. At 0, a white flash. No black frame between the countdown and the review.
5. Review: the photo, Keep it, Retake, and "Moving on in N s".
6. Retake once: the countdown runs again for the same photo; on the next review, Retake is gone.
7. After photo 4: "Building your print…", then the end screen with the finished print.
8. The print lands in the `printed` folder, or on paper, once.
9. Change copies with − and +: + stops at the event's maximum; Print sends that many.
10. Done returns to the start. More time adds 20 s once.
11. Leave the end screen alone: it returns to the start by itself.
12. Double tap Keep it on photo 4: the end screen still shows (BUG-002 fix).
13. Unplug the webcam mid-countdown: "That didn't work", then back to the start, and the alert dot appears.
14. Turn the printer off and run a session: the end screen says the printer needs the host, and the alert dot appears.

Operator
15. Five quick taps top-left (or F12) with no PIN set: the operator screen opens.
16. Security: set PIN 2468. A mismatched second entry is refused with a message.
17. Close it, open it again: the PIN is asked; a wrong PIN shows a message; 5 wrong tries lock for 60 s.
18. Events: create "Smith wedding: 11/29 — Ana & José"; it appears with a safe folder name.
19. Run it: the booth's start screen shows the new name and says there's no layout yet.
20. Run the demo event again: Start works.
21. Gallery lists the sessions you ran, newest first.
22. Alerts lists the problems from 13 and 14; Clear empties it, and the dot goes away.
23. Header pills show the camera and printer names.
24. The keyboard alone can reach every operator control, with a visible focus ring.

Kiosk
25. Full screen (no `--windowed`): no title bar, covers the taskbar.
26. Alt+F4 does nothing (TC-01).
27. Close the app from the operator screen: it closes.
28. Restart during a session (kill it in Task Manager): on the next start, the alert says a session was interrupted.

Design and devices
29. `--design`: every control in both themes matches `replica/design/design-check.png` in layout.
30. `--camera webcam`: live view is smooth, and a capture is the same picture as the live view.
31. `--printer "Microsoft Print to PDF"`: the PDF is 6x4 (or 4x6 for the strip), edge to edge.
