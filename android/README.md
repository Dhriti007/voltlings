# Voltlings for Android

Puts the hero on the phone's own battery icon, in every app.

Android does not let an app change the battery icon. An accessibility service may draw above the
status bar, though, so that is what this app is: it asks the status bar where its battery is, the
way a screen reader would, and draws the hero in a small see-through window right on top of it.
Touches go through. It looks only at the windows of the system's own status bar, never into apps,
and it has no permission to use the internet.

The app's screen is the phone web app from [`../app`](../app), drawn by the extension's own code. It
is packed into the app when it is built.

| | |
|---|---|
| `app/src/main/java/.../HeroService.java` | when to show the hero, and where |
| `Finder.java` | recognises the battery icon among the items of the status bar |
| `Maker.java` | whose Android it is: Samsung, Xiaomi (Redmi, POCO), realme, Motorola, Google |
| `Fit.java`, `Looks.java` | how much room the icon leaves, and how each battery shape is drawn in it |
| `MainActivity.java` | the screen, and what its page can ask the phone |
| `Pictures.java` | keeps the pictures a person added ("My pictures"), so they can be drawn on the icon |
| `tools/make-assets.mjs` | turns the heroes into `heroes.txt`; run it when a hero changes |
| `tools/sign.html` | signs the app with the release key: open it in a browser, on your own computer |
| `tests/phone.mjs` | uses the app on a (virtual) phone and takes pictures |
| `installer/` | puts the app on a phone from Windows, over USB, with the steps for each maker |
| `release/` | the signed app of the current release |

## Build

Needs JDK 17 and the Android SDK (platform 36).

    cd android
    ./gradlew assembleRelease

The result, `app/build/outputs/apk/release/app-release-unsigned.apk`, still has to be signed. Every
update must be signed with the same key, or phones refuse it. The key is not in this repository
and is never given to GitHub.

The easy way: open `tools/sign.html` in Chrome or Edge on the computer that has the key, choose the
unsigned app and `voltlings-release.jks`, and type the key's password. It saves
`voltlings-android.apk`. The page cannot go online, so the key and the password stay on that
computer, and it refuses every key but the release key.

With the Android SDK:

    zipalign -p 4 app-release-unsigned.apk aligned.apk
    apksigner sign --ks voltlings-release.jks --out voltlings-android.apk aligned.apk

## Release

1. Set `versionName` in `app/build.gradle` to the version in `extension/manifest.json`, and raise
   `versionCode`.
2. Push. When the "Android app" workflow is green, take `build/voltlings-unsigned.apk` from the
   `ci-android` branch: that is the app the tests have tried.
3. Sign it as above and put it at `release/voltlings-android.apk`. Commit that.
4. The release workflow packs it with `installer/` into `Voltlings-Android.zip`. It checks the
   version and that the release key signed it.

## My pictures

A person can add any picture in the app's page, and it becomes a hero like the drawn ones. The
page does the work, with the same code as the phone web app (`extension/lib/pictures.js`): it
takes a plain background away, gives the picture a white sticker edge and keeps it. The hero on
the battery icon is drawn without the page, so the page hands every picture over, and
`Pictures.java` keeps a copy in the app's own files: three small PNG files and a few lines in
the form of `heroes.txt`.

The pictures are picked in the phone's own picker (`ACTION_GET_CONTENT`). That needs no
permission: the app can read exactly what was picked. The page then reads each picked file from
an address inside the app, `/picked/...`, the same way it reads its own files.

## Phone makers

All of them name the battery icon `com.android.systemui:id/battery`, so the hero finds it the same
way everywhere. What differs:

| | |
|---|---|
| Xiaomi, Redmi, POCO | The icon is only among the items that are not meant for screen readers. Where the plain way finds no item with the exact name, the service asks for all items once and remembers that it helped. |
| realme (OPPO, OnePlus) | While charging, the icon grows by a bolt beside it. The hero covers both. |
| Motorola | Close to Google's own Android. |
| every maker but Google | Their animations around the battery were not watched from the inside, so the hero waits longer: 4 seconds after a charger is connected, 5 after the camera or the microphone starts. |

The page in the app and the installer use each maker's own names for the settings, and say how to
stop the phone from closing the app (Xiaomi and realme do that a lot).

## Android 12

Android 12 does not tell an accessibility service that the status bar has hidden or come back when
no window opened or closed for it (an app that goes full screen and back), and its list of windows
stays as it was. Only there, the service asks Android every second and a half whether an app has
hidden the status bar, and keeps a second window: one see-through pixel in the corner. When the
answer changes, that window blinks, which makes Android list the windows afresh.

## Test

Every push that touches the app builds it and tries it on virtual phones with Android 11 to 17
(`.github/workflows/android-app.yml`, phones in `tests/phones.json`). Those are Google's phones, so
some runs make the service behave as on another maker's phone: it asks for all items and keeps
more distance. `Install on my phone.bat` is tried on a real Windows with a stand-in for the phone
(`tests/installer.ps1`). No run uses a real Samsung, Xiaomi, realme or Motorola phone. The
pictures and results of the last run are on the `ci-android` branch.

On your own phone:

    node android/tests/phone.mjs voltlings-android.apk results

What the service sees and does at the moment:

    adb shell dumpsys activity service io.github.dhriti007.voltlings/.HeroService
