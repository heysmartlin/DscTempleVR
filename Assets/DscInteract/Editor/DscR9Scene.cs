// 12-18 水榭（WD01）场景改动（需求来自「免注册绑骨动作资源」会话，用户 12-18 已同意）：
//   1 东墙北段开门洞（剧本 ④ 的「家门」）：x 16.30–16.60 墙体，z 42.70–43.55（北边贴角柱南面，不切角柱），净高到 y 3.50（地面 1.25，净高 2.25 m）
//   2 门洞外三级台阶（园地 0.80 → 0.95 → 1.10 → 台面 1.25，同 12-14 unitylatest 的做法），x 16.80–17.40
//   3 花几乙 WD01_08＋松树盆景 WD01_09 挪出门洞内侧 → 水榭东南角
//   4 榻 WD01_25 往西挪 0.7 m；花几甲 WD01_06＋盆景 WD01_07 挪到门洞外南侧园地
//   5 摇椅右手边加小桌（F58 方几按 0.36×0.36×0.48 装框（12-18 复核：摇椅西扶手伸到 x 15.75，原 0.40 见方与扶手重叠，缩小西挪））
// 直接改 Temple_摆放_1213（同 R7 做法）；墙体原网格资源不动，切过的网格另存 Assets/DscR9_1218/Meshes；可重复跑。
using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement; using System.IO; using System.Text; using System.Linq; using System.Collections.Generic;
public static class DscR9Scene
{
    const string SCENE = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    const string D = "Assets/DscR9_1218/";
    const string W = @"C:\dsc_work\r9_1218\";
    const string TAG = "_开东门";
    // 门洞
    const float DX0 = 16.25f, DX1 = 16.65f, DZ0 = 42.70f, DZ1 = 43.55f, DY0 = 1.255f, DY1 = 3.50f;
    const float WIN = 16.30f, WOUT = 16.60f, FLOOR = 1.25f, GROUND = 0.80f;
    static StringBuilder sb = new StringBuilder();
    static void L(string s) { sb.AppendLine(s); Debug.Log("R9 " + s); }
    static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    static Bounds RB(GameObject g) { var rs = g.GetComponentsInChildren<Renderer>(true); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
    static string BS(Bounds b) => $"({b.min.x:F2},{b.min.y:F2},{b.min.z:F2})–({b.max.x:F2},{b.max.y:F2},{b.max.z:F2})";
    static void Dir(string p) { p = p.TrimEnd('/'); if (AssetDatabase.IsValidFolder(p)) return; var parent = System.IO.Path.GetDirectoryName(p).Replace('\\', '/'); Dir(parent); AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(p)); }
    static Transform Item(string id) => Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t.name.StartsWith(id + "_") && t.parent && t.parent.name.StartsWith("WD01"));

    public static void Batch()
    {
        Dir(D + "Meshes");
        var sc = EditorSceneManager.OpenScene(SCENE);
        var root = GameObject.Find("宗祠摆放_1213");
        var r9 = root.transform.Find("R9_水榭东门_1218"); if (r9) Object.DestroyImmediate(r9.gameObject);
        r9 = new GameObject("R9_水榭东门_1218").transform; r9.SetParent(root.transform, false);
        var design = new StringBuilder();

        CutDoor();
        BuildSteps(r9);
        // 3 花几乙＋盆景 → 东南角（门洞内侧让开；不挡东面美人靠）
        MoveGroup(new[] { "WD01_08", "WD01_09" }, new Vector2(15.95f, 40.62f), FLOOR, design, "3 花几乙＋松树盆景挪到东南角，让出门洞内侧");
        // 4 榻西挪 0.7；花几甲＋盆景 → 门洞外南侧园地
        MoveBy("WD01_25", new Vector3(-0.70f, 0, 0), design, "4 榻往西挪 0.7 m（让开摇椅西侧通道）");
        MoveGroup(new[] { "WD01_06", "WD01_07" }, new Vector2(17.10f, 42.15f), GROUND, design, "4 花几甲＋松树盆景挪到东门洞外南侧园地（榻西挪后原位被占）");
        // 5 小桌
        AddTable(r9, design);

        foreach (var id in new[] { "WD01_25", "WD01_06", "WD01_08", "WD01_27" }) { var t = Item(id); if (t) Overlaps(t.gameObject); }
        foreach (Transform c in r9) Overlaps(c.gameObject);
        EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc); L("场景已存");
        File.WriteAllText(W + "design_patch.txt", design.ToString(), new UTF8Encoding(false));
        Shots();
        File.WriteAllText(W + "r9_log.txt", sb.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(0);
    }

    // ---------------- 网格顶点数据（全部通道一起插值） ----------------
    class MD
    {
        public List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(), w = new List<Vector3>();
        public List<Vector4> t = new List<Vector4>(); public List<Color> c = new List<Color>();
        public List<Vector4>[] uv = new List<Vector4>[4];
        public List<int>[] tri;
        public MD(Mesh m, Matrix4x4 M)
        {
            m.GetVertices(v); m.GetNormals(n); m.GetTangents(t); m.GetColors(c);
            for (int k = 0; k < 4; k++) { uv[k] = new List<Vector4>(); m.GetUVs(k, uv[k]); }
            foreach (var p in v) w.Add(M.MultiplyPoint3x4(p));
            tri = new List<int>[m.subMeshCount]; for (int s = 0; s < m.subMeshCount; s++) tri[s] = new List<int>(m.GetTriangles(s));
        }
        public int Lerp(int a, int b, float f)
        {
            v.Add(Vector3.LerpUnclamped(v[a], v[b], f)); w.Add(Vector3.LerpUnclamped(w[a], w[b], f));
            if (n.Count > a) n.Add(Vector3.LerpUnclamped(n[a], n[b], f).normalized);
            if (t.Count > a) t.Add(Vector4.LerpUnclamped(t[a], t[b], f));
            if (c.Count > a) c.Add(Color.LerpUnclamped(c[a], c[b], f));
            for (int k = 0; k < 4; k++) if (uv[k].Count > a) uv[k].Add(Vector4.LerpUnclamped(uv[k][a], uv[k][b], f));
            return v.Count - 1;
        }
        // 在 (a,b,c) 三角形里按重心坐标取全部通道，按指定世界坐标、指定法线加一个新顶点
        public int AddFrom(int a, int b, int cc, Vector3 bary, Vector3 world, Vector3 normalWorld, Matrix4x4 inv)
        {
            v.Add(inv.MultiplyPoint3x4(world)); w.Add(world);
            if (n.Count > a) n.Add(inv.MultiplyVector(normalWorld).normalized);
            if (t.Count > a) t.Add(t[a]);
            if (c.Count > a) c.Add(c[a] * bary.x + c[b] * bary.y + c[cc] * bary.z);
            for (int k = 0; k < 4; k++) if (uv[k].Count > a) uv[k].Add(uv[k][a] * bary.x + uv[k][b] * bary.y + uv[k][cc] * bary.z);
            return v.Count - 1;
        }
        public Mesh Build(Mesh src, string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(v); if (n.Count == v.Count) m.SetNormals(n); if (t.Count == v.Count) m.SetTangents(t); if (c.Count == v.Count) m.SetColors(c);
            for (int k = 0; k < 4; k++) if (uv[k].Count == v.Count) m.SetUVs(k, uv[k]);
            m.subMeshCount = tri.Length; for (int s = 0; s < tri.Length; s++) m.SetTriangles(tri[s], s);
            m.RecalculateBounds(); return m;
        }
    }

    static float Ax(Vector3 p, int a) => a == 0 ? p.x : a == 1 ? p.y : p.z;
    // 多边形按轴面切成 外/内 两块；outBelow=true：坐标 < k 的是外
    static void Split(MD d, List<int> poly, int ax, float k, bool outBelow, List<int> outP, List<int> inP)
    {
        const float E = 1e-5f;
        // 整块正好落在切面上：高面（z1=角柱南面、门顶）算外、低面算内 —— 角柱南面整面保留，不重复
        if (poly.All(i => Mathf.Abs(Ax(d.w[i], ax) - k) <= E)) { (outBelow ? inP : outP).AddRange(poly); return; }
        for (int i = 0; i < poly.Count; i++)
        {
            int a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = Ax(d.w[a], ax) - k, db = Ax(d.w[b], ax) - k;
            bool aOn = Mathf.Abs(da) <= E, bOn = Mathf.Abs(db) <= E;
            bool aOut = outBelow ? da < 0 : da > 0, bOut = outBelow ? db < 0 : db > 0;
            if (aOn) { outP.Add(a); inP.Add(a); } else (aOut ? outP : inP).Add(a);
            if (!aOn && !bOn && aOut != bOut) { int m = d.Lerp(a, b, da / (da - db)); outP.Add(m); inP.Add(m); }
        }
    }

    // ---------------- 1 开门洞 ----------------
    static void CutDoor()
    {
        var box = new Bounds(); box.SetMinMax(new Vector3(DX0, DY0, DZ0), new Vector3(DX1, DY1, DZ1));
        var planes = new (int ax, float k, bool below)[] { (0, DX0, true), (0, DX1, false), (2, DZ0, true), (2, DZ1, false), (1, DY0, true), (1, DY1, false) };
        MD srcWall = null; Matrix4x4 srcM = Matrix4x4.identity;
        var wallMf = Object.FindObjectsOfType<MeshFilter>(true).First(m => Path(m.transform) == "Temple/bt_1_2_5");
        foreach (var mf in Object.FindObjectsOfType<MeshFilter>(true))
        {
            var r = mf.GetComponent<Renderer>(); if (!r || !mf.sharedMesh) continue;
            var p = Path(mf.transform); if (!p.StartsWith("Temple/") || mf.name.StartsWith("lines_") || mf.name.Contains("lines_")) continue;
            if (!r.bounds.Intersects(box)) continue;
            var me = mf.sharedMesh;
            if (me.name.EndsWith(TAG)) { L($"1 已切过 {p}（{me.name}）"); continue; }
            if (!me.isReadable) { L("1 不可读 " + p); continue; }
            var M = mf.transform.localToWorldMatrix; var d = new MD(me, M);
            if (mf == wallMf) { srcWall = new MD(me, M); srcM = M; }
            int removed = 0, added = 0;
            for (int s = 0; s < d.tri.Length; s++)
            {
                var src = d.tri[s]; var keep = new List<int>(src.Count);
                for (int i = 0; i < src.Count; i += 3)
                {
                    int a = src[i], b = src[i + 1], c = src[i + 2];
                    var tb = new Bounds(d.w[a], Vector3.zero); tb.Encapsulate(d.w[b]); tb.Encapsulate(d.w[c]);
                    bool hit = tb.max.x > DX0 + 1e-4f && tb.min.x < DX1 - 1e-4f && tb.max.z > DZ0 + 1e-4f && tb.min.z < DZ1 - 1e-4f && tb.max.y > DY0 + 1e-4f && tb.min.y < DY1 - 1e-4f;
                    if (!hit) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
                    var poly = new List<int> { a, b, c }; var outs = new List<List<int>>();
                    foreach (var pl in planes)
                    {
                        var o = new List<int>(); var n = new List<int>(); Split(d, poly, pl.ax, pl.k, pl.below, o, n);
                        if (o.Count >= 3) outs.Add(o); poly = n; if (poly.Count < 3) break;
                    }
                    if (poly.Count >= 3) removed++;
                    foreach (var o in outs) for (int q = 1; q + 1 < o.Count; q++) { keep.Add(o[0]); keep.Add(o[q]); keep.Add(o[q + 1]); added++; }
                }
                d.tri[s] = keep;
            }
            if (removed == 0) continue;
            // 门洞的南侧门边（z=DZ0 面）和顶（y=DY1 面）：只给东墙这一族（bt_1_2_5 及其 PVS 副本）补面；北侧门边就是角柱南面（原有，未切）
            int jam = 0;
            if (r.sharedMaterial && r.sharedMaterial.name.StartsWith("bt_1_2_5")) jam = AddJambs(d, M, srcWall ?? new MD(wallMf.sharedMesh, wallMf.transform.localToWorldMatrix), wallMf.transform.localToWorldMatrix);
            var nm = d.Build(me, me.name + TAG);
            var ap = D + "Meshes/" + p.Replace("/", "_") + TAG + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(ap)) AssetDatabase.DeleteAsset(ap);
            AssetDatabase.CreateAsset(nm, ap);
            L($"1 {p}（act={mf.gameObject.activeInHierarchy}）门洞内去掉 {removed} 个三角形、切边补 {added} 个、门边/门顶补 {jam} 个；原网格 {AssetDatabase.GetAssetPath(me)}#{me.name} 不动 → {ap}");
            mf.sharedMesh = nm;
        }
        L($"1 门洞：墙体 x {WIN}–{WOUT}，z {DZ0}–{DZ1}（净宽 {DZ1 - DZ0:F2} m），台面 y {FLOOR} 到门顶 {DY1}（净高 {DY1 - FLOOR:F2} m），北边是角柱 x 16.05–16.60 的南面");
    }

    // 在 src 网格里找世界坐标 pt 所在、法线朝 nrm 的三角形，取重心
    static bool Find(MD src, Vector3 pt, Vector3 nrm, out int a, out int b, out int c, out Vector3 bary)
    {
        a = b = c = -1; bary = Vector3.zero; float best = 1e9f;
        foreach (var tr in src.tri)
            for (int i = 0; i < tr.Count; i += 3)
            {
                Vector3 A = src.w[tr[i]], B = src.w[tr[i + 1]], C = src.w[tr[i + 2]];
                var nn = Vector3.Cross(B - A, C - A); if (nn.sqrMagnitude < 1e-10f) continue; nn.Normalize();
                if (Vector3.Dot(nn, nrm) < 0.95f) continue;
                float dist = Mathf.Abs(Vector3.Dot(pt - A, nn)); if (dist > 0.02f) continue;
                var q = pt - nn * Vector3.Dot(pt - A, nn);
                var v0 = B - A; var v1 = C - A; var v2 = q - A;
                float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1), d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
                float den = d00 * d11 - d01 * d01; if (Mathf.Abs(den) < 1e-12f) continue;
                float vv = (d11 * d20 - d01 * d21) / den, ww = (d00 * d21 - d01 * d20) / den, uu = 1 - vv - ww;
                float outside = Mathf.Max(0, -uu) + Mathf.Max(0, -vv) + Mathf.Max(0, -ww);
                float score = outside + dist;
                if (score < best) { best = score; a = tr[i]; b = tr[i + 1]; c = tr[i + 2]; bary = new Vector3(Mathf.Clamp01(uu), Mathf.Clamp01(vv), Mathf.Clamp01(ww)); var s = bary.x + bary.y + bary.z; bary /= s; }
            }
        return a >= 0 && best < 0.05f;
    }

    // 门边/门顶：顶点属性取东墙外立面（x=16.60、朝东）紧挨门洞那一条，薄面两面都补（原墙也是双面）
    static int AddJambs(MD d, Matrix4x4 M, MD src, Matrix4x4 srcM)
    {
        var inv = M.inverse; int n = 0; var tri = d.tri[0];
        // 从源网格（东墙原网格）取属性，再按世界坐标加进 d：源与 d 同材质同贴图集，uv 通用
        int Add(Vector3 world, Vector3 samplePt, Vector3 nrm)
        {
            if (!Find(src, samplePt, Vector3.right, out var a, out var b, out var c, out var bary)) { L($"  门边取样失败 {samplePt:F3}"); return -1; }
            d.v.Add(inv.MultiplyPoint3x4(world)); d.w.Add(world);
            if (d.n.Count == d.v.Count - 1) d.n.Add(inv.MultiplyVector(nrm).normalized);
            if (d.t.Count == d.v.Count - 1) d.t.Add(src.t.Count > a ? src.t[a] : new Vector4(1, 0, 0, 1));
            if (d.c.Count == d.v.Count - 1) d.c.Add(src.c.Count > a ? src.c[a] * bary.x + src.c[b] * bary.y + src.c[c] * bary.z : Color.white);
            for (int k = 0; k < 4; k++) if (d.uv[k].Count == d.v.Count - 1) d.uv[k].Add(src.uv[k].Count > a ? src.uv[k][a] * bary.x + src.uv[k][b] * bary.y + src.uv[k][c] * bary.z : Vector4.zero);
            return d.v.Count - 1;
        }
        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 s0, Vector3 s1, Vector3 s2, Vector3 s3, Vector3 nrm)
        {
            foreach (var sign in new[] { 1f, -1f })
            {
                var nn = nrm * sign;
                int i0 = Add(p0, s0, nn), i1 = Add(p1, s1, nn), i2 = Add(p2, s2, nn), i3 = Add(p3, s3, nn);
                if (i0 < 0 || i1 < 0 || i2 < 0 || i3 < 0) return;
                bool flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), nn) < 0;
                if (!flip) { tri.AddRange(new[] { i0, i1, i2, i0, i2, i3 }); } else { tri.AddRange(new[] { i0, i2, i1, i0, i3, i2 }); }
                n += 2;
            }
        }
        // 南门边 z=DZ0，朝 +z（门洞里）；取样点：东立面 x=16.60、z 稍往南 1 cm
        float zs = DZ0 - 0.01f;
        Quad(new Vector3(WIN, FLOOR, DZ0), new Vector3(WOUT, FLOOR, DZ0), new Vector3(WOUT, DY1, DZ0), new Vector3(WIN, DY1, DZ0),
             new Vector3(WOUT, FLOOR + 0.01f, zs), new Vector3(WOUT, FLOOR + 0.01f, zs), new Vector3(WOUT, DY1, zs), new Vector3(WOUT, DY1, zs), Vector3.forward);
        // 门顶 y=DY1，朝 -y；取样点：东立面门顶上方 1 cm
        float ys = DY1 + 0.01f;
        Quad(new Vector3(WIN, DY1, DZ0), new Vector3(WOUT, DY1, DZ0), new Vector3(WOUT, DY1, DZ1), new Vector3(WIN, DY1, DZ1),
             new Vector3(WOUT, ys, DZ0), new Vector3(WOUT, ys, DZ0), new Vector3(WOUT, ys, DZ1), new Vector3(WOUT, ys, DZ1), Vector3.down);
        return n;
    }

    // ---------------- 2 台阶 ----------------
    static void BuildSteps(Transform r9)
    {
        var side = Object.FindObjectsOfType<MeshFilter>(true).First(m => Path(m.transform) == "Temple/bt_0_2_5");   // 台基东立面 x=16.80
        var top = Object.FindObjectsOfType<MeshFilter>(true).First(m => Path(m.transform) == "Temple/bt_0_1_5");    // 台面 y=1.25
        var S = new MD(side.sharedMesh, side.transform.localToWorldMatrix); var T = new MD(top.sharedMesh, top.transform.localToWorldMatrix);
        var g = new GameObject("东门台阶（三级，园地 0.80→台面 1.25）"); g.transform.SetParent(r9, false);
        var d = new MD(new Mesh(), Matrix4x4.identity); d.tri = new[] { new List<int>(), new List<int>() };
        bool hasC = S.c.Count > 0;
        int Add(Vector3 p, MD src, Vector3 sp, Vector3 sn, Vector3 nrm)
        {
            if (!Find(src, sp, sn, out var a, out var b, out var c, out var bary)) { L($"  台阶取样失败 {sp:F3}"); a = src.tri[0][0]; b = a; c = a; bary = new Vector3(1, 0, 0); }
            d.v.Add(p); d.w.Add(p); d.n.Add(nrm);
            if (src.c.Count > 0) d.c.Add(src.c[a] * bary.x + src.c[b] * bary.y + src.c[c] * bary.z); else d.c.Add(Color.white);
            for (int k = 0; k < 4; k++) d.uv[k].Add(src.uv[k].Count > a ? src.uv[k][a] * bary.x + src.uv[k][b] * bary.y + src.uv[k][c] * bary.z : Vector4.zero);
            return d.v.Count - 1;
        }
        void Quad(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, System.Func<Vector3, Vector3> map, MD src, Vector3 sn, Vector3 nrm)
        {
            int i0 = Add(p0, src, map(p0), sn, nrm), i1 = Add(p1, src, map(p1), sn, nrm), i2 = Add(p2, src, map(p2), sn, nrm), i3 = Add(p3, src, map(p3), sn, nrm);
            bool flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), nrm) < 0;
            if (!flip) d.tri[sub].AddRange(new[] { i0, i1, i2, i0, i2, i3 }); else d.tri[sub].AddRange(new[] { i0, i2, i1, i0, i3, i2 });
        }
        const float Z0 = 42.55f, Z1 = 43.70f, YB = 0.75f;
        var steps = new[] { (x0: 16.80f, x1: 17.10f, top: 1.10f), (x0: 17.10f, x1: 17.40f, top: 0.95f) };
        System.Func<Vector3, Vector3> onSide = p => new Vector3(16.80f, Mathf.Clamp(p.y, 0.81f, 1.24f), Mathf.Clamp(p.z, 39.7f, 44.0f));   // 立面：按 (y,z) 取台基东立面
        System.Func<Vector3, Vector3> onTop = p => new Vector3(16.70f, 1.25f, Mathf.Clamp(p.z, 39.7f, 44.0f));                              // 踏面：取台面东沿那一条
        foreach (var s in steps)
        {
            // 踏面（台面材质，子网格 1）
            Quad(1, new Vector3(s.x0, s.top, Z0), new Vector3(s.x1, s.top, Z0), new Vector3(s.x1, s.top, Z1), new Vector3(s.x0, s.top, Z1), onTop, T, Vector3.up, Vector3.up);
            // 正面（朝东）
            Quad(0, new Vector3(s.x1, YB, Z0), new Vector3(s.x1, s.top, Z0), new Vector3(s.x1, s.top, Z1), new Vector3(s.x1, YB, Z1), onSide, S, Vector3.right, Vector3.right);
            // 南、北侧面
            Quad(0, new Vector3(s.x0, YB, Z0), new Vector3(s.x1, YB, Z0), new Vector3(s.x1, s.top, Z0), new Vector3(s.x0, s.top, Z0), onSide, S, Vector3.right, Vector3.back);
            Quad(0, new Vector3(s.x0, YB, Z1), new Vector3(s.x0, s.top, Z1), new Vector3(s.x1, s.top, Z1), new Vector3(s.x1, YB, Z1), onSide, S, Vector3.right, Vector3.forward);
        }
        var m = d.Build(null, "东门台阶_1218");
        var ap = D + "Meshes/东门台阶_1218.asset"; if (AssetDatabase.LoadAssetAtPath<Mesh>(ap)) AssetDatabase.DeleteAsset(ap); AssetDatabase.CreateAsset(m, ap);
        g.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { side.GetComponent<Renderer>().sharedMaterial, top.GetComponent<Renderer>().sharedMaterial };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        g.isStatic = true;
        L($"2 台阶 x 16.80–17.40、z {Z0}–{Z1}：上级 x 16.80–17.10 顶 1.10，下级 x 17.10–17.40 顶 0.95（每级高 0.15，踏面深 0.30）；立面用台基材质 {mr.sharedMaterials[0].name}、踏面用台面材质 {mr.sharedMaterials[1].name}，贴图坐标取台基东立面/台面东沿 → {BS(mr.bounds)}");
    }

    // ---------------- 家具 ----------------
    static void MoveBy(string id, Vector3 dlt, StringBuilder design, string why)
    {
        var t = Item(id); if (!t) { L("没找到 " + id); return; }
        var b0 = RB(t.gameObject);
        var orig = new Vector2(14.35f, 43.223f);   // 设计表原位（榻），重复跑时按原位判断
        if (id == "WD01_25" && Mathf.Abs(b0.center.x - (orig.x + dlt.x)) < 0.02f) { L($"{why}：已在位 {BS(b0)}"); return; }
        t.position += dlt; L($"{why}：{BS(b0)} → {BS(RB(t.gameObject))}"); design.AppendLine($"MOVE {id} {dlt.x:F4} {dlt.z:F4}");
    }
    static void MoveGroup(string[] ids, Vector2 c, float floorY, StringBuilder design, string why)
    {
        var host = Item(ids[0]); if (!host) { L("没找到 " + ids[0]); return; }
        var b = RB(host.gameObject); var dlt = new Vector3(c.x - b.center.x, floorY - b.min.y, c.y - b.center.z);
        if (dlt.magnitude < 0.005f) { L($"{why}：已在位 {BS(b)}"); return; }
        foreach (var id in ids)
        {
            var t = Item(id); if (!t) { L("没找到 " + id); continue; }
            var b0 = RB(t.gameObject); t.position += dlt;
            L($"{why}：{id} {BS(b0)} → {BS(RB(t.gameObject))}");
            design.AppendLine($"MOVE {id} {dlt.x:F4} {dlt.z:F4} dy {dlt.y:F4}");
        }
    }
    static void AddTable(Transform r9, StringBuilder design)
    {
        var src = Item("WD01_15"); if (!src) { L("没找到方几 WD01_15"); return; }
        foreach (var x in src.parent.Cast<Transform>().Where(t => t.name.StartsWith("WD01_27_")).ToList()) Object.DestroyImmediate(x.gameObject);
        var g = Object.Instantiate(src.gameObject, src.parent); g.name = "WD01_27_小桌（摇椅右手）";
        g.transform.rotation = src.rotation;
        var b = RB(g); var ls = g.transform.localScale;
        g.transform.localScale = new Vector3(ls.x * 0.36f / b.size.x, ls.y * 0.48f / b.size.y, ls.z * 0.36f / b.size.z);
        b = RB(g); g.transform.position += new Vector3(15.36f - b.center.x, FLOOR - b.min.y, 42.80f - b.center.z);
        L($"5 小桌（复制方几 F58 WD01_15，按 0.36×0.36×0.48 装框（12-18 复核：摇椅西扶手伸到 x 15.75，原 0.40 见方与扶手重叠，缩小西挪））→ {BS(RB(g))}，桌面高 {RB(g).max.y - FLOOR:F2} m");
        design.AppendLine("ADD WD01_27 F58 x 15.36 z 42.80 yaw 0 nw 0.36 nd 0.36 h 0.48");
    }
    static void Overlaps(GameObject g)
    {
        var b = RB(g); var mine = new HashSet<Renderer>(g.GetComponentsInChildren<Renderer>(true));
        foreach (var r in Object.FindObjectsOfType<Renderer>())
        {
            if (mine.Contains(r) || !r.bounds.Intersects(b)) continue; var p = Path(r.transform);
            if (p.StartsWith("Temple/") && !p.StartsWith("Temple/bt_1_2_5")) continue;
            if (p.Contains("LOD1")) continue;
            var o = r.bounds; float ox = Mathf.Min(b.max.x, o.max.x) - Mathf.Max(b.min.x, o.min.x), oz = Mathf.Min(b.max.z, o.max.z) - Mathf.Max(b.min.z, o.min.z), oy = Mathf.Min(b.max.y, o.max.y) - Mathf.Max(b.min.y, o.min.y);
            if (ox > 0.01f && oz > 0.01f && oy > 0.01f) L($"  包围盒重叠 {g.name} × {p}（{ox:F2}×{oz:F2}×{oy:F2}）");
        }
    }

    static void Shots()
    {
        var dir = W + "shots_after"; Directory.CreateDirectory(dir);
        var cg = new GameObject("cam"); var cam = cg.AddComponent<Camera>(); cam.fieldOfView = 70; cam.nearClipPlane = 0.05f;
        var rt = new RenderTexture(1600, 1000, 24); cam.targetTexture = rt;
        var list = new[] {
            ("01_西南角游客位看", new Vector3(12.75f, 2.85f, 41.0f), new Vector3(15.5f, 1.6f, 43.0f)),
            ("02_南面看北", new Vector3(14.35f, 2.9f, 39.2f), new Vector3(14.35f, 1.6f, 43.0f)),
            ("03_东园看东墙", new Vector3(19.5f, 2.4f, 43.3f), new Vector3(16.6f, 1.8f, 43.3f)),
            ("04_俯视", new Vector3(14.6f, 8.5f, 42.2f), new Vector3(14.6f, 0f, 42.3f)),
            ("05_东北角看西南", new Vector3(16.2f, 2.9f, 43.9f), new Vector3(13.0f, 1.3f, 41.0f)),
            ("06_屋里看东门洞", new Vector3(14.2f, 2.6f, 43.1f), new Vector3(16.6f, 2.2f, 43.12f)),
            ("07_东园斜看门洞台阶", new Vector3(18.6f, 2.2f, 41.6f), new Vector3(16.9f, 1.5f, 43.1f)),
            ("08_东园正看门洞", new Vector3(19.2f, 1.9f, 43.12f), new Vector3(16.5f, 1.9f, 43.12f)),
            ("09_门洞口看摇椅小桌", new Vector3(16.45f, 2.75f, 43.12f), new Vector3(15.4f, 1.5f, 42.4f)),
            ("10_东南角与花几", new Vector3(14.6f, 2.5f, 41.4f), new Vector3(16.0f, 1.6f, 40.6f)),
            ("11_园地看门外花几", new Vector3(18.4f, 2.0f, 40.9f), new Vector3(17.1f, 1.1f, 42.2f)) };
        foreach (var (n, p, at) in list)
        {
            cg.transform.position = p; cg.transform.LookAt(at); cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            File.WriteAllBytes(System.IO.Path.Combine(dir, n + ".jpg"), tex.EncodeToJPG(92)); RenderTexture.active = null; Object.DestroyImmediate(tex);
        }
        Object.DestroyImmediate(cg);
    }
}
