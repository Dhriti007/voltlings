package io.github.dhriti007.voltlings;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

/**
 * Finds the battery icon among the things in the phone's status bar.
 *
 * Android describes the status bar the way it does for a screen reader: a tree of items with a
 * name, a description ("Battery 62 percent.") and a place on the screen. Phone makers differ in
 * what they fill in, so there are several ways to recognise the battery, best one first:
 *
 *   1. its name in the system, "com.android.systemui:id/battery" (Samsung, Pixel, Xiaomi, realme,
 *      Motorola and most others)
 *   2. another name with "battery" in it (Xiaomi names only the picture inside for screen readers)
 *   3. a description that mentions the battery and a number (Samsung's lock screen has only this)
 *   4. in other languages: a description with the current charge and a percent sign
 *
 * Plain Java, so it can be tested without a phone.
 */
final class Finder {
    /** One item in the status bar. */
    interface Node {
        String name();

        String description();

        boolean visible();

        int left();

        int top();

        int right();

        int bottom();

        int count();

        Node child(int i);
    }

    static final class Found {
        int left, top, right, bottom;
        /** Free pixels to the next icon on each side, -1 when nothing is there. */
        int gapLeft = -1, gapRight = -1;
        /** How it was recognised, for the details people can send when something is off. */
        String how;
        /** Recognised by its exact name, which leaves no doubt. */
        boolean exact;
        /** The battery's own item, to ask it again later. */
        Node node;

        /** The same icon, where it is now. */
        Found movedTo(Node now) {
            Found f = new Found();
            f.node = now;
            f.how = how;
            f.exact = exact;
            f.gapLeft = gapLeft;
            f.gapRight = gapRight;
            f.left = now.left();
            f.top = now.top();
            f.right = now.right();
            f.bottom = now.bottom();
            return f;
        }

        /** Still the same icon in the same place? It may have grown a little to the left, for a bolt. */
        boolean near(Found o, float density) {
            return near(o, density, 8);
        }

        /** `bolt`: how many dp wider or narrower it may have become on its left side. */
        boolean near(Found o, float density, float bolt) {
            return Math.abs(right - o.right) <= 1.5f * density && Math.abs(left - o.left) <= bolt * density;
        }

        /** In the very same place, give or take a pixel? */
        boolean at(Found o) {
            return Math.abs(left - o.left) <= 1 && Math.abs(top - o.top) <= 1 && Math.abs(right - o.right) <= 1 && Math.abs(bottom - o.bottom) <= 1;
        }

        @Override
        public String toString() {
            return how + " [" + left + "," + top + "][" + right + "," + bottom + "] gaps " + gapLeft + " " + gapRight;
        }
    }

    private static final int DEEPEST = 24, MOST = 600;

    private final int percent, bar, screenWidth;
    private final List<Node> seen = new ArrayList<>();
    /** The item being looked at with everything it sits in. */
    private final List<Node> path = new ArrayList<>();
    /** What the battery sits in, the battery, and its parts. */
    private final List<Node> family = new ArrayList<>();
    private Node best;
    private int bestScore;

    private Finder(int percent, int bar, int screenWidth) {
        this.percent = percent;
        this.bar = bar;
        this.screenWidth = screenWidth;
    }

    /** `bar` is the height of the status bar. Returns null when no battery icon is showing in it. */
    static Found find(List<? extends Node> roots, int percent, int bar, int screenWidth) {
        Finder f = new Finder(percent, bar, screenWidth);
        for (Node root : roots) f.walk(root, 0);
        return f.best == null || f.covered() ? null : f.result();
    }

    /**
     * Lists the items of the bar, for when something is off: name, place, and whether it is on show.
     * What an item says is left out unless asked for; it can be the text of a notification.
     */
    static String list(List<? extends Node> roots, int bar, boolean words) {
        StringBuilder b = new StringBuilder();
        int[] left = {240}; // a bar that is asked for all its items has many
        for (Node root : roots) list(root, bar, words, 0, left, b);
        return b.toString();
    }

    private static void list(Node n, int bar, boolean words, int depth, int[] left, StringBuilder b) {
        if (n == null || depth > DEEPEST || n.bottom() > n.top() && n.top() > bar * 1.7f || left[0]-- <= 0) return;
        String name = n.name() == null ? "-" : n.name().substring(n.name().indexOf('/') + 1);
        for (int i = 0; i < depth; i++) b.append(' ');
        b.append(name).append(" [").append(n.left()).append(',').append(n.top()).append("][").append(n.right()).append(',').append(n.bottom()).append(']');
        if (!n.visible()) b.append(" hidden");
        if (words && n.description() != null) b.append(" \"").append(n.description()).append('"');
        b.append('\n');
        for (int i = 0, c = n.count(); i < c; i++) list(n.child(i), bar, words, depth + 1, left, b);
    }

    private void walk(Node n, int depth) {
        if (n == null || depth > DEEPEST || seen.size() > MOST) return;
        // Below the bar there is nothing to find. On the lock screen this leaves out the notifications.
        if (n.bottom() > n.top() && n.top() > bar * 1.7f) return;
        // Nothing in a hidden group is on show, even if it says so itself: while the camera sign or the
        // charging bubble plays, Android 17 only hides the group around the battery. Boxes as wide as
        // the bar don't count; it calls one of those hidden all the time.
        if (!n.visible() && n.right() > n.left() && n.right() - n.left() < screenWidth * 0.9f) return;
        path.add(n);
        if (inBar(n, bar, screenWidth)) {
            seen.add(n);
            int score = score(n);
            if (score > bestScore) {
                bestScore = score;
                best = n;
                family.clear();
                family.addAll(path);
            } else if (best != null && path.contains(best)) {
                family.add(n);
            }
        }
        for (int i = 0, c = n.count(); i < c; i++) walk(n.child(i), depth + 1);
        path.remove(path.size() - 1);
    }

    /** On show, inside the status bar, and no bigger than an icon with a number beside it. */
    static boolean inBar(Node n, int bar, int screenWidth) {
        int w = n.right() - n.left(), h = n.bottom() - n.top();
        float middle = (n.top() + n.bottom()) / 2f; // too high or too low: the bar is just sliding in or out
        return w > 0 && h > 0
                && w < screenWidth * 0.45f && h <= bar * 1.7f
                && middle >= bar * 0.2f && middle <= bar * 1.2f
                && n.visible();
    }

    private int score(Node n) {
        String name = n.name() == null ? "" : n.name().toLowerCase(Locale.ROOT);
        name = name.substring(name.lastIndexOf('/') + 1);
        if (name.equals("battery")) return 100;
        if (name.contains("battery") && !name.contains("saver")) return 90;
        String text = n.description() == null ? "" : n.description().toLowerCase(Locale.ROOT);
        if (text.isEmpty()) return 0;
        boolean number = mentionsCharge(text);
        // A notification can mention the battery too ("Battery saver is on"), so the number has to be there as well.
        if (number && text.contains("battery")) return 80;
        if (number && (text.contains("%") || text.contains("\u066A") || text.contains("percent") || text.contains("per cent"))) return 60;
        return 0;
    }

    /** Is one of the numbers in the text the current charge, give or take one? */
    private boolean mentionsCharge(String text) {
        int value = -1;
        for (int i = 0; i <= text.length(); i++) {
            int digit = i < text.length() ? Character.digit(text.charAt(i), 10) : -1;
            if (digit >= 0) {
                value = Math.min(9999, (value < 0 ? 0 : value) * 10 + digit);
            } else {
                if (value >= 0 && value <= 100 && Math.abs(value - percent) <= 1) return true;
                value = -1;
            }
        }
        return false;
    }

    private Found result() {
        Found f = new Found().movedTo(best);
        f.exact = bestScore == 100;
        f.how = bestScore == 100 ? "by name" : bestScore == 90 ? "by a similar name" : bestScore == 80 ? "by description" : "by the number";
        for (Node n : seen) {
            if (n == best || n.count() > 0 && contains(n)) continue;
            int slack = Math.max(2, (f.right - f.left) / 6);
            if (n.right() <= f.left + slack && n.left() < f.left) {
                int gap = Math.max(0, f.left - n.right());
                if (f.gapLeft < 0 || gap < f.gapLeft) f.gapLeft = gap;
            } else if (n.left() >= f.right - slack && n.right() > f.right) {
                int gap = Math.max(0, n.left() - f.right);
                if (f.gapRight < 0 || gap < f.gapRight) f.gapRight = gap;
            }
        }
        return f;
    }

    /** Does something else with a meaning of its own lie over the battery, like the green camera sign? */
    private boolean covered() {
        float size = (float) (best.right() - best.left()) * (best.bottom() - best.top());
        for (Node n : seen) {
            if (n.description() == null || family.contains(n)) continue;
            int w = Math.min(n.right(), best.right()) - Math.max(n.left(), best.left()), h = Math.min(n.bottom(), best.bottom()) - Math.max(n.top(), best.top());
            if (w > 0 && h > 0 && w * h > size / 4) return true;
        }
        return false;
    }

    /** The row or group that holds the battery is not its neighbour. */
    private boolean contains(Node n) {
        return n.left() <= best.left() && n.right() >= best.right();
    }
}
