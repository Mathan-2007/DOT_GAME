package com.dotboard;

import android.content.Context;
import android.os.Build;
import android.os.VibrationEffect;
import android.os.Vibrator;

/** One-shot vibration for game feedback. Called from C# (Haptics.cs). Min API 26. */
public final class DotHaptics {
    private DotHaptics() {}

    public static void pulse(Context ctx, int ms, int amplitude) {
        Vibrator v = (Vibrator) ctx.getSystemService(Context.VIBRATOR_SERVICE);
        if (v == null || !v.hasVibrator()) return;
        int amp = Math.max(1, Math.min(255, amplitude));
        if (Build.VERSION.SDK_INT >= 26) v.vibrate(VibrationEffect.createOneShot(ms, amp));
    }
}
