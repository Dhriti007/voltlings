package io.github.dhriti007.voltlings;

import android.annotation.SuppressLint;
import android.content.Context;
import android.graphics.Canvas;
import android.view.View;

/** The small see-through window over the battery icon. It only draws; every touch goes through it. */
@SuppressLint("ViewConstructor") // never used from a layout file
final class HeroView extends View {
    private final Cast cast;
    private final CanvasPaper paper = new CanvasPaper();

    private float density;
    private Fit fit;
    private Cast.Hero hero;
    private String palette = "auto";
    private int percent = 100;
    private boolean charging;

    HeroView(Context context, Cast cast) {
        super(context);
        this.cast = cast;
        // Screen readers already read the phone's own battery icon, which is still there underneath.
        setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
    }

    void show(float density, Fit fit, Cast.Hero hero, String palette, int percent, boolean charging) {
        if (density == this.density && fit.same(this.fit) && hero == this.hero && palette.equals(this.palette) && percent == this.percent && charging == this.charging) return;
        this.density = density;
        this.fit = fit;
        this.hero = hero;
        this.palette = palette;
        this.percent = percent;
        this.charging = charging;
        invalidate();
    }

    @Override
    protected void onDraw(Canvas canvas) {
        if (fit == null || hero == null) return;
        canvas.scale(density, density);
        canvas.translate(-fit.winX, -fit.winY);
        Looks.draw(cast, paper.on(canvas), hero, percent, charging, palette, fit);
    }
}
