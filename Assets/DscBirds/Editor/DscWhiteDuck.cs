// 12-16 用户：白鸭跟灰鸭走，绑骨同灰鸭。
// 白鸭模型 Assets/DscBirds/Models/duck_white_rigged.glb（bl_fold_low + bl_fold_rig 同灰鸭流程：合拢翅膀片 + 下喙 jaw 骨）。
// 放法：Temple_摆放_1213 里「正门鸡鸭群」实例下、灰鸭旁边加一只「白鸭」（场景里的加物体，不改预制体，unitylatest 不受影响）；
// BirdBrain.mother = 灰鸭 → 离灰鸭 1 米以上就跟到它身后；不自己跟人（灰鸭跟人，白鸭跟灰鸭）。
// DscAnimalsInstall 重放鸡鸭群时会调 Add，所以摆放场景重生成后再跑一次 DscAnimalsInstall 也会带上白鸭。
//   单独跑：-executeMethod DscWhiteDuck.Batch [-wduckout=日志目录]
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Dsc.Birds;

public static class DscWhiteDuck
{
    const string FitScene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    public const string ModelPath = "Assets/DscBirds/Models/duck_white_rigged.glb";
    public const string Name = "白鸭";
    static string outDir = "C:/dsc_work/duckw1216/unity";
    static void Log(string s) { Debug.Log("WDUCK " + s); try { Directory.CreateDirectory(outDir); File.AppendAllText(outDir + "/wduck_log.txt", DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); } catch { } }

    public static void Batch()
    {
        foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("-wduckout=")) outDir = a.Substring(10);
        try
        {
            var sc = EditorSceneManager.OpenScene(FitScene, OpenSceneMode.Single);
            var flock = sc.GetRootGameObjects().FirstOrDefault(g => g.name == "正门鸡鸭群");
            if (!flock) throw new Exception("摆放场景里没有 正门鸡鸭群（先跑 DscAnimalsInstall）");
            Add(flock);
            EditorSceneManager.SaveScene(sc);
            Log("DONE"); EditorApplication.Exit(0);
        }
        catch (Exception e) { Log("ERR " + e); EditorApplication.Exit(1); }
    }

    public static BirdBrain Add(GameObject flock)
    {
        foreach (var old in flock.GetComponentsInChildren<Transform>(true).Where(t => t && t.name == Name).Select(t => t.gameObject).ToArray())
        { UnityEngine.Object.DestroyImmediate(old); Log("删旧白鸭"); }
        var gray = flock.GetComponentsInChildren<BirdBrain>(true).FirstOrDefault(b => b.kind == BirdKind.Duck);
        if (!gray) throw new Exception("正门鸡鸭群里没有灰鸭");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (!model) throw new Exception("没有白鸭模型 " + ModelPath);
        var sp = flock.GetComponent<BirdSpawnPoint>();
        var no = sp ? sp.AllNoGo() : new BoxCollider[0];

        // 站位：灰鸭旁边 0.6 米左右，不进禁入盒、在活动范围内
        Vector3 g = gray.transform.position, best = g + flock.transform.right * 0.6f; float bestScore = -1f;
        for (int i = 0; i < 16; i++)
        {
            float a = i * 22.5f; Vector3 p = g + Quaternion.Euler(0, a, 0) * flock.transform.right * 0.6f;
            float clear = 9f;
            foreach (var b in no) { if (!b) continue; var cb = b.bounds; var q = new Vector3(p.x, cb.center.y, p.z); clear = Mathf.Min(clear, Mathf.Sqrt(cb.SqrDistance(q))); }
            bool inArea = !sp || !sp.area || sp.area.bounds.Contains(new Vector3(p.x, sp.area.bounds.center.y, p.z));
            float score = inArea ? clear : -1f;
            if (score > bestScore) { bestScore = score; best = p; }
        }
        Log("灰鸭 " + g.ToString("F2") + " 白鸭站位 " + best.ToString("F2") + " 离禁入盒 " + bestScore.ToString("F2") + " m");

        var go = new GameObject(Name);
        go.transform.SetParent(gray.transform.parent, false);
        go.transform.SetPositionAndRotation(best, gray.transform.rotation);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
        inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;

        var grig = gray.GetComponent<BirdRig>();
        var rig = go.AddComponent<BirdRig>(); if (grig) EditorUtility.CopySerialized(grig, rig);
        var src = go.AddComponent<AudioSource>(); if (gray.voice) EditorUtility.CopySerialized(gray.voice, src);
        var brain = go.AddComponent<BirdBrain>();
        EditorUtility.CopySerialized(gray, brain);                 // 活动范围 / 禁入区 / 拴原位 / 叫声 都跟灰鸭一样
        brain.kind = BirdKind.Duck; brain.voice = src; brain.mother = gray; brain.mateFollowDist = 1.0f;
        brain.ApplyProfile(BirdProfile.Preset(BirdKind.Duck));     // 编辑态 AddComponent 不跑 Awake：补一次（含身高缩放）
        EditorUtility.SetDirty(go);
        int tris = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Sum(r => r.sharedMesh ? r.sharedMesh.triangles.Length / 3 : 0);
        Log("白鸭放好 缩放 " + go.transform.localScale.x.ToString("F3") + "（灰鸭 " + gray.transform.localScale.x.ToString("F3") + "） 面数 " + tris
            + " mother=" + brain.mother.name + " 叫声 " + (brain.calls != null ? brain.calls.Length : 0) + " rigOk=" + rig.Ok);
        return brain;
    }
}
