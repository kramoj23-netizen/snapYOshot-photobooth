# Bugs

Found by `/replica-test` on 2026-11-29 against build `bba956b`. Each bug was
reproduced by a failing test first, then fixed in `62c7b1a`. Each fix keeps
its regression test.

| ID | severity | title | status |
| --- | --- | --- | --- |
| BUG-001 | S1 | A camera that stops responding freezes the booth on the capture screen | fixed in 62c7b1a |
| BUG-006 | S1 | An unwritable photo folder jams the booth until the app restarts | fixed in 62c7b1a |
| BUG-002 | S2 | A double tap on "Keep it" for the last photo skips the end screen | fixed in 62c7b1a |
| BUG-003 | S2 | A double tap on "Retake" spends two retakes | fixed in 62c7b1a |
| BUG-007 | S3 | Taps during the countdown act on the next review screen | fixed in 62c7b1a |
| BUG-004 | S3 | Stopping the booth during the end screen marks a printed session "incomplete" | fixed in 62c7b1a |
| BUG-005 | S4 | An event name over 200 characters shows a raw database error | fixed in 62c7b1a |

Open: none. Open S1: none.

---

### BUG-001: A camera that stops responding freezes the booth on the capture screen

- Severity: S1 (core flow blocked)
- Flow / case: F01 / F01-N1
- Screen: S03
- Build: bba956b. Device: engine test with a camera that never answers and ignores cancellation, like a hung USB driver.

Steps
1. Start a session.
2. At the end of the countdown, the camera never returns a photo.

Expected: after 10 s, one retry; after the retry times out, the "That didn't work" screen; then back to the start.
Actual: the booth stays on the capture screen forever. The session never ends and Start can't be tapped again.
Evidence: `FlowTests.F01_N1_a_camera_that_hangs_does_not_freeze_the_booth`. Before the fix it timed out with no state change after capture.
Cause: the 10 s timeout only cancelled the camera call, and a driver that ignores cancellation never returns.
Status: fixed in 62c7b1a. The engine now stops waiting after 10 s whatever the camera does.

### BUG-006: An unwritable photo folder jams the booth until the app restarts

- Severity: S1 (core flow blocked, no message)
- Flow / case: F01 / F01-N2
- Screen: S01
- Build: bba956b

Steps
1. Make the event's photo folder unwritable. For example, the data folder is on a USB drive that gets unplugged, or a file has the folder's name.
2. Tap Start.
3. Fix the folder and tap Start again.

Expected: step 2 tells the guest to ask the host and alerts the operator; step 3 works.
Actual: step 2 throws an error that nothing shows, and the guest sees nothing happen. A session record is left "in progress", so step 3, and every tap after it, is silently refused until the app restarts.
Evidence: `FlowTests.F01_N2_an_unwritable_photo_folder_is_reported_and_does_not_jam_the_booth`. A probe of the old engine printed `second start returned False; sessions: Capturing`.
Cause: the session row was created before the folders were checked.
Status: fixed in 62c7b1a. The folders are checked first. A failure shows "The booth can't save photos right now. Please ask the host." and raises an operator alert.

### BUG-002: A double tap on "Keep it" for the last photo skips the end screen

- Severity: S2 (the guest never sees their print and can't order copies)
- Flow / case: F01 / F01-E1
- Screen: S04 → S06
- Build: bba956b

Steps
1. On the review screen for the last photo, tap "Keep it" twice quickly.

Expected: the end screen shows for its full time (20 s by default).
Actual: the end screen closes at once and the booth goes back to the start. The auto-print still happens.
Evidence: `FlowTests.F01_E1_...` reported "End screen lasted 0 s, expected about 20 s".
Cause: the second tap waited in the command queue and was read by the next screen that takes taps.
Status: fixed in 62c7b1a, along with BUG-003 and BUG-007. Leftover taps are dropped whenever a screen that takes taps opens.

### BUG-003: A double tap on "Retake" spends two retakes

- Severity: S2
- Flow / case: F02 / F02-E1
- Screen: S04
- Build: bba956b

Steps
1. Set retakes per session to 2.
2. On the review of photo 1, tap Retake twice quickly.

Expected: one retake. The retaken photo shows, and one retake is left.
Actual: the retaken photo is thrown away straight away and retaken again. Both retakes are gone.
Evidence: `FlowTests.F02_E1_double_tap_on_retake_uses_one_retake` showed RetakesUsed 2, expected 1.
Status: fixed in 62c7b1a.

### BUG-007: Taps during the countdown act on the next review screen

- Severity: S3
- Flow / case: F01 / F01-E3
- Screen: S03 → S04
- Build: bba956b

Steps
1. Tap the screen where the Retake button will appear while the countdown runs. (Guests do this when they think they missed the shot.)

Expected: nothing.
Actual: the tap counts as a Retake on the review screen that follows.
Evidence: `FlowTests.F01_E3_taps_during_the_countdown_do_nothing` showed RetakesUsed 1, expected 0.
Status: fixed in 62c7b1a.

### BUG-004: Stopping the booth during the end screen marks a printed session "incomplete"

- Severity: S3 (wrong record; the photos and print are safe)
- Flow / case: F01 / F01-E2
- Screen: S06, S16
- Build: bba956b

Steps
1. Finish a session so the print is made.
2. While the end screen shows, close the app from the operator screen.

Expected: the session stays "Finished" in the gallery.
Actual: it shows as "Incomplete: Stopped by the operator".
Evidence: `FlowTests.F01_E2_...` showed Abandoned, expected Ready.
Status: fixed in 62c7b1a. Once the print exists, the session stays finished.

### BUG-005: An event name over 200 characters shows a raw database error

- Severity: S4
- Flow / case: F03 / F03-N1
- Screen: S09
- Build: bba956b

Steps
1. Create or rename an event with a 201-character name. The text box limits typing to 200, but a paste or a future import could go past it.

Expected: "An event name can be at most 200 characters."
Actual: `SqliteException: CHECK constraint failed`.
Evidence: `FlowTests.F03_N1_a_name_over_200_characters_gets_a_clear_message`.
Status: fixed in 62c7b1a.

---

## To check (not reproduced)

These come from reading the code. I couldn't run them, because WPF needs
Windows.

- **TC-01 (likely S2): Alt+F4 closes the full-screen booth without the PIN.**
  WPF lets Alt+F4 close a borderless window. I added a guard in 62c7b1a: the
  booth window refuses to close unless "Close the app" was chosen behind the
  PIN. To verify on Windows, run full screen, press Alt+F4 and check the app
  stays open. Then close it from the operator screen and check it closes.
- **TC-02: the Windows key, Alt+Tab, Ctrl+Esc and edge swipes still leave the
  booth.** These are known and planned for milestone 2 (keyboard hook plus a
  dedicated Windows account).
- **TC-03: live view under real load.** Frames are dropped while one is still
  being drawn. Check on the booth laptop that a webcam (and later the Canon)
  stays smooth and the CPU stays reasonable.
- **TC-04: the Windows printer adapter has never printed.** Test it with
  "Microsoft Print to PDF", then the dye-sub printer, in the manual pass.
- **TC-05: after a crash, recovery marks a session abandoned even if every
  photo was taken.** This is a gap against architecture.md, which says such
  sessions should be recomposed. It's on the milestone 2 list.
