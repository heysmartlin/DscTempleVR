package com.unity3d.player;

import android.content.Context;
import android.media.MediaPlayer;
import android.util.Log;

// v24b：背景音乐（RPG - Misty Mountains by Hitctrl, CC BY 3.0, opengameart.org）
// 在 Android 层循环播放，随 Activity 暂停/恢复，音量压低以免盖过人物配音。
final class DscBgm {
    private static final String TAG = "DSC_BGM";
    private static final float VOL = 0.2f;
    private static MediaPlayer mp;

    static void start(Context c) {
        try {
            if (mp == null) {
                int id = c.getResources().getIdentifier("dsc_bgm", "raw", c.getPackageName());
                if (id == 0) { Log.w(TAG, "dsc_bgm resource missing"); return; }
                mp = MediaPlayer.create(c.getApplicationContext(), id);
                if (mp == null) { Log.w(TAG, "MediaPlayer.create failed"); return; }
                mp.setLooping(true);
                mp.setVolume(VOL, VOL);
            }
            if (!mp.isPlaying()) { mp.start(); Log.i(TAG, "play"); }
        } catch (Exception e) { Log.w(TAG, "start failed", e); }
    }

    static void pause() {
        try { if (mp != null && mp.isPlaying()) { mp.pause(); Log.i(TAG, "pause"); } }
        catch (Exception e) { Log.w(TAG, "pause failed", e); }
    }

    static void release() {
        try { if (mp != null) { mp.release(); mp = null; } }
        catch (Exception e) { Log.w(TAG, "release failed", e); }
    }
}
