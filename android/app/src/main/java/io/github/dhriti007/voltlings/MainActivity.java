package io.github.dhriti007.voltlings;

import android.accessibilityservice.AccessibilityServiceInfo;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.BroadcastReceiver;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.graphics.Color;
import android.graphics.Insets;
import android.net.Uri;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Bundle;
import android.provider.OpenableColumns;
import android.provider.Settings;
import android.util.Log;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.view.accessibility.AccessibilityManager;
import android.webkit.JavascriptInterface;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.window.OnBackInvokedCallback;
import android.window.OnBackInvokedDispatcher;
import android.widget.Toast;
import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Locale;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * The app's screen: the same page as the phone web app (the "app" folder of this repository),
 * loaded from inside the app. The page finds the phone's own features under
 * window.VoltlingsAndroid (the Phone class below) and shows the battery icon section.
 */
public final class MainActivity extends Activity {
    private static final String TAG = "Voltlings";
    /** An address reserved by Google for files inside an app. Nothing is ever loaded over the internet. */
    private static final String HOST = "appassets.androidplatform.net";
    private static final String HOME = "https://" + HOST + "/app/index.html";
    private static final String SITE = "https://dhriti007.github.io/voltlings/";

    /** This page is in front, the status bar is over it, and no panel is open. */
    static volatile boolean underTheBar;

    private WebView web;
    private boolean full;
    private Object back; // the back-gesture handler while the hero is full screen (Android 13+)
    private volatile int[] covered = new int[4]; // by the phone's bars and camera hole: top, right, bottom, left, in pixels

    // Adding a picture: the phone's own picker is open, and what the person chose in it last.
    private static final int CHOOSE = 1;
    private boolean choosing;
    private volatile int round;
    private volatile Uri[] picked = new Uri[0];

    @SuppressLint("SetJavaScriptEnabled") // the only pages it can load are the ones inside the app
    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        web = new WebView(this);
        web.setBackgroundColor(0xFF5B3FD9);
        web.setOverScrollMode(View.OVER_SCROLL_NEVER);
        web.setVisibility(View.INVISIBLE); // until the page has drawn its hero
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        web.setWebViewClient(new Pages());
        web.addJavascriptInterface(new Phone(), "VoltlingsAndroid");
        web.setOnApplyWindowInsetsListener((v, insets) -> {
            if (Build.VERSION.SDK_INT >= 30) {
                Insets in = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                covered = new int[] {in.top, in.right, in.bottom, in.left};
            } else {
                covered = new int[] {insets.getSystemWindowInsetTop(), insets.getSystemWindowInsetRight(),
                        insets.getSystemWindowInsetBottom(), insets.getSystemWindowInsetLeft()};
            }
            changed();
            return insets;
        });
        setContentView(web);
        useWholeScreen();
        web.loadUrl(HOME);
    }

    @Override
    protected void onResume() {
        super.onResume();
        HeroService.watch(this::changed);
        registerReceiver(onBattery, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
        changed();
    }

    @Override
    public void onWindowFocusChanged(boolean focus) {
        super.onWindowFocusChanged(focus);
        underTheBar = focus && !full;
    }

    private final BroadcastReceiver onBattery = new BroadcastReceiver() {
        @Override
        public void onReceive(Context c, Intent i) {
            changed();
        }
    };

    @Override
    protected void onPause() {
        underTheBar = false;
        HeroService.watch(null);
        unregisterReceiver(onBattery);
        super.onPause();
    }

    /** Left alone for a while: close the page. The hero needs very little memory, the page a lot. */
    private final Runnable close = this::finish;

    @Override
    protected void onStop() {
        super.onStop();
        if (!choosing) web.postDelayed(close, 3 * 60_000); // not while the person looks for a picture
    }

    @Override
    protected void onStart() {
        super.onStart();
        web.removeCallbacks(close);
    }

    @Override
    protected void onDestroy() {
        web.removeCallbacks(close);
        ((ViewGroup) web.getParent()).removeView(web);
        web.destroy();
        super.onDestroy();
    }

    /** Back closes the full-screen hero first. Android 12 and older come here, newer ones see setFull(). */
    @SuppressLint("GestureBackNavigation")
    @Override
    public void onBackPressed() {
        if (full) leaveFull();
        else super.onBackPressed();
    }

    private void leaveFull() {
        web.evaluateJavascript("window.voltlingsBack && voltlingsBack()", null);
    }

    /** Tells the page to look again. */
    private void changed() {
        web.evaluateJavascript("window.voltlingsChanged && voltlingsChanged()", null);
    }

    // ---------- adding a picture ----------
    //
    // The person picks pictures in the phone's own picker, which needs no permission: the app
    // gets to read exactly what was picked, and nothing else. The page is then told an address
    // inside the app for each picture (see Pages), reads it there and makes a hero of it.

    private void choosePictures() {
        Intent pick = new Intent(Intent.ACTION_GET_CONTENT).addCategory(Intent.CATEGORY_OPENABLE).setType("image/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
        try {
            choosing = true;
            startActivityForResult(pick, CHOOSE);
        } catch (RuntimeException e) {
            choosing = false;
            Log.w(TAG, "Nothing on this phone picks a picture", e);
            Toast.makeText(this, "No app on this phone can pick a picture.", Toast.LENGTH_LONG).show();
        }
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request != CHOOSE) return;
        choosing = false;
        if (result != RESULT_OK || data == null) return;
        List<Uri> chosen = new ArrayList<>();
        ClipData several = data.getClipData();
        if (several != null) {
            for (int i = 0; i < several.getItemCount(); i++) if (several.getItemAt(i).getUri() != null) chosen.add(several.getItemAt(i).getUri());
        } else if (data.getData() != null) {
            chosen.add(data.getData());
        }
        if (chosen.isEmpty()) return;
        picked = chosen.toArray(new Uri[0]);
        round++;
        JSONArray list = new JSONArray();
        try {
            for (int i = 0; i < picked.length; i++) list.put(new JSONObject().put("url", "/picked/" + round + "/" + i).put("name", nameOf(picked[i])));
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
        web.evaluateJavascript("window.voltlingsPicked && voltlingsPicked(" + list + ")", null);
    }

    /** The file's name as the picker shows it. The page makes the hero's name of it. */
    private String nameOf(Uri picture) {
        try (Cursor c = getContentResolver().query(picture, new String[] {OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            if (c != null && c.moveToFirst() && !c.isNull(0)) return c.getString(0);
        } catch (RuntimeException e) {
            Log.w(TAG, "No name for " + picture, e);
        }
        return "Picture";
    }

    /** A picture the person has just picked, for the page to read: /picked/[round]/[which]. */
    private WebResourceResponse pickedPicture(String path) {
        try {
            String[] parts = path.split("/");
            Uri[] now = picked;
            if (parts.length == 4 && Integer.parseInt(parts[2]) == round) {
                Uri picture = now[Integer.parseInt(parts[3])];
                String type = getContentResolver().getType(picture);
                InputStream file = getContentResolver().openInputStream(picture);
                if (file != null) return new WebResourceResponse(type == null ? "application/octet-stream" : type, null, 200, "OK", Collections.singletonMap("Cache-Control", "no-store"), file);
            }
        } catch (IOException | RuntimeException e) {
            Log.w(TAG, "The picked picture could not be opened: " + path, e);
        }
        return null;
    }

    // ---------- the window ----------

    /** The hero's colour runs up under the status bar, so the battery icon can be seen on it. */
    private void useWholeScreen() {
        Window w = getWindow();
        if (Build.VERSION.SDK_INT < 35) {
            w.setStatusBarColor(Color.TRANSPARENT);
            w.setNavigationBarColor(Color.TRANSPARENT);
        }
        if (Build.VERSION.SDK_INT >= 29) w.setNavigationBarContrastEnforced(false); // the page draws its own strip there
        if (Build.VERSION.SDK_INT >= 30) {
            w.setDecorFitsSystemWindows(false);
            w.getAttributes().layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS;
        } else {
            if (Build.VERSION.SDK_INT >= 28) w.getAttributes().layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
            w.getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                    | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
        }
    }

    @Override
    public void onAttachedToWindow() {
        super.onAttachedToWindow();
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController c = getWindow().getInsetsController();
            if (c != null) c.setSystemBarsAppearance(WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS,
                    WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS | WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS);
            if (full) setFull(true);
        }
    }

    /** Only the hero, no bars, and the screen stays on. */
    private void setFull(boolean on) {
        full = on;
        underTheBar = !on && hasWindowFocus();
        Window w = getWindow();
        if (on) w.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        else w.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        if (Build.VERSION.SDK_INT >= 33) {
            if (on && back == null) {
                OnBackInvokedCallback handler = this::leaveFull;
                getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, handler);
                back = handler;
            } else if (!on && back != null) {
                getOnBackInvokedDispatcher().unregisterOnBackInvokedCallback((OnBackInvokedCallback) back);
                back = null;
            }
        }
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController c = w.getInsetsController();
            if (c == null) return;
            c.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            if (on) c.hide(WindowInsets.Type.systemBars());
            else c.show(WindowInsets.Type.systemBars());
        } else {
            int bars = View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY;
            int now = w.getDecorView().getSystemUiVisibility();
            w.getDecorView().setSystemUiVisibility(on ? now | bars : now & ~bars);
        }
    }

    // ---------- the pages inside the app ----------

    private final class Pages extends WebViewClient {
        @Override
        public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
            Uri url = request.getUrl();
            String path = url.getPath();
            if (HOST.equals(url.getHost()) && path != null && path.startsWith("/picked/")) {
                WebResourceResponse picture = pickedPicture(path);
                if (picture != null) return picture;
            } else if (HOST.equals(url.getHost()) && path != null && !path.contains("..")) {
                try {
                    InputStream file = getAssets().open("web" + path);
                    return new WebResourceResponse(typeOf(path), "utf-8", 200, "OK", Collections.singletonMap("Cache-Control", "no-store"), file);
                } catch (IOException e) {
                    Log.w(TAG, "Not in the app: " + path);
                }
            }
            return new WebResourceResponse("text/plain", "utf-8", 404, "Not found", Collections.emptyMap(), new ByteArrayInputStream(new byte[0]));
        }

        private String typeOf(String path) {
            String end = path.substring(path.lastIndexOf('.') + 1).toLowerCase(Locale.ROOT);
            switch (end) {
                case "html":
                    return "text/html";
                case "css":
                    return "text/css";
                case "js":
                    return "text/javascript";
                case "png":
                    return "image/png";
                case "woff2":
                    return "font/woff2";
                default:
                    return "application/octet-stream";
            }
        }

        @Override
        public void onPageFinished(WebView view, String url) {
            view.setVisibility(View.VISIBLE);
        }

        /** Links leave the app and open in the phone's browser. */
        @Override
        public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
            Uri url = request.getUrl();
            String path = url.getPath() == null ? "" : url.getPath();
            if (HOST.equals(url.getHost())) {
                if (path.startsWith("/app/")) return false;
                url = Uri.parse(SITE + path.substring(1));
            }
            if ("https".equals(url.getScheme())) open(new Intent(Intent.ACTION_VIEW, url));
            return true;
        }

        @Override
        public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
            recreate(); // the phone was short of memory; start the page again
            return true;
        }
    }

    private boolean open(Intent i) {
        try {
            startActivity(i);
            return true;
        } catch (RuntimeException e) {
            Log.w(TAG, "Nothing on this phone opens " + i, e);
            return false;
        }
    }

    // ---------- what the page can ask the phone ----------

    /** Every call comes in on another thread, so anything on screen is passed to the main one. */
    private final class Phone {
        /** Everything the page shows about the phone, as JSON. */
        @JavascriptInterface
        public String state() {
            JSONObject o = new JSONObject();
            try {
                HeroService service = HeroService.live();
                Choices c = Choices.load(MainActivity.this);
                float d = getResources().getDisplayMetrics().density;
                o.put("allowed", allowed());
                o.put("state", service == null ? "off" : service.state());
                o.put("look", service == null ? null : service.shownLook());
                o.put("shown", c.shown);
                o.put("hero", c.hero).put("style", c.style).put("palette", c.palette);
                o.put("size", c.size).put("dx", c.dx).put("dy", c.dy);
                int[] in = covered;
                o.put("top", in[0] / d).put("right", in[1] / d).put("bottom", in[2] / d).put("left", in[3] / d);
                o.put("maker", Maker.NAME);
                Battery b = Battery.now(MainActivity.this);
                o.put("percent", b.percent).put("charging", b.charging).put("fullIn", b.charging ? secondsToFull() : -1);
            } catch (JSONException e) {
                throw new IllegalStateException(e);
            }
            return o.toString();
        }

        /** Saves the choices named in the JSON and leaves the others. The hero follows at once. */
        @JavascriptInterface
        public void save(String json) {
            try {
                JSONObject o = new JSONObject(json);
                SharedPreferences.Editor e = Choices.store(MainActivity.this).edit();
                for (String key : new String[] {"hero", "style", "palette"}) if (o.has(key)) e.putString(key, o.getString(key));
                if (o.has("shown")) e.putBoolean("shown", o.getBoolean("shown"));
                if (o.has("size")) e.putInt("size", o.getInt("size"));
                for (String key : new String[] {"dx", "dy"}) if (o.has(key)) e.putFloat(key, (float) o.getDouble(key));
                e.apply();
            } catch (JSONException e) {
                Log.w(TAG, "Could not save " + json, e);
            }
        }

        /** Android's Accessibility settings, where the person switches Voltlings on. */
        @JavascriptInterface
        public void allow() {
            runOnUiThread(() -> {
                String key = new ComponentName(MainActivity.this, HeroService.class).flattenToString();
                Bundle b = new Bundle();
                b.putString(":settings:fragment_args_key", key); // points at Voltlings in the list, where the phone supports it
                open(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).putExtra(":settings:fragment_args_key", key).putExtra(":settings:show_fragment_args", b));
            });
        }

        /** Voltlings' own page in the phone's settings, with "Allow restricted settings" in its menu. */
        @JavascriptInterface
        public void appInfo() {
            runOnUiThread(() -> open(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", getPackageName(), null))));
        }

        @JavascriptInterface
        public void full(boolean on) {
            runOnUiThread(() -> setFull(on));
        }

        /** Opens the phone's picker for pictures. The page hears of the choice through voltlingsPicked(). */
        @JavascriptInterface
        public void choose() {
            runOnUiThread(MainActivity.this::choosePictures);
        }

        /** Keeps a picture the page has made a hero of, so it can be drawn on the battery icon. See Pictures. */
        @JavascriptInterface
        public void picture(String json) {
            try {
                Pictures.keep(MainActivity.this, json);
            } catch (IOException | JSONException | RuntimeException e) {
                Log.w(TAG, "Could not keep a picture", e);
            }
        }

        @JavascriptInterface
        public void forget(String id) {
            Pictures.forget(MainActivity.this, id);
        }

        /** Which pictures are kept, and in which state: {id: stamp}, as JSON. */
        @JavascriptInterface
        public String pictures() {
            return Pictures.stamps(MainActivity.this);
        }

        /** Takes the hero off and gives the permission back, for apps that don't like it. */
        @JavascriptInterface
        public void off() {
            runOnUiThread(() -> {
                HeroService service = HeroService.live();
                if (service != null) service.disableSelf();
                web.postDelayed(MainActivity.this::changed, 400);
            });
        }

        /** Copies what the service knows, for a message to the maker when something is off. */
        @JavascriptInterface
        public void copyDetails() {
            runOnUiThread(() -> {
                HeroService service = HeroService.live();
                String text = service == null ? Build.MANUFACTURER + " " + Build.MODEL + ", Android " + Build.VERSION.RELEASE + ", switched off" : service.details(false);
                ((ClipboardManager) getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("Voltlings", text));
                if (Build.VERSION.SDK_INT < 33) Toast.makeText(MainActivity.this, "Details copied", Toast.LENGTH_SHORT).show(); // newer phones say it themselves
            });
        }

        private long secondsToFull() {
            if (Build.VERSION.SDK_INT < 28) return -1;
            long ms = ((BatteryManager) getSystemService(BATTERY_SERVICE)).computeChargeTimeRemaining();
            return ms > 0 ? ms / 1000 : -1;
        }

        private boolean allowed() {
            AccessibilityManager m = (AccessibilityManager) getSystemService(ACCESSIBILITY_SERVICE);
            for (AccessibilityServiceInfo i : m.getEnabledAccessibilityServiceList(AccessibilityServiceInfo.FEEDBACK_ALL_MASK)) {
                if (i.getId() != null && i.getId().startsWith(getPackageName() + "/")) return true;
            }
            return false;
        }
    }
}
