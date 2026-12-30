package io.github.dhriti007.voltlings;

import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import java.io.File;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.Map;

/** Draws on an Android canvas. */
final class CanvasPaper implements Paper {
    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint line = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF box = new RectF();
    private final Path clip = new Path();
    /** Outlines that were read before; a redraw uses the same ones again. */
    private final Map<String, Path> outlines = new HashMap<>();
    /**
     * Picture files that were read before: the last few that were drawn, each under its name and
     * the time it was written, so a picture that was changed is read again.
     */
    private final Map<String, Bitmap> pictures = new LinkedHashMap<String, Bitmap>(8, 0.75f, true) {
        @Override
        protected boolean removeEldestEntry(Map.Entry<String, Bitmap> eldest) {
            return size() > 6;
        }
    };
    private final Paint smooth = new Paint(Paint.ANTI_ALIAS_FLAG | Paint.FILTER_BITMAP_FLAG);
    private Canvas canvas;

    CanvasPaper() {
        fill.setStyle(Paint.Style.FILL);
        line.setStyle(Paint.Style.STROKE);
        line.setStrokeCap(Paint.Cap.ROUND);
        line.setStrokeJoin(Paint.Join.ROUND);
    }

    CanvasPaper on(Canvas canvas) {
        this.canvas = canvas;
        if (outlines.size() > 400) outlines.clear(); // after trying on many heroes
        return this;
    }

    @Override
    public void save() {
        canvas.save();
    }

    @Override
    public void restore() {
        canvas.restore();
    }

    @Override
    public void move(float x, float y, float scaleX, float scaleY) {
        canvas.translate(x, y);
        canvas.scale(scaleX, scaleY);
    }

    @Override
    public void clipCircle(float cx, float cy, float r) {
        clip.rewind();
        clip.addCircle(cx, cy, r, Path.Direction.CW);
        canvas.clipPath(clip);
    }

    @Override
    public void clipBox(float x, float y, float w, float h, float r) {
        clip.rewind();
        box.set(x, y, x + w, y + h);
        clip.addRoundRect(box, r, r, Path.Direction.CW);
        canvas.clipPath(clip);
    }

    @Override
    public void path(String d, int fillColour, int stroke, float width, float opacity, boolean under) {
        Path p = outlines.get(d);
        if (p == null) {
            p = outline(d);
            outlines.put(d, p);
        }
        if (under && stroke != 0) canvas.drawPath(p, line(stroke, width, opacity));
        if (fillColour != 0) canvas.drawPath(p, fill(fillColour, opacity));
        if (!under && stroke != 0) canvas.drawPath(p, line(stroke, width, opacity));
    }

    @Override
    public void circle(float cx, float cy, float r, int fillColour, int stroke, float width) {
        if (fillColour != 0) canvas.drawCircle(cx, cy, r, fill(fillColour, 1));
        if (stroke != 0) canvas.drawCircle(cx, cy, r, line(stroke, width, 1));
    }

    @Override
    public void oval(float cx, float cy, float rx, float ry, int fillColour, int stroke, float width) {
        box.set(cx - rx, cy - ry, cx + rx, cy + ry);
        if (fillColour != 0) canvas.drawOval(box, fill(fillColour, 1));
        if (stroke != 0) canvas.drawOval(box, line(stroke, width, 1));
    }

    @Override
    public void box(float x, float y, float w, float h, float r, int fillColour, int stroke, float width) {
        r = Math.max(0, Math.min(r, Math.min(w, h) / 2));
        box.set(x, y, x + w, y + h);
        if (fillColour != 0) canvas.drawRoundRect(box, r, r, fill(fillColour, 1));
        if (stroke != 0) canvas.drawRoundRect(box, r, r, line(stroke, width, 1));
    }

    @Override
    public void arc(float cx, float cy, float r, float from, float sweep, int colour, float width) {
        if (sweep >= 359.9f) {
            canvas.drawCircle(cx, cy, r, line(colour, width, 1));
            return;
        }
        box.set(cx - r, cy - r, cx + r, cy + r);
        canvas.drawArc(box, from - 90, sweep, false, line(colour, width, 1));
    }

    @Override
    public void image(String file, float x, float y, float w, float h, float opacity) {
        Bitmap picture = picture(file);
        if (picture == null) return;
        box.set(x, y, x + w, y + h);
        smooth.setAlpha(Math.round(255 * opacity));
        canvas.drawBitmap(picture, null, box, smooth);
    }

    private Bitmap picture(String file) {
        File f = new File(file);
        String key = file + "@" + f.lastModified();
        Bitmap picture = pictures.get(key);
        if (picture == null && f.isFile()) {
            picture = BitmapFactory.decodeFile(file);
            if (picture == null) return null;
            picture.setHasMipMap(true); // it is drawn much smaller than it is
            pictures.put(key, picture);
        }
        return picture;
    }

    private Paint fill(int colour, float opacity) {
        fill.setColor(colour);
        fill.setAlpha(Math.round(255 * opacity));
        return fill;
    }

    private Paint line(int colour, float width, float opacity) {
        line.setColor(colour);
        line.setAlpha(Math.round(255 * opacity));
        line.setStrokeWidth(width);
        return line;
    }

    private static Path outline(String d) {
        final Path p = new Path();
        SvgPath.draw(d, new SvgPath.Pen() {
            @Override
            public void move(float x, float y) {
                p.moveTo(x, y);
            }

            @Override
            public void line(float x, float y) {
                p.lineTo(x, y);
            }

            @Override
            public void curve(float x1, float y1, float x2, float y2, float x, float y) {
                p.cubicTo(x1, y1, x2, y2, x, y);
            }

            @Override
            public void close() {
                p.close();
            }
        });
        return p;
    }
}
