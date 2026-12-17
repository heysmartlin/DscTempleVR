// 邓世昌走位+动作 12-13（程序驱动版）：读 Assets/DscZouwei/plan/plan.json + ZWnn.bytes（Python 规划好的逐帧通道）
// + Assets/DscZouwei/DSC/DSC_Cxx.fbx → 在 unitylatest 里建「邓世昌走位动作_1213」（EditorOnly，不进包）：每场一组，
// 邓世昌按规划走（脚踩落脚点、上下台阶）、坐、拿放道具、看人。道具：程序生成的小方块/圆柱 + 导览里现成的几件（复制一份来动）。
// 其他角色仍用「走位_1211」里的胶囊（同场一起显示，邓世昌的胶囊隐藏）。只存 unitylatest，不碰 Temple / 导览 / FieldMode。
// 菜单：DSC/邓世昌走位动作/…   选中某场的「邓世昌」物体，勾 playing 就在编辑器里播。
// 批处理：-executeMethod DscActorBuild.Batch -zdout=<目录> [-zdscenes=ZW01,ZW05] [-zdfps=10] [-zdrender=0]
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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class DscActorBuild
{
    const string Dir = "Assets/DscZouwei/";
    const string DscDir = Dir + "DSC/";
    const string PlanDir = Dir + "plan/";
    const string PropMatDir = Dir + "Mat/道具/";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";
    const string AddScene = "Assets/Temple/Scenes/unitylatest.unity";
    public const string RootName = "邓世昌走位动作_1213";
    const string ZwRoot = "走位_1211";
    const string TourRoot = "导览_1211";

    [Serializable] class JEv { public float t; public string m; public float x, y, z, yaw; }
    [Serializable] class JProp { public string name, shape, src; public float[] size, color; public JEv[] ev; }
    [Serializable] class JLine { public int no; public string role, say; public float t0, t1; }
    [Serializable] class JPS { public string no, id, card; public float dur, sx, sz, sface, y0, eye_y; public int frames; public bool sit; public string[] clips; public JProp[] props; public JLine[] lines; }
    [Serializable] class JPlan { public float fps; public int nch; public string idle; public JPS[] scenes; }
    [Serializable] class JMat { public string name, tex; public float r, g, b, a; }
    [Serializable] class JMats { public JMat[] mats; }

    // 打包时导出的材质对照表 → URP Lit 材质（贴图拷进 DSC/Tex/<卡>/）。FBX 里嵌不进贴图，所以走这条路。
    static readonly Dictionary<string, Dictionary<string, Material>> MatCache = new Dictionary<string, Dictionary<string, Material>>();
    static Dictionary<string, Material> MatsFor(string card)
    {
        if (MatCache.TryGetValue(card, out var hit)) return hit;
        var map = new Dictionary<string, Material>();
        var jp = DscDir + "DSC_" + card + ".mat.json";
        if (!File.Exists(jp)) { Log("WARN 没有材质表 " + jp); return MatCache[card] = map; }
        var jm = JsonUtility.FromJson<JMats>(File.ReadAllText(jp));
        var tdir = DscDir + "Tex/" + card + "/"; var mdir = DscDir + "Mat/" + card + "/";
        Directory.CreateDirectory(tdir); Directory.CreateDirectory(mdir);
        foreach (var m in jm.mats) if (!string.IsNullOrEmpty(m.tex) && File.Exists(m.tex))
            {
                var dst = tdir + Path.GetFileName(m.tex);
                if (!File.Exists(dst) || File.GetLastWriteTime(dst) < File.GetLastWriteTime(m.tex)) File.Copy(m.tex, dst, true);
            }
        AssetDatabase.Refresh();
        var sh = Shader.Find("Universal Render Pipeline/Lit"); int nt = 0;
        foreach (var m in jm.mats)
        {
            var safe = new string(m.name.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_').ToArray());
            var path = mdir + safe + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = sh;
            mat.SetColor("_BaseColor", new Color(m.r, m.g, m.b, 1f));
            mat.SetFloat("_Smoothness", 0.15f);
            Texture2D tex = null;
            if (!string.IsNullOrEmpty(m.tex)) tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tdir + Path.GetFileName(m.tex));
            mat.SetTexture("_BaseMap", tex); if (tex) { mat.SetColor("_BaseColor", Color.white); nt++; }
            EditorUtility.SetDirty(mat);
            map[m.name] = mat;
        }
        AssetDatabase.SaveAssets();
        Log("materials " + card + " " + map.Count + "（带贴图 " + nt + "）");
        return MatCache[card] = map;
    }
    static string BaseName(string n) { int i = n.LastIndexOf('.'); return i > 0 && int.TryParse(n.Substring(i + 1), out _) ? n.Substring(0, i) : n; }

    // 程序生成道具的材质（按颜色存成资源，存场景不丢）
    static readonly Dictionary<string, Material> PropMats = new Dictionary<string, Material>();
    static Material PropMat(float[] c)
    {
        var col = new Color(c != null && c.Length > 0 ? c[0] : 0.6f, c != null && c.Length > 1 ? c[1] : 0.5f, c != null && c.Length > 2 ? c[2] : 0.4f, 1f);
        var key = ColorUtility.ToHtmlStringRGB(col);
        if (PropMats.TryGetValue(key, out var m)) return m;
        Directory.CreateDirectory(PropMatDir);
        var path = PropMatDir + "prop_" + key + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh; m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", 0.1f); m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
        return PropMats[key] = m;
    }

    static readonly StringBuilder L = new StringBuilder();
    static void Log(string s) { L.AppendLine(s); Debug.Log("DSC_ZD " + s); }
    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }

    [MenuItem("DSC/邓世昌走位动作/重新搭建（不出录像）")]
    static void Menu() { L.Clear(); Build(null, null, 10, false); }

    [MenuItem("DSC/邓世昌走位动作/只显示选中的那一场")]
    static void ShowOnly()
    {
        var sel = Selection.activeGameObject; if (!sel) return;
        var t = sel.transform; while (t.parent && t.parent.name != RootName) t = t.parent;
        if (!t.parent) return;
        foreach (Transform c in t.parent) c.gameObject.SetActive(c == t);
        var no = t.name.Split(' ')[0];
        var zw = SceneManager.GetSceneByPath(AddScene).GetRootGameObjects().FirstOrDefault(g => g.name == ZwRoot);
        if (zw) foreach (Transform c in zw.transform)
            {
                bool on = c.name.StartsWith(no + " "); c.gameObject.SetActive(on);
                var d = c.Find("邓世昌"); if (on && d) d.gameObject.SetActive(false);
            }
    }

    public static void Batch()
    {
        var o = Arg("-zdout=") ?? "C:/dsc_work/zwdsc/unity";
        Directory.CreateDirectory(o);
        var only = Arg("-zdscenes=");
        var fps = int.TryParse(Arg("-zdfps=") ?? "10", out var f) ? f : 10;
        var render = (Arg("-zdrender=") ?? "1") != "0";
        int r = 1;
        try { r = Build(o, only == null ? null : new HashSet<string>(only.Split(',')), fps, render); } catch (Exception e) { Log("ERR " + e); }
        File.WriteAllText(Path.Combine(o, "zd_build_log.txt"), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(r);
    }

    static string PathOf(Transform t, Transform root) { var s = t.name; while (t.parent && t.parent != root) { t = t.parent; s = t.name + "/" + s; } return s; }

    // 查骨架：每张卡里叫 pelvis/head 的物体在哪、每个蒙皮网格挂在哪套骨头上
    public static void Probe()
    {
        var sb = new StringBuilder();
        foreach (var p in Directory.GetFiles(DscDir, "DSC_*.fbx"))
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p.Replace('\\', '/'));
            if (!go) continue;
            sb.AppendLine("== " + Path.GetFileName(p));
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name == "pelvis" || t.name == "head" || t.name.StartsWith("Armature") || t.parent == go.transform) sb.AppendLine("  T " + PathOf(t, go.transform));
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var pel = r.bones.FirstOrDefault(b => b && b.name == "pelvis");
                sb.AppendLine("  SMR " + PathOf(r.transform, go.transform) + " root=" + (r.rootBone ? PathOf(r.rootBone, go.transform) : "-") + " bones=" + r.bones.Length
                    + " pelvis=" + (pel ? PathOf(pel, go.transform) : "-") + " verts=" + (r.sharedMesh ? r.sharedMesh.vertexCount : 0) + " enabled=" + r.enabled);
            }
        }
        File.WriteAllText("C:/dsc_work/zwdsc/zp_probe.txt", sb.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(0);
    }

    static void ConfigureImporters(string idle)
    {
        foreach (var p in Directory.GetFiles(DscDir, "DSC_*.fbx"))
        {
            var path = p.Replace('\\', '/');
            var mi = AssetImporter.GetAtPath(path) as ModelImporter; if (!mi) continue;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true; mi.importBlendShapes = true;
            // 只有骨架的附加动作包只有一个根物体，Unity 默认会把它去掉 → 片段路径少一级「Rig/」，套不到主模型上
            if (Path.GetFileNameWithoutExtension(path).EndsWith("_x")) mi.preserveHierarchy = true;
            mi.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
            var list = new List<ModelImporterClipAnimation>();
            foreach (var d in mi.defaultClipAnimations)
            {
                var n = d.takeName; int bar = n.LastIndexOf('|');
                d.name = bar >= 0 ? n.Substring(bar + 1) : n;
                d.loopTime = d.name == idle;
                list.Add(d);
            }
            mi.clipAnimations = list.ToArray();
            mi.SaveAndReimport();
            Log("import " + Path.GetFileName(path) + " clips=" + list.Count);
        }
    }

    static Transform FindDeep(Transform t, string n)
    {
        if (t.name == n) return t;
        foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; }
        return null;
    }

    static int SceneMoment(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0;
        switch (id[0]) { case '②': return 1; case '③': return 2; case '④': return 3; case '⑤': return 4; default: return 0; }
    }

    // 导览道具：类型名 TourProp、字段 moment（-1=一直在）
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

    static Transform FindTourObj(GameObject tour, string name)
    {
        if (!tour) return null;
        var all = tour.GetComponentsInChildren<Transform>(true);
        return all.FirstOrDefault(t => t.name == name) ?? all.FirstOrDefault(t => t.name.Contains(name));
    }

    static DscZwActor.PropTrack MakePrim(JProp jp, Transform parent)
    {
        var go = new GameObject("道具·" + jp.name); go.transform.SetParent(parent, false);
        var s = jp.size != null && jp.size.Length == 3 ? new Vector3(jp.size[0], jp.size[1], jp.size[2]) : Vector3.one * 0.1f;
        PrimitiveType pt = PrimitiveType.Cube; var lr = Quaternion.identity; var ls = s;
        switch (jp.shape)
        {
            case "cyl": pt = PrimitiveType.Cylinder; ls = new Vector3(s.x, s.y * 0.5f, s.z); break;
            case "cylx": pt = PrimitiveType.Cylinder; lr = Quaternion.Euler(0f, 0f, 90f); ls = new Vector3(s.y, s.x * 0.5f, s.z); break;
            case "sph": pt = PrimitiveType.Sphere; break;
        }
        var m = GameObject.CreatePrimitive(pt); m.name = jp.shape;
        var col = m.GetComponent<Collider>(); if (col) Object.DestroyImmediate(col);
        m.transform.SetParent(go.transform, false); m.transform.localRotation = lr; m.transform.localScale = ls;
        var r = m.GetComponent<MeshRenderer>(); r.sharedMaterial = PropMat(jp.color); r.shadowCastingMode = ShadowCastingMode.On;
        return new DscZwActor.PropTrack { name = jp.name, tr = go.transform, clone = false, longX = jp.shape == "cylx", halfH = s.y * 0.5f, rends = go.GetComponentsInChildren<Renderer>(true) };
    }

    static DscZwActor.PropTrack MakeClone(JProp jp, Transform parent, Transform orig)
    {
        var go = Object.Instantiate(orig.gameObject, parent);
        go.name = "道具·" + jp.name + "（复制自 " + orig.name + "）";
        go.SetActive(true);
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb) Object.DestroyImmediate(mb);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) if (c) Object.DestroyImmediate(c);
        go.transform.SetPositionAndRotation(orig.position, orig.rotation);
        go.transform.localScale = orig.lossyScale;
        var rends = go.GetComponentsInChildren<Renderer>(true);
        var b = rends.Length > 0 ? rends[0].bounds : new Bounds(orig.position, Vector3.one * 0.1f);
        foreach (var r in rends) b.Encapsulate(r.bounds);
        var oq = orig.rotation; var inv = Quaternion.Inverse(oq);
        var top = new Vector3(b.center.x, b.max.y, b.center.z);
        var fw = oq * Vector3.forward;
        return new DscZwActor.PropTrack
        {
            name = jp.name, tr = go.transform, clone = true, rends = rends,
            origRot = oq, origYaw = Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg,
            topOff = inv * (top - orig.position), centerOff = inv * (b.center - orig.position),
            halfH = b.extents.y,
        };
    }

    static int Build(string outDir, HashSet<string> only, int fps, bool render)
    {
        var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(PlanDir + "plan.json");
        if (!ta) { Log("ERR 没有 " + PlanDir + "plan.json"); return 1; }
        var plan = JsonUtility.FromJson<JPlan>(ta.text);
        Log("scenes=" + plan.scenes.Length + " fps=" + plan.fps + " nch=" + plan.nch + " idle=" + plan.idle);
        ConfigureImporters(plan.idle);

        // 1) Temple（只在内存里，不存）
        var temple = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);

        // 2) unitylatest：删旧根，建新根
        var ul = EditorSceneManager.OpenScene(AddScene, OpenSceneMode.Additive);
        foreach (var sc in new[] { temple, ul })
            foreach (var g in sc.GetRootGameObjects()) if (g.name == RootName) { Object.DestroyImmediate(g); Log("删旧 " + RootName + " @" + sc.name); }
        var root = new GameObject(RootName); root.tag = "EditorOnly";
        SceneManager.MoveGameObjectToScene(root, ul);
        var zw = ul.GetRootGameObjects().FirstOrDefault(g => g.name == ZwRoot);
        Log(zw ? "找到 " + ZwRoot : "WARN 没有 " + ZwRoot + "（其他角色胶囊不显示）");
        var tour = ul.GetRootGameObjects().FirstOrDefault(g => g.name == TourRoot) ?? temple.GetRootGameObjects().FirstOrDefault(g => g.name == TourRoot);
        Log(tour ? "找到 " + TourRoot : "WARN 没有 " + TourRoot + "（复制道具做不了）");

        var groups = new List<(GameObject g, JPS sc, DscZwActor a, List<Transform> origs)>();
        foreach (var sc in plan.scenes)
        {
            var fbx = DscDir + "DSC_" + sc.card + ".fbx";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (!prefab) { Log("ERR 没有 " + fbx + " → 跳过 " + sc.no); continue; }
            var pb = AssetDatabase.LoadAssetAtPath<TextAsset>(PlanDir + sc.no + ".bytes");
            if (!pb) { Log("ERR 没有 " + PlanDir + sc.no + ".bytes → 跳过"); continue; }
            var grp = new GameObject(sc.no + " " + sc.id + "（" + sc.card + "）");
            grp.transform.SetParent(root.transform, false);
            var actorGo = new GameObject("邓世昌");
            actorGo.transform.SetParent(grp.transform, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ul);
            model.transform.SetParent(actorGo.transform, false);
            model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
            var mm = MatsFor(sc.card); int nsw = 0, nmiss = 0;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("碰撞")) { r.enabled = false; continue; }
                r.shadowCastingMode = ShadowCastingMode.On;
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++)
                {
                    if (!ms[k]) continue;
                    var n = ms[k].name;
                    if (mm.TryGetValue(n, out var nm) || mm.TryGetValue(BaseName(n), out nm) || mm.TryGetValue(n.Replace(" (Instance)", ""), out nm)) { ms[k] = nm; nsw++; }
                    else { var hit2 = mm.Keys.FirstOrDefault(k2 => BaseName(k2) == BaseName(n)); if (hit2 != null) { ms[k] = mm[hit2]; nsw++; } else nmiss++; }
                }
                r.sharedMaterials = ms;
            }
            if (sc.no == "ZW01" || sc.no == "ZW10" || sc.no == "ZW18" || sc.no == "ZW26") Log(sc.no + " 材质换上 " + nsw + " 没对上 " + nmiss);

            var a = actorGo.AddComponent<DscZwActor>();
            a.sceneNo = sc.no; a.duration = sc.dur; a.model = model.transform; a.planBytes = pb;
            // 模型朝向：髋部左右连线定正前方（和 Blender 打包时归一化用的同一个量），对准物体 +Z
            var tl = FindDeep(model.transform, "thigh_l"); var tr = FindDeep(model.transform, "thigh_r");
            if (tl && tr)
            {
                var rr = tr.position - tl.position; rr.y = 0;
                var fw = Vector3.Cross(rr, Vector3.up);
                a.yawOffset = -Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg;
            }
            model.transform.localRotation = Quaternion.Euler(0f, a.yawOffset, 0f);
            a.CaptureRest();
            if (!a.bindRestOk) Log("WARN " + sc.no + " 没找到 bindposes，按模型默认姿势标定");
            var all = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToList();
            // 12-14 晚：只带骨架的附加动作包（Rocketbox 走路、洪拳整套），骨架同名，片段可直接用在主模型上
            var fbxX = DscDir + "DSC_" + sc.card + "_x.fbx";
            if (File.Exists(fbxX)) all.AddRange(AssetDatabase.LoadAllAssetsAtPath(fbxX).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__") && !all.Any(k => k.name == c.name)));
            var miss = new List<string>();
            a.clips = new List<AnimationClip>();
            foreach (var cn in sc.clips) { var c = all.FirstOrDefault(k => k.name == cn); if (!c) miss.Add(cn); a.clips.Add(c); }
            if (miss.Count > 0) Log("WARN " + sc.no + " 缺片段（这段只剩程序姿势）: " + string.Join(" ", miss));
            foreach (var c in a.clips.Where(k => k))
            {
                var bs = AnimationUtility.GetCurveBindings(c); int ok = bs.Count(b => model.transform.Find(b.path) != null || b.path == "");
                if (ok < bs.Length * 0.9f) Log("WARN " + sc.no + " 片段 " + c.name + " 路径对不上 " + ok + "/" + bs.Length + "（例 " + (bs.Length > 0 ? bs[0].path : "-") + "）");
            }

            // 道具
            var origs = new List<Transform>();
            var propRoot = new GameObject("道具"); propRoot.transform.SetParent(grp.transform, false);
            foreach (var jp in sc.props ?? new JProp[0])
            {
                DscZwActor.PropTrack pt = null;
                if (jp.shape == "clone")
                {
                    var o = FindTourObj(tour, string.IsNullOrEmpty(jp.src) ? jp.name : jp.src);
                    if (o) { pt = MakeClone(jp, propRoot.transform, o); origs.Add(o); }
                    else Log("WARN " + sc.no + " 导览里找不到「" + jp.src + "」→ 用方块代替");
                }
                if (pt == null) pt = MakePrim(jp, propRoot.transform);
                foreach (var e in jp.ev ?? new JEv[0]) pt.ev.Add(new DscZwActor.PropEv { t = e.t, m = e.m, x = e.x, y = e.y, z = e.z, yaw = e.yaw });
                a.props.Add(pt);
            }
            a.Evaluate(0f);
            var bounds = model.GetComponentsInChildren<Renderer>().Where(r => r.enabled).Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
            Log(sc.no + " " + sc.card + " 片段=" + a.clips.Count + " 道具=" + a.props.Count + " yawOffset=" + F(a.yawOffset) + " 身高=" + F(bounds.size.y) + " 时长=" + F(sc.dur));
            groups.Add((grp, sc, a, origs));
        }
        foreach (var x in groups) x.g.SetActive(false);
        EditorSceneManager.MarkSceneDirty(ul);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(ul)) { Log("ERR 存 unitylatest 失败"); return 1; }
        Log("saved unitylatest groups=" + groups.Count);

        // 3) 游客视角逐帧（不再存场景）
        if (outDir != null && render)
        {
            var ov = tour ? tour.GetComponentsInChildren<Renderer>(true).Where(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.StartsWith("DscTour/")).ToList() : new List<Renderer>();
            foreach (var r in ov) r.enabled = false;
            var tps = TourProps(tour);
            var tpState = tps.Select(x => x.go.activeSelf).ToList();
            Log("导览道具 " + tps.Count + " 件（按场次换）");
            var camGo = new GameObject("zd_shot_cam"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 75f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None;
            int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var meta = new StringBuilder();
            foreach (var (g, sc, a, origs) in groups)
            {
                if (only != null && !only.Contains(sc.no)) continue;
                int mo = SceneMoment(sc.id);
                for (int k = 0; k < tps.Count; k++) tps[k].go.SetActive(tps[k].moment < 0 || tps[k].moment == mo);
                var hid = new List<Renderer>();
                foreach (var o in origs) foreach (var r in o.GetComponentsInChildren<Renderer>(true)) if (!r.forceRenderingOff) { r.forceRenderingOff = true; hid.Add(r); }
                g.SetActive(true);
                Transform zg = null;
                if (zw) foreach (Transform c in zw.transform) if (c.name.StartsWith(sc.no + " ")) zg = c;
                if (zg) { zg.gameObject.SetActive(true); var d = zg.Find("邓世昌"); if (d) d.gameObject.SetActive(false); }
                cam.transform.position = new Vector3(sc.sx, sc.eye_y, sc.sz); cam.transform.rotation = Quaternion.Euler(8f, sc.sface, 0);
                var dir = Path.Combine(outDir, "frames", sc.no);
                if (Directory.Exists(dir)) foreach (var fp in Directory.GetFiles(dir, "*.jpg")) File.Delete(fp);
                Directory.CreateDirectory(dir);
                int n = Mathf.CeilToInt(sc.dur * fps); var t0 = DateTime.Now;
                float worstFoot = 0f, worstT = 0f;
                a.BeginBakedRender();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)fps;
                    a.Evaluate(t);
                    a.BakeNow();
                    if (a.visible && Mathf.Max(a.footErrL, a.footErrR) > worstFoot) { worstFoot = Mathf.Max(a.footErrL, a.footErrR); worstT = t; }
                    if (i % (fps * 5) == 0)
                        Log("  t=" + F(t) + " 位置(" + F(a.transform.position.x) + "," + F(a.transform.position.y) + "," + F(a.transform.position.z) + ") 朝" + F(a.transform.eulerAngles.y)
                            + " 髋高" + F(a.pelvis ? a.pelvis.position.y - a.transform.position.y : 0f) + " 头高" + F(a.head ? a.head.position.y - a.transform.position.y : 0f) + " 脚差L" + F(a.footErrL) + " R" + F(a.footErrR) + " 手差R" + F(a.handErrR) + " L" + F(a.handErrL) + " 头仰" + F(a.dbgP0) + "→" + F(a.dbgP1) + " 歪" + F(a.dbgR0) + "→" + F(a.dbgR1) + (a.visible ? "" : " 隐"));
                    var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    RenderPipeline.SubmitRenderRequest(cam, req);
                    var old = RenderTexture.active; RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = old;
                    File.WriteAllBytes(Path.Combine(dir, i.ToString("00000") + ".jpg"), tex.EncodeToJPG(88));
                }
                a.EndBakedRender();
                Log("frames " + sc.no + " n=" + n + " " + F((float)(DateTime.Now - t0).TotalSeconds) + "s 脚最大偏差 " + F(worstFoot) + "m @" + F(worstT) + "s");
                meta.AppendLine(sc.no + "\t" + n + "\t" + fps);
                foreach (var r in hid) if (r) r.forceRenderingOff = false;
                if (zg) zg.gameObject.SetActive(false);
                g.SetActive(false);
            }
            for (int k = 0; k < tps.Count; k++) tps[k].go.SetActive(tpState[k]);
            File.WriteAllText(Path.Combine(outDir, "frames", "_frames.tsv"), meta.ToString(), new UTF8Encoding(false));
            rt.Release();
        }
        Log("DONE");
        return 0;
    }
}

[InitializeOnLoad]
static class DscZwTicker
{
    static double last;
    static DscZwTicker() { EditorApplication.update += U; }
    static void U()
    {
        double now = EditorApplication.timeSinceStartup; float dt = Mathf.Min(0.2f, (float)(now - last)); last = now;
        if (Application.isPlaying) return;
        bool any = false;
        foreach (var a in Object.FindObjectsOfType<DscZwActor>()) { if (a.playing) { any = true; a.Tick(dt); } }
        if (any) SceneView.RepaintAll();
    }
}
