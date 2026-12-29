package io.github.dhriti007.voltlings;

import android.content.Context;
import android.content.SharedPreferences;

/** What the person picked. Kept on the phone, in the app's own storage. */
final class Choices {
    private static final String FILE = "choices";

    String hero, style, palette;
    /** Off: the hero steps aside and the phone's own icon shows. */
    boolean shown;
    /** Fine-tuning: size in percent, and how far to nudge in dp. */
    int size;
    float dx, dy;

    static SharedPreferences store(Context c) {
        return c.getSharedPreferences(FILE, Context.MODE_PRIVATE);
    }

    static Choices load(Context c) {
        SharedPreferences s = store(c);
        Choices v = new Choices();
        v.hero = s.getString("hero", "citro");
        v.style = s.getString("style", "sidekick");
        v.palette = s.getString("palette", "auto");
        v.shown = s.getBoolean("shown", true);
        v.size = s.getInt("size", 100);
        v.dx = s.getFloat("dx", 0);
        v.dy = s.getFloat("dy", 0);
        return v;
    }
}
