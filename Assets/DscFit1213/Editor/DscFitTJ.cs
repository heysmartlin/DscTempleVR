// 12-15 大天井婚嫁布置（TJ）的动态部分：读 C:/dsc_work/tj1215/tj_fx.json
//   float：按件 id 加 TourFloat（上下浮动 bob 米、自转 spin 度/秒）——用户定「天井以震撼为主不讲物理」
//   silk ：DscSilk 程序红绸（檐彩、华盖）；quad：囍剪纸/红毯贴片（双面、可浮动自转）；petals：漫天红纸屑
// 整组挂在 TJ_天井婚礼布置 下（名字带「婚礼」，头显预览打包时自动归为只在时刻二显示）
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class DscFit
{
    const string TJFx = "C:/dsc_work/tj1215/tj_fx.json";
    const string TJMat = "Assets/DscFit1213/Materials/TJ/";
    [Serializable] public class TJFloat { public string id; public float bob, spin, period = 5f; }
    [Serializable] public class TJQuad { public string id, name, tex; public float x, z, dy, yaw, rx, w, h, bob, spin, snap; }
    [Serializable] public class TJPetals { public string id, name; public float x, z, dy, len, depth, rate = 40f; }
    [Serializable] public class TJSilk { public string id, name; public JSilk silk; }
    [Serializable] public class TJSwim { public string id; public float cx, cz, fx, fz, a, b, y0, ya, yk, yph, period = 40f, phase, dir = 1f, wig = 14f, wigHz = 0.8f, bank = 12f; }
    [Serializable] public class TJPin { public string id; }   // 12-16 第九版：Blender 按世界坐标建好的件（纸灯笼串），原位钉住
    [Serializable] public class TJFace { public string id; public float bob = 0.12f, period = 6f, turn = 60f; }   // 12-16 悬浮牡丹花头：浮动 + 花脸转向游客
    [Serializable] public class TJFxFile { public TJFloat[] floats; public TJQuad[] quads; public TJPetals[] petals; public TJSilk[] silks; public TJSwim[] swims; public TJPin[] pins; public TJFace[] faces; }

    static void TJApply(Dictionary<string, GameObject> placed, Dictionary<string, GameObject> rg)
    {
        if (!rg.TryGetValue("TJ", out var root) || !File.Exists(TJFx)) { Log("TJ 跳过（没有 TJ 区或 tj_fx.json）"); return; }
        var fx = JsonUtility.FromJson<TJFxFile>(File.ReadAllText(TJFx, Encoding.UTF8));
        if (!AssetDatabase.IsValidFolder("Assets/DscFit1213/Materials/TJ")) AssetDatabase.CreateFolder("Assets/DscFit1213/Materials", "TJ");
        // 程序红绸量檐口要往上打射线：先把天井自己摆的件的碰撞体关掉，免得打到灯笼上
        var off = new List<Collider>();
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) if (c.enabled) { c.enabled = false; off.Add(c); }
        DscSilk.ResetCache();
        int ns = 0, nq = 0, np = 0, nf = 0;
        foreach (var s in fx.silks ?? new TJSilk[0])
        {
            var go = DscSilk.Make(s.silk, s.id + "_" + s.name, 2, root.transform, TJMat, null, Log, x => Log("WARN " + x));
            if (go) { ns++; placed[s.id] = go; }
        }
        foreach (var c in off) if (c) c.enabled = true;
        // 12-15 用户：红绸反光像廉价游戏 → 天井自己的红绸/金边材质一律哑光（无高光、无环境反射），颜色压暗一点
        var done = new HashSet<Material>();
        foreach (var s in fx.silks ?? new TJSilk[0])
        {
            if (!placed.TryGetValue(s.id, out var sg) || !sg) continue;
            foreach (var rr in sg.GetComponentsInChildren<Renderer>(true))
                foreach (var m in rr.sharedMaterials)
                {
                    if (!m || done.Contains(m) || !AssetDatabase.GetAssetPath(m).StartsWith(TJMat)) continue;
                    done.Add(m);
                    bool gold = m.HasProperty("_Metallic") && m.GetFloat("_Metallic") > 0.3f;
                    m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", gold ? 0.18f : 0.04f);
                    m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", gold ? new Color(0.62f, 0.47f, 0.22f) : new Color(0.80f, 0.74f, 0.74f));
                    // 12-16 用户：绸缎花样再繁复一点 → 红绸换织锦缎贴图（暗红底、同色团花缠枝、暗金小团花）
                    var brc = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/DscTour/Textures/织锦缎_红.png");
                    if (!gold && brc && m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", brc); m.SetColor("_BaseColor", new Color(0.95f, 0.92f, 0.92f)); }
                    EditorUtility.SetDirty(m);
                }
        }
        Log("TJ 红绸哑光材质 " + done.Count);
        // 12-16 第七版：走马灯内芯「转芯」慢转（6°/s），灯挑和灯身不动
        foreach (var kv in placed)
            if (kv.Key.StartsWith("TJ_P"))
                foreach (var tr in kv.Value.GetComponentsInChildren<Transform>(true))
                    if (tr.name.Contains("转芯")) { AddFloat(tr.gameObject, 0f, 6f, 5f); Log("TJ 走马灯转芯 " + kv.Key); }
        foreach (var q in fx.quads ?? new TJQuad[0])
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/DscTour/Textures/" + q.tex + ".png");
            if (!tex) { Log("WARN TJ 贴片 " + q.id + " 没有贴图 " + q.tex); continue; }
            var go = new GameObject(q.id + "_" + q.name); go.transform.SetParent(root.transform, false);
            var p = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(p.GetComponent<Collider>());
            p.name = "片"; p.transform.SetParent(go.transform, false);
            float hh = q.h > 0 ? q.h : 1f, ww = q.w > 0 ? q.w : hh * tex.width / Mathf.Max(1f, tex.height);
            p.transform.localScale = new Vector3(ww, hh, 1f);
            var mr = p.GetComponent<MeshRenderer>(); mr.sharedMaterial = TJQuadMat(q.tex, tex); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.rotation = Quaternion.Euler(0, q.yaw, 0) * Quaternion.Euler(q.rx, 0, 0);
            float fy = FloorAt(q.x, q.z, -0.2f);
            go.transform.position = new Vector3(q.x, fy + q.dy, q.z);
            if (q.snap > 0f)
            {
                // 12-16 门扇贴囍：从走廊一侧沿朝向反方向打射线，贴到第一块不是婚礼布置/摆放件的面上
                var nrm = Quaternion.Euler(0, q.yaw, 0) * Vector3.forward;
                var hits = Physics.RaycastAll(go.transform.position, -nrm, q.snap, ~(1 << FurLayer));
                System.Array.Sort(hits, (a1, b1) => a1.distance.CompareTo(b1.distance));
                bool hitOk = false;
                foreach (var hh2 in hits)
                {
                    bool skip = false;
                    for (var t = hh2.collider.transform; t; t = t.parent) if (t.gameObject == root || t.name.StartsWith("宗祠摆放") || t.name.StartsWith("TJ_")) { skip = true; break; }
                    if (skip) continue;
                    go.transform.position = hh2.point + nrm * 0.012f; hitOk = true;
                    Log("TJ 门贴 " + q.id + " 打到 " + hh2.collider.name + " d=" + F(hh2.distance));
                    break;
                }
                if (!hitOk) { Log("WARN TJ 门贴 " + q.id + " 没打到门面，跳过"); Object.DestroyImmediate(go); continue; }
            }
            if (q.bob > 0f || Mathf.Abs(q.spin) > 0f) AddFloat(go, q.bob, q.spin, 5f);
            placed[q.id] = go; nq++;
            Log("TJ 贴片 " + q.id + " " + q.tex + " " + F(ww) + "×" + F(hh) + " at " + V3(go.transform.position) + (q.spin != 0 ? " spin=" + F(q.spin) : ""));
        }
        foreach (var e in fx.petals ?? new TJPetals[0])
        {
            var go = TJPetalsMake(e, root.transform);
            go.transform.position = new Vector3(e.x, FloorAt(e.x, e.z, -0.2f) + e.dy, e.z);
            placed[e.id] = go; np++;
            Log("TJ 纸屑 " + e.id + " " + F(e.len) + "×" + F(e.depth) + " rate=" + F(e.rate) + " at " + V3(go.transform.position));
        }
        foreach (var f in fx.floats ?? new TJFloat[0])
        {
            if (!placed.TryGetValue(f.id, out var go) || !go) { Log("WARN TJ 浮动 " + f.id + " 没摆出来"); continue; }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);   // 会动的件不留碰撞体
            AddFloat(go, f.bob, f.spin, f.period); nf++;
        }
        // 12-16 第八版（奇幻）：锦鲤在半空游（TourSwim，摆1/摆2 两段摆尾）；起始姿态＝运行时 t=0 的姿态
        int nk = 0;
        foreach (var w in fx.swims ?? new TJSwim[0])
        {
            if (!placed.TryGetValue(w.id, out var go) || !go) { Log("WARN TJ 锦鲤 " + w.id + " 没摆出来"); continue; }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            var sw = go.AddComponent<Dsc.Tour.TourSwim>();
            sw.c = new Vector3(w.cx, FloorAt(w.fx, w.fz, -0.2f), w.cz); sw.a = w.a; sw.b = w.b; sw.y0 = w.y0; sw.ya = w.ya; sw.yk = w.yk; sw.yph = w.yph * Mathf.Deg2Rad;
            sw.period = w.period; sw.phase = w.phase * Mathf.Deg2Rad; sw.dir = w.dir; sw.wig = w.wig; sw.wigHz = w.wigHz; sw.bank = w.bank;
            sw.Pose(0f);
            foreach (var lg in go.GetComponentsInChildren<LODGroup>(true)) lg.RecalculateBounds();
            nk++; Log("TJ 锦鲤 " + w.id + " at " + V3(go.transform.position) + " 圈 " + F(w.a) + "×" + F(w.b) + " 高 " + F(w.y0));
        }
        // 12-16 悬浮牡丹花头（不要花枝）：TourFaceVisitor 运行时把花脸转向游客；摆放时先朝正厅看海图位
        int nfc = 0;
        foreach (var w in fx.faces ?? new TJFace[0])
        {
            if (!placed.TryGetValue(w.id, out var go) || !go) { Log("WARN TJ 花头 " + w.id + " 没摆出来"); continue; }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            var fv = go.AddComponent<Dsc.Tour.TourFaceVisitor>(); fv.bob = w.bob; fv.period = w.period; fv.turnSpeed = w.turn;
            fv.FaceTo(new Vector3(-12.3f, 1.4f, 7.9f));
            foreach (var lg in go.GetComponentsInChildren<LODGroup>(true)) lg.RecalculateBounds();
            nfc++; Log("TJ 花头 " + w.id + " at " + V3(go.transform.position) + " 朝游客");
        }
        int npn = 0;
        foreach (var pn in fx.pins ?? new TJPin[0])
        {
            if (!placed.TryGetValue(pn.id, out var go) || !go) { Log("WARN TJ 钉住 " + pn.id + " 没摆出来"); continue; }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            foreach (var lg in go.GetComponentsInChildren<LODGroup>(true)) lg.RecalculateBounds();
            var bb = Bnd(go); npn++; Log("TJ 钉住 " + pn.id + " c=" + V3(bb.center) + " size=" + V3(bb.size) + " ymin=" + F(bb.min.y));
        }
        // 12-16 用户同意删：天井西南池边旧导览站位人偶（Figures/fig_S1 整组：DSC31 + 橘红胶囊）
        foreach (var fr in Object.FindObjectsOfType<Transform>(true).Where(t => t.parent == null && t.name == "Figures").ToArray())
        {
            var s1 = fr.Find("fig_S1"); if (!s1) continue;
            foreach (Transform c in s1) Log("TJ 删旧站位人偶 Figures/fig_S1/" + c.name + " at " + V3(c.position));
            Object.DestroyImmediate(s1.gameObject);   // 整组删：DSC31 人偶 + 胶囊 t/m/f/c
        }
        Log("TJ 天井婚礼 红绸 " + ns + " 贴片 " + nq + " 纸屑 " + np + " 浮动 " + nf + " 锦鲤 " + nk + " 钉住 " + npn);
    }

    // 12-16 立面：四面正交立面（近裁切跳过檐柱，只看墙和门扇），给每扇门贴囍定位；另列出天井四周的建筑网格
    public static void BatchTJElev()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/tj1215/elev"; int code = 0;
        try
        {
            Directory.CreateDirectory(o);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(FitScene, UnityEditor.SceneManagement.OpenSceneMode.Single);
            foreach (var t in Object.FindObjectsOfType<Transform>(true)) if (t.name.StartsWith("宗祠摆放") && !t.parent) t.gameObject.SetActive(false);
            var camGo = new GameObject("tj_cam"); var cam = camGo.AddComponent<Camera>(); cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.white;
            float y0 = -0.3f, y1 = 4.2f, ppm = 120f; var info = new StringBuilder("# 名,左端坐标,右端坐标,底y,顶y,宽px,高px（W/E 横轴是 z，N/S 横轴是 x）\n");
            void El(string n, Vector3 pos, Vector3 fwd, float near, float a0, float a1)
            {
                float w = Mathf.Abs(a1 - a0); int PW = Mathf.RoundToInt(w * ppm), PH = Mathf.RoundToInt((y1 - y0) * ppm);
                cam.orthographicSize = (y1 - y0) / 2f; cam.nearClipPlane = near; cam.farClipPlane = 8f;
                camGo.transform.position = new Vector3(pos.x, (y0 + y1) / 2f, pos.z); camGo.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                Shot(cam, Path.Combine(o, n + ".jpg"), PW, PH);
                info.AppendLine(n + "," + F(a0) + "," + F(a1) + "," + F(y0) + "," + F(y1) + "," + PW + "," + PH);
            }
            El("EL_W", new Vector3(-19.0f, 0, 0f), Vector3.left, 0.8f, -9.5f, 9.5f);     // 看西：左=南(z 小) 右=北
            El("EL_E", new Vector3(-5.6f, 0, 0f), Vector3.right, 0.8f, 9.5f, -9.5f);     // 看东：左=北 右=南
            El("EL_N", new Vector3(-12.5f, 0, 7.0f), Vector3.forward, 1.45f, -21.5f, -3.5f);   // 看北：左=西 右=东
            El("EL_S", new Vector3(-12.5f, 0, -7.0f), Vector3.back, 1.6f, -3.5f, -21.5f);      // 看南：左=东 右=西
            File.WriteAllText(Path.Combine(o, "elev.txt"), info.ToString(), Encoding.UTF8);
            var sb = new StringBuilder();
            var troot = GameObject.Find("Temple");
            if (troot) foreach (var rr in troot.GetComponentsInChildren<Renderer>(true))
            {
                var bb = rr.bounds; if (bb.max.x < -22f || bb.min.x > -3f || bb.max.z < -10f || bb.min.z > 10.5f || bb.min.y > 3f) continue;
                sb.AppendLine(rr.name + "|" + V3(bb.center) + "|" + V3(bb.size) + "|" + string.Join("+", rr.sharedMaterials.Where(m => m).Select(m => m.name)));
            }
            File.WriteAllText(Path.Combine(o, "elev_objs.txt"), sb.ToString(), Encoding.UTF8);
            Log("ELEV ok");
        }
        catch (Exception e) { Log("ERROR elev " + e); code = 1; }
        EditorApplication.Exit(code);
    }

    // 12-16 资产打包备转移：TJ/MW 两组各存一个预制体（程序网格/材质先另存成资产），再连依赖导出 unitypackage；场景本身不改
    public static void BatchTJExport()
    {
        string outPkg = Arg("-dscfitpkg=") ?? "C:/3DProjects/DengShichang/天井婚嫁布置_20261215/资产清单/TJ_天井婚礼布置.unitypackage"; int code = 0;
        try
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(FitScene, UnityEditor.SceneManagement.OpenSceneMode.Single);
            const string D = "Assets/DscFit1213/TJ_export";
            if (AssetDatabase.IsValidFolder(D)) AssetDatabase.DeleteAsset(D);
            AssetDatabase.CreateFolder("Assets/DscFit1213", "TJ_export"); AssetDatabase.CreateFolder(D, "gen");
            var roots = Object.FindObjectsOfType<Transform>(true).Where(t => t.parent && t.parent.name.StartsWith("宗祠摆放") && (t.name.StartsWith("TJ_") || t.name.StartsWith("MW_")) && t.name.Contains("婚礼")).ToList();
            var tf = new StringBuilder("# 组|件名|世界位置|世界旋转(欧拉)|世界缩放|模型资产\n");
            foreach (var r in roots) foreach (Transform t in r)
            {
                var mp = t.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh ? AssetDatabase.GetAssetPath(f.sharedMesh) : "").Where(x => x != "").Distinct();
                tf.AppendLine(r.name + "|" + t.name + "|" + V3(t.position) + "|" + V3(t.eulerAngles) + "|" + V3(t.lossyScale) + "|" + string.Join(" ; ", mp));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(outPkg));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(outPkg), "场景摆放_世界坐标.txt"), tf.ToString(), Encoding.UTF8);
            var paths = new List<string>(); int nm = 0, nmat = 0;
            var saved = new Dictionary<Object, Object>();
            foreach (var r in roots)
            {
                var clone = Object.Instantiate(r.gameObject); clone.name = r.name;
                foreach (var mf in clone.GetComponentsInChildren<MeshFilter>(true))
                {
                    var m = mf.sharedMesh; if (!m || AssetDatabase.Contains(m)) continue;
                    if (!saved.TryGetValue(m, out var sm)) { var cp = Object.Instantiate(m); AssetDatabase.CreateAsset(cp, D + "/gen/m" + (nm++) + ".asset"); saved[m] = sm = cp; }
                    mf.sharedMesh = (Mesh)sm;
                }
                foreach (var rr in clone.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = rr.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        var mt = ms[i]; if (!mt || AssetDatabase.Contains(mt)) continue;
                        if (!saved.TryGetValue(mt, out var smt)) { var cp = new Material(mt); AssetDatabase.CreateAsset(cp, D + "/gen/mat" + (nmat++) + ".mat"); saved[mt] = smt = cp; }
                        ms[i] = (Material)smt;
                    }
                    rr.sharedMaterials = ms;
                }
                var pp = D + "/" + r.name + ".prefab"; PrefabUtility.SaveAsPrefabAsset(clone, pp); paths.Add(pp);
                Object.DestroyImmediate(clone);
                Log("EXPORT prefab " + pp + " 子物体 " + r.GetComponentsInChildren<Transform>(true).Length + " 世界位置 " + V3(r.position));
            }
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory(Path.GetDirectoryName(outPkg));
            AssetDatabase.ExportPackage(paths.ToArray(), outPkg, ExportPackageOptions.IncludeDependencies | ExportPackageOptions.Recurse);
            var deps = AssetDatabase.GetDependencies(paths.ToArray(), true);
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(outPkg), "unitypackage_依赖清单.txt"), deps, Encoding.UTF8);
            Log("EXPORT ok 网格 " + nm + " 材质 " + nmat + " 依赖 " + deps.Length + " → " + outPkg);
        }
        catch (Exception e) { Log("ERROR export " + e); code = 1; }
        EditorApplication.Exit(code);
    }

    // 12-16 探测：①天井四周屋面高度（临时给建筑加 MeshCollider 再竖直打射线，不存场景）②天井里不归 TJ 的物体（找别的会话放的胶囊和人）
    public static void BatchTJProbe()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/tj1215/probe"; int code = 0;
        try
        {
            Directory.CreateDirectory(o);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(FitScene, UnityEditor.SceneManagement.OpenSceneMode.Single);
            string PathOf(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
            var sb = new StringBuilder("# 路径|中心|尺寸|材质|组件\n");
            foreach (var rr in Object.FindObjectsOfType<Renderer>(true))
            {
                var bb = rr.bounds; bool wide = Arg("-probewide=") != null;
                if (wide) { if (bb.center.x < -23f || bb.center.x > -1f || bb.center.z < -12f || bb.center.z > 11f || bb.size.magnitude > 6f) continue; var mf0 = rr.GetComponent<MeshFilter>(); var mn0 = mf0 && mf0.sharedMesh ? mf0.sharedMesh.name : ""; if (!mn0.Contains("Capsule") && !rr.sharedMaterials.Any(m => m && (m.name.Contains("figure") || m.name.ToLower().Contains("orange")))) continue; }
                else if (bb.center.x < -18.6f || bb.center.x > -5.6f || bb.center.z < -8.3f || bb.center.z > 7.0f) continue;
                var pth = PathOf(rr.transform); if (pth.Contains("TJ_天井婚礼")) continue;
                sb.AppendLine(pth + "|" + V3(bb.center) + "|" + V3(bb.size) + "|" + string.Join("+", rr.sharedMaterials.Where(m => m).Select(m => m.name)) + "|" + rr.gameObject.activeInHierarchy);
            }
            File.WriteAllText(Path.Combine(o, "tj_others.txt"), sb.ToString(), Encoding.UTF8);
            if (Arg("-probewide=") != null) { Log("PROBE wide ok"); EditorApplication.Exit(0); return; }
            var troot = GameObject.Find("Temple");
            if (troot) foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh && !mf.GetComponent<Collider>()) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; }
            Physics.SyncTransforms();
            var rb = new StringBuilder("# x,z,最高命中y,命中物体（从 y=40 往下打，只认 Temple 建筑）\n");
            for (float x = -22f; x <= -2f; x += 0.5f) for (float z = -12f; z <= 11f; z += 0.5f)
            {
                var hs = Physics.RaycastAll(new Vector3(x, 40f, z), Vector3.down, 45f);
                RaycastHit best = default; bool ok = false;
                foreach (var h in hs) { if (!troot || !h.transform.IsChildOf(troot.transform)) continue; if (!ok || h.point.y > best.point.y) { best = h; ok = true; } }
                if (ok) rb.AppendLine(F(x) + "," + F(z) + "," + F(best.point.y) + "," + best.transform.name);
            }
            File.WriteAllText(Path.Combine(o, "tj_roof.txt"), rb.ToString(), Encoding.UTF8);
            Log("PROBE ok");
        }
        catch (Exception e) { Log("ERROR probe " + e); code = 1; }
        EditorApplication.Exit(code);
    }

    // 验收截图：打开摆放场景，按 tj_shots.txt（名,眼x,眼y,眼z,看x,看y,看z,fov；y 为绝对高）各拍「布置后/布置前」两张，再拍整个天井的正交俯视（含悬空件）并记下每件中心
    public static void BatchTJShots()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/tj1215/shots"; int code = 0;
        try
        {
            Directory.CreateDirectory(o);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(FitScene, UnityEditor.SceneManagement.OpenSceneMode.Single);
            GameObject root = null;
            foreach (var t in Object.FindObjectsOfType<Transform>(true)) if (t.name.StartsWith("TJ_") && t.name.Contains("婚礼") && t.parent && t.parent.name.StartsWith("宗祠摆放")) root = t.gameObject;
            if (!root) throw new Exception("场景里没有 TJ 婚礼布置");
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true)) ps.Simulate(9f, true, true);
            var camGo = new GameObject("tj_cam"); var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.clearFlags = CameraClearFlags.Skybox;
            foreach (var ln in File.ReadAllLines(Arg("-tjshots=") ?? "C:/dsc_work/tj1215/tj_shots.txt", Encoding.UTF8))
            {
                var s = ln.Trim(); if (s == "" || s.StartsWith("#")) continue;
                var a = s.Split(',');
                var eye = new Vector3(P(a[1]), P(a[2]), P(a[3])); var look = new Vector3(P(a[4]), P(a[5]), P(a[6]));
                cam.orthographic = false; cam.fieldOfView = a.Length > 7 ? P(a[7]) : 75f;
                camGo.transform.position = eye; camGo.transform.rotation = Quaternion.LookRotation(look - eye);
                Dsc.Tour.TourFaceVisitor.FaceAllTo(eye);   // 12-16 悬浮花头朝向当前镜头（运行时朝游客）
                root.SetActive(true); Shot(cam, Path.Combine(o, a[0] + ".jpg"), 1920, 1200);
                root.SetActive(false); Shot(cam, Path.Combine(o, a[0] + "_before.jpg"), 1920, 1200);
                root.SetActive(true);
                Log("SHOT " + a[0]);
            }
            // 俯视：整个天井连同悬空件
            float x0 = -21.8f, x1 = -4.0f, z0 = -9.4f, z1 = 9.8f; int PW = 1780, PH = Mathf.RoundToInt(1780 * (z1 - z0) / (x1 - x0));
            cam.orthographic = true; cam.orthographicSize = (z1 - z0) / 2f; cam.nearClipPlane = 0.01f; cam.farClipPlane = 30f;
            camGo.transform.position = new Vector3((x0 + x1) / 2f, 15f, (z0 + z1) / 2f); camGo.transform.rotation = Quaternion.Euler(90f, 0, 0);
            var hide = new List<Renderer>();   // 屋顶挡住廊下：只拍离地 7.2 m 以下（把高处的建筑网格临时关掉）
            var troot = GameObject.Find("Temple");
            if (troot) foreach (var rr in troot.GetComponentsInChildren<Renderer>()) if (rr.enabled && rr.bounds.min.y > 3.0f && rr.bounds.center.x < x1 && rr.bounds.center.x > x0 && rr.bounds.center.z < z1 && rr.bounds.center.z > z0) { rr.enabled = false; hide.Add(rr); }
            Shot(cam, Path.Combine(o, "TJ_top.jpg"), PW, PH);
            root.SetActive(false); Shot(cam, Path.Combine(o, "TJ_top_before.jpg"), PW, PH); root.SetActive(true);
            foreach (var rr in hide) rr.enabled = true;
            var sb = new StringBuilder(); sb.AppendLine(string.Join(",", new[] { x0, z0, x1, z1 }.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))) + "," + PW + "," + PH);
            foreach (Transform c in root.transform)
            {
                var rs = c.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                sb.AppendLine(c.name + "|" + F(b.center.x) + "|" + F(b.center.z) + "|" + F(b.min.y) + "|" + F(b.max.y) + "|" + F(b.size.x) + "|" + F(b.size.z));
            }
            File.WriteAllText(Path.Combine(o, "TJ_items.txt"), sb.ToString(), new UTF8Encoding(false));
            Object.DestroyImmediate(camGo);
        }
        catch (Exception e) { Log("ERR " + e); code = 1; }
        Finish(o, "tjshots_log.txt", code);
    }

    static void AddFloat(GameObject go, float bob, float spin, float period)
    {
        var fl = go.AddComponent<Dsc.Tour.TourFloat>(); fl.amp = bob; fl.spin = spin; fl.period = period > 0.5f ? period : 5f;
        fl.phase = (go.name.GetHashCode() & 1023) / 1023f * 6.283f;
        foreach (var lg in go.GetComponentsInChildren<LODGroup>(true)) lg.RecalculateBounds();
    }

    static Material TJQuadMat(string n, Texture2D tex)
    {
        var path = TJMat + "贴片_" + n + ".mat";
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh; m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", new Color(0.80f, 0.76f, 0.76f));   // 12-15 纸红压一点，别像霓虹
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", 0f); m.renderQueue = 2450;
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject TJPetalsMake(TJPetals e, Transform parent)
    {
        var go = new GameObject(e.id + "_" + e.name); go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.prewarm = true; main.playOnAwake = true;
        main.duration = 10f; main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 12f);
        main.startSpeed = 0f; main.gravityModifier = 0.025f; main.maxParticles = 700;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.09f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.06f, 0.05f), new Color(0.80f, 0.58f, 0.22f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = Mathf.Min(40f, e.rate);
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(Mathf.Max(1f, e.len), 0.1f, Mathf.Max(1f, e.depth));
        var no = ps.noise; no.enabled = true; no.strength = 0.35f; no.frequency = 0.25f; no.scrollSpeed = 0.2f;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        col.color = gr;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 0.1f;
        var path = TJMat + "纸屑.mat";
        var shd = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shd); AssetDatabase.CreateAsset(m, path); }
        m.shader = shd;
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/DscTour/Textures/纸屑.png");
        if (tex) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent"); m.SetFloat("_Cull", 0f); m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        r.sharedMaterial = m;
        ps.Play();
        return go;
    }
}
