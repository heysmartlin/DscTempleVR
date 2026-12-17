// 周边街区进头显版：在已烘好的场景上"追加"，不重建场景、不重烘宗祠、不动人物。
//   TempleBake.Surround  -nb <街区文件>      （街区文件格式见 TempleBackdrop.cs；与网页版 surround.py 用同一份）
// 做的事：按文件搭出 170 米内的房屋/围墙/地面/树干 → 分块烘成贴图（bt_nb_*，烘焙着色器另加"越远越淡进纸色"）；
//         树冠借宗祠里已烘好的两棵树的叶片（抽稀、放大）→ 顶点色网格（bv_nb_tree_*）；墨线 → lines_nb_*（远处分三档变淡）。
// 新资源全在 Assets/Temple/BakedNb；重跑会先删掉自己上一次的物体和这个文件夹。跑完要再跑 TempleVis.Build（各站可见面）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class TempleBake
{
    const string NbDir = Root + "/BakedNb";
    // 与网页版 surround.py 一致：中心（场地坐标）、裁到 170 米、120 米起淡、75 米内的树用密的树冠
    const float NbCX = 3.62f, NbCY = 16.77f, NbROut = 170f, NbRFade = 120f, NbRFadeEnd = 168f, NbRHi = 75f;
    const int NbLeafHi = 800, NbLeafLo = 300;

    static float NbF(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
    static float NbR(Vector3 p, Vector3 c) { float dx = p.x - c.x, dz = p.z - c.z; return Mathf.Sqrt(dx * dx + dz * dz); }
    static int NbSector(Vector3 p, Vector3 c, int n) { float a = Mathf.Atan2(p.z - c.z, p.x - c.x) / (2f * Mathf.PI); a -= Mathf.Floor(a); return Mathf.Min(n - 1, (int)(a * n)); }
    static float NbFade(float r) { float t = Mathf.Clamp01((r - NbRFade) / (NbRFadeEnd - NbRFade)); return t * t * (3f - 2f * t); }
    // 房屋/围墙/树干的分块：60 米内 24 米一格，往外按 8 个方向分两圈
    static string NbZone(Vector3 p, Vector3 c)
    {
        float r = NbR(p, c);
        if (r < 60f) return "a" + (Mathf.FloorToInt((p.x - c.x) / 24f) + 5) + (Mathf.FloorToInt((p.z - c.z) / 24f) + 5);
        return (r < 110f ? "m" : "o") + NbSector(p, c, 8);
    }
    static string NbGZone(Vector3 p, Vector3 c) { float r = NbR(p, c); return "g" + (r < 60f ? 0 : r < 120f ? 1 : 2) + NbSector(p, c, 4); }

    class NbSub
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<int> i = new List<int>();
        public readonly Dictionary<(Vector3Int, Vector3Int), int> w = new Dictionary<(Vector3Int, Vector3Int), int>();
    }
    class NbGen
    {
        public readonly SortedDictionary<string, SortedDictionary<string, NbSub>> Z = new SortedDictionary<string, SortedDictionary<string, NbSub>>(StringComparer.Ordinal);
        public readonly List<Vector3> ink = new List<Vector3>(), tile = new List<Vector3>();
        public float cx, cy, cs = 1f, sn; public int houses, walls, trees, tris;
        public string zone = "x"; public bool two;
        public Vector3 P(float x, float y, float z) { float dx = x - cx, dy = y - cy; return TempleBuild.Site(cx + dx * cs - dy * sn, cy + dx * sn + dy * cs, z); }
        void Emit(string m, Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-10f) return; n.Normalize();
            if (!Z.TryGetValue(zone, out var zm)) Z[zone] = zm = new SortedDictionary<string, NbSub>(StringComparer.Ordinal);
            if (!zm.TryGetValue(m, out var s)) zm[m] = s = new NbSub();
            var kn = Vector3Int.RoundToInt(n * 100f);
            foreach (var p in new[] { a, b, c })
            {
                var k = (Vector3Int.RoundToInt(p * 1000f), kn);
                if (!s.w.TryGetValue(k, out var j)) { j = s.v.Count; s.w[k] = j; s.v.Add(p); s.n.Add(n); }
                s.i.Add(j);
            }
            tris++;
        }
        // 绕向和法线都朝外（背离 ctr）：运行时只画这一面；two = 正反都要（敞开的棚子）
        public void Tri(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 ctr)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - ctr) < 0f) { var t = b; b = c; c = t; }
            Emit(m, a, b, c); if (two) Emit(m, a, c, b);
        }
        public void Quad(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 ctr) { Tri(m, a, b, c, ctr); Tri(m, a, c, d, ctr); }
        public void Line(Vector3 a, Vector3 b) { ink.Add(a); ink.Add(b); }
        public void Tile(Vector3 a, Vector3 b) { tile.Add(a); tile.Add(b); }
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

    // ───── 房屋、棚、墙、树干：与 TempleBackdrop 里出截图用的那套同形 ─────
    static void NbHouse(NbGen nb, float x0, float y0, float x1, float y1, float g, float e, float r, bool axX, string wall, string var_, string door)
    {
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

    static void NbShed(NbGen nb, float x0, float y0, float x1, float y1, float g, float lo, float hi, string side, string wall, string var_)
    {
        bool ns = side == "n" || side == "s"; float D = ns ? y1 - y0 : x1 - x0, u0 = ns ? x0 : y0, u1 = ns ? x1 : y1;
        Func<float, float, float, Vector3> Q = (u, v, z) => side == "n" ? nb.P(u, y1 - v, z) : side == "s" ? nb.P(u, y0 + v, z) : side == "e" ? nb.P(x1 - v, u, z) : nb.P(x0 + v, u, z);
        string roof = (ns ? "roof_x_top" : "roof_y_top") + "*" + var_; float oh = .35f, k = (hi - lo) / D, lz = lo - oh * k;
        Vector3 ctr = Q((u0 + u1) / 2f, D / 2f, (g + lo) / 2f), rc = Q((u0 + u1) / 2f, D / 2f, g);
        nb.two = true;      // 棚子一面敞开，里面看得见 → 墙和棚顶正反都要
        nb.Quad(wall, Q(u0, 0, g), Q(u1, 0, g), Q(u1, 0, hi), Q(u0, 0, hi), ctr);
        nb.Line(Q(u0, 0, g), Q(u1, 0, g)); nb.Line(Q(u0, 0, hi), Q(u1, 0, hi));
        for (int s = 0; s < 2; s++)
        {
            float u = s == 0 ? u0 : u1;
            nb.Quad(wall, Q(u, 0, g), Q(u, D, g), Q(u, D, lo), Q(u, 0, lo), ctr); nb.Tri(wall, Q(u, 0, lo), Q(u, D, lo), Q(u, 0, hi), ctr);
            nb.Line(Q(u, 0, g), Q(u, 0, hi)); nb.Line(Q(u, D, g), Q(u, D, lo)); nb.Line(Q(u, 0, g), Q(u, D, g)); nb.Line(Q(u, 0, hi), Q(u, D + oh, lz));
        }
        nb.Quad(roof, Q(u0, 0, hi), Q(u1, 0, hi), Q(u1, D + oh, lz), Q(u0, D + oh, lz), rc);
        nb.two = false;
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

    static void NbWall(NbGen nb, float x0, float y0, float x1, float y1, float g, float h, float t, string mat)
    {
        Vector3 a = nb.P(x0, y0, g), b = nb.P(x1, y1, g), d = (b - a).normalized, pp = new Vector3(-d.z, 0, d.x) * (t / 2f);
        nb.Box(mat, "ridge_top", a - pp, b - a, pp * 2f, h, true); nb.walls++;
    }

    static void NbTrunk(NbGen nb, Vector3 o, float h, float r0, float r1)
    {
        const int K = 7; Vector3 up = Vector3.up * h;
        for (int i = 0; i < K; i++)
        {
            float a0 = i * Mathf.PI * 2f / K, a1 = (i + 1) * Mathf.PI * 2f / K;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            nb.Quad("trunk", o + d0 * r0, o + d1 * r0, o + up + d1 * r1, o + up + d0 * r1, o + up * .5f);
        }
    }

    // 地面：半径 173 米的圆盘（比裁切线多 3 米，边缘已淡成纸色），按环 × 方向分格，好分块定贴图密度
    static void NbDisc(NbGen nb, Vector3 C, float z)
    {
        float[] R = { 0f, 15f, 30f, 45f, 60f, 80f, 100f, 120f, 136f, 152f, NbROut + 3f }; const int NS = 48;
        Vector3 below = new Vector3(C.x, z - 1f, C.z);
        Func<int, int, Vector3> V = (ri, si) => { float a = si * 2f * Mathf.PI / NS; return new Vector3(C.x + R[ri] * Mathf.Cos(a), z, C.z + R[ri] * Mathf.Sin(a)); };
        for (int ri = 0; ri + 1 < R.Length; ri++)
            for (int si = 0; si < NS; si++)
            {
                float rm = (R[ri] + R[ri + 1]) / 2f;
                nb.zone = "g" + (rm < 60f ? 0 : rm < 120f ? 1 : 2) + (si / (NS / 4));
                if (ri == 0) nb.Tri("ground", V(0, 0), V(1, si), V(1, si + 1), below);
                else nb.Quad("ground", V(ri, si), V(ri + 1, si), V(ri + 1, si + 1), V(ri, si + 1), below);
            }
    }

    // ───── 树冠样本：宗祠里已烘好的树叶面（顶点正反两色），按"共用顶点位置"分成一片片叶子 ─────
    class NbTreeSrc
    {
        public Vector3 c; public float zb = 1e9f, zt = -1e9f;
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Color32> cf = new List<Color32>(); public readonly List<Vector4> cb = new List<Vector4>();
        public readonly List<int> tri = new List<int>();
        public List<int>[] units; public readonly int[][] pick = new int[2][]; public readonly float[] grow = new float[2];
    }

    static NbTreeSrc NbLoadTree(Transform temple, string name, float cx, float cy, float R, float gz)
    {
        var ts = new NbTreeSrc { c = TempleBuild.Site(cx, cy, gz) };
        foreach (Transform ch in temple)
        {
            if (!ch.gameObject.activeSelf || !ch.name.StartsWith("bv_") || ch.name.StartsWith("bv_nb_")) continue;
            var r = ch.GetComponent<MeshRenderer>(); var mf = ch.GetComponent<MeshFilter>(); if (!r || !mf || !mf.sharedMesh) continue;
            var b = r.bounds; if (b.max.x < ts.c.x - R || b.min.x > ts.c.x + R || b.max.z < ts.c.z - R || b.min.z > ts.c.z + R) continue;
            var m = mf.sharedMesh; var ms = r.sharedMaterials; Vector3[] vs = null; Color32[] c32 = null; var uv2 = new List<Vector4>(); Dictionary<int, int> map = null;
            for (int s = 0; s < m.subMeshCount && s < ms.Length; s++)
            {
                if (!ms[s] || ms[s].name != "bv_leaf") continue;
                if (vs == null)
                {
                    vs = m.vertices; for (int i = 0; i < vs.Length; i++) vs[i] = ch.TransformPoint(vs[i]);
                    c32 = m.colors32; m.GetUVs(2, uv2); map = new Dictionary<int, int>();
                    if (c32.Length != vs.Length || uv2.Count != vs.Length) throw new Exception("nb treesrc: " + ch.name + " has no baked colours");
                }
                var idx = m.GetTriangles(s);
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    bool ok = true;
                    for (int k = 0; k < 3 && ok; k++) { var w = vs[idx[t + k]]; float dx = w.x - ts.c.x, dz = w.z - ts.c.z; ok = dx * dx + dz * dz <= R * R; }
                    if (!ok) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = idx[t + k];
                        if (!map.TryGetValue(vi, out var j)) { j = ts.v.Count; map[vi] = j; ts.v.Add(vs[vi]); ts.cf.Add(c32[vi]); ts.cb.Add(uv2[vi]); ts.zb = Mathf.Min(ts.zb, vs[vi].y); ts.zt = Mathf.Max(ts.zt, vs[vi].y); }
                        ts.tri.Add(j);
                    }
                }
            }
        }
        int nT = ts.tri.Count / 3; if (nT == 0) throw new Exception("nb treesrc empty at " + cx + "," + cy);
        var uf = Enumerable.Range(0, nT).ToArray();
        int Find(int x) { while (uf[x] != x) x = uf[x] = uf[uf[x]]; return x; }
        var first = new Dictionary<Vector3Int, int>();
        for (int t = 0; t < nT; t++)
            for (int k = 0; k < 3; k++)
            {
                var key = Vector3Int.RoundToInt(ts.v[ts.tri[3 * t + k]] * 10000f);
                if (first.TryGetValue(key, out var o)) uf[Find(t)] = Find(o); else first[key] = t;
            }
        var comps = new Dictionary<int, List<int>>(); var order = new List<int>();
        for (int t = 0; t < nT; t++) { int c = Find(t); if (!comps.TryGetValue(c, out var L)) { comps[c] = L = new List<int>(); order.Add(c); } L.Add(t); }
        string how;
        if (comps.Count >= nT / 8) { ts.units = order.Select(c => comps[c]).ToArray(); how = "weld"; }
        else { ts.units = Enumerable.Range(0, (nT + 3) / 4).Select(u => Enumerable.Range(u * 4, Mathf.Min(4, nT - u * 4)).ToList()).ToArray(); how = "by4"; }
        int[] seeds = { 11, 12 }, want = { NbLeafHi, NbLeafLo };
        for (int lod = 0; lod < 2; lod++)
        {
            var ord = Enumerable.Range(0, ts.units.Length).ToArray(); var rng = new System.Random(seeds[lod]);
            for (int i = ord.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = ord[i]; ord[i] = ord[j]; ord[j] = t; }
            var sel = new List<int>(); int got = 0;
            foreach (var u in ord) { if (got >= want[lod] * 4) break; sel.Add(u); got += ts.units[u].Count; }
            ts.pick[lod] = sel.ToArray(); ts.grow[lod] = Mathf.Min(2.6f, Mathf.Sqrt((float)nT / Mathf.Max(1, got)) * .95f);
        }
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "DSC_NB treesrc {0} tris={1} leaves={2} ({3}, size {4}~{5}) z={6:0.0}~{7:0.0} hi={8}x{9:0.00} lo={10}x{11:0.00}",
            name, nT, ts.units.Length, how, ts.units.Min(u => u.Count), ts.units.Max(u => u.Count), ts.zb, ts.zt, ts.pick[0].Length, ts.grow[0], ts.pick[1].Length, ts.grow[1]));
        return ts;
    }

    class NbLeafOut { public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Color32> cf = new List<Color32>(); public readonly List<Vector4> cb = new List<Vector4>(); public readonly List<int> ix = new List<int>(); }

    static void NbPlant(NbLeafOut o, NbTreeSrc ts, int lod, Vector3 pos, float rot, float sc, Vector3 C, Vector3 pap)
    {
        float bare = ts.zb - ts.c.y, drop = .45f * bare, g = ts.grow[lod];     // 树冠压低、放宽，同截图用的那套
        var M = Matrix4x4.TRS(pos, Quaternion.Euler(0, rot, 0), new Vector3(sc * 1.25f, sc, sc * 1.25f)); var off = -ts.c - Vector3.up * drop;
        var loc = new Dictionary<int, int>(); var ids = new List<int>();
        foreach (var u in ts.pick[lod])
        {
            loc.Clear(); ids.Clear(); var cen = Vector3.zero;
            foreach (var t in ts.units[u]) for (int k = 0; k < 3; k++) { int vi = ts.tri[3 * t + k]; if (!loc.ContainsKey(vi)) { loc[vi] = 0; ids.Add(vi); cen += ts.v[vi]; } }
            cen /= ids.Count;
            foreach (var vi in ids)
            {
                var w = M.MultiplyPoint3x4(cen + (ts.v[vi] - cen) * g + off); float fd = NbFade(NbR(w, C));
                var c = ts.cf[vi]; var d = ts.cb[vi];
                loc[vi] = o.v.Count; o.v.Add(w);
                o.cf.Add(new Color32((byte)Mathf.RoundToInt(Mathf.Lerp(c.r, pap.x * 255f, fd)), (byte)Mathf.RoundToInt(Mathf.Lerp(c.g, pap.y * 255f, fd)), (byte)Mathf.RoundToInt(Mathf.Lerp(c.b, pap.z * 255f, fd)), (byte)Mathf.RoundToInt(Mathf.Lerp(c.a, 5f, fd))));
                o.cb.Add(new Vector4(Mathf.Lerp(d.x, pap.x, fd), Mathf.Lerp(d.y, pap.y, fd), Mathf.Lerp(d.z, pap.z, fd), Mathf.Lerp(d.w, .02f, fd)));
            }
            foreach (var t in ts.units[u]) for (int k = 0; k < 3; k++) o.ix.Add(loc[ts.tri[3 * t + k]]);
        }
    }

    // ───── 墨线：网格格式同 TempleBuild（每段 6 顶点：position = 端点 a，uv0 = 端点 b，uv1 = (side, t, r)） ─────
    static readonly Vector2[] NbQV = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(1, 1), new Vector2(-1, 1) };
    static void NbLines(Transform parent, string name, List<Vector3> P, List<int> segs, Material[] mats)
    {
        int n = segs.Count; if (n == 0) return;
        var pos = new Vector3[n * 6]; var ub = new Vector3[n * 6]; var uq = new Vector3[n * 6]; var ix = new int[n * 6];
        for (int q = 0; q < n; q++)
        {
            int s = segs[q]; float rr = (float)((uint)((ulong)s * 2654435761UL) / 4294967296.0);
            for (int k = 0; k < 6; k++) { int o = q * 6 + k; pos[o] = P[2 * s]; ub[o] = P[2 * s + 1]; uq[o] = new Vector3(NbQV[k].x, NbQV[k].y, rr); ix[o] = o; }
        }
        var mesh = new Mesh { name = name, indexFormat = n * 6 > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = pos; mesh.SetUVs(0, ub); mesh.SetUVs(1, uq); mesh.SetIndices(ix, MeshTopology.Triangles, 0);
        mesh.RecalculateBounds(); var bb = mesh.bounds; bb.Expand(2f); mesh.bounds = bb;
        AssetDatabase.CreateAsset(mesh, NbDir + "/" + name + ".asset");
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.isStatic = true;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    static Material[] NbInkPair(string key)
    {
        var o = new Material[2];
        for (int k = 0; k < 2; k++) { o[k] = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/ink_" + key + "_" + k + ".mat"); if (!o[k]) throw new Exception("ink material missing: ink_" + key + "_" + k); }
        return o;
    }

    static Material NbMat(Dictionary<string, Material> cache, string key)
    {
        if (cache.TryGetValue(key, out var m)) return m;
        var p = key.Split('*'); var src = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/m_" + p[0] + ".mat");
        if (!src || src.shader.name != "DSC/ArchWC") throw new Exception("nb material " + key + (src ? " shader=" + src.shader.name : " missing"));
        m = new Material(src) { name = "nb_" + key };
        if (p.Length > 1) { float k = NbF(p[1]); var c = m.GetVector("_C"); m.SetVector("_C", new Vector4(c.x * k, c.y * k, c.z * k, c.w)); }
        return cache[key] = m;
    }

    public static void Surround()
    {
        var args = Environment.GetCommandLineArgs(); int ai = Array.IndexOf(args, "-nb");
        string file = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : null;
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) throw new Exception("-nb <layout file> missing");
        AssetDatabase.Refresh();
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var templeGo = GameObject.Find("Temple"); if (!templeGo) throw new Exception("Temple root missing");
        var temple = templeGo.transform; var t0 = DateTime.Now;
        string out0 = Out; var sh0 = bakeSh; bool fo0 = FrontOnly; var temp = new List<GameObject>(); RenderTexture sunRT = null;
        try
        {
            // 清掉自己上一次的东西
            var old = new List<GameObject>();
            foreach (Transform ch in temple) if (ch.name.StartsWith("bt_nb_") || ch.name.StartsWith("bv_nb_") || ch.name.StartsWith("lines_nb_")) old.Add(ch.gameObject);
            foreach (var g in old) UnityEngine.Object.DestroyImmediate(g);
            if (AssetDatabase.IsValidFolder(NbDir)) AssetDatabase.DeleteAsset(NbDir);
            AssetDatabase.CreateFolder(Root, "BakedNb");

            bakeSh = Shader.Find("Hidden/DSC/ArchBakeNb"); var rtSh = Shader.Find("DSC/Baked");
            if (!bakeSh || !rtSh) throw new Exception("bake shaders missing");
            Out = NbDir; FrontOnly = true;
            var style = UnityEngine.Object.FindObjectOfType<TempleStyle>(); style.vr = true; style.Apply();
            var vr = UnityEngine.Object.FindObjectOfType<TempleVR>();
            eyes = vr.stationPos.Select(p => p + Vector3.up * 1.6f).ToArray();
            Shader.SetGlobalFloat("_BK_Flip", SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            Shader.SetGlobalFloat("_BK_DetRT", 1f);
            bakeMat.Clear(); texPx = 0; nTex = 0; nVtx = 0;
            var C = TempleBuild.Site(NbCX, NbCY, 0f); Vector3 pap = Shader.GetGlobalVector("_DSC_PAP");
            Shader.SetGlobalVector("_BK_Fade", new Vector4(C.x, C.z, NbRFade, NbRFadeEnd));
            var leafMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Baked/bv_leaf.mat"); if (!leafMat) throw new Exception("bv_leaf.mat missing");
            var noise = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/noise256.asset");

            // 读街区文件 → 几何（裁切规则同网页版：房屋中心 ≤164 米、围墙中点 ≤166 米、树 ≤165 米）
            var nb = new NbGen(); var cache = new Dictionary<string, Material>(); var srcs = new Dictionary<string, NbTreeSrc>();
            var leaves = new SortedDictionary<string, NbLeafOut>(StringComparer.Ordinal); int nHi = 0, nLo = 0; float discZ = float.NaN;
            foreach (var line in File.ReadAllLines(file))
            {
                var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 4 || p[0].StartsWith("#")) continue;
                switch (p[0])
                {
                    case "rot": { float a = NbF(p[3]) * Mathf.Deg2Rad; nb.cx = NbF(p[1]); nb.cy = NbF(p[2]); nb.cs = Mathf.Cos(a); nb.sn = Mathf.Sin(a); break; }
                    case "house":
                    case "shed":
                        {
                            float x0 = NbF(p[1]), y0 = NbF(p[2]), x1 = NbF(p[3]), y1 = NbF(p[4]); var ctr = nb.P((x0 + x1) / 2f, (y0 + y1) / 2f, 0f);
                            if (NbR(ctr, C) > NbROut - 6f) break;
                            nb.zone = NbZone(ctr, C);
                            if (p[0] == "house") NbHouse(nb, x0, y0, x1, y1, NbF(p[5]), NbF(p[6]), NbF(p[7]), p[8] == "x", p[9], p[10], p[11]);
                            else NbShed(nb, x0, y0, x1, y1, NbF(p[5]), NbF(p[6]), NbF(p[7]), p[8], p[9], p[10]);
                            break;
                        }
                    case "wall":
                        {
                            float x0 = NbF(p[1]), y0 = NbF(p[2]), x1 = NbF(p[3]), y1 = NbF(p[4]); var mid = nb.P((x0 + x1) / 2f, (y0 + y1) / 2f, 0f);
                            if (NbR(mid, C) > NbROut - 4f) break;
                            nb.zone = NbZone(mid, C); NbWall(nb, x0, y0, x1, y1, NbF(p[5]), NbF(p[6]), NbF(p[7]), p[8]);
                            break;
                        }
                    case "ground":
                        {
                            float x0 = NbF(p[1]), y0 = NbF(p[2]), x1 = NbF(p[3]), y1 = NbF(p[4]), z = NbF(p[5]);
                            if (x1 - x0 > 600f) { discZ = z; break; }      // 整片大地面 → 换成圆盘
                            nb.zone = NbGZone(nb.P((x0 + x1) / 2f, (y0 + y1) / 2f, z), C);
                            nb.Quad(p[6], nb.P(x0, y0, z), nb.P(x1, y0, z), nb.P(x1, y1, z), nb.P(x0, y1, z), nb.P(x0, y0, z - 1f));
                            break;
                        }
                    case "treesrc": srcs[p[1]] = NbLoadTree(temple, p[1], NbF(p[2]), NbF(p[3]), NbF(p[4]), NbF(p[5])); break;
                    case "tree":
                        {
                            var ts = srcs[p[1]]; var pos = nb.P(NbF(p[2]), NbF(p[3]), NbF(p[4])); float r = NbR(pos, C), rot = NbF(p[5]), sc = NbF(p[6]);
                            if (r > NbROut - 5f) break;
                            int lod = r <= NbRHi ? 0 : 1; if (lod == 0) nHi++; else nLo++;
                            string lk = r <= NbRHi ? "h" + NbSector(pos, C, 4) : "l" + NbSector(pos, C, 8);
                            if (!leaves.TryGetValue(lk, out var lo)) leaves[lk] = lo = new NbLeafOut();
                            NbPlant(lo, ts, lod, pos, rot, sc, C, pap);
                            float bare = ts.zb - ts.c.y, drop = .45f * bare, h = (bare - drop) + .3f * (ts.zt - ts.zb);
                            nb.zone = NbZone(pos, C); NbTrunk(nb, pos, h * sc, .26f * sc, .15f * sc); nb.trees++;
                            break;
                        }
                }
            }
            if (!float.IsNaN(discZ)) NbDisc(nb, C, discZ);
            Debug.Log("DSC_NB geom houses=" + nb.houses + " walls=" + nb.walls + " trees=" + nb.trees + " (hi " + nHi + " lo " + nLo + ") faceTris=" + nb.tris + " ink=" + nb.ink.Count / 2 + " tile=" + nb.tile.Count / 2 + " zones=" + nb.Z.Count);

            // 树冠
            var casters = new List<MeshRenderer>(); int leafTris = 0;
            foreach (Transform ch in temple)
                if (ch.gameObject.activeSelf && (ch.name.StartsWith("bt_") || ch.name.StartsWith("bv_"))) { var r = ch.GetComponent<MeshRenderer>(); var mf = ch.GetComponent<MeshFilter>(); if (r && mf && mf.sharedMesh) casters.Add(r); }
            int nTemple = casters.Count;
            foreach (var kv in leaves)
            {
                var o = kv.Value; if (o.ix.Count == 0) continue;
                var m = new Mesh { indexFormat = o.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(o.v); m.colors32 = o.cf.ToArray(); m.SetUVs(2, o.cb); m.SetIndices(o.ix, MeshTopology.Triangles, 0); m.RecalculateBounds(); m.UploadMeshData(false);
                var go = Spawn("bv_nb_tree_" + kv.Key, m, temple, new[] { leafMat }); casters.Add(go.GetComponent<MeshRenderer>()); leafTris += o.ix.Count / 3;
            }

            // 面：每块一个临时网格（投太阳深度用 + 烘焙的输入）
            var zones = new List<(string name, Mesh mesh, Material[] mats)>();
            foreach (var zk in nb.Z)
            {
                var V = new List<Vector3>(); var N = new List<Vector3>(); var I = new List<List<int>>(); var mats = new List<Material>();
                foreach (var mk in zk.Value)
                {
                    int o = V.Count; V.AddRange(mk.Value.v); N.AddRange(mk.Value.n); I.Add(mk.Value.i.Select(i => i + o).ToList()); mats.Add(NbMat(cache, mk.Key));
                }
                var m = new Mesh { name = "faces_nb_" + zk.Key, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.subMeshCount = I.Count; for (int s = 0; s < I.Count; s++) m.SetIndices(I[s], MeshTopology.Triangles, s);
                m.RecalculateBounds();
                var go = new GameObject(m.name); go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats.ToArray();
                temp.Add(go); casters.Add(mr); zones.Add((zk.Key, m, mats.ToArray()));
            }

            DetectFlip(NbMat(cache, "lime"));
            sunRT = SunMap(casters);
            // 太阳深度图盖 350 米见方，一格约 4 厘米 → PCF 半径放到 8 厘米（宗祠自己那次是 4 厘米）
            var sv = Shader.GetGlobalVector("_BK_Sun"); sv.z = .08f; Shader.SetGlobalVector("_BK_Sun", sv);

            var jobs = new List<(string png, GameObject go, Texture det)>(); int btTris = 0;
            foreach (var z in zones)
            {
                var P = z.mesh.vertices; var N = z.mesh.normals; float d = 1e9f;
                foreach (var v in P) foreach (var e in eyes) d = Mathf.Min(d, (v - e).sqrMagnitude);
                d = Mathf.Sqrt(d);
                // 贴图密度按离最近站位的距离（约头显 2 像素一格）；地面粗一点；上限 12 厘米，免得窄的垂脊小于一格
                float tx = z.name[0] == 'g' ? Mathf.Clamp(.0035f * d, .06f, .40f) : Mathf.Clamp(.0035f * d, .02f, .12f);
                var subs = Enumerable.Range(0, z.mesh.subMeshCount).ToList();
                var png = BakeTex("faces_nb_" + z.name, z.mesh, z.mats, subs, subs, tx, P, N, z.mesh.bounds, out var rm, out var det);
                if (rm == null) continue;
                // 砖/瓦细节 76 米外已经看不出（按像素足迹淡掉）→ 远的块不带细节通道、不开细节
                if (det && d >= 76f) { rm.normals = null; rm.colors = null; rm.uv3 = null; det = null; }
                var go = Spawn("bt_nb_" + z.name, rm, temple, null); jobs.Add((png, go, det)); btTris += (int)(rm.GetIndexCount(0) / 3);
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "DSC_NB zone {0} d={1:0}m tx={2:0.0}cm det={3}", z.name, d, tx * 100f, det ? 1 : 0));
            }
            sunRT.Release(); sunRT = null;
            foreach (var g in temp) UnityEngine.Object.DestroyImmediate(g);
            temp.Clear();

            // 贴图导入与运行时材质：同 Bake()
            AssetDatabase.Refresh();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var j in jobs)
                {
                    var ti = (TextureImporter)AssetImporter.GetAtPath(j.png);
                    ti.sRGBTexture = false; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 2;
                    ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false; ti.npotScale = TextureImporterNPOTScale.None;
                    ti.maxTextureSize = 4096; ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
                    ti.SaveAndReimport();
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
            foreach (var j in jobs)
            {
                var m = new Material(rtSh) { name = j.go.name }; m.SetTexture("_BakeTex", AssetDatabase.LoadAssetAtPath<Texture2D>(j.png)); m.SetTexture("_DSC_Noise", noise); m.SetFloat("_Cull", 2f);
                if (j.det) { m.EnableKeyword("_BK_DET"); m.SetTexture("_DSC_Detail", j.det); }
                AssetDatabase.CreateAsset(m, NbDir + "/" + j.go.name + ".mat"); j.go.GetComponent<MeshRenderer>().sharedMaterial = m;
            }

            // 墨线：120 米内直接用宗祠的墨线材质；120–168 米分三档变淡（与面的淡化对齐）；再远不画。瓦垄线 120 米外本来就细到看不见，不画
            var inkM = NbInkPair("ink"); var tileM = NbInkPair("ink_tile_top");
            float[] bandR = { 136f, 152f, NbRFadeEnd }, bandA = { .88f, .5f, .12f }; var bandM = new Material[3][];
            for (int b = 0; b < 3; b++)
            {
                bandM[b] = new Material[2];
                for (int k = 0; k < 2; k++)
                {
                    var m = new Material(inkM[k]) { name = "ink_nb_f" + b + "_" + k }; var ic = m.GetVector("_IC"); ic.w *= bandA[b]; m.SetVector("_IC", ic); m.renderQueue = inkM[k].renderQueue;
                    AssetDatabase.CreateAsset(m, NbDir + "/" + m.name + ".mat"); bandM[b][k] = m;
                }
            }
            int nInk = 0, nTile = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var P = pass == 0 ? nb.ink : nb.tile; var groups = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
                for (int s = 0; s < P.Count / 2; s++)
                {
                    var mid = (P[2 * s] + P[2 * s + 1]) * .5f; float r = NbR(mid, C); string k;
                    if (r < 70f) k = "a" + NbSector(mid, C, 4);
                    else if (r < NbRFade) k = "b" + NbSector(mid, C, 8);
                    else if (pass == 1 || r >= NbRFadeEnd) continue;
                    else k = "f" + (r < bandR[0] ? 0 : r < bandR[1] ? 1 : 2);
                    if (!groups.TryGetValue(k, out var L)) groups[k] = L = new List<int>(); L.Add(s);
                }
                foreach (var g in groups)
                {
                    var mats = pass == 1 ? tileM : g.Key[0] == 'f' ? bandM[g.Key[1] - '0'] : inkM;
                    NbLines(temple, (pass == 0 ? "lines_nb_ink_" : "lines_nb_tile_") + g.Key, P, g.Value, mats);
                    if (pass == 0) nInk += g.Value.Count; else nTile += g.Value.Count;
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("DSC_NB_DONE " + (DateTime.Now - t0).TotalSeconds.ToString("0") + "s houses=" + nb.houses + " walls=" + nb.walls + " trees=" + nb.trees + " btObjs=" + jobs.Count + " btTris=" + btTris + " leafObjs=" + leaves.Count + " leafTris=" + leafTris
                + " inkSegs=" + nInk + " tileSegs=" + nTile + " tex=" + nTex + " px=" + texPx + " texMB(ASTC6x6≈)=" + (texPx * 3.56 / 8 / 1048576 * 1.33).ToString("0.0") + " templeCasters=" + nTemple);
        }
        finally
        {
            Out = out0; bakeSh = sh0; FrontOnly = fo0; bakeMat.Clear();
            if (sunRT != null) sunRT.Release();
            foreach (var g in temp) if (g) UnityEngine.Object.DestroyImmediate(g);
        }
    }
}
