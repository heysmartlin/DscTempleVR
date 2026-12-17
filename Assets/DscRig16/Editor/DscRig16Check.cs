// 第十六版核验（批处理）：新建空场景，放测试人物 FBX，按 12 秒剧本手动推进：
// 站立看游客 → 心情微笑 + 惊讶脉冲 → 说话叠微笑 → 右手伸向目标（重心/平衡）→ 前进踩台阶并急转（脚 IK、辫子衣摆）→ 急停回摆。
// 每帧记指标（脚/手误差、重心裕量、视线误差、骨链拉伸/穿入、表情值、耗时），隔帧出图（BakeMesh 绕开批处理蒙皮不刷新的坑）。
// 不保存场景、不改其他资源。参数：-r16out=输出目录 -r16fps=30 -r16render=1
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DscRig16Check
{
    const string TestDir = "Assets/DscRig16/Test";
    static string Arg(string k, string d) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k + "=")) return a.Substring(k.Length + 1); return d; }

    [MenuItem("DSC/Rig16/核验")]
    public static void Batch()
    {
        string outDir = Arg("-r16out", "C:/dsc_work/dyn1216/unity"); int fps = int.Parse(Arg("-r16fps", "30")); bool render = Arg("-r16render", "1") == "1";
        Directory.CreateDirectory(outDir); Directory.CreateDirectory(outDir + "/frames");
        var log = new StringBuilder();
        try { Run(outDir, fps, render, log); }
        catch (Exception e) { log.AppendLine("EXCEPTION " + e); }
        File.WriteAllText(outDir + "/check.txt", log.ToString(), Encoding.UTF8);
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    static void Prepare(StringBuilder log)
    {
        foreach (var p in Directory.GetFiles(TestDir, "*.fbx"))
        {
            var mi = AssetImporter.GetAtPath(p.Replace('\\', '/')) as ModelImporter; if (!mi) continue;
            bool dirty = false;
            if (mi.animationType != ModelImporterAnimationType.Generic) { mi.animationType = ModelImporterAnimationType.Generic; dirty = true; }
            if (!mi.importBlendShapes) { mi.importBlendShapes = true; dirty = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; dirty = true; }
            if (dirty) { mi.SaveAndReimport(); log.AppendLine("reimport " + p); }
        }
    }

    sealed class Actor { public GameObject go; public DscRig16 rig; public DscRig16Late late; public AnimationClip clip; public Vector3 start; public string name; public Transform reachT; }

    static void Run(string outDir, int fps, bool render, StringBuilder log)
    {
        Prepare(log);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var visitor = Camera.main; visitor.transform.position = new Vector3(-.8f, 1.6f, 2.6f); visitor.transform.LookAt(new Vector3(0, 1.4f, 0));
        var light = UnityEngine.Object.FindObjectOfType<Light>(); if (light) { light.transform.rotation = Quaternion.Euler(45, -30, 0); light.intensity = 1.1f; }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .56f, .6f);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.name = "地面"; ground.transform.localScale = new Vector3(30, .2f, 30); ground.transform.position = new Vector3(0, -.1f, 0);
        ground.GetComponent<Renderer>().sharedMaterial = Mat(new Color(.46f, .44f, .4f));
        var fbx = Directory.GetFiles(TestDir, "*.fbx").OrderBy(x => x).ToList();
        var actors = new List<Actor>(); float x0 = -(fbx.Count - 1) * .9f;
        for (int i = 0; i < fbx.Count; i++)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx[i].Replace('\\', '/'));
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src); go.name = Path.GetFileNameWithoutExtension(fbx[i]);
            go.transform.position = new Vector3(x0 + i * 1.8f, 0, 0); go.transform.rotation = Quaternion.identity;
            var clip = AssetDatabase.LoadAllAssetsAtPath(fbx[i].Replace('\\', '/')).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            // 台阶：放在左脚前 25 cm
            var step = GameObject.CreatePrimitive(PrimitiveType.Cube); step.name = "台阶_" + go.name; step.transform.localScale = new Vector3(.36f, .12f, .5f);
            step.GetComponent<Renderer>().sharedMaterial = Mat(new Color(.55f, .4f, .3f));
            var reach = GameObject.CreatePrimitive(PrimitiveType.Sphere); reach.name = "伸手目标_" + go.name; reach.transform.localScale = Vector3.one * .06f;
            UnityEngine.Object.DestroyImmediate(reach.GetComponent<Collider>()); reach.GetComponent<Renderer>().sharedMaterial = Mat(new Color(1, .8f, .1f));
            actors.Add(new Actor { go = go, clip = clip, start = go.transform.position, name = go.name, reachT = reach.transform });
            step.transform.position = go.transform.position + new Vector3(.1f, .06f, 1.25f);
        }
        DscRig16.manualClock = true; DscRig16.clock = 0;
        foreach (var a in actors)
        {
            if (a.clip) a.clip.SampleAnimation(a.go, 0);
            a.rig = a.go.AddComponent<DscRig16>();
            if (!a.rig.ok && !a.rig.Bind()) { log.AppendLine($"{a.name}: Bind 失败（骨名不认）"); continue; }
            a.late = a.go.GetComponent<DscRig16Late>();
            log.AppendLine($"{a.name}: clip={(a.clip ? a.clip.name + " " + a.clip.length.ToString("F1") + "s" : "无")} | {a.late.status.Replace("\n", " | ")}");
        }
        // 录像机位
        var rec = new GameObject("录像机").AddComponent<Camera>(); rec.enabled = false; rec.fieldOfView = 32; rec.backgroundColor = new Color(.62f, .64f, .68f); rec.clearFlags = CameraClearFlags.SolidColor;
        var rt = new RenderTexture(1280, 720, 24); var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        float dt = 1f / fps; int frames = 12 * fps;
        var metrics = new List<string> { "t,actor,footErr,handErr,comMargin,shift,gazeErr,eyeYaw,eyePitch,stretch,pen,blink,smile,jaw,msRig,msLate,nan" };
        var sum = new Dictionary<string, float>();
        void Max(string k, float v) { sum[k] = Mathf.Max(sum.TryGetValue(k, out var o) ? o : float.MinValue, v); }
        int blinks = 0; float prevBlink = 0;
        for (int f = 0; f < frames; f++)
        {
            float t = f * dt; DscRig16.clock = t;
            // 游客绕着走（视线跟随）
            float va = Mathf.Lerp(-35f, 40f, Mathf.InverseLerp(0, 8, t)) * Mathf.Deg2Rad;
            visitor.transform.position = new Vector3(Mathf.Sin(va) * 2.6f, 1.62f + .1f * Mathf.Sin(t * .7f), Mathf.Cos(va) * 2.6f);
            visitor.transform.LookAt(new Vector3(0, 1.4f, 0));
            foreach (var a in actors)
            {
                if (a.rig == null || !a.rig.ok) continue;
                var tr = a.go.transform;
                // 根运动：8–11 s 前进 1.1 m/s，9.6 s 起 0.4 s 内右转 70°，11 s 急停
                float walk = Mathf.Clamp(t - 8f, 0, 3f);
                float yaw = Mathf.SmoothStep(0, 70, Mathf.InverseLerp(9.6f, 10f, t));
                tr.rotation = Quaternion.Euler(0, yaw, 0);
                Vector3 pos = a.start;
                if (t > 8f) { pos += Vector3.forward * Mathf.Min(walk, 1.6f) * 1.1f; if (walk > 1.6f) pos += Quaternion.Euler(0, 70, 0) * Vector3.forward * (walk - 1.6f) * 1.1f; }
                pos.y += t > 8f && t < 11f ? .015f * Mathf.Abs(Mathf.Sin((t - 8f) * Mathf.PI * 1.9f)) : 0f;
                tr.position = pos;
                a.late.PreAnim();
                if (a.clip) a.clip.SampleAnimation(a.go, Mathf.Repeat(t, Mathf.Max(.1f, a.clip.length)));
                // 表情剧本
                if (f == Mathf.RoundToInt(2f * fps)) a.rig.SetMood("微笑", .8f);
                if (f == Mathf.RoundToInt(3f * fps)) a.rig.Express("惊讶", 1f, .12f, .5f, .5f);
                a.rig.Speak(t > 4f && t < 6f ? .7f : 0f);
                if (f == Mathf.RoundToInt(6.2f * fps)) a.rig.SetMood("微笑", 0f);
                // 伸手：6–8 s 右手伸向胸前右方 45 cm
                if (f == Mathf.RoundToInt(6f * fps)) { a.reachT.position = tr.TransformPoint(new Vector3(.25f, 1.15f * a.rig.height / 1.7f, .42f)); a.rig.Reach(1, a.reachT, 1f, .4f); }
                if (f == Mathf.RoundToInt(8f * fps)) a.rig.Release(1, .3f);
            }
            Physics.SyncTransforms();
            foreach (var a in actors)
            {
                if (a.rig == null || !a.rig.ok) continue;
                a.rig.Tick(dt); a.late.Tick(dt);
                var r = a.rig; var s = a.late.springs; var fc = a.late.face;
                var hf = r.head.forward; float gazeErr = Vector3.Angle((r.gazePoint - r.head.position), r.head.rotation * Quaternion.Inverse(r.head.rotation) * hf);
                // 视线误差：眼睛+头合起来的方向 vs 目标
                var eyeDir = Quaternion.AngleAxis(r.eyeYaw, Vector3.up) * Quaternion.AngleAxis(-r.eyePitch, Vector3.Cross(Vector3.up, HeadFwd(r))) * HeadFwd(r);
                gazeErr = Vector3.Angle(eyeDir, r.gazePoint - r.head.position);
                bool nan = float.IsNaN(r.com.x) || float.IsNaN(r.head.position.x);
                float bl = fc.Value("eyeBlinkLeft"); if (bl > .9f && prevBlink <= .9f) blinks++; prevBlink = bl;
                metrics.Add(string.Join(",", t.ToString("F3"), a.name, r.footErr.ToString("F4"), r.handErr.ToString("F4"), r.comMargin.ToString("F4"), r.balanceShift.magnitude.ToString("F4"),
                    gazeErr.ToString("F1"), r.eyeYaw.ToString("F1"), r.eyePitch.ToString("F1"), s.maxStretch.ToString("F5"), s.maxPen.ToString("F4"), bl.ToString("F2"),
                    fc.Value("mouthSmileLeft").ToString("F2"), fc.Value("jawOpen").ToString("F2"), r.lastMs.ToString("F3"), a.late.lastMs.ToString("F3"), nan ? "1" : "0"));
                Max(a.name + ".footErr", r.footErr); Max(a.name + ".handErr(6.6-8s)", t > 6.6f && t < 8f ? r.handErr : 0); Max(a.name + ".stretch", s.maxStretch); Max(a.name + ".pen", s.maxPen);
                Max(a.name + ".ms", (float)(r.lastMs + a.late.lastMs)); Max(a.name + ".nan", nan ? 1 : 0); Max(a.name + ".shift", r.balanceShift.magnitude);
                if (t > 1f && t < 6f) Max(a.name + ".gazeErr(1-6s)", gazeErr);
            }
            if (render && f % 2 == 0)
            {
                var c = actors.Aggregate(Vector3.zero, (acc, a) => acc + a.go.transform.position) / Mathf.Max(1, actors.Count);
                bool close = t > 1.5f && t < 6f;
                rec.transform.position = close ? c + new Vector3(.4f, 1.55f, 2.2f) : c + new Vector3(2.4f, 2.0f, 5.8f);
                rec.transform.LookAt(close ? c + new Vector3(0, 1.45f, 0) : c + new Vector3(0, .9f, .8f));
                rec.fieldOfView = close ? 30 : 34;
                Capture(rec, rt, tex, actors.Select(a => a.go).ToList(), $"{outDir}/frames/f{f / 2:D4}.png");
            }
        }
        File.WriteAllLines(outDir + "/metrics.csv", metrics, Encoding.UTF8);
        log.AppendLine($"frames {frames} @ {fps}fps, blinks(all actors) {blinks}");
        foreach (var kv in sum.OrderBy(k => k.Key)) log.AppendLine($"{kv.Key} = {kv.Value:F4}");
        DscRig16.manualClock = false;
    }
    static Vector3 HeadFwd(DscRig16 r)
    {
        var f = typeof(DscRig16).GetField("headFwdL", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return r.head.TransformDirection((Vector3)f.GetValue(r));
    }
    static Material Mat(Color c) { var m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); m.color = c; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); return m; }

    static void Capture(Camera cam, RenderTexture rt, Texture2D tex, List<GameObject> roots, string path)
    {
        var tmp = new List<GameObject>(); var off = new List<SkinnedMeshRenderer>();
        foreach (var root in roots)
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!s.enabled || !s.gameObject.activeInHierarchy) continue;
                var m = new Mesh(); s.BakeMesh(m, true);
                var g = new GameObject("bake"); g.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation);
                g.transform.localScale = Vector3.one;
                g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterials = s.sharedMaterials;
                tmp.Add(g); s.enabled = false; off.Add(s);
            }
        cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        foreach (var g in tmp) { UnityEngine.Object.DestroyImmediate(g.GetComponent<MeshFilter>().sharedMesh); UnityEngine.Object.DestroyImmediate(g); }
        foreach (var s in off) s.enabled = true;
    }
}
