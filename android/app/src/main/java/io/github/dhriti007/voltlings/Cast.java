package io.github.dhriti007.voltlings;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.Reader;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/**
 * The heroes, read from assets/heroes.txt. That file is made from the extension's own drawings
 * by android/tools/make-assets.mjs, which also describes its format.
 */
final class Cast {
    static final int INK = 0xFF1F1B2E;
    static final int WHITE = 0xFFFFFFFF;

    /** One outline with its paint. A colour of 0 means "none". */
    static final class Shape {
        final String d;
        final int fill, stroke;
        final float width, opacity, x, y, scale;
        final boolean under, noKey;

        Shape(String[] f) {
            fill = colour(f[1]);
            stroke = colour(f[2]);
            width = f[3].isEmpty() ? 0 : Float.parseFloat(f[3]);
            opacity = f[4].isEmpty() ? 1 : Float.parseFloat(f[4]);
            x = Float.parseFloat(f[5]);
            y = Float.parseFloat(f[6]);
            scale = Float.parseFloat(f[7]);
            under = f[8].indexOf('u') >= 0;
            noKey = f[8].indexOf('k') >= 0;
            d = f[9];
        }
    }

    static final class Hero {
        final String id, name, power, pack;
        final int stage, colour, skin;
        final float faceY;
        final List<Shape[]> frames = new ArrayList<>();
        final List<Shape[]> peeks = new ArrayList<>();

        Hero(String[] f) {
            id = f[1];
            name = f[2];
            power = f[3];
            pack = f[4];
            stage = Cast.colour(f[5]);
            colour = Cast.colour(f[6]);
            skin = Cast.colour(f[7]);
            faceY = Float.parseFloat(f[8]);
        }

        /** The hero's shapes in a 100 x 100 box. `peek` lowers raised arms, for looking over an edge. */
        Shape[] frame(int percent, boolean charging, boolean peek) {
            List<Shape[]> list = peek && !peeks.isEmpty() ? peeks : frames;
            return list.get(frameFor(percent, charging));
        }
    }

    static final class Glyph {
        final float advance;
        final String d;

        Glyph(float advance, String d) {
            this.advance = advance;
            this.d = d;
        }
    }

    final List<Hero> heroes = new ArrayList<>();
    final Map<Character, Glyph> glyphs = new HashMap<>();
    float digitHeight, digitTop;
    String bolt;

    static Cast read(Reader source) throws IOException {
        Cast cast = new Cast();
        List<Shape> shapes = new ArrayList<>();
        Hero hero = null;
        BufferedReader in = new BufferedReader(source);
        for (String line; (line = in.readLine()) != null; ) {
            if (line.isEmpty()) continue;
            String[] f = line.split("\\|", -1);
            switch (f[0]) {
                case "meta":
                    cast.digitHeight = Float.parseFloat(f[1]);
                    cast.digitTop = Float.parseFloat(f[2]);
                    break;
                case "glyph":
                    cast.glyphs.put(f[1].charAt(0), new Glyph(Float.parseFloat(f[2]), f[3]));
                    break;
                case "bolt":
                    cast.bolt = f[1];
                    break;
                case "shape":
                    shapes.add(new Shape(f));
                    break;
                case "hero":
                    hero = new Hero(f);
                    cast.heroes.add(hero);
                    break;
                case "frame":
                case "peek":
                    String[] numbers = f[1].split(" ");
                    Shape[] frame = new Shape[numbers.length];
                    for (int i = 0; i < numbers.length; i++) frame[i] = shapes.get(Integer.parseInt(numbers[i]));
                    ("frame".equals(f[0]) ? hero.frames : hero.peeks).add(frame);
                    break;
                default:
                    break; // from a newer version
            }
        }
        if (cast.heroes.isEmpty() || cast.bolt == null) throw new IOException("heroes.txt is incomplete");
        return cast;
    }

    Hero hero(String id) {
        for (Hero h : heroes) if (h.id.equals(id)) return h;
        return heroes.get(0);
    }

    /** 0 plugged in, 1 80%+, 2 50-79%, 3 21-49%, 4 11-20%, 5 10% and under. */
    static int frameFor(int percent, boolean charging) {
        if (charging) return 0;
        if (percent >= 80) return 1;
        if (percent >= 50) return 2;
        if (percent > 20) return 3;
        return percent > 10 ? 4 : 5;
    }

    static int colour(String hex) {
        return hex.isEmpty() ? 0 : 0xFF000000 | Integer.parseInt(hex.substring(1), 16);
    }

    /** What the battery is filled with. A low battery is always red, whatever colour is picked. */
    static int fillColour(int percent, boolean charging, String palette, Hero hero) {
        if (!charging && percent <= 20) return 0xFFE5383B;
        switch (palette) {
            case "hero":
                return hero.colour;
            case "mint":
                return 0xFF16C7A8;
            case "sky":
                return 0xFF3B9BFF;
            case "grape":
                return 0xFF8B5CF6;
            case "pink":
                return 0xFFFF5FA2;
            case "tangerine":
                return 0xFFFF8A1F;
            default:
                return charging || percent > 50 ? 0xFF2FBF71 : 0xFFFFB703;
        }
    }
}
