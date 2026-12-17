// 互动狗（VR 线稿场景）一键搭建：导入 HyDog_VR.fbx（23 个原地动作）→ 金色毛发材质 → 动画状态机 → 预制体 → 放进 unitylatest「互动狗_1212」。
// 放在 S5 站位（TempleVR 第 5 站）井院里：按墙 / 井 / 花池 / 家具烘一张能走的格子（10 cm），狗只在和站位连通的地面上活动；只存 unitylatest、预制体和 Assets/DscDog 下的资源。
// Temple.unity 只在内存里给建筑加碰撞体量地面和障碍，不存。渲染器加 3 个 Multi-Pass Fur 特性（12 层，和毛发测试一致）。
// 菜单：DSC/互动狗/搭建    批处理：-executeMethod DscDogSetup.Batch [-dogout=目录]
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using Dsc.Dog;

public static class DscDogSetup
{
    const string D = "Assets/DscDog/";
    const string Fbx = D + "Models/HyDog_VR.fbx", Json = D + "Models/clips.json";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity", AddScene = "Assets/Temple/Scenes/unitylatest.unity";
    public const string RootName = "互动狗_1212";
    const float DogH = 0.82f, BallR = 0.035f, SizeK = DogH / 0.55f;   // 12-13 晚用户：狗太小，头顶 0.55→0.82 m
    static readonly string[] LocoSet = { "idle", "walk", "trot", "gallop" };
    static readonly string[] GaitSet = { "walk", "trot", "gallop", "sniff_walk", "hop", "spin" };
    static string Out = "C:/dsc_work/dogvr/unity";
    static void Log(string s) { Debug.Log("DOGSETUP " + s); try { File.AppendAllText(Out + "/setup_log.txt", DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); } catch { } }
    static string Arg(string k, string def) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("-" + k + "=")) return a.Substring(k.Length + 2); return def; }

    [MenuItem("DSC/互动狗/搭建（导入动作+毛发+放进 unitylatest）")]
    public static void Menu() { Out = Path.GetFullPath("Temp/dscdog"); Directory.CreateDirectory(Out); Run(); }

    public static void Batch()
    {
        Out = Arg("dogout", Out); Directory.CreateDirectory(Out);
        try { Run(); Log("DONE"); EditorApplication.Exit(0); }
        catch (Exception e) { Log("ERR " + e); EditorApplication.Exit(1); }
    }

    static void Run()
    {
        var info = ReadInfo();
        Log("clips.json " + info.Count + " : " + string.Join(",", info.Select(c => c.name)));
        var clips = Import(info);
        Fur();
        var ctrl = Controller(clips, info);
        var prefab = Prefab(clips, info, ctrl);
        Place(prefab);
    }

    // ———————————————— clips.json ————————————————
    public class CI { public string name, note; public int frames; public bool loop; public float speed, yaw, radius; }
    static List<CI> ReadInfo()
    {
        var txt = File.ReadAllText(Json);
        var list = new List<CI>();
        foreach (Match m in Regex.Matches(txt, "\"([A-Za-z_0-9]+)\"\\s*:\\s*\\{([^{}]*)\\}"))
        {
            var b = m.Groups[2].Value;
            var c = new CI { name = m.Groups[1].Value, frames = (int)Num(b, "frames"), loop = Regex.IsMatch(b, "\"loop\"\\s*:\\s*true"), speed = Num(b, "speed") * SizeK, yaw = Num(b, "yawDegPerSec"), radius = Num(b, "radius") * SizeK };   // clips.json 按 0.55 m 狗算的，放大后步速同比放大免得脚底打滑
            var n = Regex.Match(b, "\"note\"\\s*:\\s*\"([^\"]*)\""); c.note = n.Success ? Regex.Unescape(n.Groups[1].Value) : "";
            list.Add(c);
        }
        if (list.Count == 0) throw new Exception("clips.json 读不出动作");
        return list;
    }
    static float Num(string b, string k)
    {
        var m = Regex.Match(b, "\"" + k + "\"\\s*:\\s*(-?[0-9.eE+\\-]+)");
        return m.Success ? float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0f;
    }

    // ———————————————— 导入 ————————————————
    static Dictionary<string, AnimationClip> Import(List<CI> info)
    {
        var mi = AssetImporter.GetAtPath(Fbx) as ModelImporter;
        if (!mi) throw new Exception("缺 " + Fbx);
        mi.animationType = ModelImporterAnimationType.Generic; mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = true; mi.animationCompression = ModelImporterAnimationCompression.Off;
        mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.importCameras = false; mi.importLights = false; mi.globalScale = 1f;
        mi.clipAnimations = new ModelImporterClipAnimation[0];
        mi.SaveAndReimport();
        var outc = new List<ModelImporterClipAnimation>(); var seen = new HashSet<string>();
        foreach (var d in mi.defaultClipAnimations)
        {
            var bare = d.takeName.Contains("|") ? d.takeName.Substring(d.takeName.LastIndexOf('|') + 1) : d.takeName;
            var ci = info.FirstOrDefault(x => x.name == bare);
            if (ci == null || seen.Contains(bare)) { Log("skip take " + d.takeName); continue; }
            seen.Add(bare);
            d.name = bare; d.loopTime = ci.loop; d.loopPose = false;
            outc.Add(d);
            Log("take " + d.takeName + " -> " + bare + " frames " + d.firstFrame + ".." + d.lastFrame + (ci.loop ? " loop" : ""));
        }
        mi.clipAnimations = outc.ToArray(); mi.SaveAndReimport();
        var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
        var miss = info.Where(c => !clips.ContainsKey(c.name)).Select(c => c.name).ToList();
        if (miss.Count > 0) throw new Exception("FBX 里缺动作：" + string.Join(",", miss));
        Log("imported clips " + clips.Count + " : " + string.Join(",", clips.Values.Select(c => c.name + ":" + c.length.ToString("F2") + (c.isLooping ? "L" : ""))));
        return clips;
    }

    // ———————————————— 毛发渲染特性 ————————————————
    static void Fur()
    {
        var pipes = new List<UniversalRenderPipelineAsset>();
        if (GraphicsSettings.renderPipelineAsset is UniversalRenderPipelineAsset g0) pipes.Add(g0);
        for (int i = 0; i < QualitySettings.names.Length; i++) if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset q && !pipes.Contains(q)) pipes.Add(q);
        if (pipes.Count == 0) throw new Exception("没有 URP 管线");
        var rds = new List<UniversalRendererData>();
        foreach (var p in pipes)
        {
            var so = new SerializedObject(p); var rl = so.FindProperty("m_RendererDataList");
            for (int i = 0; i < rl.arraySize; i++) if (rl.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData rd && !rds.Contains(rd)) rds.Add(rd);
            Log("pipe " + AssetDatabase.GetAssetPath(p) + " renderers " + rl.arraySize);
        }
        foreach (var rd in rds)
        {
            AddFeat<MultiPassFurDepth>(rd, "MultiPassFurDepth"); AddFeat<MultiPassFurDepthNormals>(rd, "MultiPassFurDepthNormals"); AddFeat<MultiPassFur>(rd, "MultiPassFur");
            foreach (var f in rd.rendererFeatures)
            {
                if (f is MultiPassFur a) a.settings.ShellAmount = 12;
                else if (f is MultiPassFurDepth b) b.settings.ShellAmount = 12;
                else if (f is MultiPassFurDepthNormals c) c.settings.ShellAmount = 12;
                else continue;
                f.SetActive(true); EditorUtility.SetDirty(f);
            }
            EditorUtility.SetDirty(rd);
            Log("renderer " + AssetDatabase.GetAssetPath(rd) + " depthPriming=" + rd.depthPrimingMode + " feats=" + string.Join(",", rd.rendererFeatures.Select(f => f ? f.name + (f.isActive ? "" : "(off)") : "null")));
        }
        AssetDatabase.SaveAssets();
    }
    static void AddFeat<T>(UniversalRendererData rd, string name) where T : ScriptableRendererFeature
    {
        if (rd.rendererFeatures.Any(f => f is T)) return;
        var f = ScriptableObject.CreateInstance<T>(); f.name = name;
        AssetDatabase.AddObjectToAsset(f, rd); AssetDatabase.SaveAssets();
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out string g, out long lid);
        var so = new SerializedObject(rd);
        var list = so.FindProperty("m_RendererFeatures"); var map = so.FindProperty("m_RendererFeatureMap");
        list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = f;
        map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = lid;
        so.ApplyModifiedPropertiesWithoutUndo();
        Log("feature + " + name + " id=" + lid);
    }

    // ———————————————— 动画状态机 ————————————————
    static AnimatorController Controller(Dictionary<string, AnimationClip> clips, List<CI> info)
    {
        var p = D + "Anim/互动狗.controller";
        if (!AssetDatabase.IsValidFolder(D + "Anim")) AssetDatabase.CreateFolder("Assets/DscDog", "Anim");
        AssetDatabase.DeleteAsset(p);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(p);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter(new AnimatorControllerParameter { name = "Mul", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        var sm = ac.layers[0].stateMachine;
        var loco = ac.CreateBlendTreeInController("Loco", out BlendTree bt, 0);
        bt.blendType = BlendTreeType.Simple1D; bt.blendParameter = "Speed"; bt.useAutomaticThresholds = false;
        foreach (var n in LocoSet) bt.AddChild(clips[n], n == "idle" ? 0f : info.First(c => c.name == n).speed);
        sm.defaultState = loco;
        foreach (var c in info)
        {
            var st = sm.AddState(c.name); st.motion = clips[c.name]; st.writeDefaultValues = true;
            if (GaitSet.Contains(c.name)) { st.speedParameterActive = true; st.speedParameter = "Mul"; }
        }
        EditorUtility.SetDirty(ac); AssetDatabase.SaveAssets();
        Log("controller states " + sm.states.Length + " loco thresholds " + string.Join(",", bt.children.Select(ch => ch.motion.name + "@" + ch.threshold.ToString("F3"))));
        return ac;
    }

    // ———————————————— 预制体 ————————————————
    static Transform Bone(GameObject g, string n)
    {
        var t = g.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == n);
        if (!t) throw new Exception("缺骨 " + n);
        return t;
    }
    static Bounds Baked(SkinnedMeshRenderer smr)
    {
        var m = new Mesh(); smr.BakeMesh(m, true);
        var v = m.vertices; var tr = smr.transform;
        var b = new Bounds(tr.position + tr.rotation * v[0], Vector3.zero);
        foreach (var x in v) b.Encapsulate(tr.position + tr.rotation * x);
        UnityEngine.Object.DestroyImmediate(m);
        return b;
    }
    static GameObject Prefab(Dictionary<string, AnimationClip> clips, List<CI> info, AnimatorController ctrl)
    {
        if (!AssetDatabase.IsValidFolder(D + "Prefabs")) AssetDatabase.CreateFolder("Assets/DscDog", "Prefabs");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        var root = new GameObject("互动狗");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model); inst.name = "模型";
        inst.transform.SetParent(root.transform, false);
        var an = inst.GetComponent<Animator>(); if (!an) an = inst.AddComponent<Animator>();
        an.runtimeAnimatorController = ctrl; an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        var smr = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault();
        if (!smr) throw new Exception("FBX 里没有蒙皮网格");
        Log("model children " + string.Join(",", inst.GetComponentsInChildren<Transform>(true).Where(t => t.parent == inst.transform).Select(t => t.name + " s" + t.localScale.x.ToString("F3"))) + " | avatar " + (an.avatar ? an.avatar.name + (an.avatar.isValid ? "" : "(invalid)") : "none"));

        // 朝向：站立第 0 帧，头 − 髋 的水平方向转到 +Z
        var idle = clips["idle"];
        idle.SampleAnimation(inst, 0f);
        Vector3 dir = Bone(inst, "DEF-spine.011").position - Bone(inst, "DEF-spine.004").position; dir.y = 0f;
        float yaw = Vector3.SignedAngle(dir, Vector3.forward, Vector3.up);
        inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * inst.transform.localRotation;
        idle.SampleAnimation(inst, 0f);
        var b0 = Baked(smr);
        float s = DogH / Mathf.Max(1e-4f, b0.size.y);
        inst.transform.localScale = inst.transform.localScale * s;
        idle.SampleAnimation(inst, 0f);
        var b1 = Baked(smr);
        inst.transform.localPosition += Vector3.up * (root.transform.position.y - b1.min.y);
        idle.SampleAnimation(inst, 0f);
        var b2 = Baked(smr);
        Vector3 hd = Bone(inst, "DEF-spine.011").position - Bone(inst, "DEF-spine.004").position;
        Log("dog yawFix " + yaw.ToString("F1") + " scale " + s.ToString("F4") + " size " + b2.size.ToString("F3") + " min.y " + b2.min.y.ToString("F3") + " head-hip " + hd.ToString("F3"));

        // 材质：0 金色毛，1–3 口腔 / 舌 / 牙（不长毛、无高光）
        var fur = AssetDatabase.LoadAssetAtPath<Material>(D + "Materials/狗_毛_金.mat");
        if (!fur) throw new Exception("缺 狗_毛_金.mat");
        var ms = smr.sharedMaterials; Log("material slots " + ms.Length);
        ms[0] = fur;
        string[] mouth = { "狗_口腔", "狗_舌", "狗_牙" };
        for (int i = 1; i < ms.Length && i <= 3; i++) { ms[i] = AssetDatabase.LoadAssetAtPath<Material>(D + "Materials/" + mouth[i - 1] + ".mat"); if (!ms[i]) throw new Exception("缺 " + mouth[i - 1]); }
        for (int i = 4; i < ms.Length && i <= 5; i++) ms[i] = EyeMat(i == 4 ? "L" : "R");        // 12-14：眼球（Eye_L / Eye_R），有光泽、不长毛
        smr.sharedMaterials = ms;
        smr.shadowCastingMode = ShadowCastingMode.Off; smr.updateWhenOffscreen = true;

        var look = root.AddComponent<DogLook>();
        look.neck = new[] { "DEF-spine.008", "DEF-spine.009", "DEF-spine.010", "DEF-spine.011" }.Select(n => Bone(inst, n)).ToArray();
        look.tail = new[] { "DEF-spine.003", "DEF-spine.002", "DEF-spine.001" }.Select(n => Bone(inst, n)).ToArray();
        look.hips = Bone(inst, "DEF-spine.004");
        look.eyes = new[] { "DEF-eye.L", "DEF-eye.R" }.Select(n => Bone(inst, n)).Where(t => t).ToArray();
        Log("eyes " + look.eyes.Length + " : " + string.Join(",", look.eyes.Select(t => t.name + "<" + t.parent.name)));
        var brain = root.AddComponent<DogBrain>();
        brain.attendDist = 1.2f; brain.circleRadius = 1.0f; brain.sizeK = SizeK;   // 狗放大后陪伴/转圈距离相应放宽；鼻子/嘴的位置按体型放大
        brain.anim = an; brain.look = look;
        brain.clips = info.Select(c => new DogClip { name = c.name, length = c.frames / 24f, loop = c.loop, speed = c.speed, yawDegPerSec = c.yaw, radius = c.radius }).ToArray();

        var path = D + "Prefabs/互动狗.prefab";
        var pf = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Log("prefab " + path);
        return pf;
    }

    // 眼球材质：URP Lit，贴图 Textures/DogEye_L|R.png（Blender bl_dogeyes.py 程序画的虹膜），光泽 0.82，高光跟着场景光走
    static Material EyeMat(string side)
    {
        string mp = D + "Materials/狗_眼_" + side + ".mat", tp = D + "Textures/DogEye_" + side + ".png";
        AssetDatabase.ImportAsset(tp, ImportAssetOptions.ForceUpdate);
        var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
        if (ti) { ti.sRGBTexture = true; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.maxTextureSize = 512; ti.SaveAndReimport(); }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp); if (!tex) throw new Exception("缺 " + tp);
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.82f); m.SetFloat("_Metallic", 0f); m.SetFloat("_EnvironmentReflections", 1f);
        EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        Log("eye material " + mp + " tex " + tex.width);
        return m;
    }

    // ———————————————— 放进场景 ————————————————
    static float FloorAt(float x, float z, float near)
    {
        var hits = Physics.RaycastAll(new Vector3(x, near + 3f, z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NaN, bd = 9f;
        foreach (var h in hits) { float d = Mathf.Abs(h.point.y - near); if (d < bd) { bd = d; best = h.point.y; } }
        return best;
    }
    static void Place(GameObject prefab)
    {
        var temple = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var tv = UnityEngine.Object.FindObjectOfType<TempleVR>();
        if (!tv || tv.stationPos == null || tv.stationPos.Length < 5) throw new Exception("Temple 里没有 TempleVR 站位");
        int nc = 0;
        foreach (var mf in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
        {
            var mn = mf.name; if (!(mn.StartsWith("bt_") || mn.StartsWith("bv_"))) continue;
            var m = mf.sharedMesh; if (!m) continue;
            bool tri = true; for (int sm = 0; sm < m.subMeshCount; sm++) if (m.GetTopology(sm) != MeshTopology.Triangles) tri = false;
            if (tri && !mf.GetComponent<Collider>()) { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m; nc++; }
        }
        var ul = EditorSceneManager.OpenScene(AddScene, OpenSceneMode.Additive);
        foreach (var sc in new[] { temple, ul })
            foreach (var g in sc.GetRootGameObjects()) if (g.name == RootName) { UnityEngine.Object.DestroyImmediate(g); Log("删旧 " + RootName + " @" + sc.name); }
        Physics.SyncTransforms();
        Log("temple colliders +" + nc + " (只在内存)");
        BuildDog(ul, prefab, tv);
        EditorSceneManager.MarkSceneDirty(ul);
        if (!EditorSceneManager.SaveScene(ul)) throw new Exception("存 unitylatest 失败");
        AssetDatabase.SaveAssets();
        Log("saved unitylatest: " + RootName);
    }

    public static string OutDir { get => Out; set { Out = value; Directory.CreateDirectory(Out); } }
    public const string PrefabPath = D + "Prefabs/互动狗.prefab";

    /// <summary>在 S5 井院站位烘走路格子、放狗 + 球 + 看不见的地面，返回根物体（放进 sc，不存盘）。调用前场景里的墙 / 家具要有碰撞体。</summary>
    /// floorTol：算"地面"的高差容许；site：不用站位、直接指定游客进来站的点（12-15 摆放场景狗放进中庭）；R：烘格子半径；court：DogBall 庭院中心（进来米箩换球），courtR 其半径
    public static GameObject BuildDog(Scene ul, GameObject prefab, TempleVR tv, Vector3? site = null, float siteFace = 0f, float R = 4f, Vector3? court = null, float courtR = 5f, float floorTol = 0.05f)
    {
        int si = 4; Vector3 st = tv.stationPos[si]; float face = tv.stationFace[si];
        if (site.HasValue) { st = site.Value; face = siteFace; }
        Vector3 fwd = Quaternion.Euler(0f, face, 0f) * Vector3.forward, right = Quaternion.Euler(0f, face, 0f) * Vector3.right;
        float fy = FloorAt(st.x, st.z, st.y); if (float.IsNaN(fy)) { fy = st.y; Log("WARN 站位下打不到地面，用站位高度"); }
        Log("station " + (site.HasValue ? "指定点" : tv.ids[si]) + " " + st.ToString("F2") + " face " + face + " floor " + fy.ToString("F3"));

        // 能走的格子：站位周围 ±4 米，10 厘米一格
        const float cell = 0.1f; int n = Mathf.RoundToInt(2f * R / cell);
        var go = new Vector3(st.x - R, fy, st.z - R);
        var ok = new bool[n * n]; int nFloor = 0, nBlk = 0;
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
        {
            var c = new Vector3(go.x + (i + 0.5f) * cell, fy, go.z + (j + 0.5f) * cell);
            bool floor = Physics.Raycast(new Vector3(c.x, fy + 0.5f, c.z), Vector3.down, out var h, 1.0f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(h.point.y - fy) < floorTol;   // 花园小路比草地高 6 cm → 花园用 0.1
            bool blk = Physics.CheckBox(new Vector3(c.x, fy + 0.65f, c.z), new Vector3(cell * 0.5f, 0.55f, cell * 0.5f), Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore);
            if (floor) nFloor++; if (blk) nBlk++;
            ok[j * n + i] = floor && !blk;
        }
        // 只留和站位连通的
        int si0 = Mathf.Clamp(Mathf.FloorToInt((st.x - go.x) / cell), 0, n - 1), sj0 = Mathf.Clamp(Mathf.FloorToInt((st.z - go.z) / cell), 0, n - 1);
        int seed = -1; float bestD = 1e9f;
        for (int k = 0; k < n * n; k++) if (ok[k]) { float d = Mathf.Abs(k % n - si0) + Mathf.Abs(k / n - sj0); if (d < bestD) { bestD = d; seed = k; } }
        if (seed < 0) throw new Exception("站位附近没有能走的地面");
        var con = new bool[n * n]; var q = new Queue<int>(); q.Enqueue(seed); con[seed] = true;
        while (q.Count > 0) { int k = q.Dequeue(), i = k % n, j = k / n; foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int a2 = i + d.Item1, b2 = j + d.Item2; if (a2 < 0 || b2 < 0 || a2 >= n || b2 >= n) continue; int kk = b2 * n + a2; if (ok[kk] && !con[kk]) { con[kk] = true; q.Enqueue(kk); } } }
        // 离障碍的距离（格），收窄半个身宽 0.2 米
        var dist = new int[n * n]; for (int k = 0; k < n * n; k++) dist[k] = con[k] ? int.MaxValue : 0;
        var q2 = new Queue<int>(); for (int k = 0; k < n * n; k++) if (dist[k] == 0) q2.Enqueue(k);
        while (q2.Count > 0) { int k = q2.Dequeue(), i = k % n, j = k / n; foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) }) { int a2 = i + d.Item1, b2 = j + d.Item2; if (a2 < 0 || b2 < 0 || a2 >= n || b2 >= n) continue; int kk = b2 * n + a2; if (dist[kk] > dist[k] + 1) { dist[kk] = dist[k] + 1; q2.Enqueue(kk); } } }
        var walk = new byte[n * n]; int nWalk = 0, bestK = -1; float bestS = -1f;
        for (int k = 0; k < n * n; k++)
        {
            if (dist[k] == int.MaxValue) dist[k] = n;            // 网格边上不算障碍
            if (con[k] && dist[k] > 2) { walk[k] = 1; nWalk++; }
            var c = new Vector3(go.x + (k % n + 0.5f) * cell, fy, go.z + (k / n + 0.5f) * cell);
            float ds = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(st.x, st.z));
            float sc = Mathf.Min(dist[k], 15) - (ds > 1.0f ? (ds - 1.0f) * 3f : 0f);      // 离障碍越远越好，最好就在站位 1 米内
            if (walk[k] == 1 && ds > 0.5f && sc > bestS) { bestS = sc; bestK = k; }
        }
        if (bestK < 0) throw new Exception("没有可放狗的格子");
        Vector3 home = new Vector3(go.x + (bestK % n + 0.5f) * cell, fy, go.z + (bestK / n + 0.5f) * cell); float rad = R + 0.5f;
        Log("GRID " + n + "x" + n + " floor " + nFloor + " blocked " + nBlk + " connected " + con.Count(x => x) + " walkable " + nWalk + " (" + (nWalk * cell * cell).ToString("F1") + " m²) home " + home.ToString("F2") + " clearance " + (dist[bestK] * cell).ToString("F2") + " m");
        {   // 看图：白 = 能走，灰 = 地面但不连通 / 太贴边，黑 = 障碍 / 没地面，红 = 站位，绿 = 狗窝
            var tex = new Texture2D(n, n, TextureFormat.RGB24, false);
            for (int k = 0; k < n * n; k++) tex.SetPixel(k % n, k / n, walk[k] == 1 ? Color.white : con[k] ? new Color(.7f, .7f, .7f) : ok[k] ? new Color(.45f, .45f, .5f) : new Color(.15f, .1f, .1f));
            tex.SetPixel(si0, sj0, Color.red); tex.SetPixel(bestK % n, bestK / n, Color.green);
            tex.Apply(); File.WriteAllBytes(Out + "/walk_grid.png", tex.EncodeToPNG());
            Log("walk_grid.png 原点 " + go.ToString("F2") + " 每格 " + cell + " m（图片左下角 = 原点，向右 +x，向上 +z）");
        }
        var nearR = new List<string>();
        foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
        {
            if (r.name.StartsWith("bt_") || r.name.StartsWith("bv_") || r.name.StartsWith("lines_")) continue;
            var bb = r.bounds; Vector3 cp = bb.ClosestPoint(st); cp.y = st.y;
            float d = Vector3.Distance(cp, new Vector3(st.x, st.y, st.z));
            if (d < R && bb.min.y < fy + 0.6f && bb.max.y > fy - 0.2f) nearR.Add(r.name + "@" + d.ToString("F2") + (r.GetComponent<Collider>() ? "" : "(无碰撞)") + (r.gameObject.activeInHierarchy ? "" : "(关)"));
        }
        Log("站位 4 米内的非建筑物体 " + nearR.Count + " : " + string.Join("; ", nearR.Take(30)));

        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, ul);
        var dog = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ul);
        dog.transform.SetParent(root.transform, false);
        dog.transform.position = home;
        Vector3 toSt = st - home; toSt.y = 0f; if (toSt.sqrMagnitude > 0.01f) dog.transform.rotation = Quaternion.LookRotation(toSt);
        var brain = dog.GetComponent<DogBrain>();
        brain.home = home; brain.areaRadius = rad; brain.floorY = fy;
        brain.gridOrigin = go; brain.gridCell = cell; brain.gridW = n; brain.gridH = n; brain.walk = walk;
        var clr = new byte[n * n]; for (int k = 0; k < n * n; k++) clr[k] = (byte)Mathf.Clamp(dist[k], 0, 255);
        brain.clear = clr;                                                                // 12-14：鼻尖 / 屁股不进墙用
        // 障碍高度（2 厘米一级）：狗顶到矮的（花池沿、井台、台阶）就跳过去，高的（墙）扑上去够一下。屋檐不算（只取 1.5 米以下最高的碰撞面）
        var obst = new byte[n * n]; int nLow = 0, nHigh = 0;
        for (int k = 0; k < n * n; k++)
        {
            if (ok[k]) continue;
            var c = new Vector3(go.x + (k % n + 0.5f) * cell, fy, go.z + (k / n + 0.5f) * cell);
            float top = fy;
            foreach (var h in Physics.RaycastAll(new Vector3(c.x, fy + 1.5f, c.z), Vector3.down, 2.0f, ~(1 << 2), QueryTriggerInteraction.Ignore)) if (h.point.y > top) top = h.point.y;
            float hh = top - fy; obst[k] = (byte)Mathf.Clamp(Mathf.RoundToInt(hh / 0.02f), 0, 254);
            if (hh > 0.08f && hh <= 0.6f) nLow++; else if (hh > 0.6f) nHigh++;
        }
        brain.obstH = obst;
        Log("OBST 矮障碍格 " + nLow + "（≤0.6 m，能跳）高障碍格 " + nHigh);

        // 看不见的地面（只给球落地、狗贴地用；Ignore Raycast 层，不挡别的射线）
        var fl = new GameObject("狗活动区地面（不可见）"); fl.transform.SetParent(root.transform, false);
        fl.transform.position = new Vector3(st.x, fy - 0.05f, st.z); fl.layer = 2;
        var bc = fl.AddComponent<BoxCollider>(); bc.size = new Vector3(R * 2f + 2f, 0.1f, R * 2f + 2f);

        // 球：浮在站位右前方，伸手就够得着
        var pm = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(D + "Materials/球弹性.physicMaterial");
        if (!pm) { pm = new PhysicMaterial("球弹性") { bounciness = 0.45f, dynamicFriction = 0.5f, staticFriction = 0.6f, bounceCombine = PhysicMaterialCombine.Maximum }; AssetDatabase.CreateAsset(pm, D + "Materials/球弹性.physicMaterial"); }
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); ball.name = "球"; ball.transform.SetParent(root.transform, false);
        ball.transform.localScale = Vector3.one * BallR * 2f;
        ball.transform.position = new Vector3(st.x, fy + 0.95f, st.z) + right * 0.45f + fwd * 0.35f;
        var br = ball.GetComponent<MeshRenderer>(); br.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(D + "Materials/球.mat"); br.shadowCastingMode = ShadowCastingMode.Off;
        ball.GetComponent<SphereCollider>().sharedMaterial = pm;
        var rb = ball.AddComponent<Rigidbody>(); rb.mass = 0.06f; rb.drag = 0.15f; rb.angularDrag = 0.6f; rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var db = ball.AddComponent<DogBall>(); db.areaCenter = new Vector3(st.x, fy, st.z); db.areaRadius = R;
        if (court.HasValue) { db.areaCenter = new Vector3(court.Value.x, fy, court.Value.z); db.courtRadius = courtR; }
        brain.ball = db;

        Log("dog " + home.ToString("F2") + " ball " + ball.transform.position.ToString("F2") + " @" + ul.name);
        return root;
    }
}
