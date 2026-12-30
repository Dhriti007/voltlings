package io.github.dhriti007.voltlings;

/**
 * Something to draw on. The app draws on an Android canvas (CanvasPaper); the tests draw the
 * same pictures on an ordinary Java image. Sizes are in dp, colours are ARGB, 0 means "none".
 */
interface Paper {
    void save();

    void restore();

    void move(float x, float y, float scaleX, float scaleY);

    void clipCircle(float cx, float cy, float r);

    void clipBox(float x, float y, float w, float h, float r);

    /** An SVG path. `under` puts the outline beneath the fill. */
    void path(String d, int fill, int stroke, float width, float opacity, boolean under);

    void circle(float cx, float cy, float r, int fill, int stroke, float width);

    void oval(float cx, float cy, float rx, float ry, int fill, int stroke, float width);

    void box(float x, float y, float w, float h, float r, int fill, int stroke, float width);

    /** Part of a circle's edge, in degrees clockwise from 12 o'clock, with round ends. */
    void arc(float cx, float cy, float r, float from, float sweep, int colour, float width);

    /** A picture file, stretched over a rectangle. Nothing is drawn when the file cannot be read. */
    void image(String file, float x, float y, float w, float h, float opacity);
}
