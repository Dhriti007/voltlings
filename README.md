# Voltlings: battery heroes

Voltlings shows your battery with a small hero: in the browser toolbar, on the Windows taskbar and on your phone. There are 24 original heroes, and their faces change as the charge drops. You can also add any picture of your own and use that as your hero.

**Website and live demo:** https://dhriti007.github.io/voltlings/

**Phone app:** https://dhriti007.github.io/voltlings/app/

![The Voltlings popup: a hero with a battery on the left, and the hero picker and options on the right](site/img/popup-everyday.png)

- **Toolbar icon:** the hero's face in the battery shape you picked, redrawn whenever the battery changes, with the percentage as a badge.
- **Popup:** pick a hero, a battery shape and a fill colour, and see how long the charge will last.
- **Floating battery (optional):** a small draggable battery on web pages. Off by default.
- **Windows taskbar app:** the hero sits on the Windows battery icon in the taskbar, in the battery shape you pick and with the percentage, plus a floating battery on the desktop.
- **Android app:** the hero sits on the phone's own battery icon, at the top of the screen, in every app.
- **Four battery shapes:** Sidekick, Peekaboo, Halo and Health bar. The one you pick shows everywhere, on the small icons too. See [Battery shapes](#battery-shapes).
- **Phone web app:** the same heroes on Android phones and iPhones. Add it to the home screen and it works without a connection. It has a full-screen view for a phone on its charger.
- **Your own pictures (new):** add any picture from your device and it becomes a hero, in the extension, the phone app, the Android app and the Windows app. See [Use your own picture](#use-your-own-picture).
- **Private:** it collects nothing and sends nothing anywhere. Pictures you add stay on your device. See [privacy.html](privacy.html).

The heroes come in two packs:

- **Power sources:** twelve creatures, each a different kind of power (a lemon battery, a potato battery, the sun, a firefly, and so on).
- **Everyday heroes:** twelve caped people, each powered by something ordinary (pedal power, a power nap, a coffee kick, a strong signal, and so on).

A third pack, **My pictures**, holds the pictures you add yourself. It is empty until you add one, and it is different on every device.

## Where it works

| Where | What to use | Shows the real charge |
| --- | --- | --- |
| Chrome, Edge, Opera, Vivaldi on a computer | The extension | Yes |
| Brave on a computer | The extension, hero only | No. Brave hides the battery (see below) |
| Windows 11 | The taskbar app | Yes, whichever browser you use |
| Android 8 and newer: Samsung, Xiaomi, Redmi, POCO, realme, Motorola and most others | The Android app | Yes, on the phone's own battery icon |
| Android: Chrome, Samsung Internet and most other browsers | The phone app | Yes, and it follows the battery as it changes |
| iPhone and iPad | The phone app with a Shortcut | Yes, each time you open it |
| Firefox and Safari on a computer | Nothing yet | No. They do not let web code read the battery |

## Install the browser extension

The same extension works in every browser built on Chromium. Only the address of the extensions page differs.

1. Download `voltlings-extension.zip` from the [latest release](../../releases/latest) and unzip it somewhere you will keep it.
2. Open your browser's extensions page and switch on **Developer mode**.
3. Click **Load unpacked** and pick the `voltlings` folder.
4. Show the hero in the toolbar (last column of the table).

| Browser | Extensions page | To show the hero in the toolbar |
| --- | --- | --- |
| Chrome | `chrome://extensions` | Click the puzzle-piece button and pin **Voltlings** |
| Edge | `edge://extensions` | Click the puzzle-piece button and choose to show **Voltlings** in the toolbar |
| Opera | `opera://extensions` | Click the cube button and pin **Voltlings** |
| Vivaldi | `vivaldi://extensions` | It appears next to the address bar |

A browser extension only changes things inside the browser. For the Windows taskbar, use the app below.

### Brave

Brave hides the battery from every website and extension, to stop sites from telling people apart by their battery. Whatever the real charge is, it answers "100%, plugged in". There is no setting for this and no extension can get around it.

So in Brave, Voltlings shows your hero without a battery, puts a question mark where the percentage would be, and says why. It never shows a made-up 100%. On Windows, the taskbar app shows the real charge whichever browser you use. The DuckDuckGo browser hides the battery the same way, and the phone app handles it the same way.

### Firefox and Safari

Firefox and Safari do not have the battery reading at all, so there is no Voltlings extension for them.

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

## Install the Android app

The Android app puts your hero on the phone's own battery icon: at the top of the screen, in every app. It is tested on virtual phones with Android 11 to 17, and it runs on a real Samsung phone, where the hero also shows in the open notification panel. Phones of other makers are not tried yet, so please [tell us](../../issues) how it runs on yours.

You need a Windows PC and a USB cable once, for the install:

1. Download `Voltlings-Android.zip` from the [latest release](../../releases/latest) and unzip it.
2. Open `README.txt` and get your phone ready. It has the steps for Samsung, Xiaomi, Redmi, POCO, realme and Motorola. All of them switch on **USB debugging**; Xiaomi phones want two more switches.
3. Connect the phone and double-click `Install on my phone.bat`. It sees which phone you have, installs the app and says what to do if the phone refuses.
4. On the phone, the app opens and shows three steps that switch it on in the Accessibility settings.

Why the cable? Voltlings is not in the Play Store, and in some countries, India among them, Google Play Protect blocks apps that ask for the Accessibility permission when they are installed straight on the phone. Elsewhere you can also copy `voltlings-android.apk` to the phone and open it there.

Xiaomi, Redmi, POCO and realme phones close apps to save battery. The app has a tip, **Does it switch off by itself?**, with the two settings that stop that.

#### How the Android battery icon works

Android does not let any app replace its battery icon. An accessibility service may draw above the status bar, though, so that is what the app is:

- **Finding the icon:** it asks the status bar for its items, the way a screen reader does. Google, Samsung, Xiaomi, realme and Motorola all name the battery icon `com.android.systemui:id/battery`. Xiaomi keeps that name away from screen readers, so there the app asks for all items.
- **Covering the icon:** the hero is drawn in a small see-through window exactly on top of it. Touches go through. Each battery shape is fitted to the room the phone leaves around the icon.
- **In the notification panel:** an open panel covers the status bar, and many phones show the battery icon once more in the panel's own top rows. Google's phones have it in the status bar's place at first and two rows further down in the quick settings; Samsung's have it one row down. The hero moves onto that icon. It waits until the panel has stopped sliding, and it stays away where a panel shows no battery icon, or has a sentence beside it ("1 day, 3 hr left").
- **Staying out of the way:** the hero steps aside for full-screen apps, the phone's own charging animation, and the green sign for camera and microphone.
- **If the icon can't be found:** the hero waits where this maker's phones usually have it, and the app asks you to move it into place with **Fine-tune the spot**.

The app has no permission to use the internet. Some banking apps refuse to open while any app has the Accessibility permission; the app has a switch that gives it back for a while. More about the code is in [android/README.md](android/README.md).

## Use it on your phone

Open **https://dhriti007.github.io/voltlings/app/** on the phone. It is a web app, so there is nothing to download from a store.

### Android

Open it in Chrome or Samsung Internet. It shows your real battery and follows it as it changes. To keep it, choose **Add to Home screen** (the app offers a button when the browser allows it). After that it opens like an app and works without a connection.

**Full screen** shows only the hero and keeps the screen on, for a phone on its charger.

Brave and DuckDuckGo hide the battery level on phones too, and Firefox does not share it. The app says so when that happens.

### iPhone and iPad

Apple does not let any web page read the battery, in any browser. The Shortcuts app can read it, and it can hand the number to Voltlings. The app shows these steps too:

1. Open the app, pick your hero, battery and colour, and tap **Copy my link**.
2. Open the **Shortcuts** app and tap **+**. Add the action **Get Battery Level**.
3. Add the action **Open URLs** and paste your link into it. Then tap **Battery Level** above the keyboard, so it sits at the very end of the link.
4. Name the shortcut Voltlings and tap **Done**.

Each tap on the shortcut takes a fresh reading and opens your hero in Safari. To keep it on the Home Screen, open the shortcut's details and choose **Add to Home Screen**. The app offers a picture of your hero to use as its icon.

The link looks like this. Everything after the `#` stays in the browser and is never sent to a server:

```
https://dhriti007.github.io/voltlings/app/#hero=mocha&style=peek&color=grape&level=62
```

| Part | Values |
| --- | --- |
| `level` | 0 to 100. This is what the Shortcut fills in |
| `charging` | `1` while plugged in (optional) |
| `hero` | a hero's id, such as `citro` or `mocha` |
| `style` | `sidekick`, `peek`, `halo` or `health` |
| `color` | `auto`, `hero`, `mint`, `sky`, `grape`, `pink` or `tangerine` |

To show the plugged-in face too, add a second **Get Battery Level** action set to **Is Charging**, then an **If** action on its result with an **Open URLs** action in each half: the link ending in `&charging=1&level=` in the first, and the usual link in the second.

## Use your own picture

Any picture can be your hero: a drawing, a photo, a logo. Open the hero picker, choose **My pictures** and add one. The phone web app always has the newest version; the extension, the Windows app and the Android app can do this from version 0.7.0.

![The Voltlings popup with a drawing as the hero: a small teal creature beside a battery at 78%, and the My pictures pack with a plus to add more](site/img/popup-my-pictures.png)

| Where | How to add a picture |
| --- | --- |
| Browser extension | Popup > **My pictures** > **+**. This opens Voltlings in a tab, because a popup closes as soon as the browser's file window opens. There, click **+**, drop pictures on the page, or paste one. |
| Phone web app | **My pictures** > **+**, then pick from your photos or files. |
| Android app | The same, in the app. The picture then also sits on the phone's battery icon. |
| Windows app | Right-click the hero > **My pictures** > **Add a picture...** |

What happens to the picture:

- **Scaled to fit.** The empty space around the subject is cut off, and the picture is made to fit the hero's place in every battery shape and icon size.
- **A plain background is taken away.** A drawing on white paper, or a thing on a one-colour backdrop, is cut out along its outline. The same colour inside the subject stays. A photo keeps its background and gets round corners. In the extension and the phone app you can put the background back: tap the pencil on the picture.
- **A white sticker edge**, like the drawn heroes have, so it can be seen on any background.
- **Moods.** A picture cannot change its face. It gets a bolt while charging, sparkles at 80% and up, a drop of sweat at 20% and under, and it loses its colour at 10% and under.
- **A close-up for small icons.** A small icon shows the whole picture. With the pencil you can choose a part of it instead, a face for example. (Not in the Windows app yet.)
- **A name** made from the file's name, which you can change with the pencil. A name that a camera made up, like `IMG_20261230_101500`, is not used: the picture is then called My picture.

The pictures stay on the device you added them on. They are not part of the choices a browser syncs, they are never sent anywhere, and they are not in this repository. If a hero you picked on one computer is a picture, another computer of yours shows Citro until you pick a hero there. Voltlings keeps up to 60 pictures per device.

Where they are kept:

| | |
| --- | --- |
| Extension and phone web app | In the browser's own storage for the extension or the site (IndexedDB). Removing the extension, or clearing the site's data, removes them. |
| Android app | In the app's own storage. Uninstalling the app removes them. |
| Windows app | As PNG files in `%AppData%\Voltlings\pictures`. |

## Moods

| Battery | Face |
| --- | --- |
| Plugged in | Excited, with a bolt |
| 80% and up | Fired up |
| 21% to 79% | Calm |
| 11% to 20% | Nervous |
| 10% and under | Knocked out |

Below 21% the fill always turns red, whatever colour is picked. Use **Try a charge level** in the popup to see every mood without draining your battery.

## Battery shapes

| Shape | The big picture | On a small icon |
| --- | --- | --- |
| Sidekick | The hero stands beside a wide battery. | The face with a level bar. |
| Peekaboo | The hero looks over the top of the battery, paws on its edge. | The face over a small battery. |
| Halo | A ring around the hero that empties clockwise. | The face in the ring. |
| Health bar | Five blocks under the hero, like in a game. | The face with five blocks. |

The shape you pick shows everywhere: in the popup and the floating battery, on the toolbar icon, on the Windows taskbar and on the phone's battery icon.

- **Toolbar icon.** With **Number on the toolbar icon** switched on, the browser writes the number over the lower half of the icon. The blocks of the Health bar then sit above the hero's head, and Sidekick leaves its level bar out.
- **Windows app.** Right-click the hero, then **Battery shape**. The taskbar battery, the floating battery and the card all take the shape.
- **Android app.** Phones leave very different room around their battery icon, so each shape is fitted to it. Around a wide icon the ring of Halo is long instead of round. Beside a narrow icon the blocks of the Health bar are thinner, and Sidekick puts its battery small in front of the hero's portrait. In a low status bar Peekaboo's hero sinks deeper behind the battery.

## What is in this repository

```
extension/            the extension itself (this folder is what gets installed)
  manifest.json         settings and permissions
  background.js         keeps the toolbar icon, badge and page widget up to date
  offscreen.html/.js    hidden page that reads the battery (a service worker cannot)
  lib/browser.js        which browser this is, and whether it hides the battery
  lib/shapes.js         small vector toolkit: path builders, SVG and canvas renderers
  lib/parts.js          shared parts: moods, faces, capes, and the little person body
  lib/pack-sources.js   pack 1, "Power sources"
  lib/pack-everyday.js  pack 2, "Everyday heroes"
  lib/cast.js           the list of packs and heroes
  lib/pictures.js       any picture as a hero: cutting out, sticker edge, colours, moods
  lib/picture-store.js  keeps people's pictures on their device and gets them ready for drawing
  lib/picture-ui.js     the "My pictures" tiles and the small window for changing a picture
  lib/scenes.js         battery shapes (big and as small icons), colours, status wording
  lib/digits.js         outlines of 0-9 and % (generated from the Titan One font)
  popup/                the popup window
  content/widget.js     the floating battery on web pages
app/                  the phone web app (it also works in any browser tab)
  index.html, app.css   the page
  app.js                reads the battery, or takes it from a Shortcut's link
  manifest.webmanifest  name, colours and icons for the home screen
  sw.js                 keeps a copy of the files, so the app opens offline
  icons/                home-screen icons
  tools/make-icons.mjs  remakes those icons from the drawing code
android/              the Android app (Java, no libraries)
  app/                  the app: finds the battery icon and draws the hero on it
  installer/            puts the app on a phone from Windows, over USB; README.txt for people
  release/              the signed app of the current release
  tests/                tries the app on virtual phones, and the installer on Windows
windows/              the Windows taskbar app (C#, one small exe)
  Program.cs            the whole app
  assets/               hero pictures, made from the extension's drawing code
  tools/make-assets.mjs remakes those pictures after you change or add heroes
tests/                checks of the drawing code that run in Node (node tests/pictures.mjs, node tests/shapes.mjs)
index.html, site/     the project website, with a live demo that uses the extension's code
site/img/phone-qr.svg QR code that opens the phone app
privacy.html          the privacy policy
store/                text and images for the Chrome Web Store listing
.github/workflows/    builds the zip files for each release; builds and tests the Windows and Android apps
```

All drawings are plain lists of vector paths, so the same hero can be drawn as SVG in the popup, on a canvas for the toolbar icon, and with DOM calls on web pages. There are no image files to manage. The one exception is a picture that somebody adds themselves: it is a shape with an image in it, and its pixels are kept on that person's device (see `lib/pictures.js`).

## Work on it

Load the `extension` folder with **Load unpacked** (see Install). After a change, press the reload arrow on the Voltlings card in `chrome://extensions`.

To design at a fixed battery state, open the popup as a page:
`chrome-extension://<your extension id>/popup/popup.html?level=15&charging=0&left=40`

Add `&hidden=Brave` to see what the popup says in a browser that hides the battery.

To preview the website and the phone app, serve this folder with any static web server, for example `python3 -m http.server`, and open the address it prints. The phone app is at `/app/`. To see it the way an iPhone Shortcut opens it, add a link ending such as `/app/#hero=mocha&style=peek&level=37`.

The phone app keeps a copy of its files for offline use. When you add a file to `extension/lib/`, add it to the `CORE` list in `app/sw.js` as well.

To check the code that turns a picture into a hero, run `node tests/pictures.mjs`. To check that every battery shape has its own small icon, run `node tests/shapes.mjs`. Both need nothing but Node.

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

### Build the Android app

With JDK 17 and the Android SDK: `cd android && ./gradlew assembleRelease`. Every push that touches `android/`, `app/` or `extension/lib/` is also built on GitHub by the "Android app" workflow. It tries the app on virtual phones with Android 11 to 17 and the installer on Windows, and puts the pictures, the results and the unsigned app on the `ci-android` branch. See [android/README.md](android/README.md) for signing.

### Release a new version

1. Change `"version"` in `extension/manifest.json`.
2. If the Android app changed: give it the same version in `android/app/build.gradle` (and a higher `versionCode`), take the tested unsigned app from the `ci-android` branch, sign it with the release key (`android/tools/sign.html` does that in your browser) and put it at `android/release/voltlings-android.apk`.
3. Say what is new in `.github/release-notes.md`.
4. Commit, tag the commit with the same number, and push the tag: `git tag v0.3.0 && git push origin v0.3.0`.

The release workflow builds `voltlings-extension.zip` (for installing by hand), `voltlings-store-upload.zip` (for the Chrome Web Store and Edge Add-ons), `Voltlings-Windows.zip` (the Windows app) and `Voltlings-Android.zip` (the signed Android app with its installer), and attaches them to a new GitHub release. It refuses an Android app with another version or another signature. You can also start it with **Run workflow** on the Actions tab.

The website and the phone app are not part of a release. They are live a minute or two after a push to `main`.

## Permissions

| Permission | Why |
| --- | --- |
| `offscreen` | Opens the hidden page that reads the battery level. |
| `storage` | Saves your choices. |
| `alarms` | Checks once a minute that the icon is still current. |
| `scripting` | Adds the floating battery to pages, only after you switch it on. |
| Access to web pages (optional) | Asked for only when you switch on the floating battery, and given back when you switch it off. |

Adding your own pictures needs no permission anywhere: you pick the files yourself, and Voltlings only gets what you picked.

The Android app asks for no permission in its manifest. It works through an accessibility service, which you switch on yourself in the phone's settings. It uses it to find the battery icon in the status bar, and in the notification panel while that is open, and to draw on top of it.

## Credits

Fonts: Titan One by Rodrigo Fuenzalida and Gabarito by Naipe Foundry, both under the SIL Open Font License (see `extension/fonts/`).
