package com.dotboard;

import android.app.Activity;
import android.app.Dialog;
import android.graphics.Color;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.webkit.WebChromeClient;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Full-screen admin panel inside the app, with a "Back to game" bar. Called from C# (AdminPanel.cs). */
public final class DotWebView {
    private static Dialog dialog;

    private DotWebView() {}

    public static void open(final Activity activity, final String url, final String backLabel) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                close();
                final Dialog d = new Dialog(activity, android.R.style.Theme_Black_NoTitleBar);
                d.requestWindowFeature(Window.FEATURE_NO_TITLE);

                LinearLayout root = new LinearLayout(activity);
                root.setOrientation(LinearLayout.VERTICAL);
                root.setBackgroundColor(Color.rgb(0xF6, 0xF1, 0xE7));

                float dp = activity.getResources().getDisplayMetrics().density;
                TextView bar = new TextView(activity);
                bar.setText("\u2190  " + backLabel);
                bar.setTextColor(Color.WHITE);
                bar.setTextSize(16);
                bar.setGravity(Gravity.CENTER_VERTICAL);
                bar.setPadding((int) (16 * dp), 0, (int) (16 * dp), 0);
                bar.setBackgroundColor(Color.rgb(0x17, 0x1E, 0x27));
                bar.setOnClickListener(v -> d.dismiss());
                root.addView(bar, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, (int) (52 * dp)));

                final WebView web = new WebView(activity);
                WebSettings s = web.getSettings();
                s.setJavaScriptEnabled(true);
                s.setDomStorageEnabled(true);
                s.setMediaPlaybackRequiresUserGesture(true);
                s.setAllowFileAccess(false);
                web.setWebViewClient(new WebViewClient());     // keep links inside the panel
                web.setWebChromeClient(new WebChromeClient()); // window.confirm / alert dialogs
                root.addView(web, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f));

                d.setContentView(root);
                d.setOnKeyListener((dlg, code, ev) -> {
                    if (code != KeyEvent.KEYCODE_BACK || ev.getAction() != KeyEvent.ACTION_UP) return code == KeyEvent.KEYCODE_BACK;
                    if (web.canGoBack()) web.goBack(); else d.dismiss();
                    return true;
                });
                d.setOnDismissListener(dlg -> { web.destroy(); if (dialog == d) dialog = null; });
                Window w = d.getWindow();
                if (w != null) {
                    w.setLayout(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT);
                    w.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
                }
                web.loadUrl(url);
                dialog = d;
                d.show();
            }
        });
    }

    public static boolean isOpen() { return dialog != null && dialog.isShowing(); }

    public static void close() {
        if (dialog != null) { Dialog d = dialog; dialog = null; d.dismiss(); }
    }
}
