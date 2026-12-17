// 启动参数：intent extra dsctest=（只给不戴测试用）、dscmode=field（实地模式）；从「实地」入口（activity-alias FieldEntry）启动也算 field。
using UnityEngine;

public static class DscLaunch
{
    static bool got; static string test, mode, comp;
    public static string Test { get { Load(); return test; } }
    public static string Mode { get { Load(); return mode; } }

    public static void Load(bool force = false)
    {
        if (got && !force) return;
        got = true; test = mode = comp = null;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                var it = act.Call<AndroidJavaObject>("getIntent");
                if (it != null)
                {
                    test = it.Call<string>("getStringExtra", "dsctest");
                    mode = it.Call<string>("getStringExtra", "dscmode");
                    var cn = it.Call<AndroidJavaObject>("getComponent");
                    if (cn != null) comp = cn.Call<string>("getClassName");
                }
            }
        }
        catch (System.Exception e) { Debug.Log("DSC_LAUNCH err " + e.Message); }
#else
        foreach (var a in System.Environment.GetCommandLineArgs())
        {
            if (a.StartsWith("-dsctest=")) test = a.Substring(9);
            if (a.StartsWith("-dscmode=")) mode = a.Substring(9);
        }
#endif
        if (mode == null && comp != null && comp.EndsWith("FieldEntry")) mode = "field";
        if (!force || test != null || mode != null) Debug.Log("DSC_LAUNCH test=" + test + " mode=" + mode + " comp=" + comp);
    }
}
