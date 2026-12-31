package io.github.dhriti007.voltlings;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.annotation.SuppressLint;
import android.app.KeyguardManager;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.content.res.Configuration;
import android.content.res.Resources;
import android.database.ContentObserver;
import android.graphics.PixelFormat;
import android.graphics.Point;
import android.graphics.Rect;
import android.hardware.camera2.CameraManager;
import android.hardware.display.DisplayManager;
import android.media.AudioManager;
import android.media.AudioRecordingConfiguration;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.provider.Settings;
import android.util.Log;
import android.view.Display;
import android.view.Gravity;
import android.view.RoundedCorner;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.view.WindowMetrics;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.accessibility.AccessibilityWindowInfo;
import java.io.FileDescriptor;
import java.io.InputStreamReader;
import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/**
 * Keeps the hero on the battery icon.
 *
 * Android does not let an app replace the battery icon. It does let an accessibility service
 * draw above the status bar, so the hero is drawn in a small see-through window that sits
 * exactly on top of the icon and covers it. Touches go through to the phone.
 *
 * What this service looks at: only windows that belong to the system's own status bar, to find
 * out where the battery icon is, the way a screen reader would. That includes the top rows of
 * the notification panel while it is open, because many phones show the battery icon there a
 * second time, and the hero belongs on that one too. It never opens the content of an app, and
 * the app has no permission to use the internet.
 */
public final class HeroService extends AccessibilityService {
    private static final String TAG = "Voltlings";
    private static final String SYSTEM_UI = "com.android.systemui";

    /** The running service, for the settings screen (which runs in the same process). */
    private static volatile HeroService live;
    private static Runnable watcher;

    private final Handler main = new Handler(Looper.getMainLooper());
    private final Runnable quickLook = () -> look(false), thoroughLook = () -> look(true), lateLook = () -> look(true), lastLook = () -> look(true);
    /** One more look for when the hero is away and nothing says why: the bar may have been late. */
    private final Runnable oneMoreLook = () -> {
        if (this.state.equals("aside")) look(true);
    };
    private WindowManager windows;
    private DisplayManager displays;
    private KeyguardManager keyguard;
    private Cast cast;
    private HeroView view;
    private Choices choices;
    private Fit fit;

    private Battery battery = new Battery();
    /** Whether a charger was connected the last time that was acted on, see notePlug(). */
    private boolean plugged;
    /**
     * Android 12 only, see watchTheBars(): a window of one see-through pixel that can be made to blink,
     * whether Android says that an app has hidden the status bar, and whether that word can be trusted
     * on this phone (it has said "in view" while the icon was found).
     */
    private static final boolean OLD_NEWS = Build.VERSION.SDK_INT == 31 || Build.VERSION.SDK_INT == 32;
    private View barWatcher;
    private boolean barHidden, barWordGood;
    /** How often the watcher may still blink because the hero is away for no reason that shows. */
    private int blinksLeft;
    private final Runnable blink = this::blinkWatcher, barsQuestion = this::askTheBars, unblink = () -> {
        if (barWatcher != null) barWatcher.setVisibility(View.VISIBLE);
    };

    // The last things that were seen, also for the details in dump().
    private Finder.Found found, lastFound;
    /** The status bar's window is there and in view, whether or not a battery was found in it. */
    private boolean barSeen;
    /**
     * A window of the system as tall as the screen is in front, and whether that means an open panel
     * (notifications, quick settings, a menu): it does unless a status bar in a window of its own
     * still shows its battery icon. Some phones keep such a tall window there all the time.
     */
    private boolean tallSeen, panelOpen;
    /** The tall window in front is not the status bar's own: nothing is known about what it shows. */
    private boolean tallForeign;
    /** The system's windows as they were last sorted out (see Windows): the status bar's, a panel, and what lies over it. */
    private Windows<Item> stack = new Windows<>(new ArrayList<>(), 1, 1, 1, false);

    // An open panel (notifications, quick settings) shows a battery icon of its own on many phones,
    // in another place than the status bar's. The hero goes onto that one while the panel is open.
    /** The panel's icon where it was first seen standing, since when, and the same once the hero is on it. */
    private Finder.Found panelSpot, inPanel;
    private long panelSince;
    /**
     * How often a panel that shows no battery (yet) is still asked again, how often its icon was asked
     * the quick way, and how often its top rows were written down for the details since it opened.
     */
    private int panelAsks, panelPolls, panelNotes;
    /** What the panel's icon is doing, and what the last open panel had in its top rows: for the details. */
    private String panelWord, panelNote;
    private long panelNoteAt;
    private final Runnable panelLook = () -> look(false), panelSearch = () -> look(true);
    /** How long the last look took. */
    private long lookTook;

    // What was learned about this phone; kept, see remember().
    /** It says where its battery icon is. */
    private boolean tellsIcon;
    /** It says when its status bar is there. */
    private boolean tellsBar;
    /** It said neither, and the hero was placed by hand. */
    private boolean placed;
    /** Asked the plain way, it has an item with the battery's exact name. */
    private boolean named;
    /**
     * It names its battery icon only among the items that are not meant for screen readers, so all
     * items of the bar are asked for (Xiaomi does this). Tried once, on a phone that has never shown
     * the exact name the plain way, and only after a calm second without it.
     */
    private boolean deep, deepTried;
    private long unnamedSince;
    /**
     * The status bar of this maker was watched through every animation it plays around the battery
     * (see Maker). Where that is not so, the hero waits until an animation is surely over.
     */
    private boolean watched = Maker.WATCHED;
    /**
     * On this maker's phones the icon may move over or grow for good when something appears beside
     * it, so the hero follows it to a new place. Not on a Samsung: its charging animation is a wide
     * battery that stands still for a while.
     */
    private boolean follows = !Maker.WATCHED && !Maker.NAME.equals(Maker.SAMSUNG);

    private int lastDisplayState = -1, lastRotation = -1;
    private volatile String state = "starting", shownLook;
    private long lookedAt;
    /** Since when the battery icon has been missing for no reason that shows; 0 when that is not so. */
    private long missingSince;
    /** The hero steps aside until then. */
    private long asideUntil;
    /** Until then an animation may be playing in the bar, so every look is a thorough one. */
    private long unsettledUntil;
    /** Where the icon was when nothing was playing, and on which screen that was. */
    private Finder.Found settled;
    private String settledOn = "";
    /** Where it turned up instead while something may be playing, and since when it has been there. */
    private Finder.Found moved;
    private long movedSince;
    /** The last thorough look found the icon. */
    private boolean sure;
    /** Cameras that are in use by some app, and whether the microphone is, or a call is going on. */
    private final Set<String> cameras = new HashSet<>();
    private boolean microphone, call;
    private Object onCall; // a listener that only exists on Android 12 and newer
    private int looks;
    private long lookTime;
    private String trouble; // the last thing that went wrong

    // ---------- for the settings screen ----------

    static HeroService live() {
        return live;
    }

    /** Called on the main thread whenever something the settings screen shows has changed. */
    static void watch(Runnable r) {
        watcher = r;
    }

    /** "on" the icon, "hidden" by choice, "aside" for a moment, or "lost" when the icon can't be found. */
    String state() {
        return state;
    }

    /** The look that is on the icon: the one that was chosen (see Fit). */
    String shownLook() {
        return shownLook;
    }

    // ---------- life ----------

    @Override
    protected void onServiceConnected() {
        super.onServiceConnected();
        windows = (WindowManager) getSystemService(Context.WINDOW_SERVICE);
        displays = (DisplayManager) getSystemService(Context.DISPLAY_SERVICE);
        keyguard = (KeyguardManager) getSystemService(Context.KEYGUARD_SERVICE);
        try {
            cast = Cast.read(new InputStreamReader(getAssets().open("heroes.txt"), StandardCharsets.UTF_8));
        } catch (Exception e) {
            Log.e(TAG, "The heroes could not be read", e);
            return;
        }
        Pictures.readInto(cast, this); // the pictures the person added in the app's page are heroes too
        choices = Choices.load(this);
        SharedPreferences store = Choices.store(this);
        tellsIcon = store.getBoolean("phone.icon", false);
        tellsBar = store.getBoolean("phone.bar", false);
        placed = store.getBoolean("phone.placed", false);
        named = store.getBoolean("phone.named", false);
        if (store.getBoolean("phone.deep", false)) askForAll(true);
        store.registerOnSharedPreferenceChangeListener(onChoice);

        battery = Battery.read(registerReceiver(onBattery, new IntentFilter(Intent.ACTION_BATTERY_CHANGED)));
        plugged = battery.plugged;
        IntentFilter screen = new IntentFilter(Intent.ACTION_SCREEN_ON);
        screen.addAction(Intent.ACTION_SCREEN_OFF);
        screen.addAction(Intent.ACTION_USER_PRESENT);
        registerReceiver(onScreen, screen);
        displays.registerDisplayListener(onDisplay, main);
        // "Show battery percentage" makes the icon wider: its name in Android, in older Samsung phones,
        // on Xiaomi and on realme. A phone that does not know a name never tells of it, which is fine.
        for (String name : new String[] {"status_bar_show_battery_percent", "display_battery_percentage", "battery_indicator_style", "display_power_percent"})
            getContentResolver().registerContentObserver(Settings.System.getUriFor(name), false, onSetting);
        // Android can keep a copy of the screen's items here, and then sends word of every change in
        // every app to keep it up to date. This app has no use for that: it looks for itself.
        if (Build.VERSION.SDK_INT >= 33) setCacheEnabled(false);
        if (Build.VERSION.SDK_INT >= 31) {
            getSystemService(CameraManager.class).registerAvailabilityCallback(onCamera, main);
            AudioManager audio = getSystemService(AudioManager.class);
            audio.registerAudioRecordingCallback(onMicrophone, main);
            AudioManager.OnModeChangedListener calls = mode -> {
                boolean now = mode == AudioManager.MODE_IN_CALL || mode == AudioManager.MODE_IN_COMMUNICATION;
                if (now == call) return;
                call = now;
                inUseChanged(now);
            };
            audio.addOnModeChangedListener(main::post, calls);
            onCall = calls;
        }

        live = this;
        if (OLD_NEWS) watchTheBars();
        lookSoon();
    }

    @Override
    public boolean onUnbind(Intent intent) {
        stop();
        return super.onUnbind(intent);
    }

    @Override
    public void onDestroy() {
        stop();
        super.onDestroy();
    }

    private void stop() {
        if (live != this) return;
        live = null;
        main.removeCallbacksAndMessages(null);
        unregisterReceiver(onBattery);
        unregisterReceiver(onScreen);
        displays.unregisterDisplayListener(onDisplay);
        getContentResolver().unregisterContentObserver(onSetting);
        if (Build.VERSION.SDK_INT >= 31) {
            getSystemService(CameraManager.class).unregisterAvailabilityCallback(onCamera);
            AudioManager audio = getSystemService(AudioManager.class);
            audio.unregisterAudioRecordingCallback(onMicrophone);
            if (onCall != null) audio.removeOnModeChangedListener((AudioManager.OnModeChangedListener) onCall);
        }
        Choices.store(this).unregisterOnSharedPreferenceChangeListener(onChoice);
        if (view != null) windows.removeViewImmediate(view);
        view = null;
        if (barWatcher != null) windows.removeViewImmediate(barWatcher);
        barWatcher = null;
        tell();
    }

    // ---------- things that happen ----------

    /** A window opened, closed or changed: the status bar may have moved, gone or come back. */
    @Override
    public void onAccessibilityEvent(AccessibilityEvent event) {
        lookSoon();
    }

    @Override
    public void onInterrupt() {
    }

    @Override
    public void onConfigurationChanged(Configuration config) {
        super.onConfigurationChanged(config);
        lookSoon();
    }

    private final BroadcastReceiver onBattery = new BroadcastReceiver() {
        @Override
        public void onReceive(Context c, Intent i) {
            battery = Battery.read(i);
            if (notePlug()) return;
            // This message also comes when only the temperature has changed. One look is enough, and it
            // puts the hero right if the icon has moved for a reason that was missed.
            main.removeCallbacks(thoroughLook);
            main.post(thoroughLook);
        }
    };

    /**
     * Has a charger been connected or taken off? Asked after every reading of the battery, not only
     * when Android's message comes: on a busy phone a look can get the news before the message does,
     * and then the message has nothing new in it.
     */
    private boolean notePlug() {
        if (battery.plugged == plugged) return false;
        plugged = battery.plugged;
        // Newer phones play an animation in this spot when a charger is connected. Let it play; the
        // hero comes back powered up.
        if (plugged && (Build.VERSION.SDK_INT >= 31 || !watched)) stepAside(4200);
        keepLooking();
        return true;
    }

    private final BroadcastReceiver onScreen = new BroadcastReceiver() {
        @Override
        public void onReceive(Context c, Intent i) {
            lookSoon();
        }
    };

    private final ContentObserver onSetting = new ContentObserver(main) {
        @Override
        public void onChange(boolean self) {
            lookSoon();
        }
    };

    private final DisplayManager.DisplayListener onDisplay = new DisplayManager.DisplayListener() {
        @Override
        public void onDisplayAdded(int id) {
        }

        @Override
        public void onDisplayRemoved(int id) {
        }

        @Override
        public void onDisplayChanged(int id) {
            Display d = id == Display.DEFAULT_DISPLAY ? displays.getDisplay(id) : null;
            if (d == null) return;
            // This also fires each time the screen changes its refresh rate, which does not matter here.
            int now = d.getState(), turned = d.getRotation();
            if (now == lastDisplayState && turned == lastRotation) return;
            lastDisplayState = now;
            lastRotation = turned;
            lookSoon();
        }
    };

    // Android 12 does not tell an accessibility service that the status bar has hidden or come back
    // when no window opened or closed for it (an app goes full screen, and back). Its list of windows
    // then stays as it was: the hero would not return after a full-screen video, or would stay on top
    // of one. Two things help there, and are only done there:
    //
    //  - Android can be asked whether an app has hidden the status bar. That is asked every second
    //    and a half while the screen is on, which costs next to nothing.
    //  - When a window comes or goes, Android lists the windows afresh. So the service keeps a window
    //    of one see-through pixel in the corner, and makes it blink when the answer has changed.

    private void watchTheBars() {
        View v = new View(this);
        v.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
        WindowManager.LayoutParams p = place(0, 0, 1, 1);
        p.setTitle("Voltlings watcher");
        try {
            windows.addView(v, p);
            barWatcher = v;
        } catch (RuntimeException e) {
            Log.w(TAG, "No watcher for the status bar", e); // the service works without, as before
        }
        barHidden = statusBarHidden();
        blinksLeft = 6;
    }

    /** Android's own word on whether an app has put the status bar away. Android 11 and newer. */
    private boolean statusBarHidden() {
        if (Build.VERSION.SDK_INT < 30) return false;
        try {
            return !windows.getMaximumWindowMetrics().getWindowInsets().isVisible(WindowInsets.Type.statusBars());
        } catch (RuntimeException e) {
            return false;
        }
    }

    private void askTheBars() {
        main.removeCallbacks(barsQuestion);
        Display display = displays.getDisplay(Display.DEFAULT_DISPLAY);
        // With the screen off or the hero switched off there is nothing to ask. The next look starts it again.
        if (live != this || state.equals("hidden") || display == null || display.getState() != Display.STATE_ON) return;
        // Away, although the bar is in view, no panel is open and nothing is playing? Then the list of
        // windows is an old one. Not for ever, in case this phone has another reason.
        if (!noteBars() && !barHidden && state.equals("aside") && !panelOpen && SystemClock.uptimeMillis() >= asideUntil && blinksLeft > 0) {
            blinksLeft--;
            blinkWatcher();
        }
        main.postDelayed(barsQuestion, 1500);
    }

    /**
     * Has an app hidden the status bar, or given it back, since this was last asked? Asked by every
     * look as well, so that a look which gets the news first does not keep it to itself.
     */
    private boolean noteBars() {
        boolean hidden = statusBarHidden();
        if (hidden == barHidden) return false;
        barHidden = hidden;
        blinksLeft = 6;
        lookSoon();
        // The bar slides in or out for a moment, so more than once: until that is surely over.
        main.removeCallbacks(blink);
        for (int ms : new int[] {0, 600, 1500, 3000}) main.postDelayed(blink, ms);
        return true;
    }

    /** Takes the watcher away for a moment, which makes Android list the windows afresh. */
    private void blinkWatcher() {
        if (barWatcher == null || live != this) return;
        barWatcher.setVisibility(View.INVISIBLE);
        main.removeCallbacks(unblink);
        main.postDelayed(unblink, 60);
        main.postDelayed(lateLook, 350);
    }

    // Android shows a green sign in this corner when an app starts to use the camera or the
    // microphone, and keeps a small green dot there. The hero must never hide those. Android tells
    // every app that a camera or the microphone is in use (not which app uses it).

    private void inUseChanged(boolean started) {
        // Not while the phone is locked: then it is the phone itself that looks for its owner's face,
        // and there is no sign.
        if (started && (keyguard == null || !keyguard.isKeyguardLocked())) stepAside(5500);
        keepLooking();
    }

    /**
     * Makes room for something the phone is about to show in this spot. How that looks is known for
     * Google's own Android 12 to 17 (see Finder), so there the hero only has to be out of the way when
     * it starts. On other makers' phones it waits until all is surely over.
     */
    private void stepAside(int untilSurelyOver) {
        int ms = watched ? 1500 : untilSurelyOver;
        asideUntil = Math.max(asideUntil, SystemClock.uptimeMillis() + ms);
        main.postDelayed(lateLook, ms + 50);
    }

    private final CameraManager.AvailabilityCallback onCamera = new CameraManager.AvailabilityCallback() {
        @Override
        public void onCameraUnavailable(String id) {
            if (cameras.add(id)) inUseChanged(true);
        }

        @Override
        public void onCameraAvailable(String id) {
            if (cameras.remove(id)) inUseChanged(false);
        }
    };

    private final AudioManager.AudioRecordingCallback onMicrophone = new AudioManager.AudioRecordingCallback() {
        @Override
        public void onRecordingConfigChanged(List<AudioRecordingConfiguration> uses) {
            boolean now = false;
            // Sources above 1990 belong to the system itself ("Hey Google" and the like) and have no dot.
            for (AudioRecordingConfiguration use : uses) if (use.getClientAudioSource() < 1990) now = true;
            if (now == microphone) return;
            microphone = now;
            inUseChanged(now);
        }
    };

    private final SharedPreferences.OnSharedPreferenceChangeListener onChoice = (store, key) -> {
        if (key != null && key.startsWith("phone.")) return; // what was learned about this phone, see remember()
        if (Pictures.CHANGED.equals(key)) Pictures.readInto(cast, this); // a picture came, changed or went
        choices = Choices.load(this);
        main.removeCallbacks(quickLook);
        main.post(quickLook);
    };

    // ---------- looking for the icon ----------

    /** Looks at once, and again while panels and bars finish sliding. */
    private void lookSoon() {
        if (live == null) return;
        long since = SystemClock.uptimeMillis() - lookedAt;
        main.removeCallbacks(quickLook);
        main.removeCallbacks(thoroughLook);
        main.postDelayed(quickLook, since > 60 ? 0 : 60 - since);
        main.postDelayed(quickLook, 180);
        main.postDelayed(quickLook, 450);
        main.postDelayed(thoroughLook, 1000);
        main.removeCallbacks(oneMoreLook);
        main.postDelayed(oneMoreLook, 2600);
    }

    /** For changes that Android plays an animation for in the status bar: follows it to its end. */
    private void keepLooking() {
        unsettledUntil = SystemClock.uptimeMillis() + 8100;
        lookSoon();
        for (int ms : new int[] {700, 1600, 2500, 3400, 4300, 6000, 8300}) main.postDelayed(lateLook, ms);
    }

    /** A quick look only asks the battery itself where it is; a thorough one goes through the whole bar. */
    private void look(boolean thorough) {
        if (live == null) return;
        String was = state;
        lookedAt = SystemClock.uptimeMillis();
        try {
            lookNow(thorough);
        } catch (RuntimeException e) {
            // The status bar can go away or restart while it is being looked at. After a crash, Android
            // would keep the service switched off, so this look is skipped; the next one comes soon.
            Log.w(TAG, "This look did not work", e);
            trouble = e.toString();
            // The hero may be on a panel's icon that nobody asks about any more: ask again.
            if (panelSpot != null || inPanel != null) {
                main.removeCallbacks(panelSearch);
                main.postDelayed(panelSearch, 250);
            }
        }
        looks++;
        lookTook = SystemClock.uptimeMillis() - lookedAt;
        lookTime += lookTook;
        if (!was.equals(state)) tell();
        if (Build.VERSION.SDK_INT >= 31 && Build.VERSION.SDK_INT <= 32 && !main.hasCallbacks(barsQuestion)) main.postDelayed(barsQuestion, 1500);
    }

    private void lookNow(boolean thorough) {
        Display display = displays.getDisplay(Display.DEFAULT_DISPLAY);
        // Asked afresh: the message about a change can be late when the phone is busy.
        battery = Battery.now(this);
        notePlug();
        if (OLD_NEWS) noteBars();
        if (!choices.shown) {
            state = "hidden";
            leavePanel();
            hide();
        } else if (display == null || display.getState() != Display.STATE_ON || lookedAt < asideUntil || OLD_NEWS && barWordGood && barHidden) {
            // Screen off, or the always-on display (nothing may burn in), or an animation is playing,
            // or an app has the whole screen (Android 12, where the list of windows can be old).
            state = "aside";
            leavePanel();
            hide();
        } else {
            Screen s = new Screen(display);
            boolean settling = lookedAt < unsettledUntil;
            // (While the hero follows a panel's icon, it looks often: then the bar is not gone through each time.)
            boolean all = thorough || settling || !sure && panelSpot == null;
            found = find(s, all);
            // A tall window in front, and no status bar of its own with its icon on show: a panel is open.
            // The panel may show a battery icon of its own.
            panelOpen = tallSeen && found == null;
            if (panelOpen) inPanel = findInPanel(s, thorough);
            else leavePanel();
            boolean unlocked = keyguard == null || !keyguard.isKeyguardLocked();
            if (found != null && found.exact) {
                unnamedSince = 0;
                if (!deep && !named && unlocked) remember("phone.named", named = true);
            } else if (named || deep || deepTried || settling || panelOpen || !barSeen || !unlocked) {
                unnamedSince = 0;
            } else if (all) {
                // No item with the battery's exact name, on a phone that has never had one, with its bar in
                // view and nothing playing in it? Some phones only have it among the items that are not
                // meant for screen readers. After a second of this, those are asked for too, once.
                if (unnamedSince == 0) unnamedSince = lookedAt;
                if (lookedAt - unnamedSince >= 900) {
                    deepTried = true;
                    askForAll(true);
                    Finder.Found better = find(s, true);
                    if (better != null && better.exact) {
                        found = better;
                        remember("phone.deep", true);
                    } else {
                        askForAll(false);
                    }
                }
            }
            String here = s.width + (unlocked ? "" : " locked");
            // A charging bubble can have a battery of its own (Android 14). Only the one in the old place counts.
            if (settling && found != null && settled != null && here.equals(settledOn) && !found.near(settled, s.density, follows ? 16 : 8)) {
                // Other makers move the icon itself over when a sign appears beside it (realme), or put a
                // bolt next to it. Their animations are over by now (see stepAside), so there the new place
                // counts as soon as the icon has stayed in it for a moment.
                boolean stays = follows && moved != null && found.at(moved) && lookedAt - movedSince >= 700;
                if (!stays) {
                    if (moved == null || !found.at(moved)) {
                        moved = found;
                        movedSince = lookedAt;
                        if (follows) main.postDelayed(lateLook, 750);
                    }
                    found = null;
                }
            } else {
                moved = null;
            }
            sure = found != null;
            if (barSeen && !tellsBar) remember("phone.bar", tellsBar = true);
            if (found != null && !settling) {
                settled = found;
                settledOn = here;
            }
            // Not found, although the icon must be on show? On a phone that told before, that is only
            // certain while this app's own page is open, and an animation can take a few seconds.
            boolean gone = found == null && !panelOpen
                    && (tellsIcon ? barSeen && MainActivity.underTheBar : tellsBar ? barSeen : placed || MainActivity.underTheBar);
            int patience = tellsIcon ? 9000 : 900;
            if (!gone) missingSince = 0;
            else if (missingSince == 0) missingSince = lookedAt;
            main.removeCallbacks(lastLook);
            if (found != null) {
                lastFound = found;
                if (!tellsIcon) remember("phone.icon", tellsIcon = true);
                // The icon is there, and Android says that the bar is in view: its word is good on this phone.
                if (OLD_NEWS && !barHidden) barWordGood = true;
                blinksLeft = 6;
                state = "on";
                show(s, found);
            } else if (inPanel != null) {
                // On the icon that the open panel shows in its own rows.
                state = "on";
                show(s, inPanel);
            } else if (gone && lookedAt - missingSince >= patience) {
                // This phone does not say where its icon is (or no longer, after an update).
                // Wait where it was last, or where most phones have it; the page asks to move the hero.
                state = "lost";
                if (tellsIcon) remember("phone.icon", tellsIcon = false);
                if (!placed) remember("phone.placed", placed = true);
                show(s, lastFound != null && lastFound.right <= s.width ? lastFound : s.usualSpot());
            } else {
                // Full screen, or a panel in front that shows no battery icon of its own (or is still
                // sliding): no icon is on show, so neither is the hero.
                state = "aside";
                hide();
                if (gone) main.postDelayed(lastLook, patience - (lookedAt - missingSince) + 20);
            }
        }
    }

    private Finder.Found find(Screen s, boolean thorough) {
        List<Item> roots = roots(s);
        // With a tall window in front, the status bar's icon is only on show in a window of its own
        // that is still listed: Android leaves out windows that are covered.
        List<Item> where = tallSeen ? stack.bars : roots;
        if (tallForeign || where.isEmpty()) return null;
        if (!thorough && lastFound != null && lastFound.node != null) {
            AccessibilityNodeInfo known = ((Item) lastFound.node).node;
            if (known.refresh()) {
                Item now = new Item(known);
                if (Finder.inBar(now, s.bar, s.width)) return lastFound.movedTo(now);
            }
            if (tallSeen && panelSpot != null) return null;
        }
        return Finder.find(where, battery.percent, s.bar, s.width);
    }

    /**
     * The battery icon that the open panel shows in its own top rows, once it stands still there.
     * A panel slides open and shut, and its rows move when it grows into the quick settings: while
     * the icon is on its way, there is no place for the hero. So the icon has to be found in the
     * same place twice, and while the hero is on it, it is asked again a few times a second, which
     * is one short question to the status bar.
     */
    private Finder.Found findInPanel(Screen s, boolean thorough) {
        main.removeCallbacks(panelLook);
        main.removeCallbacks(panelSearch);
        Finder.Found now = null;
        List<Item> panels = stack.panels;
        if (panels.isEmpty()) {
            panelWord = "not the status bar's own";
        } else {
            int reach = Finder.reach(s.bar, s.density);
            // The quick way: ask the icon itself. Every now and then the whole strip, in case something lies over it.
            if (!thorough && panelSpot != null && panelSpot.node != null && ++panelPolls % 12 != 0) {
                AccessibilityNodeInfo known = ((Item) panelSpot.node).node;
                if (known.refresh()) {
                    Item item = new Item(known);
                    if (Finder.inPanel(item, s.bar, s.width, reach, s.density)) now = panelSpot.movedTo(item);
                }
            }
            boolean searched = now == null;
            if (searched) now = Finder.findInPanel(panels, battery.percent, s.bar, s.width, reach, s.density);
            panelWord = now == null ? "no battery icon in its top rows" : now.toString();
            if (now != null && stack.overlaid(now)) {
                panelWord += ", under another window";
                now = null;
            }
            if (searched) notePanel(s, panels, reach);
        }
        if (now == null) {
            panelSpot = null;
            // A panel can fill in its rows a moment after it has opened. Not asked for ever, though:
            // the power menu is a panel too, and has no battery.
            if (!panels.isEmpty() && panelAsks > 0) {
                panelAsks--;
                main.postDelayed(panelSearch, 700);
            }
            return null;
        }
        boolean stands = panelSpot != null && (now.at(panelSpot) || inPanel != null && now.grewAt(panelSpot, s.density));
        if (!stands) {
            // New here, or it has moved: the panel is sliding.
            panelSpot = now;
            panelSince = lookedAt;
            panelWord += ", not standing yet";
        } else {
            // While a panel settles, things come and go beside its icon. The hero keeps to the least
            // room it was given there, so that it does not grow and shrink.
            now.gapLeft = panelSpot.gapLeft = least(now.gapLeft, panelSpot.gapLeft);
            now.gapRight = panelSpot.gapRight = least(now.gapRight, panelSpot.gapRight);
            if (!now.at(panelSpot)) panelSpot = now; // its number got another digit
        }
        // Asked again soon: when the panel is shut, its icon is the first thing to move, and Android says
        // nothing until the panel is gone. Less often once it has stood for a long time, and never more
        // than a third of the time, however slow the phone is.
        long stood = lookedAt - panelSince;
        main.postDelayed(panelLook, Math.max(stood < 30_000 ? 120 : stood < 120_000 ? 300 : 1000, Math.min(600, lookTook * 3)));
        if (lookedAt - panelSince >= 100) return now;
        if (stands) panelWord += ", only just";
        return null;
    }

    /** The smaller of two gaps, where -1 says that nothing is there at all. */
    private static int least(int a, int b) {
        return a < 0 ? b : b < 0 ? a : Math.min(a, b);
    }

    /** No panel is open (any more). */
    private void leavePanel() {
        if (panelSpot == null && inPanel == null && panelAsks == 8 && panelNotes == 0) return;
        panelSpot = inPanel = null;
        panelAsks = 8;
        panelPolls = panelNotes = 0;
        main.removeCallbacks(panelLook);
        main.removeCallbacks(panelSearch);
    }

    /**
     * Keeps what the top rows of the open panel look like, for the details: when the hero does not
     * find a panel's icon, the panel is shut again by the time someone can copy them. Only names
     * and places are kept, never what an item says.
     */
    private void notePanel(Screen s, List<Item> panels, int reach) {
        // When it opens, a few times while it settles, and now and then after that.
        long since = lookedAt - panelNoteAt;
        if (panelNotes > 0 && (since < 900 || panelNotes >= 4 && since < 5000)) return;
        panelNotes++;
        panelNoteAt = lookedAt;
        panelNote = panelWord + "; reach " + reach + "\n" + Finder.list(panels, Finder.cutOfPanel(s.bar, reach), false);
    }

    /** Asks Android for every item of a window, or only for those meant for screen readers. */
    private void askForAll(boolean all) {
        AccessibilityServiceInfo info = getServiceInfo();
        if (info == null) return;
        if (all) info.flags |= AccessibilityServiceInfo.FLAG_INCLUDE_NOT_IMPORTANT_VIEWS;
        else info.flags &= ~AccessibilityServiceInfo.FLAG_INCLUDE_NOT_IMPORTANT_VIEWS;
        setServiceInfo(info);
        deep = all;
    }

    /** The status bar's own windows at the top of the screen. Sorts out all windows of the system on the way (see Windows). */
    private List<Item> roots(Screen s) {
        List<Windows.Win<Item>> wins = new ArrayList<>();
        Rect r = new Rect();
        for (AccessibilityWindowInfo w : getWindows()) {
            if (w.getType() != AccessibilityWindowInfo.TYPE_SYSTEM) continue; // apps, keyboards: none of our business
            w.getBoundsInScreen(r);
            Item item = null;
            if (Windows.atTop(r.left, r.top, r.right, s.bar, s.width)) {
                AccessibilityNodeInfo root = Build.VERSION.SDK_INT >= 33 ? w.getRoot(0) : w.getRoot(); // 0: only this one item
                if (root != null && SYSTEM_UI.contentEquals(String.valueOf(root.getPackageName()))) item = new Item(root);
            }
            wins.add(new Windows.Win<>(r.left, r.top, r.right, r.bottom, item));
        }
        stack = new Windows<>(wins, s.bar, s.width, s.height, keyguard != null && keyguard.isKeyguardLocked());
        tallSeen = stack.tallSeen;
        tallForeign = stack.tallForeign;
        barSeen = stack.barSeen;
        return stack.roots;
    }

    /** An item of the status bar, as the finder wants to see it. */
    private static final class Item implements Finder.Node {
        private final AccessibilityNodeInfo node;
        private final Rect at = new Rect();

        Item(AccessibilityNodeInfo node) {
            this.node = node;
            node.getBoundsInScreen(at);
        }

        @Override
        public String name() {
            return node.getViewIdResourceName();
        }

        @Override
        public String description() {
            CharSequence d = node.getContentDescription();
            return d == null ? null : d.toString();
        }

        @Override
        public boolean visible() {
            return node.isVisibleToUser();
        }

        @Override
        public int left() {
            return at.left;
        }

        @Override
        public int top() {
            return at.top;
        }

        @Override
        public int right() {
            return at.right;
        }

        @Override
        public int bottom() {
            return at.bottom;
        }

        @Override
        public int count() {
            return node.getChildCount();
        }

        @Override
        public Finder.Node child(int i) {
            AccessibilityNodeInfo c = Build.VERSION.SDK_INT >= 33 ? node.getChild(i, 0) : node.getChild(i);
            return c == null ? null : new Item(c);
        }
    }

    /** The size of the screen and its status bar, in pixels. */
    private final class Screen {
        final int width, height, bar, corner;
        final float density = getResources().getDisplayMetrics().density;

        @SuppressLint({"InternalInsetResource", "DiscouragedApi"}) // before Android 11 there is no other way to ask
        Screen(Display display) {
            int b = 0, c = 0;
            if (Build.VERSION.SDK_INT >= 30) {
                WindowMetrics all = windows.getMaximumWindowMetrics();
                width = all.getBounds().width();
                height = all.getBounds().height();
                b = all.getWindowInsets().getInsetsIgnoringVisibility(WindowInsets.Type.statusBars()).top;
            } else {
                Point p = new Point();
                display.getRealSize(p);
                width = p.x;
                height = p.y;
            }
            if (b <= 0) {
                Resources res = getResources();
                int id = res.getIdentifier("status_bar_height", "dimen", "android");
                b = id == 0 ? Math.round(24 * density) : res.getDimensionPixelSize(id);
            }
            bar = b;
            if (Build.VERSION.SDK_INT >= 31) {
                RoundedCorner round = display.getRoundedCorner(RoundedCorner.POSITION_TOP_RIGHT);
                c = round == null ? 0 : round.getRadius();
            }
            corner = c;
        }

        /** Where this maker's phones have the icon, as far as that is known: a start for placing by hand. */
        Finder.Found usualSpot() {
            // from the right edge, wide, and how far down the bar its middle is
            float fromRight = 12, wide = 25, down = 0.5f;
            if (Maker.NAME.equals(Maker.XIAOMI)) {
                fromRight = 22;
                wide = 28;
            } else if (Maker.NAME.equals(Maker.REALME)) {
                fromRight = 30;
                wide = 30;
                down = 0.62f;
            } else if (Maker.NAME.equals(Maker.MOTOROLA) || Maker.NAME.equals(Maker.GOOGLE)) {
                fromRight = 16;
                wide = 9;
            }
            Finder.Found f = new Finder.Found();
            f.how = "at the usual spot";
            f.right = width - Math.round(fromRight * density);
            f.left = f.right - Math.round(wide * density);
            f.top = Math.round(bar * down - 7 * density);
            f.bottom = f.top + Math.round(14 * density);
            return f;
        }
    }

    // ---------- showing the hero ----------

    private void show(Screen s, Finder.Found f) {
        Fit.Surroundings around = new Fit.Surroundings();
        float d = s.density;
        around.screenWidth = s.width / d;
        around.bar = s.bar / d;
        around.corner = s.corner / d;
        around.gapLeft = f.gapLeft < 0 ? -1 : f.gapLeft / d;
        around.gapRight = f.gapRight < 0 ? -1 : f.gapRight / d;
        // A panel's icon has a row of its own further down. The hero is drawn there as it is in the bar.
        around.down = f.panel ? Fit.stripTop((f.top + f.bottom) / 2f / d, around.bar) : 0;
        // While the camera or the microphone is in use, a green or orange sign is somewhere near.
        // The hero then keeps to the icon's own place.
        if (!cameras.isEmpty() || microphone || call) around.gapLeft = around.gapRight = 0;
        fit = Fit.plan(f.left / d, f.top / d - around.down, (f.right - f.left) / d, (f.bottom - f.top) / d, around, choices.style, choices.size, choices.dx, choices.dy);

        if (!fit.look.equals(shownLook)) {
            shownLook = fit.look;
            tell();
        }

        // Whole pixels for the window; the drawing is told where the window really starts.
        int x = (int) Math.floor(fit.winX * d), y = (int) Math.floor((fit.winY + fit.down) * d);
        int w = (int) Math.ceil((fit.winX + fit.winW) * d) - x, h = (int) Math.ceil((fit.winY + fit.down + fit.winH) * d) - y;
        fit.winX = x / d;
        fit.winY = y / d - fit.down;

        if (view == null) {
            view = new HeroView(this, cast);
            windows.addView(view, place(x, y, w, h));
        } else {
            WindowManager.LayoutParams p = (WindowManager.LayoutParams) view.getLayoutParams();
            if (p.x != x || p.y != y || p.width != w || p.height != h) windows.updateViewLayout(view, place(x, y, w, h));
        }
        view.show(d, fit, cast.hero(choices.hero), choices.palette, battery.percent, battery.charging);
        view.setVisibility(View.VISIBLE);
    }

    @SuppressLint("RtlHardcoded") // the icon's place is measured from the left, in every language
    private WindowManager.LayoutParams place(int x, int y, int w, int h) {
        WindowManager.LayoutParams p = new WindowManager.LayoutParams(
                w, h, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
                        | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
                PixelFormat.TRANSLUCENT);
        p.gravity = Gravity.TOP | Gravity.LEFT;
        p.x = x;
        p.y = y;
        p.setTitle("Voltlings battery hero");
        if (Build.VERSION.SDK_INT >= 30) {
            p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS;
            p.setFitInsetsTypes(0);
        } else if (Build.VERSION.SDK_INT >= 28) {
            p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        }
        return p;
    }

    private void hide() {
        if (view != null) view.setVisibility(View.GONE);
    }

    private void remember(String what, boolean is) {
        Choices.store(this).edit().putBoolean(what, is).apply();
    }

    private static void tell() {
        if (watcher != null) watcher.run();
    }

    // ---------- details, for when something is off ----------

    /** What the service knows, in words. No personal data in it: only the phone's model and the status bar. */
    String details(boolean words) {
        StringBuilder b = new StringBuilder();
        b.append(Build.MANUFACTURER).append(' ').append(Build.MODEL).append(", Android ").append(Build.VERSION.RELEASE).append(" (").append(Build.VERSION.SDK_INT).append("), Voltlings ").append(version()).append('\n');
        b.append("state: ").append(state).append(", looks: ").append(looks).append(looks == 0 ? "" : ", " + lookTime / looks + " ms each").append(watched ? "" : ", careful").append('\n');
        if (live != this) return b.append("not running\n").toString();
        if (trouble != null) b.append("trouble: ").append(trouble).append('\n');
        b.append("icon: ").append(found == null ? "not in view" : found.toString()).append(tellsIcon ? "" : ", never found").append(deep ? ", all items asked" : "").append('\n');
        if (panelOpen || inPanel != null) b.append("panel icon: ").append(inPanel != null ? inPanel.toString() : panelWord == null ? "not looked for" : panelWord).append('\n');
        b.append("panel open: ").append(panelOpen).append(tallSeen && !panelOpen ? " (a tall window, but the bar's icon is on show)" : tallForeign ? " (not the status bar's own)" : "").append(", bar seen: ").append(barSeen).append(statusBarHidden() ? ", Android says the bar is hidden" : "").append(cameras.isEmpty() ? "" : ", camera in use").append(microphone ? ", microphone in use" : "").append(call ? ", in a call" : "").append('\n');
        Display display = displays.getDisplay(Display.DEFAULT_DISPLAY);
        if (display != null) {
            Screen s = new Screen(display);
            b.append("screen: ").append(s.width).append('x').append(s.height).append(", bar ").append(s.bar).append(", corner ").append(s.corner).append(", density ").append(s.density).append('\n');
        }
        // A hero that is a picture of the person's own has a made-up name of letters and digits ("pic-...").
        b.append("hero: ").append(choices.hero).append(cast.hero(choices.hero).id.equals(choices.hero) ? "" : ", which is not kept here: the first hero is shown").append('\n');
        if (fit != null) {
            b.append("look: ").append(fit.look).append(" for ").append(choices.style).append(", size ").append(choices.size).append(", nudged ").append(choices.dx).append(' ').append(choices.dy).append('\n');
            if (view != null) {
                int[] at = new int[2];
                view.getLocationOnScreen(at);
                WindowManager.LayoutParams p = (WindowManager.LayoutParams) view.getLayoutParams();
                b.append("window: asked ").append(p.x).append(',').append(p.y).append(", is ").append(at[0]).append(',').append(at[1]).append(", ").append(view.getWidth()).append('x').append(view.getHeight()).append(view.getVisibility() == View.VISIBLE ? ", showing" : ", away").append('\n');
            }
        }
        if (display != null) {
            Screen s = new Screen(display);
            try {
                List<Item> all = roots(s);
                int reach = Finder.reach(s.bar, s.density);
                if (panelOpen && !stack.panels.isEmpty()) b.append("in the panel:\n").append(Finder.list(stack.panels, Finder.cutOfPanel(s.bar, reach), words));
                else b.append("in the bar:\n").append(Finder.list(all, Finder.cutOfBar(s.bar), words));
                b.append("windows of the system, front to back:").append(windowsWord(s)).append('\n');
            } catch (RuntimeException e) {
                b.append(e).append('\n');
            }
        }
        if (panelNote != null) b.append("the last open panel, ").append((SystemClock.uptimeMillis() - panelNoteAt) / 1000).append(" s ago: ").append(panelNote);
        b.append("battery: ").append(battery.percent).append(battery.charging ? ", charging" : battery.plugged ? ", plugged in" : "").append('\n');
        return b.toString();
    }

    /** Where the system's own windows are, and which of them are the status bar's. Apps' windows are only counted. */
    private String windowsWord(Screen s) {
        StringBuilder b = new StringBuilder();
        Rect r = new Rect();
        int others = 0;
        for (AccessibilityWindowInfo w : getWindows()) {
            if (w.getType() != AccessibilityWindowInfo.TYPE_SYSTEM) {
                others++;
                continue;
            }
            w.getBoundsInScreen(r);
            AccessibilityNodeInfo root = Build.VERSION.SDK_INT >= 33 ? w.getRoot(0) : w.getRoot();
            boolean ours = root != null && SYSTEM_UI.contentEquals(String.valueOf(root.getPackageName()));
            b.append(" [").append(r.left).append(',').append(r.top).append("][").append(r.right).append(',').append(r.bottom).append(']').append(ours ? "" : root == null ? " empty" : " other");
            if (r.height() > s.height * 0.6f && r.top <= s.bar && r.width() >= s.width / 2) b.append(" tall");
        }
        return b.append(others == 0 ? "" : "; and " + others + " of apps").toString();
    }

    /** Like "0.6.0 (601)": the number in brackets tells two builds of one version apart. */
    @SuppressWarnings("deprecation") // the newer way to ask needs Android 9
    private String version() {
        try {
            android.content.pm.PackageInfo app = getPackageManager().getPackageInfo(getPackageName(), 0);
            return app.versionName + " (" + (Build.VERSION.SDK_INT >= 28 ? app.getLongVersionCode() : app.versionCode) + ")";
        } catch (Exception e) {
            return "?";
        }
    }

    /**
     * "adb shell dumpsys activity service" with this service's name prints the details. Only a
     * computer that the owner has connected and allowed can ask for that.
     *
     * The tests run on Google's virtual phones. With these two words they make the service behave
     * as it does on other makers' phones, so that those ways are tried too.
     */
    @Override
    protected void dump(FileDescriptor fd, PrintWriter writer, String[] args) {
        if (args != null && live == this) {
            for (String word : args) {
                if (word.equals("careful")) {
                    watched = false;
                    follows = true;
                }
                if (word.equals("all-items") && !deep) {
                    askForAll(true);
                    remember("phone.deep", true);
                    lookSoon();
                }
            }
        }
        writer.print(details(true));
    }
}
