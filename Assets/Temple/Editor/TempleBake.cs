// 烘焙水彩：把 faces_* 块里与视点无关的着色（光照 + 自算太阳阴影 + 噪声 + 细节贴图 + 水彩罩染）烘成
//   大面 → 每块一张贴图（展 UV2，双面的另起一份反面 UV），密网格（树叶、灌木、棕榈、花格）→ 每顶点正反两色
// 运行时 DSC/Baked 只查一次贴图/顶点色 + 屏幕颗粒 + 雾；不再用实时阴影
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static partial class TempleBake
{
    const string Root = "Assets/Temple", ScenePath = Root + "/Scenes/Temple.unity";
    static string Out = Root + "/Baked";      // 周边街区（TempleSurround.cs）烘焙时临时改到 BakedNb
    static bool FrontOnly;                    // 周边街区用：每个面只烘绕向朝外的那一面（不做闭合判定的正反两份）
    const int SunN = 8192;
    static readonly HashSet<string> VtxMats = new HashSet<string> { "m_canopy", "m_shrub", "m_palm", "m_grille" };
    static readonly HashSet<string> LeafMats = new HashSet<string> { "m_canopy", "m_shrub", "m_palm" };

    public static void SetupAndBake() { TempleBuild.Setup(); Bake(); }

    static Shader bakeSh; static bool readFlip; static Vector3[] eyes;
    static Dictionary<Material, Material> bakeMat = new Dictionary<Material, Material>();
    static long texPx; static int nTex, nVtx;

    public static void Bake()
    {
        AssetDatabase.Refresh();
        var scene = EditorSceneManager.OpenScene(ScenePath);
        bakeSh = Shader.Find("Hidden/DSC/ArchBake"); var rtSh = Shader.Find("DSC/Baked");
        if (!bakeSh || !rtSh) throw new Exception("bake shaders missing");
        var style = UnityEngine.Object.FindObjectOfType<TempleStyle>(); style.vr = true; style.Apply();
        var vr = UnityEngine.Object.FindObjectOfType<TempleVR>();
        eyes = vr.stationPos.Select(p => p + Vector3.up * 1.6f).ToArray();
        var src = UnityEngine.Object.FindObjectsOfType<MeshRenderer>().Where(r => r.name.StartsWith("faces_")).OrderBy(r => r.name).ToList();
        if (src.Count == 0) throw new Exception("no faces_* — run TempleBuild.Setup first");
        AssetDatabase.DeleteAsset(Out); AssetDatabase.CreateFolder(Root, "Baked");
        Shader.SetGlobalFloat("_BK_Flip", SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
        Shader.SetGlobalFloat("_BK_DetRT", 1f);   // 砖/瓦细节不烘，运行时乘回
        bakeMat.Clear(); texPx = 0; nTex = 0; nVtx = 0;
        DetectFlip(src[0].sharedMaterials[0]);
        var sunRT = SunMap(src);

        var noise = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/noise256.asset");
        var vtxSolid = new Material(rtSh) { name = "bv_solid" }; vtxSolid.EnableKeyword("_BK_VTX"); vtxSolid.SetFloat("_Cull", 0f); vtxSolid.SetTexture("_DSC_Noise", noise);
        var vtxLeaf = new Material(vtxSolid) { name = "bv_leaf" }; vtxLeaf.EnableKeyword("_DSC_LEAF");
        AssetDatabase.CreateAsset(vtxSolid, Out + "/bv_solid.mat"); AssetDatabase.CreateAsset(vtxLeaf, Out + "/bv_leaf.mat");

        var parent = src[0].transform.parent; var texJobs = new List<(string png, GameObject go, Texture det)>();
        var t0 = DateTime.Now;
        foreach (var r in src)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
            var P = mesh.vertices; var N = mesh.normals;
            var texSubs = new List<int>(); var vtxSubs = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++) (VtxMats.Contains(mats[s].name) ? vtxSubs : texSubs).Add(s);
            if (texSubs.Count > 0)
            {
                // 实拍/临摹面板（匾、联、花脊、花格正面…）单独一张更细的贴图：字和墨线按普通墙面的密度烘会糊
                var photoSubs = texSubs.Where(s => mats[s].HasProperty("_PhotoMap") && mats[s].GetVector("_PhotoMap").x > .5f).ToList();
                var plainSubs = texSubs.Where(s => !photoSubs.Contains(s)).ToList();
                foreach (var g in new (List<int> emit, string suffix, float tx)[] { (plainSubs, "", 0f), (photoSubs, "p", PhotoTexel) })
                {
                    if (g.emit.Count == 0) continue;
                    var png = BakeTex(r.name + g.suffix, mesh, mats, texSubs, g.emit, g.tx, P, N, r.bounds, out var rm, out var detTex);
                    if (rm != null)
                    {
                        var go = Spawn("bt_" + r.name.Substring(6) + g.suffix, rm, parent, null); texJobs.Add((png, go, detTex));
                    }
                }
            }
            if (vtxSubs.Count > 0)
            {
                var vm = BakeVtx(r.name, mesh, mats, vtxSubs, P, N, out bool hasSolid, out bool hasLeaf);
                var ms = new List<Material>(); if (hasSolid) ms.Add(vtxSolid); if (hasLeaf) ms.Add(vtxLeaf);
                Spawn("bv_" + r.name.Substring(6), vm, parent, ms.ToArray());
            }
            UnityEngine.Object.DestroyImmediate(r.gameObject);
        }
        sunRT.Release();
        Debug.Log("DSC_BAKE_RENDERED " + (DateTime.Now - t0).TotalSeconds.ToString("0") + "s tex=" + nTex + " px=" + texPx + " vtxMeshes=" + nVtx);

        // 贴图导入：非 sRGB（存的是网页 gamma 色，运行时转线性）、Android ASTC 6×6、三线性 + 各向异性 2
        AssetDatabase.Refresh();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var j in texJobs)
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
        foreach (var j in texJobs)
        {
            var m = new Material(rtSh) { name = j.go.name }; m.SetTexture("_BakeTex", AssetDatabase.LoadAssetAtPath<Texture2D>(j.png)); m.SetTexture("_DSC_Noise", noise); m.SetFloat("_Cull", 2f);
            if (j.det) { m.EnableKeyword("_BK_DET"); m.SetTexture("_DSC_Detail", j.det); }
            AssetDatabase.CreateAsset(m, Out + "/" + j.go.name + ".mat"); j.go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        // 阴影已烘进贴图 → 关实时阴影
        var pipe = GraphicsSettings.renderPipelineAsset as UniversalRenderPipelineAsset;
        var so = new SerializedObject(pipe); var sh = so.FindProperty("m_MainLightShadowsSupported"); if (sh != null) sh.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pipe);
        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>()) l.shadows = LightShadows.None;
        EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Debug.Log("DSC_BAKE_DONE " + (DateTime.Now - t0).TotalSeconds.ToString("0") + "s texMB(ASTC6x6≈)=" + (texPx * 3.56 / 8 / 1048576 * 1.33).ToString("0"));
    }

    static GameObject Spawn(string name, Mesh m, Transform parent, Material[] mats)
    {
        m.name = name; AssetDatabase.CreateAsset(m, Out + "/" + name + ".asset");
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.isStatic = true; go.layer = TempleBuild.FaceLayer;
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>(); if (mats != null) mr.sharedMaterials = mats;
        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return go;
    }

    static Material BM(Material src)
    {
        if (!bakeMat.TryGetValue(src, out var m)) { m = new Material(bakeSh); m.CopyPropertiesFromMaterial(src); bakeMat[src] = m; }
        return m;
    }

    // 回读方向自检：1×4 的 RT 里画 0 号顶点（应在第 0 行）
    static void DetectFlip(Material anyMat)
    {
        var rt = RT(1, 4, RenderTextureFormat.ARGB32);
        var pm = new Mesh { vertices = new[] { Vector3.zero }, normals = new[] { Vector3.up } }; pm.SetIndices(new[] { 0 }, MeshTopology.Points, 0);
        var cmd = new CommandBuffer(); cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.SetGlobalVector("_BK_Pts", new Vector4(1, 4, 1, .05f)); cmd.DrawMesh(pm, Matrix4x4.identity, BM(anyMat), 0, 2);
        Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
        var px = Read(rt, false); rt.Release();
        int row = Array.FindIndex(px, c => c.a > 0);
        if (row < 0) throw new Exception("flip self-test drew nothing");
        readFlip = row != 0;
        Debug.Log("DSC_BAKE_FLIP uvTop=" + SystemInfo.graphicsUVStartsAtTop + " row=" + row + " readFlip=" + readFlip);
    }

    static RenderTexture RT(int w, int h, RenderTextureFormat f)
    {
        var rt = new RenderTexture(w, h, 0, f, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, useMipMap = false };
        rt.Create(); return rt;
    }

    static Color32[] Read(RenderTexture rt, bool unused)
    {
        var old = RenderTexture.active; RenderTexture.active = rt;
        var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true); t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply();
        RenderTexture.active = old; var px = t.GetPixels32(); UnityEngine.Object.DestroyImmediate(t);
        if (readFlip)
        {
            int w = rt.width, h = rt.height; var o = new Color32[px.Length];
            for (int y = 0; y < h; y++) Array.Copy(px, y * w, o, (h - 1 - y) * w, w);
            px = o;
        }
        return px;
    }

    // 太阳正交深度图：覆盖全部块，8192²
    static RenderTexture SunMap(List<MeshRenderer> src)
    {
        var sun = RenderSettings.sun ? RenderSettings.sun : UnityEngine.Object.FindObjectOfType<Light>();
        var f = sun.transform.forward.normalized; var ri = Vector3.Cross(Vector3.up, f).normalized; var up = Vector3.Cross(f, ri);
        var b = src[0].bounds; foreach (var r in src) b.Encapsulate(r.bounds); b.Expand(2f);
        float u0 = 1e9f, u1 = -1e9f, v0 = 1e9f, v1 = -1e9f, w0 = 1e9f;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            float u = Vector3.Dot(c, ri), v = Vector3.Dot(c, up), w = Vector3.Dot(c, f);
            u0 = Mathf.Min(u0, u); u1 = Mathf.Max(u1, u); v0 = Mathf.Min(v0, v); v1 = Mathf.Max(v1, v); w0 = Mathf.Min(w0, w);
        }
        float s = Mathf.Max(u1 - u0, v1 - v0);
        var M = Matrix4x4.identity;
        M.SetRow(0, new Vector4(ri.x / s, ri.y / s, ri.z / s, -u0 / s));
        M.SetRow(1, new Vector4(up.x / s, up.y / s, up.z / s, -v0 / s));
        M.SetRow(2, new Vector4(f.x, f.y, f.z, -w0));
        M.SetRow(3, new Vector4(0, 0, 0, 1));
        Shader.SetGlobalMatrix("_BK_SunM", M);
        Shader.SetGlobalVector("_BK_Sun", new Vector4(SunN, SunN, .04f, 1f / s));
        var rt = RT(SunN, SunN, RenderTextureFormat.RFloat);
        var mat = new Material(bakeSh);
        var cmd = new CommandBuffer(); cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, new Color(1e6f, 1e6f, 1e6f, 1e6f));
        foreach (var r in src) { var m = r.GetComponent<MeshFilter>().sharedMesh; for (int k = 0; k < m.subMeshCount; k++) cmd.DrawMesh(m, Matrix4x4.identity, mat, k, 0); }
        Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
        Shader.SetGlobalTexture("_BK_SunTex", rt);
        Debug.Log("DSC_BAKE_SUN size=" + s.ToString("0.0") + "m texel=" + (s / SunN * 100).ToString("0.00") + "cm dir=" + f);
        return rt;
    }

    // ---------- 大面：贴图 ----------
    static float Texel(Bounds b)
    {
        float d = eyes.Min(e => Mathf.Sqrt(b.SqrDistance(e)));
        return Mathf.Clamp(.004f * d, .015f, .06f);      // ≈ 头显上 2 像素一格（PICO 4 约 1.7 mrad/像素）
    }

    // 砖/瓦细节码：0 无、1 瓦（RAX 0）、2 砖、3 瓦（RAX 1）——与 ArchWC 的 SURF 段条件一致
    static int DetCode(Material m)
    {
        if (Shader.GetGlobalFloat("_DSC_SURF") < .5f || Shader.GetGlobalFloat("_DSC_DETAILGAIN") < .5f || !m.HasProperty("_MID")) return 0;
        float mid = m.GetFloat("_MID"); if (mid < .5f || mid > 2.5f) return 0;
        return mid > 1.5f ? 2 : (m.GetFloat("_RAX") > .5f ? 3 : 1);
    }

    const float PhotoTexel = .004f;      // 实拍/临摹面板的烘焙密度（米/格）：图集原稿约 0.1–0.3 cm/像素，头显 1 像素在 2.4 米处约 0.4 cm

    // subs：这一块里所有走贴图的子网格（闭合判定用整块）；emit：这次真正烘出来的那几个；txOverride > 0 时不按站位距离定密度
    static string BakeTex(string name, Mesh mesh, Material[] mats, List<int> subs, List<int> emit, float txOverride, Vector3[] P, Vector3[] N, Bounds bounds, out Mesh runtime, out Texture detTex)
    {
        runtime = null; detTex = null;
        // 三角形 + 闭合判定（按焊接后的位置数边：每条边正好两次 → 闭合；闭合体里有站位眼点 → 当开放体，两面都烘）
        var tris = new List<int>(); var tmat = new List<int>();
        foreach (var s in subs) { var I = mesh.GetIndices(s); for (int t = 0; t + 2 < I.Length; t += 3) { if (Vector3.Cross(P[I[t + 1]] - P[I[t]], P[I[t + 2]] - P[I[t]]).sqrMagnitude < 1e-12f) continue; tris.Add(I[t]); tris.Add(I[t + 1]); tris.Add(I[t + 2]); tmat.Add(s); } }
        int nt = tmat.Count; if (nt == 0) return null;
        var weld = new Dictionary<Vector3Int, int>(); var wid = new int[P.Length];
        for (int i = 0; i < P.Length; i++) { var k = Vector3Int.RoundToInt(P[i] * 10000f); if (!weld.TryGetValue(k, out var w)) weld[k] = w = weld.Count; wid[i] = w; }
        var edge = new Dictionary<long, (int n, int t)>(); var uf = Enumerable.Range(0, nt).ToArray();
        int Find(int x) { while (uf[x] != x) x = uf[x] = uf[uf[x]]; return x; }
        for (int t = 0; t < nt; t++)
            for (int e = 0; e < 3; e++)
            {
                int a = wid[tris[3 * t + e]], c = wid[tris[3 * t + (e + 1) % 3]]; long key = a < c ? ((long)a << 32) | (uint)c : ((long)c << 32) | (uint)a;
                if (edge.TryGetValue(key, out var v)) { edge[key] = (v.n + 1, v.t); uf[Find(t)] = Find(v.t); } else edge[key] = (1, t);
            }
        var open = new HashSet<int>();
        foreach (var kv in edge) if (kv.Value.n != 2) open.Add(Find(kv.Value.t));
        var vol = new Dictionary<int, double>(); var compTris = new Dictionary<int, List<int>>();
        for (int t = 0; t < nt; t++)
        {
            int c = Find(t); if (open.Contains(c)) continue;
            Vector3 a = P[tris[3 * t]], b = P[tris[3 * t + 1]], d = P[tris[3 * t + 2]];
            vol[c] = (vol.TryGetValue(c, out var x) ? x : 0) + Vector3.Dot(a, Vector3.Cross(b, d)) / 6.0;
            if (!compTris.TryGetValue(c, out var L)) compTris[c] = L = new List<int>(); L.Add(t);
        }
        foreach (var kv in compTris) foreach (var e in eyes) if (Inside(e, kv.Value, tris, P)) { open.Add(kv.Key); break; }

        // 展开用网格：顶点按 (原顶点, 法线朝向) 拆开；开放面正反各一份（反面倒绕向、法线取反），闭合面只留朝外那份
        var map = new Dictionary<(int, int, int), int>(); var nv = new List<Vector3>(); var nn = new List<Vector3>();
        var vc = new List<Color>(); var vd = new List<Vector2>();
        var outIdx = emit.Select(_ => new List<int>()).ToArray(); double area = 0;
        var code = emit.Select(s => DetCode(mats[s])).ToArray(); int nDet = 0;
        var baseC = emit.Select(s => mats[s].HasProperty("_C") ? (Color)mats[s].GetVector("_C") : Color.gray).ToArray();
        for (int k = 0; k < emit.Count; k++) if (code[k] > 0 && !detTex) detTex = mats[emit[k]].GetTexture("_DSC_Detail");
        int V(int i, int sg, int k) { if (!map.TryGetValue((i, sg, k), out var j)) { j = nv.Count; map[(i, sg, k)] = j; nv.Add(P[i]); nn.Add(N[i] * sg); vc.Add(baseC[k]); vd.Add(new Vector2(code[k], 0)); } return j; }
        int nOpen = 0;
        for (int t = 0; t < nt; t++)
        {
            int a = tris[3 * t], b = tris[3 * t + 1], c = tris[3 * t + 2]; var g = Vector3.Cross(P[b] - P[a], P[c] - P[a]);
            int k = emit.IndexOf(tmat[t]); if (k < 0) continue;
            int sg = Vector3.Dot(N[a] + N[b] + N[c], g) >= 0 ? 1 : -1; var L = outIdx[k];
            if (code[k] > 0) nDet++;
            int comp = Find(t); bool op = open.Contains(comp); float ar = g.magnitude * .5f;
            if (FrontOnly) { L.Add(V(a, sg, k)); L.Add(V(b, sg, k)); L.Add(V(c, sg, k)); area += ar; continue; }
            if (op || vol[comp] > 0) { L.Add(V(a, sg, k)); L.Add(V(b, sg, k)); L.Add(V(c, sg, k)); area += ar; }
            if (op || vol[comp] <= 0) { L.Add(V(a, -sg, k)); L.Add(V(c, -sg, k)); L.Add(V(b, -sg, k)); area += ar; }
            if (op) nOpen++;
        }
        if (nv.Count == 0) return null;
        float tx = txOverride > 0f ? txOverride : Texel(bounds);
        float est = Mathf.Sqrt((float)area / (tx * tx) / .6f);
        var um = new Mesh { indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        um.SetVertices(nv); um.SetNormals(nn); um.SetColors(vc); um.SetUVs(2, vd); um.subMeshCount = emit.Count;
        for (int s = 0; s < emit.Count; s++) um.SetIndices(outIdx[s], MeshTopology.Triangles, s);
        UnwrapParam.SetDefaults(out var up); up.packMargin = Mathf.Clamp(4f / Mathf.Max(est, 64f), 1f / 1024f, 1f / 64f);
        if (!Unwrapping.GenerateSecondaryUVSet(um, up)) throw new Exception("unwrap failed " + name);
        var uv = um.uv2; var UP = um.vertices; double uvA = 0;
        for (int s = 0; s < um.subMeshCount; s++) { var I = um.GetIndices(s); for (int t = 0; t + 2 < I.Length; t += 3) uvA += Mathf.Abs((uv[I[t + 1]].x - uv[I[t]].x) * (uv[I[t + 2]].y - uv[I[t]].y) - (uv[I[t + 2]].x - uv[I[t]].x) * (uv[I[t + 1]].y - uv[I[t]].y)) * .5; }
        int S = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt((float)(area / Math.Max(uvA, 1e-6)) ) / tx / 4f) * 4, 64, 4096);
        float realTx = Mathf.Sqrt((float)(area / uvA)) / S;

        var rt = RT(S, S, RenderTextureFormat.ARGB32);
        var cmd = new CommandBuffer(); cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, Color.clear);
        for (int s = 0; s < emit.Count; s++) cmd.DrawMesh(um, Matrix4x4.identity, BM(mats[emit[s]]), s, 1);
        Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
        var px = Read(rt, false); rt.Release();
        Dilate(px, S, S, 8);
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false, true); tex.SetPixels32(px); tex.Apply(false);
        var png = Out + "/bt_" + name.Substring(6) + ".png";
        File.WriteAllBytes(png, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
        texPx += (long)S * S; nTex++;

        // 运行时网格：位置 + UV2（+ 有砖瓦时：法线、底色、细节码），合成一个子网格（一块一次绘制）
        runtime = new Mesh { indexFormat = um.indexFormat };
        runtime.SetVertices(UP); runtime.SetUVs(1, uv);
        if (nDet > 0)
        {
            var uc = um.colors; var ud = new List<Vector2>(); um.GetUVs(2, ud);
            if (uc.Length != UP.Length || ud.Count != UP.Length) throw new Exception("unwrap dropped channels " + name + " v=" + UP.Length + " c=" + uc.Length + " d=" + ud.Count);
            runtime.SetNormals(um.normals); runtime.colors = uc; runtime.SetUVs(2, ud);
        }
        else detTex = null;
        var all = new List<int>(); for (int s = 0; s < um.subMeshCount; s++) all.AddRange(um.GetIndices(s));
        runtime.SetIndices(all, MeshTopology.Triangles, 0); runtime.RecalculateBounds(); runtime.UploadMeshData(false);
        UnityEngine.Object.DestroyImmediate(um);
        Debug.Log("DSC_BAKE_TEX " + name + " tris=" + nt + " open=" + nOpen + " area=" + area.ToString("0") + "m2 S=" + S + " texel=" + (realTx * 100).ToString("0.0") + "cm (want " + (tx * 100).ToString("0.0") + ") fill=" + (uvA * 100).ToString("0") + "% detTris=" + nDet);
        return png;
    }

    // 射线奇偶判点在闭合体内（+x 方向，略斜避开棱）
    static bool Inside(Vector3 o, List<int> T, List<int> tris, Vector3[] P)
    {
        var d = new Vector3(1f, .0123f, .0071f).normalized; int hit = 0;
        foreach (var t in T)
        {
            Vector3 a = P[tris[3 * t]], e1 = P[tris[3 * t + 1]] - a, e2 = P[tris[3 * t + 2]] - a;
            var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p); if (Mathf.Abs(det) < 1e-9f) continue;
            float inv = 1f / det; var s = o - a; float u = Vector3.Dot(s, p) * inv; if (u < 0 || u > 1) continue;
            var q = Vector3.Cross(s, e1); float v = Vector3.Dot(d, q) * inv; if (v < 0 || u + v > 1) continue;
            if (Vector3.Dot(e2, q) * inv > 0) hit++;
        }
        return (hit & 1) == 1;
    }

    // 空白像素按邻居平均外扩 n 圈，剩下的填整图均值（免得 mip 往黑里拉）
    static void Dilate(Color32[] px, int w, int h, int n)
    {
        var cov = new bool[px.Length]; long r = 0, g = 0, b = 0, a = 0, c = 0;
        for (int i = 0; i < px.Length; i++) if (px[i].a > 0) { cov[i] = true; r += px[i].r; g += px[i].g; b += px[i].b; a += px[i].a; c++; }
        var next = new List<int>(); var nc = new List<Color32>();
        for (int it = 0; it < n; it++)
        {
            next.Clear(); nc.Clear();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * w + x; if (cov[i]) continue;
                int sr = 0, sg = 0, sb = 0, sa = 0, k = 0;
                for (int dy = -1; dy <= 1; dy++) { int yy = y + dy; if (yy < 0 || yy >= h) continue; for (int dx = -1; dx <= 1; dx++) { int xx = x + dx; if (xx < 0 || xx >= w) continue; int j = yy * w + xx; if (!cov[j]) continue; var p = px[j]; sr += p.r; sg += p.g; sb += p.b; sa += p.a; k++; } }
                if (k > 0) { next.Add(i); nc.Add(new Color32((byte)(sr / k), (byte)(sg / k), (byte)(sb / k), (byte)(sa / k))); }
            }
            if (next.Count == 0) break;
            for (int q = 0; q < next.Count; q++) { px[next[q]] = nc[q]; cov[next[q]] = true; }
        }
        if (c == 0) return;
        var mean = new Color32((byte)(r / c), (byte)(g / c), (byte)(b / c), (byte)(a / c));
        for (int i = 0; i < px.Length; i++) if (!cov[i]) px[i] = mean;
    }

    // ---------- 密网格：顶点色（正面 COLOR、反面 TEXCOORD2） ----------
    static Mesh BakeVtx(string name, Mesh mesh, Material[] mats, List<int> subs, Vector3[] P, Vector3[] N, out bool hasSolid, out bool hasLeaf)
    {
        var map = new Dictionary<(int, int, int), int>(); var nv = new List<Vector3>(); var nn = new List<Vector3>();
        var solid = new List<int>(); var leaf = new List<int>(); var groups = new List<(int s, List<int> verts)>();
        foreach (var s in subs)
        {
            bool lf = LeafMats.Contains(mats[s].name); var L = lf ? leaf : solid; var gv = new List<int>();
            var I = mesh.GetIndices(s);
            for (int t = 0; t + 2 < I.Length; t += 3)
            {
                int a = I[t], b = I[t + 1], c = I[t + 2]; var g = Vector3.Cross(P[b] - P[a], P[c] - P[a]);
                int sg = Vector3.Dot(N[a] + N[b] + N[c], g) >= 0 ? 1 : -1;
                foreach (var i in new[] { a, b, c })
                {
                    if (!map.TryGetValue((i, sg, s), out var j)) { j = nv.Count; map[(i, sg, s)] = j; nv.Add(P[i]); nn.Add(N[i] * sg); gv.Add(j); }
                    L.Add(j);
                }
            }
            groups.Add((s, gv));
        }
        int n = nv.Count, W = 1024, H = (n + W - 1) / W;
        var pm = new Mesh { indexFormat = IndexFormat.UInt32 }; pm.SetVertices(nv); pm.SetNormals(nn); pm.subMeshCount = groups.Count;
        for (int k = 0; k < groups.Count; k++) pm.SetIndices(groups[k].verts, MeshTopology.Points, k);
        var col = new Color32[2][];
        for (int side = 0; side < 2; side++)
        {
            var rt = RT(W, H, RenderTextureFormat.ARGB32);
            var cmd = new CommandBuffer(); cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetGlobalVector("_BK_Pts", new Vector4(W, H, side == 0 ? 1f : -1f, .05f));
            for (int k = 0; k < groups.Count; k++) cmd.DrawMesh(pm, Matrix4x4.identity, BM(mats[groups[k].s]), k, 2);
            Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
            col[side] = Read(rt, false); rt.Release();
        }
        UnityEngine.Object.DestroyImmediate(pm);
        int miss = 0; var back = new List<Vector4>(n); var front = new Color32[n];
        for (int i = 0; i < n; i++)
        {
            front[i] = col[0][i]; var cb = col[1][i]; back.Add(new Vector4(cb.r / 255f, cb.g / 255f, cb.b / 255f, cb.a / 255f));
            if (col[0][i].a == 0) miss++;
        }
        if (miss > 0) Debug.LogWarning("DSC_BAKE_VTX_MISS " + name + " " + miss + "/" + n);
        var m = new Mesh { indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(nv); m.colors32 = front; m.SetUVs(2, back);
        hasSolid = solid.Count > 0; hasLeaf = leaf.Count > 0;
        m.subMeshCount = (hasSolid ? 1 : 0) + (hasLeaf ? 1 : 0); int si = 0;
        if (hasSolid) m.SetIndices(solid, MeshTopology.Triangles, si++);
        if (hasLeaf) m.SetIndices(leaf, MeshTopology.Triangles, si++);
        m.RecalculateBounds(); m.UploadMeshData(false); nVtx++;
        Debug.Log("DSC_BAKE_VTX " + name + " verts=" + n + " solidTris=" + solid.Count / 3 + " leafTris=" + leaf.Count / 3);
        return m;
    }
}
