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
| `Fit.java`, `Looks.java` | which look has room, and how it is drawn |
| `MainActivity.java` | the screen, and what its page can ask the phone |
| `tools/make-assets.mjs` | turns the heroes into `heroes.txt`; run it when a hero changes |
| `tests/phone.mjs` | uses the app on a (virtual) phone and takes pictures |
| `installer/` | puts the app on a phone from Windows, over USB |

## Build

Needs JDK 17 and the Android SDK (platform 36).

    cd android
    ./gradlew assembleRelease

The result, `app/build/outputs/apk/release/app-release-unsigned.apk`, still has to be signed. Every
update must be signed with the same key, or phones refuse it. The key is not in this repository:

    zipalign -p 4 app-release-unsigned.apk aligned.apk
    apksigner sign --ks voltlings-release.jks --out voltlings-android.apk aligned.apk

## Test

Every push to the test branch builds the app and tries it on virtual phones with Android 11 to 17
(`.github/workflows/android-app.yml`, phones in `tests/phones.json`). On your own phone:

    node android/tests/phone.mjs voltlings-android.apk results

What the service sees and does at the moment:

    adb shell dumpsys activity service io.github.dhriti007.voltlings/.HeroService
