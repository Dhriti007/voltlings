package io.github.dhriti007.voltlings;

import java.util.ArrayList;
import java.util.List;

/**
 * Sorts out the system's windows: which are the status bar's, whether something as tall as the
 * screen is in front (an open notification panel, the quick settings, a menu), and what lies over
 * that. Android lists the windows from the one in front to the one at the back, and leaves out
 * those that are covered completely.
 *
 * Plain Java, so it can be tested without a phone. `T` is whatever stands for a window's first
 * item: the finder's node in the app, a name in the tests.
 */
final class Windows<T> {
    /** One window of the system. */
    static final class Win<T> {
        final int left, top, right, bottom;
        /** Its first item, when the window is at the top of the screen and the status bar's own. Else null. */
        final T item;

        Win(int left, int top, int right, int bottom, T item) {
            this.left = left;
            this.top = top;
            this.right = right;
            this.bottom = bottom;
            this.item = item;
        }
    }

    /** The status bar's own windows at the top of the screen. */
    final List<T> roots = new ArrayList<>();
    /** Those of them that are not as tall as the screen: a status bar in a window of its own. */
    final List<T> bars = new ArrayList<>();
    /** The tall window in front, when it is the status bar's own: one or none. */
    final List<T> panels = new ArrayList<>();
    /** A window as tall as the screen is in front of the status bar. */
    boolean tallSeen;
    /** ... and it is not the status bar's own, so nothing is known about what it shows. */
    boolean tallForeign;
    /** A window as low as a status bar is there. */
    boolean barSeen;

    /** Where the windows are that lie in front of the tall one. */
    private final List<Win<T>> inFront = new ArrayList<>();
    private final long screen;

    /**
     * Is a window at the top of the screen and wide? Not the navigation bar, then (which stands
     * upright when the phone lies on its side), or the volume slider. Only such a window is asked
     * for its first item.
     */
    static boolean atTop(int left, int top, int right, int bar, int width) {
        return top <= bar && right - left >= width / 2;
    }

    /**
     * `wins`: the system's windows, front to back. `bar` is the height of the status bar. On the lock
     * screen, the tall window is the lock screen itself, with the status bar in it: no panel.
     */
    Windows(List<Win<T>> wins, int bar, int width, int height, boolean locked) {
        screen = (long) width * height;
        for (Win<T> w : wins) {
            // In front of a panel, a window that is not at the top can still lie over the panel's icon.
            if (!atTop(w.left, w.top, w.right, bar, width)) {
                if (!tallSeen) inFront.add(w);
                continue;
            }
            boolean ours = w.item != null;
            int high = w.bottom - w.top;
            boolean low = high <= bar * 1.7f;
            // A window over everything: notifications, quick settings, the power menu. On some phones it
            // belongs to another part of the system; then it counts while it lies in front of the bar.
            boolean tall = !locked && high > height * 0.6f;
            if (tall && (ours || !barSeen) && !tallSeen) {
                // The one in front is the one that is on show.
                tallSeen = true;
                if (ours) panels.add(w.item);
                else tallForeign = true;
            } else if (!tallSeen && !(ours && low)) {
                // (A status bar in front of a panel is see-through where its own icons are away.)
                inFront.add(w);
            }
            if (!ours) continue;
            if (low) barSeen = true;
            roots.add(w.item);
            if (!tall) bars.add(w.item);
        }
    }

    /**
     * With a tall window in front: does another window lie over an icon of that panel, or over much
     * of the panel? A menu and a dialog darken everything behind them; the navigation bar and a
     * small slider do not.
     */
    boolean overlaid(Finder.Found f) {
        for (Win<T> w : inFront) {
            if (f.touches(w.left, w.top, w.right, w.bottom)) return true;
            if ((long) (w.right - w.left) * (w.bottom - w.top) > screen * 0.15f) return true;
        }
        return false;
    }
}
