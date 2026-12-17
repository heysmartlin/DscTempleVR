// 12-12 场景物品编号：BatchLabel = 按 tour_layout 搭建（同 DscTourBuild.Build）→ 每站 4 个方向 + 固定总览机位截图，
// 并输出每张图里看得见的物品编号与屏幕位置（labels.txt），编号表 registry.txt 跨次保留（同一路径同一号）。只截图，不改场景文件。
using System; using System.IO; using System.Linq; using System.Text; using System.Reflection; using System.Globalization; using System.Collections.Generic;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.SceneManagement;
using Dsc.Tour;
public static class DscLabel
{
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }
    static string PathOf(Transform t) { var p = t.name; for (var q = t.parent; q; q = q.parent) p = q.name + "/" + p; return p; }
    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    class It { public int id; public GameObject go; public string key, name, note = ""; public int moment = -1; public string kind; }
    struct View { public string n, st; public float ex, ez, lx, lz, eh, lh; public View(string st, string n, float ex, float ez, float lx, float lz, float eh = 1.6f, float lh = 0.9f) { this.st = st; this.n = n; this.ex = ex; this.ez = ez; this.lx = lx; this.lz = lz; this.eh = eh; this.lh = lh; } }
    static readonly View[] Views = {
        new View("S1-3","门厅西间茶铺", -14.2f, -13.9f, -17.3f, -11.3f), new View("S1-3","茶铺_西墙", -15.6f, -11.0f, -19.0f, -12.4f),
        new View("S1-4","账房_正墙", 7.4f, -7.9f, 7.4f, -2.4f), new View("S1-4","账房_西侧", 8.7f, -6.6f, 5.5f, -4.6f), new View("S1-4","账房_东侧", 6.1f, -7.0f, 9.3f, -5.0f), new View("S1-4","账房_西北", 8.9f, -5.2f, 5.6f, -1.5f),
        new View("S1-5","制茶院北", 9.6f, -15.6f, 6.8f, -10.4f), new View("S1-5","制茶院南", 8.6f, -12.4f, 6.0f, -17.0f), new View("S1-5","制茶院东南", 9.8f, -13.2f, 13.3f, -16.9f),
        new View("S2-1","喜堂", -0.6f, 15.0f, -0.6f, 20.6f), new View("S2-1","喜堂_东墙", -1.6f, 16.4f, 2.2f, 17.2f), new View("S2-1","喜堂_红毯", -0.6f, 14.35f, -0.6f, 18.2f, 1.7f, 0.0f),
        new View("S2-1","天井_向南", -12.5f, 7.0f, -12.5f, -4.5f, 1.6f, 2.2f), new View("S2-1","天井_向北", -12.5f, -7.4f, -12.3f, 6.0f, 1.6f, 2.2f), new View("S2-1","天井_西南角", -17.8f, -7.4f, -9.0f, 4.0f, 1.6f, 2.6f),
        new View("S2-1","西厢小院_向南屋", -24.3f, 3.5f, -24.3f, -8.5f), new View("S2-1","西厢小院_向北屋", -24.3f, -4.0f, -24.3f, 8.0f),
        new View("S2-1","门厅天井_喜", -12.75f, -14.0f, -12.75f, -9.0f), new View("S2-1","制茶院_喜", 9.4f, -17.5f, 9.4f, -9.4f, 1.6f, 2.6f),
        new View("S2-1","闺房_正墙", -24.3f, -9.9f, -24.3f, -18.0f), new View("S2-1","闺房_西墙", -23.0f, -12.2f, -26.8f, -16.0f), new View("S2-1","闺房_东南", -25.6f, -12.0f, -22.4f, -15.7f),
        new View("S5","中庭_檐下案", -7.6f, 5.0f, -7.7f, 9.6f) };

    public static void BatchLabel()
    {
        var o = Arg("-dsclabelout=") ?? "C:/dsc_work/label1212";
        Directory.CreateDirectory(o); var od = Path.Combine(o, "shots"); Directory.CreateDirectory(od);
        foreach (var f in Directory.GetFiles(od)) File.Delete(f);
        var L = new StringBuilder(); int code = 0;
        try
        {
            var bm = typeof(DscTourBuild).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Static);
            int bad = (int)bm.Invoke(null, new object[] { Path.Combine(o, "build") });
            L.AppendLine("build bad=" + bad);
            if (bad > 0) { code = 2; throw new Exception("build failed"); }
            var ul = SceneManager.GetSceneByPath("Assets/Temple/Scenes/unitylatest.unity");
            var root = ul.GetRootGameObjects().First(g => g.name == DscTourBuild.RootName);
            var dir = root.GetComponent<TourDirector>();
            var hide = new HashSet<string>(dir.hideNames);
            // 导览时藏起来的
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var t in g.GetComponentsInChildren<Transform>(true))
                        if (hide.Contains(t.name) && !t.IsChildOf(root.transform)) foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.StartsWith("DscTour/")) r.enabled = false;
            // 物品
            var items = new List<It>();
            foreach (var tp in root.GetComponentsInChildren<TourProp>(true)) items.Add(new It { go = tp.gameObject, name = tp.name, moment = tp.moment, note = (tp.note ?? "").Replace("\n", " ").Replace("|", "/"), kind = "道具" });
            foreach (var g in root.GetComponentsInChildren<TourGuide>(true)) items.Add(new It { go = g.gameObject, name = g.name, kind = "带路动物" });
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                {
                    if (g == root || g.name == "Temple" || hide.Contains(g.name) || g.name.StartsWith("走位") || !g.activeInHierarchy) continue;
                    var kids = new List<Transform>();
                    for (int i = 0; i < g.transform.childCount; i++) { var c = g.transform.GetChild(i); if (c.gameObject.activeInHierarchy && c.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled)) kids.Add(c); }
                    if (kids.Count > 1) foreach (var c in kids) items.Add(new It { go = c.gameObject, name = g.name + "/" + c.name, kind = "场景原有" });
                    else if (g.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled)) items.Add(new It { go = g, name = g.name, kind = "场景原有" });
                }
            foreach (var it in items) it.key = it.go.scene.name + ":" + PathOf(it.go.transform);
            // 编号：沿用旧表，新物品接着往后编（按时刻、最近站、名字）
            var regf = Path.Combine(o, "registry.txt"); var old = new Dictionary<string, int>(); int maxId = 0;
            if (File.Exists(regf)) foreach (var line in File.ReadAllLines(regf)) { var f = line.Split('|'); if (f.Length > 1 && int.TryParse(f[0], out var id)) { old[f[1]] = id; maxId = Math.Max(maxId, id); } }
            var S = dir.stations;
            Func<It, Vector3> C = it => { var tp = it.go.GetComponent<TourProp>(); if (tp && tp.hasBounds) return tp.bounds.center; return it.go.transform.position; };
            Func<It, int> Near = it => { var c = C(it); int bk = 0; float bd = 1e9f; for (int k = 0; k < S.Length; k++) { var d = c - S[k].pos; d.y = 0; if (d.magnitude < bd) { bd = d.magnitude; bk = k; } } return bk; };
            foreach (var it in items) if (old.TryGetValue(it.key, out var id)) it.id = id;
            foreach (var it in items.Where(i => i.id == 0).OrderBy(i => i.moment < 0 ? -1 : i.moment).ThenBy(Near).ThenBy(i => i.name, StringComparer.Ordinal)) it.id = ++maxId;
            var reg = new StringBuilder();
            foreach (var it in items.OrderBy(i => i.id)) { var c = C(it); reg.AppendLine(it.id + "|" + it.key + "|" + it.name + "|" + it.moment + "|" + S[Near(it)].id + "|" + it.kind + "|" + F(c.x) + "," + F(c.y) + "," + F(c.z) + "|" + it.note); }
            File.WriteAllText(regf, reg.ToString(), new UTF8Encoding(false));
            L.AppendLine("items=" + items.Count);
            // 机位
            var shots = new List<(string name, int m, string st, Vector3 eye, Quaternion rot)>();
            int sn = 0;
            for (int k = 0; k < S.Length; k++)
            {
                var st = S[k]; var eye = st.pos + Vector3.up * 1.6f;
                string[] dn = { "正面", "右", "背后", "左" };
                for (int d = 0; d < 4; d++) shots.Add(((++sn).ToString("000") + "_" + st.id + "_" + dn[d], st.moment, st.id, eye, Quaternion.Euler(8f, st.face + 90f * d, 0)));
                foreach (var v in Views.Where(v => v.st == st.id))
                {
                    float y0 = st.pos.y + 1.5f;
                    float fy = Physics.Raycast(new Vector3(v.ex, y0, v.ez), Vector3.down, out var h, 6f) ? h.point.y : st.pos.y;
                    float ly = Physics.Raycast(new Vector3(v.lx, y0, v.lz), Vector3.down, out var h2, 6f) ? h2.point.y : fy;
                    var e = new Vector3(v.ex, fy + v.eh, v.ez); var lk = new Vector3(v.lx, ly + v.lh, v.lz);
                    shots.Add(((++sn).ToString("000") + "_" + st.id + "_总览_" + v.n, st.moment, st.id, e, Quaternion.LookRotation(lk - e)));
                }
            }
            var camGo = new GameObject("label_cam"); var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.fieldOfView = 62f;
            int W = 1600, H = 900; cam.aspect = W / (float)H;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
            var lab = new StringBuilder(); int curM = int.MinValue;
            foreach (var sh in shots)
            {
                if (sh.m != curM)
                {
                    curM = sh.m;
                    foreach (var tp in root.GetComponentsInChildren<TourProp>(true)) tp.gameObject.SetActive(tp.moment < 0 || tp.moment == curM);
                    foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(false)) ps.Simulate(8f, true, true);
                    Physics.SyncTransforms();
                }
                cam.transform.SetPositionAndRotation(sh.eye, sh.rot);
                var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                var oldRt = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(od, sh.name + ".jpg"), tex.EncodeToJPG(88));
                UnityEngine.Object.DestroyImmediate(tex); RenderTexture.active = oldRt;
                lab.AppendLine("SHOT|" + sh.name + "|" + sh.m + "|" + sh.st);
                foreach (var it in items)
                {
                    if (!it.go.activeInHierarchy) continue;
                    var rs = it.go.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    var c0 = b.center; float dist = (c0 - sh.eye).magnitude; if (dist > 16f) continue;
                    var ex = b.extents * 0.7f;
                    var pts = new List<Vector3> { c0, c0 + Vector3.up * ex.y };
                    for (int a = -1; a <= 1; a += 2) for (int bb = -1; bb <= 1; bb += 2) for (int cc = -1; cc <= 1; cc += 2) pts.Add(c0 + Vector3.Scale(ex, new Vector3(a, bb, cc)));
                    // 屏幕大小
                    var vc = cam.WorldToViewportPoint(c0); 
                    float px = 0; foreach (var p in pts) { var vp = cam.WorldToViewportPoint(p); if (vp.z > 0) px = Mathf.Max(px, new Vector2((vp.x - vc.x) * W, (vp.y - vc.y) * H).magnitude); }
                    if (px < 6f) continue;
                    foreach (var p in pts)
                    {
                        var vp = cam.WorldToViewportPoint(p);
                        if (vp.z <= 0.1f || vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.98f) continue;
                        var dv = p - sh.eye; float dl = dv.magnitude;
                        if (Physics.Raycast(sh.eye, dv / dl, out var hit, dl - 0.05f) && !hit.transform.IsChildOf(it.go.transform)) continue;
                        lab.AppendLine("IT|" + it.id + "|" + F(vp.x * W) + "|" + F((1 - vp.y) * H) + "|" + F(dist) + "|" + F(px));
                        break;
                    }
                }
            }
            rt.Release();
            File.WriteAllText(Path.Combine(o, "labels.txt"), lab.ToString(), new UTF8Encoding(false));
            L.AppendLine("shots=" + shots.Count);
        }
        catch (Exception e) { L.AppendLine("ERR " + e); if (code == 0) code = 1; }
        File.WriteAllText(Path.Combine(o, "label_log.txt"), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }
}
