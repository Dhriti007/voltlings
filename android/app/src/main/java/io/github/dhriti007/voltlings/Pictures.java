package io.github.dhriti007.voltlings;

import android.content.Context;
import android.content.SharedPreferences;
import android.util.Base64;
import android.util.Log;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.Reader;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * The pictures that the person added themselves (the "My pictures" pack of the app's page).
 *
 * The page makes a hero of a picture and keeps it; that is the same code as in the phone web
 * app. The hero on the battery icon is drawn without the page, though, also when it is closed.
 * So the page hands every picture over, and it is kept here, in the app's own files:
 *
 *   files/pictures/pic-ab12cd34/
 *     plain.png, grey.png, edge.png   the picture, the same without its colours, its white edge
 *     hero.txt                        how the hero is drawn in each mood, in the form of heroes.txt
 *     stamp.txt                       changes when the page's picture changes; the page compares it
 *
 * Nothing here goes anywhere else: the app has no permission to use the internet.
 */
final class Pictures {
    static final String PACK = "mine";
    /** The key in the saved choices that counts up whenever a picture comes, changes or goes. */
    static final String CHANGED = "pictures";

    private static final String TAG = "Voltlings";
    private static final String[] PARTS = {"plain", "grey", "edge"};
    private static final int MOST = 60; // as many as the page keeps
    private static final int BIGGEST = 3 * 1024 * 1024; // a picture file handed over is far smaller

    private Pictures() {
    }

    static boolean isId(String id) {
        return id != null && id.matches("pic-[a-z0-9]{6,12}");
    }

    private static File home(Context c) {
        return new File(c.getFilesDir(), "pictures");
    }

    /** Keeps one picture: {id, stamp, text, plain, grey, edge}, the three pictures as base64 text. */
    static void keep(Context c, String json) throws IOException, JSONException {
        JSONObject o = new JSONObject(json);
        String id = o.getString("id");
        if (!isId(id)) throw new IOException("not a picture's name: " + id);
        File home = home(c), place = new File(home, id), fresh = new File(home, id + ".new");
        String[] there = home.list();
        if (!place.isDirectory() && there != null && there.length >= MOST) throw new IOException("too many pictures");
        delete(fresh);
        if (!fresh.mkdirs()) throw new IOException("no folder for " + id);
        try {
            for (String part : PARTS) {
                byte[] file = Base64.decode(o.getString(part), Base64.DEFAULT);
                if (file.length > BIGGEST) throw new IOException(part + " is too big");
                write(new File(fresh, part + ".png"), file);
            }
            write(new File(fresh, "hero.txt"), o.getString("text").getBytes(StandardCharsets.UTF_8));
            write(new File(fresh, "stamp.txt"), o.optString("stamp").getBytes(StandardCharsets.UTF_8));
            // Is it a hero that can be drawn? Better to find out now than on the battery icon.
            if (read(fresh, id) == null) throw new IOException("not a hero: " + id);
            delete(place);
            if (!fresh.renameTo(place)) throw new IOException("could not keep " + id);
        } finally {
            delete(fresh);
        }
        tell(c);
    }

    static void forget(Context c, String id) {
        if (!isId(id)) return;
        delete(new File(home(c), id));
        tell(c);
    }

    /** {id: stamp} of every picture that is kept, for the page to compare with its own. */
    static String stamps(Context c) {
        JSONObject all = new JSONObject();
        File[] places = home(c).listFiles();
        if (places != null) {
            for (File place : places) {
                if (!place.isDirectory() || !isId(place.getName())) continue;
                try {
                    all.put(place.getName(), new String(Files.readAllBytes(new File(place, "stamp.txt").toPath()), StandardCharsets.UTF_8));
                } catch (IOException | JSONException e) {
                    Log.w(TAG, "No stamp for " + place.getName(), e); // the page will hand it over again
                }
            }
        }
        return all.toString();
    }

    /** Puts the kept pictures among the heroes, in place of the ones that were there before. */
    static void readInto(Cast cast, Context c) {
        cast.forgetPictures();
        File[] places = home(c).listFiles();
        if (places == null) return;
        for (File place : places) {
            if (!place.isDirectory() || !isId(place.getName())) continue;
            try {
                Cast.Hero hero = read(place, place.getName());
                if (hero != null) cast.heroes.add(hero);
            } catch (IOException | RuntimeException e) {
                Log.w(TAG, "This picture could not be read: " + place.getName(), e); // the others still can
            }
        }
    }

    /** The hero in a picture's folder, or null when its text does not describe one whole hero. */
    private static Cast.Hero read(File place, String id) throws IOException {
        Cast one = new Cast();
        try (Reader text = new InputStreamReader(new FileInputStream(new File(place, "hero.txt")), StandardCharsets.UTF_8)) {
            one.add(text, place.getPath());
        }
        if (one.heroes.size() != 1) return null;
        Cast.Hero hero = one.heroes.get(0);
        // The pictures are looked up in the folder the text was read from. After keep() has moved
        // that folder into place, the text is read once more from there.
        return hero.id.equals(id) && PACK.equals(hero.pack) && hero.frames.size() == 6 ? hero : null;
    }

    /** The service that draws the hero listens to the saved choices; this makes it look. */
    private static void tell(Context c) {
        SharedPreferences store = Choices.store(c);
        store.edit().putLong(CHANGED, store.getLong(CHANGED, 0) + 1).apply();
    }

    private static void write(File file, byte[] bytes) throws IOException {
        try (FileOutputStream out = new FileOutputStream(file)) {
            out.write(bytes);
        }
    }

    private static void delete(File folder) {
        File[] inside = folder.listFiles();
        if (inside != null) for (File f : inside) if (!f.delete()) Log.w(TAG, "Could not delete " + f);
        if (folder.exists() && !folder.delete()) Log.w(TAG, "Could not delete " + folder);
    }
}
