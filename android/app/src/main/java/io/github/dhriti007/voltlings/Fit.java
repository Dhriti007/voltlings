package io.github.dhriti007.voltlings;

/**
 * Works out how the hero fits over the phone's own battery icon: which look has room, how far
 * it may reach to each side, and where its window goes. Everything here is in dp, measured
 * from the top left corner of the screen. Plain Java, so it can be tested without a phone.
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

    float midX() {
        return x + w / 2;
    }

    float midY() {
        return y + h / 2;
    }

    /** The battery the hero looks over: its height and its top edge. */
    float peekHeight() {
        return Math.max(h + 0.6f, 14.4f);
    }

    float peekTop() {
        return Math.min(bar - 1.2f, midY() + peekHeight() / 2 + 2.4f) - peekHeight();
    }

    static Fit plan(float x, float y, float w, float h, Surroundings s, String style, int size, float dx, float dy) {
        Fit f = new Fit();
        f.bar = Math.max(20, s.bar);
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

        f.boxy = w > 31 || w < 12;

        // ---- room to the sides ----
        f.left = s.gapLeft < 0 ? 3 : clamp(s.gapLeft - 0.8f, 1.4f, 5);
        // The top right end of the drawing (at 45 degrees on its own rounded corner) must stay
        // clear of the screen's rounded corner.
        float topOfDrawing = Math.max(0, f.midY() - 8) + 1.7f;
        float inset = 0;
        if (s.corner > topOfDrawing) {
            float up = s.corner - topOfDrawing;
            inset = s.corner - (float) Math.sqrt(s.corner * s.corner - up * up);
        }
        float free = s.screenWidth - (x + w) - inset + 1.2f;
        if (s.gapRight >= 0) free = Math.min(free, s.gapRight - 0.8f);
        f.right = clamp(free, 0.8f, w < 14 ? 9 : 4);
        float width = f.left + w + f.right;

        // ---- which look has room ----
        boolean ringFits = w <= Math.min(f.bar - 3.5f, 30) - 1.6f;
        f.look = style;
        if (PEEK.equals(style)) {
            if (width < 24 || f.peekTop() < 8.6f) f.look = HALO; // no room for the head
        } else if (HEALTH.equals(style)) {
            if (width < 20) f.look = HALO;
        } else if (!HALO.equals(style)) {
            f.look = width < 26 ? HALO : SIDEKICK;
        }
        if (HALO.equals(f.look) && !ringFits) f.look = width < 26 ? HEALTH : SIDEKICK;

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
        f.winY = Math.max(0, y0);
        f.winW = Math.max(8, Math.min(s.screenWidth, x1) - f.winX);
        f.winH = Math.max(8, y1 - f.winY);
        return f;
    }

    /** Would it draw exactly the same picture in the same place? */
    boolean same(Fit o) {
        return o != null && look.equals(o.look) && x == o.x && y == o.y && w == o.w && h == o.h && bar == o.bar && boxy == o.boxy
                && left == o.left && right == o.right && scale == o.scale && dx == o.dx && dy == o.dy
                && winX == o.winX && winY == o.winY && winW == o.winW && winH == o.winH;
    }

    static float clamp(float v, float lo, float hi) {
        return Math.max(lo, Math.min(hi, v));
    }
}
