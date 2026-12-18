// 12-17 用户：三折戏删减（V19）、天井加 9 个戏曲人物能正常显示、婚礼那天南面正门要布置。
//   只动 Temple_摆放_1213：
//   1) TJ_天井婚礼布置 下的 Yun18 换成 Yun19（V19 删减版），解开预制体；
//   2) 九个戏曲人物（XQ01–09 静止飘浮件，原件 4 万面，2 倍大）按戏位放进三折，选哪一折就显示哪一折的人；
//   3) 新建「正门婚礼布置_1217」（名字带「婚礼」，头显打包时自动只在时刻二显示）：门廊结彩、门楣红绸花球、一对囍字大红灯笼、婚联、鞭炮、红毡、门内囍字。
//   网格存 Assets/DscWed1217/Meshes，材质用现成的天井婚礼材质（红绸/金边/囍/红毡/鞭炮）+ 新婚联、金囍、灯笼红。
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Obj = UnityEngine.Object;

public static class DscWed1217
{
    const string D = "Assets/DscWed1217/";
    const string Scene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    static StringBuilder log = new StringBuilder();
    static void L(string s) { log.AppendLine(s); Debug.Log("WED1217 " + s); }

    // 每折戏位（按 Spots18 顺序）放哪个人
    public static readonly string[][] Cast = {
        null,
        new[] { "XQ09", "XQ07", "XQ04" },                                         // 槐荫为媒：七姐、董永（状元红蟒）、黄衣翎子
        new[] { "XQ09", "XQ08", "XQ01", "XQ02", "XQ03", "XQ04", "XQ07" },         // 七姐织锦
        new[] { "XQ09", "XQ07", "XQ08", "XQ01", "XQ02", "XQ03", "XQ04", "XQ05", "XQ06" }, // 天姬送子：九人
    };
    public static readonly Dictionary<string, string> Names = new Dictionary<string, string> {
        {"XQ01","仙女_紫衣"},{"XQ02","仙女_浅绿A"},{"XQ03","仙女_浅绿B"},{"XQ04","黄衣翎子"},{"XQ05","蓝衣衙役"},
        {"XQ06","绿衣衙役"},{"XQ07","状元红蟒"},{"XQ08","仙女_粉衣"},{"XQ09","七姐凤冠"} };

    public static void Batch()
    {
        int code = 0;
        try { Run(); } catch (Exception e) { Debug.LogException(e); L("ERR " + e); code = 1; }
        Directory.CreateDirectory(@"C:\dsc_work\wed1217");
        File.WriteAllText(@"C:\dsc_work\wed1217\wed1217_log.txt", log.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }

    static void Run()
    {
        foreach (var d in new[] { D, D + "Meshes", D + "Mats" }) if (!AssetDatabase.IsValidFolder(d.TrimEnd('/'))) { var p = d.TrimEnd('/'); AssetDatabase.CreateFolder(Path.GetDirectoryName(p).Replace('\\', '/'), Path.GetFileName(p)); }
        EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
        var tj = Obj.FindObjectsOfType<Transform>(true).First(t => t.name == "TJ_天井婚礼布置");
        var root = tj.parent;
        // 1) Yun18 → Yun19
        foreach (var t in tj.Cast<Transform>().Where(t => t.name == "Yun18" || t.name == "Yun19" || t.name.StartsWith("天妃送子 · 如意三折")).ToArray()) { L("删旧实例 " + t.name); Obj.DestroyImmediate(t.gameObject); }
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TJDay/Yun19.prefab");
        if (!pf) throw new Exception("没有 Assets/TJDay/Yun19.prefab（先导入 Opera19.unitypackage）");
        var yun = (GameObject)PrefabUtility.InstantiatePrefab(pf, tj);
        yun.transform.localPosition = Vector3.zero; yun.transform.localRotation = Quaternion.identity; yun.transform.position = Vector3.zero;
        PrefabUtility.UnpackPrefabInstance(yun, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        yun.name = "Yun19";
        var op = yun.GetComponent<Dsc.Stage.WeddingOpera17>();
        L("装入 Yun19 到 " + root.name + "/" + tj.name);
        // 2) 戏曲人物
        int nFig = 0;
        for (int i = 1; i < 4; i++)
        {
            var spots = op.scenes[i].transform.Cast<Transform>().Where(t => t.name.StartsWith("戏位_")).OrderBy(t => int.Parse(t.name.Substring(3))).ToArray();
            for (int j = 0; j < spots.Length && j < Cast[i].Length; j++)
            {
                var c = Cast[i][j];
                var g = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/XQFigures/" + c + ".glb");
                if (!g) { L("缺人物 " + c); continue; }
                var f = (GameObject)PrefabUtility.InstantiatePrefab(g, spots[j]);
                f.name = c + "_" + Names[c];
                f.transform.localRotation = Quaternion.identity; f.transform.localScale = Vector3.one * 2f; f.transform.position = spots[j].position;
                var rs = f.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                f.transform.position += spots[j].position - new Vector3(b.center.x, b.min.y, b.center.z);
                foreach (var r in rs) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
                Gauze(rs);
                nFig++;
                L($"  {op.scenes[i].name} 戏位_{j + 1} {f.name} 高 {b.size.y:F2} 宽 {b.size.x:F2} 脚底 {spots[j].position.ToString("F2")}");
            }
        }
        op.Select(0);
        L($"人物放了 {nFig} 个");
        // 12-17 晚 用户：雾气应在鼎的高度，扇子和花飘在雾气上面 → 不再在人物脚下放云团，改天井贴地低雾
        float dingTop = DingTop(out var dingName); L($"鼎顶 {dingTop:F2} m（{dingName}）");
        LowFog(yun.transform, dingTop);
        RaiseFans(yun.transform, dingTop);
        // 3) 正门婚礼布置
        foreach (var t in root.Cast<Transform>().Where(t => t.name == "正门婚礼布置_1217").ToArray()) Obj.DestroyImmediate(t.gameObject);
        var gate = new GameObject("正门婚礼布置_1217").transform; gate.SetParent(root, false); gate.position = Vector3.zero;
        BuildGate(gate);
        GateSilk(gate, tj);
        EditorSceneManager.MarkSceneDirty(gate.gameObject.scene);
        if (!EditorSceneManager.SaveScene(gate.gameObject.scene)) throw new Exception("存场景失败");
        AssetDatabase.SaveAssets();
        L("场景已存");
        Shots(op);
        L("WED1217 OK");
    }

    // ---------- 网格工具 ----------
    class MB
    {
        public List<Vector3> v = new List<Vector3>(); public List<Vector2> uv = new List<Vector2>(); public List<int> t = new List<int>();
        // outward(p)=该点应朝外的方向；按全部三角形法线与它的点积之和统一翻面（材质都是双面，翻面只为光照法线朝外）
        public void Grid(int n, int m, Func<float, float, Vector3> f, Func<Vector3, Vector3> outward = null, Func<float, float, Vector2> uvf = null)
        {
            int b = v.Count, t0 = t.Count;
            for (int i = 0; i <= n; i++) for (int j = 0; j <= m; j++) { float a = i / (float)n, c = j / (float)m; v.Add(f(a, c)); uv.Add(uvf != null ? uvf(a, c) : new Vector2(a, c)); }
            for (int i = 0; i < n; i++) for (int j = 0; j < m; j++)
                {
                    int k = b + i * (m + 1) + j;
                    t.AddRange(new[] { k, k + 1, k + m + 2, k, k + m + 2, k + m + 1 });
                }
            if (outward == null) return;
            float sum = 0;
            for (int q = t0; q < t.Count; q += 3) { var a = v[t[q]]; var nn = Vector3.Cross(v[t[q + 1]] - a, v[t[q + 2]] - a); sum += Vector3.Dot(nn, outward((a + v[t[q + 1]] + v[t[q + 2]]) / 3f)); }
            if (sum < 0) for (int q = t0; q < t.Count; q += 3) { int x = t[q + 1]; t[q + 1] = t[q + 2]; t[q + 2] = x; }
        }
        public void Cyl(Vector3 a, Vector3 b, float r, int s = 8, float r2 = -1)
        {
            if (r2 < 0) r2 = r; var h = (b - a).normalized; var x = Vector3.Cross(h, Mathf.Abs(h.y) > .9f ? Vector3.right : Vector3.up).normalized; var y = Vector3.Cross(h, x);
            Grid(s, 1, (u, w) => Vector3.Lerp(a, b, w) + (x * Mathf.Cos(u * 6.2832f) + y * Mathf.Sin(u * 6.2832f)) * Mathf.Lerp(r, r2, w), p => { var d = p - a; return d - h * Vector3.Dot(d, h); });
        }
        public void Ellip(Vector3 o, Vector3 r, int n = 16, int m = 10, Func<float, float, float> bump = null)
            => Grid(n, m, (u, w) => { float th = u * 6.2832f, ph = w * 3.1416f; float k = bump != null ? bump(th, ph) : 1f; return o + new Vector3(r.x * Mathf.Sin(ph) * Mathf.Cos(th), -r.y * Mathf.Cos(ph), r.z * Mathf.Sin(ph) * Mathf.Sin(th)) * k; }, p => p - o);
        public void Quad(Vector3 c, Vector3 right, Vector3 up, float w, float h, Vector3 face, float vTile = 1f)
            => Grid(1, 1, (a, b) => c + right * (a - .5f) * w + up * (b - .5f) * h, p => face, (a, b) => new Vector2(a, b * vTile));
        public Mesh Save(string name)
        {
            var m = new Mesh { name = name }; if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            var p = D + "Meshes/" + name + ".asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (old) { EditorUtility.CopySerialized(m, old); return old; }
            AssetDatabase.CreateAsset(m, p); return m;
        }
    }
    static void Put(Transform parent, string name, Mesh mesh, Material mat)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        L($"  {name}：{mesh.triangles.Length / 3} 面");
    }
    // 裙下白纱：glb 里导出成不透明纯白（XQ_Gauze），在 Unity 里平得像白纸板 → 换半透明纱（不反光，双面）。只换材质槽，网格不动。
    public static int Gauze(Renderer[] rs)
    {
        const string p = "Assets/DscWed1217/Mats/戏曲白纱.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m)
        {
            if (!AssetDatabase.IsValidFolder("Assets/DscWed1217")) AssetDatabase.CreateFolder("Assets", "DscWed1217");
            if (!AssetDatabase.IsValidFolder("Assets/DscWed1217/Mats")) AssetDatabase.CreateFolder("Assets/DscWed1217", "Mats");
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "戏曲白纱" };
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetFloat("_Cull", 0f); m.doubleSidedGI = true;
            m.SetColor("_BaseColor", new Color(0.93f, 0.93f, 0.91f, 0.55f));
            m.SetFloat("_Smoothness", 0f); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            AssetDatabase.CreateAsset(m, p);
        }
        int n = 0;
        foreach (var r in rs)
        {
            var ms = r.sharedMaterials; bool ch = false;
            for (int k = 0; k < ms.Length; k++) if (ms[k] && ms[k].name.StartsWith("XQ_Gauze")) { ms[k] = m; ch = true; n++; }
            if (ch) r.sharedMaterials = ms;
        }
        return n;
    }
    static Material Mat(string path) { var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (!m) throw new Exception("缺材质 " + path); return m; }
    static Material NewMat(string name, Material from, Texture2D tex, Color? col = null, Color? emis = null)
    {
        var p = D + "Mats/" + name + ".mat"; var m = new Material(from) { name = name };
        if (tex) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
        if (col.HasValue) { m.SetColor("_BaseColor", col.Value); m.color = col.Value; }
        if (emis.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emis.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        m.SetFloat("_Cull", 0f); m.doubleSidedGI = true;
        var old = AssetDatabase.LoadAssetAtPath<Material>(p); if (old) { EditorUtility.CopySerialized(m, old); return old; }
        AssetDatabase.CreateAsset(m, p); return m;
    }
    static Texture2D Tex(string p) { AssetDatabase.ImportAsset(p); var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p); if (!t) throw new Exception("缺贴图 " + p); return t; }

    // ---------- 正门 ----------
    // 量过：门墙外皮 z −15.20，门洞 x −13.1…−11.3、高 3.4 m，门洞上方门匾底约 4.0 m；门框两边对联板 x −13.9…−13.4 / −11.0…−10.5，板面 z −15.36；
    //       门廊顶 5.95 m，廊柱 x −15.0 / −9.6（前沿 z −18.1）；门墙内皮 z −14.90；地面 0。
    const float GX = -12.2f, WALL = -15.20f, INNER = -14.90f, CEIL = 5.95f, COLZ = -18.05f;
    static void BuildGate(Transform gate)
    {
        var silk = Mat("Assets/DscFit1213/Materials/TJ/红绸_程序.mat");
        var gold = Mat("Assets/DscFit1213/Materials/TJ/金边_程序.mat");
        var xiSq = Mat("Assets/DscFit1213/Materials/TJ/贴片_囍_斗方.mat");
        var carpetM = Mat("Assets/DscFit1213/Materials/TJ/贴片_红毡.mat");
        var crackR = Mat("Assets/DscFit1213/Materials/鞭炮红纸.mat");
        var crackRope = Mat("Assets/DscFit1213/Materials/鞭炮红绳.mat");
        var xiGold = NewMat("囍_金", xiSq, Tex(D + "Tex/囍_金.png"));
        silk = NewMat("红绸_双面", silk, null); gold = NewMat("金边_双面", gold, null);
        var lampM = NewMat("灯笼红", silk, null, new Color(0.80f, 0.12f, 0.10f), new Color(0.42f, 0.07f, 0.03f));
        var coupU = NewMat("婚联_上联", silk, Tex(D + "Tex/婚联_上联.png"), Color.white);
        var coupD = NewMat("婚联_下联", silk, Tex(D + "Tex/婚联_下联.png"), Color.white);

        var red = new MB(); var gd = new MB(); var lamp = new MB(); var xi = new MB(); var sq = new MB();
        // 红绸一段：A→B 下垂 sag，宽 w，面朝 -z（门外）或 +z（门内），带起伏褶
        void Swag(Vector3 A, Vector3 B, float sag, float w, float face)
        {
            red.Grid(40, 3, (t, s) =>
            {
                var p = Vector3.Lerp(A, B, t) + Vector3.down * sag * 4f * t * (1 - t);
                float ww = w * (0.75f + 0.25f * Mathf.Cos(t * 6.2832f * 3f));
                return p + Vector3.up * (s - .5f) * ww + Vector3.forward * face * (0.04f * Mathf.Sin(t * 3.1416f) + 0.03f * Mathf.Sin((s - .5f) * 3.1416f) * Mathf.Cos(t * 6.2832f * 3f));
            }, p => Vector3.forward * face);
        }
        // 绸花球 + 两条垂带
        void Ball(Vector3 c, float R, float tail, float face)
        {
            red.Ellip(c, new Vector3(R, R * .9f, R * .8f), 20, 12, (th, ph) => 1f + 0.2f * Mathf.Abs(Mathf.Sin(th * 3f)) * Mathf.Sin(ph) + 0.08f * Mathf.Sin(ph * 4f));
            for (int s = -1; s <= 1; s += 2)
            {
                var top = c + Vector3.down * R * .6f + Vector3.right * s * R * .35f + Vector3.forward * face * R * .5f;
                red.Grid(14, 2, (t, q) => top + Vector3.down * tail * t + Vector3.right * s * (0.12f * t + 0.04f * Mathf.Sin(t * 7f)) + Vector3.right * (q - .5f) * (R * .55f * (1 + .6f * t)) + Vector3.forward * face * 0.03f * Mathf.Sin(t * 5f), p => Vector3.forward * face);
                gd.Cyl(top + Vector3.down * tail * 0.98f + Vector3.right * s * 0.12f - Vector3.right * R * .3f, top + Vector3.down * tail * 0.98f + Vector3.right * s * 0.12f + Vector3.right * R * .3f, 0.012f, 6);
            }
        }
        // 门廊结彩：两柱之间三段垂彩 + 四个绸花，中段底下一个大花球
        float zP = COLZ, yP = 5.70f; var xs = new[] { -15.0f, -13.2f, -11.4f, -9.6f };
        for (int k = 0; k < 3; k++) Swag(new Vector3(xs[k], yP, zP), new Vector3(xs[k + 1], yP, zP), k == 1 ? 0.55f : 0.42f, 0.36f, -1);
        for (int k = 0; k < 4; k++) Ball(new Vector3(xs[k], yP - .05f, zP - .06f), 0.2f, 0.7f, -1);
        Ball(new Vector3(-12.3f, yP - 0.55f - 0.12f, zP - .08f), 0.32f, 1.25f, -1);
        // 门楣红绸花球（门洞上方）
        Swag(new Vector3(-13.95f, 3.78f, WALL - .05f), new Vector3(-10.45f, 3.78f, WALL - .05f), 0.22f, 0.26f, -1);
        Ball(new Vector3(GX, 3.52f, WALL - .14f), 0.24f, 0.75f, -1);
        // 门内（门厅一侧）同样一道
        Swag(new Vector3(-13.6f, 3.70f, INNER + .05f), new Vector3(-10.8f, 3.70f, INNER + .05f), 0.18f, 0.24f, 1);
        Ball(new Vector3(GX, 3.48f, INNER + .14f), 0.2f, 0.6f, 1);
        // 一对囍字大红灯笼（门廊顶吊下，门两侧对联外前方）
        foreach (float lx in new[] { -14.35f, -10.05f })
        {
            var c = new Vector3(lx, 4.35f, -16.55f); var R = new Vector3(0.42f, 0.36f, 0.42f);
            lamp.Ellip(c, R, 24, 14, (th, ph) => 1f + 0.025f * Mathf.Cos(th * 16f) * Mathf.Sin(ph));
            gd.Cyl(c + Vector3.up * (R.y - .03f), c + Vector3.up * (R.y + .07f), 0.17f, 16);
            gd.Cyl(c + Vector3.down * (R.y - .03f), c + Vector3.down * (R.y + .07f), 0.17f, 16);
            gd.Cyl(c + Vector3.up * (R.y + .07f), new Vector3(lx, CEIL, -16.55f), 0.012f, 6);
            for (int q = 0; q < 10; q++) { float a = q * 0.628f; var o = c + Vector3.down * (R.y + .07f) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.08f; red.Cyl(o, o + Vector3.down * 0.42f, 0.018f, 5, 0.008f); }
            foreach (float s in new[] { -1f, 1f }) xi.Quad(c + Vector3.forward * s * (R.z * 1.035f + .005f), Vector3.right * -s, Vector3.up, 0.44f, 0.44f, Vector3.forward * s);
        }
        // 婚联（贴在原对联板外面 2 cm）
        var cu = new MB(); cu.Quad(new Vector3(-10.75f, 2.15f, -15.385f), Vector3.right, Vector3.up, 0.5f, 2.4f, Vector3.back);
        var cd = new MB(); cd.Quad(new Vector3(-13.65f, 2.15f, -15.385f), Vector3.right, Vector3.up, 0.5f, 2.4f, Vector3.back);
        // 门内墙两边囍字斗方
        foreach (float qx in new[] { -13.95f, -10.45f }) sq.Quad(new Vector3(qx, 2.1f, INNER + .012f), Vector3.left, Vector3.up, 0.62f, 0.62f, Vector3.forward);
        // 门外墙对联外侧再贴一对斗方
        foreach (float qx in new[] { -14.55f, -9.85f }) sq.Quad(new Vector3(qx, 2.35f, WALL - .012f), Vector3.right, Vector3.up, 0.55f, 0.55f, Vector3.back);
        // 鞭炮：廊柱内侧各挂一串
        var ck = new MB(); var rope = new MB();
        foreach (float bx in new[] { -14.7f, -9.9f })
        {
            float top = 5.6f, bot = 2.5f; var z = COLZ + .05f;
            rope.Cyl(new Vector3(bx, top + .2f, z), new Vector3(bx, bot - .05f, z), 0.01f, 6);
            int rows = Mathf.RoundToInt((top - bot) / 0.055f);
            for (int r = 0; r < rows; r++)
            {
                float y = top - r * 0.055f; float rot = r * 0.9f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var dir = new Vector3(Mathf.Cos(rot) * s, -0.55f, Mathf.Sin(rot) * s).normalized;
                    var a = new Vector3(bx, y, z) + dir * 0.012f; ck.Cyl(a, a + dir * 0.11f, 0.016f, 6);
                }
            }
            gd.Cyl(new Vector3(bx, top + .02f, z), new Vector3(bx, top + .12f, z), 0.05f, 10);
        }
        // 红毡：门廊前沿一直铺到门厅屏门
        var cp = new MB(); float z0 = -18.9f, z1 = -11.2f;
        cp.Quad(new Vector3(GX, 0.008f, (z0 + z1) / 2), Vector3.right, Vector3.forward, 1.5f, z1 - z0, Vector3.up, (z1 - z0) / 1.5f);
        Put(gate, "红绸结彩", red.Save("正门_红绸"), silk);
        Put(gate, "金件", gd.Save("正门_金件"), gold);
        Put(gate, "囍字大红灯笼", lamp.Save("正门_灯笼"), lampM);
        // 12-17 用户：写字的都删，不经允许不许再加 → Put(gate, "灯笼囍字", xi.Save("正门_灯笼囍"), xiGold);
        // 12-17 用户：写字的都删，不经允许不许再加 → Put(gate, "囍字斗方", sq.Save("正门_斗方"), xiSq);
        // 12-17 用户：写字的都删，不经允许不许再加 → Put(gate, "婚联_上联", cu.Save("正门_上联"), coupU);
        // 12-17 用户：写字的都删，不经允许不许再加 → Put(gate, "婚联_下联", cd.Save("正门_下联"), coupD);
        Put(gate, "鞭炮", ck.Save("正门_鞭炮"), crackR);
        Put(gate, "鞭炮绳", rope.Save("正门_鞭炮绳"), crackRope);
        Put(gate, "红毡", cp.Save("正门_红毡"), carpetM);
    }

    // ---------- 12-17 晚：鼎高贴地低雾 / 扇子和花抬到雾上 / 门外加挂门厅后檐同款红绸 ----------
    static float DingTop(out string nm)
    {
        float best = -1f; nm = "";
        foreach (var r in Obj.FindObjectsOfType<Renderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            bool skip = false; for (var t = r.transform; t; t = t.parent) if (t.name.StartsWith("TJ_") || t.name == "Yun19" || t.name.StartsWith("正门婚礼")) { skip = true; break; }
            if (skip) continue;
            var b = r.bounds; if (Mathf.Abs(b.center.x + 12.1f) > 1.0f || Mathf.Abs(b.center.z + 0.05f) > 1.0f || b.size.x > 3f || b.size.z > 3f) continue;
            if (b.max.y > best) { best = b.max.y; nm = r.transform.parent ? r.transform.parent.name + "/" + r.name : r.name; }
        }
        if (best < 0.5f) { best = 1.5f; nm = "没找到鼎，按 1.5 m"; }
        return best;
    }
    static Material UnlitFade(string name, Texture2D tex)
    {
        var p = D + "Mats/" + name + ".mat";
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent; m.SetFloat("_Cull", 0f);
        m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.8f));
        var old = AssetDatabase.LoadAssetAtPath<Material>(p); if (old) { EditorUtility.CopySerialized(m, old); return old; }
        AssetDatabase.CreateAsset(m, p); return m;
    }
    // 天井贴地低雾：竖直卡片（只绕竖轴朝人），底贴地、可见上沿≈鼎顶；近处 1.5–4 m 淡出。挂在 Yun19/婚仪 下（婚礼当天天井一直在）。
    static void LowFog(Transform yun, float top)
    {
        var common = yun.Find("婚仪") ?? yun;
        foreach (var t in common.Cast<Transform>().Where(t => t.name == "天井低雾_1217").ToArray()) Obj.DestroyImmediate(t.gameObject);
        var g = new GameObject("天井低雾_1217").transform; g.SetParent(common, false); g.position = Vector3.zero;
        var mats = new[] { UnlitFade("低雾_1", MistTex(D + "Tex/低雾_1.png")), UnlitFade("低雾_2", MistTex(D + "Tex/低雾_2.png")) };
        // v21：真机 v20 天井朝向从 33–37 fps 掉到 21 fps（35 张雾片叠得太厚、填充率吃满）→ 改 4 排 × 3 张宽片（12 张），
        //      卡片只用贴图下 80%（上面全透明那截不画），近处全透明时直接关掉渲染
        var qp = D + "Meshes/低雾卡片80.asset"; var q = AssetDatabase.LoadAssetAtPath<Mesh>(qp);
        if (!q)
        {
            q = new Mesh { name = "低雾卡片80" };
            q.vertices = new[] { new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(.5f, 1, 0), new Vector3(-.5f, 1, 0) };
            q.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, .8f), new Vector2(0, .8f) };
            q.triangles = new[] { 0, 2, 1, 0, 3, 2 }; q.RecalculateNormals(); q.bounds = new Bounds(new Vector3(0, .5f, 0), new Vector3(1.5f, 1.5f, 1.5f));
            AssetDatabase.CreateAsset(q, qp);
        }
        const float floor = -0.19f; float hc = (top + 0.2f - floor) / 0.68f * 0.8f;   // 可见上沿到鼎耳一带
        var rnd = new System.Random(1217); int n = 0;
        foreach (var z in new[] { -5.9f, -2.4f, 1.1f, 4.6f })
            foreach (var x in new[] { -16.3f, -12.1f, -7.9f })
            {
                var go = new GameObject("低雾"); go.transform.SetParent(g, false);
                go.transform.position = new Vector3(x + (float)(rnd.NextDouble() - .5) * .6f, floor - 0.04f, z + (float)(rnd.NextDouble() - .5) * .6f);
                go.transform.localScale = new Vector3(5.6f + (float)rnd.NextDouble() * .6f, hc * (0.92f + (float)rnd.NextDouble() * .16f), 1f);
                go.AddComponent<MeshFilter>().sharedMesh = q; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mats[n % 2];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                var bb = go.AddComponent<DscBillboard>(); bb.yawOnly = true; bb.alpha = 0.9f; bb.fadeNear = 1.5f; bb.fadeFar = 4f; n++;
            }
        L($"天井低雾 {n} 张卡片，卡高 {hc:F2} m，可见上沿≈{top:F2} m");
    }
    // 东池/西池的扇子和花：整组抬到雾上（底比鼎顶高 0.12 m），只改高度
    static void RaiseFans(Transform yun, float top)
    {
        var common = yun.Find("婚仪"); if (!common) { L("没有 婚仪 组"); return; }
        foreach (var nm in new[] { "西池", "东池" })
        {
            var t = common.Find(nm); if (!t) { L("没有 " + nm); continue; }
            var rs = t.GetComponentsInChildren<Renderer>(true); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float dy = top + 0.12f - b.min.y; if (dy > 0) t.position += Vector3.up * dy;
            L($"{nm} 扇子和花 底 {b.min.y:F2} → {b.min.y + Mathf.Max(0, dy):F2} m（抬高 {Mathf.Max(0, dy):F2}）");
        }
    }
    // 门外：照搬门厅后檐的檐彩 TJ_S2（同一网格同材质，不另画），转 180° 朝外，挂在门廊前沿（廊柱外侧、门廊顶下），压在原来的红绸结彩外面一层；原来的保留
    static void GateSilk(Transform gate, Transform tj)
    {
        var s2 = tj.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("TJ_S2")); if (!s2) { L("没有 TJ_S2"); return; }
        var go = new GameObject("门外檐彩（同门厅后檐 TJ_S2）"); go.transform.SetParent(gate, false);
        go.transform.position = s2.position; go.transform.rotation = s2.rotation; go.transform.localScale = s2.lossyScale;
        go.AddComponent<MeshFilter>().sharedMesh = s2.GetComponent<MeshFilter>().sharedMesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = s2.GetComponent<MeshRenderer>().sharedMaterials;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        var b0 = r.bounds; go.transform.RotateAround(b0.center, Vector3.up, 180f);
        var b = r.bounds; go.transform.position += new Vector3(-12.1f - b.center.x, (CEIL - 0.03f) - b.max.y, (COLZ - 0.30f) - b.max.z);   // 挂在门廊前沿、廊柱外侧（贴墙会挡住「鄧氏宗祠」匾）
        b = r.bounds; L($"门外檐彩：照搬 {s2.name}，{b.min.ToString("F2")}–{b.max.ToString("F2")}");
    }

    // ---------- 下层云雾（12-17 用户：删减后也要美观，下层加雾气）----------
    // 每个戏位脚下三张柔边云团卡片（正对相机），挡住从两廊仰视时看到的鞋底和白纱下沿；随所在那一折一起显隐。
    static void Mist(Dsc.Stage.WeddingOpera17 op)
    {
        var tex = new[] { MistTex(D + "Tex/云雾_1.png"), MistTex(D + "Tex/云雾_2.png") };
        var mats = new Material[2];
        for (int k = 0; k < 2; k++)
        {
            var p = D + "Mats/云雾_" + (k + 1) + ".mat";
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "云雾_" + (k + 1) };
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent; m.SetFloat("_Cull", 0f);
            m.SetTexture("_BaseMap", tex[k]); m.mainTexture = tex[k]; m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.85f));
            var old = AssetDatabase.LoadAssetAtPath<Material>(p); if (old) { EditorUtility.CopySerialized(m, old); mats[k] = old; } else { AssetDatabase.CreateAsset(m, p); mats[k] = m; }
        }
        var qp = D + "Meshes/云雾卡片.asset";
        var q = AssetDatabase.LoadAssetAtPath<Mesh>(qp);
        if (!q)
        {
            q = new Mesh { name = "云雾卡片" };
            q.vertices = new[] { new Vector3(-.5f, -.25f, 0), new Vector3(.5f, -.25f, 0), new Vector3(.5f, .25f, 0), new Vector3(-.5f, .25f, 0) };
            q.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            q.triangles = new[] { 0, 2, 1, 0, 3, 2 }; q.RecalculateNormals(); q.RecalculateBounds(); q.bounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);
            AssetDatabase.CreateAsset(q, qp);
        }
        var rnd = new System.Random(1217); int n = 0;
        for (int i = 1; i < 4; i++)
        {
            var sc = op.scenes[i].transform;
            foreach (var t in sc.Cast<Transform>().Where(t => t.name == "云雾_下层").ToArray()) Obj.DestroyImmediate(t.gameObject);
            var g = new GameObject("云雾_下层").transform; g.SetParent(sc, false);
            var spots = sc.Cast<Transform>().Where(t => t.name.StartsWith("戏位_")).ToArray();
            foreach (var sp in spots)
            {
                for (int c = 0; c < 3; c++)
                {
                    var go = new GameObject("云雾"); go.transform.SetParent(g, false);
                    float dx = (c - 1) * 1.1f + (float)(rnd.NextDouble() - 0.5) * 0.5f, dz = 0.3f + (float)rnd.NextDouble() * 0.6f, dy = 0.55f + (float)rnd.NextDouble() * 0.3f;
                    go.transform.position = sp.position + new Vector3(dx, dy, dz);
                    float w = 3.8f + (float)rnd.NextDouble() * 0.8f; go.transform.localScale = new Vector3(w, w * 0.9f, 1f);
                    go.AddComponent<MeshFilter>().sharedMesh = q; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mats[(n + c) % 2];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    go.AddComponent<DscBillboard>(); n++;
                }
            }
            L($"  {op.scenes[i].name} 下层云雾 {spots.Length * 3} 张");
        }
        L($"云雾卡片共 {n} 张（每张 2 面）");
    }
    static Texture2D MistTex(string p)
    {
        AssetDatabase.ImportAsset(p);
        var ti = (TextureImporter)AssetImporter.GetAtPath(p);
        if (ti) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.maxTextureSize = 512; ti.SaveAndReimport(); }
        return Tex(p);
    }

    // ---------- 验收图 ----------
    static void Shots(Dsc.Stage.WeddingOpera17 op)
    {
        var dir = @"C:\dsc_work\wed1217\shots\"; Directory.CreateDirectory(dir);
        var cam = new GameObject("拍摄").AddComponent<Camera>(); cam.nearClipPlane = .05f; cam.farClipPlane = 200; cam.fieldOfView = 75;
        void S(string id, Vector3 eye, Vector3 aim, float fov = 75) { cam.transform.position = eye; cam.transform.rotation = Quaternion.LookRotation(aim - eye); cam.fieldOfView = fov; DscBillboard.FaceAll(cam); DscFit.Shot(cam, dir + id + ".jpg", 1920, 1200); }
        // 预热
        op.Select(3); S("_warm", new Vector3(-12.3f, 1.7f, 8f), new Vector3(-12.1f, 5f, 0)); S("_warm", new Vector3(-12.3f, 1.7f, 8f), new Vector3(-12.1f, 5f, 0));
        File.Delete(dir + "_warm.jpg");
        S("GT01_正门外_站位", new Vector3(GX, 1.6f, -18.3f), new Vector3(GX, 2.6f, -15.2f), 80);
        S("GT02_正门外_远", new Vector3(GX, 1.6f, -22.5f), new Vector3(GX, 3.2f, -15.2f), 70);
        S("GT03_正门外_斜", new Vector3(-8.6f, 1.6f, -20.5f), new Vector3(GX, 3f, -15.5f), 70);
        S("GT04_门内_门厅", new Vector3(GX, 1.6f, -12.0f), new Vector3(GX, 2.4f, -14.9f), 80);
        for (int i = 0; i < 4; i++)
        {
            op.Select(i); var n = op.scenes[i].name;
            S($"YT{i}1_{n}_正厅檐下", new Vector3(-12.3f, 1.7f, 8f), new Vector3(-12.1f, 5.6f, -1f), 80);
            S($"YT{i}2_{n}_东廊", new Vector3(-4.8f, 1.6f, 0.1f), new Vector3(-12.1f, 5.3f, -1f), 84);
            S($"YT{i}3_{n}_西廊", new Vector3(-19.4f, 1.6f, 0.1f), new Vector3(-12.1f, 5.3f, -1f), 84);
        }
        op.Select(0);
        Obj.DestroyImmediate(cam.gameObject);
    }
}
