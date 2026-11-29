# What LumaBooth users hate, and what to fix in Booth

Date: 2026-11-29.

## The sample, and its limits

- **500 App Store reviews** of **LumaBooth for iPad / iPhone** (app id
  1162206015), from Apple's official customer-reviews feed, February 2021 to
  November 2026. Ratings: 367 ★5, 56 ★4, 27 ★3, 13 ★2, 37 ★1. 497 left after
  the ranking tool removed 3 duplicates. All are in
  `research/reviews.csv`, with the review's title and text exactly as
  written.
- **One source only.** Hacker News search found nothing relevant. Reddit,
  G2, Capterra and Trustpilot weren't read: this session can't reach them,
  and their terms rule out automated collection. So every theme below is
  **thin** by the skill's rule. Treat these as strong hints, not proven
  trends.
- **Not the Windows app.** These reviews are of the iPad app. It's the same
  company, the same account, dashboard and sharing services, and many of the
  same features. Themes about the iPad itself (photo-library permission, the
  screen flash) don't apply to a Windows DSLR booth and are marked so.
- **Links.** Apple gives individual reviews no public web link, so each quote
  links to the official feed page it came from, plus its **review ID** for
  lookup.
- **Counts** come from reading all 77 reviews of ★1 to ★3 by hand and tagging
  them (`research/hand-tags.json`). The ranking tool's own output is in
  `research/feedback.md`. Its "price" count of 64 includes happy reviews
  ("the price is great"), so the hand counts are used here. One review can
  carry several tags.

## 1. What they hate

| # | problem | low-rated reviews | ★1 | since 2025 | quotes (review ID) |
| --- | --- | --- | --- | --- | --- |
| 1 | It fails or freezes during the event, after working at home | 18 | 7 | 10 | "Siempre hago mis test en casa y cuando es dia del evento siempre falla." (13948847726, ★2) · "Besides needing to babysit the iPad for occasional hangs, the releases are just dumped on you and screw you over." (8151844684, ★2) |
| 2 | Confusing and slow to set up | 17 | 10 | 13 | "I have spent several hours trying to set this up and hours back and forth with the chat box." (14546643902, ★1) · "For a Photo Booth type use it needs to be easy to use." (14069092550, ★1) |
| 3 | Billed after cancelling, no refund | 9 | 7 | 5 | "I cancelled the next week, but continued to be billed for the next month." (14171254673, ★1) |
| 4 | Price, plus extra subscriptions for features people assumed were included | 8 | 3 | 4 | "u have to pay a 2nd subscription to get those features." (11147151329, ★1) · "the only complaint I have is having to pay separately for the sharestation app." (13245253243, ★3) |
| 5 | An update broke something, or the product was discontinued | 8 | 5 | 3 | "Purchased DSLRbooth from them 13 months ago for $80 and now they have discontinued that software for mac." (12108846333, ★1) |
| 6 | Support doesn't help | 7 | 5 | 3 | "I’ve been trying all day to get some type of help and the HD is no help at all." (13771170810, ★1) |
| 7 | Printing stops after the first print, or the printer drops | 5 | 1 | **5** | "Event prints one picture and stops printing the next ones even though I started a session right after it." (14102573146, ★2) · "It also disconnects from the printer constantly, i end up having to print manually through WCM Website." (13402941163, ★2) |
| 8 | Login, lock and account trouble | 5 | 4 | 1 | "The lock is asking for a password that I didn’t create" (12094465157, ★2) |
| 9 | Loses the camera, especially after sitting idle (very thin) | 3 | 2 | 2 | "the last few months this app has constantly lost connection with my camera randomly." (13167813327, ★1) · "The app would be fine if it didn’t freeze up or say “it lost connection” when it sits idle for a while." (12092778022, ★3) |

## 2. What is missing

| # | request | low-rated reviews | quotes (review ID) |
| --- | --- | --- | --- |
| 1 | Making templates, overlays and the welcome screen: sizes, ratios, transparency | 10 | "it’s difficult to get a proper dimension for the 360 Overlays." (13448527790, ★3) · "PLEASE PUT IT BACK TO LETTING HEIGHT AND WIDTH BE ADJUSTED SEPARATELY PLEASE" (12027172309, ★1) · "Currently anything you import as an image to the welcome screen is downscaled to 1366x1024." (12869382854, ★3) |
| 2 | Guests getting their photos reliably (QR, SMS, uploads, FTP/Dropbox) | 10 | "took 50 photos and only 42 were uploaded" (10608029191, ★1) · "Luckily it saved all the photos to my iPad but then I had to send a link to my shared album to all my guests." (13543525675, ★3) |
| 3 | Control over capture: number of photos, mirror | 5 | "Good app but it won’t let me change how many pictures it takes" (12481399440, ★3). Screen flash requests are iPad-only and don't apply. |

## 3. What is unsolved

- **The host who isn't a tech person** (17 "confusing" reviews, many from
  people running one party): "Multiple pieces of software all with similar
  names all under the same company is super confusing." (11122036676, ★1).
  A booth that's one app on one laptop, set up once by you, never puts your
  clients in that position.
- **Trusting it on the day** (18 reliability, 5 printing, 3 camera). The pain
  isn't any single bug: it's not knowing whether tonight will work after a
  test at home did.
- **Owning the tool.** Being billed after cancelling, second subscriptions,
  and a paid desktop product being discontinued all come down to renting
  software you depend on for income. You own Booth outright.

## Already answered by how Booth is built (no work)

| theme | why it doesn't apply to Booth |
| --- | --- |
| Billing, cancelling, second subscriptions (17) | no subscription and no add-on apps: you own the code |
| Login and account trouble (5) | no account: one local PIN, set by you |
| Discontinued product or forced updates (8) | you decide when to update; never during an event week (now in kiosk-setup.md) |
| Support (7) | you are the support, with a log file and on-screen alerts that say what's wrong |
| Camera dropping mid-session | the watchdog, retry and "one moment" screen are built and tested |
| Photo-library permissions, screen flash (iPad) | not applicable to a Windows DSLR booth |

## 4. The fix plan

Chosen by evidence times how cheap the fix is. These are added to
`features.csv` with `original = no`. "No" means not described in anything
read here, not proven absent.

| # | fix | size | skill | evidence |
| --- | --- | --- | --- | --- |
| 1 | **Event-day self-check.** When the app starts and when the booth is unlocked: a test shot, the printer's status, free disk space, a layout present, a PIN set. Green or red on the operator screen; the booth only opens when the camera and layout pass. | S | /replica-build | fails at the event after a home test (18), printing (5), camera (3) |
| 2 | **Print job tracking.** Follow every job in the Windows spooler until it has printed; alert if one stalls for over 60 s or errors; show how many are queued. | M | /replica-build | printing stops after the first print (5, all from 2025 on) |
| 3 | **Idle keep-alive.** While idle, check every few minutes that the camera still answers, and keep the Canon from sleeping; add a 4-hour idle soak to the test plan. | S | /replica-build, /replica-test | "lost connection when it sits idle" (3, very thin, but cheap and high-stakes) |
| 4 | **Blank overlay export.** Save a PNG at the layout's exact pixel size, with the photo slots cut out and labelled, ready to design over in Canva or Photoshop. | S | /replica-build | overlay and template sizes (10) |
| 5 | **Event photo export.** One button copies an event's prints (and optionally the originals) to a USB stick or folder, so you can deliver everything to the client the next day. | S | /replica-build | guests not getting photos, missing uploads (10) |
| 6 | **Event setup checklist.** One page that walks a new event through name, layout, timing, test shot, test print and PIN, with ticks. | M | /replica-build | confusing setup (17) |
| 7 | **App version in the operator header**, plus "don't update in an event week" in kiosk-setup.md (done). | S | /replica-build | updates broke something (8) |

Out of scope for now: QR/SMS sharing (outside the slice; fix 5 covers the
delivery need offline) and 360/video overlays.

## 5. The angle

Booth is for your own business, so the angle is the promise you make to
clients, not a product pitch. Three options:

```
A. For couples and companies who've seen a photo booth freeze mid-party,
   we run a booth that checks itself before doors open, fixes its own camera and printer hiccups,
   and never loses a photo.
   Evidence: fails during the event 18 + printing 5 + camera 3 low-rated reviews, 1 source.

B. For hosts who just want photos, not a setup project,
   we arrive with everything set up and tested; there's nothing for you to configure.
   Evidence: confusing setup 17 low-rated reviews, 1 source.

C. For booth operators tired of renting software they depend on,
   you own the booth software outright: no subscription, no add-ons, no forced updates.
   Evidence: billing 9 + price 8 + updates 8 low-rated reviews, 1 source.
```

**Recommended: A.** It's the theme with the most low-rated reviews and the
most recent ones (10 of 18 from 2025 on). Fixes 1 to 3 back it directly, and
the watchdog and recovery already built do too. It's also what a client
actually fears. C matters to you but not to your clients; keep it for the
day you might sell the software. Don't name the original in any of your
marketing.

These are research quotes from reviewers. Don't use them as testimonials.
