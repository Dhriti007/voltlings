# Voltlings: battery heroes

Voltlings shows your laptop battery with a small hero, in the Chrome toolbar and in the Windows taskbar. There are 24 original heroes, and their faces change as the charge drops.

**Website and live demo:** https://dhriti007.github.io/voltlings/

![The Voltlings popup: a hero with a battery on the left, and the hero picker and options on the right](site/img/popup-everyday.png)

- **Toolbar icon:** the hero's face, redrawn whenever the battery changes, with the percentage as a badge.
- **Popup:** pick a hero, a battery shape and a fill colour, and see how long the charge will last.
- **Floating battery (optional):** a small draggable battery on web pages. Off by default.
- **Windows taskbar app:** the hero sits on the Windows battery icon in the taskbar, with a level bar and the percentage, plus a floating battery on the desktop.
- **Private:** it collects nothing and makes no network requests. See [privacy.html](privacy.html).

The heroes come in two packs:

- **Power sources:** twelve creatures, each a different kind of power (a lemon battery, a potato battery, the sun, a firefly, and so on).
- **Everyday heroes:** twelve caped people, each powered by something ordinary (pedal power, a power nap, a coffee kick, a strong signal, and so on).

## Install the Chrome extension

Voltlings is built for current versions of Chrome, Edge and other Chromium browsers. Firefox and Safari do not let web code read the battery, so it cannot run there.

1. Download `voltlings-extension.zip` from the [latest release](../../releases/latest) and unzip it somewhere you will keep it.
2. Open `chrome://extensions` and switch on **Developer mode** (top right).
3. Click **Load unpacked** and pick the `voltlings` folder.
4. Click the puzzle-piece button in the toolbar and pin **Voltlings**.

A browser extension only changes things inside the browser. For the Windows taskbar, use the app below.

## Install the Windows app

Made for Windows 11. Nothing to install: it is one small program. It should also run on Windows 10, but it has not been tested there.

1. Download `Voltlings-Windows.zip` from the [latest release](../../releases/latest) and unzip it.
2. Double-click `Voltlings.exe`. The first time, Windows may show "Windows protected your PC", because the app is new and not signed. Click **More info**, then **Run anyway**.
3. A floating battery with your hero appears in the corner of the screen, and a hero icon with a level bar appears in the taskbar tray. If the tray icon is hidden, click the **^** arrow and drag the hero onto the taskbar.

Your hero appears on the battery icon in the taskbar. Clicks go through to Windows, so the battery icon works as before. To pick another hero, change the fill colour, switch the floating battery on or off, or start Voltlings with Windows, click the **^** arrow near the clock and right-click the hero there (or right-click the floating battery).

To update, download the new zip and double-click the new `Voltlings.exe`. It takes over from the copy that is running.

#### How the taskbar battery works

Windows does not let any app replace its own battery icon, and Windows 11 has no setting to hide it. So Voltlings draws the hero in a small see-through window that sits exactly on top of the icon:

- **Finding the icon:** Voltlings asks Windows where the icon is, the way a screen reader does (UI Automation). On Windows 11 in English it is the tray button whose name contains "Battery". In other languages it looks for the number Windows shows beside the icon, or for the last button before the clock whose name holds the current charge.
- **Hiding the icon:** the band behind the hero is painted in the taskbar's own colour, read from the screen just above it twice a second.
- **Staying out of the way:** clicks pass through, and the hero steps aside while a full-screen app, a menu or a panel is in front of the taskbar.
- **If the icon can't be found:** after half a minute the hero waits in the taskbar next to the clock. Drag it onto the battery icon, then right-click it and choose **Lock the taskbar battery in place**. The same is available any time under **Taskbar battery > Place it by hand**.

What was found is noted in `%AppData%\Voltlings\taskbar.txt`, which helps when the hero lands in the wrong place.

## Moods

| Battery | Face |
| --- | --- |
| Plugged in | Excited, with a bolt |
| 80% and up | Fired up |
| 21% to 79% | Calm |
| 11% to 20% | Nervous |
| 10% and under | Knocked out |

Below 21% the fill always turns red, whatever colour is picked. Use **Try a charge level** in the popup to see every mood without draining your battery.

## What is in this repository

```
extension/            the extension itself (this folder is what gets installed)
  manifest.json         settings and permissions
  background.js         keeps the toolbar icon, badge and page widget up to date
  offscreen.html/.js    hidden page that reads the battery (a service worker cannot)
  lib/shapes.js         small vector toolkit: path builders, SVG and canvas renderers
  lib/parts.js          shared parts: moods, faces, capes, and the little person body
  lib/pack-sources.js   pack 1, "Power sources"
  lib/pack-everyday.js  pack 2, "Everyday heroes"
  lib/cast.js           the list of packs and heroes
  lib/scenes.js         battery styles, colours, toolbar icon, status wording
  lib/digits.js         outlines of 0-9 and % (generated from the Titan One font)
  popup/                the popup window
  content/widget.js     the floating battery on web pages
windows/              the Windows taskbar app (C#, one small exe)
  Program.cs            the whole app
  assets/               hero pictures, made from the extension's drawing code
  tools/make-assets.mjs remakes those pictures after you change or add heroes
index.html, site/     the project website, with a live demo that uses the extension's code
privacy.html          the privacy policy
store/                text and images for the Chrome Web Store listing
.github/workflows/    builds the zip files for each release
```

All drawings are plain lists of vector paths, so the same hero can be drawn as SVG in the popup, on a canvas for the toolbar icon, and with DOM calls on web pages. There are no image files to manage.

## Work on it

Load the `extension` folder with **Load unpacked** (see Install). After a change, press the reload arrow on the Voltlings card in `chrome://extensions`.

To design at a fixed battery state, open the popup as a page:
`chrome-extension://<your extension id>/popup/popup.html?level=15&charging=0&left=40`

To preview the website, serve this folder with any static web server, for example `python3 -m http.server`, and open the address it prints.

### Add your own hero

Open a pack file in `extension/lib/`, copy one entry, and change:

- `id`, `name`, `power`: how it is saved and what the popup shows
- `pack`: which pack it appears in
- `stage`: the background colour of the popup when it is picked
- `color`: its signature colour (used by the "Hero's colour" fill)
- `skin`: the colour of its paws in the Peekaboo style
- `faceY`: where the middle of its face sits in the 100 x 100 box
- `draw()`: the shapes, back to front

`draw()` receives `{ mood, level, charging, peek }`, so a hero can react to the battery the way Lumen's bulb dims, Magmo stops erupting and Tizzy's balloon shrinks.

The people in `pack-everyday.js` share one body, `person()` in `lib/parts.js`. A new person only needs colours plus a few shapes for hair, an emblem and props.

To add a whole pack, make a new pack file, then add it to `PACKS` and `HEROES` in `lib/cast.js`. The popup and the website show a button for it automatically. Only add artwork you made or have the rights to use.

After changing or adding heroes, run `node windows/tools/make-assets.mjs` so the Windows app gets them too. It needs `rsvg-convert` and ImageMagick.

### Build the Windows app

On Windows with the .NET SDK: `dotnet build windows/Voltlings.Tray.csproj -c Release -o build`. Every push that touches `windows/` is also built on GitHub by the "Windows app" workflow, which puts test pictures, a screenshot and the exe on the `ci-renders` branch.

### Release a new version

1. Change `"version"` in `extension/manifest.json`.
2. Commit, tag the commit with the same number, and push the tag: `git tag v0.3.0 && git push origin v0.3.0`.

The release workflow builds `voltlings-extension.zip` (for installing by hand), `voltlings-store-upload.zip` (for the Chrome Web Store and Edge Add-ons) and `Voltlings-Windows.zip` (the Windows app), and attaches them to a new GitHub release. You can also start it with **Run workflow** on the Actions tab.

## Permissions

| Permission | Why |
| --- | --- |
| `offscreen` | Opens the hidden page that reads the battery level. |
| `storage` | Saves your choices. |
| `alarms` | Checks once a minute that the icon is still current. |
| `scripting` | Adds the floating battery to pages, only after you switch it on. |
| Access to web pages (optional) | Asked for only when you switch on the floating battery, and given back when you switch it off. |

## Credits

Fonts: Titan One by Rodrigo Fuenzalida and Gabarito by Naipe Foundry, both under the SIL Open Font License (see `extension/fonts/`).
