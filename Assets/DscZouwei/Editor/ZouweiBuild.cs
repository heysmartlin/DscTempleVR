// 人物走位 12-11：读 Assets/DscZouwei/zw_unity.json → 在 unitylatest 里建「走位_1211」。
// 每场一组（默认隐藏，勾上即看）：彩色胶囊=角色站位（名字=角色[节拍] 动作，鼻尖小块=朝向），扁圆片=入/出/声，彩线=走动路线，橙块=虚拟道具，黑圆片=游客。
// 根物体打 EditorOnly 标签，不进安卓包；只存 unitylatest，不碰 Temple / 导览_1211。
// 菜单：DSC/走位/…   批处理：-executeMethod ZouweiBuild.Batch -zwout=<目录>（搭建 → 每场游客视角截图 → 退出）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class ZouweiBuild
{
    const string Dir = "Assets/DscZouwei/";
    const string JsonPath = Dir + "zw_unity.json";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";
    const string AddScene = "Assets/Temple/Scenes/unitylatest.unity";
    public const string RootName = "走位_1211";

    [Serializable] class JM { public string ch, col, beat, act; public float x, z, face; }
    [Serializable] class JV { public string name; public float x, z, yaw, len, h; }
    [Serializable] class JSc { public string no, id, title, station; public float sx, sz, sface, y0; public bool sit; public JM[] marks; public JV[] virt; }
    [Serializable] class JRoot { public JSc[] scenes; }

    static StringBuilder L = new StringBuilder();
    static void Log(string s) { L.AppendLine(s); Debug.Log("DSC_ZW " + s); }
    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }
    static readonly HashSet<string> Edge = new HashSet<string> { "入", "出", "声", "经" };

    [MenuItem("DSC/走位/按 zw_unity.json 重新搭建")]
    static void Menu() { L.Clear(); Build(null); }

    [MenuItem("DSC/走位/只显示选中的那一场")]
    static void ShowOnly()
    {
        var sel = Selection.activeGameObject; if (!sel) return;
        var root = sel.transform; while (root.parent && root.parent.name != RootName) root = root.parent;
        if (!root.parent) return;
        foreach (Transform t in root.parent) t.gameObject.SetActive(t == root);
    }

    public static void Batch()
    {
        var o = Arg("-zwout=") ?? "C:/dsc_work/zw1211/unity";
        Directory.CreateDirectory(o);
        int r = 1;
        try { r = Build(o); } catch (Exception e) { Log("ERR " + e); }
        File.WriteAllText(Path.Combine(o, "zw_build_log.txt"), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(r);
    }

    static Vector3 Ground(float x, float z, float y0)
    {
        if (Physics.Raycast(new Vector3(x, y0, z), Vector3.down, out var h, 10f)) return h.point;
        Log("WARN 地面没打到 " + F(x) + "," + F(z)); return new Vector3(x, 0f, z);
    }

    static Material Lit(string n, Color c, float alpha = 1f)
    {
        Directory.CreateDirectory(Dir + "Materials");
        var path = Dir + "Materials/" + n + ".mat";
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        c.a = alpha; m.shader = sh; m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.1f);
        if (alpha < 1f)
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m); return m;
    }

    static Material lineMat;
    static Material LineMat()
    {
        if (lineMat) return lineMat;
        var path = Dir + "Materials/路线.mat";
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        lineMat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!lineMat) { lineMat = new Material(sh); AssetDatabase.CreateAsset(lineMat, path); }
        lineMat.shader = sh; lineMat.SetColor("_BaseColor", Color.white); EditorUtility.SetDirty(lineMat);
        return lineMat;
    }

    static GameObject Prim(PrimitiveType t, string n, Transform parent, Material m)
    {
        var g = GameObject.CreatePrimitive(t); g.name = n; g.transform.SetParent(parent, false);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        var r = g.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static Font font;
    static void Label(Transform parent, string text, Vector3 pos, Color c, Vector3 lookFrom, float size = 0.045f)
    {
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var g = new GameObject("标签"); g.transform.SetParent(parent, false); g.transform.position = pos;
        var d = pos - lookFrom; d.y = 0; if (d.sqrMagnitude > 1e-4f) g.transform.rotation = Quaternion.LookRotation(d);
        var tm = g.AddComponent<TextMesh>(); tm.text = text; tm.font = font; tm.fontSize = 64; tm.characterSize = size;
        tm.anchor = TextAnchor.LowerCenter; tm.alignment = TextAlignment.Center; tm.color = c;
        g.GetComponent<MeshRenderer>().sharedMaterial = font.material;
    }

    static string Cut(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "…";

    static int Build(string outDir)
    {
        var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(JsonPath);
        if (!ta) { Log("ERR 没有 " + JsonPath); return 1; }
        var lay = JsonUtility.FromJson<JRoot>(ta.text);
        Log("scenes=" + lay.scenes.Length + " marks=" + lay.scenes.Sum(s => s.marks.Length));

        // 1) Temple + 建筑碰撞体（只在内存里，不存 Temple）
        var temple = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var troot = GameObject.Find("Temple"); int nc = 0;
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; if (!(n.StartsWith("bt_") || n.StartsWith("bv_"))) continue;
            var m = mf.sharedMesh; if (!m || !mf.gameObject.activeInHierarchy) continue;
            bool tri = true; for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) tri = false;
            if (tri && !mf.GetComponent<Collider>()) { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m; nc++; }
        }
        Physics.SyncTransforms();
        Log("temple colliders +" + nc);

        // 2) unitylatest：删旧的走位根，建新根
        var ul = EditorSceneManager.OpenScene(AddScene, OpenSceneMode.Additive);
        foreach (var sc in new[] { temple, ul })
            foreach (var g in sc.GetRootGameObjects()) if (g.name == RootName) { Object.DestroyImmediate(g); Log("删旧 " + RootName + " @" + sc.name); }
        var root = new GameObject(RootName); root.tag = "EditorOnly";
        SceneManager.MoveGameObjectToScene(root, ul);

        var mVis = Lit("游客", new Color(0.05f, 0.05f, 0.05f));
        var mVirt = Lit("虚拟道具", new Color(1f, 0.62f, 0.25f));
        var mats = new Dictionary<string, Material>();
        var groups = new List<(GameObject g, JSc sc, Vector3 eye)>();

        foreach (var sc in lay.scenes)
        {
            var grp = new GameObject(sc.no + " " + sc.id + " " + sc.title + "（站位 " + sc.station + "）");
            grp.transform.SetParent(root.transform, false);
            // 游客
            var vg = Ground(sc.sx, sc.sz, sc.y0);
            var eye = vg + Vector3.up * (sc.sit ? 1.15f : 1.6f);
            var vis = new GameObject("游客" + (sc.sit ? "（坐）" : "") + " 朝" + F(sc.sface) + "°"); vis.transform.SetParent(grp.transform, false);
            vis.transform.position = vg; vis.transform.rotation = Quaternion.Euler(0, sc.sface, 0);
            var disc = Prim(PrimitiveType.Cylinder, "脚下", vis.transform, mVis); disc.transform.localScale = new Vector3(0.5f, 0.01f, 0.5f); disc.transform.localPosition = Vector3.up * 0.02f;
            var sight = Prim(PrimitiveType.Cube, "视线", vis.transform, mVis); sight.transform.localScale = new Vector3(0.05f, 0.02f, 1.0f); sight.transform.localPosition = new Vector3(0, 0.03f, 0.75f);

            // 虚拟道具
            foreach (var v in sc.virt)
            {
                var gp = Ground(v.x, v.z, sc.y0);
                float depth = (v.name.Contains("桌") || v.name.Contains("台") || v.name.Contains("轿") || v.name.Contains("炮")) ? 0.6f : (v.len <= 0.8f ? v.len : 0.12f);
                var c = Prim(PrimitiveType.Cube, "虚拟·" + v.name, grp.transform, mVirt);
                c.transform.position = gp + Vector3.up * (v.h / 2f); c.transform.rotation = Quaternion.Euler(0, v.yaw, 0);
                c.transform.localScale = new Vector3(v.len, v.h, depth);
                Label(c.transform.parent, v.name, gp + Vector3.up * (v.h + 0.08f), new Color(0.85f, 0.4f, 0f), eye, 0.02f);
            }

            // 角色
            foreach (var chg in sc.marks.GroupBy(m => m.ch))
            {
                var list = chg.ToList();
                ColorUtility.TryParseHtmlString(list[0].col, out var col);
                if (!mats.TryGetValue(chg.Key, out var mat)) mats[chg.Key] = mat = Lit("角色_" + chg.Key, col, 0.6f);
                var cg = new GameObject(chg.Key); cg.transform.SetParent(grp.transform, false);
                var path = new List<Vector3>();
                var spots = new List<(Vector3 p, List<JM> ms)>();
                foreach (var m in list)
                {
                    var p = Ground(m.x, m.z, sc.y0);
                    if (m.beat != "声") path.Add(p + Vector3.up * 0.06f);
                    var hit = spots.FindIndex(s => Mathf.Abs(s.p.x - p.x) < 0.02f && Mathf.Abs(s.p.z - p.z) < 0.02f);
                    if (hit >= 0) spots[hit].ms.Add(m); else spots.Add((p, new List<JM> { m }));
                }
                foreach (var (p, ms) in spots)
                {
                    var beats = ms.Where(m => m.beat != "经").Select(m => m.beat).ToList();
                    if (beats.Count == 0) continue;
                    var last = ms.Last(m => m.beat != "经");
                    string bl = string.Join("·", beats);
                    string acts = string.Join("／", ms.Where(m => m.beat != "经" && m.act.Length > 0).Select(m => m.act));
                    if (beats.All(b => Edge.Contains(b)))
                    {
                        var d = Prim(PrimitiveType.Cylinder, chg.Key + "[" + bl + "] " + Cut(acts, 30), cg.transform, mat);
                        d.transform.position = p + Vector3.up * 0.03f; d.transform.localScale = new Vector3(0.3f, 0.015f, 0.3f);
                        Label(cg.transform, bl + " " + chg.Key, p + Vector3.up * 0.12f, col, eye, 0.016f);
                    }
                    else
                    {
                        var body = Prim(PrimitiveType.Capsule, chg.Key + "[" + bl + "] " + Cut(acts, 40), cg.transform, mat);
                        // 半高 hh、粗细 wd：动物/小孩按实际体量，坐蹲矮一截
                        float hh = 0.8f, wd = 0.32f;
                        if (chg.Key == "公鸡") { hh = 0.2f; wd = 0.22f; }
                        else if (chg.Key == "狗") { hh = 0.28f; wd = 0.3f; }
                        else if (chg.Key == "男孩" || chg.Key == "小侄子") { hh = 0.6f; wd = 0.28f; }
                        if (acts.Contains("坐") || acts.Contains("蹲")) hh *= 0.68f;
                        if (chg.Key == "狗" && (acts.Contains("趴") || acts.Contains("卧"))) hh = 0.18f;
                        body.transform.position = p + Vector3.up * hh; body.transform.rotation = Quaternion.Euler(0, last.face, 0);
                        body.transform.localScale = new Vector3(wd, hh, wd);
                        var nose = Prim(PrimitiveType.Cube, "朝向", cg.transform, mVis);
                        nose.transform.position = p + Vector3.up * (hh * 1.75f) + Quaternion.Euler(0, last.face, 0) * Vector3.forward * (wd * 0.55f);
                        nose.transform.rotation = body.transform.rotation; nose.transform.localScale = new Vector3(0.06f, 0.06f, 0.12f) * Mathf.Min(1f, hh / 0.5f + 0.3f);
                        Label(cg.transform, chg.Key + " " + bl, p + Vector3.up * (hh * 2f + 0.06f), col, eye, 0.022f);
                    }
                }
                if (path.Count > 1)
                {
                    var lg = new GameObject("路线"); lg.transform.SetParent(cg.transform, false);
                    var lr = lg.AddComponent<LineRenderer>(); lr.useWorldSpace = true; lr.positionCount = path.Count; lr.SetPositions(path.ToArray());
                    lr.widthMultiplier = 0.04f; lr.sharedMaterial = LineMat(); lr.startColor = lr.endColor = col; lr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            groups.Add((grp, sc, eye));
        }
        foreach (var (g, _, _) in groups) g.SetActive(false);
        EditorSceneManager.MarkSceneDirty(ul);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(ul)) { Log("ERR 存 unitylatest 失败"); return 1; }
        Log("saved unitylatest groups=" + groups.Count);

        // 3) 游客视角截图（不再存场景）
        if (outDir != null)
        {
            var tour = ul.GetRootGameObjects().FirstOrDefault(g => g.name == "导览_1211");
            var ov = tour ? tour.GetComponentsInChildren<Renderer>(true).Where(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.StartsWith("DscTour/")).ToList() : new List<Renderer>();
            foreach (var r in ov) r.enabled = false;   // 导览的站位圈/路线叠加层不进截图
            var camGo = new GameObject("zw_shot_cam"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 80f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None;
            int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
            Directory.CreateDirectory(Path.Combine(outDir, "视角"));
            foreach (var (g, sc, eye) in groups)
            {
                g.SetActive(true);
                cam.transform.position = eye; cam.transform.rotation = Quaternion.Euler(8f, sc.sface, 0);
                try
                {
                    var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    RenderPipeline.SubmitRenderRequest(cam, req);
                    var old = RenderTexture.active; RenderTexture.active = rt;
                    var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, "视角", sc.no + "_" + sc.id + "_游客视角.png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex); RenderTexture.active = old;
                    Log("shot " + sc.no);
                }
                catch (Exception e) { Log("WARN shot " + sc.no + " " + e.Message); }
                g.SetActive(false);
            }
            rt.Release();
        }
        Log("DONE");
        return 0;
    }
}
