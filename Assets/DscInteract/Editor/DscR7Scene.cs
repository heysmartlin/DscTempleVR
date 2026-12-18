// 12-17 时刻一动作×空间衔接：场景改动 R1–R6、R8（需求见 C:\3DProjects\DengShichang\动作空间衔接_时刻一_20261217\场景改动需求_时刻一_20261217.md）
// 直接改 Temple_摆放_1213（不重建，免得冲掉之后装的 TJ/戏台/正门/狗）；可重复跑：已改过的按记号跳过或先删再装。
// R1 砚台挪书桌西沿；R2 鼓凳挪画案南侧东边＋复制一只放西边；R3 书房北门两扇活扇全开（折到两侧固定扇内侧）；
// R4 后花园西矮墙边：原来是一座盆景架（四柱两层横档＋花盆＋小盆景，在合并网格里），去掉换成地面树池，时刻一种草绳捆根树苗（大树三选一待用户挑）；
// R5 旧棍靠西矮墙内侧（时刻一）；R6 苹婆树边放米箩（时刻五）；R8 序幕动态站位组件挂在正门前，并用 59 个游客站位测一遍。
using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement; using System.IO; using System.Text; using System.Linq; using System.Collections.Generic;
using Dsc.Interact;
public static class DscR7Scene
{
    const string SCENE = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    const string D = "Assets/DscR7_1217/";
    const string W = @"C:\dsc_work\r7_1217\";
    static StringBuilder sb = new StringBuilder();
    static void L(string s) { sb.AppendLine(s); Debug.Log("R7 " + s); }
    static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    static Bounds RB(GameObject g) { var rs = g.GetComponentsInChildren<Renderer>(true); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
    static string BS(Bounds b) => $"({b.min.x:F2},{b.min.y:F2},{b.min.z:F2})–({b.max.x:F2},{b.max.y:F2},{b.max.z:F2})";
    static Transform Find(string contains) => Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t.name.StartsWith(contains));
    static void Dir(string p) { if (!AssetDatabase.IsValidFolder(p.TrimEnd('/'))) { var parent = System.IO.Path.GetDirectoryName(p.TrimEnd('/')).Replace('\\', '/'); Dir(parent + "/"); AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(p.TrimEnd('/'))); } }

    public static void Batch()
    {
        Dir(D); Dir(D + "Meshes/"); Dir(D + "Mats/");
        var sc = EditorSceneManager.OpenScene(SCENE);
        var root = GameObject.Find("宗祠摆放_1213");
        var r7 = root.transform.Find("R7_时刻一场景改动_1217");
        if (r7) Object.DestroyImmediate(r7.gameObject);
        r7 = new GameObject("R7_时刻一场景改动_1217").transform; r7.SetParent(root.transform, false);
        var design = new StringBuilder();
        // ---------- R1 砚台 ----------
        MoveTo("WD13_14", new Vector2(1.6f, -15.5f), design, "R1 砚台挪到书桌西沿");
        // ---------- R2 鼓凳 ----------
        var old2 = Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t.name.StartsWith("WD13_09b"));
        if (old2) Object.DestroyImmediate(old2.gameObject);
        var stool = Object.FindObjectsOfType<Transform>(true).First(x => x.name.StartsWith("WD13_09_"));
        MoveTo("WD13_09", new Vector2(-0.15f, -16.95f), design, "R2 鼓凳挪到画案南侧东边");
        var st2 = Object.Instantiate(stool.gameObject, stool.parent); st2.name = "WD13_09b_鼓凳（开光，画案南侧西）";
        st2.transform.position += new Vector3(-0.95f - (-0.15f), 0, 0);
        L($"R2 复制鼓凳 → {BS(RB(st2))}"); design.AppendLine($"ADD WD13_09b WD13_09 {-0.80f:F4} 0");
        // ---------- R3 书房北门 ----------
        OpenDoor();
        // ---------- R4 树池 ----------
        var box = new Bounds(); box.SetMinMax(new Vector3(13.85f, 0.79f, 16.15f), new Vector3(14.95f, 2.70f, 16.86f));
        RemoveInside(box, "盆景架");
        BuildPit(r7);
        // ---------- R5 旧棍 ----------
        Stick(r7);
        // ---------- R6 米箩 ----------
        Basket(r7);
        // ---------- R8 序 ----------
        var pg = new GameObject("序_动态迎客站位_1217"); pg.transform.SetParent(r7, false); pg.transform.position = new Vector3(-12.6f, 0, -21.2f);
        var pb = pg.AddComponent<DscPrologueBlocking>(); pb.obstacles = DscPrologueBlocking.CollectObstacles();
        L($"R8 门前空地障碍 {pb.obstacles.Count} 个：" + string.Join("；", pb.obstacles.Select(o => $"({o.xMin:F2},{o.yMin:F2})–({o.xMax:F2},{o.yMax:F2})")));
        Test(pb.obstacles);
        // 碰撞检查
        foreach (var id in new[] { "WD13_14_", "WD13_09_", "WD13_09b_" }) Overlaps(Object.FindObjectsOfType<Transform>(true).First(t => t.name.StartsWith(id)).gameObject);
        EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc); L("场景已存");
        File.WriteAllText(W + "design_patch.txt", design.ToString(), new UTF8Encoding(false));
        Shots();
        File.WriteAllText(W + "r7_log.txt", sb.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(0);
    }

    static void MoveTo(string id, Vector2 target, StringBuilder design, string why)
    {
        var t = Object.FindObjectsOfType<Transform>(true).First(x => x.name.StartsWith(id + "_"));
        var b = RB(t.gameObject); var d = new Vector3(target.x - b.center.x, 0, target.y - b.center.z);
        if (d.magnitude < 0.01f) { L($"{why}：已在位（{b.center.x:F2},{b.center.z:F2}）"); return; }
        t.position += d; L($"{why}：{Path(t)} 中心 ({b.center.x:F2},{b.center.z:F2}) → ({target.x:F2},{target.y:F2})，挪 ({d.x:F3},{d.z:F3})，现 {BS(RB(t.gameObject))}");
        design.AppendLine($"MOVE {id} {d.x:F4} {d.z:F4}");
    }

    static void Overlaps(GameObject g)
    {
        var b = RB(g); var mine = new HashSet<Renderer>(g.GetComponentsInChildren<Renderer>(true));
        foreach (var r in Object.FindObjectsOfType<Renderer>())
        {
            if (mine.Contains(r) || !r.bounds.Intersects(b)) continue; var p = Path(r.transform);
            if (p.StartsWith("Temple/")) continue;
            var o = r.bounds; float ox = Mathf.Min(b.max.x, o.max.x) - Mathf.Max(b.min.x, o.min.x), oz = Mathf.Min(b.max.z, o.max.z) - Mathf.Max(b.min.z, o.min.z), oy = Mathf.Min(b.max.y, o.max.y) - Mathf.Max(b.min.y, o.min.y);
            if (ox > 0.01f && oz > 0.01f && oy > 0.01f) L($"  重叠 {g.name} × {p}（{ox:F2}×{oz:F2}×{oy:F2}）");
        }
    }

    // 书房北门四扇：扇1、扇4 是两边固定扇；扇2、扇3 是活扇（现在开了约 70°）。全开 = 活扇转到和固定扇平行，贴在固定扇屋内一侧。
    static void OpenDoor()
    {
        var door = Object.FindObjectsOfType<Transform>(true).First(t => t.name.StartsWith("WD13_D1"));
        Transform S(int i) => door.Find("扇" + i);
        foreach (var (mv, fix, dirx) in new[] { (S(2), S(1), 1f), (S(3), S(4), -1f) })
        {
            var bf = RB(fix.gameObject); var bm0 = RB(mv.gameObject);
            mv.rotation = fix.rotation;
            var bm = RB(mv.gameObject);
            // 贴在固定扇屋内（南，-z）一侧，留 1 cm
            var target = new Vector3(bf.center.x, bm.center.y, bf.min.z - 0.01f - bm.extents.z);
            mv.position += target - bm.center;
            L($"R3 {mv.name}：{BS(bm0)} → {BS(RB(mv.gameObject))}（贴 {fix.name} 屋内侧）");
        }
        var a = RB(S(1).gameObject); var b = RB(S(4).gameObject);
        L($"R3 门洞净宽（扇1 东沿到扇4 西沿）{b.min.x - a.max.x:F2} m");
    }

    // 去掉合并网格里整块落在 box 里的三角形（盆景架＋花盆＋小盆景＋描线），新网格另存，原网格资源不动
    static void RemoveInside(Bounds box, string what)
    {
        int nObj = 0, nTri = 0;
        foreach (var mf in Object.FindObjectsOfType<MeshFilter>(true))
        {
            var r = mf.GetComponent<Renderer>(); if (!r || !mf.sharedMesh || !r.bounds.Intersects(box)) continue;
            if (!Path(mf.transform).StartsWith("Temple/")) continue;
            var me = mf.sharedMesh; if (!me.isReadable) { L("不可读 " + Path(mf.transform)); continue; }
            var m = mf.transform.localToWorldMatrix; var v = me.vertices;
            var inside = v.Select(p => box.Contains(m.MultiplyPoint3x4(p))).ToArray();
            var nm = Object.Instantiate(me); nm.name = me.name.Replace("(Clone)", "") + "_去" + what; int removed = 0;
            for (int s = 0; s < me.subMeshCount; s++)
            {
                var tr = me.GetTriangles(s); var keep = new List<int>(tr.Length);
                for (int i = 0; i < tr.Length; i += 3)
                    if (inside[tr[i]] && inside[tr[i + 1]] && inside[tr[i + 2]]) removed++; else { keep.Add(tr[i]); keep.Add(tr[i + 1]); keep.Add(tr[i + 2]); }
                nm.SetTriangles(keep, s);
            }
            if (removed == 0) { Object.DestroyImmediate(nm); continue; }
            var safe = Path(mf.transform).Replace("/", "_");
            var ap = D + "Meshes/" + safe + "_去" + what + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(ap); if (old) AssetDatabase.DeleteAsset(ap);
            AssetDatabase.CreateAsset(nm, ap);
            L($"R4 {Path(mf.transform)}（act={mf.gameObject.activeInHierarchy}）去掉 {removed} 面，原网格 {AssetDatabase.GetAssetPath(me)}#{me.name} → {ap}");
            mf.sharedMesh = nm; nObj++; nTri += removed;
        }
        L($"R4 去{what}：{nObj} 个网格共 {nTri} 面");
    }

    static Material Mat(string name, Color c, float smooth = 0.1f)
    {
        var p = D + "Mats/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_SpecularHighlights", 0); m.SetFloat("_EnvironmentReflections", 0);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); EditorUtility.SetDirty(m); return m;
    }
    static GameObject Box(Transform p, string n, Vector3 c, Vector3 s, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(p, false); g.transform.position = c; g.transform.localScale = s; g.GetComponent<Renderer>().sharedMaterial = m; return g;
    }
    const float FLOOR = 0.80f, SOIL = 0.86f;
    static readonly Vector3 PIT = new Vector3(14.42f, FLOOR, 16.5f);
    static void BuildPit(Transform r7)
    {
        var g = new GameObject("苹婆树池（后花园西矮墙边）").transform; g.SetParent(r7, false);
        var brick = Mat("树池青砖", new Color(0.52f, 0.50f, 0.47f)); var soil = Mat("树池土", new Color(0.30f, 0.22f, 0.15f));
        float X0 = 13.92f, X1 = 14.92f, Z0 = 16.18f, Z1 = 16.83f, h = 0.14f, w = 0.10f;
        Box(g, "池沿南", new Vector3((X0 + X1) / 2, FLOOR + h / 2, Z0 + w / 2), new Vector3(X1 - X0, h, w), brick);
        Box(g, "池沿北", new Vector3((X0 + X1) / 2, FLOOR + h / 2, Z1 - w / 2), new Vector3(X1 - X0, h, w), brick);
        Box(g, "池沿西", new Vector3(X0 + w / 2, FLOOR + h / 2, (Z0 + Z1) / 2), new Vector3(w, h, Z1 - Z0 - 2 * w), brick);
        Box(g, "池沿东", new Vector3(X1 - w / 2, FLOOR + h / 2, (Z0 + Z1) / 2), new Vector3(w, h, Z1 - Z0 - 2 * w), brick);
        Box(g, "池土", new Vector3((X0 + X1) / 2, SOIL - 0.02f, (Z0 + Z1) / 2), new Vector3(X1 - X0 - 2 * w, 0.04f, Z1 - Z0 - 2 * w), soil);
        L($"R4 树池 x {X0}–{X1} z {Z0}–{Z1}，池沿高 {h} m，土面 y {SOIL}");
        // 时刻一树苗（草绳捆根），三种大树候选共用
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(D + "Tree/pingpo_A_0.glb");
        if (!src) { L("没找到树苗 glb"); return; }
        var sap = (GameObject)PrefabUtility.InstantiatePrefab(src); PrefabUtility.UnpackPrefabInstance(sap, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        sap.name = "苹婆树苗（时刻一，草绳捆根）"; sap.transform.SetParent(g, true);
        sap.transform.position = PIT; var sb0 = RB(sap);
        sap.transform.position += new Vector3(PIT.x - sb0.center.x, SOIL - 0.13f - sb0.min.y, PIT.z - sb0.center.z);  // 土球埋进土里约一半
        foreach (var r in sap.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sap.AddComponent<DscMomentOnly>().from = 1; sap.GetComponent<DscMomentOnly>().to = 1;
        L($"R4 树苗 {BS(RB(sap))}（只在时刻一显示）");
    }
    static void Stick(Transform r7)
    {
        var wood = Mat("旧棍", new Color(0.36f, 0.27f, 0.18f));
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = "旧棍（时刻一，靠西矮墙内侧）"; g.transform.SetParent(r7, false); g.GetComponent<Renderer>().sharedMaterial = wood;
        var a = new Vector3(12.98f, FLOOR, 15.45f); var touch = new Vector3(12.735f, 1.385f, 15.45f);   // 墙内面 x≈12.71，墙顶 1.40
        var dir = (touch - a).normalized; float len = 1.45f;
        g.transform.position = a + dir * len / 2; g.transform.up = dir; g.transform.localScale = new Vector3(0.045f, len / 2, 0.045f);
        g.AddComponent<DscMomentOnly>().to = 1;
        L($"R5 旧棍 底 ({a.x},{a.z}) 靠墙顶，长 {len} m，{BS(g.GetComponent<Renderer>().bounds)}（只在时刻一）");
    }
    static void Basket(Transform r7)
    {
        var src = Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t.name == "米箩" && t.parent && t.parent.name == "喂鸡游戏");
        if (!src) { L("R6 没找到米箩"); return; }
        var g = new GameObject("苹婆树下米箩（时刻五）"); g.transform.SetParent(r7, false);
        var mf = src.GetComponent<MeshFilter>(); var mr = src.GetComponent<MeshRenderer>();
        g.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh; g.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
        g.transform.rotation = src.rotation; g.transform.localScale = src.lossyScale; g.transform.position = new Vector3(15.25f, FLOOR + 0.005f, 16.45f);
        var b = g.GetComponent<Renderer>().bounds; g.transform.position += new Vector3(0, FLOOR + 0.002f - b.min.y, 0);
        var md = g.AddComponent<DscMomentOnly>(); md.from = 5; md.to = 5;
        L($"R6 米箩（复用喂鸡游戏那只的网格）{BS(g.GetComponent<Renderer>().bounds)}，离树池东沿 0.17 m（只在时刻五）");
    }

    static void Test(List<Rect> obs)
    {
        var lines = File.ReadAllLines(W + "samples.txt"); var o = new StringBuilder();
        o.AppendLine("vx,vz,dadx,dadz,peerx,peerz,diff,walk,steps,tries,son,sonx,sonz,genx,genz,pathn,note");
        int ok = 0; float maxd = 0;
        foreach (var ln in lines)
        {
            var f = ln.Split(' ').Select(float.Parse).ToArray(); var v = new Vector2(f[0], f[1]);
            var r = DscPrologueBlocking.Plan(v, obs); if (r.ok) ok++;
            float d = (r.dad - new Vector2(f[2], f[3])).magnitude; maxd = Mathf.Max(maxd, d);
            float minC = 99; for (int i = 1; i < r.dadPath.Count; i++) minC = Mathf.Min(minC, SegDist(DscPrologueBlocking.Circle, r.dadPath[i - 1], r.dadPath[i]));
            o.AppendLine($"{v.x},{v.y},{r.dad.x:F2},{r.dad.y:F2},{f[2]},{f[3]},{d:F2},{r.dadWalk:F1},{r.stepsDown},{r.turnTries},{r.son},{r.sonStand.x:F2},{r.sonStand.y:F2},{r.genshu.x:F2},{r.genshu.y:F2},{r.dadPath.Count},{r.note}；路线离圈心最近 {minC:F2}");
        }
        File.WriteAllText(W + "prologue_test.csv", o.ToString(), new UTF8Encoding(true));
        L($"R8 测 {lines.Length} 个游客站位：排得通 {ok} 个；和衔接页落点最大差 {maxd:F2} m");
    }
    static float SegDist(Vector2 p, Vector2 a, Vector2 b) { var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); return (a + ab * t - p).magnitude; }

    static void Shots()
    {
        Dir(D); var go = new GameObject("R7cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 70; cam.nearClipPlane = 0.05f;
        var rt = new RenderTexture(1600, 1000, 24); cam.targetTexture = rt; Directory.CreateDirectory(W + "shots");
        // PVS 组全关（只看主网格）
        foreach (var t in Object.FindObjectsOfType<Transform>(true).Where(t => t.name == "PVS")) t.gameObject.SetActive(false);
        DscMomentOnly.Reset(); DscMomentOnly.Apply(1);
        var views = new (string, Vector3, Vector3)[] {
            ("R7_01_书房_北门进门看", new Vector3(0, 1.6f, -12.6f), new Vector3(0.2f, 0.8f, -16.4f)),
            ("R7_02_书房_书桌砚台", new Vector3(0.3f, 1.55f, -15.2f), new Vector3(1.7f, 0.75f, -15.6f)),
            ("R7_03_书房_画案南侧鼓凳", new Vector3(-0.5f, 1.6f, -18.0f), new Vector3(-0.5f, 0.4f, -16.6f)),
            ("R7_04_书房_北门从屋里看", new Vector3(0, 1.6f, -16.8f), new Vector3(0, 1.3f, -13.5f)),
            ("R7_05_后花园_游客起点看树池", new Vector3(16.4f, 2.4f, 15.9f), new Vector3(14.3f, 1.0f, 16.4f)),
            ("R7_06_后花园_树池近看", new Vector3(15.6f, 1.9f, 15.2f), new Vector3(14.3f, 1.0f, 16.4f)),
            ("R7_07_后花园_西矮墙旧棍", new Vector3(14.6f, 2.0f, 14.6f), new Vector3(12.9f, 1.1f, 15.6f)),
        };
        foreach (var (n, p, look) in views) { cam.transform.position = p; cam.transform.LookAt(look); Shot(cam, rt, n); }
        DscMomentOnly.Apply(5); cam.transform.position = new Vector3(16.4f, 2.4f, 15.9f); cam.transform.LookAt(new Vector3(14.6f, 0.9f, 16.4f)); Shot(cam, rt, "R7_08_后花园_时刻五米箩");
        DscMomentOnly.Apply(1); Object.DestroyImmediate(go);
    }
    static void Shot(Camera cam, RenderTexture rt, string n)
    {
        cam.Render(); RenderTexture.active = rt; var tx = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tx.Apply();
        File.WriteAllBytes(W + "shots/" + n + ".jpg", tx.EncodeToJPG(88)); RenderTexture.active = null; Object.DestroyImmediate(tx);
    }
}
