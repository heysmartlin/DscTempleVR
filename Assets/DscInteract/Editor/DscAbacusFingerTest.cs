// 世昌拨珠测试（12-16）：新建测试场景（算盘 P03 + 世昌14 C01 + 柜台），按口诀连加 3,4,2,6,8,9,7，
// 编辑器逐帧步进、两个机位逐帧出图，记口诀时刻（离线混音）和指尖误差。批处理入口 DscAbacusFingerTest.Batch
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Interact;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DscAbacusFingerTest
{
    const string W = @"C:\dsc_work\abacus_hand";
    const string R = "Assets/DscInteract/";
    static readonly List<string> L = new List<string>();
    static void Log(string s) { L.Add(s); Debug.Log("[AH] " + s); }

    public static void Batch()
    {
        int code = 0;
        try { Run(); } catch (Exception e) { Log("ERROR " + e); code = 1; }
        File.WriteAllLines(Path.Combine(W, "test_log.txt"), L, Encoding.UTF8);
        EditorApplication.Exit(code);
    }

    static Transform F(Transform root, string n) { foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == n) return c; return null; }

    static void Run()
    {
        Directory.CreateDirectory(Path.Combine(W, "frames"));
        foreach (var f in Directory.GetFiles(Path.Combine(W, "frames"))) File.Delete(f);
        // 口诀配音
        var spySrc = @"C:\3DProjects\DengShichang\算盘教学_世昌配音_20261215\wav"; var spyDst = R + "Audio/SPY_口诀/";
        Directory.CreateDirectory(spyDst);
        var kjs = new List<(string text, string asset)>();
        foreach (var p in Directory.GetFiles(spySrc, "SPY0*.wav"))
        {
            var nm = Path.GetFileNameWithoutExtension(p); int no = int.Parse(nm.Substring(3, 3)); if (no < 48 || no > 73) continue;
            var dst = spyDst + Path.GetFileName(p); if (!File.Exists(dst)) File.Copy(p, dst);
            kjs.Add((nm.Substring(7), dst));
        }
        AssetDatabase.Refresh();
        Log("口诀配音 " + kjs.Count + " 条");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var ch = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DscZouwei/DSC/DSC_C01.fbx"));
        ch.name = "世昌14_C01"; ch.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var an in ch.GetComponentsInChildren<Animator>(true)) an.enabled = false;
        var ab = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(R + "Prefabs/交互_算盘_P03.prefab"));
        var abacus = ab.GetComponent<DscAbacus>(); abacus.Init();
        var fin = ch.AddComponent<DscAbacusFinger>(); fin.abacus = abacus; fin.character = ch.transform; fin.voice = ch.AddComponent<AudioSource>();
        foreach (var k in kjs) fin.kjClips.Add(new DscAbacusFinger.KjClip { text = k.text, clip = AssetDatabase.LoadAssetAtPath<AudioClip>(k.asset) });

        // 人物尺寸、朝向
        var ua = F(ch.transform, "upperarm_r"); var ul = F(ch.transform, "upperarm_l");
        var hb = new Bounds(ch.transform.position, Vector3.zero); foreach (var r in ch.GetComponentsInChildren<Renderer>()) hb.Encapsulate(r.bounds);
        var right = (ua.position - ul.position); right.y = 0; right.Normalize(); var fwd = Vector3.Cross(right, Vector3.up).normalized;
        Log($"人物高 {hb.size.y:F3} m，肩高 {ua.position.y:F3}，朝向 {fwd}");
        // 算盘放平、上珠朝人物前方
        var n0 = fin.Normal(); ab.transform.rotation = Quaternion.FromToRotation(n0, Vector3.up) * ab.transform.rotation;
        var far = fin.RodFar(); far.y = 0; ab.transform.rotation = Quaternion.FromToRotation(far.normalized, fwd) * ab.transform.rotation;
        var abB = new Bounds(ab.transform.position, Vector3.zero); foreach (var r in ab.GetComponentsInChildren<Renderer>()) abB.Encapsulate(r.bounds);
        float tableH = ua.position.y - 0.44f, depth = Vector3.Dot(abB.size, new Vector3(Mathf.Abs(fwd.x), 0, Mathf.Abs(fwd.z)));
        var want = ch.transform.position + fwd * (0.12f + depth * 0.5f); want.y = tableH + (abB.center.y - abB.min.y);
        ab.transform.position += want - abB.center;
        abB = new Bounds(ab.transform.position, Vector3.zero); foreach (var r in ab.GetComponentsInChildren<Renderer>()) abB.Encapsulate(r.bounds);
        var table = GameObject.CreatePrimitive(PrimitiveType.Cube); table.name = "柜台";
        table.transform.position = new Vector3(abB.center.x, tableH - 0.02f, abB.center.z) + fwd * 0.05f;
        table.transform.rotation = Quaternion.LookRotation(fwd); table.transform.localScale = new Vector3(abB.size.magnitude * 0.9f, 0.04f, depth + 0.16f);
        var tm = new Material(Shader.Find("Universal Render Pipeline/Lit")); tm.color = new Color(0.35f, 0.22f, 0.13f); table.GetComponent<Renderer>().sharedMaterial = tm;
        Log($"算盘 {abB.size}，台面高 {tableH:F3}");
        EditorSceneManager.SaveScene(scene, R + "Scenes/算盘拨珠_世昌_1216.unity");

        // 机位
        var camA = new GameObject("机位A").AddComponent<Camera>(); camA.fieldOfView = 40; camA.nearClipPlane = 0.01f;
        var camB = new GameObject("机位B").AddComponent<Camera>(); camB.fieldOfView = 34; camB.nearClipPlane = 0.01f;
        foreach (var c in new[] { camA, camB }) { c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.16f, 0.16f, 0.18f); }
        camA.transform.position = abB.center + right * 0.62f + Vector3.up * 0.38f - fwd * 0.02f; camA.transform.LookAt(abB.center + right * 0.14f + Vector3.up * 0.04f);
        camB.transform.position = abB.center + fwd * 0.48f + Vector3.up * 0.30f + right * 0.30f; camB.transform.LookAt(abB.center + right * 0.05f);

        // 演示：按口诀连加
        abacus.SetNumber(0);
        foreach (var b in abacus.beads) { b.pos = b.active ? 1 : 0; b.t.localPosition = Vector3.Lerp(b.restLocal, b.activeLocal, b.pos); }
        var adds = new long[] { 3, 4, 2, 6, 8, 9, 7 }; int ai = 0; float wait = 0.6f;
        var evs = new List<string>(); var errs = new List<float>(); var reach = new List<float>();
        fin.onKoujue += (kj, t) => { var k = kjs.FirstOrDefault(x => x.text == kj); evs.Add($"{t:F3}\t{kj}\t{(k.asset != null ? Path.GetFileName(k.asset) : "")}"); Log($"{t:F2}s 口诀 {kj}"); };
        fin.onStroke += (s, t) => Log($"{t:F2}s 第{s.col}档 {s.from}→{s.to} {s.kind}");
        const float dt = 1f / 30f; int fr = 0; float tail = 1.2f; long expect = 0;
        while (fr < 30 * 120)
        {
            if (!fin.Busy && ai < adds.Length) { wait -= dt; if (wait <= 0f) { Log($"加 {adds[ai]}（盘上 {abacus.TargetNumber()}）"); fin.PlayAdd(adds[ai]); expect += adds[ai]; ai++; wait = 0.7f; } }
            fin.Tick(dt); abacus.Tick(dt); fin.Apply();
            if (fin.lastTipError > 0) { errs.Add(fin.lastTipError); reach.Add(fin.lastReach); fin.lastTipError = 0; }
            Render(camA, Path.Combine(W, "frames", $"A_{fr:D5}.jpg")); Render(camB, Path.Combine(W, "frames", $"B_{fr:D5}.jpg"));
            fr++;
            if (ai >= adds.Length && !fin.Busy) { tail -= dt; if (tail <= 0) break; }
        }
        File.WriteAllLines(Path.Combine(W, "koujue_events.tsv"), evs, Encoding.UTF8);
        long got = abacus.TargetNumber();
        Log($"结束：{fr} 帧，盘上 {got}，应为 {expect} → {(got == expect ? "PASS" : "FAIL")}");
        if (errs.Count > 0) Log($"拨珠时指尖离接触点：平均 {errs.Average() * 1000:F1} mm，最大 {errs.Max() * 1000:F1} mm（够不着会变大）"); if (reach.Count > 0) Log($"手臂伸展比（>1 = 够不着）：最大 {reach.Max():F2}");
    }

    static void Render(Camera cam, string path, int w = 960, int h = 540)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { antiAliasing = 4 }; rt.Create();
        var tmp = new List<GameObject>(); var hid = new List<SkinnedMeshRenderer>();
        foreach (var smr in Object.FindObjectsOfType<SkinnedMeshRenderer>())
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy || !smr.sharedMesh) continue;
            var bm = new Mesh(); smr.BakeMesh(bm, true);
            var go = new GameObject("_bake"); go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = bm; go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
            tmp.Add(go); hid.Add(smr); smr.enabled = false;
        }
        var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
        foreach (var go in tmp) { Object.DestroyImmediate(go.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(go); }
        foreach (var smr in hid) smr.enabled = true;
        var old = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToJPG(88));
        Object.DestroyImmediate(tex); RenderTexture.active = old; rt.Release(); Object.DestroyImmediate(rt);
    }
}
