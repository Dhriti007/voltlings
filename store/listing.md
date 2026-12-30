# Chrome Web Store listing for Voltlings

Everything to paste into the developer dashboard. The same text works for Microsoft Edge Add-ons.

## Store listing tab

**Title** (comes from the manifest)

Voltlings: battery heroes

**Summary** (comes from the manifest, 132 characters at most)

Twenty-four small heroes, or a picture of your own, show your battery in the toolbar. They change as the charge drops.

**Description**

```
Voltlings shows your laptop's battery with a small hero.

Pick a hero and it moves into your toolbar. Its face shows how the battery is doing: excited while charging, fired up when nearly full, calm in the middle, nervous under 20%, and knocked out under 10%. The percentage sits on a badge next to it.

WHAT YOU GET
- 24 original heroes in two packs. Power sources: a lemon battery, a potato battery, the sun, a firefly, a volcano and more. Everyday heroes: caped people powered by pedal power, a power nap, a coffee kick and more.
- Your own pictures: add any picture from your computer and it becomes a hero. A plain background is taken away, and the picture gets a white sticker edge. It stays on your computer.
- Four battery shapes: Sidekick, Peekaboo, Halo and Health bar. The toolbar icon takes the shape you pick.
- Seven fill colours, including one that follows the charge from green to amber to red.
- Time left on battery, or time until full, when your computer reports it.
- An optional floating battery on web pages that you can drag anywhere. It is off until you switch it on, and Chrome asks for your permission first.
- A "Try a charge level" slider, so you can see every mood without draining your battery.

PRIVATE BY DESIGN
Voltlings collects nothing and makes no network requests. The floating battery reads nothing from the pages it sits on. Pictures you add are kept in the extension's own storage on your computer and go nowhere.

GOOD TO KNOW
- Voltlings lives in the browser toolbar. An extension cannot replace the battery icon in the Windows taskbar or the macOS menu bar.
- It needs a device with a battery. On a desktop computer it shows 100% and plugged in.
- Brave hides the battery level from extensions. In Brave, Voltlings shows your hero without a battery and tells you why.
```

**Category:** pick the closest to fun or personalisation in the dashboard's list.

**Language:** English

**Images** (all in this folder)

| Slot | File |
| --- | --- |
| Screenshots, 1280 x 800 (five at most) | `screenshot-1-pick-a-hero.png`, `screenshot-6-your-own-picture.png`, `screenshot-2-moods.png`, `screenshot-3-heroes.png` and `screenshot-5-floating-battery.png` |
| Small promo tile, 440 x 280 | `promo-small-440x280.png` |
| Marquee promo tile, 1400 x 560 | `promo-marquee-1400x560.png` |

**Homepage URL:** `https://dhriti007.github.io/voltlings/`

**Support URL:** `https://github.com/Dhriti007/voltlings/issues`

## Privacy tab

**Single purpose**

Shows the device's battery level in the browser toolbar, in the extension's popup and in an optional on-page widget, drawn with a character the user picks.

**Permission justifications**

| Permission | Justification |
| --- | --- |
| offscreen | The extension's service worker cannot call navigator.getBattery(). An offscreen document, created with the BATTERY_STATUS reason, reads the battery level and charging state and passes them to the service worker. |
| storage | Saves the user's choices (hero, battery shape, fill colour, switches), the latest battery reading and the position of the floating battery. (Pictures that the user adds as heroes are kept in the extension's own IndexedDB, which needs no permission.) |
| alarms | A one-minute alarm checks that the offscreen document is still open and refreshes the toolbar icon. |
| scripting | Registers and injects the content script that draws the optional floating battery, only after the user switches the feature on and grants the optional host permission. |
| Host permission (optional, `*://*/*`) | Requested at runtime only when the user switches on "Floating battery on web pages". Used only to draw the battery widget on top of pages. The content script reads nothing from the page. The permission is removed when the user switches the feature off. |

**Remote code:** No, I am not using remote code.

**Data usage:** tick none of the data types. Voltlings does not collect or use user data. A picture that the user adds as a hero is a file they pick themselves; it is processed and stored on their device only and is never transmitted.

Tick all three certifications (no selling of data, no unrelated use, no use for creditworthiness or lending).

**Privacy policy URL:** `https://dhriti007.github.io/voltlings/privacy.html`

## Distribution tab

**Visibility:** Public (or Unlisted to test with a link first)

**Regions:** All regions

## Microsoft Edge Add-ons

Edge has its own store, Microsoft Edge Add-ons. Registering as a developer there is free, at Partner Center (partner.microsoft.com). Upload the same `voltlings-store-upload.zip`.

What differs from the Chrome Web Store:

| Field | What to enter |
| --- | --- |
| Description | The text above. Change "Chrome asks for your permission first" to "Edge asks for your permission first". |
| Extension Store logo (required, square) | `edge-logo-300x300.png` |
| Small promotional tile, 440 x 280 | `promo-small-440x280.png` |
| Large promotional tile, 1400 x 560 | `promo-marquee-1400x560.png` |
| Screenshots (six at most) | The same five and `screenshot-4-toolbar.png`, 1280 x 800 |
| Search terms (optional, seven at most) | battery, battery level, battery indicator, laptop battery, toolbar battery, cute battery |
| Website URL | `https://dhriti007.github.io/voltlings/` |
| Privacy policy URL | `https://dhriti007.github.io/voltlings/privacy.html` |
| Notes for certification | The same as the test instructions below. |

Once the listing is live, Edge installs Voltlings in one click.

## Test instructions tab

Not needed. Voltlings has no sign-in. If you want to help the reviewer: "Open the popup and use the 'Try a charge level' slider to see every state without a draining battery."
