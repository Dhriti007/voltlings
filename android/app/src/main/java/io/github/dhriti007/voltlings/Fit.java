package io.github.dhriti007.voltlings;

/**
 * Works out how the hero fits over the phone's own battery icon: how far it may reach to each
 * side, and where its window goes. The look is always the one that was chosen: each look is
 * drawn smaller, lower or longer where the icon leaves little room (see Looks). Everything here
 * is in dp, measured from the top left corner of the screen. Plain Java, so it can be tested
 * without a phone.
 *
 * An open panel shows its battery icon in a row of its own, further down the screen. For that
 * icon, everything is measured from the top of a strip as high as the status bar that has the
 * icon in its middle, and `down` says where on the screen that strip starts. So each look is
 * drawn there exactly as it is drawn in the status bar.
 */
final class Fit {
    static final String SIDEKICK = "sidekick", PEEK = "peek", HALO = "halo", HEALTH = "health";

    /** What is around the icon. */
    static final class Surroundings {
        float screenWidth;
        float bar; // height of the status bar
        float gapLeft = -1; // free space up to the icon on its left; -1 when not known
        float gapRight = -1; // the same on its right; -1 when nothing is there
        float corner; // radius of the screen's rounded corner; 0 when square or not known
        float down; // how far below the top of the screen the icon's strip starts; 0 for the status bar
    }

    // The icon, tidied up: some phones report a box as tall as the whole bar.
    float x, y, w, h;
    /**
     * A lying pill leaves the corners of its box empty. An upright battery, or one with the number
     * written beside it, fills them.
     */
    boolean boxy;
    float bar;
    String look;
    /** How far the drawing may reach past the icon. */
    float left, right;

    /** The person's own fine-tuning. */
    float scale = 1, dx, dy;

    // The window to draw in.
    float winX, winY, winW, winH;
    /** How far down the screen all of this is: 0 in the status bar, see above. Add it to winY. */
    float down;

    float midX() {
        return x + w / 2;
    }

    float midY() {
        return y + h / 2;
    }

    /** All the room from side to side: the icon and what is free beside it. */
    float room() {
        return left + w + right;
    }

    /** Does a round ring go around the whole icon? If not, the ring is drawn long, like the icon. */
    boolean ringFits() {
        return w <= Math.min(bar - 3.5f, 30) - 1.6f;
    }

    /** The battery the hero looks over: its height and its top edge. */
    float peekHeight() {
        return Math.max(h + 0.6f, 14.4f);
    }

    float peekTop() {
        return Math.min(bar - 1.2f, midY() + peekHeight() / 2 + 2.4f) - peekHeight();
    }

    /**
     * Where the strip starts for an icon of a panel whose middle is at `middle`. For an icon in
     * the status bar's own row (Google's panels at first) that is the top of the screen, or close to it.
     */
    static float stripTop(float middle, float bar) {
        return Math.max(0, middle - Math.max(20, bar) / 2);
    }

    /** `y` is measured from the top of the icon's strip: from the top of the screen when s.down is 0. */
    static Fit plan(float x, float y, float w, float h, Surroundings s, String style, int size, float dx, float dy) {
        Fit f = new Fit();
        f.bar = Math.max(20, s.bar);
        f.down = Math.max(0, s.down);
        f.x = x;
        f.w = w;
        if (h > 18 || h < 6) {
            // No battery icon is this tall: the box is the row it sits in. The icon is in its middle.
            f.y = y + h / 2 - 7.5f;
            f.h = 15;
        } else {
            f.y = y;
            f.h = h;
        }

        // Only a box that is clearly longer than it is high can be a lying pill.
        f.boxy = w > 31 || w < 1.5f * f.h;

        // ---- room to the sides ----
        f.left = s.gapLeft < 0 ? 3 : clamp(s.gapLeft - 0.8f, 1.4f, 5);
        // The top right end of the drawing (at 45 degrees on its own rounded corner) must stay
        // clear of the screen's rounded corner.
        float topOfDrawing = Math.max(0, f.midY() - 8) + 1.7f + f.down;
        float inset = 0;
        if (s.corner > topOfDrawing) {
            float up = s.corner - topOfDrawing;
            inset = s.corner - (float) Math.sqrt(s.corner * s.corner - up * up);
        }
        float free = s.screenWidth - (x + w) - inset + 1.2f;
        if (s.gapRight >= 0) free = Math.min(free, s.gapRight - 0.8f);
        f.right = clamp(free, 0.8f, w < 14 ? 9 : 4);

        // ---- the look: the one that was chosen, whatever the room ----
        f.look = PEEK.equals(style) || HALO.equals(style) || HEALTH.equals(style) ? style : SIDEKICK;

        // ---- the person's own touch ----
        f.scale = clamp(size, 80, 160) / 100f;
        f.dx = dx;
        f.dy = dy;

        // ---- the window ----
        float cx = f.midX(), cy = f.midY(), k = f.scale;
        float spare = PEEK.equals(f.look) ? 11 : 4; // ears, rays and balloons reach further than the battery
        float x0 = cx - (w / 2 + f.left + spare) * k + dx, x1 = cx + (w / 2 + f.right + spare + 1) * k + dx;
        float y0 = cy - (cy + 2) * Math.max(1, k) + dy, y1 = cy + (f.bar + 3 - cy) * Math.max(1, k) + dy;
        f.winX = Math.max(0, x0);
        f.winY = f.down > 0 ? Math.max(-f.down, y0) : Math.max(0, y0); // not above the top of the screen
        f.winW = Math.max(8, Math.min(s.screenWidth, x1) - f.winX);
        f.winH = Math.max(8, y1 - f.winY);
        return f;
    }

    /** Would it draw exactly the same picture in the same place? */
    boolean same(Fit o) {
        return o != null && look.equals(o.look) && x == o.x && y == o.y && w == o.w && h == o.h && bar == o.bar && boxy == o.boxy
                && left == o.left && right == o.right && scale == o.scale && dx == o.dx && dy == o.dy
                && winX == o.winX && winY == o.winY && winW == o.winW && winH == o.winH && down == o.down;
    }

    static float clamp(float v, float lo, float hi) {
        return Math.max(lo, Math.min(hi, v));
    }
}
