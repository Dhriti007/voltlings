package io.github.dhriti007.voltlings;

import java.util.ArrayList;
import java.util.List;

/**
 * Checks how the battery icon is found, in the status bar and in the top rows of an open
 * notification panel, when a window counts as an open panel, and where the hero's window goes
 * then. No phone is needed:
 *
 *   javac -d /tmp/finder android/app/src/main/java/io/github/dhriti007/voltlings/{Finder,Fit,Windows}.java android/tests/FinderTest.java
 *   java -cp /tmp/finder io.github.dhriti007.voltlings.FinderTest
 *
 * The bars and panels below are written the way the app's own details list them ("Copy the
 * details" in the app, or panel.txt of the phone tests): one item per line, deeper items
 * further in, with its name, its place, "hidden" when it is not on show, and what it says.
 * So a list that somebody sends from a phone can be pasted in here as it is.
 */
public final class FinderTest {
    private static int passed, failed;

    public static void main(String[] args) {
        statusBars();
        googlePanels();
        aPanelWithItsIconOneRowDown();
        whatIsNotTheBattery();
        whichWindowIsAPanel();
        whereTheWindowGoes();
        smallThings();
        System.out.println(passed + " passed, " + failed + " failed");
        if (failed > 0) System.exit(1);
    }

    // ---------- the status bar, as before ----------

    private static void statusBars() {
        // Android 14 on a virtual Pixel 6, with the percentage beside the icon
        List<Item> bar = items(
                "- [0,0][1080,128]",
                " status_bar [0,0][1080,128]",
                "  clock [50,1][136,128] \"4:12 PM\"",
                "  - [136,1][194,128] \"Android System notification: \"",
                "  wifi_signal [812,44][851,83] \"Wifi signal full.\"",
                "  mobile_combo [851,35][890,93] \"Phone signal full.\"",
                "  battery [906,1][1006,128] \"Battery 64 percent.\"");
        Finder.Found f = Finder.find(bar, 64, 128, 1080);
        check("status bar: the icon is found by its name", f != null && "by name [906,1][1006,128] gaps 16 -1".equals(f.toString()) && f.exact && !f.panel, f);

        // its lock screen: the bar is part of a window as tall as the screen
        List<Item> lock = items(
                "- [0,0][1080,2400]",
                " notification_panel [0,0][1080,2400]",
                "  date [84,207][315,256] \"Wed, Dec 30\"",
                "  notification_stack_scroller [0,0][1080,2316]",
                "  keyguard_carrier_text [50,0][481,128]",
                "  wifi_signal [834,44][873,83] \"Wifi signal full.\"",
                "  mobile_combo [873,35][912,93] \"Phone signal full.\"",
                "  battery [928,1][948,128] \"Battery 64 percent.\"",
                "  keyguard_bottom_area [0,0][1080,2400]");
        f = Finder.find(lock, 64, 128, 1080);
        check("lock screen: the icon is found by its name", f != null && "by name [928,1][948,128] gaps 16 -1".equals(f.toString()), f);

        // the newer icons have no name, only a description
        List<Item> pill = items(
                "- [0,0][1080,63]",
                " - [0,0][1080,63]",
                "  clock [42,14][120,48] \"4:11 PM\"",
                "  - [790,14][829,48] \"Phone four bars.\"",
                "  - [829,14][868,48] \"Wifi signal full.\"",
                "  - [877,14][940,48] \"Battery 64 percent.\"");
        f = Finder.find(pill, 64, 63, 1080);
        check("status bar without names: found by what it says", f != null && "by description [877,14][940,48] gaps 9 -1".equals(f.toString()) && !f.exact, f);

        // An icon that has slid half out of the bar is not on show (the bar is going away).
        List<Item> sliding = items(
                "- [0,0][1080,128]",
                " battery [906,-110][1006,18] \"Battery 64 percent.\"");
        check("status bar: an icon that is sliding out is not taken", Finder.find(sliding, 64, 128, 1080) == null, null);
    }

    // ---------- open panels of Google's Android ----------

    /** As the virtual phones of the tests list them (panel.txt). */
    private static void googlePanels() {
        // Android 14, notifications open: the panel has its icon in the status bar's own row.
        float d = 2.625f;
        int bar = 128, wide = 1080, reach = Finder.reach(bar, d);
        List<Item> open = items(
                "- [0,0][1080,2400]",
                " notification_panel [0,0][1080,2400]",
                "  - [42,126][529,284] \"Internet,AndroidWifi\"",
                "  - [550,126][1037,284] \"Bluetooth.\"",
                "  - [42,305][529,463] \"Flashlight\"",
                "  - [550,305][1037,463] \"Do Not Disturb.\"",
                "  notification_stack_scroller [0,0][1080,2316]",
                "  split_shade_status_bar [0,0][1080,315]",
                "   clock [50,0][166,126] \"4:39 AM\"",
                "   date [187,31][481,94]",
                "   carrier_group [586,0][1038,126] hidden",
                "    carrier1 [884,0][1038,126] hidden",
                "     shade_carrier_text [884,37][1027,88] hidden",
                "   wifi_signal [831,43][870,82] \"Wifi signal full.\"",
                "   mobile_combo [870,34][909,92] \"Phone signal full.\"",
                "   batteryRemainingIcon [925,32][1027,95] \"Battery 64 percent.\"");
        Finder.Found f = Finder.findInPanel(open, 64, bar, wide, reach, d);
        check("Android 14, notifications: the panel's icon", f != null && "by a similar name [925,32][1027,95] gaps 16 -1".equals(f.toString()) && f.panel && !f.exact, f);
        check("Android 14, notifications: it is in the bar's own row, so the hero is where it is in the bar", Fit.stripTop((32 + 95) / 2f / d, bar / d) < 0.1f, Fit.stripTop((32 + 95) / 2f / d, bar / d));

        // ... and with the quick settings open: two rows further down, under the name of the network.
        List<Item> quick = items(
                "- [0,0][1080,2400]",
                " notification_panel [0,0][1080,2400]",
                "  quick_settings_panel [42,126][1038,1733]",
                "   slider [42,357][1038,483]",
                "  notification_stack_scroller [0,0][1080,2316]",
                "   header_label [53,2442][207,2316] hidden",
                "  split_shade_status_bar [0,0][1080,315]",
                "   carrier_group [42,126][1038,252]",
                "    carrier1 [884,126][1038,252]",
                "     shade_carrier_text [884,163][1027,214]",
                "   clock [42,27][340,315] \"4:39 AM\"",
                "   date [42,252][239,315]",
                "   wifi_signal [842,263][881,302] \"Wifi signal full.\"",
                "   mobile_combo [881,254][920,312] \"Phone signal full.\"",
                "   batteryRemainingIcon [936,252][1038,315] \"Battery 64 percent.\"");
        f = Finder.findInPanel(quick, 64, bar, wide, reach, d);
        check("Android 14, quick settings: the icon two rows down", f != null && "by a similar name [936,252][1038,315] gaps 16 -1".equals(f.toString()), f);
        check("Android 14, quick settings: the status bar's own search does not reach it", Finder.find(quick, 64, bar, wide) == null, null);

        // Android 11: the icon is in a second row from the start ...
        d = 2.75f;
        bar = 83;
        reach = Finder.reach(bar, d);
        List<Item> eleven = items(
                "- [0,0][1080,2280]",
                " notification_panel [0,0][1080,2280]",
                "  quick_status_bar_system_icons [55,0][1025,132]",
                "   clock [55,3][187,132] \"4:38 AM\"",
                "  quick_qs_panel [11,256][1069,466]",
                "   - [50,256][1030,388]",
                "    - [50,256][182,388] \"Wi-Fi,AndroidWifi\"",
                "    - [219,256][351,388] \"Bluetooth.\"",
                "    - [388,256][520,388] \"Do Not Disturb.\"",
                "    - [557,256][689,388] \"Flashlight\"",
                "    - [726,256][858,388] \"Auto-rotate screen\"",
                "    - [895,256][1027,388] \"Battery Saver\"",
                "  quick_qs_status_icons [55,132][1025,256]",
                "   date [55,173][229,217]",
                "   wifi_combo [819,173][867,217] \"Wifi signal full.\"",
                "   mobile_combo [867,173][908,217] \"Phone three bars.\"",
                "   batteryRemainingIcon [925,173][1025,217] \"Battery 64 percent.\"");
        f = Finder.findInPanel(eleven, 64, bar, wide, reach, d);
        check("Android 11, notifications: the icon in the second row", f != null && "by a similar name [925,173][1025,217] gaps 17 -1".equals(f.toString()), f);

        // ... and gone when the quick settings are open: they only have the network's name.
        List<Item> elevenQuick = items(
                "- [0,0][1080,2280]",
                " notification_panel [0,0][1080,2280]",
                "  quick_status_bar_system_icons [55,0][1025,132]",
                "   clock [55,3][187,132] \"4:38 AM\"",
                "  carrier_group [846,132][1025,264]",
                "   carrier1 [846,132][1025,264]",
                "    mobile_signal [846,177][887,218] \"Phone three bars., \"",
                "    qs_carrier_text [898,176][1025,220]",
                "  quick_qs_status_icons [55,132][1025,256] hidden",
                "   date [55,173][229,217] hidden",
                "   wifi_combo [819,173][867,217] hidden \"Wifi signal full.\"",
                "   mobile_combo [867,173][908,217] hidden \"Phone three bars.\"",
                "   batteryRemainingIcon [925,173][1025,217] hidden \"Battery 64 percent.\"",
                "  quick_settings_panel [11,132][1069,1228]",
                "   slider [11,264][1069,396]");
        check("Android 11, quick settings: no icon on show, none found", Finder.findInPanel(elevenQuick, 64, bar, wide, reach, d) == null, Finder.findInPanel(elevenQuick, 64, bar, wide, reach, d));

        // Android 12: the icon's box is as high as its whole row, which is higher than the status bar.
        List<Item> twelve = items(
                "- [0,0][1080,2280]",
                " notification_panel [0,0][1080,2280]",
                "  quick_qs_status_icons [44,0][1036,132]",
                "   clock [44,0][176,132] hidden \"4:39 AM\"",
                "   carrier_group [198,0][817,132] hidden",
                "   wifi_combo [817,35][865,96] \"Wifi signal full.\"",
                "   mobile_combo [865,35][906,96] \"Phone signal full.\"",
                "   batteryRemainingIcon [923,0][1036,132] \"Battery 64 percent.\"",
                "  quick_status_bar_date_privacy [44,0][1036,132]",
                "   date [44,39][254,92]");
        f = Finder.findInPanel(twelve, 64, bar, wide, reach, d);
        check("Android 12, notifications: the icon in a box as high as its row", f != null && "by a similar name [923,0][1036,132] gaps 17 -1".equals(f.toString()), f);
        // (with bigger letters that row is higher still: 160 px, where 1.7 status bars are 141)
        List<Item> higher = items("- [0,0][1080,2280]", " batteryRemainingIcon [923,0][1036,160] \"Battery 64 percent.\"");
        f = Finder.findInPanel(higher, 64, bar, wide, reach, d);
        check("a box higher than the status bar allows is still a panel's icon", f != null && f.bottom == 160 && Finder.find(higher, 64, bar, wide) == null, f);
    }

    // ---------- a panel that has its icon one row under the status bar's ----------

    /**
     * Samsung's panel (One UI 6, 1080 x 2340): the name of the network on the left, and on the
     * right the same icons as in the status bar, with "100%" and the battery, one row further
     * down than the status bar has them. Under that row are the time, the date and the settings.
     */
    private static void aPanelWithItsIconOneRowDown() {
        int bar = 101, wide = 1080;
        float d = 2.8125f;
        int reach = Finder.reach(bar, d);
        String[] panel = {
                "- [0,0][1080,2340]",
                " notification_panel [0,0][1080,2340]",
                "  header [0,0][1080,330]",
                "   carrier_text [45,96][300,154] \"airtel\"",
                "   system_icons [640,96][1035,154]",
                "    statusIcons [640,96][886,154]",
                "     - [650,104][700,146] \"Screen is being shared\"",
                "     - [708,104][752,146] \"NFC on\"",
                "     - [760,104][806,146] \"VoLTE\"",
                "     mobile_combo [812,104][886,146] \"airtel 5G, 4 bars\"",
                "    battery [899,96][1021,154] \"Battery 100 percent.\"",
                "   clock [36,210][140,284] \"20:11\"",
                "   date [150,210][380,284] \"Wed, 30 Dec\"",
                "   settings_button [985,210][1050,284] \"Settings\"",
                "   power_button [1030,210][1072,284] \"Power off\"",
                "  quick_qs_panel [0,300][1080,470]",
                "   - [40,320][140,420] \"Wi-Fi, Off\"",
                "   - [220,320][320,420] \"Power saving, Off\"",
                "  brightness_slider [40,480][1040,560] \"Brightness 100%\"",
                "  notification_stack_scroller [0,560][1080,2340]",
                "   - [30,640][1050,760] \"Battery 100 percent. Fully charged\""};
        List<Item> roots = items(panel);
        check("a row down: the status bar's own search does not reach it", Finder.find(roots, 100, bar, wide) == null, Finder.find(roots, 100, bar, wide));
        Finder.Found f = Finder.findInPanel(roots, 100, bar, wide, reach, d);
        check("a row down: the panel's icon is found", f != null && "by name [899,96][1021,154] gaps 13 -1".equals(f.toString()) && f.panel, f);
        check("a row down: the buttons under it are not beside it", f != null && f.gapRight == -1, f);

        // the same panel when its battery has another name, or only says what it is
        panel[10] = "    batteryRemainingIcon [899,96][1021,154] \"Battery 100 percent.\"";
        f = Finder.findInPanel(items(panel), 100, bar, wide, reach, d);
        check("a row down: found by a similar name", f != null && "by a similar name [899,96][1021,154] gaps 13 -1".equals(f.toString()), f);
        panel[10] = "    - [899,96][1021,154] \"Battery 100 percent.\"";
        f = Finder.findInPanel(items(panel), 100, bar, wide, reach, d);
        check("a row down: found by what it says", f != null && "by description [899,96][1021,154] gaps 13 -1".equals(f.toString()), f);
        panel[10] = "    - [899,96][1021,154] \"Batterie 100 %\"";
        f = Finder.findInPanel(items(panel), 100, bar, wide, reach, d);
        check("a row down: found by its number in another language", f != null && "by the number [899,96][1021,154] gaps 13 -1".equals(f.toString()), f);

        // while the panel slides open, its rows are faded in: an icon that is not on show is no icon
        panel[10] = "    battery [899,96][1021,154] hidden \"Battery 100 percent.\"";
        check("a row down: a hidden icon is not taken", Finder.findInPanel(items(panel), 100, bar, wide, reach, d) == null, null);
        panel[10] = "    battery [899,96][1021,154] \"Battery 100 percent.\"";
        panel[4] = "   system_icons [640,96][1035,154] hidden";
        check("a row down: nor one in a hidden group", Finder.findInPanel(items(panel), 100, bar, wide, reach, d) == null, null);
    }

    // ---------- things in a panel that are not its battery icon ----------

    private static void whatIsNotTheBattery() {
        int bar = 83, wide = 1080;
        float d = 2.75f;
        int reach = Finder.reach(bar, d), widest = Finder.widest(d);
        // Android 11 with its quick settings open: only the network's name is in the top rows.
        List<Item> none = items(
                "- [0,0][1080,2280]",
                " quick_settings_container [0,0][1080,2280]",
                "  clock [44,28][130,84] \"4:10 PM\"",
                "  - [806,170][1036,226] \"T-Mobile\"",
                "  brightness_slider [44,290][1036,380] \"Display brightness\"",
                "  - [70,470][290,700] \"Battery Saver, Off\"",
                "  - [400,470][620,700] \"Wi-Fi, AndroidWifi 64%\"");
        check("a panel without a battery icon: nothing is found", Finder.findInPanel(none, 64, bar, wide, reach, d) == null, Finder.findInPanel(none, 64, bar, wide, reach, d));

        // A notification that talks about the battery, right under the top rows: far too wide for an icon.
        List<Item> talk = items(
                "- [0,0][1080,2280]",
                " notification_stack_scroller [0,0][1080,2280]",
                "  - [30,150][1050,290] \"Battery 64 percent. Charging slowly\"");
        check("a notification about the battery is not the icon", Finder.findInPanel(talk, 64, bar, wide, reach, d) == null, null);

        // An icon with a whole sentence beside it ("1 day, 3 hr left") is for reading.
        List<Item> sentence = items(
                "- [0,0][1080,2280]",
                " header [0,0][1080,300]",
                "  batteryRemainingIcon [690,170][1036,226] \"Battery 64 percent, about 1 day, 3 hr left\"");
        check("an icon with a sentence beside it is left alone", Finder.findInPanel(sentence, 64, bar, wide, reach, d) == null, null);
        check("(it is " + (1036 - 690) + " px wide, and " + widest + " is the most)", 1036 - 690 > widest, null);

        // Further down than the top rows, nothing counts: not a slider that happens to be at the same number.
        List<Item> low = items(
                "- [0,0][1080,2280]",
                " - [0,0][1080,2280]",
                "  - [900," + (reach + 60) + "][1000," + (reach + 110) + "] \"64%\"");
        check("under the top rows nothing counts", Finder.findInPanel(low, 64, bar, wide, reach, d) == null, null);

        // Something that lies over the icon and says what it is (the green camera sign).
        List<Item> covered = items(
                "- [0,0][1080,2280]",
                " header [0,0][1080,300]",
                "  privacy_chip [880,20][1040,80] \"Camera is in use\"",
                "  batteryRemainingIcon [936,22][1036,78] \"Battery 64 percent.\"");
        check("an icon with the camera sign on it is not taken", Finder.findInPanel(covered, 64, bar, wide, reach, d) == null, null);
    }

    // ---------- which of the system's windows is an open panel ----------

    private static Windows.Win<String> win(String name, int left, int top, int right, int bottom) {
        return new Windows.Win<>(left, top, right, bottom, name);
    }

    @SafeVarargs
    private static Windows<String> sorted(boolean locked, Windows.Win<String>... frontToBack) {
        List<Windows.Win<String>> wins = new ArrayList<>();
        for (Windows.Win<String> w : frontToBack) wins.add(w);
        return new Windows<>(wins, 128, 1080, 2400, locked);
    }

    /** A screen of 1080 x 2400 with a status bar of 128. A window without a name is not the status bar's own. */
    private static void whichWindowIsAPanel() {
        Windows.Win<String> bar = win("bar", 0, 0, 1080, 128), keys = win(null, 0, 2274, 1080, 2400), panel = win("panel", 0, 0, 1080, 2400);
        Finder.Found icon = found(936, 252, 1038, 315), inBarRow = found(925, 32, 1027, 95);

        Windows<String> w = sorted(false, bar, keys);
        check("home screen: a status bar, no panel", !w.tallSeen && w.barSeen && w.roots.equals(List.of("bar")) && w.bars.equals(List.of("bar")) && w.panels.isEmpty() && !w.overlaid(icon), w.roots);

        // An open panel covers the status bar, and Android leaves a covered window out of its list.
        w = sorted(false, keys, panel);
        check("panel open: it is the tall window in front", w.tallSeen && !w.tallForeign && !w.barSeen && w.panels.equals(List.of("panel")) && w.bars.isEmpty() && w.roots.equals(List.of("panel")), w.panels);
        check("panel open: the navigation bar does not lie over its icon", !w.overlaid(icon) && !w.overlaid(inBarRow), null);

        // The lock screen is a tall window too, with the status bar in it.
        w = sorted(true, panel);
        check("lock screen: no panel, and its window is searched like a bar", !w.tallSeen && w.panels.isEmpty() && w.bars.equals(List.of("panel")) && w.roots.equals(List.of("panel")), w.bars);

        // A notification that pops up is in the panel's window, which is then only as big as the notification.
        w = sorted(false, win("panel", 0, 0, 1080, 380), bar, keys);
        check("a notification popping up: no panel", !w.tallSeen && w.barSeen && w.roots.equals(List.of("panel", "bar")) && w.bars.equals(List.of("panel", "bar")), w.roots);

        // A menu or a dialog in front of the panel darkens it.
        w = sorted(false, win(null, 90, 800, 990, 1700), keys, panel);
        check("a dialog in front of the panel: its icon is not on show", w.tallSeen && w.panels.equals(List.of("panel")) && w.overlaid(icon), null);
        // A small slider does not, unless it lies on the icon itself.
        w = sorted(false, win(null, 900, 280, 1060, 900), keys, panel);
        check("a slider on the panel's icon: not on show either", w.overlaid(icon) && !w.overlaid(found(100, 252, 200, 315)) && !w.overlaid(inBarRow), null);

        // What is behind the panel does not lie over it, wherever it is.
        w = sorted(false, panel, win(null, 90, 200, 990, 1700), win(null, 0, 0, 1080, 400));
        check("windows behind the panel do not hide its icon", w.tallSeen && !w.overlaid(icon) && !w.overlaid(inBarRow), null);

        // The power menu, where it belongs to another part of the system.
        w = sorted(false, win(null, 0, 0, 1080, 2400), bar);
        check("a tall window of another part of the system: nothing to look at", w.tallSeen && w.tallForeign && w.panels.isEmpty(), null);
        // ... but behind the status bar, such a window is none of our business.
        w = sorted(false, bar, win(null, 0, 0, 1080, 2400));
        check("the same behind the status bar: ignored", !w.tallSeen && !w.tallForeign && w.bars.equals(List.of("bar")), null);

        // A phone that keeps a tall window of the status bar's own there all the time: the bar is still
        // listed with it, and so its icon is found there (see HeroService.find).
        w = sorted(false, panel, bar, keys);
        check("a tall window that is always there: the bar's own window is known", w.tallSeen && w.barSeen && w.bars.equals(List.of("bar")) && w.panels.equals(List.of("panel")) && w.roots.equals(List.of("panel", "bar")), w.bars);

        // The status bar's window in front of an open panel is see-through where its icons are away:
        // it does not lie over a panel's icon that reaches a few pixels into its strip.
        w = sorted(false, bar, panel, keys);
        check("a status bar in front of the panel does not hide the panel's icon", w.tallSeen && !w.overlaid(found(925, 110, 1027, 170)) && !w.overlaid(inBarRow), null);

        // On its side, the navigation bar stands upright at the edge: narrow, so not a window at the top.
        List<Windows.Win<String>> lying = new ArrayList<>();
        lying.add(win(null, 2274, 0, 2400, 1080));
        lying.add(win("panel", 0, 0, 2400, 1080));
        Windows<String> side = new Windows<>(lying, 128, 2400, 1080, false);
        check("on its side: the upright navigation bar is no panel and hides nothing", side.tallSeen && side.panels.equals(List.of("panel")) && !side.overlaid(found(2000, 30, 2100, 90)), side.panels);
        check("what is at the top", Windows.atTop(0, 0, 1080, 128, 1080) && Windows.atTop(0, 128, 1080, 128, 1080) && !Windows.atTop(0, 129, 1080, 128, 1080) && !Windows.atTop(700, 0, 1080, 128, 1080), null);
    }

    // ---------- where the hero's window goes for a panel's icon ----------

    private static void whereTheWindowGoes() {
        float d = 2.8125f;
        Fit.Surroundings bar = new Fit.Surroundings(), row = new Fit.Surroundings();
        for (Fit.Surroundings s : new Fit.Surroundings[] {bar, row}) {
            s.screenWidth = 1080 / d;
            s.bar = 101 / d;
            s.gapLeft = 13 / d;
            s.gapRight = -1;
        }
        // The icon [899,96][1021,154] of the panel above: its middle is 125 px down, the bar is 101 px high.
        float x = 899 / d, y = 96 / d, w = 122 / d, h = 58 / d, middle = 125 / d;
        row.down = Fit.stripTop(middle, row.bar);
        check("the strip has the icon in its middle", Math.abs(row.down + row.bar / 2 - middle) < 0.01f, row.down);
        for (String look : new String[] {Fit.SIDEKICK, Fit.PEEK, Fit.HALO, Fit.HEALTH}) {
            Fit there = Fit.plan(x, y - row.down, w, h, row, look, 100, 0, 0);
            // the same icon, if it were in the status bar, in the middle of it
            Fit here = Fit.plan(x, y - row.down, w, h, bar, look, 100, 0, 0);
            // (in the bar, the window ends at the top of the screen; in a row of its own it has the 2 dp of air above, too)
            boolean alike = there.x == here.x && there.y == here.y && there.w == here.w && there.h == here.h && there.look.equals(here.look)
                    && there.left == here.left && there.right == here.right && there.winX == here.winX && there.winW == here.winW
                    && here.winY == 0 && there.winY == -2 && Math.abs(there.winY + there.winH - here.winH) < 0.01f;
            check(look + ": drawn in the panel's row as in the status bar", alike && there.down == row.down && here.down == 0 && !there.same(here), there.winY + " " + there.winH + " / " + here.winY + " " + here.winH);
            float top = (there.winY + there.down) * d, bottom = top + there.winH * d;
            check(look + ": the window is over the icon, one row down", top <= 125 - 7.2f * d && bottom >= 125 + 7.2f * d && there.winX * d <= 899 && (there.winX + there.winW) * d >= 1021 && top > 40, top + " to " + bottom);
        }
        // An icon in the status bar's own row (Google's panels at first) is treated like the status bar's.
        check("an icon in the bar's own row needs no strip", Fit.stripTop(64 / 2.625f, 128 / 2.625f) == 0, Fit.stripTop(64 / 2.625f, 128 / 2.625f));
        // The same picture one row further down is not the same thing to show: the window has to move.
        Fit.Surroundings lower = new Fit.Surroundings();
        lower.screenWidth = row.screenWidth;
        lower.bar = row.bar;
        lower.gapLeft = row.gapLeft;
        lower.gapRight = row.gapRight;
        lower.down = row.down + 40;
        Fit one = Fit.plan(x, y - row.down, w, h, row, Fit.HALO, 100, 0, 0), two = Fit.plan(x, y - row.down, w, h, lower, Fit.HALO, 100, 0, 0);
        check("the same picture in another row is another fit", one.winY == two.winY && one.winH == two.winH && two.down == one.down + 40 && !one.same(two) && one.same(Fit.plan(x, y - row.down, w, h, row, Fit.HALO, 100, 0, 0)), one.down + " " + two.down);
        // Made bigger or moved up by its owner, the hero may leave the strip, but not the screen.
        Fit big = Fit.plan(x, y - row.down, w, h, row, Fit.PEEK, 160, 0, -6);
        check("a bigger hero may reach above its strip", big.winY < 0 && big.winY + big.down >= 0, big.winY + " " + big.down);
    }

    private static void smallThings() {
        // The quick way: the icon itself is asked again where it is, and whether it is still on show.
        Item icon = items("battery [899,96][1021,154] \"Battery 100 percent.\"").get(0), gone = items("battery [899,96][1021,154] hidden \"Battery 100 percent.\"").get(0);
        int far = Finder.reach(101, 2.8125f);
        check("asked again: on show in the panel's rows", Finder.inPanel(icon, 101, 1080, far, 2.8125f) && !Finder.inBar(icon, 101, 1080), null);
        check("asked again: no longer on show", !Finder.inPanel(gone, 101, 1080, far, 2.8125f), null);
        Item sentence = items("battery [700,96][1021,154] \"Battery 100 percent, 1 day left\"").get(0);
        check("asked again: grown too wide for an icon", !Finder.inPanel(sentence, 101, 1080, far, 2.8125f), null);
        Finder.Found first = Finder.findInPanel(items("- [0,0][1080,2340]", " battery [899,96][1021,154] \"Battery 100 percent.\""), 100, 101, 1080, far, 2.8125f);
        check("asked again: it is still the panel's icon", first != null && first.panel && first.movedTo(icon).panel && first.movedTo(icon).exact && !new Finder.Found().movedTo(icon).panel, first);

        Finder.Found a = found(899, 96, 1021, 154), wider = found(870, 96, 1021, 154), lower = found(899, 110, 1021, 168), other = found(899, 96, 1022, 155);
        check("a pixel off is the same place", a.at(other) && !a.at(wider) && !a.at(lower), null);
        check("another digit makes it wider at its left end only", wider.grewAt(a, 2.8125f) && a.grewAt(wider, 2.8125f) && !lower.grewAt(a, 2.8125f) && !found(700, 96, 1021, 154).grewAt(a, 2.8125f), null);
        check("a window over the icon touches it", a.touches(1000, 0, 1080, 100) && a.touches(0, 0, 1080, 2340) && !a.touches(0, 2200, 1080, 2340) && !a.touches(1021, 96, 1080, 154), null);
        check("how far down a panel's icon can be", Finder.reach(128, 2.625f) == 333 && Finder.reach(83, 2.75f) == 259 && Finder.reach(63, 2.625f) == 231 && Finder.reach(101, 2.8125f) == 281, Finder.reach(101, 2.8125f));
    }

    // ---------- helpers ----------

    private static Finder.Found found(int l, int t, int r, int b) {
        Finder.Found f = new Finder.Found();
        f.left = l;
        f.top = t;
        f.right = r;
        f.bottom = b;
        return f;
    }

    private static void check(String name, boolean ok, Object got) {
        if (ok) passed++;
        else failed++;
        System.out.println((ok ? "PASS  " : "FAIL  ") + name + (ok || got == null ? "" : "\n        got: " + got));
    }

    /** One item as the details write it. */
    private static final class Item implements Finder.Node {
        String name, description;
        boolean visible = true;
        int left, top, right, bottom;
        final List<Item> children = new ArrayList<>();

        @Override
        public String name() {
            return name;
        }

        @Override
        public String description() {
            return description;
        }

        @Override
        public boolean visible() {
            return visible;
        }

        @Override
        public int left() {
            return left;
        }

        @Override
        public int top() {
            return top;
        }

        @Override
        public int right() {
            return right;
        }

        @Override
        public int bottom() {
            return bottom;
        }

        @Override
        public int count() {
            return children.size();
        }

        @Override
        public Finder.Node child(int i) {
            return children.get(i);
        }
    }

    /** Reads a list of items. Returns those that are not inside another one: the windows. */
    private static List<Item> items(String... lines) {
        List<Item> roots = new ArrayList<>(), open = new ArrayList<>();
        for (String line : lines) {
            int depth = 0;
            while (line.charAt(depth) == ' ') depth++;
            String rest = line.substring(depth);
            Item item = new Item();
            int box = rest.indexOf(" [");
            String name = rest.substring(0, box);
            item.name = name.equals("-") ? null : "com.android.systemui:id/" + name;
            int end = rest.indexOf(']', rest.indexOf("][")  + 2);
            String[] n = rest.substring(box + 2, end).replace("][", ",").split(",");
            item.left = Integer.parseInt(n[0]);
            item.top = Integer.parseInt(n[1]);
            item.right = Integer.parseInt(n[2]);
            item.bottom = Integer.parseInt(n[3]);
            String tail = rest.substring(end + 1);
            if (tail.startsWith(" hidden")) {
                item.visible = false;
                tail = tail.substring(7);
            }
            if (tail.startsWith(" \"")) item.description = tail.substring(2, tail.length() - 1);
            while (open.size() > depth) open.remove(open.size() - 1);
            if (depth == 0) roots.add(item);
            else open.get(depth - 1).children.add(item);
            open.add(item);
        }
        return roots;
    }

    private FinderTest() {
    }
}
