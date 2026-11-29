# Brand: snapYOshot

Date: 2026-11-29. Angle (from `fixes.md`, option A): a booth that checks
itself before doors open, fixes its own camera and printer hiccups, and never
loses a photo.

## 1. The name

**snapYOshot** is the name you chose (it's your repository's name), so no
alternatives were generated. In print it's written snapYOshot; in plain text
and file names, snapyoshot. It's short, playful, and says what happens at the
booth.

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

The brand hue is **marigold**: warm, party-bright, and visible across a dark
room. LumaBooth's own colours were never measured (no screenshots), so
`brand.json` has none for the sweep to check. When you have its logo, check
by eye that the two don't share a colour pair.

| role | value | where |
| --- | --- | --- |
| brand marigold | `#FFB627` | logo, signage, the guest screen's main button |
| brand ink | `#1A1200` | text on marigold |
| brand paper | `#FFF8EC` | light backgrounds for print overlays, cards |
| stage accent / on-accent | `#FFB627` / `#1A1200` | "Tap to snap", Nailed it, primary buttons on the guest screens |
| desk accent / on-accent | `#8A4B00` / `#FFFFFF` | operator screen primary buttons, selection bar |

All other roles (backgrounds, text, danger, success, warning, focus) are
unchanged from replica-design. Contrast: 36 pairs, **0 AA failures**. The
guest button text is 10.6:1 and the operator buttons 6.8:1. Tokens are in
`design/tokens.json`, regenerated into the WPF themes, and the design check
screenshot (`design/design-check.png`) is updated.

## 4. Logo brief

- **Idea:** a camera shutter that's also a wink. The "O" in "YO" is the
  shutter (or a lens), so the name reads as the moment of the shot.
- **Mark type:** wordmark "snapYOshot", plus a standalone symbol (the YO
  shutter) for small sizes.
- **Type:** a bold, rounded geometric sans. Lowercase "snap" and "shot",
  capital "YO" in marigold.
- **Must work:** at 16 px (favicon, the corner of a print overlay) using the
  symbol alone; at 1024 px as an app or desktop icon (no transparency); in
  one colour (ink on white, and white on black) for engraving and stickers.
- **Deliverables:** SVG wordmark and symbol; 1024×1024 icon PNG; a Windows
  `.ico` with 16, 32, 48 and 256 sizes (for `snapYOshot.exe`); a favicon set;
  a 1200×630 social image; a print-overlay corner badge at 300 dpi.
- **Must not resemble:** LumaBooth's mark, or any of the "Snap" booth
  businesses above (no "Oh Snap" speech bubble, no finger-snap hand). Put the
  drafts next to those logos and check.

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
| S01 with no event name | Photo booth | **snapYOshot** |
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
