// 程序化红绸挂彩：沿一串挂点做连续垂幔（swag），挂点上扎绸花，端点垂燕尾飘带，下沿金边。
// 只在搭建时生成网格（存成资源），运行时是普通静态网格。
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

[System.Serializable]
public class JSilk
{
    public float[] path;          // 每 4 个数一个挂点：x, z, y, mode（0=离地 y；1=顶棚/檐口/门楣下沿 + y；2=绝对高 y）
    public float[] face;          // 朝向看的人的一点 [x,z]（不填：朝路径中点的左手法线）
    public float push;            // 求完高度后整条沿朝向外推（m），门楣彩用来贴到门楣外面
    public float drop = 0.9f, sag = -1f, depth = 0.22f, folds = 3f;
    public float ball = 0.28f, ballEnd = 0.34f;
    public float[] balls;         // 每个挂点单独绸花半径（0=不扎）
    public float tail = 1.6f, tailW = 0.26f, tailMid = 0f;   // tailMid：中间挂点也垂飘带的长度（0=不垂）
    public float[] tails;         // 每个挂点单独飘带长度（覆盖 tail/tailMid）
    public float trim = 0.05f;
    public bool loop;
    public bool full;             // 悬空的绸花：整圈都做（不靠墙）
}

public static class DscSilk
{
    public static readonly List<(string name, int moment, List<Vector3> pts)> Samples = new List<(string, int, List<Vector3>)>();
    public static string Report = "";

    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> nn = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] tri = { new List<int>(), new List<int>() };
        public readonly List<Vector3> sample = new List<Vector3>();
        // 网格 rows×cols，双面（背面单独顶点、法线反向）
        public void Grid(Vector3[,] P, Vector2[,] U, int sub, int subLastRow = -1)
        {
            int R = P.GetLength(0), C = P.GetLength(1);
            for (int side = 0; side < 2; side++)
            {
                int b = v.Count;
                var N = new Vector3[R, C];
                for (int i = 0; i < R; i++)
                    for (int j = 0; j < C; j++)
                    {
                        var du = P[i, Mathf.Min(j + 1, C - 1)] - P[i, Mathf.Max(j - 1, 0)];
                        var dv = P[Mathf.Min(i + 1, R - 1), j] - P[Mathf.Max(i - 1, 0), j];
                        var n = Vector3.Cross(dv, du); if (n.sqrMagnitude < 1e-10f) n = Vector3.up;
                        N[i, j] = n.normalized * (side == 0 ? 1f : -1f);
                    }
                for (int i = 0; i < R; i++) for (int j = 0; j < C; j++) { v.Add(P[i, j]); nn.Add(N[i, j]); uv.Add(U[i, j]); if (side == 0 && ((i + j) % 3 == 0)) sample.Add(P[i, j]); }
                for (int i = 0; i < R - 1; i++)
                    for (int j = 0; j < C - 1; j++)
                    {
                        int a = b + i * C + j, c = a + 1, d = a + C, e = d + 1;
                        var t = tri[(subLastRow >= 0 && i >= subLastRow) ? 1 : sub];
                        if (side == 0) { t.Add(a); t.Add(d); t.Add(c); t.Add(c); t.Add(d); t.Add(e); }
                        else { t.Add(a); t.Add(c); t.Add(d); t.Add(c); t.Add(e); t.Add(d); }
                    }
            }
        }
    }

    static Vector3 Hor(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-8f ? Vector3.forward : v.normalized; }

    // 高度：mode 0 离地，1 顶棚/檐口下沿，2 绝对
    public static Vector3 Resolve(float x, float z, float y, int mode, out string how)
    {
        float fy = 0f; how = "";
        if (Physics.Raycast(new Vector3(x, 3.2f, z), Vector3.down, out var h, 10f)) fy = h.point.y; else how += "无地面;";
        if (mode == 0) return new Vector3(x, fy + y, z);
        if (mode == 2) return new Vector3(x, y, z);
        if (Physics.Raycast(new Vector3(x, fy + 1.6f, z), Vector3.up, out var c, 14f)) { how += "顶=" + c.point.y.ToString("0.00") + "(" + c.collider.name + ")"; return new Vector3(x, c.point.y + y, z); }
        how += "顶没打到→离地4.2;"; return new Vector3(x, fy + 4.2f + y, z);
    }

    public static GameObject Make(JSilk s, string name, int moment, Transform parent, string matDir, Texture silkTex, System.Action<string> log, System.Action<string> warn)
    {
        if (s == null || s.path == null || s.path.Length < 8) { warn("红绸 " + name + "：path 少于 2 点"); return null; }
        int n = s.path.Length / 4;
        var P = new Vector3[n];
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < n; i++) { P[i] = Resolve(s.path[i * 4], s.path[i * 4 + 1], s.path[i * 4 + 2], (int)s.path[i * 4 + 3], out var how); sb.Append(" p" + i + "=" + P[i].y.ToString("0.00") + "[" + how + "]"); }
        // 朝向
        Vector3 mid = Vector3.zero; foreach (var p in P) mid += p; mid /= n;
        Vector3 faceDir;
        if (s.face != null && s.face.Length >= 2) faceDir = Hor(new Vector3(s.face[0], 0, s.face[1]) - mid);
        else faceDir = Hor(Vector3.Cross(Vector3.up, P[n - 1] - P[0]));
        if (Mathf.Abs(s.push) > 0f) for (int i = 0; i < n; i++) P[i] += faceDir * s.push;
        log("SILK " + name + " n=" + n + sb);

        var mb = new MB();
        int segs = s.loop ? n : n - 1;
        for (int k = 0; k < segs; k++)
        {
            var A = P[k]; var B = P[(k + 1) % n];
            var t = B - A; float span = t.magnitude; if (span < 0.2f) continue;
            // 每段的外侧：水平、垂直于段，取与 faceDir 同侧
            var nrm = Hor(Vector3.Cross(Vector3.up, t)); if (Vector3.Dot(nrm, faceDir) < 0) nrm = -nrm;
            if (Mathf.Abs(t.normalized.y) > 0.7f) nrm = faceDir;
            float sag = s.sag >= 0f ? s.sag : 0.1f * span;
            float drop = Mathf.Min(s.drop, 0.35f * span + 0.25f);
            int C = Mathf.Clamp(Mathf.CeilToInt(span * 6f), 16, 48), R = 12;
            var G = new Vector3[R + 1, C + 1]; var U = new Vector2[R + 1, C + 1];
            for (int j = 0; j <= C; j++)
            {
                float u = j / (float)C, su = Mathf.Max(0f, Mathf.Sin(Mathf.PI * u));
                float w = Mathf.Max(0.04f, drop * Mathf.Pow(su, 0.75f));
                float tv = Mathf.Clamp01(s.trim / w); if (w < 0.1f) tv = 0f;
                var top = Vector3.Lerp(A, B, u) + Vector3.down * (sag * 4f * u * (1f - u));
                for (int i = 0; i <= R; i++)
                {
                    float v = i < R ? (i / (float)(R - 1)) * (1f - tv) : 1f;
                    if (tv <= 0f && i == R) v = 1f;
                    float bul = s.depth * Mathf.Pow(su, 0.8f) * (0.35f * Mathf.Sin(Mathf.PI * v) + 0.65f * v);
                    float rip = 0.045f * Mathf.Pow(su, 0.6f) * Mathf.Sin(2f * Mathf.PI * s.folds * v) * Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * v)));
                    // 下沿两头往里收一点（像绸子被绸花扎住）
                    G[i, j] = top + Vector3.down * (v * w) + nrm * (bul + rip);
                    U[i, j] = new Vector2(u * span / 0.6f, v * w / 0.6f);
                }
            }
            mb.Grid(G, U, 0, s.trim > 0f ? R - 1 : -1);
        }
        // 绸花 + 飘带
        for (int i = 0; i < n; i++)
        {
            bool end = !s.loop && (i == 0 || i == n - 1);
            float r = s.balls != null && i < s.balls.Length ? s.balls[i] : (end ? s.ballEnd : s.ball);
            Vector3 along = n > 1 ? Hor(P[Mathf.Min(i + 1, n - 1)] - P[Mathf.Max(i - 1, 0)]) : Vector3.right;
            var nrm = Hor(Vector3.Cross(Vector3.up, along)); if (Vector3.Dot(nrm, faceDir) < 0) nrm = -nrm;
            float tl = s.tails != null && i < s.tails.Length ? s.tails[i] : (end ? s.tail : s.tailMid);
            if (tl > 0.05f) Tails(mb, P[i] + nrm * Mathf.Max(0.05f, r * 0.3f) + Vector3.down * r * 0.2f, along, nrm, tl, s.tailW, i);
            if (r > 0.02f) Flower(mb, s.full ? P[i] + Vector3.down * r * 0.3f : P[i] + nrm * r * 0.55f, r, nrm, i * 7 + 3, s.full);
        }

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mesh = new Mesh { name = "红绸_" + name };
        if (mb.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(mb.v); mesh.SetNormals(mb.nn); mesh.SetUVs(0, mb.uv);
        mesh.subMeshCount = 2; mesh.SetTriangles(mb.tri[0], 0); mesh.SetTriangles(mb.tri[1], 1);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        Directory.CreateDirectory(matDir + "Silk");
        var safe = name; foreach (var ch in Path.GetInvalidFileNameChars()) safe = safe.Replace(ch, '_');
        var mp = matDir + "Silk/" + safe + ".asset";
        AssetDatabase.DeleteAsset(mp);
        AssetDatabase.CreateAsset(mesh, mp);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { SilkMat(matDir, silkTex), GoldMat(matDir) };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.allowOcclusionWhenDynamic = false;
        Samples.Add((name, moment, mb.sample));
        log("  silk verts=" + mb.v.Count + " tris=" + (mb.tri[0].Count + mb.tri[1].Count) / 3 + " bounds c=" + mesh.bounds.center.ToString("F2") + " size=" + mesh.bounds.size.ToString("F2"));
        return go;
    }

    // 绸花：一圈圈带子打成的环，正面朝 nrm（不朝墙那面不做）
    static void Flower(MB mb, Vector3 c, float R, Vector3 nrm, int seed, bool full = false)
    {
        int N = full ? 22 : 16; float ga = Mathf.PI * (3f - Mathf.Sqrt(5f));
        var rnd = new System.Random(seed);
        for (int k = 0; k < N; k++)
        {
            float y = 1f - (k + 0.5f) / N * 2f, rr = Mathf.Sqrt(1f - y * y), th = ga * k;
            var d0 = new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr);
            // 以 nrm 为“前”：把 z 轴转到 nrm
            var d = Quaternion.FromToRotation(Vector3.forward, nrm) * d0;
            if (!full && Vector3.Dot(d, nrm) < -0.45f) continue;
            var e = Vector3.Cross(d, Rnd(rnd)).normalized; if (e.sqrMagnitude < 0.5f) e = Vector3.Cross(d, Vector3.up).normalized;
            var wv = Vector3.Cross(d, e).normalized;
            int S = 12; var G = new Vector3[2, S + 1]; var U = new Vector2[2, S + 1];
            for (int j = 0; j <= S; j++)
            {
                float s = j / (float)S, sp = Mathf.Sin(Mathf.PI * s);
                var cl = c + d * R * (0.12f + 0.88f * sp) + e * 0.42f * R * Mathf.Sin(2f * Mathf.PI * s);
                float hw = 0.34f * R * (0.55f + 0.45f * sp);
                G[0, j] = cl - wv * hw; G[1, j] = cl + wv * hw;
                U[0, j] = new Vector2(s, 0); U[1, j] = new Vector2(s, 0.5f);
            }
            mb.Grid(G, U, 0);
        }
        // 花心：小结
        int M = 8; var K = new Vector3[M + 1, M + 1]; var KU = new Vector2[M + 1, M + 1];
        var q = Quaternion.FromToRotation(Vector3.forward, nrm);
        for (int i = 0; i <= M; i++) for (int j = 0; j <= M; j++)
            {
                float a = Mathf.PI * i / M, b = 2f * Mathf.PI * j / M;
                K[i, j] = c + q * new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b)) * R * 0.3f + nrm * R * 0.25f;
                KU[i, j] = new Vector2(j / (float)M, i / (float)M);
            }
        mb.Grid(K, KU, 0);
    }

    static Vector3 Rnd(System.Random r) => new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f);

    // 两条燕尾飘带，一长一短，微微飘
    static void Tails(MB mb, Vector3 top, Vector3 along, Vector3 nrm, float L, float W, int seed)
    {
        for (int t = 0; t < 2; t++)
        {
            float len = t == 0 ? L : L * 0.78f, side = t == 0 ? -1f : 1f;
            int S = Mathf.Clamp(Mathf.CeilToInt(len * 10f), 8, 40);
            var G = new Vector3[S + 1, 3]; var U = new Vector2[S + 1, 3];
            float ph = seed * 1.3f + t * 2.1f;
            for (int i = 0; i <= S; i++)
            {
                float s = i / (float)S, y = s * len;
                // 扭转按长度（米）算，长飘带不会扭成锯齿；幅度也小一点
                float tw = 0.28f * Mathf.Sin(ph + y * 1.5f);
                var wdir = (Mathf.Cos(tw) * along + Mathf.Sin(tw) * nrm).normalized;
                var cl = top + Vector3.down * y + along * side * (0.05f + 0.10f * s) + nrm * (0.04f * Mathf.Sin(ph + y * 2.2f) + 0.06f * s);
                float hw = W * 0.5f * (0.75f + 0.25f * (1f - s));
                for (int c = 0; c < 3; c++)
                {
                    float cc = c - 1;
                    var p = cl + wdir * hw * cc;
                    if (i == S && c == 1) p += Vector3.up * Mathf.Min(0.16f, W * 0.7f);   // 燕尾缺口
                    G[i, c] = p; U[i, c] = new Vector2(c * 0.5f * W / 0.6f, y / 0.6f);
                }
            }
            mb.Grid(G, U, 0);
        }
    }

    static Material silkM, goldM;
    public static void ResetCache() { silkM = goldM = null; cordM = rodM = null; Samples.Clear(); }

    static Material SilkMat(string dir, Texture tex)
    {
        if (silkM) return silkM;
        var path = dir + "红绸_程序.mat";
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_BaseMap", SatinTex(dir));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.62f); m.SetFloat("_Metallic", 0.0f);
        m.SetFloat("_SpecularHighlights", 1f);
        EditorUtility.SetDirty(m);
        return silkM = m;
    }

    static Material GoldMat(string dir)
    {
        if (goldM) return goldM;
        var path = dir + "金边_程序.mat";
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", new Color(0.93f, 0.70f, 0.28f));
        m.SetFloat("_Smoothness", 0.7f); m.SetFloat("_Metallic", 0.75f);
        EditorUtility.SetDirty(m);
        return goldM = m;
    }

    // 缎面底纹：正红底 + 很淡的暗纹（团云点），0.6 m 一格平铺
    static Texture2D SatinTex(string dir)
    {
        var path = dir + "Silk/缎面.png";
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (t) return t;
        Directory.CreateDirectory(dir + "Silk");
        int S = 256; var tex = new Texture2D(S, S, TextureFormat.RGB24, false);
        var bas = new Color(0.70f, 0.035f, 0.045f);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = x / (float)S, v = y / (float)S;
                float k = 0f;
                // 两个错位的团纹（同心圆环）
                foreach (var c in new[] { new Vector2(0.25f, 0.25f), new Vector2(0.75f, 0.75f) })
                {
                    var d = new Vector2(Mathf.Repeat(u - c.x + 0.5f, 1f) - 0.5f, Mathf.Repeat(v - c.y + 0.5f, 1f) - 0.5f).magnitude;
                    if (d < 0.17f) k = Mathf.Max(k, 0.5f + 0.5f * Mathf.Cos(d * 120f));
                }
                float sheen = 0.04f * Mathf.Sin(v * Mathf.PI * 2f * 24f);   // 经线细纹
                var col = bas * (1f - 0.10f * k + sheen);
                col.r += 0.05f * k;   // 暗纹略偏橙红
                tex.SetPixel(x, y, col);
            }
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat; imp.mipmapEnabled = true; imp.sRGBTexture = true; imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 吊绳：从物体顶往上打到梁/檐/顶棚，挂一根细绳
    public static void Cord(GameObject go, string matDir, System.Action<string> log, System.Action<string> warn, float maxLen = 6f)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return;
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        var top = new Vector3(b.center.x, b.max.y - 0.01f, b.center.z);
        if (!Physics.Raycast(top + Vector3.up * 0.02f, Vector3.up, out var h, maxLen))
        {
            // 上面没梁：找身边 1.6 m 内的墙，从墙上伸一根挑杆（铁杆）出来，灯笼吊在杆头
            var hy = top + Vector3.up * 0.45f; RaycastHit best = default; bool got = false;
            for (int k = 0; k < 16; k++)
            {
                var d = Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward;
                if (Physics.Raycast(hy, d, out var hw, 1.6f) && (!got || hw.distance < best.distance)) { best = hw; got = true; }
            }
            if (!got) { warn("吊绳 " + go.name + "：上面 " + maxLen + " m 内没梁，1.6 m 内也没墙"); return; }
            var rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(rod.GetComponent<Collider>());
            rod.name = "挑杆"; rod.transform.SetParent(go.transform, true);
            var a = best.point; var e2 = hy + (hy - a).normalized * 0.06f; float rl = Vector3.Distance(a, e2);
            rod.transform.position = (a + e2) * 0.5f;
            rod.transform.rotation = Quaternion.FromToRotation(Vector3.up, (e2 - a).normalized);
            var ls0 = go.transform.lossyScale;
            rod.transform.localScale = new Vector3(0.028f / ls0.x, rl * 0.5f / ls0.y, 0.028f / ls0.z);
            var rr = rod.GetComponent<MeshRenderer>(); rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.sharedMaterial = RodMat(matDir);
            // 墙上的铁座
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.name = "挑杆座"; plate.transform.SetParent(go.transform, true);
            plate.transform.position = a + best.normal * 0.015f;
            plate.transform.rotation = Quaternion.LookRotation(best.normal);
            plate.transform.localScale = new Vector3(0.09f / ls0.x, 0.16f / ls0.y, 0.03f / ls0.z);
            plate.GetComponent<MeshRenderer>().sharedMaterial = RodMat(matDir);
                        log("  bracket " + go.name + " rod=" + rl.ToString("0.00") + " wall=" + best.collider.name);
            MakeCord(go, top, hy.y - top.y, matDir);
            return;
        }
        float len = h.point.y - top.y;
        MakeCord(go, top, len, matDir);
        log("  cord " + go.name + " len=" + len.ToString("0.00") + " hit=" + h.collider.name);
    }

    static void MakeCord(GameObject go, Vector3 top, float len, string matDir)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(c.GetComponent<Collider>());
        c.name = "吊绳";
        c.transform.SetParent(go.transform, true);
        c.transform.position = top + Vector3.up * (len * 0.5f);
        c.transform.rotation = Quaternion.identity;
        var ls = go.transform.lossyScale;
        c.transform.localScale = new Vector3(0.018f / ls.x, len * 0.5f / ls.y, 0.018f / ls.z);
        var mr = c.GetComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.sharedMaterial = CordMat(matDir);
    }

    static Material rodM;
    static Material RodMat(string dir)
    {
        if (rodM) return rodM;
        var path = dir + "挑杆.mat";
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh; m.SetColor("_BaseColor", new Color(0.13f, 0.09f, 0.07f)); m.SetFloat("_Metallic", 0.5f); m.SetFloat("_Smoothness", 0.35f);
        EditorUtility.SetDirty(m);
        return rodM = m;
    }

    static Material cordM;
    static Material CordMat(string dir)
    {
        if (cordM) return cordM;
        var path = dir + "吊绳.mat";
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh; m.SetColor("_BaseColor", new Color(0.42f, 0.05f, 0.04f)); m.SetFloat("_Smoothness", 0.3f);
        EditorUtility.SetDirty(m);
        return cordM = m;
    }
}
