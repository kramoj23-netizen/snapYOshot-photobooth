# Components: Booth

Tokens: `tokens.json` → `Stage.xaml` / `Desk.xaml` / `Shared.xaml` (run
`gen_tokens.py`). Every control style uses only `{DynamicResource Brush.*}`,
`Type.*`, `Space.*`, `Radius.*`, `Target.*` and `Motion.*`. No raw hex values
or pixel sizes in a style or screen. If a value is missing, add a token.

**Not measured from LumaBooth.** There were no reference screenshots, so this
is an original system built for the job: dark, huge and touch-first for guests;
light and dense for the operator. When screenshots arrive, use them to check
layout and hierarchy only, never colours or artwork.

Assets: Inter (SIL OFL), embedded under `/Fonts`. Icons are Lucide (ISC
licence), converted to `Geometry` resources. Sounds (countdown beep, shutter)
are your own recordings or CC0. Nothing is taken from the original.

Accessibility basics for every control: a real WPF control or one with an
`AutomationPeer`; `AutomationProperties.Name` set; a visible focus ring
(2 px `Brush.Focus`, offset 2) on keyboard focus; operable by keyboard for
operator testing. The guest countdowns are timed by nature (the real-time
exception in WCAG 2.2.1), but everything after capture can be extended by a
tap. The operator setting **Reduce motion** turns off scaling and the flash
animation; the digits still change.

---

## Stage (guest) components

```
StageButton
  variants  primary (bg accent, text on-accent), secondary (bg surface, 2px border, text text),
            quiet (no fill, text text-muted)
  sizes     min height Target.StageMin 112, primary height Target.StagePrimary 160,
            min width 320, padding 32 x 48
  states    default, pressed (scale .97, Motion.Fast), focus-visible (3px ring focus),
            disabled (opacity .4, not hit-testable), busy (label stays, spinner replaces icon)
  tokens    radius xl 28, type stage lg 48/600, icon 48
  behaviour fires on touch-up, not touch-down; ignores a second tap until the command finishes
            (the busy state), so double taps are harmless
  a11y      Button, AutomationProperties.Name = label, Enter/Space activate
  used on   S01 start, S04 retake, S06 print/done, S08 unlock
```

```
CountdownDigits
  variants  first-photo, later-photo (same look; different duration from settings)
  states    counting (digit N), smile (final 0.5 s: text "Smile" in place of the digit, optional),
            capturing (hidden while the flash plays)
  tokens    type stage countdown 360/800, text stage-text over a 40% scrim pill,
            Motion.CountdownTick per digit, Motion.Base digit entry (scale 1.15 → 1, fade in)
  layout    centred over the live view, never covering the guests' faces' likely band:
            sits in the upper third on portrait, centre on landscape
  a11y      LiveRegion polite: announces the number. Reduce motion: no scale.
  used on   S03
```

```
LiveViewFrame
  variants  mirrored (default, from settings), unmirrored
  states    live, frozen (last frame held while the shutter fires), no-signal
            ("Camera reconnecting" + spinner, bg surface), error (message + operator hint)
  tokens    aspect 3:2 (from layout.live-view-aspect), radius lg 16, letterbox bg stage-bg
  behaviour fills the safe area (Layout.StageSafe 64); crops to the placeholder's aspect when
            the layout's slot isn't 3:2, with a thin guide overlay showing what will print
  a11y      decorative; status text has a LiveRegion
  used on   S03, S13 preview
```

```
CaptureFlash
  states    idle (collapsed), firing
  tokens    bg stage-flash, opacity 0 → .9 → 0 over Motion.Flash 180 ms
  behaviour full-screen overlay, not hit-testable. Disabled by Reduce motion
            (a 1-frame white border pulse instead).
  used on   S03
```

```
ShotCounter
  variants  dots (1-4 dots, current filled), text ("2 of 4")
  states    pending, current, done, retaken (done with a small redo icon)
  tokens    dot 24, gap 16, filled text, empty border-input 2px; type stage body 32
  a11y      Name "Photo 2 of 4"
  used on   S03, S04
```

```
AutoAdvanceRing
  states    running (ring depletes), paused (operator touched), done
  tokens    ring 6px, track border, progress text-muted; sits on the right of the button it
            will press
  behaviour a tap anywhere on S04/S06 other than a button extends the time once
  a11y      Name "Continuing in 3 seconds"
  used on   S04, S06, S08 (auto-unlock)
```

```
ShotReview
  states    showing (the photo as it will print in its slot, with the overlay), retake-unavailable
            (retake button hidden when retakes_per_session is used up, with no empty gap)
  tokens    photo radius lg, shadow stage-lift, buttons StageButton secondary (Retake) and
            the AutoAdvanceRing
  used on   S04
```

```
LayoutPreview
  variants  full (S06, fits the safe area), tile (S02, S16, 280 wide)
  states    composing (skeleton in the layout's aspect, bg surface, shimmer off under Reduce motion),
            ready, error ("Couldn't build your print. Ask the host." + operator code)
  tokens    radius md 10, shadow stage-lift, selected border 4px accent
  used on   S02, S05, S06, S16
```

```
CopiesStepper
  variants  hidden when guest_max_copies = 0
  states    min (minus disabled), value, max (plus disabled)
  tokens    two StageButton secondary squares 112, value type stage xl 72
  a11y      Name "Copies, 1"; +/- keys
  used on   S06
```

```
StageMessage (full screen)
  variants  printing, locked, reconnecting, error
  states    with icon, with heading + body, with AutoAdvanceRing, with PIN entry trigger
  tokens    heading stage display 120/800, body stage lg 48 text-muted, icon 96
  used on   S05, S07, S08
```

```
PinPad
  variants  stage (S08, keys 112), desk (exit / operator, keys 64)
  states    empty, typing (dots fill), wrong (shake 2x, Motion.Base, "Try again"), locked out
            ("Wait 60 s", keys disabled), ok
  tokens    keys StageButton secondary; dots 20, filled text
  behaviour no characters echoed, only dots; 5 wrong tries starts a 60 s lockout
            (Security.VerifyPin)
  a11y      each key is a Button; the field announces "3 digits entered", never the digits
  used on   S08, S15, the kiosk exit
```

```
OperatorHotspot
  states    idle (invisible 96x96 in the top-left corner), armed (after 5 taps in 3 s)
  behaviour 5 taps opens the PinPad. Never visible to guests.
  used on   S01, S08
```

---

## Desk (operator) components

```
Button
  variants  primary (bg accent, text on-accent), secondary (bg bg, 1px border-input, text text),
            ghost (text text, no border), danger (bg danger, text on-danger)
  sizes     sm 32 (dense tables only), md 44 (default, Target.DeskMin), lg 52
  states    default, hover (surface overlay 6%), pressed, focus-visible (2px ring focus, offset 2),
            disabled, busy (label kept, spinner on the left)
  tokens    radius md 10, type desk sm 14/600, padding 0 16
  a11y      Button, Enter/Space, Name = label
  used on   S09-S16
```

```
TextField / NumberField
  variants  text, number with unit suffix (s, in, mm, °, copies), search
  states    default, hover, focus (2px border focus), invalid (border danger + message below,
            AutomationProperties.HelpText = message), disabled, read-only
  tokens    height 44, radius sm 6, 1px border-input, label type desk sm/600 above,
            help text desk xs text-muted
  behaviour number fields: arrow keys ±1, Shift ±10; validated on blur and on save against
            the same limits as the database checks (countdown 0-30 s, etc.)
  used on   S09, S10, S11, S14, S15
```

```
Toggle
  states    off, on, focus, disabled
  tokens    track 44x24, on bg accent, off bg border-input, knob bg
  a11y      CheckBox with toggle template; Name = label; Space toggles
  used on   S10 mirror, S14 auto print, S15 full screen
```

```
Select / DevicePicker
  variants  plain select, device (adds a StatusPill and a Test button)
  states    loading (scanning…), empty ("No camera found. Check the USB cable and that the camera
            is on."), list, selected, error
  tokens    as TextField; list rows 48 (Target.DeskRow)
  used on   S13, S14
```

```
StatusPill
  variants  ready (success), busy (text-muted), warning (warning), error (danger)
  tokens    height 24, radius pill, type desk xs/500, dot 8 + label, bg surface
  used on   S09 header (camera, printer, disk), S13, S14
```

```
SettingsSection
  parts     heading (desk lg 20/600), description (desk sm text-muted), rows of fields
  states    clean, dirty (Save bar appears at the bottom), saving, saved (toast), error
  tokens    padding 24, gap 16, border-bottom 1px border, content max Layout.DeskContentMax 1200
  used on   S10, S12, S14, S15
```

```
SidebarNav
  items     Events, Capture, Layouts, Screens, Camera, Printing, Security, Gallery, Launch booth
  states    default, hover, current (bg surface, 3px left bar accent, text text/600), focus
  tokens    width Layout.DeskSidebar 240, rows 44, type desk sm
  a11y      ListBox with a navigation role; Up/Down + Enter
  used on   S09-S16 shell
```

```
EventRow
  states    normal, active (StatusPill "Running"), hover, selected, renaming (inline TextField)
  parts     name, date, sessions count, layout count, row actions (Launch, Rename, Delete)
  tokens    height 56, border-bottom border
  empty     "No events yet. Create one for your next booking." + primary "New event"
  used on   S09
```

```
SessionTile
  states    ready, abandoned (muted with "Incomplete" pill), printed (copies badge), selected
  parts     LayoutPreview tile, time, print count, Reprint button
  empty     "No sessions yet for this event."
  used on   S16
```

```
LayoutCanvas
  parts     print-size canvas scaled to fit, rulers in inches, 2x6 cut guide line when
            cut_mode = strip_2x6 (draws one strip, ghosts the copy), overlay image layer,
            placeholders
  states    empty ("Add a photo slot" + drop zone for a PNG overlay), editing, overlay missing
  tokens    canvas shadow card on surface, guides focus at 50%, safe-margin guide 1/8 in dashed
            border-input
  used on   S11
```

```
PlaceholderBox
  states    default (numbered 1-4, hatched fill), hover, selected (8 handles + rotate handle,
            2px selection), dragging, rotating (angle readout), invalid (outside the canvas:
            danger border)
  behaviour arrow keys move 1/100 in (Shift 1/10 in), exact values in the side panel, snap to
            the canvas centre and edges, Delete removes, Ctrl+D duplicates, max 4 (the add button
            disables at 4 with the reason shown)
  a11y      each box is focusable, Name "Photo slot 2, 1.8 by 1.4 inches"
  used on   S11
```

```
ConfirmDialog
  variants  neutral, destructive (Delete event: lists sessions and file count, type the event
            name to confirm)
  states    open, busy, error
  tokens    radius lg, shadow pop, width 480, scrim 40%
  a11y      modal, focus trapped, Esc cancels, initial focus on the safe button
  used on   S09, S11, S16
```

```
Toast / OperatorAlert
  variants  toast (saved, printed), alert (printer out of ribbon, camera lost, disk low)
  states    info, success, warning, error; alerts stay until handled
  tokens    toast bottom-right, radius md, shadow pop; alert full-width bar at the top, bg
            warning/danger tint with text in the matching role
  behaviour on the stage, operator alerts never show to guests; they show as a small dot on the
            OperatorHotspot corner and in full on the desk
  used on   all desk screens
```

---

## Design check

`preview.html` renders every stage and desk component above with
`tokens.css`, at stage 1920 wide and desk 1366 wide. Screenshot it after each
token change (`design-check.png`). The real check is the WPF `/design`
window in `Booth.App` (Step 4 below), built before any screen.

## Step 4 for the build (to do on Windows)

Build `Booth.App/DesignWindow.xaml`: one scrolling window with every
component above in every state. Toggle Stage/Desk, Reduce motion, and
1920x1080 / 1080x1920 / 1366x768. Screenshot it. That is the design system
check `/replica-build` starts from. It can't be built here: this cloud
session runs on Linux, and WPF needs Windows.
