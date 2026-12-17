// WD04 致远舰甲板：登船后只看得见海景。程序生成甲板面、船舷、船壳、海面、海天天空盒，挂 DscSeaDeck 运行时切换。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class DscFit
{
    const string SeaDir = Root + "Sea/";

    static GameObject SBox(Transform p, string n, Vector3 c, Vector3 s, float yaw, Material m, bool col)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.transform.SetParent(p, false);
        g.transform.position = c; g.transform.rotation = Quaternion.Euler(0, yaw, 0); g.transform.localScale = s;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        if (!col) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    // 沿 a→b 一段长条：底 y0、高 h、厚 w；off = 往左手边（outline 顺时针时即船外）平移
    static void SStrip(Transform p, string n, Vector2 a, Vector2 b, float y0, float h, float w, Material m, bool col, float off = 0f)
    {
        var d = b - a; float L = d.magnitude; if (L < 0.02f) return;
        var nrm = new Vector2(-d.y, d.x) / L;
        var c = (a + b) / 2f + nrm * off;
        float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        SBox(p, n, new Vector3(c.x, y0 + h / 2f, c.y), new Vector3(w, h, L + w), yaw, m, col);
    }

    static Texture2D SaveTex(string path, Texture2D t, bool normal)
    {
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 8; ti.mipmapEnabled = true; ti.maxTextureSize = 1024;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 柚木甲板：14 条板 / 2 m，竖向（沿船长方向），黑色捻缝，错缝接头。正弦木纹（上下左右都能无缝平铺）
    static Texture2D PlankTex()
    {
        const int N = 1024, P = 14; var t = new Texture2D(N, N, TextureFormat.RGB24, true);
        var rnd = new System.Random(1894); var shade = new float[P]; var joint = new float[P]; var ph = new float[P * 3];
        for (int i = 0; i < P; i++) { shade[i] = 0.93f + (float)rnd.NextDouble() * 0.12f; joint[i] = (float)rnd.NextDouble(); }
        for (int i = 0; i < ph.Length; i++) ph[i] = (float)rnd.NextDouble() * 6.283f;
        var px = new Color32[N * N]; var baseC = new Color(0.47f, 0.37f, 0.27f);   // 风吹日晒过的柚木，偏灰
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N; int k = Mathf.Min(P - 1, (int)(u * P)); float fu = u * P - k;
                float g = 0.035f * Mathf.Sin(6.283f * (3 * v) + ph[k * 3] + fu * 9f) + 0.04f * Mathf.Sin(6.283f * (11 * v) + ph[k * 3 + 1] + fu * 23f)
                        + 0.025f * Mathf.Sin(6.283f * (37 * v) + ph[k * 3 + 2] + fu * 41f);
                float s = shade[k] + g;
                bool seam = fu < 0.018f;
                float jv = Mathf.Repeat(v - joint[k], 1f); bool jt = jv < 0.003f;   // 每条板 2 m 一个接头
                var c = seam || jt ? new Color(0.13f, 0.11f, 0.09f) : baseC * s;
                px[y * N + x] = c;
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    // 海面法线：几十个整数频率正弦波叠加（无缝平铺），大浪 + 碎浪
    static Texture2D SeaNormalTex()
    {
        const int N = 512; var t = new Texture2D(N, N, TextureFormat.RGB24, true);
        var rnd = new System.Random(1888); var W = new List<(float kx, float ky, float a, float p)>();
        for (int i = 0; i < 40; i++)
        {
            float ang = (float)(rnd.NextDouble() * 2 * Mathf.PI); float mag = 1 + (float)Mathf.Pow((float)rnd.NextDouble(), 1.6f) * 30;
            float kx = Mathf.Round(Mathf.Cos(ang) * mag), ky = Mathf.Round(Mathf.Sin(ang) * mag * 0.7f);
            if (kx == 0 && ky == 0) kx = 1;
            float km = Mathf.Sqrt(kx * kx + ky * ky);
            W.Add((kx, ky, 1f / Mathf.Pow(km, 1.25f), (float)rnd.NextDouble() * 6.283f));
        }
        var px = new Color32[N * N]; const float S = 0.055f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N, du = 0, dv = 0;
                foreach (var w in W) { float c = Mathf.Cos(6.283f * (w.kx * u + w.ky * v) + w.p) * w.a * 6.283f; du += c * w.kx; dv += c * w.ky; }
                var n = new Vector3(-du * S, -dv * S, 1f).normalized;
                px[y * N + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f);
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    static Mesh PolyMesh(List<Vector2> poly, float y, float uvScale)
    {
        var c = Vector2.zero; foreach (var p in poly) c += p; c /= poly.Count;
        var vs = new List<Vector3> { new Vector3(c.x, y, c.y) }; var uv = new List<Vector2> { c * uvScale };
        foreach (var p in poly) { vs.Add(new Vector3(p.x, y, p.y)); uv.Add(p * uvScale); }
        var tri = new List<int>();
        for (int i = 0; i < poly.Count; i++) { int a = 1 + i, b = 1 + (i + 1) % poly.Count; tri.Add(0); tri.Add(b); tri.Add(a); }
        var m = new Mesh { name = "甲板面" }; m.SetVertices(vs); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        if (Vector3.Dot(m.normals[0], Vector3.up) < 0) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); }
        return m;
    }

    static void SeaDeck(JRoom r, GameObject root, Dictionary<string, GameObject> placed, JDoor[] doors)
    {
        if (!AssetDatabase.IsValidFolder(Root + "Sea")) AssetDatabase.CreateFolder("Assets/DscFit1213", "Sea");
        float y0 = FloorAt((r.x0 + r.x1) / 2f, (r.z0 + r.z1) / 2f, r.yRef);
        float xw = r.x0, xe = r.x1, zs0 = r.z0, zn0 = r.z1, cx = (xw + xe) / 2f;
        float seaY = y0 - 2.8f;
        var keepItems = placed.Where(kv => kv.Key.StartsWith(r.no + "_")).Select(kv => kv.Value).Where(g => g).ToList();

        var host = new GameObject(r.no + "_登船海景"); host.transform.SetParent(root.transform, false);
        var deckRoot = new GameObject("海景甲板"); deckRoot.transform.SetParent(host.transform, false);
        var T = deckRoot.transform;

        // 材质、贴图
        var plankTex = SaveTex(SeaDir + "甲板柚木.png", PlankTex(), false);
        var seaN = SaveTex(SeaDir + "海面法线.png", SeaNormalTex(), true);
        var mDeck = Mat("海景_甲板柚木", Color.white, 0.18f); mDeck.SetTexture("_BaseMap", plankTex); EditorUtility.SetDirty(mDeck);
        var mSteel = Mat("海景_船舷钢板", new Color(0.58f, 0.57f, 0.53f), 0.3f);   // 舷墙内侧刷浅灰白
        var mTeak = Mat("海景_扶手柚木", new Color(0.42f, 0.26f, 0.14f), 0.45f);
        var mHull = Mat("海景_船壳黑", new Color(0.07f, 0.075f, 0.08f), 0.45f);
        var mRed = Mat("海景_水线红", new Color(0.36f, 0.10f, 0.08f), 0.4f);
        var mSea = Mat("海景_海面", new Color(0.09f, 0.24f, 0.30f), 0.9f);
        mSea.SetTexture("_BumpMap", seaN); mSea.SetFloat("_BumpScale", 0.6f); mSea.EnableKeyword("_NORMALMAP");
        mSea.SetFloat("_Metallic", 0f); mSea.mainTextureScale = new Vector2(450f, 450f); EditorUtility.SetDirty(mSea);
        var skyPath = SeaDir + "海天.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (!sky) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.SetFloat("_SunDisk", 2f); sky.SetFloat("_SunSize", 0.035f); sky.SetFloat("_SunSizeConvergence", 5f);
        sky.SetFloat("_AtmosphereThickness", 0.85f); sky.SetColor("_SkyTint", new Color(0.46f, 0.52f, 0.60f));
        sky.SetColor("_GroundColor", new Color(0.14f, 0.27f, 0.33f)); sky.SetFloat("_Exposure", 1.25f); EditorUtility.SetDirty(sky);

        // 船体轮廓（顺时针，俯视）：屋子这一段两舷就是两面墙；往北再延 4 m 后收成船首，往南延 6 m 到船尾
        float zs = zs0 - 6f, zn = zn0 + 4f, ztip = zn0 + 9f, o = 0.08f;
        var outline = new List<Vector2> { new Vector2(xw - o, zs), new Vector2(xw - o, zn), new Vector2(cx, ztip), new Vector2(xe + o, zn), new Vector2(xe + o, zs) };

        // 甲板面
        var dm = PolyMesh(outline, y0 + 0.003f, 0.5f);
        AssetDatabase.CreateAsset(dm, Root + "Meshes/海景_甲板面.asset");
        var dg = new GameObject("甲板面"); dg.transform.SetParent(T, false);
        dg.AddComponent<MeshFilter>().sharedMesh = dm; dg.AddComponent<MeshRenderer>().sharedMaterial = mDeck;

        // 船舷（钢板 0.95 m + 柚木扶手）、船壳（黑，水线以下红）；开着的门留舷门口
        var gaps = doors.Where(d => d.open > 1f && (d.wall == "E" || d.wall == "W")).Select(d => (x: d.wall == "E" ? xe + o : xw - o, z0: d.along - d.width / 2f, z1: d.along + d.width / 2f)).ToList();
        // 12-17 意见 JK43：两门炮炮口朝外舷，舷墙在炮口前开炮门（宽 1 m），炮弹从炮门打出去落海
        foreach (var gid in new[] { "WD04_20", "WD04_21" })
            if (placed.TryGetValue(gid, out var cgo) && cgo)
            {
                var cb = Bnd(cgo); bool east = (xe - cb.max.x) < (cb.min.x - xw);
                if (Mathf.Min(xe - cb.max.x, cb.min.x - xw) < 0.6f) gaps.Add((east ? xe + o : xw - o, cb.center.z - 0.5f, cb.center.z + 0.5f));
            }
        for (int i = 0; i < outline.Count; i++)
        {
            var a = outline[i]; var b = outline[(i + 1) % outline.Count];
            // 船壳整圈
            SStrip(T, "船壳", a, b, seaY + 0.25f, y0 - (seaY + 0.25f), 0.10f, mHull, false, 0.05f);
            SStrip(T, "水线", a, b, seaY - 0.6f, 0.85f, 0.10f, mRed, false, 0.05f);
            // 船舷：按舷门口切开
            var segs = new List<(Vector2, Vector2)> { (a, b) };
            foreach (var g in gaps)
            {
                var nxt = new List<(Vector2, Vector2)>();
                foreach (var (p, q) in segs)
                {
                    if (Mathf.Abs(p.x - g.x) < 0.01f && Mathf.Abs(q.x - g.x) < 0.01f)
                    {
                        float lo = Mathf.Min(p.y, q.y), hi = Mathf.Max(p.y, q.y);
                        if (g.z1 > lo && g.z0 < hi)
                        {
                            if (g.z0 > lo) nxt.Add((new Vector2(g.x, lo), new Vector2(g.x, g.z0)));
                            if (g.z1 < hi) nxt.Add((new Vector2(g.x, g.z1), new Vector2(g.x, hi)));
                            continue;
                        }
                    }
                    nxt.Add((p, q));
                }
                segs = nxt;
            }
            foreach (var (p, q) in segs)
            {
                SStrip(T, "船舷", p, q, y0, 0.95f, 0.08f, mSteel, true);
                SStrip(T, "扶手", p, q, y0 + 0.95f, 0.06f, 0.16f, mTeak, false);
            }
        }
        // 舷门口两侧立柱
        foreach (var g in gaps)
            foreach (var z in new[] { g.z0, g.z1 })
                SBox(T, "舷门柱", new Vector3(g.x, y0 + 0.6f, z), new Vector3(0.12f, 1.2f, 0.12f), 0, mTeak, true);

        // 屋子南北两头（看不见的墙所在处）：通透栏杆，看得见前后甲板，走不过去
        foreach (var z in new[] { zs0, zn0 })
        {
            int n = Mathf.Max(2, Mathf.RoundToInt((xe - xw) / 1.1f));
            for (int k = 0; k <= n; k++)
                SBox(T, "栏杆柱", new Vector3(Mathf.Lerp(xw, xe, k / (float)n), y0 + 0.5f, z), new Vector3(0.06f, 1.0f, 0.06f), 0, mSteel, true);
            SStrip(T, "栏杆扶手", new Vector2(xw, z), new Vector2(xe, z), y0 + 1.0f, 0.06f, 0.10f, mTeak, true);
            SStrip(T, "栏杆横档", new Vector2(xw, z), new Vector2(xe, z), y0 + 0.5f, 0.04f, 0.04f, mSteel, false);
        }

        // 原来挂在墙上的东西（马灯、救生圈、船钟、信号旗串）：墙没了，给它们立木柱
        int posts = 0;
        foreach (var g in keepItems)
        {
            var b = Bnd(g); float h0 = b.min.y - y0; if (h0 < 0.8f) continue;
            float top = b.max.y + 0.1f - y0;
            if (b.size.x > 3f || b.size.z > 3f)
            {
                bool alongX = b.size.x >= b.size.z;
                var ends = alongX ? new[] { new Vector2(b.min.x, b.center.z), new Vector2(b.max.x, b.center.z) } : new[] { new Vector2(b.center.x, b.min.z), new Vector2(b.center.x, b.max.z) };
                foreach (var e in ends) { SBox(T, "旗杆_" + g.name, new Vector3(e.x, y0 + (top + 0.2f) / 2f, e.y), new Vector3(0.08f, top + 0.2f, 0.08f), 0, mTeak, true); posts++; }
                continue;
            }
            float dW = b.center.x - xw, dE = xe - b.center.x, dS = b.center.z - zs0, dN = zn0 - b.center.z;
            float m = Mathf.Min(Mathf.Min(dW, dE), Mathf.Min(dS, dN)); if (m > 0.55f) continue;
            Vector2 pp = m == dW ? new Vector2(xw - 0.04f, b.center.z) : m == dE ? new Vector2(xe + 0.04f, b.center.z) : m == dS ? new Vector2(b.center.x, zs0 - 0.04f) : new Vector2(b.center.x, zn0 + 0.04f);
            SBox(T, "挂柱_" + g.name, new Vector3(pp.x, y0 + top / 2f, pp.y), new Vector3(0.09f, top, 0.09f), 0, mTeak, true); posts++;
        }

        // 海面（3 km 见方，雾把边缘融进天际）
        var sea = GameObject.CreatePrimitive(PrimitiveType.Plane); sea.name = "海面"; sea.transform.SetParent(T, false);
        Object.DestroyImmediate(sea.GetComponent<Collider>());
        sea.transform.position = new Vector3(cx, seaY, (zs0 + zn0) / 2f); sea.transform.localScale = new Vector3(300f, 1f, 300f);
        var seaR = sea.GetComponent<MeshRenderer>(); seaR.sharedMaterial = mSea; seaR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var deck = host.AddComponent<DscSeaDeck>();
        deck.min = new Vector2(xw, zs0); deck.max = new Vector2(xe, zn0); deck.yMin = y0 - 1.0f; deck.yMax = y0 + 3.5f;
        deck.deckRoot = deckRoot; deck.keep = keepItems.Select(g => g.transform).ToArray();
        deck.skybox = sky; deck.sea = seaR;
        deckRoot.SetActive(false);
        // 打包时 Unity 按场景里用到的雾模式保留着色器变体：场景本身开着"零浓度"的指数平方雾，甲板上的雾才不会被裁掉（看起来和不开一样）
        if (!RenderSettings.fog) { RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0f; }
        Log("SEADECK " + r.no + " floor=" + F(y0) + " sea=" + F(seaY) + " keep=" + keepItems.Count + " gaps=" + gaps.Count + " posts=" + posts);
    }
}
