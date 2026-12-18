// 全剧排练（序、①…⑤ 共 32 场）：读 C:/dsc_work/act1/plan/planu.json + Assets/DscRehearsal/A1_<JK>.fbx（Blender pack3 出的：第十六版人物 + 该角色要用的动作）
// 在 Temple 场景里（只在内存里，不存盘）按剧本时间把人摆出来：走位、动作片段淡入淡出、按配音逐帧口型、心情、看说话的人；
// DscRig16 做脚 IK/平衡/视线，DscRig16Late 做次级动力学/表情。游客站位逐帧出图 + 右上角说话人特写。
// 批处理：-executeMethod DscRehearsal.Batch -rhout=C:/dsc_work/act1/unity [-rhfps=30] [-rhscenes=ZW01,ZW02] [-rhrender=1] [-rhsave=1]
// -rhsave=1：另存一个附加场景 Assets/DscRehearsal/排练_全剧.unity（只含排练人物 + 每场 DscRehearsalPlayer + 导演），
//   和 Temple/unitylatest 一起打开即可在 Play 模式里按场演（配音是 3D 声源，从说话人头部发出）。不改 Temple/unitylatest。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using DscRh;

public static class DscRehearsal
{
    // 12-18：-rhdir / -rhpack 可另指（试验时用单独目录，不碰正式的 Assets/DscRehearsal 和 pack）
    static string _dir, _pack;
    static string Dir => _dir ??= Arg("-rhdir", "Assets/DscRehearsal/");
    static string PackDir => _pack ??= Arg("-rhpack", "C:/dsc_work/act1/pack/");
    const string PlanPath = "C:/dsc_work/act1/plan/planu.json";
    const string VoiceSrc = "C:/3DProjects/DengShichang/配音全剧_20261214/";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";
    const string AddScene = "Assets/Temple/Scenes/unitylatest.unity";
    static readonly string[] HideRoots = { "走位_1211", "邓世昌走位动作_1213" };
    const string TourRoot = "导览_1211";

    [Serializable] class JMat { public string name, tex; public float r, g, b, a; }
    [Serializable] class JMats { public JMat[] mats; }
    [Serializable] class JStat { public string clip; public float speed, sec; }
    [Serializable] class JPack { public string jk; public JStat[] stats; }

    static readonly StringBuilder L = new StringBuilder();
    static void Log(string s) { L.AppendLine(DateTime.Now.ToString("HH:mm:ss ") + s); Debug.Log("DSC_RH " + s); }
    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string Arg(string k, string d) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k + "=")) return a.Substring(k.Length + 1); return d; }
    static string outDir;

    [MenuItem("DSC/排练/全剧出图")]
    public static void Batch()
    {
        outDir = Arg("-rhout", "C:/dsc_work/act1/unity");
        Directory.CreateDirectory(outDir);
        int code = 1;
        try { code = Run(int.Parse(Arg("-rhfps", "30")), Arg("-rhscenes", ""), Arg("-rhrender", "1") == "1"); }
        catch (Exception e) { Log("EXCEPTION " + e); }
        DscRig16.manualClock = false;
        File.WriteAllText(outDir + "/build.txt", L.ToString(), new UTF8Encoding(false));
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    // ---------- 导入 ----------
    static void Import(JPlan plan)
    {
        Directory.CreateDirectory(Dir);
        foreach (var a in plan.actors)
        {
            foreach (var suf in new[] { ".fbx", "_x.fbx" })
            {
                var src = PackDir + "A1_" + a.jk + suf; var dst = Dir + "A1_" + a.jk + suf;
                if (!File.Exists(src)) continue;
                if (!File.Exists(dst) || File.GetLastWriteTime(dst) < File.GetLastWriteTime(src)) { File.Copy(src, dst, true); Log("拷入 " + dst); }
            }
            {   // 12-18 穿模：pack3 gnbake 出的衣服形态键逐帧权重；打包没出就删掉旧的（避免对不上新 FBX）
                var src = PackDir + "A1_" + a.jk + "_gb.json"; var dst = Dir + "A1_" + a.jk + "_gb.json";
                if (File.Exists(src)) { if (!File.Exists(dst) || File.GetLastWriteTime(dst) < File.GetLastWriteTime(src)) { File.Copy(src, dst, true); Log("拷入 " + dst); } }
                else if (File.Exists(dst)) { AssetDatabase.DeleteAsset(dst); Log("删旧 " + dst); }
            }
        }
        AssetDatabase.Refresh();
        var loops = new HashSet<string> { plan.idle, "RB-walk_loop" };
        foreach (var p in Directory.GetFiles(Dir, "A1_*.fbx"))
        {
            var path = p.Replace('\\', '/');
            var mi = AssetImporter.GetAtPath(path) as ModelImporter; if (!mi) continue;
            bool need = mi.animationType != ModelImporterAnimationType.Generic || !mi.preserveHierarchy || !mi.importBlendShapes || mi.clipAnimations.Length == 0 || mi.importNormals != ModelImporterNormals.Import || mi.importBlendShapeNormals != ModelImporterNormals.None;
            if (!need) continue;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true; mi.importBlendShapes = true; mi.preserveHierarchy = true;
            // 法线用 Blender 导出的；表情键不重算法线（混元头是碎岛，Unity 按岛各算各的，表情一动脸上就一块块明暗不一+黑裂纹）
            mi.importNormals = ModelImporterNormals.Import; mi.importBlendShapeNormals = ModelImporterNormals.None;
            mi.animationCompression = ModelImporterAnimationCompression.Off;
            var list = new List<ModelImporterClipAnimation>();
            foreach (var d in mi.defaultClipAnimations)
            {
                var n = d.takeName; int bar = n.LastIndexOf('|');
                d.name = bar >= 0 ? n.Substring(bar + 1) : n; d.loopTime = loops.Contains(d.name);
                list.Add(d);
            }
            mi.clipAnimations = list.ToArray();
            mi.SaveAndReimport();
            Log("导入设置 " + Path.GetFileName(path) + " 片段 " + list.Count);
        }
    }

    static readonly Dictionary<string, Dictionary<string, Material>> MatCache = new Dictionary<string, Dictionary<string, Material>>();
    static readonly System.Text.RegularExpressions.Regex SkinTex = new System.Text.RegularExpressions.Regex(@"^Material_0|Body\.|颈|[Hh]ead|[Ss]kin|皮肤|脸");
    static readonly System.Text.RegularExpressions.Regex Cut = new System.Text.RegularExpressions.Regex(@"[Hh]air|eyelash|[Ee]yebrow|lash|brow|辫|发|睫|眉");
    static Dictionary<string, Material> MatsFor(string jk)
    {
        if (MatCache.TryGetValue(jk, out var hit)) return hit;
        var map = new Dictionary<string, Material>();
        var jp = PackDir + "A1_" + jk + ".mat.json";
        if (!File.Exists(jp)) { Log("WARN 没有材质表 " + jp); return MatCache[jk] = map; }
        var jm = JsonUtility.FromJson<JMats>(File.ReadAllText(jp));
        var tdir = Dir + "Tex/" + jk + "/"; var mdir = Dir + "Mat/" + jk + "/";
        Directory.CreateDirectory(tdir); Directory.CreateDirectory(mdir);
        foreach (var m in jm.mats) if (!string.IsNullOrEmpty(m.tex) && File.Exists(m.tex))
            {
                var dst = tdir + Path.GetFileName(m.tex);
                if (!File.Exists(dst) || File.GetLastWriteTime(dst) < File.GetLastWriteTime(m.tex)) File.Copy(m.tex, dst, true);
            }
        AssetDatabase.Refresh();
        // 贴图导入：头/皮肤贴图 4096 起，默认 2048 会缩小，UV 岛之间没留边就渗出底色（脸上一道道裂纹）；皮肤贴图不做 mipmap、不压缩
        foreach (var m in jm.mats) if (!string.IsNullOrEmpty(m.tex))
            {
                var ti = AssetImporter.GetAtPath(tdir + Path.GetFileName(m.tex)) as TextureImporter; if (!ti) continue;
                bool skin = SkinTex.IsMatch(m.name);
                bool dirty = ti.maxTextureSize != 8192 || (skin && (ti.mipmapEnabled || ti.textureCompression != TextureImporterCompression.Uncompressed));
                if (!dirty) continue;
                ti.maxTextureSize = 8192;
                if (skin) { ti.mipmapEnabled = false; ti.textureCompression = TextureImporterCompression.Uncompressed; }
                foreach (var plat in new[] { "Standalone", "Android" })
                {
                    var ps = ti.GetPlatformTextureSettings(plat); ps.overridden = true; ps.maxTextureSize = 8192;
                    if (skin) ps.format = TextureImporterFormat.RGBA32;
                    ti.SetPlatformTextureSettings(ps);
                }
                ti.SaveAndReimport();
            }
        var sh = Shader.Find("Universal Render Pipeline/Lit"); int nt = 0, nc = 0, ntr = 0;
        foreach (var m in jm.mats)
        {
            var safe = new string(m.name.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_').ToArray());
            var path = mdir + safe + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = sh;
            mat.SetColor("_BaseColor", new Color(m.r, m.g, m.b, 1f).gamma);   // Blender 里是线性值
            mat.SetFloat("_Smoothness", 0.15f);
            Texture2D tex = null; string tpath = null;
            if (!string.IsNullOrEmpty(m.tex)) { tpath = tdir + Path.GetFileName(m.tex); tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tpath); }
            mat.SetTexture("_BaseMap", tex); if (tex) { mat.SetColor("_BaseColor", Color.white); nt++; }
            // 头发/睫毛/眉毛卡片：贴图带透明就用镂空（皮肤一律不透明，DscRig16Late 也会再强制一遍）
            bool cut = false;
            if (tex && Cut.IsMatch(m.name)) { var ti = AssetImporter.GetAtPath(tpath) as TextureImporter; cut = ti && ti.DoesSourceTextureHaveAlpha(); }
            mat.SetFloat("_AlphaClip", cut ? 1f : 0f); mat.SetFloat("_Cutoff", .45f);
            if (cut) { mat.EnableKeyword("_ALPHATEST_ON"); mat.SetFloat("_Cull", 0f); nc++; } else mat.DisableKeyword("_ALPHATEST_ON");
            // 12-18 白膜：Blender 里是半透明（漫反射/透明混合，如腰间透明夹子）→ URP 透明，不再是不透明灰白
            bool trans = !cut && m.a > .01f && m.a < .99f;
            if (trans)
            {
                var bc = mat.GetColor("_BaseColor"); bc.a = m.a; mat.SetColor("_BaseColor", bc);
                mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f); mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent; ntr++;
            }
            else
            {
                mat.SetFloat("_Surface", 0f); mat.SetOverrideTag("RenderType", cut ? "TransparentCutout" : "Opaque");
                mat.SetFloat("_SrcBlend", (float)BlendMode.One); mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); mat.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f); mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = cut ? (int)RenderQueue.AlphaTest : -1;
            }
            EditorUtility.SetDirty(mat);
            map[m.name] = mat;
        }
        AssetDatabase.SaveAssets();
        Log("材质 " + jk + " " + map.Count + "（带贴图 " + nt + "，镂空 " + nc + "，半透明 " + ntr + "）");
        return MatCache[jk] = map;
    }
    static string BaseName(string n) { int i = n.LastIndexOf('.'); return i > 0 && int.TryParse(n.Substring(i + 1), out _) ? n.Substring(0, i) : n; }

    static Transform FindDeep(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; } return null; }

    static int SceneMoment(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0;
        switch (id[0]) { case '②': return 1; case '③': return 2; case '④': return 3; case '⑤': return 4; default: return 0; }
    }
    static List<(GameObject go, int moment)> TourProps(GameObject tour)
    {
        var res = new List<(GameObject, int)>();
        if (!tour) return res;
        foreach (var mb in tour.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (!mb || mb.GetType().Name != "TourProp") continue;
            var fi = mb.GetType().GetField("moment", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            int m = -1; if (fi != null) { try { m = Convert.ToInt32(fi.GetValue(mb)); } catch { } }
            res.Add((mb.gameObject, m));
        }
        return res;
    }

    // ---------- 演员 ----------
    static DscRehearsalPlayer.Actor Spawn(JPlan plan, JScene sc, string jk, Transform parent, Scene ul)
    {
        var fbx = Dir + "A1_" + jk + ".fbx";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (!prefab) { Log("ERR 没有 " + fbx); return null; }
        var a = new DscRehearsalPlayer.Actor { jk = jk, name = plan.actors.First(x => x.jk == jk).name };
        var root = new GameObject(a.name + "（" + jk + "）"); root.transform.SetParent(parent, false); a.root = root.transform;
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ul);
        model.transform.SetParent(root.transform, false); a.model = model.transform;
        var an = model.GetComponent<Animator>(); if (an) an.enabled = false;
        var mm = MatsFor(jk); int nsw = 0, nmiss = 0;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name.Contains("碰撞")) { r.enabled = false; continue; }
            r.shadowCastingMode = ShadowCastingMode.On;
            var ms = r.sharedMaterials;
            for (int k = 0; k < ms.Length; k++)
            {
                if (!ms[k]) continue; var n = ms[k].name;
                if (mm.TryGetValue(n, out var nm) || mm.TryGetValue(BaseName(n), out nm)) { ms[k] = nm; nsw++; }
                else { var h2 = mm.Keys.FirstOrDefault(k2 => BaseName(k2) == BaseName(n)); if (h2 != null) { ms[k] = mm[h2]; nsw++; } else nmiss++; }
            }
            r.sharedMaterials = ms;
        }
        var byName = new Dictionary<string, AnimationClip>();
        foreach (var f in new[] { fbx, Dir + "A1_" + jk + "_x.fbx" })   // 动作在 _x 包里（只有骨架），老打包的在主 FBX 里
            if (File.Exists(f)) foreach (var c in AssetDatabase.LoadAllAssetsAtPath(f).OfType<AnimationClip>()) if (!c.name.StartsWith("__preview")) byName[c.name] = c;
        a.clips = byName.Values.ToList();
        a.gb = AssetDatabase.LoadAssetAtPath<TextAsset>(Dir + "A1_" + jk + "_gb.json");   // 12-18 穿模：衣服形态键逐帧权重（没有就是 null）
        var pj = PackDir + "A1_" + jk + ".json";
        if (File.Exists(pj)) { var pk = JsonUtility.FromJson<JPack>(File.ReadAllText(pj)); var w = pk.stats?.FirstOrDefault(s => s.clip == "RB-walk_loop"); if (w != null && w.speed > .3f) a.walkSpeed = w.speed; }
        // 正前方 = 髋部左右连线的法线，对到 root 的 +Z
        {   // 绑定姿势下记下头的「上」「前」（扶正歪头用），必须在套待机动作之前
            var hd = FindDeep(model.transform, "head"); var tl0 = FindDeep(model.transform, "thigh_l"); var tr0 = FindDeep(model.transform, "thigh_r");
            if (hd && tl0 && tr0) { var r0 = tr0.position - tl0.position; r0.y = 0; var f0 = Vector3.Cross(r0, Vector3.up).normalized; a.headT = hd; a.hUpL = hd.InverseTransformDirection(Vector3.up); a.hFwdL = hd.InverseTransformDirection(f0); }
        }
        if (byName.TryGetValue(plan.idle, out var idle)) idle.SampleAnimation(model, 0f);
        var tl = FindDeep(model.transform, "thigh_l"); var tr = FindDeep(model.transform, "thigh_r");
        if (tl && tr) { var rr = tr.position - tl.position; rr.y = 0; var fw = Vector3.Cross(rr, Vector3.up); a.yawOffset = -Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg; }
        model.transform.localRotation = Quaternion.Euler(0, a.yawOffset, 0);
        // 人物等比：按年龄/性别的目标身高缩放（宗祠 1:1 米制），走路速度跟着缩
        var ja = plan.actors.FirstOrDefault(x => x.jk == jk);
        float sc_ = ja != null && ja.scale > .3f && ja.scale < 2f ? ja.scale : 1f;
        model.transform.localScale = Vector3.one * sc_; a.walkSpeed *= sc_;
        var st = sc.start.FirstOrDefault(s => s.jk == jk);
        if (st != null) { var p = new Vector3(st.x, DscRehearsalPlayer.Ground(st.x, st.z, sc.y0), st.z); root.transform.SetPositionAndRotation(p, Quaternion.Euler(0, st.yaw, 0)); }
        a.rig = model.AddComponent<DscRig16>();
        if (!a.rig.ok && !a.rig.Bind()) { Log("ERR " + jk + " DscRig16 绑不上"); }
        var late = model.GetComponent<DscRig16Late>();
        // 配音声源：挂在头上，3D
        var head = a.rig && a.rig.head ? a.rig.head : model.transform;
        var vs = new GameObject("配音").AddComponent<AudioSource>(); vs.transform.SetParent(head, false);
        vs.playOnAwake = false; vs.spatialBlend = 1f; vs.minDistance = 1.2f; vs.maxDistance = 25f; vs.rolloffMode = AudioRolloffMode.Linear; a.voice = vs;
        var lines = sc.lines.Where(l => l.actor == jk).ToList();
        var miss = lines.SelectMany(l => l.clips ?? new JClip[0]).Select(c => c.clip).Where(c => !byName.ContainsKey(c)).Distinct().ToList();
        Log($"  {a.name} {jk} 材质换上 {nsw} 没对上 {nmiss} 片段 {a.clips.Count}{(miss.Count > 0 ? " 缺 " + string.Join(",", miss) : "")} 走路 {F(a.walkSpeed)} m/s 缩放 {F(sc_)}"
            + (late ? " | " + late.status.Replace("\n", " | ") : ""));
        return a;
    }

    static readonly Dictionary<string, AudioClip> VoiceCache = new Dictionary<string, AudioClip>();
    static AudioClip Voice(string wav)
    {
        if (string.IsNullOrEmpty(wav) || !File.Exists(wav)) return null;
        if (VoiceCache.TryGetValue(wav, out var c)) return c;
        var dst = Dir + "Voice/" + Path.GetFileName(wav);
        Directory.CreateDirectory(Dir + "Voice");
        if (!File.Exists(dst)) { File.Copy(wav, dst, true); AssetDatabase.ImportAsset(dst); }
        var ai = AssetImporter.GetAtPath(dst) as AudioImporter;
        if (ai && !ai.forceToMono) { ai.forceToMono = true; var s = ai.defaultSampleSettings; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = .6f; s.loadType = AudioClipLoadType.CompressedInMemory; ai.defaultSampleSettings = s; ai.SaveAndReimport(); }
        return VoiceCache[wav] = AssetDatabase.LoadAssetAtPath<AudioClip>(dst);
    }

    // ---------- 主流程 ----------
    static GameObject BuildGroup(JPlan plan, JScene sc, Transform parent, Scene ul, TextAsset planAsset, out DscRehearsalPlayer pl)
    {
        var grp = new GameObject(sc.no + " " + sc.id + " " + sc.title); grp.transform.SetParent(parent, false);
        pl = grp.AddComponent<DscRehearsalPlayer>(); pl.plan = planAsset; pl.sceneNo = sc.no;
        foreach (var jk in sc.cast) { var a = Spawn(plan, sc, jk, grp.transform, ul); if (a != null) pl.actors.Add(a); }
        pl.lineAudio = sc.lines.Select(l => Voice(l.wav)).ToList();
        return grp;
    }

    static int Run(int fps, string only, bool render)
    {
        if (!File.Exists(PlanPath)) { Log("ERR 没有 " + PlanPath); return 1; }
        var plan = JsonUtility.FromJson<JPlan>(File.ReadAllText(PlanPath, Encoding.UTF8));
        var want = string.IsNullOrEmpty(only) ? null : new HashSet<string>(only.Split(','));
        bool save = Arg("-rhsave", "0") == "1";
        Log($"场次 {plan.scenes.Length} 角色 {plan.actors.Length} fps {fps}" + (want != null ? " 只出 " + only : "") + (save ? " 另存附加场景" : "") + " 骨骼权重 " + QualitySettings.skinWeights + "（画质 " + QualitySettings.names[QualitySettings.GetQualityLevel()] + "）");
        Import(plan);
        Directory.CreateDirectory(Dir);
        File.Copy(PlanPath, Dir + "planu.json", true); AssetDatabase.ImportAsset(Dir + "planu.json");
        var planAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(Dir + "planu.json");
        var temple = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var ul = EditorSceneManager.OpenScene(AddScene, OpenSceneMode.Additive);
        foreach (var s in new[] { temple, ul }) foreach (var g in s.GetRootGameObjects()) if (HideRoots.Contains(g.name)) { g.SetActive(false); Log("隐藏 " + g.name); }
        var tour = ul.GetRootGameObjects().FirstOrDefault(g => g.name == TourRoot) ?? temple.GetRootGameObjects().FirstOrDefault(g => g.name == TourRoot);
        if (tour) foreach (var r in tour.GetComponentsInChildren<Renderer>(true)) if (r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.StartsWith("DscTour/")) r.enabled = false;
        var tps = TourProps(tour);
        Log("地面碰撞体 +" + DscRehearsalPlayer.EnsureColliders());
        var root = new GameObject("排练_" + DateTime.Now.ToString("MMdd")) { hideFlags = HideFlags.DontSave };
        SceneManager.MoveGameObjectToScene(root, ul);

        var cam = new GameObject("rh_cam").AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = 75f; cam.nearClipPlane = .05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None;
        var close = new GameObject("rh_close").AddComponent<Camera>(); close.enabled = false; close.fieldOfView = 24f; close.nearClipPlane = .7f; close.farClipPlane = 50f; close.stereoTargetEye = StereoTargetEyeMask.None;
        cam.gameObject.hideFlags = close.gameObject.hideFlags = HideFlags.DontSave;
        int W = 1280, H = 720, CW = 320, CH = 320;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 }; var rtc = new RenderTexture(CW, CH, 24) { antiAliasing = 4 };
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); var texc = new Texture2D(CW, CH, TextureFormat.RGB24, false);
        var meta = new StringBuilder("scene\tid\tframes\tfps\tdur\n");
        DscRig16.manualClock = true;
        foreach (var sc in plan.scenes)
        {
            if (!render || (want != null && !want.Contains(sc.no))) continue;
            int mo = SceneMoment(sc.id);
            foreach (var (go, m) in tps) go.SetActive(m < 0 || m == mo);
            Log($"== {sc.no} {sc.id} {sc.title} 时长 {F(sc.dur)} s 人物 {string.Join(",", sc.cast)}");
            var grp = BuildGroup(plan, sc, root.transform, ul, planAsset, out var pl);
            Physics.SyncTransforms();
            var visitor = new Vector3(sc.sx, DscRehearsalPlayer.Ground(sc.sx, sc.sz, sc.y0) + 1.6f, sc.sz);
            cam.transform.SetPositionAndRotation(visitor, Quaternion.Euler(8f, sc.sface, 0));
            pl.visitor = cam.transform;
            pl.Restart();
            var dir = Path.Combine(outDir, "frames", sc.no);
            if (Directory.Exists(dir)) foreach (var fp in Directory.GetFiles(dir, "*.jpg")) File.Delete(fp);
            Directory.CreateDirectory(dir);
            int n = Mathf.CeilToInt(sc.dur * fps); float dt = 1f / fps; var t0 = DateTime.Now;
            float worstFoot = 0, worstCom = 9, worstMs = 0; int nan = 0;
            var metrics = new StringBuilder("t,actor,footErr,comMargin,ms,speaking\n");
            for (int i = -fps; i < n; i++)   // 先预热 1 秒（次级动力学落定）
            {
                float t = Mathf.Max(0, i * dt); DscRig16.clock = i * dt;
                pl.Evaluate(t, dt, false);
                Physics.SyncTransforms();
                foreach (var a in pl.actors) if (a.root.gameObject.activeSelf && a.rig && a.rig.ok) { a.rig.Tick(dt); a.rig.GetComponent<DscRig16Late>().Tick(dt); }
                if (i < 0) continue;
                var sp = pl.Speaking(t);
                foreach (var a in pl.actors)
                {
                    if (!a.root.gameObject.activeSelf || !a.rig || !a.rig.ok) continue;
                    var r = a.rig; var lt = r.GetComponent<DscRig16Late>(); bool bad = float.IsNaN(r.com.x) || float.IsNaN(r.head.position.x); if (bad) nan++;
                    worstFoot = Mathf.Max(worstFoot, r.footErr); if (!r.seated) worstCom = Mathf.Min(worstCom, r.comMargin); worstMs = Mathf.Max(worstMs, (float)(r.lastMs + lt.lastMs));
                    if (i % fps == 0) metrics.AppendLine(string.Join(",", F(t), a.jk, r.footErr.ToString("F4"), r.comMargin.ToString("F3"), (r.lastMs + lt.lastMs).ToString("F2"), sp != null && sp.actor == a.jk ? "1" : "0"));
                }
                var who = sp ?? pl.LastSpeaker; var face = who != null ? pl.Find(who.actor) : null;
                if (face != null && (!face.root.gameObject.activeSelf || !face.rig || !face.rig.ok)) face = null;
                Capture(cam, rt, tex, pl.actors, face, close, rtc, texc, Path.Combine(dir, i.ToString("00000") + ".jpg"));
            }
            float secs = (float)(DateTime.Now - t0).TotalSeconds;
            Log($"   出图 {n} 帧 {F(secs)} s；脚误差最大 {worstFoot:F3} m，重心裕量最小 {worstCom:F3} m，单人单帧最慢 {worstMs:F2} ms，NaN {nan}");
            File.WriteAllText(Path.Combine(dir, "_metrics.csv"), metrics.ToString(), new UTF8Encoding(false));
            meta.AppendLine($"{sc.no}\t{sc.id}\t{n}\t{fps}\t{F(sc.dur)}");
            Object.DestroyImmediate(grp);
            File.WriteAllText(outDir + "/build.txt", L.ToString(), new UTF8Encoding(false));
        }
        if (render) File.WriteAllText(Path.Combine(outDir, "frames", "_frames.tsv"), meta.ToString(), new UTF8Encoding(false));
        DscRig16.manualClock = false;
        Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(close.gameObject);
        rt.Release(); rtc.Release();
        if (save) SaveScene(plan, ul, planAsset, tps);
        Object.DestroyImmediate(root);
        Log("DONE");
        return 0;
    }

    // 另存附加场景：所有场（或 -rhscenes 指定的）各一组，默认都关着，导演按顺序开
    static void SaveScene(JPlan plan, Scene ul, TextAsset planAsset, List<(GameObject go, int moment)> tps)
    {
        var path = Dir + "排练_全剧.unity";
        var want = Arg("-rhscenes", ""); var only = string.IsNullOrEmpty(want) ? null : new HashSet<string>(want.Split(','));
        var sc2 = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        var root = new GameObject("排练_全剧（" + DateTime.Now.ToString("MMdd") + "）");
        SceneManager.MoveGameObjectToScene(root, sc2);
        var dir = root.AddComponent<DscRehearsalDirector>();
        int n = 0;
        foreach (var sc in plan.scenes)
        {
            if (only != null && !only.Contains(sc.no)) continue;
            foreach (var (go, m) in tps) go.SetActive(m < 0 || m == SceneMoment(sc.id));
            var grp = BuildGroup(plan, sc, root.transform, ul, planAsset, out var pl);
            dir.scenes.Add(pl); dir.moments.Add(SceneMoment(sc.id));
            grp.SetActive(false); n++;
        }
        EditorSceneManager.MarkSceneDirty(sc2);
        if (EditorSceneManager.SaveScene(sc2, path)) Log("另存附加场景 " + path + "（" + n + " 场）");
        else Log("ERR 另存附加场景失败 " + path);
    }

    // 批处理模式蒙皮不刷新：每帧 BakeMesh 成临时网格再渲染
    static void Capture(Camera cam, RenderTexture rt, Texture2D tex, List<DscRehearsalPlayer.Actor> acts, DscRehearsalPlayer.Actor face, Camera close, RenderTexture rtc, Texture2D texc, string path)
    {
        var tmp = new List<GameObject>(); var off = new List<SkinnedMeshRenderer>();
        foreach (var a in acts)
        {
            if (!a.root || !a.root.gameObject.activeInHierarchy || !a.model) continue;
            foreach (var s in a.model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!s.enabled || !s.gameObject.activeInHierarchy || !s.sharedMesh) continue;
                var m = new Mesh { indexFormat = IndexFormat.UInt32 }; s.BakeMesh(m, true);
                var g = new GameObject("bake") { hideFlags = HideFlags.DontSave }; g.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation);
                g.AddComponent<MeshFilter>().sharedMesh = m; var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterials = s.sharedMaterials; mr.shadowCastingMode = s.shadowCastingMode;
                tmp.Add(g); s.enabled = false; off.Add(s);
            }
        }
        cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        if (face != null && face.rig.head)
        {
            var h = face.rig.head.position + Vector3.up * .02f; var fw = face.root.forward;
            close.transform.position = h + fw * .95f + Vector3.up * .03f; close.transform.LookAt(h - Vector3.up * .02f);
            close.targetTexture = rtc; close.Render(); RenderTexture.active = rtc;
            texc.ReadPixels(new Rect(0, 0, rtc.width, rtc.height), 0, 0);
            int x0 = rt.width - rtc.width - 12, y0 = rt.height - rtc.height - 12;
            tex.SetPixels(x0 - 3, y0 - 3, rtc.width + 6, rtc.height + 6, Enumerable.Repeat(new Color(.95f, .9f, .75f), (rtc.width + 6) * (rtc.height + 6)).ToArray());
            tex.SetPixels(x0, y0, rtc.width, rtc.height, texc.GetPixels());
            close.targetTexture = null;
        }
        tex.Apply(); File.WriteAllBytes(path, tex.EncodeToJPG(88));
        RenderTexture.active = null; cam.targetTexture = null;
        foreach (var g in tmp) { Object.DestroyImmediate(g.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(g); }
        foreach (var s in off) s.enabled = true;
    }
}
