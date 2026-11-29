# Landing page: Snap YO Shot

Built in `site/`. Preview link (private until you share it):
https://claude.ai/artifact/31tLADnsJeoVkv1rxwgfNz

- `site/content.html`: the page source.
- `site/build.py`: wraps the source into `site/index.html`, a standalone
  page for GitHub Pages or Netlify.
- `site/assets/logo.png`: your logo.

Checked: no sideways scroll at 1440 px or 390 px, no script errors, and 11
colour pairs at 0 AA failures in both light and dark.

## Sections

1. **Hero.** "A photo booth that keeps the party going." Below it: guests tap,
   pose and get a print; a knocked cable or an empty printer gets spotted and
   the host told; every photo is kept. Buttons: Call 052 575 0623 and
   WhatsApp. The picture is a drawn booth on a yellow disc, with a print
   strip coming out.
2. **The problem.** The two biggest complaint themes from `fixes.md`, in your
   own words with no reviewer quotes: a booth that stops working halfway
   through the night, and a booth that needs a technical person to run.
3. **How it works.** Tap to snap, then pose for the countdown, then take home
   a print.
4. **What makes it reliable.** Six features, all already built: the camera
   reconnects itself, the printer is checked before each print, no photo is
   lost (prints are rebuilt after a power cut), your design on every print,
   no Wi-Fi needed, and all the photos after the event.
5. **Packages.** Party, Celebration and Brand. Marked as samples, with no
   prices and "Ask for a quote". Prices are in `pricing.md`.
6. **Questions.** Space and power, Wi-Fi, how many prints, your own design,
   what if something goes wrong, setup time.
7. **Final call to action** and a footer with your number.

## Before you share it

- **Make the claims true at your first event.** Every feature on the page is
  built, but none has run on Windows yet. Do the Windows pass in
  `test-plan.md` and at least one dry-run event first. If something doesn't
  hold up, change the wording before sharing.
- **Turn on WhatsApp.** In `site/content.html`, set `COUNTRY_CODE` to `971`
  (UAE) or `972` (Israel), then run `python3 site/build.py`. The WhatsApp
  buttons only appear once it's set; until then the page shows your number
  and a Call button.
- **The packages are suggestions.** Edit what's in each one to match what
  you'll actually offer, for example magnets instead of paper prints, or no
  host on the Party package.
- **Setup times and space** in the questions (45 minutes, 2 by 3 metres) are
  typical figures. Change them to your own.
- **No reviews or "trusted by" logos yet,** on purpose. Add real client
  photos and words only with their permission, after your first events.

## Publishing on your own domain

GitHub Pages can only serve a branch's root or its `/docs` folder. So
either move `site/` to `docs/` and choose `main` / `/docs` under Settings,
Pages, or use Netlify with `site` as the publish folder. Then connect your
domain in the host's settings. `/replica-deploy` covers this.
