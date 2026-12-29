package io.github.dhriti007.voltlings;

/**
 * Reads the path strings the heroes are made of ("M2,-11 L-7,2 ...", the same notation as in
 * SVG) and replays them on a pen as lines and curves.
 */
final class SvgPath {
    interface Pen {
        void move(float x, float y);

        void line(float x, float y);

        void curve(float x1, float y1, float x2, float y2, float x, float y);

        void close();
    }

    private final String d;
    private int at = 0;

    private SvgPath(String d) {
        this.d = d;
    }

    static void draw(String d, Pen pen) {
        new SvgPath(d).run(pen);
    }

    private void run(Pen pen) {
        float x = 0, y = 0; // where the pen is
        float startX = 0, startY = 0; // where the current outline began
        float ctrlX = 0, ctrlY = 0; // last control point, for the "smooth" commands
        char last = ' ';
        char cmd = ' ';

        while (true) {
            skip();
            if (at >= d.length()) return;
            char c = d.charAt(at);
            if (Character.isLetter(c)) {
                cmd = c;
                at++;
            } else if (cmd == 'M') {
                cmd = 'L'; // more points after a move are lines
            } else if (cmd == 'm') {
                cmd = 'l';
            } else if (cmd == ' ' || cmd == 'Z' || cmd == 'z') {
                throw new IllegalArgumentException("Bad path: " + d);
            }

            boolean rel = Character.isLowerCase(cmd);
            float ox = rel ? x : 0, oy = rel ? y : 0;
            switch (Character.toUpperCase(cmd)) {
                case 'M':
                    x = ox + number();
                    y = oy + number();
                    startX = x;
                    startY = y;
                    pen.move(x, y);
                    break;
                case 'L':
                    x = ox + number();
                    y = oy + number();
                    pen.line(x, y);
                    break;
                case 'H':
                    x = ox + number();
                    pen.line(x, y);
                    break;
                case 'V':
                    y = oy + number();
                    pen.line(x, y);
                    break;
                case 'C': {
                    float x1 = ox + number(), y1 = oy + number();
                    ctrlX = ox + number();
                    ctrlY = oy + number();
                    x = ox + number();
                    y = oy + number();
                    pen.curve(x1, y1, ctrlX, ctrlY, x, y);
                    break;
                }
                case 'S': {
                    boolean smooth = last == 'C' || last == 'S';
                    float x1 = smooth ? 2 * x - ctrlX : x, y1 = smooth ? 2 * y - ctrlY : y;
                    ctrlX = ox + number();
                    ctrlY = oy + number();
                    x = ox + number();
                    y = oy + number();
                    pen.curve(x1, y1, ctrlX, ctrlY, x, y);
                    break;
                }
                case 'Q':
                case 'T': {
                    float fromX = x, fromY = y;
                    if (Character.toUpperCase(cmd) == 'Q') {
                        ctrlX = ox + number();
                        ctrlY = oy + number();
                    } else {
                        boolean smooth = last == 'Q' || last == 'T';
                        ctrlX = smooth ? 2 * x - ctrlX : x;
                        ctrlY = smooth ? 2 * y - ctrlY : y;
                    }
                    x = ox + number();
                    y = oy + number();
                    // the same curve with two control points instead of one
                    pen.curve(
                            fromX + (ctrlX - fromX) * 2 / 3, fromY + (ctrlY - fromY) * 2 / 3,
                            x + (ctrlX - x) * 2 / 3, y + (ctrlY - y) * 2 / 3,
                            x, y);
                    break;
                }
                case 'A': {
                    float rx = Math.abs(number()), ry = Math.abs(number()), turn = number();
                    boolean large = flag(), sweep = flag();
                    float toX = ox + number(), toY = oy + number();
                    arc(pen, x, y, rx, ry, turn, large, sweep, toX, toY);
                    x = toX;
                    y = toY;
                    break;
                }
                case 'Z':
                    pen.close();
                    x = startX;
                    y = startY;
                    break;
                default:
                    throw new IllegalArgumentException("Unknown path command " + cmd + " in " + d);
            }
            last = Character.toUpperCase(cmd);
        }
    }

    // ---------- reading ----------

    private void skip() {
        while (at < d.length()) {
            char c = d.charAt(at);
            if (c != ' ' && c != ',' && c != '\t' && c != '\n' && c != '\r') return;
            at++;
        }
    }

    private float number() {
        skip();
        int from = at;
        boolean dot = false;
        while (at < d.length()) {
            char c = d.charAt(at);
            if (c == '-' || c == '+') {
                if (at > from && d.charAt(at - 1) != 'e' && d.charAt(at - 1) != 'E') break; // the next number's sign
            } else if (c == '.') {
                if (dot) break; // "1.5.5" is two numbers
                dot = true;
            } else if (c != 'e' && c != 'E' && (c < '0' || c > '9')) {
                break;
            }
            at++;
        }
        return Float.parseFloat(d.substring(from, at));
    }

    /** The two switches of an arc are single digits and may be written without a space. */
    private boolean flag() {
        skip();
        return d.charAt(at++) == '1';
    }

    // ---------- arcs ----------

    /** Turns an SVG arc into curves (the method from appendix B.2.4 of the SVG standard). */
    private static void arc(Pen pen, double x0, double y0, double rx, double ry, double turn, boolean large, boolean sweep, double x, double y) {
        if (x0 == x && y0 == y) return;
        if (rx == 0 || ry == 0) {
            pen.line((float) x, (float) y);
            return;
        }
        double phi = Math.toRadians(turn), cos = Math.cos(phi), sin = Math.sin(phi);
        double dx = (x0 - x) / 2, dy = (y0 - y) / 2;
        double px = cos * dx + sin * dy, py = -sin * dx + cos * dy;

        double tooSmall = px * px / (rx * rx) + py * py / (ry * ry);
        if (tooSmall > 1) {
            rx *= Math.sqrt(tooSmall);
            ry *= Math.sqrt(tooSmall);
        }
        double a = rx * rx * py * py + ry * ry * px * px;
        double k = Math.sqrt(Math.max(0, (rx * rx * ry * ry - a) / a)) * (large == sweep ? -1 : 1);
        double cpx = k * rx * py / ry, cpy = -k * ry * px / rx;
        double cx = cos * cpx - sin * cpy + (x0 + x) / 2, cy = sin * cpx + cos * cpy + (y0 + y) / 2;

        double from = Math.atan2((py - cpy) / ry, (px - cpx) / rx);
        double to = Math.atan2((-py - cpy) / ry, (-px - cpx) / rx);
        double span = to - from;
        if (sweep && span < 0) span += 2 * Math.PI;
        if (!sweep && span > 0) span -= 2 * Math.PI;

        int parts = (int) Math.ceil(Math.abs(span) / (Math.PI / 2) - 1e-6);
        double step = span / Math.max(1, parts), t = 4 / 3.0 * Math.tan(step / 4);
        for (int i = 0; i < parts; i++) {
            double a0 = from + i * step, a1 = a0 + step;
            double c0 = Math.cos(a0), s0 = Math.sin(a0), c1 = Math.cos(a1), s1 = Math.sin(a1);
            double ax = rx * (c0 - t * s0), ay = ry * (s0 + t * c0);
            double bx = rx * (c1 + t * s1), by = ry * (s1 - t * c1);
            double ex = rx * c1, ey = ry * s1;
            boolean end = i == parts - 1;
            pen.curve(
                    (float) (cos * ax - sin * ay + cx), (float) (sin * ax + cos * ay + cy),
                    (float) (cos * bx - sin * by + cx), (float) (sin * bx + cos * by + cy),
                    end ? (float) x : (float) (cos * ex - sin * ey + cx), end ? (float) y : (float) (sin * ex + cos * ey + cy));
        }
    }
}
