package io.github.dhriti007.voltlings;

import android.os.Build;
import java.util.Locale;

/**
 * Whose version of Android this phone runs. The makers differ in where their settings are, in
 * how they treat apps that run all day, and in how well their status bar is known here.
 */
final class Maker {
    static final String SAMSUNG = "samsung", XIAOMI = "xiaomi", REALME = "realme", MOTOROLA = "motorola", GOOGLE = "google", OTHER = "other";

    /** One of the names above. Redmi and POCO are Xiaomi's; OPPO and OnePlus share realme's system. */
    static final String NAME = of(Build.MANUFACTURER, Build.BRAND);

    /**
     * The status bar of Google's own Android was watched from the inside on virtual phones, through
     * every animation it plays around the battery. The others are only known from the outside, so on
     * those the hero keeps more distance: it waits until an animation is surely over.
     */
    static final boolean WATCHED = NAME.equals(GOOGLE);

    static String of(String manufacturer, String brand) {
        String m = (manufacturer + " " + brand).toLowerCase(Locale.ROOT);
        if (m.contains("samsung")) return SAMSUNG;
        if (m.contains("xiaomi") || m.contains("redmi") || m.contains("poco")) return XIAOMI;
        if (m.contains("realme") || m.contains("oppo") || m.contains("oneplus")) return REALME;
        if (m.contains("motorola")) return MOTOROLA;
        if (m.contains("google")) return GOOGLE;
        return OTHER;
    }

    private Maker() {
    }
}
