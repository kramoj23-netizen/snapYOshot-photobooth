# Kiosk setup: the booth laptop

The app blocks the Windows keys, Alt+Tab, Alt+Esc, Ctrl+Esc and Alt+F4 while
it's full screen. Windows reserves some keys and gestures that no app can
block, and a booth also has to survive a long night. This checklist covers
both. Do it once per laptop, then re-check it before every event (see the
end).

## 1. A dedicated Windows account

1. Create a local standard user called **Booth**: Settings → Accounts → Other
   users → Add account → "I don't have this person's sign-in information" →
   "Add a user without a Microsoft account". Don't make it an administrator.
2. Sign in as Booth once, so Windows sets up the profile.
3. Make the app start on sign-in. Put a shortcut to `snapYOshot.exe` in
   `shell:startup` (Win+R, type `shell:startup`). If the data lives
   somewhere other than the default, add `--data D:\BoothData` to the
   shortcut.
4. Optional: set Windows to sign in to Booth automatically after a power cut.
   Use the `netplwiz` tool or Sysinternals Autologon. The PIN still protects
   the operator screen.

## 2. What the app can't block, and how to cover it

| escape | how to cover it |
| --- | --- |
| Ctrl+Alt+Del | Use a touch screen with no keyboard at events. If a keyboard must be there, a standard (non-admin) account limits what the menu offers. |
| Screen-edge swipes (touch) | Group Policy (`gpedit.msc`): Computer Configuration → Administrative Templates → Windows Components → Edge UI → "Allow edge swipe" = Disabled. On Windows Home, use the registry value `AllowEdgeSwipe` = 0 under `HKLM\SOFTWARE\Policies\Microsoft\Windows\EdgeUI`. |
| Touch keyboard popping up | Settings → Time & language → Typing → Touch keyboard → turn off "Show the touch keyboard when there's no keyboard attached". |
| Notifications and toasts | Settings → System → Notifications → off, or turn on Do not disturb. |
| Windows Update restarting mid-event | Settings → Windows Update → Pause updates for the event week, and set Active hours to cover your event times. |
| Sleep, screen off, screensaver | Settings → System → Power: Screen and sleep → Never (plugged in). Screensaver → None. |
| USB power saving dropping the camera | Device Manager → Universal Serial Bus controllers → each USB Root Hub → Power Management → untick "Allow the computer to turn off this device". Also Power Options → USB selective suspend → Disabled. |
| Antivirus or "Smart App Control" blocking snapYOshot.exe | Run snapYOshot.exe once at home and allow it, so it isn't blocked on site. |
| Display scaling | Keep 100% or 125%. The app scales itself, but very high scaling makes the operator screen cramped. |

Windows also has a built-in kiosk feature, **Assigned Access**. On most
editions it only runs Store apps or Edge, so this checklist uses the
dedicated account instead. On Windows Enterprise or Education, **Shell
Launcher** can make snapYOshot.exe the only shell. That's the strongest option if
you have those editions.

## 3. The camera (Canon)

1. Download EDSDK from Canon's developer programme. Registration is free.
   Copy the 64-bit `EDSDK.dll` and `EdsImage.dll` next to `snapYOshot.exe`.
2. On the camera:
   - Photo mode, not movie.
   - JPEG Large Fine, not RAW.
   - Auto power off: Disable.
   - Lens set to AF.
   - Turn on any setting that lets it shoot without a memory card ("release
     shutter without card"), since photos go straight to the PC.
3. Use an AC dummy-battery adapter. A battery dies mid-event, and the camera
   then counts as unplugged.
4. Plug it straight into the laptop, not through a hub, with a short,
   good-quality USB cable. A taped-down cable beats a reconnect.
5. In Operator → Camera, choose Canon, save, restart the app, and take a test
   shot.

## 4. The printer

1. Install the manufacturer's driver (DNP, Citizen, …), not the one Windows
   picks.
2. Set it as the Windows default printer, or choose it in Operator → Printing.
3. In each layout's editor, pick the paper size. For strips, pick the size
   with the 2-inch cut. On DNP drivers it's usually a name like
   `PC_4x6(2inch cut)` or `(4x6) x2`; the exact name depends on the model.
4. Print a test page for each layout from Operator → Printing.

## 5. Before every event (5 minutes)

- [ ] Booth signs in and the app opens full screen by itself
- [ ] Windows key, Alt+Tab and Alt+F4 do nothing on the guest screen
- [ ] The camera test shot works; the live view is smooth
- [ ] A full guest session prints, and the strip cut lands in the middle
- [ ] The operator corner asks for the PIN
- [ ] Unplug the camera for 10 s, then plug it back in: the start screen says
      "one moment" and recovers by itself
- [ ] Spare paper and ribbon are on hand
- [ ] No app or Windows updates installed this week; the app version matches the one you tested
