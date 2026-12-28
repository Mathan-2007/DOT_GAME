package com.dotboard;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;

import com.unity3d.player.UnityPlayer;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/**
 * In-app update: downloads the new APK into the app's cache and opens Android's installer,
 * which installs it over this app (same signing key: account, coins and settings stay).
 * Progress goes back to Unity: unityObject.unityMethod("p:0.42" | "ok" | "fail:reason").
 * Called from C# (AppUpdater.cs).
 */
public final class DotUpdater {
    private static volatile boolean busy;

    private DotUpdater() {}

    static File apkFile(android.content.Context c) {
        File dir = new File(c.getCacheDir(), "update");
        //noinspection ResultOfMethodCallIgnored
        dir.mkdirs();
        return new File(dir, "DotBoard.apk");
    }

    public static void install(final Activity activity, final String url, final String unityObject, final String unityMethod) {
        if (busy) return;
        busy = true;
        new Thread(() -> {
            try {
                File out = apkFile(activity);
                File part = new File(out.getPath() + ".part");
                HttpURLConnection con = open(url);
                long total = con.getContentLengthLong(), got = 0;
                long lastSent = 0;
                try (InputStream in = con.getInputStream(); OutputStream os = new FileOutputStream(part)) {
                    byte[] buf = new byte[64 * 1024];
                    for (int n; (n = in.read(buf)) > 0; ) {
                        os.write(buf, 0, n);
                        got += n;
                        long now = System.currentTimeMillis();
                        if (total > 0 && now - lastSent > 250) { lastSent = now; send(unityObject, unityMethod, "p:" + (got / (float) total)); }
                    }
                } finally { con.disconnect(); }
                if (total > 0 && got != total) throw new Exception("short download");
                //noinspection ResultOfMethodCallIgnored
                out.delete();
                if (!part.renameTo(out)) throw new Exception("rename");
                send(unityObject, unityMethod, "ok");
                openInstaller(activity);
            } catch (Throwable e) {
                send(unityObject, unityMethod, "fail:" + e.getClass().getSimpleName());
            } finally {
                busy = false;
            }
        }, "dot-update").start();
    }

    /** Opens Android's installer for the downloaded APK (again, if the customer backed out). */
    public static void openInstaller(final Activity activity) {
        activity.runOnUiThread(() -> {
            if (!apkFile(activity).exists()) return;
            Uri uri = Uri.parse("content://" + activity.getPackageName() + DotApkProvider.SUFFIX + "/DotBoard.apk");
            Intent i = new Intent(Intent.ACTION_VIEW);
            i.setDataAndType(uri, "application/vnd.android.package-archive");
            i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
            activity.startActivity(i);
        });
    }

    /** Frees the space of an update that is already installed (called when the app is up to date). */
    public static void cleanup(android.content.Context c) {
        if (busy) return;
        File f = apkFile(c);
        //noinspection ResultOfMethodCallIgnored
        f.delete();
        //noinspection ResultOfMethodCallIgnored
        new File(f.getPath() + ".part").delete();
    }

    /** Follows redirects across hosts (Render -> GitHub -> GitHub's file host), https only. */
    private static HttpURLConnection open(String url) throws Exception {
        for (int hop = 0; hop < 6; hop++) {
            HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
            c.setInstanceFollowRedirects(false);
            c.setConnectTimeout(20000);
            c.setReadTimeout(30000);
            int code = c.getResponseCode();
            if (code >= 300 && code < 400) {
                String next = c.getHeaderField("Location");
                c.disconnect();
                if (next == null) throw new Exception("redirect");
                url = new URL(new URL(url), next).toString();
                continue;
            }
            if (code != 200) { c.disconnect(); throw new Exception("http " + code); }
            return c;
        }
        throw new Exception("too many redirects");
    }

    private static void send(String obj, String method, String msg) {
        if (obj != null) UnityPlayer.UnitySendMessage(obj, method, msg);
    }
}
