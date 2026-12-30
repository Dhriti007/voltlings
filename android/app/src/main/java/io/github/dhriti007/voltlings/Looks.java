package io.github.dhriti007.voltlings;

/**
 * Draws the hero over the phone's battery icon. The four looks are small versions of the
 * battery styles in the app: a sidekick next to a battery, a hero looking over one, a hero in
 * a ring, and a hero above a health bar. Each one hides the icon underneath completely.
 *
 * The look is always the one that was chosen. Phones leave very different room for it: beside a
 * narrow, upright icon there are 12 to 26 dp from side to side, over a lying one 27 to 40 and
 * more, and a status bar is 20 to 50 dp high. So each look has a second way of being drawn for
 * the room that would otherwise be too small for it.
 */
final class Looks {
    private static final int INK = Cast.INK, WHITE = Cast.WHITE, EMPTY = 0xFFECEAF4;
    private static final float LINE = 1.4f; // ink outline
    private static final float EDGE = 0.8f; // white sticker edge around it
    private static final float CAP = 1.9f; // the nub at the end of a battery

    private final Cast cast;
    private final Paper p;
    private final Cast.Hero hero;
    private final int percent;
    private final boolean charging;
    private final int colour;
    private final Fit f;

    private Looks(Cast cast, Paper p, Cast.Hero hero, int percent, boolean charging, String palette, Fit f) {
        this.cast = cast;
        this.p = p;
        this.hero = hero;
        this.percent = percent;
        this.charging = charging;
        this.colour = Cast.fillColour(percent, charging, palette, hero);
        this.f = f;
    }

    /** Draws in dp, in screen coordinates: the paper is expected to be moved so that they fit its window. */
    static void draw(Cast cast, Paper paper, Cast.Hero hero, int percent, boolean charging, String palette, Fit f) {
        Looks l = new Looks(cast, paper, hero, percent, charging, palette, f);
        paper.save();
        // grow or shrink around the middle of the icon, then nudge
        paper.move(f.midX() + f.dx - f.midX() * f.scale, f.midY() + f.dy - f.midY() * f.scale, f.scale, f.scale);
        // Whatever of the phone's icon could still show becomes part of the white sticker edge.
        paper.box(f.x - 0.5f, f.y - 0.5f, f.w + 1, f.h + 1, f.boxy ? 2.2f : Math.min(f.w, f.h) / 2 + 0.5f, WHITE, 0, 0);
        switch (f.look) {
            case Fit.PEEK:
                l.peek();
                break;
            case Fit.HALO:
                l.halo();
                break;
            case Fit.HEALTH:
                l.health();
                break;
            default:
                l.sidekick();
        }
        paper.restore();
    }

    // ---------- the looks ----------

    /** A round portrait at the left end of a battery that carries the number. */
    private void sidekick() {
        // Beside a narrow, upright icon there is no room for a portrait and a number side by side.
        if (f.room() < 26 && f.w < 17) {
            smallSidekick();
            return;
        }
        String t = String.valueOf(percent);
        float x0 = f.x - f.left, x1 = f.x + f.w + f.right, cy = f.midY();
        float ch = Math.max(f.h + 2.2f, 15.5f), end = x1 - CAP;
        // (a short battery gets a smaller portrait, so that the number keeps some room)
        float d = Fit.clamp(x1 - x0 - CAP - LINE - numberWidth("88", 8.6f) - 1.6f, f.room() < 26 ? 12.5f : 16, Math.min(22, f.bar - 3));
        float r = d / 2 - LINE / 2, px = x0 + d / 2;
        float free = end - LINE - (px + d / 2) + 0.6f;

        // sticker edge
        p.box(px, cy - ch / 2 + LINE / 2, end - px - LINE / 2, ch - LINE, 4.6f, WHITE, WHITE, LINE + 2 * EDGE);
        p.box(end, cy - 2.6f, 1.4f, 5.2f, 1, WHITE, WHITE, LINE + 2 * EDGE);
        p.circle(px, cy, r, WHITE, WHITE, LINE + 2 * EDGE);
        // battery
        p.box(end - 0.5f, cy - 2.6f, CAP + 0.4f, 5.2f, 1, INK, 0, 0);
        p.box(px, cy - ch / 2 + LINE / 2, end - px - LINE / 2, ch - LINE, 4.6f, WHITE, INK, LINE);
        float from = px + d / 2 - 1, span = end - LINE * 1.5f - from;
        if (percent > 2) p.box(from - 5, cy - ch / 2 + LINE * 1.55f, 5 + span * percent / 100f, ch - LINE * 3.1f, 2.6f, colour, 0, 0);
        // portrait
        p.save();
        p.clipCircle(px, cy, r);
        portrait(px, cy, r, 1.8f);
        p.restore();
        p.circle(px, cy, r, 0, INK, LINE);
        number(t, (px + d / 2 + end - LINE) / 2 + 0.1f, cy, 8.6f, free, 2.2f);
        if (charging) bolt(px + r * 0.56f, cy + r * 0.86f, 0.36f);
    }

    /**
     * The sidekick where there is no room for a portrait and a number side by side: the portrait
     * goes on top, and the battery with the number sits small in front of its lower right, like
     * the badge on an app's icon.
     */
    private void smallSidekick() {
        String t = String.valueOf(percent);
        float x0 = f.x - f.left, x1 = f.x + f.w + f.right, w = x1 - x0;
        float tall = Math.min(f.bar - 2.4f, 22.5f);
        float cy = Fit.clamp(f.midY(), tall / 2 + 0.3f, Math.max(tall / 2 + 0.3f, f.bar - tall / 2 - 0.3f));
        float top = cy - tall / 2, bottom = cy + tall / 2;
        // (the battery reaches at least as far left as the icon underneath)
        float bh = Fit.clamp(tall * 0.41f, 8.2f, 9.4f), bw = Math.min(w, Math.max(Fit.clamp(w - 3.5f, 13, 17), x1 - f.x + 0.6f));
        float end = x1 - CAP, bx = x1 - bw, by = bottom - bh;
        float d = Fit.clamp(Math.min(w - 2.5f, tall - bh * 0.72f), 9, 16);
        // (the portrait over the icon, as far left as that allows, so the battery is beside it)
        float r = d / 2 - LINE / 2, px = Fit.clamp(f.midX() - 0.6f, x0 + d / 2, Math.max(x0 + d / 2, x1 - d / 2)), py = top + d / 2;

        // sticker edge
        p.circle(px, py, r, WHITE, WHITE, LINE + 2 * EDGE);
        p.box(bx + LINE / 2, by + LINE / 2, end - bx - LINE, bh - LINE, 3.4f, WHITE, WHITE, LINE + 2 * EDGE);
        p.box(end, by + bh / 2 - 2, 1.3f, 4, 0.9f, WHITE, WHITE, LINE + 2 * EDGE);
        // portrait
        p.save();
        p.clipCircle(px, py, r);
        portrait(px, py, r, 1.8f);
        p.restore();
        p.circle(px, py, r, 0, INK, LINE);
        // battery
        p.box(end - 0.5f, by + bh / 2 - 2, CAP + 0.3f, 4, 0.9f, INK, 0, 0);
        p.box(bx + LINE / 2, by + LINE / 2, end - bx - LINE, bh - LINE, 3.4f, WHITE, INK, LINE);
        float span = end - bx - LINE * 3.1f;
        if (percent > 2) p.box(bx + LINE * 1.55f, by + LINE * 1.55f, Math.max(1.8f, span * percent / 100f), bh - LINE * 3.1f, 1.9f, colour, 0, 0);
        number(t, (bx + end) / 2, by + bh / 2 + 0.1f, bh - 3.2f, end - bx - 3.4f, 1.9f);
        if (charging) bolt(px + r * 0.8f, py - r * 0.62f, 0.36f);
    }

    /**
     * The hero looks over the top of the battery, paws on the edge. With little room above the
     * battery the hero is smaller and sinks deeper behind it: down to its eyes.
     */
    private void peek() {
        String t = String.valueOf(percent);
        float x0 = f.x - Math.min(f.left, 2.4f), x1 = f.x + f.w + f.right, cw = x1 - x0 - CAP;
        float ch = f.peekHeight(), y0 = f.peekTop();
        float cx = x0 + cw / 2, cy = y0 + ch / 2;
        // As big as the space above allows, but not much wider than the battery. The battery's edge
        // is at the hero's chin; where that would make the hero tiny, it is nearer to the eyes.
        float above = y0 + 0.2f, sunk = Fit.clamp(above / 0.21f - 34, 4, 10);
        float zoom = Fit.clamp(Math.min(above / (34 + sunk), (cw + 5) / 80), 0.19f, 0.4f);
        float hx = cx - 50 * zoom, hy = y0 - (hero.faceY + sunk) * zoom;
        Cast.Shape[] shapes = hero.frame(percent, charging, true);
        // Ears and capes may reach past the battery, but not onto an icon that is close by.
        float clipX = x0 - (f.left < 3 ? f.left + 0.6f : 10), clipW = x1 + (f.right < 2 ? 0.6f : 12) - clipX;

        // The hero stops just below the battery's edge, so nothing sticks out underneath.
        p.save();
        p.clipBox(clipX, -20, clipW, y0 + 24, 0);
        shapes(shapes, hx, hy, zoom, 0.85f);
        p.restore();
        p.box(x0 + LINE / 2, y0 + LINE / 2, cw - LINE, ch - LINE, 4.4f, WHITE, WHITE, LINE + 2 * EDGE);
        p.box(x0 + cw, cy - 2.6f, 1.4f, 5.2f, 1, WHITE, WHITE, LINE + 2 * EDGE);
        p.save();
        p.clipBox(clipX, -20, clipW, y0 + 24, 0);
        shapes(shapes, hx, hy, zoom, 0);
        p.restore();

        p.box(x0 + cw - 0.5f, cy - 2.6f, CAP + 0.4f, 5.2f, 1, INK, 0, 0);
        p.box(x0 + LINE / 2, y0 + LINE / 2, cw - LINE, ch - LINE, 4.4f, WHITE, INK, LINE);
        if (percent > 2) p.box(x0 + LINE * 1.55f, y0 + LINE * 1.55f, Math.max(2.4f, (cw - LINE * 3.1f) * percent / 100f), ch - LINE * 3.1f, 2.5f, colour, 0, 0);
        if (hero.paws) {
            float paw = Math.min(cw * 0.27f, 34 * zoom);
            p.oval(cx - paw, y0 + 0.7f, 2.2f, 1.7f, hero.skin, INK, 1);
            p.oval(cx + paw, y0 + 0.7f, 2.2f, 1.7f, hero.skin, INK, 1);
        }
        // The bolt goes into the battery, beside the number. A short battery has no room for both:
        // there it sits on the battery's corner.
        boolean inside = cw >= 20;
        float shift = charging && inside ? -2.6f : 0;
        number(t, cx + shift, cy + 0.7f, 8.8f, cw - 5 + shift * 2, 2.2f);
        if (charging && inside) bolt(x0 + cw - 4.6f, cy + 0.6f, 0.42f);
        else if (charging) bolt(x0 + cw - 0.6f, y0 + 0.4f, 0.34f);
    }

    /** The hero in a ring that empties clockwise, with the number on a small tag. */
    private void halo() {
        if (!f.ringFits()) {
            longHalo();
            return;
        }
        String t = String.valueOf(percent);
        float width = f.left + f.w + f.right;
        float d = Math.min(f.bar - 3, Math.max(f.w + 2.2f, Math.min(27, width)));
        boolean tag = d >= 19;
        float ro = d / 2, small = Math.min(1, d / 26);
        float px = f.x - f.left + width / 2;
        float cy = Fit.clamp(f.midY(), ro + 0.2f, f.bar - ro - (tag ? 2.5f : 0));
        // The ring goes where there is room, but stays over the icon: over its corners too when it is big
        // enough for that, and at least over its sides.
        float tall = f.h / 2 + 0.5f + Math.abs(cy - f.midY());
        float reach = ro > tall ? (float) Math.sqrt(ro * ro - tall * tall) - 0.5f : 0;
        if (reach * 2 >= f.w) px = Fit.clamp(px, f.x + f.w - reach, f.x + reach);
        else if (d > f.w + 0.8f) px = Fit.clamp(px, f.x + f.w - ro + 0.4f, f.x + ro - 0.4f);
        // Never onto the icons beside it, though: no further to either side than there is room.
        float leftmost = f.x - f.left + ro;
        px = Fit.clamp(px, leftmost, Math.max(leftmost, f.x + f.w + f.right - ro));
        float ring = 2.5f * small, line = 0.9f * small, rr = ro - EDGE - 0.1f - line - ring / 2, r = rr - ring / 2 - line * 0.9f;

        p.circle(px, cy, ro, WHITE, 0, 0);
        p.circle(px, cy, ro - EDGE - 0.1f, INK, 0, 0);
        p.circle(px, cy, rr, 0, EMPTY, ring);
        if (percent > 0) p.arc(px, cy, rr, 0, Math.max(8, percent * 3.6f), colour, ring);
        p.save();
        p.clipCircle(px, cy, r);
        portrait(px, cy - (tag ? r * 0.1f : 0), r, 1.8f);
        p.restore();
        p.circle(px, cy, r, 0, INK, 0.7f * small); // a clean edge where the picture was cut
        if (tag) {
            float size = 5.8f * Math.max(0.86f, small), tw = numberWidth(t, size) + 5, th = size + 2.2f, ty = cy + ro - 1.4f;
            p.box(px - tw / 2, ty - th / 2 - 0.9f, tw, th + 1.8f, th / 2 + 0.9f, WHITE, 0, 0);
            p.box(px - tw / 2 + 0.9f, ty - th / 2, tw - 1.8f, th, th / 2, INK, 0, 0);
            number(t, px, ty, size, 99, 0);
        }
        if (charging) bolt(px + ro * 0.72f, cy - ro * 0.55f, 0.4f * Math.max(0.8f, small));
    }

    /**
     * The ring around an icon that is too wide for a round one: it is long like the icon, and still
     * empties clockwise from the middle of its top. The portrait and the number are inside it.
     */
    private void longHalo() {
        String t = String.valueOf(percent);
        float x0 = f.x - f.left, w = f.room();
        float tall = Fit.clamp(f.h + 6.4f, 17.5f, Math.max(17.5f, Math.min(f.bar - 2.4f, 22)));
        float cy = Fit.clamp(f.midY(), tall / 2 + 0.3f, Math.max(tall / 2 + 0.3f, f.bar - tall / 2 - 0.3f)), y0 = cy - tall / 2;
        float line = 0.8f, ring = 2.3f;
        float ink = EDGE + 0.1f, mid = ink + line + ring / 2, in = mid + ring / 2 + line * 0.7f;

        p.box(x0, y0, w, tall, tall / 2, WHITE, 0, 0);
        p.box(x0 + ink, y0 + ink, w - 2 * ink, tall - 2 * ink, tall / 2, INK, 0, 0);
        p.box(x0 + mid, y0 + mid, w - 2 * mid, tall - 2 * mid, tall / 2, 0, EMPTY, ring);
        if (percent > 0) p.path(around(x0 + mid, y0 + mid, w - 2 * mid, tall - 2 * mid, Math.max(0.03f, percent / 100f)), 0, colour, ring, 1, false);

        // the window in the ring: the portrait at its left end, the number in the rest
        float wx = x0 + in, wy = y0 + in, ww = w - 2 * in, wh = tall - 2 * in, r = wh / 2;
        p.box(wx, wy, ww, wh, r, hero.stage, 0, 0);
        p.save();
        p.clipCircle(wx + r, cy, r);
        portrait(wx + r, cy, r, 1.8f);
        p.restore();
        p.box(wx, wy, ww, wh, r, 0, INK, 0.7f);
        float from = wx + wh - 0.4f, to = wx + ww - 1.5f;
        number(t, (from + to) / 2, cy + 0.1f, Math.min(8.6f, wh - 2.4f), to - from, 1.9f);
        if (charging) bolt(x0 + w - tall * 0.32f, y0 + 2.2f, 0.4f);
    }

    /**
     * Part of the outline of a lying pill, as a path: clockwise from the middle of its top edge.
     * The round ends are made of short lines, which the pen joins roundly.
     */
    private static String around(float x, float y, float w, float h, float part) {
        float r = h / 2, straight = Math.max(0, w - h);
        float left = (2 * straight + (float) (2 * Math.PI * r)) * Math.min(1, part);
        StringBuilder d = new StringBuilder();
        float go = Math.min(left, straight / 2);
        d.append('M').append(n(x + w / 2)).append(',').append(n(y)).append('L').append(n(x + w / 2 + go)).append(',').append(n(y));
        left -= go;
        if (left > 0) left = bend(d, x + w - r, y + r, r, -90, left);
        if (left > 0) {
            go = Math.min(left, straight);
            d.append('L').append(n(x + w - r - go)).append(',').append(n(y + h));
            left -= go;
        }
        if (left > 0) left = bend(d, x + r, y + r, r, 90, left);
        if (left > 0) d.append('L').append(n(x + r + Math.min(left, straight / 2))).append(',').append(n(y));
        return d.toString();
    }

    /** Half a circle, or as much of it as there is length left, clockwise from an angle. Returns the length that is still left. */
    private static float bend(StringBuilder d, float cx, float cy, float r, float from, float left) {
        float half = (float) (Math.PI * r), go = Math.min(left, half);
        int steps = Math.max(1, Math.round(14 * go / half));
        for (int i = 1; i <= steps; i++) {
            double a = Math.toRadians(from + 180.0 * go / half * i / steps);
            d.append('L').append(n(cx + r * (float) Math.cos(a))).append(',').append(n(cy + r * (float) Math.sin(a)));
        }
        return left - go;
    }

    private static String n(float v) {
        return String.valueOf(Math.round(v * 100) / 100f);
    }

    /**
     * The hero on a tile with five blocks of charge underneath, like a game. Beside a narrow icon
     * the tile is as narrow as the room, and its blocks are thinner.
     */
    private void health() {
        float w = Math.max(f.w + 2.2f, Math.min(f.room(), Math.max(20, f.w + 4)));
        float tall = Math.min(f.bar - 2, 29), strip = tall < 20 ? 7.6f : 8.6f;
        float px = Fit.clamp(f.midX() + (f.right - f.left) / 2, f.x + f.w + 0.4f - w / 2, f.x - 0.4f + w / 2);
        float x0 = px - w / 2, y0 = Fit.clamp(f.midY() - tall * 0.52f, 0.8f, Math.max(0.8f, f.bar - tall - 1));
        float round = Math.min(7, w * 0.36f);
        p.box(x0, y0, w, tall, round, WHITE, 0, 0);
        p.save();
        p.clipBox(x0 + 0.9f, y0 + 0.9f, w - 1.8f, tall - 1.8f, round - 0.8f);
        float faceBox = tall - strip;
        portrait(px, y0 + faceBox / 2 + 0.6f, Math.min(faceBox / 2, w * 0.42f) + 0.6f, 1.7f);
        p.box(x0, y0 + tall - strip, w, strip, 0, INK, 0, 0);
        p.restore();
        p.box(x0 + 0.9f + LINE / 2, y0 + 0.9f + LINE / 2, w - 1.8f - LINE, tall - 1.8f - LINE, round - 1.5f, 0, INK, LINE);
        int blocks = 5;
        float side = Fit.clamp(w * 0.17f, 1.9f, 3.4f), gap = w < 16 ? 0.6f : 1;
        float bx = x0 + side, bw = (w - 2 * side - gap * (blocks - 1)) / blocks, by = y0 + tall - strip + 1.5f, bh = strip - 4.4f;
        for (int i = 0; i < blocks; i++) {
            float part = Fit.clamp(percent / 100f * blocks - i, 0, 1);
            p.box(bx + i * (bw + gap), by, bw, bh, 1, 0xFF5A5468, 0, 0);
            if (part > 0.04f) p.box(bx + i * (bw + gap), by, Math.max(0.9f, bw * part), bh, Math.min(1, bw * part / 2), colour, 0, 0);
        }
        if (charging) bolt(x0 + w - 4.5f, y0 + 6, 0.42f);
    }

    // ---------- pieces ----------

    /**
     * The hero's face, filling a circle of radius r (clip first). A drawn hero is shown as close
     * as the look likes. A picture shows the part its owner chose, which may be all of it.
     */
    private void portrait(float cx, float cy, float r, float close) {
        p.box(cx - r * 4, cy - r * 4, r * 8, r * 8, 0, hero.stage, 0, 0);
        if (hero.span > 0) {
            float zoom = r * 2 / hero.span;
            shapes(hero.frame(percent, charging, false), cx - hero.faceX * zoom, cy - hero.faceY * zoom, zoom, 0);
            return;
        }
        float zoom = r * 2 / 100 * close;
        shapes(hero.frame(percent, charging, false), cx - 50 * zoom, cy + r * 0.08f - hero.faceY * zoom, zoom, 0);
    }

    /** With an edge: only the white shape behind the drawing. Without: the drawing itself. */
    private void shapes(Cast.Shape[] list, float x, float y, float zoom, float edge) {
        for (Cast.Shape s : list) {
            p.save();
            p.move(x + s.x * zoom, y + s.y * zoom, zoom * s.scale, zoom * s.scale);
            if (s.image != null) {
                if (edge == 0) {
                    p.image(s.image, s.ix, s.iy, s.iw, s.ih, s.opacity);
                } else if (!s.noKey) {
                    // A picture's white edge is a picture too, made 5 units wide. Here the edge is
                    // thinner, so it is drawn a little smaller around the same middle.
                    float full = s.ix - s.ex, part = full * Math.min(1, edge / (zoom * s.scale) / 5);
                    p.image(s.edge, s.ix - part, s.iy - part, s.iw + 2 * part, s.ih + 2 * part, 1);
                }
            } else if (edge == 0) {
                p.path(s.d, s.fill, s.stroke, s.width, s.opacity, s.under);
            } else if (!s.noKey) {
                p.path(s.d, s.fill == 0 ? 0 : WHITE, WHITE, (s.stroke == 0 ? 0 : s.width) + 2 * edge / (zoom * s.scale), 1, false);
            }
            p.restore();
        }
    }

    private void bolt(float x, float y, float size) {
        p.save();
        p.move(x, y, size, size);
        p.path(cast.bolt, WHITE, WHITE, 2.8f + 1.4f / size, 1, false);
        p.path(cast.bolt, 0xFFFFE14D, INK, 2.8f, 1, false);
        p.restore();
    }

    private static final float TRACKING = 2;

    private float numberWidth(String text, float height) {
        float w = -TRACKING;
        for (char ch : text.toCharArray()) w += cast.glyphs.get(ch).advance + TRACKING;
        return w * height / cast.digitHeight;
    }

    /**
     * A number in the logo's letters, centred on (cx, cy). One that is too wide for its room is
     * first narrowed (down to two thirds), then made smaller.
     */
    private void number(String text, float cx, float cy, float height, float room, float outline) {
        room = Math.max(room, 3); // never nothing, however little room there is
        float squeeze = Fit.clamp(room / numberWidth(text, height), 0.66f, 1);
        height = Math.min(height, room / (numberWidth(text, 1) * squeeze));
        float s = height / cast.digitHeight, sx = s * squeeze, x = cx - numberWidth(text, height) * squeeze / 2;
        float baseline = cy + cast.digitTop * s / 2 - (cast.digitHeight - cast.digitTop) * s / 2;
        // all outlines first, so that no digit's outline covers its neighbour
        for (int pass = outline > 0 ? 0 : 1; pass < 2; pass++) {
            float at = x;
            for (char ch : text.toCharArray()) {
                Cast.Glyph g = cast.glyphs.get(ch);
                p.save();
                p.move(at, baseline, sx, s);
                if (pass == 0) p.path(g.d, 0, INK, outline / s, 1, false);
                else p.path(g.d, WHITE, 0, 0, 1, false);
                p.restore();
                at += (g.advance + TRACKING) * sx;
            }
        }
    }
}
