// 不到现场的模拟验证入口 + 安卓脚本编译检查（不打 APK）。
// 菜单：DSC/实地/模拟验证（假现场）  DSC/实地/安卓编译检查
// 批处理：-executeMethod FieldSimMenu.Batch [-dscfieldsimout=<目录>]   （跑完由 FieldSimRunner 退出编辑器）
//         -executeMethod FieldSimMenu.BatchPost [-dscfieldsimout=<目录>]（用模拟出的 S2 存档做一次导入预演 + 安卓编译检查）
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FieldSimMenu
{
    public const string DefaultOut = "C:/3DProjects/DengShichang/虚实场景落地/现场定位模拟_20261210";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";

    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }

    [MenuItem("DSC/实地/模拟验证（假现场）")]
    static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("先退出 Play"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Start(DefaultOut);
    }

    static void Start(string outDir)
    {
        Directory.CreateDirectory(outDir);
        SessionState.SetString(FieldSimRunner.Key, outDir);
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
        Debug.Log("DSC_SIM start → " + outDir);
    }

    public static void Batch() => Start(Arg("-dscfieldsimout=") ?? DefaultOut);

    public static void BatchPost()
    {
        var outDir = Arg("-dscfieldsimout=") ?? DefaultOut;
        int bad = 0;
        var js = Path.Combine(outDir, "S2_field_layout.json");
        if (File.Exists(js)) { if (FieldLayoutImport.Run(js, false, true, Path.Combine(outDir, "导入预演_S2")) == null) bad++; }
        else { Debug.LogError("DSC_SIM 没有 " + js); bad++; }
        if (!CompileAndroid()) bad++;
        EditorApplication.Exit(bad);
    }

    [MenuItem("DSC/实地/安卓编译检查")]
    static void MenuCompile() { EditorUtility.DisplayDialog("安卓编译检查", CompileAndroid() ? "通过" : "失败，看 Console", "好"); }

    public static bool CompileAndroid()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "dsc_android_compile");
        var r = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings { target = BuildTarget.Android, group = BuildTargetGroup.Android }, tmp);
        bool ok = r.assemblies != null && r.assemblies.Contains("Assembly-CSharp.dll");
        Debug.Log("DSC_COMPILE android ok=" + ok + " assemblies=" + (r.assemblies == null ? 0 : r.assemblies.Count));
        try { Directory.Delete(tmp, true); } catch (Exception) { }
        return ok;
    }
}
