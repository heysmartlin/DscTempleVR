// 站位可见面预计算：5 个 MR 站位各取一个站立范围（半径 R、眼高 HS），把这个范围里任何角度都看不见的面和墨线去掉，
// 每站生成一套只含可见面的网格（PVS/S1..S5，默认不激活）。头在范围内用这一套，出了范围 TempleVR 自动切回整套。
// 画面不变：去掉的只是被挡住的面。墨线顺带改成 4 顶点带索引（原来每段 6 顶点）。
// 取样：站立范围里按 GA×GH 的格子布眼位（任何一点离最近的眼位不超过 EPS），每个眼位渲 6 个方向；
// 遮挡物的轮廓按"眼睛挪 EPS 能露出多少"往里缩（VisId pass 2/3），再用保守光栅化登记碰到像素的每一个面和墨线（pass 4/5）。
// 正式着色器里面都带 Offset 1.5, 2（同网页）：斜着看的面被往后推，紧贴其后的面会露出来，遮挡深度按推过的算。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.XR.PXR;

public static class TempleVis
{
    const string Root = "Assets/Temple", ScenePath = Root + "/Scenes/Temple.unity", Out = Root + "/Vis";
    const int W = 2048, H = 2048;
    const float FOV = 110f;                                      // 每个方向的张角（6 个方向互相重叠 10°，轮廓内缩不会被画幅边缘截断）
    const float R = .7f, Y0 = 1.0f, Y1 = 1.85f;                  // 站立范围：半径、眼高下限 / 上限（离站位地面）
    static float EPS = .07f, GA = .09f, GH = .09f;               // 眼位容差；眼位格子的水平间距 / 层距
    static float LeafNear { get { return 2f + EPS + .01f; } }    // 树叶 2 米内镂空（Baked.shader），不算遮挡
    static float YTop { get { return Y0 + Mathf.Ceil((Y1 - Y0) / GH) * GH; } }
    const float FHead = 587f, FHeadLo = 520f;                    // 头显每弧度像素数（1504 像素 / 约 104°）；登记时按偏小的算（面被推得更远 = 多留）

    class Src { public MeshRenderer r; public Mesh mesh; public bool bt; public int[][] idx; public int[] subT0; public bool[] leaf; public Mesh idOpaque, idLeaf; public Bounds b; }
    class LSrc { public MeshRenderer r; public Mesh mesh, idMesh; public int s0, sn; public Bounds b; }

    static readonly List<Src> srcs = new List<Src>(); static readonly List<LSrc> lsrcs = new List<LSrc>();
    static Vector3[] triP; static bool[] triLeaf, triBt; static Vector3[] segA, segB;
    static Material matBT, matOff, matLeaf; static RenderTexture rtId, rtD, rtD2, rtT, rtM; static Texture2D texId, texD;
    static ComputeBuffer markBuf; static uint[] markCpu; static List<GameObject>[] pvLines;
    static readonly Color32[] buf = new Color32[W * H]; static readonly float[] dep = new float[W * H];
    static Matrix4x4 VP, gpuVP; static Plane[] planes; static bool[] cIn, lIn; static bool flipY; static Vector3 eyeNow;

    static Mesh IdMesh(List<Vector3> v, List<Color32> c)
    {
        if (v.Count == 0) return null;
        var m = new Mesh { indexFormat = IndexFormat.UInt32 }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(Enumerable.Range(0, v.Count).ToArray(), 0); return m;
    }

    static void Load()
    {
        var tp = new List<Vector3>(); var tl = new List<bool>(); var tbt = new List<bool>(); var sa = new List<Vector3>(); var sb = new List<Vector3>();
        foreach (var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>().OrderBy(x => x.name, StringComparer.Ordinal))
        {
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            var mesh = mf.sharedMesh; var M = r.localToWorldMatrix;
            if (r.name.StartsWith("lines_"))
            {
                var P = mesh.vertices; var uv = new List<Vector3>(); mesh.GetUVs(0, uv);
                var ls = new LSrc { r = r, mesh = mesh, s0 = sa.Count, b = r.bounds };
                for (int i = 0; i + 5 < P.Length; i += 6) { sa.Add(M.MultiplyPoint3x4(P[i])); sb.Add(M.MultiplyPoint3x4(uv[i])); }
                ls.sn = sa.Count - ls.s0; lsrcs.Add(ls);
            }
            else if (r.name.StartsWith("bt_") || r.name.StartsWith("bv_"))
            {
                var P = mesh.vertices; var mats = r.sharedMaterials; int ns = mesh.subMeshCount;
                var s = new Src { r = r, mesh = mesh, bt = r.name.StartsWith("bt_"), b = r.bounds, idx = new int[ns][], subT0 = new int[ns], leaf = new bool[ns] };
                var vo = new List<Vector3>(); var co = new List<Color32>(); var vl = new List<Vector3>(); var cl = new List<Color32>();
                for (int sub = 0; sub < ns; sub++)
                {
                    var idx = mesh.GetTriangles(sub); s.idx[sub] = idx; s.subT0[sub] = tl.Count;
                    bool leaf = !s.bt && sub < mats.Length && mats[sub] && mats[sub].name == "bv_leaf"; s.leaf[sub] = leaf;
                    for (int k = 0; k + 2 < idx.Length; k += 3)
                    {
                        int id = tl.Count + 1; var col = new Color32((byte)(id & 255), (byte)((id >> 8) & 255), (byte)((id >> 16) & 255), 255);
                        for (int j = 0; j < 3; j++) { var p = M.MultiplyPoint3x4(P[idx[k + j]]); tp.Add(p); if (leaf) { vl.Add(p); cl.Add(col); } else { vo.Add(p); co.Add(col); } }
                        tl.Add(leaf); tbt.Add(s.bt);
                    }
                }
                s.idOpaque = IdMesh(vo, co); s.idLeaf = IdMesh(vl, cl); srcs.Add(s);
            }
        }
        triP = tp.ToArray(); triLeaf = tl.ToArray(); triBt = tbt.ToArray(); segA = sa.ToArray(); segB = sb.ToArray();
        // 墨线登记用：每段一个四边形（顶点着色器里按屏幕像素撑开），编号接在面后面
        foreach (var ls in lsrcs)
        {
            if (ls.sn == 0) continue; int n = ls.sn;
            var v = new Vector3[n * 4]; var b = new Vector3[n * 4]; var q = new Vector2[n * 4]; var c = new Color32[n * 4]; var ix = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int id = triLeaf.Length + 1 + ls.s0 + i; var col = new Color32((byte)(id & 255), (byte)((id >> 8) & 255), (byte)((id >> 16) & 255), 255);
                for (int j = 0; j < 4; j++) { v[i * 4 + j] = segA[ls.s0 + i]; b[i * 4 + j] = segB[ls.s0 + i]; q[i * 4 + j] = QV[j]; c[i * 4 + j] = col; }
                ix[i * 6] = i * 4; ix[i * 6 + 1] = i * 4 + 1; ix[i * 6 + 2] = i * 4 + 2; ix[i * 6 + 3] = i * 4; ix[i * 6 + 4] = i * 4 + 2; ix[i * 6 + 5] = i * 4 + 3;
            }
            var m = new Mesh { indexFormat = IndexFormat.UInt32 }; m.vertices = v; m.SetUVs(0, b); m.SetUVs(1, q); m.colors32 = c; m.SetIndices(ix, MeshTopology.Triangles, 0); ls.idMesh = m;
        }
        cIn = new bool[srcs.Count]; lIn = new bool[lsrcs.Count];
    }

    static void Draw(RenderTexture rt, int pass, Color clear)
    {
        var cmd = new CommandBuffer();
        cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(true, true, clear); cmd.SetGlobalMatrix("_StatVP", gpuVP); cmd.SetGlobalVector("_StatEye", eyeNow);
        for (int i = 0; i < srcs.Count; i++)
        {
            if (!cIn[i]) continue; var s = srcs[i];
            if (s.idOpaque) cmd.DrawMesh(s.idOpaque, Matrix4x4.identity, s.bt ? matBT : matOff, 0, pass);
            if (s.idLeaf) cmd.DrawMesh(s.idLeaf, Matrix4x4.identity, matLeaf, 0, pass);
        }
        Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
    }

    static void SetVP(Vector3 eye, Quaternion rot, float fov, float aspect, float fHead)
    {
        eyeNow = eye;
        float off = 1.5f * (H * .5f / Mathf.Tan(fov * .5f * Mathf.Deg2Rad)) / fHead; matBT.SetFloat("_OffF", off); matOff.SetFloat("_OffF", off); matLeaf.SetFloat("_OffF", off);
        var P = Matrix4x4.Perspective(fov, aspect, .05f, 400f);
        var V = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, rot, Vector3.one).inverse;
        VP = P * V; gpuVP = GL.GetGPUProjectionMatrix(P, false) * V; planes = GeometryUtility.CalculateFrustumPlanes(VP);
        for (int i = 0; i < srcs.Count; i++) cIn[i] = GeometryUtility.TestPlanesAABB(planes, srcs[i].b);
        for (int i = 0; i < lsrcs.Count; i++) lIn[i] = GeometryUtility.TestPlanesAABB(planes, lsrcs[i].b);
    }

    // 登记一幅：深度 → 轮廓内缩（横 / 竖两遍）→ 保守光栅化登记面和墨线。全在显卡上，不读回。
    static void ViewMark(Vector3 eye, Quaternion rot)
    {
        SetVP(eye, rot, FOV, 1f, FHeadLo);
        var cmd = new CommandBuffer();
        cmd.SetGlobalMatrix("_StatVP", gpuVP); cmd.SetGlobalVector("_StatEye", eyeNow);
        cmd.SetGlobalFloat("_VisEps", EPS); cmd.SetGlobalFloat("_VisF", W * .5f / Mathf.Tan(FOV * .5f * Mathf.Deg2Rad)); cmd.SetGlobalFloat("_VisHalf", W * .5f);
        cmd.SetRenderTarget(rtD2); cmd.ClearRenderTarget(true, true, new Color(1e9f, 1e9f, 0, 0));
        for (int i = 0; i < srcs.Count; i++)
        {
            if (!cIn[i]) continue; var s = srcs[i];
            if (s.idOpaque) cmd.DrawMesh(s.idOpaque, Matrix4x4.identity, s.bt ? matBT : matOff, 0, 1);
            if (s.idLeaf) cmd.DrawMesh(s.idLeaf, Matrix4x4.identity, matLeaf, 0, 1);
        }
        cmd.SetGlobalTexture("_VisD0", rtD2);
        cmd.SetGlobalTexture("_VisSrc", rtD2); cmd.SetRenderTarget(rtT); cmd.DrawProcedural(Matrix4x4.identity, matOff, 2, MeshTopology.Triangles, 3);
        cmd.SetGlobalTexture("_VisSrc", rtT); cmd.SetRenderTarget(rtM); cmd.DrawProcedural(Matrix4x4.identity, matOff, 3, MeshTopology.Triangles, 3);
        cmd.SetGlobalTexture("_VisSrc", rtD2); cmd.SetGlobalTexture("_VisDMax", rtM);
        cmd.SetRenderTarget(rtT); cmd.SetRandomWriteTarget(1, markBuf);
        for (int i = 0; i < srcs.Count; i++)
        {
            if (!cIn[i]) continue; var s = srcs[i];
            if (s.idOpaque) cmd.DrawMesh(s.idOpaque, Matrix4x4.identity, matOff, 0, 4);
            if (s.idLeaf) cmd.DrawMesh(s.idLeaf, Matrix4x4.identity, matOff, 0, 4);
        }
        for (int i = 0; i < lsrcs.Count; i++) if (lIn[i] && lsrcs[i].idMesh) cmd.DrawMesh(lsrcs[i].idMesh, Matrix4x4.identity, matOff, 0, 5);
        cmd.ClearRandomWriteTargets();
        Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
    }

    // 精确的一幅（验证 / 标定用）：编号图 + 深度图读回
    static void View(Vector3 eye, Quaternion rot, float fov, float aspect)
    {
        SetVP(eye, rot, fov, aspect, FHead);
        var old = RenderTexture.active;
        Draw(rtId, 0, Color.clear); RenderTexture.active = rtId; texId.ReadPixels(new Rect(0, 0, W, H), 0, 0, false); texId.GetRawTextureData<Color32>().CopyTo(buf);
        Draw(rtD, 1, new Color(1e9f, 0, 0, 0)); RenderTexture.active = rtD; texD.ReadPixels(new Rect(0, 0, W, H), 0, 0, false); texD.GetRawTextureData<float>().CopyTo(dep);
        RenderTexture.active = old;
    }

    static int Pix(Vector3 p, out float w)
    {
        float x = VP.m00 * p.x + VP.m01 * p.y + VP.m02 * p.z + VP.m03, y = VP.m10 * p.x + VP.m11 * p.y + VP.m12 * p.z + VP.m13;
        w = VP.m30 * p.x + VP.m31 * p.y + VP.m32 * p.z + VP.m33;
        if (w < .05f) return -1; x /= w; y /= w; if (x <= -1 || x >= 1 || y <= -1 || y >= 1) return -1;
        int px = Mathf.Min(W - 1, (int)((x * .5f + .5f) * W)), py = Mathf.Min(H - 1, (int)((y * .5f + .5f) * H)); if (flipY) py = H - 1 - py;
        return py * W + px;
    }
    // 墨线取样点：周围 ±4 像素（线宽 + 抖动）里只要有一处没被挡就算看得见
    static bool PtVis(Vector3 p)
    {
        int i = Pix(p, out float w); if (i < 0) return false;
        float lim = (w - .03f) / 1.01f; if (dep[i] >= lim) return true;
        int px = i % W, py = i / W, x0 = Mathf.Max(0, px - 4), x1 = Mathf.Min(W - 1, px + 4), y0 = Mathf.Max(0, py - 4), y1 = Mathf.Min(H - 1, py + 4);
        for (int yy = y0; yy <= y1; yy++) for (int xx = x0; xx <= x1; xx++) if (dep[yy * W + xx] >= lim) return true;
        return false;
    }
    static int Id(Color32 c) { return c.a == 0 ? 0 : (c.r | (c.g << 8) | (c.b << 16)); }

    // 返回：这一幅里还没登记过的可见面占了多少像素（验证用）
    static long Mark(bool[] triVis, bool[] segVis, out long covered, out int segNew)
    {
        long miss = 0; covered = 0; segNew = 0;
        for (int i = 0; i < buf.Length; i++) { int a = Id(buf[i]); if (a > 0) { covered++; if (!triVis[a - 1]) miss++; } }
        for (int i = 0; i < buf.Length; i++) { int a = Id(buf[i]); if (a > 0) triVis[a - 1] = true; }
        for (int li = 0; li < lsrcs.Count; li++)
        {
            var ls = lsrcs[li]; if (!lIn[li]) continue;
            for (int s = ls.s0; s < ls.s0 + ls.sn; s++)
            {
                if (segVis[s]) continue; var a = segA[s]; var d = segB[s] - a; int n = Mathf.Clamp(Mathf.CeilToInt(d.magnitude / .15f) + 1, 4, 64);
                for (int k = 0; k < n; k++) if (PtVis(a + d * (-.15f + 1.3f * k / (n - 1)))) { segVis[s] = true; segNew++; break; }
            }
        }
        return miss;
    }

    static float DistSeg(Vector3 p, Vector3 a, Vector3 b) { var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude); return Vector3.Distance(p, a + ab * t); }

    internal static Mesh Subset(Mesh src, List<List<int>> subs)
    {
        int vc = src.vertexCount; var map = new int[vc]; for (int i = 0; i < vc; i++) map[i] = -1;
        var used = new List<int>(); int total = 0;
        foreach (var s in subs) { foreach (int i in s) if (map[i] < 0) { map[i] = used.Count; used.Add(i); } total += s.Count; }
        var wa = Mesh.AllocateWritableMeshData(1); var o = wa[0];
        o.SetVertexBufferParams(used.Count, src.GetVertexAttributes());
        using (var ra = Mesh.AcquireReadOnlyMeshData(src))
        {
            var d = ra[0];
            for (int st = 0; st < d.vertexBufferCount; st++)
            {
                int stride = src.GetVertexBufferStride(st); if (stride == 0) continue;
                var a = d.GetVertexData<byte>(st); var b = o.GetVertexData<byte>(st);
                if (b.Length != used.Count * stride) throw new Exception("vertex stride mismatch " + src.name);
                for (int v = 0; v < used.Count; v++) NativeArray<byte>.Copy(a, used[v] * stride, b, v * stride, stride);
            }
        }
        bool u16 = used.Count < 65536;
        o.SetIndexBufferParams(total, u16 ? IndexFormat.UInt16 : IndexFormat.UInt32);
        int w = 0;
        if (u16) { var ib = o.GetIndexData<ushort>(); foreach (var s in subs) foreach (int i in s) ib[w++] = (ushort)map[i]; }
        else { var ib = o.GetIndexData<uint>(); foreach (var s in subs) foreach (int i in s) ib[w++] = (uint)map[i]; }
        o.subMeshCount = subs.Count; int start = 0;
        for (int i = 0; i < subs.Count; i++) { o.SetSubMesh(i, new SubMeshDescriptor(start, subs[i].Count, MeshTopology.Triangles)); start += subs[i].Count; }
        var m = new Mesh(); Mesh.ApplyAndDisposeWritableMeshData(wa, m); m.RecalculateBounds(); return m;
    }

    static MeshRenderer Spawn(string name, Mesh m, Transform parent, Material[] mats, int layer)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.layer = layer;
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats;
        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return mr;
    }

    static readonly Vector2[] QV = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 1) };

    // cnt：贴图面 / 实心植被格栅 / 叶片 / 墨线段；inView：正前方视锥里要画的三角形（线段 ×2 面 ×2 遍）
    static GameObject BuildStation(int k, Transform root, bool[] triVis, bool[] segVis, Plane[] facing, long[] cnt, out long inView, out int nObj)
    {
        var sk = new GameObject("S" + (k + 1)); sk.transform.SetParent(root, false);
        string path = Out + "/pvs_S" + (k + 1) + ".asset"; bool first = true; inView = 0; nObj = 0; pvLines[k] = new List<GameObject>();
        foreach (var s in srcs)
        {
            var subs = new List<List<int>>(); var mats = new List<Material>(); var sm = s.r.sharedMaterials; long t = 0;
            for (int sub = 0; sub < s.idx.Length; sub++)
            {
                var idx = s.idx[sub]; var keep = new List<int>();
                for (int q = 0; q * 3 + 2 < idx.Length; q++) if (triVis[s.subT0[sub] + q]) { keep.Add(idx[q * 3]); keep.Add(idx[q * 3 + 1]); keep.Add(idx[q * 3 + 2]); }
                if (keep.Count == 0) continue;
                subs.Add(keep); mats.Add(sm[Mathf.Min(sub, sm.Length - 1)]); cnt[s.bt ? 0 : (s.leaf[sub] ? 2 : 1)] += keep.Count / 3; t += keep.Count / 3;
            }
            if (subs.Count == 0) continue;
            var m = Subset(s.mesh, subs); m.name = "pv" + (k + 1) + "_" + s.r.name;
            if (first) { AssetDatabase.CreateAsset(m, path); first = false; } else AssetDatabase.AddObjectToAsset(m, path);
            var mr = Spawn(m.name, m, sk.transform, mats.ToArray(), s.r.gameObject.layer); nObj++;
            if (GeometryUtility.TestPlanesAABB(facing, mr.bounds)) inView += t;
        }
        foreach (var ls in lsrcs)
        {
            var keep = new List<int>(); for (int q = 0; q < ls.sn; q++) if (segVis[ls.s0 + q]) keep.Add(q);
            if (keep.Count == 0) continue;
            var P = ls.mesh.vertices; var ub = new List<Vector3>(); ls.mesh.GetUVs(0, ub); var uq = new List<Vector3>(); ls.mesh.GetUVs(1, uq);
            int n = keep.Count; var pos = new Vector3[n * 4]; var b2 = new Vector3[n * 4]; var q2 = new Vector3[n * 4]; var ix = new int[n * 6];
            var bb = new Bounds(P[keep[0] * 6], Vector3.zero);
            for (int i = 0; i < n; i++)
            {
                int o = keep[i] * 6; bb.Encapsulate(P[o]); bb.Encapsulate(ub[o]);
                for (int j = 0; j < 4; j++) { pos[i * 4 + j] = P[o]; b2[i * 4 + j] = ub[o]; q2[i * 4 + j] = new Vector3(QV[j].x, QV[j].y, uq[o].z); }
                ix[i * 6] = i * 4; ix[i * 6 + 1] = i * 4 + 1; ix[i * 6 + 2] = i * 4 + 2; ix[i * 6 + 3] = i * 4; ix[i * 6 + 4] = i * 4 + 2; ix[i * 6 + 5] = i * 4 + 3;
            }
            var m = new Mesh { name = "pv" + (k + 1) + "_" + ls.r.name, indexFormat = n * 4 > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = pos; m.SetUVs(0, b2); m.SetUVs(1, q2); m.SetIndices(ix, MeshTopology.Triangles, 0);
            bb.Expand(2f); m.bounds = bb;
            if (first) { AssetDatabase.CreateAsset(m, path); first = false; } else AssetDatabase.AddObjectToAsset(m, path);
            var mr = Spawn(m.name, m, sk.transform, ls.r.sharedMaterials, ls.r.gameObject.layer); nObj++; cnt[3] += n; pvLines[k].Add(mr.gameObject);
            if (GeometryUtility.TestPlanesAABB(facing, mr.bounds)) inView += n * 4;
        }
        sk.SetActive(false);
        return sk;
    }

    static float Arg(string name, float def)
    {
        var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? float.Parse(a[i + 1], System.Globalization.CultureInfo.InvariantCulture) : def;
    }

    public static void Build()
    {
        EPS = Arg("-eps", EPS); GA = Arg("-ga", GA); GH = Arg("-gh", GH);
        AssetDatabase.Refresh();
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var vr = UnityEngine.Object.FindObjectOfType<TempleVR>();
        var oldRoot = GameObject.Find("PVS"); if (oldRoot) UnityEngine.Object.DestroyImmediate(oldRoot);
        foreach (var t in Resources.FindObjectsOfTypeAll<Transform>()) if (t && t.name == "PVS" && t.gameObject.scene == scene) UnityEngine.Object.DestroyImmediate(t.gameObject);
        if (AssetDatabase.IsValidFolder(Out)) AssetDatabase.DeleteAsset(Out);
        AssetDatabase.CreateFolder(Root, "Vis");
        Load();
        var sh = Shader.Find("Hidden/DSC/VisId"); if (!sh) throw new Exception("VisId shader missing");
        matBT = new Material(sh); matBT.SetFloat("_Cull", 2f); matOff = new Material(sh); matOff.SetFloat("_Cull", 0f);
        matLeaf = new Material(sh); matLeaf.SetFloat("_Cull", 0f); matLeaf.SetFloat("_Near", LeafNear);
        rtId = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point }; rtId.Create();
        rtD = new RenderTexture(W, H, 24, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point }; rtD.Create();
        rtD2 = new RenderTexture(W, H, 24, RenderTextureFormat.RGFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point }; rtD2.Create();
        rtT = new RenderTexture(W, H, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point }; rtT.Create();
        rtM = new RenderTexture(W, H, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point }; rtM.Create();
        texId = new Texture2D(W, H, TextureFormat.RGBA32, false, true); texD = new Texture2D(W, H, TextureFormat.RFloat, false, true);
        int nT = triLeaf.Length, nS = segA.Length; var sb = new StringBuilder();
        markBuf = new ComputeBuffer(nT + nS + 1, 4); markCpu = new uint[nT + nS + 1]; var zero = new uint[nT + nS + 1];
        int nSt = vr.stationPos.Length; pvLines = new List<GameObject>[nSt];
        long allBT = 0, allSolid = 0, allLeaf = 0;
        foreach (var s in srcs) for (int sub = 0; sub < s.idx.Length; sub++) { long t = s.idx[sub].Length / 3; if (s.bt) allBT += t; else if (s.leaf[sub]) allLeaf += t; else allSolid += t; }
        sb.AppendLine("整套：贴图面 " + allBT + "  实心植被格栅 " + allSolid + "  叶片 " + allLeaf + "  墨线段 " + nS + "；对象 " + (srcs.Count + lsrcs.Count));
        sbyte[] latIns = null;

        // 标定：读回图像的上下方向 + 背面剔除方向（按贴图面绕向）
        var eye0 = vr.stationPos[0] + Vector3.up * 1.6f; var rot0 = Quaternion.Euler(0, vr.stationFace[0], 0); View(eye0, rot0, FOV, 1f);
        int mF = 0, mT = 0, fb = 0, nbt = 0;
        for (int i = 0; i < buf.Length; i += 97)
        {
            int id = Id(buf[i]); if (id == 0) continue; int t = id - 1; if (triLeaf[t]) continue;
            var p0 = triP[t * 3]; var p1 = triP[t * 3 + 1]; var p2 = triP[t * 3 + 2]; var cen = (p0 + p1 + p2) / 3f;
            flipY = false; int a = Pix(cen, out _); if (a >= 0 && Id(buf[a]) == id) mF++;
            flipY = true; int b = Pix(cen, out _); if (b >= 0 && Id(buf[b]) == id) mT++;
            // 实心植被双面画，绕向只按贴图面判断：正面占比低说明这条渲染路径的剔除方向是反的
            if (triBt[t]) { nbt++; if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), eye0 - cen) > 0) fb++; }
        }
        flipY = mT > mF;
        if (nbt > 0 && fb * 2 < nbt) matBT.SetFloat("_Cull", 1f);
        sb.AppendLine("标定：不翻转命中 " + mF + "  翻转命中 " + mT + " → flipY=" + flipY + "；贴图面正面 " + fb + "/" + nbt + " → Cull " + matBT.GetFloat("_Cull"));
        // 自检：同一个眼位，精确编号图里出现的面必须全在登记表里（登记只会多不会少）
        View(eye0, rot0, FOV, 1f); markBuf.SetData(zero); ViewMark(eye0, rot0); markBuf.GetData(markCpu);
        long marked = 0; for (int i = 1; i <= nT; i++) if (markCpu[i] != 0) marked++; long markedS = 0; for (int i = nT + 1; i <= nT + nS; i++) if (markCpu[i] != 0) markedS++;
        var seen = new HashSet<int>(); for (int i = 0; i < buf.Length; i++) { int id = Id(buf[i]); if (id > 0) seen.Add(id); }
        int lost = 0, fb2 = 0, nb2 = 0;
        foreach (int id in seen)
        {
            if (markCpu[id] == 0) lost++; int t = id - 1; if (!triBt[t]) continue;
            var p0 = triP[t * 3]; nb2++; if (Vector3.Dot(Vector3.Cross(triP[t * 3 + 1] - p0, triP[t * 3 + 2] - p0), eye0 - p0) > 0) fb2++;
        }
        float frontSign = fb2 * 2 >= nb2 ? 1f : -1f;
        sb.AppendLine("自检：保守光栅化支持=" + SystemInfo.supportsConservativeRaster + "；一幅精确可见面 " + seen.Count + "，登记面 " + marked + " 线 " + markedS + "，精确有而登记没有 " + lost
            + "；贴图面朝眼 " + fb2 + "/" + nb2 + " → 正面符号 " + frontSign);
        if (lost > seen.Count / 200 + 5 || marked == 0) { File.WriteAllText(Path.GetFullPath("vis.txt"), sb.ToString(), new UTF8Encoding(false)); throw new Exception("登记自检没过：" + sb); }

        // 眼位格子：水平六角排布（间距 GA），竖直每 GH 一层；任何一点离最近眼位 ≤ sqrt(GA²/3 + GH²/4)
        var xz = new List<Vector2>(); float rowH = GA * .8660254f; int nr = Mathf.CeilToInt((R + .03f) / rowH) + 1, nc = Mathf.CeilToInt((R + .03f) / GA) + 1;
        for (int j = -nr; j <= nr; j++) for (int i = -nc; i <= nc; i++) { var p = new Vector2((i + ((j & 1) != 0 ? .5f : 0f)) * GA, j * rowH); if (p.magnitude <= R + .03f) xz.Add(p); }
        var hs = new List<float>(); for (float y = Y0; y <= YTop + 1e-4f; y += GH) hs.Add(y);
        float cover = Mathf.Sqrt(GA * GA / 3f + GH * GH / 4f);
        sb.AppendLine("取样：每站 " + xz.Count + " × " + hs.Count + " 层 = " + (xz.Count * hs.Count) + " 个眼位 × 6 向；最远离眼位 " + cover.ToString("0.000") + " m，容差 EPS " + EPS.ToString("0.000") + " m；眼高 " + Y0 + "–" + YTop.ToString("0.00"));
        var rots = new[] { Quaternion.LookRotation(Vector3.forward), Quaternion.LookRotation(Vector3.back), Quaternion.LookRotation(Vector3.left), Quaternion.LookRotation(Vector3.right),
                           Quaternion.LookRotation(Vector3.up, Vector3.forward), Quaternion.LookRotation(Vector3.down, Vector3.forward) };
        var temple = srcs[0].r.transform.parent;
        var root = new GameObject("PVS"); root.transform.SetParent(temple, false);
        var roots = new GameObject[nSt]; var rnd = new System.Random(20261114);
        for (int k = 0; k < nSt; k++)
        {
            var t0 = DateTime.Now; var c = vr.stationPos[k]; var triVis = new bool[nT]; var segVis = new bool[nS];
            markBuf.SetData(zero); int ne = 0;
            foreach (float h in hs) foreach (var o in xz)
            {
                foreach (var q in rots) ViewMark(c + new Vector3(o.x, h, o.y), q);
                if (++ne % 16 == 0) markBuf.GetData(markCpu);            // 等显卡跟上，别把命令越攒越多
                if (ne % 500 == 0) Debug.Log("DSC_VIS S" + (k + 1) + " eye " + ne + "/" + (xz.Count * hs.Count) + " " + (DateTime.Now - t0).TotalSeconds.ToString("0") + "s");
            }
            markBuf.GetData(markCpu);
            for (int t = 0; t < nT; t++) triVis[t] = markCpu[t + 1] != 0; for (int s2 = 0; s2 < nS; s2++) segVis[s2] = markCpu[nT + 1 + s2] != 0;
            // 贴图面只画正面：站立范围里任何眼位都只看得到背面的，去掉
            Vector3 mid = c + Vector3.up * (Y0 + YTop) * .5f; float hh = (YTop - Y0) * .5f + EPS, rc = R + .03f + EPS; int nBack = 0;
            for (int t = 0; t < nT; t++)
            {
                if (!triBt[t] || !triVis[t]) continue; var p0 = triP[t * 3]; var n = Vector3.Cross(triP[t * 3 + 1] - p0, triP[t * 3 + 2] - p0) * frontSign; float m = n.magnitude; if (m < 1e-12f) continue; n /= m;
                if (Vector3.Dot(n, mid - p0) + Mathf.Sqrt(n.x * n.x + n.z * n.z) * rc + Mathf.Abs(n.y) * hh < -.005f) { triVis[t] = false; nBack++; }
            }
            // 花格侧壁（双面画）：木格是实心的，里侧永远被自己的正面 / 对面的侧壁挡住；整个站立范围都在里侧的去掉
            int nLat = 0;
            if (latIns != null) for (int t = 0; t < nT; t++)
            {
                if (latIns[t] == 0 || !triVis[t]) continue; var p0 = triP[t * 3]; var n = Vector3.Cross(triP[t * 3 + 1] - p0, triP[t * 3 + 2] - p0); float m = n.magnitude; if (m < 1e-12f) continue; n *= -latIns[t] / m;
                if (Vector3.Dot(n, mid - p0) + Mathf.Sqrt(n.x * n.x + n.z * n.z) * rc + Mathf.Abs(n.y) * hh < -.005f) { triVis[t] = false; nLat++; }
            }
            // 近处树叶镂空、互相不遮挡：站立范围 2 米多以内的叶片全留
            Vector3 A = c + Vector3.up * Y0, B = c + Vector3.up * YTop; int nearLeaf = 0; float lim = LeafNear + R + .1f;
            for (int t = 0; t < nT; t++)
            {
                if (!triLeaf[t] || triVis[t]) continue; var p0 = triP[t * 3]; var p1 = triP[t * 3 + 1]; var p2 = triP[t * 3 + 2];
                if (DistSeg(p0, A, B) < lim || DistSeg(p1, A, B) < lim || DistSeg(p2, A, B) < lim || DistSeg((p0 + p1 + p2) / 3f, A, B) < lim) { triVis[t] = true; nearLeaf++; }
            }
            double tMark = (DateTime.Now - t0).TotalSeconds;
            // 验证：范围内随机取 40 个眼位（不在格子上），精确渲染，看还有多少像素落在没登记的面上、多少线段没登记（查到的一并补进去）
            long miss = 0, cov = 0; int segMiss = 0;
            for (int v = 0; v < 40; v++)
            {
                float rr = (R - .05f) * Mathf.Sqrt((float)rnd.NextDouble()), an = (float)(rnd.NextDouble() * 2 * Math.PI), hv = Mathf.Lerp(Y0, Y1, (float)rnd.NextDouble());
                foreach (var q in rots) { View(c + new Vector3(Mathf.Cos(an) * rr, hv, Mathf.Sin(an) * rr), q, 90f, 1f); miss += Mark(triVis, segVis, out long cv, out int sn); cov += cv; segMiss += sn; }
            }
            // 正前方视锥（对比上一轮头显测试的眼位）
            var Pf = Matrix4x4.Perspective(104f, 1.1f, .05f, 400f);
            var Vf = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(c + Vector3.up * 1.6f, Quaternion.Euler(0, vr.stationFace[k], 0), Vector3.one).inverse;
            var facing = GeometryUtility.CalculateFrustumPlanes(Pf * Vf);
            long fullView = 0;
            foreach (var s in srcs) if (GeometryUtility.TestPlanesAABB(facing, s.b)) foreach (var ix in s.idx) fullView += ix.Length / 3;
            foreach (var ls in lsrcs) if (GeometryUtility.TestPlanesAABB(facing, ls.b)) fullView += ls.sn * 4;
            var cnt = new long[4];
            roots[k] = BuildStation(k, root.transform, triVis, segVis, facing, cnt, out long inView, out int nObj);
            sb.AppendLine("S" + (k + 1) + "：贴图面 " + cnt[0] + "（只见背面去掉 " + nBack + "）  实心植被格栅 " + cnt[1] + (latIns != null ? "（花格侧壁只见里侧去掉 " + nLat + "）" : "") + "  叶片 " + cnt[2] + "（近处全留 " + nearLeaf + "）  墨线段 " + cnt[3] + "；对象 " + nObj
                + "；正前方要画的三角形 " + fullView + " → " + inView + "；验证漏像素 " + miss + "/" + cov + "（" + (cov > 0 ? 1e6 * miss / cov : 0).ToString("0.00") + " ppm）漏线段 " + segMiss
                + "；登记 " + tMark.ToString("0") + "s 共 " + (DateTime.Now - t0).TotalSeconds.ToString("0") + "s");
            Debug.Log("DSC_VIS station " + (k + 1) + " " + (DateTime.Now - t0).TotalSeconds.ToString("0") + "s");
            File.WriteAllText(Path.GetFullPath("vis.txt"), sb.ToString(), new UTF8Encoding(false));
        }
        rtId.Release(); rtD.Release(); rtD2.Release(); rtT.Release(); rtM.Release(); markBuf.Release();

        // 深度预渲染：烘焙后每个像素只查一次贴图，预渲染反而把所有面多画一遍 → 关
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Root + "/Pipeline/Forward.asset");
        var pre = rd.rendererFeatures.FirstOrDefault(f => f && f.name == "DepthPre");
        if (pre) { pre.SetActive(false); EditorUtility.SetDirty(pre); EditorUtility.SetDirty(rd); }
        vr.pvs = roots; vr.pvsR = R - .08f; vr.pvsY0 = Y0; vr.pvsY1 = Y1; EditorUtility.SetDirty(vr);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        sb.AppendLine("已存场景；DepthPre active=" + (pre ? pre.isActive.ToString() : "无"));

        Verify(vr, roots, sb);
        File.WriteAllText(Path.GetFullPath("vis.txt"), sb.ToString(), new UTF8Encoding(false));
        Debug.Log("DSC_VIS_DONE\n" + sb);
    }

    // 用正式着色器各渲一张：整套 vs 本站可见面，逐像素比（不存场景）。每个视角两个数：整套对本站 | 整套对"本站的面 + 整套的线"（后者不为 0 = 缺的是面）
    static void Verify(TempleVR vr, GameObject[] roots, StringBuilder sb)
    {
        const int S = 1504;
        foreach (var m in UnityEngine.Object.FindObjectsOfType<PXR_Manager>()) UnityEngine.Object.DestroyImmediate(m);
        var cam = Camera.main; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.transform.parent.position = Vector3.zero; cam.transform.parent.rotation = Quaternion.identity;
        var style = UnityEngine.Object.FindObjectOfType<TempleStyle>(); style.vr = true; style.dpr = 1f; style.Apply();
        var figs = GameObject.Find("Figures"); if (figs) figs.SetActive(false);
        cam.fieldOfView = 100f; TempleStyle.SetView(100f, S, 20f, 80f, 0f);
        var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
        var tex = new Texture2D(S, S, TextureFormat.RGB24, false);
        string dir = Path.GetFullPath("vis_check"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        byte[] Shot()
        {
            RenderPipeline.SubmitRenderRequest(cam, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            var old = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply(); RenderTexture.active = old;
            return tex.GetRawTextureData<byte>().ToArray();
        }
        void Mode(int k, bool pvs, bool fullLines)
        {
            foreach (var s in srcs) s.r.enabled = !pvs; foreach (var ls in lsrcs) ls.r.enabled = !pvs || fullLines;
            for (int i = 0; i < roots.Length; i++) roots[i].SetActive(pvs && i == k);
            if (pvs && k >= 0) foreach (var g in pvLines[k]) g.SetActive(!fullLines);
        }
        int Diff(byte[] a, byte[] b, out int mx)
        {
            int diff = 0; mx = 0;
            for (int i = 0; i < a.Length; i += 3)
            {
                int d = Mathf.Max(Mathf.Abs(a[i] - b[i]), Mathf.Max(Mathf.Abs(a[i + 1] - b[i + 1]), Mathf.Abs(a[i + 2] - b[i + 2])));
                if (d > 3) diff++; if (d > mx) mx = d;
            }
            return diff;
        }
        var rnd = new System.Random(1114); long tot = 0, totF = 0; int nv = 0;
        for (int k = 0; k < roots.Length; k++)
        {
            var c = vr.stationPos[k]; float f = vr.stationFace[k]; var fw = Quaternion.Euler(0, f, 0);
            var views = new List<(Vector3 p, float yaw, float pitch)> {
                (c + Vector3.up * 1.6f, f, 0), (c + Vector3.up * 1.6f, f + 90, 0), (c + Vector3.up * 1.6f, f + 180, 0), (c + Vector3.up * 1.6f, f + 270, 0),
                (c + Vector3.up * 1.6f, f, -40), (c + Vector3.up * 1.6f, f, 40),
                (c + fw * new Vector3(.4f, 1.05f, .4f), f - 30, 0), (c + fw * new Vector3(-.4f, 1.8f, -.4f), f + 30, -15) };
            for (int v = 0; v < 16; v++)
            {
                float rr = vr.pvsR * Mathf.Sqrt((float)rnd.NextDouble()), an = (float)(rnd.NextDouble() * 2 * Math.PI);
                views.Add((c + new Vector3(Mathf.Cos(an) * rr, Mathf.Lerp(Y0, Y1, (float)rnd.NextDouble()), Mathf.Sin(an) * rr), (float)(rnd.NextDouble() * 360), (float)(rnd.NextDouble() * 70 - 35)));
            }
            var line = new StringBuilder("核对 S" + (k + 1) + " 不同像素（每幅 " + (S * S) + "）：");
            for (int v = 0; v < views.Count; v++)
            {
                cam.transform.position = views[v].p; cam.transform.rotation = Quaternion.Euler(views[v].pitch, views[v].yaw, 0);
                Mode(k, false, false); var a = Shot(); Mode(k, true, true); var b2 = Shot(); Mode(k, true, false); var b = Shot();
                int diff = Diff(a, b, out int mx), diffF = Diff(a, b2, out _); tot += diff; totF += diffF; nv++;
                line.Append(" " + diff + "|" + diffF + (diff > 0 ? "(最大差 " + mx + ")" : ""));
                if (diff > 0)
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, "S" + (k + 1) + "_v" + v + "_pvs.png"), tex.EncodeToPNG());
                    Mode(k, false, false); Shot(); File.WriteAllBytes(Path.Combine(dir, "S" + (k + 1) + "_v" + v + "_full.png"), tex.EncodeToPNG());
                }
            }
            sb.AppendLine(line.ToString());
        }
        sb.AppendLine("核对合计：" + nv + " 幅，不同像素 " + tot + "，其中缺面造成 " + totF);
        Mode(-1, false, false); rt.Release();
    }
}
