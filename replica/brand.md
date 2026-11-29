# Brand: Snap YO Shot

Date: 2026-11-29 (updated with your logo the same day). Angle (from
`fixes.md`, option A): a booth that checks itself before doors open, fixes its
own camera and printer hiccups, and never loses a photo.

## 1. The name

**Snap YO Shot**, written the way your logo writes it: "Snap" and "Shot" in
black script, "YO" in yellow capitals, and "PHOTOBOOTH" underneath. Guests
see it in that form. File and program names use the single word
**snapYOshot** (`snapYOshot.exe`, `%ProgramData%\snapYOshot`), and plain
text uses snapyoshot.

## 2. The checks

Screening only, not legal clearance. Before spending money on the name
(signage, a domain, a wrapped booth), have a trademark lawyer search it.

| check | where | result |
| --- | --- | --- |
| US trademark (classes 9, 41, 42) | tmsearch.uspto.gov | **to run**: the site wasn't reachable from this session |
| EU trademark | euipo.europa.eu / TMview | **to run**: not reachable |
| Canada | ised-isde.canada.ca | **to run**: not reachable |
| global | WIPO Global Brand Database | **to run**: not reachable |
| domain (.com and your country's) | `whois snapyoshot.com`, or a registrar | **to run**: no whois tool here |
| App Store / Play | search the exact name | **to run** (only matters if you ever publish an app) |
| handles | Instagram, TikTok, Facebook, X | **to run** |
| the web | web search, 2026-11-29 | **run.** No exact match for "snapyoshot". Closest: **Snapooshot** (snapooshot.com), a wedding and event photography business. Many booth companies use "Snap": Ohh Snap (Lafayette, LA), Oh Snap! Photo Booth Studio (Framingham, MA), Ooh Snap (Miami), Snap Yourself. |

**Risk to weigh: Snapooshot.** "snapYOshot" and "Snapooshot" are close in
sound and spelling, and both are event photography. That's the kind of
similarity trademark offices look at. It matters most if you trade in the
same area or online nationally. Ask the lawyer about it specifically. The
crowded "Snap" field also makes the word weak on its own; the "YO" part is
what makes it distinctive, so keep it visible in the logo.

## 3. Palette

The brand yellow is taken from your logo: **`#EDB623`** (the average of its
yellow pixels: "YO", the lens ring and the flash marks). It's very close to
the marigold first proposed (`#FFB627`), which has now been replaced by your
exact colour. Ink is black, as in the logo.

| role | value | where |
| --- | --- | --- |
| brand yellow | `#EDB623` | logo, signage, the guest screen's main button |
| brand ink | `#1A1200` | text on yellow (near-black, as in the logo) |
| brand paper | `#FFF8EC` | light backgrounds for print overlays, cards |
| stage accent / on-accent | `#EDB623` / `#1A1200` | "Tap to snap" and the primary buttons on the guest screens |
| desk accent / on-accent | `#8A4B00` / `#FFFFFF` | operator screen primary buttons (a deep shade of the yellow, so white text stays readable) |

Contrast: 36 pairs, **0 AA failures**. The guest button text is 10.0:1 on
your yellow.

**On a white background, yellow text is hard to read:** about 1.9:1, well
under the 3:1 minimum even for large text. In the logo it's fine as
decoration, but don't set words people need to read in yellow on white
(signs, overlays, the website). Use black text, or yellow on black.

## 4. The logo

You supplied it (`src/Booth.App/Assets/logo.png`, 345×347 px, transparent
background). In the app:

| use | file | how |
| --- | --- | --- |
| welcome screen (S01) | `Assets/logo.png` | the full logo, including PHOTOBOOTH and your WhatsApp number, on a white badge (the lettering is black on transparent, so it would vanish on the dark screen otherwise). Height 300 px on a 1920×1080 screen. See `design/welcome-mock.png`. |
| program icon (`snapYOshot.exe`) and window icons | `Assets/snapyoshot.ico` | 256 and 48 px: the mark (camera + Snap YO Shot) on a white rounded square; 32 and 16 px: just the lens (the "o" of Shot), because the lettering isn't readable that small |
| spare crops | `Assets/mark.png`, `Assets/lens.png` | for overlays and badges |

**Your WhatsApp number shows on the welcome screen**, because it's part of
the logo. That's free advertising to every guest. If you'd rather not, swap
`logo.png` for `mark.png` in `StageWindow.xaml`. The number is also in the
GitHub repository with the logo file, so keep that in mind if the
repository is public.

What's still needed for print and signage:

- **A larger or vector version.** 345 px is enough for the screen (it's shown
  slightly enlarged and looks a little soft) but too small for print: a 2-inch
  logo on a 300 dpi print needs at least 600 px, and banners need vector
  (SVG/PDF). Ask whoever designed it for the source file.
- **A one-colour version** (all black, and all white) for engraving,
  stickers, and white-on-dark print overlays.
- **A print-overlay badge:** the mark plus your number, sized for the bottom
  band of the four-up layout (6 in wide × 0.5 in at 300 dpi is 1800×150 px).

The logo doesn't share LumaBooth's name, and it isn't an "Oh Snap"
speech-bubble or finger-snap mark. Check it against LumaBooth's logo by eye.

## 5. Voice

**Playful, not silly. Warm, not gushing. Clear, not curt.**

| do | don't |
| --- | --- |
| "Tap to snap" | "Begin your photographic experience" |
| "Nailed it!" | "Your image has been successfully captured!!!" |
| "The camera missed that one. Please grab the host." | "Error 0x8102: capture failed" |
| "Copies for the crew?" | "Select the number of additional prints" |
| "Back in a snap" | "Service temporarily unavailable" |

Guests read it from two metres away, mid-party, so every line is short
enough to read in one glance, and errors always say what to do next.

### The 10 most-seen strings, rewritten

| screen | before | after |
| --- | --- | --- |
| S01 start button | Tap to start | **Tap to snap** |
| S01 line under the name | Strike a pose. We'll count you in. | **Grab your crew. We'll count you in.** |
| S01 with no event name | Photo booth | **Snap YO Shot** (plus the logo above it) |
| S04 retake | Retake | **Try again** |
| S05 composing | Building your print… / Just a moment. | **Making your print… / Almost there.** |
| S06 finished | Looking good! | **Nailed it!** |
| S06 copies | Want more copies? | **Copies for the crew?** |
| failure | That didn't work | **Oops, that one didn't take** |
| printer problem | The printer needs the host. Your photo is saved. | **The printer needs a hand from the host. Your photos are safe.** |
| camera reconnecting | The camera is reconnecting. One moment, please. | **The camera's waking up. One moment!** |

Also changed: the lock screen defaults ("Back in a snap" / "We're taking a
quick break. Come back soon!") and the folder error ("We can't save photos
right now. Please grab the host."). None of these echo the original's
wording.

## 6. The sweep

`sweep.py . --config replica/brand.json` was run on 2026-11-29: **clean**. No
LumaBooth, dslrBooth, Lumasoft, LumaShare or Fotoshare names or domains
appear in the product. The `replica/` planning folder is skipped by design:
it's research about the original and is never shipped.

Renamed from the working name "Booth" wherever it shows: the exe is now
**snapYOshot.exe**; window titles; the error dialog; the data folder is now
`%ProgramData%\snapYOshot`; the database is now `snapyoshot.db`; log files
are now `snapyoshot-*.log`; the README; and the setup docs. The internal
project names (`Booth.Core`, `Booth.App`, …) stay as they are: nobody sees
them, and renaming them would only churn the history.

By eye, still to do once the logo exists: the app icon (`snapYOshot.exe`
uses the default .NET icon), the print overlays you design, and any
printed signage.
