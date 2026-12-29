package io.github.dhriti007.voltlings;

import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.os.BatteryManager;

/** One reading of the phone's battery. */
final class Battery {
    int percent = 100;
    /** Connected to power, whether or not the charge is going up. */
    boolean plugged;
    boolean charging;

    /** The state right now. */
    static Battery now(Context c) {
        return read(c.registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED)));
    }

    /** Reads Android's "battery changed" message. */
    static Battery read(Intent i) {
        Battery b = new Battery();
        if (i == null) return b;
        int level = i.getIntExtra(BatteryManager.EXTRA_LEVEL, -1), scale = i.getIntExtra(BatteryManager.EXTRA_SCALE, 100);
        b.plugged = i.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0;
        b.charging = b.plugged && i.getIntExtra(BatteryManager.EXTRA_STATUS, 0) != BatteryManager.BATTERY_STATUS_DISCHARGING;
        if (level >= 0 && scale > 0) b.percent = Math.max(0, Math.min(100, Math.round(level * 100f / scale)));
        return b;
    }
}
