package com.aooffline;

import android.app.Activity;
import android.content.SharedPreferences;
import android.util.Log;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.InputStreamReader;

/**
 * Runtime URL rewriter & no-root PlayerPrefs reset helper injected into
 * Atelier Online JP v3.15.3 (jp.nhnpa.SJAO) classes.dex.
 *
 * Compatible with Android 6.0 through Android 15 (minSdk=23, ARM64 & ARMv7).
 */
public final class AoUrlRewriter {
    private static final String TAG = "AO-PATCH";
    private static final String DEFAULT_ORIGIN = "http://127.0.0.1:18180";
    private static final String CONFIG_FILE_NAME = "ao_server_url.txt";
    private static final String RESET_MARKER_NAME = ".reset_prefs";
    private static final String PREFS_NAME = "jp.nhnpa.SJAO.v2.playerprefs";
    private static final long ORIGIN_CACHE_MS = 3000L;

    private static volatile File sExtFilesDir;
    private static volatile String sCachedOrigin = DEFAULT_ORIGIN;
    private static volatile long sOriginLoadedMs = 0L;

    private static final String[] API_HOSTS = new String[] {
        "gameapi.atelier-online.jp",
        "alpha-ao.hangame.co.jp",
        "dev-ao.hangame.co.jp",
        "dev-ao-plan.nhn-playart.com",
        "aoforest.work"
    };

    private static final String ASSET_HOST = "asset.atelier-online.jp";

    private AoUrlRewriter() {
    }

    public static void init(Activity activity) {
        if (activity == null) {
            return;
        }
        try {
            File dir = activity.getExternalFilesDir(null);
            if (dir == null) {
                dir = new File("/sdcard/Android/data/" + activity.getPackageName() + "/files");
            }
            sExtFilesDir = dir;

            File marker = new File(dir, RESET_MARKER_NAME);
            if (marker.exists()) {
                try {
                    SharedPreferences prefs = activity.getSharedPreferences(PREFS_NAME, 0);
                    prefs.edit().clear().commit();
                    Log.i(TAG, "Cleared " + PREFS_NAME + " via " + RESET_MARKER_NAME + " (no-root)");
                } catch (Throwable t) {
                    Log.w(TAG, "Failed clearing prefs: " + t.getMessage());
                }
                try {
                    marker.delete();
                } catch (Throwable ignored) {
                }
            }

            sOriginLoadedMs = 0L;
            String origin = getOrigin();
            Log.i(TAG, "Initialized AoUrlRewriter origin=" + origin + " dir=" + dir.getAbsolutePath());
        } catch (Throwable t) {
            Log.w(TAG, "init error: " + t.getMessage());
        }
    }

    public static String getOrigin() {
        long now = System.currentTimeMillis();
        String cached = sCachedOrigin;
        if (now - sOriginLoadedMs < ORIGIN_CACHE_MS && cached != null && cached.length() > 0) {
            return cached;
        }

        String origin = DEFAULT_ORIGIN;
        try {
            File dir = sExtFilesDir;
            if (dir == null) {
                dir = new File("/sdcard/Android/data/jp.nhnpa.SJAO/files");
            }
            File cfg = new File(dir, CONFIG_FILE_NAME);
            if (cfg.exists() && cfg.isFile()) {
                BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(cfg), "UTF-8"));
                try {
                    String line;
                    while ((line = br.readLine()) != null) {
                        String trimmed = line.trim();
                        while (trimmed.length() > 0 && trimmed.charAt(0) == '\uFEFF') {
                            trimmed = trimmed.substring(1).trim();
                        }
                        if (trimmed.length() == 0 || trimmed.startsWith("#")) {
                            continue;
                        }
                        String low = trimmed.toLowerCase(java.util.Locale.ROOT);
                        int schemeLen = low.startsWith("https://") ? 8 : (low.startsWith("http://") ? 7 : 0);
                        if (schemeLen > 0) {
                            String scheme = schemeLen == 8 ? "https://" : "http://";
                            String rest = trimmed.substring(schemeLen);
                            while (rest.endsWith("/")) {
                                rest = rest.substring(0, rest.length() - 1);
                            }
                            if (rest.length() > 0 && !rest.startsWith("/") && rest.indexOf(' ') < 0 && rest.indexOf('\t') < 0) {
                                origin = scheme + rest;
                                break;
                            }
                        }
                    }
                } finally {
                    br.close();
                }
            }
        } catch (Throwable ignored) {
        }

        sCachedOrigin = origin;
        sOriginLoadedMs = now;
        return origin;
    }

    public static String rewrite(String orig) {
        if (orig == null || orig.length() < 10) {
            return orig;
        }

        int schemeEnd;
        if (orig.startsWith("https://") || orig.startsWith("HTTPS://")) {
            schemeEnd = 8;
        } else if (orig.startsWith("http://") || orig.startsWith("HTTP://")) {
            schemeEnd = 7;
        } else {
            return orig;
        }

        int pathStart = orig.indexOf('/', schemeEnd);
        if (pathStart < 0) {
            return orig;
        }

        String host = orig.substring(schemeEnd, pathStart).toLowerCase();
        String path = orig.substring(pathStart);

        // Strip optional port if any
        int colonIdx = host.indexOf(':');
        if (colonIdx > 0) {
            host = host.substring(0, colonIdx);
        }

        for (int i = 0; i < API_HOSTS.length; i++) {
            if (host.equals(API_HOSTS[i])) {
                String rewritten = getOrigin() + path;
                Log.i(TAG, "REDIRECT " + orig + " -> " + rewritten);
                return rewritten;
            }
        }

        if (host.equals(ASSET_HOST)) {
            String rewritten;
            if (path.startsWith("/webview/")) {
                rewritten = getOrigin() + path;
            } else {
                rewritten = getOrigin() + "/assets" + path;
            }
            Log.i(TAG, "REDIRECT " + orig + " -> " + rewritten);
            return rewritten;
        }

        return orig;
    }
}
