// 宗祠外景：远景带（屋舍长卷、树梢带）+ 竹子立牌。
// 目前只用于出截图：打开场景后按布局文件在内存里搭，不保存场景、不改别的资源（只给 Assets/Temple/Backdrop 下的贴图设导入参数）。
// 布局文件（场地坐标 x 东 y 北 z 上，米；# 开头是注释）：
//   quad  名 贴图 x0 y0 x1 y1 z0 高 淡化      一面立着的画：从观众看的左端 (x0,y0) 到右端 (x1,y1)，底在 z0；高填 0 = 按贴图长宽比
//   board 名 贴图 x y z0 高 朝x 朝y 淡化 [flip] 一块立牌：底边中点在 (x,y)，正对 (朝x,朝y)，宽按贴图长宽比；flip = 左右镜像
// 机位文件同 TempleBuild.Capture，每行末尾可多写一个 vr：天色按高度角、雾 20–80 米、无边缘晕白（头显里的样子）
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.XR.PXR;

public static class TempleBackdrop
{
    const string Dir = "Assets/Temple/Backdrop";
    const string ScenePath = "Assets/Temple/Scenes/Temple.unity";
    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    static Texture2D Tex(string rel)
    {
        var path = Dir + "/" + rel;
        var ti = (TextureImporter)AssetImporter.GetAtPath(path); if (ti == null) throw new Exception("missing " + path);
        if (ti.sRGBTexture || ti.alphaIsTransparency || ti.npotScale != TextureImporterNPOTScale.None || ti.wrapMode != TextureWrapMode.Clamp
            || ti.textureCompression != TextureImporterCompression.Uncompressed || ti.maxTextureSize != 4096 || !ti.mipmapEnabled)
        {
            ti.sRGBTexture = false; ti.alphaIsTransparency = false; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.maxTextureSize = 4096; ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void Quad(Transform root, string name, Shader sh, Texture2D tex, Vector2 a, Vector2 b, float z0, float h, float wash, bool flip)
    {
        Vector3 p0 = TempleBuild.Site(a.x, a.y, z0), p1 = TempleBuild.Site(b.x, b.y, z0), up = Vector3.up * h;
        float u0 = flip ? 1f : 0f, u1 = flip ? 0f : 1f;
        var m = new Mesh { name = "bd_" + name };
        m.vertices = new[] { p0, p1, p1 + up, p0 + up };
        m.uv = new[] { new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u1, 1), new Vector2(u0, 1) };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateBounds();
        var go = new GameObject("bd_" + name); go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mat = new Material(sh) { name = "bd_" + name }; mat.SetTexture("_MainTex", tex); mat.SetFloat("_Wash", wash);
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    public static GameObject Build(string layout)
    {
        AssetDatabase.Refresh();
        Shader sh = Shader.Find("DSC/Backdrop"), shCut = Shader.Find("DSC/BackdropCut");
        if (!sh || !shCut) throw new Exception("backdrop shaders missing");
        var root = new GameObject("Backdrop"); int nq = 0, nb = 0;
        foreach (var line in File.ReadAllLines(layout))
        {
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 10 || p[0].StartsWith("#")) continue;
            var tex = Tex(p[2]); float asp = (float)tex.height / tex.width;
            if (p[0] == "quad")
            {
                Vector2 a = new Vector2(F(p[3]), F(p[4])), b = new Vector2(F(p[5]), F(p[6])); float h = F(p[8]); if (h <= 0f) h = (b - a).magnitude * asp;
                Quad(root.transform, p[1], sh, tex, a, b, F(p[7]), h, F(p[9]), false); nq++;
            }
            else if (p[0] == "board")
            {
                Vector2 c = new Vector2(F(p[3]), F(p[4])), f = new Vector2(F(p[7]), F(p[8])); float h = F(p[6]), w = h / asp;
                Vector2 v = (c - f).normalized, right = new Vector2(v.y, -v.x);
                Quad(root.transform, p[1], shCut, tex, c - right * w / 2f, c + right * w / 2f, F(p[5]), h, F(p[9]), p.Length > 10 && p[10] == "flip"); nb++;
            }
        }
        Debug.Log("DSC_BD quads=" + nq + " boards=" + nb + " layout=" + layout);
        return root;
    }

    // 带外景截图：-cams 机位文件 -out 目录 -w -h [-layout 布局文件]；不给 -layout 就是没有外景的原样
    public static void Capture()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string cams = Arg("-cams"), outDir = Arg("-out"), layout = Arg("-layout"); int W = int.Parse(Arg("-w") ?? "1440"), H = int.Parse(Arg("-h") ?? "860");
        EditorSceneManager.OpenScene(ScenePath);
        foreach (var m in UnityEngine.Object.FindObjectsOfType<PXR_Manager>()) UnityEngine.Object.DestroyImmediate(m);
        var cam = Camera.main; cam.stereoTargetEye = StereoTargetEyeMask.None;
        var style = UnityEngine.Object.FindObjectOfType<TempleStyle>(); style.vr = false; style.dpr = W / 1440f; style.Apply();
        var figs = GameObject.Find("Figures"); if (figs) figs.SetActive(false);
        GameObject boards = string.IsNullOrEmpty(layout) ? null : Build(layout);
        string nbFile = Arg("-nb"); GameObject nbRoot = string.IsNullOrEmpty(nbFile) ? null : BuildNb(nbFile);
        var sunL = style.sun ? style.sun : UnityEngine.Object.FindObjectOfType<Light>(); var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Action restore = null; float near0 = cam.nearClipPlane, far0 = cam.farClipPlane;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
        Directory.CreateDirectory(outDir);
        // 行尾标记 pvs1…pvs5 = 只画头显里那一站实际会画的那套（各站可见面），用来不戴头显核对
        var tvr = UnityEngine.Object.FindObjectOfType<TempleVR>(); var full = new System.Collections.Generic.List<MeshRenderer>();
        foreach (var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
            if (r.enabled && (r.name.StartsWith("bt_") || r.name.StartsWith("bv_") || r.name.StartsWith("lines_"))) full.Add(r);
        foreach (var line in File.ReadAllLines(cams))
        {
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 8 || p[0].StartsWith("#")) continue;
            float tx = F(p[1]), ty = F(p[2]), tz = F(p[3]), az = F(p[4]) * Mathf.Deg2Rad, el = F(p[5]) * Mathf.Deg2Rad, d = F(p[6]);
            int pk = 0; for (int q = 8; q < p.Length; q++) if (p[q].StartsWith("pvs")) pk = int.Parse(p[q].Substring(3));
            if (tvr && tvr.pvs != null)
            {
                foreach (var r in full) r.enabled = pk == 0;
                for (int q = 0; q < tvr.pvs.Length; q++) if (tvr.pvs[q]) tvr.pvs[q].SetActive(q == pk - 1);
            }
            // 行尾标记：vr = 头显里的天色和雾；air = 俯瞰（隐去立着的画，显示周边街区模型，开日照投影，远处淡进天色）
            bool vr = Array.IndexOf(p, "vr") >= 8, air = Array.IndexOf(p, "air") >= 8;
            if (boards) boards.SetActive(!air); if (nbRoot) nbRoot.SetActive(air);
            if (air && nbRoot && restore == null) { restore = EnableShadows(urp); sunL.shadowStrength = 1f; }
            if (restore != null) { sunL.shadows = air ? LightShadows.Soft : LightShadows.None; if (air) urp.shadowDistance = d + 260f; }
            cam.nearClipPlane = air ? 2f : near0; cam.farClipPlane = air ? 3000f : far0;
            var fwd = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), -Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az));
            var t = TempleBuild.Site(tx, ty, tz);
            cam.transform.parent.position = Vector3.zero;
            cam.transform.position = t - fwd * d; cam.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            cam.fieldOfView = F(p[7]);
            Shader.SetGlobalFloat("_DSC_SKYMODE", vr ? 1f : 0f);
            if (vr) TempleStyle.SetView(cam.fieldOfView, H, TempleStyle.FogN, TempleStyle.FogF, 0f, TempleStyle.FogK);
            else TempleStyle.SetView(cam.fieldOfView, H, d * .85f, d * 1.7f, Mathf.Clamp((d - 15f) / 30f, 0f, .85f));
            if (air) Shader.SetGlobalVector("_DSC_FD", new Vector3(d + F(Arg("-fogn") ?? "35"), d + F(Arg("-fogf") ?? "125"), F(p[5]) > 80f ? .08f : .94f));
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            RenderPipeline.SubmitRenderRequest(cam, req);
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, p[0] + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); RenderTexture.active = old;
            Debug.Log("DSC_SHOT " + p[0]);
        }
        rt.Release();
        if (restore != null) { restore(); sunL.shadows = LightShadows.None; }
        Debug.Log("DSC_CAPTURE_DONE gpu=" + SystemInfo.graphicsDeviceName);
    }

    // ───────── 周边街区（只给俯瞰/全景截图用：在内存里搭，不存场景、不进安装包）─────────
    // 街区文件（-nb，场地坐标，米）：
    //   rot cx cy 度                                   之后各行绕 (cx,cy) 逆时针转这么多度；rot 0 0 0 = 不转
    //   house x0 y0 x1 y1 地面 檐高 脊高 x|y 墙材质 瓦色倍率 门(n|s|e|w|-)   硬山屋：x|y = 屋脊走向
    //   shed  x0 y0 x1 y1 地面 低檐 高檐 高的一侧(n|s|e|w) 墙材质 瓦色倍率     单坡棚：高的一侧有后墙，另一侧敞开立柱
    //   wall  x0 y0 x1 y1 地面 高 厚 墙材质               一段围墙
    //   ground x0 y0 x1 y1 z 材质                        一块地面
    //   treesrc 名 cx cy 半径 地面                        从宗祠模型里取一棵树的树冠（圆柱范围内的树叶面）当样本
    //   tree 名 x y 地面 转角 倍率                        把样本树种到 (x,y)，另加树干
    // 材质名 = Assets/Temple/Materials/m_<名>.mat（建筑水彩），可写成 名*倍率 调明暗；副本只在内存里
    class Nb
    {
        public readonly Dictionary<string, List<Vector3>> V = new Dictionary<string, List<Vector3>>(), N = new Dictionary<string, List<Vector3>>();
        public readonly Dictionary<string, List<int>> I = new Dictionary<string, List<int>>();
        public readonly List<Vector3> ink = new List<Vector3>(), tile = new List<Vector3>();
        public float cx, cy, cs = 1f, sn; public int houses, trees;
        public Vector3 P(float x, float y, float z) { float dx = x - cx, dy = y - cy; return TempleBuild.Site(cx + dx * cs - dy * sn, cy + dx * sn + dy * cs, z); }
        public void Tri(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 ctr)
        {
            if (!V.TryGetValue(m, out var v)) { V[m] = v = new List<Vector3>(); N[m] = new List<Vector3>(); I[m] = new List<int>(); }
            var n = Vector3.Cross(b - a, c - a).normalized; if (Vector3.Dot(n, (a + b + c) / 3f - ctr) < 0f) n = -n;
            int o = v.Count; v.Add(a); v.Add(b); v.Add(c); var nl = N[m]; nl.Add(n); nl.Add(n); nl.Add(n); var il = I[m]; il.Add(o); il.Add(o + 1); il.Add(o + 2);
        }
        public void Quad(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 ctr) { Tri(m, a, b, c, ctr); Tri(m, a, c, d, ctr); }
        public void Line(Vector3 a, Vector3 b) { ink.Add(a); ink.Add(b); }
        public void Tile(Vector3 a, Vector3 b) { tile.Add(a); tile.Add(b); }
        // 立方块：o = 底面一角，ux、uy = 底面两条边，h = 高；四壁用 side，顶用 top；顶边和竖棱画线
        public void Box(string side, string top, Vector3 o, Vector3 ux, Vector3 uy, float h, bool lines)
        {
            Vector3 up = Vector3.up * h, ctr = o + (ux + uy) * .5f + up * .5f;
            Vector3[] c = { o, o + ux, o + ux + uy, o + uy };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = c[i], b = c[(i + 1) % 4]; Quad(side, a, b, b + up, a + up, ctr);
                if (lines) { Line(a + up, b + up); Line(a, a + up); Line(a, b); }
            }
            Quad(top, c[0] + up, c[1] + up, c[2] + up, c[3] + up, ctr);
        }
    }
    class TreeSrc { public readonly List<Mesh> meshes = new List<Mesh>(); public readonly List<Material> mats = new List<Material>(); public Vector3 c; public float zb = 1e9f, zt = -1e9f; }

    static Material NbMat(Dictionary<string, Material> cache, string key)
    {
        if (cache.TryGetValue(key, out var m)) return m;
        var p = key.Split('*'); var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Temple/Materials/m_" + p[0] + ".mat");
        if (!src || src.shader.name != "DSC/ArchWC") throw new Exception("nb material " + key + (src ? " shader=" + src.shader.name : " missing"));
        m = new Material(src) { name = "nb_" + key }; m.SetFloat("_DSC_Cull", 0f);
        if (p.Length > 1) { float k = F(p[1]); var c = m.GetVector("_C"); m.SetVector("_C", new Vector4(c.x * k, c.y * k, c.z * k, c.w)); }
        return cache[key] = m;
    }

    static void NbHouse(Nb nb, float x0, float y0, float x1, float y1, float g, float e, float r, bool axX, string wall, string var_, string door)
    {
        // u = 屋脊方向，v = 进深方向
        Func<float, float, float, Vector3> Q = (u, v, z) => axX ? nb.P(u, v, z) : nb.P(v, u, z);
        float u0 = axX ? x0 : y0, u1 = axX ? x1 : y1, v0 = axX ? y0 : x0, v1 = axX ? y1 : x1, vc = (v0 + v1) / 2f, um = (u0 + u1) / 2f;
        float oh = .32f, k = (r - e) / (vc - v0), ez = e - oh * k;
        string roof = (axX ? "roof_x_top" : "roof_y_top") + "*" + var_;
        Vector3 ctr = Q(um, vc, (g + e) / 2f), rc = Q(um, vc, e - 1f);
        nb.Quad(wall, Q(u0, v0, g), Q(u1, v0, g), Q(u1, v0, e), Q(u0, v0, e), ctr);
        nb.Quad(wall, Q(u0, v1, g), Q(u1, v1, g), Q(u1, v1, e), Q(u0, v1, e), ctr);
        nb.Line(Q(u0, v0, g), Q(u1, v0, g)); nb.Line(Q(u0, v1, g), Q(u1, v1, g));
        for (int s = 0; s < 2; s++)
        {
            float u = s == 0 ? u0 : u1, ui = s == 0 ? u0 + .26f : u1 - .26f;
            nb.Quad(wall, Q(u, v0, g), Q(u, v1, g), Q(u, v1, e), Q(u, v0, e), ctr);
            nb.Tri(wall, Q(u, v0, e), Q(u, v1, e), Q(u, vc, r), ctr);
            nb.Line(Q(u, v0, g), Q(u, v0, e)); nb.Line(Q(u, v1, g), Q(u, v1, e)); nb.Line(Q(u, v0, g), Q(u, v1, g));
            // 山墙压顶（垂脊）：贴着屋面抬高一点的窄带
            for (int t = 0; t < 2; t++)
            {
                float ve = t == 0 ? v0 - oh : v1 + oh;
                nb.Quad("ridge_top", Q(u, ve, ez + .12f), Q(ui, ve, ez + .12f), Q(ui, vc, r + .12f), Q(u, vc, r + .12f), rc);
                nb.Quad("ridge_top", Q(u, ve, ez - .06f), Q(u, vc, r - .06f), Q(u, vc, r + .12f), Q(u, ve, ez + .12f), ctr);
                nb.Line(Q(u, ve, ez + .12f), Q(u, vc, r + .12f)); nb.Line(Q(ui, ve, ez + .12f), Q(ui, vc, r + .12f));
            }
        }
        nb.Quad(roof, Q(u0, v0 - oh, ez), Q(u1, v0 - oh, ez), Q(u1, vc, r), Q(u0, vc, r), rc);
        nb.Quad(roof, Q(u0, v1 + oh, ez), Q(u1, v1 + oh, ez), Q(u1, vc, r), Q(u0, vc, r), rc);
        nb.Line(Q(u0, v0 - oh, ez), Q(u1, v0 - oh, ez)); nb.Line(Q(u0, v1 + oh, ez), Q(u1, v1 + oh, ez));
        int nt = Mathf.Max(1, Mathf.RoundToInt((u1 - u0) / .56f));
        for (int i = 1; i < nt; i++)
        {
            float u = u0 + (u1 - u0) * i / nt;
            nb.Tile(Q(u, vc, r + .02f), Q(u, v0 - oh, ez + .02f)); nb.Tile(Q(u, vc, r + .02f), Q(u, v1 + oh, ez + .02f));
        }
        // 正脊
        nb.Box("ridge_top", "ridge_top", Q(u0, vc - .15f, r - .08f), Q(u1, vc - .15f, r - .08f) - Q(u0, vc - .15f, r - .08f), Q(u0, vc + .15f, r - .08f) - Q(u0, vc - .15f, r - .08f), .40f, false);
        nb.Line(Q(u0, vc - .15f, r + .32f), Q(u1, vc - .15f, r + .32f)); nb.Line(Q(u0, vc + .15f, r + .32f), Q(u1, vc + .15f, r + .32f));
        if (door != "-")
        {
            float w = .6f, h = Mathf.Min(2.3f, e - g - .5f), o = .04f; Vector3 a, b;
            if (door == "s") { a = nb.P((x0 + x1) / 2f - w, y0 - o, g); b = nb.P((x0 + x1) / 2f + w, y0 - o, g); }
            else if (door == "n") { a = nb.P((x0 + x1) / 2f - w, y1 + o, g); b = nb.P((x0 + x1) / 2f + w, y1 + o, g); }
            else if (door == "w") { a = nb.P(x0 - o, (y0 + y1) / 2f - w, g); b = nb.P(x0 - o, (y0 + y1) / 2f + w, g); }
            else { a = nb.P(x1 + o, (y0 + y1) / 2f - w, g); b = nb.P(x1 + o, (y0 + y1) / 2f + w, g); }
            Vector3 up = Vector3.up * h; nb.Quad("timber", a, b, b + up, a + up, ctr);
            nb.Line(a, a + up); nb.Line(b, b + up); nb.Line(a + up, b + up);
        }
        nb.houses++;
    }

    static void NbShed(Nb nb, float x0, float y0, float x1, float y1, float g, float lo, float hi, string side, string wall, string var_)
    {
        // u = 沿后墙，v = 从后墙（高）到敞口（低）
        bool ns = side == "n" || side == "s"; float D = ns ? y1 - y0 : x1 - x0, u0 = ns ? x0 : y0, u1 = ns ? x1 : y1;
        Func<float, float, float, Vector3> Q = (u, v, z) => side == "n" ? nb.P(u, y1 - v, z) : side == "s" ? nb.P(u, y0 + v, z) : side == "e" ? nb.P(x1 - v, u, z) : nb.P(x0 + v, u, z);
        string roof = (ns ? "roof_x_top" : "roof_y_top") + "*" + var_; float oh = .35f, k = (hi - lo) / D, lz = lo - oh * k;
        Vector3 ctr = Q((u0 + u1) / 2f, D / 2f, (g + lo) / 2f), rc = Q((u0 + u1) / 2f, D / 2f, g);
        nb.Quad(wall, Q(u0, 0, g), Q(u1, 0, g), Q(u1, 0, hi), Q(u0, 0, hi), ctr);
        nb.Line(Q(u0, 0, g), Q(u1, 0, g)); nb.Line(Q(u0, 0, hi), Q(u1, 0, hi));
        for (int s = 0; s < 2; s++)
        {
            float u = s == 0 ? u0 : u1;
            nb.Quad(wall, Q(u, 0, g), Q(u, D, g), Q(u, D, lo), Q(u, 0, lo), ctr); nb.Tri(wall, Q(u, 0, lo), Q(u, D, lo), Q(u, 0, hi), ctr);
            nb.Line(Q(u, 0, g), Q(u, 0, hi)); nb.Line(Q(u, D, g), Q(u, D, lo)); nb.Line(Q(u, 0, g), Q(u, D, g)); nb.Line(Q(u, 0, hi), Q(u, D + oh, lz));
        }
        nb.Quad(roof, Q(u0, 0, hi), Q(u1, 0, hi), Q(u1, D + oh, lz), Q(u0, D + oh, lz), rc);
        nb.Line(Q(u0, D + oh, lz), Q(u1, D + oh, lz));
        int nt = Mathf.Max(1, Mathf.RoundToInt((u1 - u0) / .56f));
        for (int i = 1; i < nt; i++) { float u = u0 + (u1 - u0) * i / nt; nb.Tile(Q(u, 0, hi + .02f), Q(u, D + oh, lz + .02f)); }
        int np = Mathf.Max(1, Mathf.RoundToInt((u1 - u0) / 3.2f));
        for (int i = 1; i < np; i++)
        {
            float u = u0 + (u1 - u0) * i / np; Vector3 o = Q(u - .08f, D - .16f, g);
            nb.Box("timber", "timber", o, Q(u + .08f, D - .16f, g) - o, Q(u - .08f, D, g) - o, lo - g, false); nb.Line(Q(u, D, g), Q(u, D, lo));
        }
        nb.houses++;
    }

    static void NbWall(Nb nb, float x0, float y0, float x1, float y1, float g, float h, float t, string mat)
    {
        Vector3 a = nb.P(x0, y0, g), b = nb.P(x1, y1, g), d = (b - a).normalized, pp = new Vector3(-d.z, 0, d.x) * (t / 2f);
        nb.Box(mat, "ridge_top", a - pp, b - a, pp * 2f, h, true);
    }

    static void NbTrunk(Nb nb, Vector3 o, float h, float r0, float r1)
    {
        const int K = 7; Vector3 up = Vector3.up * h;
        for (int i = 0; i < K; i++)
        {
            float a0 = i * Mathf.PI * 2f / K, a1 = (i + 1) * Mathf.PI * 2f / K;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            nb.Quad("trunk", o + d0 * r0, o + d1 * r0, o + up + d1 * r1, o + up + d0 * r1, o + up * .5f);
        }
    }

    static TreeSrc NbTreeSrc(GameObject temple, float cx, float cy, float R, float gz)
    {
        var ts = new TreeSrc { c = TempleBuild.Site(cx, cy, gz) }; int nt = 0;
        foreach (var r in temple.GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.name.StartsWith("bv_")) continue;
            var b = r.bounds; if (b.max.x < ts.c.x - R || b.min.x > ts.c.x + R || b.max.z < ts.c.z - R || b.min.z > ts.c.z + R) continue;
            var m = r.GetComponent<MeshFilter>().sharedMesh; var ms = r.sharedMaterials; Vector3[] vs = null;
            for (int s = 0; s < m.subMeshCount && s < ms.Length; s++)
            {
                if (!ms[s] || !ms[s].IsKeywordEnabled("_DSC_LEAF")) continue;
                if (vs == null) { vs = m.vertices; for (int i = 0; i < vs.Length; i++) vs[i] = r.transform.TransformPoint(vs[i]); }
                var idx = m.GetTriangles(s); var keep = new List<int>();
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    bool ok = true;
                    for (int k = 0; k < 3 && ok; k++) { var w = vs[idx[t + k]]; float dx = w.x - ts.c.x, dz = w.z - ts.c.z; ok = dx * dx + dz * dz <= R * R; }
                    if (!ok) continue;
                    for (int k = 0; k < 3; k++) { keep.Add(idx[t + k]); float y = vs[idx[t + k]].y; ts.zb = Mathf.Min(ts.zb, y); ts.zt = Mathf.Max(ts.zt, y); }
                }
                if (keep.Count == 0) continue;
                var cm = UnityEngine.Object.Instantiate(m); cm.name = "nbtree_" + r.name; cm.subMeshCount = 1; cm.SetTriangles(keep, 0, true);
                ts.meshes.Add(cm); ts.mats.Add(ms[s]); nt += keep.Count / 3;
            }
        }
        if (ts.meshes.Count == 0) throw new Exception("nb treesrc empty at " + cx + "," + cy);
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "DSC_NB treesrc {0:0.0},{1:0.0} tris={2} z={3:0.0}~{4:0.0}", cx, cy, nt, ts.zb, ts.zt));
        return ts;
    }

    static void NbTree(Transform root, Nb nb, TreeSrc ts, float x, float y, float g, float rot, float sc, Material shadowMat)
    {
        var pos = nb.P(x, y, g);
        var pivot = new GameObject("nbtree"); pivot.transform.SetParent(root, false);
        float bare = ts.zb - ts.c.y, drop = .45f * bare;      // 树冠压低、放宽，不然缩小后像棒棒糖
        pivot.transform.position = pos; pivot.transform.rotation = Quaternion.Euler(0, rot, 0); pivot.transform.localScale = new Vector3(sc * 1.25f, sc, sc * 1.25f);
        for (int i = 0; i < ts.meshes.Count; i++)
            for (int k = 0; k < 2; k++)
            {
                var go = new GameObject(k == 0 ? "leaf" : "leaf_shadow"); go.transform.SetParent(pivot.transform, false); go.transform.localPosition = -ts.c - Vector3.up * drop;
                go.AddComponent<MeshFilter>().sharedMesh = ts.meshes[i];
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = k == 0 ? ts.mats[i] : shadowMat;
                mr.shadowCastingMode = k == 0 ? ShadowCastingMode.Off : ShadowCastingMode.ShadowsOnly; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        float h = (bare - drop) + .3f * (ts.zt - ts.zb);
        NbTrunk(nb, pos, h * sc, .26f * sc, .15f * sc); nb.trees++;
    }

    static readonly Vector2[] QV = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(1, 1), new Vector2(-1, 1) };
    static void NbInk(Transform root, string name, List<Vector3> P, Material[] mats)
    {
        int n = P.Count / 2; if (n == 0) return;
        var pos = new Vector3[n * 6]; var ub = new Vector3[n * 6]; var uq = new Vector3[n * 6]; var ix = new int[n * 6];
        for (int s = 0; s < n; s++)
        {
            float rr = (float)((uint)((ulong)s * 2654435761UL) / 4294967296.0);
            for (int k = 0; k < 6; k++) { int o = s * 6 + k; pos[o] = P[2 * s]; ub[o] = P[2 * s + 1]; uq[o] = new Vector3(QV[k].x, QV[k].y, rr); ix[o] = o; }
        }
        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        mesh.vertices = pos; mesh.SetUVs(0, ub); mesh.SetUVs(1, uq); mesh.SetIndices(ix, MeshTopology.Triangles, 0);
        mesh.RecalculateBounds(); var bb = mesh.bounds; bb.Expand(2f); mesh.bounds = bb;
        var go = new GameObject(name); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
    }

    public static GameObject BuildNb(string file)
    {
        var temple = GameObject.Find("Temple"); if (!temple) throw new Exception("Temple root missing");
        var root = new GameObject("Neighbourhood"); var nb = new Nb(); var cache = new Dictionary<string, Material>(); var srcs = new Dictionary<string, TreeSrc>();
        var shadowMat = NbMat(cache, "lime");
        foreach (var line in File.ReadAllLines(file))
        {
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 4 || p[0].StartsWith("#")) continue;
            switch (p[0])
            {
                case "rot": { float a = F(p[3]) * Mathf.Deg2Rad; nb.cx = F(p[1]); nb.cy = F(p[2]); nb.cs = Mathf.Cos(a); nb.sn = Mathf.Sin(a); break; }
                case "house": NbHouse(nb, F(p[1]), F(p[2]), F(p[3]), F(p[4]), F(p[5]), F(p[6]), F(p[7]), p[8] == "x", p[9], p[10], p[11]); break;
                case "shed": NbShed(nb, F(p[1]), F(p[2]), F(p[3]), F(p[4]), F(p[5]), F(p[6]), F(p[7]), p[8], p[9], p[10]); break;
                case "wall": NbWall(nb, F(p[1]), F(p[2]), F(p[3]), F(p[4]), F(p[5]), F(p[6]), F(p[7]), p[8]); break;
                case "ground": { float z = F(p[5]); nb.Quad(p[6], nb.P(F(p[1]), F(p[2]), z), nb.P(F(p[3]), F(p[2]), z), nb.P(F(p[3]), F(p[4]), z), nb.P(F(p[1]), F(p[4]), z), nb.P(F(p[1]), F(p[2]), z - 1f)); break; }
                case "treesrc": srcs[p[1]] = NbTreeSrc(temple, F(p[2]), F(p[3]), F(p[4]), F(p[5])); break;
                case "tree": NbTree(root.transform, nb, srcs[p[1]], F(p[2]), F(p[3]), F(p[4]), F(p[5]), F(p[6]), shadowMat); break;
            }
        }
        int tris = 0;
        foreach (var kv in nb.V)
        {
            var mesh = new Mesh { name = "nb_" + kv.Key, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(kv.Value); mesh.SetNormals(nb.N[kv.Key]); mesh.SetTriangles(nb.I[kv.Key], 0); mesh.RecalculateBounds(); tris += nb.I[kv.Key].Count / 3;
            var go = new GameObject(mesh.name); go.transform.SetParent(root.transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = NbMat(cache, kv.Key); mr.shadowCastingMode = ShadowCastingMode.TwoSided; mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        // 墨线材质直接借宗祠的（不改它）；宗祠本身是烘好的贴图、不会投影 → 给它配一份只投影不显示的替身，影子才落得到新搭的地面和邻屋上
        Material[] inkM = null, tileM = null; int np = 0;
        foreach (var r in temple.GetComponentsInChildren<MeshRenderer>())
        {
            var ms = r.sharedMaterials; if (ms.Length == 0 || !ms[0]) continue;
            if (ms[0].name == "ink_ink_0") inkM = ms; else if (ms[0].name == "ink_ink_tile_top_0") tileM = ms;
            if (!(r.name.StartsWith("bt_") || r.name.StartsWith("bv_"))) continue;
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            var go = new GameObject("sh_" + r.name); go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go.transform.localScale = r.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var sm = new Material[mf.sharedMesh.subMeshCount]; for (int i = 0; i < sm.Length; i++) sm[i] = shadowMat;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = sm; mr.shadowCastingMode = ShadowCastingMode.ShadowsOnly; mr.receiveShadows = false; np++;
        }
        if (inkM == null || tileM == null) throw new Exception("ink materials not found in scene");
        NbInk(root.transform, "nb_ink", nb.ink, inkM); NbInk(root.transform, "nb_tile", nb.tile, tileM);
        Debug.Log("DSC_NB houses=" + nb.houses + " trees=" + nb.trees + " tris=" + tris + " ink=" + nb.ink.Count / 2 + " tile=" + nb.tile.Count / 2 + " proxies=" + np + " file=" + file);
        return root;
    }

    // 实时投影在工程里是关着的（头显不用）。这里只在内存里临时打开，返回"改回去"的动作；不标脏、不保存资源
    static Action EnableShadows(UniversalRenderPipelineAsset urp)
    {
        var bf = BindingFlags.Instance | BindingFlags.NonPublic;
        string[] names = { "m_MainLightShadowsSupported", "m_MainLightShadowmapResolution", "m_ShadowDistance", "m_ShadowCascadeCount", "m_SoftShadowsSupported" };
        var fs = new FieldInfo[names.Length]; var old = new object[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            fs[i] = typeof(UniversalRenderPipelineAsset).GetField(names[i], bf); if (fs[i] == null) throw new Exception("urp field " + names[i]);
            old[i] = fs[i].GetValue(urp);
        }
        fs[0].SetValue(urp, true); fs[1].SetValue(urp, Enum.ToObject(fs[1].FieldType, 4096)); fs[2].SetValue(urp, 400f); fs[3].SetValue(urp, 1); fs[4].SetValue(urp, true);
        Debug.Log("DSC_NB shadows on (memory only), was " + string.Join(",", Array.ConvertAll(old, x => x.ToString())));
        return () => { for (int i = 0; i < fs.Length; i++) fs[i].SetValue(urp, old[i]); };
    }

    // 量墙线：-out 文件 -box "x0 y0 x1 y1"（场地坐标）。列出盒内（z −0.5…6）每个物体的顶点范围和最常见的 x、y 值。只读，不改场景。
    public static void Probe()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var b = Arg("-box").Split(' '); float x0 = F(b[0]), y0 = F(b[1]), x1 = F(b[2]), y1 = F(b[3]);
        EditorSceneManager.OpenScene(ScenePath);
        var sb = new System.Text.StringBuilder();
        foreach (var mf in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
        {
            var m = mf.sharedMesh; if (!m) continue;
            var vs = m.vertices; var tr = mf.transform;
            var xs = new System.Collections.Generic.Dictionary<int, int>(); var ys = new System.Collections.Generic.Dictionary<int, int>();
            float ax = 1e9f, bx = -1e9f, ay = 1e9f, by = -1e9f, az = 1e9f, bz = -1e9f; int n = 0;
            foreach (var v in vs)
            {
                var w = tr.TransformPoint(v); float x = w.x + 2f, y = w.z + 4.5f, z = w.y;
                if (x < x0 || x > x1 || y < y0 || y > y1 || z < -0.5f || z > 6f) continue;
                n++; ax = Mathf.Min(ax, x); bx = Mathf.Max(bx, x); ay = Mathf.Min(ay, y); by = Mathf.Max(by, y); az = Mathf.Min(az, z); bz = Mathf.Max(bz, z);
                int kx = Mathf.RoundToInt(x * 20f), ky = Mathf.RoundToInt(y * 20f); xs[kx] = (xs.ContainsKey(kx) ? xs[kx] : 0) + 1; ys[ky] = (ys.ContainsKey(ky) ? ys[ky] : 0) + 1;
            }
            if (n == 0) continue;
            string Top(System.Collections.Generic.Dictionary<int, int> d)
            {
                var l = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<int, int>>(d); l.Sort((p, q) => q.Value.CompareTo(p.Value));
                var o = ""; for (int i = 0; i < Mathf.Min(8, l.Count); i++) o += (l[i].Key / 20f).ToString("0.00", CultureInfo.InvariantCulture) + "(" + l[i].Value + ") "; return o;
            }
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}/{1} n={2} x[{3:0.00},{4:0.00}] y[{5:0.00},{6:0.00}] z[{7:0.00},{8:0.00}]\n   xs {9}\n   ys {10}",
                tr.parent ? tr.parent.name : "", tr.name, n, ax, bx, ay, by, az, bz, Top(xs), Top(ys)));
        }
        File.WriteAllText(Arg("-out"), sb.ToString());
        Debug.Log("DSC_CAPTURE_DONE probe");
    }
    // 场景清单（只读）：-out 文件。渲染管线阴影设置、主光、每个渲染器的着色器/顶点数/范围。
    public static void Info()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        EditorSceneManager.OpenScene(ScenePath);
        var sb = new System.Text.StringBuilder();
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        sb.AppendLine("urp=" + (urp ? AssetDatabase.GetAssetPath(urp) : "null") + " quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] + " qrp=" + (QualitySettings.renderPipeline ? AssetDatabase.GetAssetPath(QualitySettings.renderPipeline) : "null"));
        if (urp) sb.AppendLine("mainShadows=" + urp.supportsMainLightShadows + " dist=" + urp.shadowDistance + " res=" + urp.mainLightShadowmapResolution + " casc=" + urp.shadowCascadeCount + " soft=" + urp.supportsSoftShadows + " msaa=" + urp.msaaSampleCount + " hdr=" + urp.supportsHDR);
        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>()) sb.AppendLine("light " + l.name + " type=" + l.type + " shadows=" + l.shadows + " fwd=" + l.transform.forward.ToString("0.000") + " int=" + l.intensity + " bias=" + l.shadowBias + " nb=" + l.shadowNormalBias);
        var cam = Camera.main; sb.AppendLine("cam near=" + cam.nearClipPlane + " far=" + cam.farClipPlane + " parent=" + cam.transform.parent.name);
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            sb.AppendLine("ROOT " + go.name + " active=" + go.activeSelf + " children=" + go.transform.childCount);
            foreach (Transform c in go.transform) sb.AppendLine("  child " + c.name + " active=" + c.gameObject.activeSelf + " n=" + c.childCount + " comps=" + string.Join(",", Array.ConvertAll(c.GetComponents<Component>(), x => x ? x.GetType().Name : "null")));
        }
        foreach (var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null; var b = r.bounds;
            var ms = string.Join("|", Array.ConvertAll(r.sharedMaterials, x => x ? x.name + ":" + x.shader.name + (x.IsKeywordEnabled("_DSC_LEAF") ? ":LEAF" : "") : "null"));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "R {0}/{1} v={2} sub={3} x[{4:0.0},{5:0.0}] y[{6:0.0},{7:0.0}] z[{8:0.0},{9:0.0}] sh={10} layer={11} rd={12} {13}",
                r.transform.parent ? r.transform.parent.name : "", r.name, m ? m.vertexCount : 0, m ? m.subMeshCount : 0, b.min.x + 2f, b.max.x + 2f, b.min.z + 4.5f, b.max.z + 4.5f, b.min.y, b.max.y, r.shadowCastingMode, r.gameObject.layer, m && m.isReadable, ms));
        }
        File.WriteAllText(Arg("-out"), sb.ToString());
        Debug.Log("DSC_CAPTURE_DONE info");
    }
}
