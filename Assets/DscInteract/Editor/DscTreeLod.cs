// 头显预览（12-16）：远处的树换低模。只在预览副本里换，原场景、原网格（Assets/Temple/Baked/bv_*.asset）不动。
//   用户定（经剧情场景会话转达）："远处的树可以换，改正。每次减面的过程文件保留，方便回溯。"
//   做法：
//   1) Export（批处理）：从 Temple_摆放_1213 里找烘焙树块（bv_* 里材质为 bv_leaf 的子网格），按世界 10 m 方格切成小块，
//      每块写到 C:\dsc_work\hmd_dec_20261216\trees\<块名>\leaf_hi.bin + meta.json（原件路径、子网格号、面数）。
//   2) Blender（台式机排队）bl_treedec.py 减面 → 同目录 leaf_lo.bin + dec.json（参数、前后面数）。
//   3) Apply（DscHmdPack.Make 调）：预览副本里把树块拆成 实体部分（原 renderer，换成去掉树叶的网格副本）
//      + 树叶近处原件 + 树叶远处低模，网格副本存 Assets/Temple/HmdPreview/trees/；低模先关着，等可见集烘完再接进去。
//   4) 对比图：每个站正前方向 原件 / 低模 各渲一张，存 trees\_对比\。
//   运行时由 DscPvs 按相机到树叶块包围盒的距离切：近于 near 用原件，远了用低模（带 1 m 回差）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class DscTreeLod
{
    public const string Work = @"C:\dsc_work\hmd_dec_20261216\trees";
    const string Fit = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    const string MeshDir = "Assets/Temple/HmdPreview/trees";
    public const float Piece = 10f;
    static void Log(string s) { Debug.Log("HMDPACK TREE " + s); }
    static string PathOf(Transform t) { var n = t.name; for (var x = t.parent; x; x = x.parent) n = x.name + "/" + n; return n; }

    class Part { public string name; public MeshRenderer r; public int sub; public Vector2Int key; public List<int> tri = new List<int>(); }

    static List<Part> Parts(UnityEngine.SceneManagement.Scene sc)
    {
        var res = new List<Part>(); var seen = new Dictionary<string, int>();
        foreach (var r in sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(false)))
        {
            if (!r.enabled || !r.name.StartsWith("bv_")) continue;
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            var m = mf.sharedMesh; var mats = r.sharedMaterials;
            var baseName = r.name; if (seen.TryGetValue(baseName, out var c)) { seen[baseName] = c + 1; baseName += "#" + c; } else seen[baseName] = 1;
            var v = m.vertices; var l2w = r.transform.localToWorldMatrix;
            for (int s = 0; s < m.subMeshCount && s < mats.Length; s++)
            {
                if (!mats[s] || mats[s].name != "bv_leaf" || m.GetTopology(s) != MeshTopology.Triangles) continue;
                var ix = m.GetTriangles(s); var by = new Dictionary<Vector2Int, Part>();
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    var w = l2w.MultiplyPoint3x4((v[ix[i]] + v[ix[i + 1]] + v[ix[i + 2]]) / 3f);
                    var key = new Vector2Int(Mathf.FloorToInt(w.x / Piece), Mathf.FloorToInt(w.z / Piece));
                    if (!by.TryGetValue(key, out var p)) by[key] = p = new Part { name = $"{baseName}__s{s}_{key.x}_{key.y}", r = r, sub = s, key = key };
                    p.tri.Add(ix[i]); p.tri.Add(ix[i + 1]); p.tri.Add(ix[i + 2]);
                }
                res.AddRange(by.Values);
            }
        }
        return res;
    }

    // ---------- 二进制：int nv, int nt, float pos[nv*3], float cf[nv*4], float cb[nv*4], int idx[nt*3] ----------
    static void WriteBin(string path, Vector3[] pos, Color[] cf, Vector4[] cb, int[] idx)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write(pos.Length); w.Write(idx.Length / 3);
            foreach (var p in pos) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
            foreach (var c in cf) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); }
            foreach (var c in cb) { w.Write(c.x); w.Write(c.y); w.Write(c.z); w.Write(c.w); }
            foreach (var i in idx) w.Write(i);
        }
    }
    static Mesh ReadBin(string path, string name)
    {
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            int nv = r.ReadInt32(), nt = r.ReadInt32();
            var pos = new Vector3[nv]; for (int i = 0; i < nv; i++) pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var cf = new Color[nv]; for (int i = 0; i < nv; i++) cf[i] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var cb = new List<Vector4>(nv); for (int i = 0; i < nv; i++) cb.Add(new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            var idx = new int[nt * 3]; for (int i = 0; i < idx.Length; i++) idx[i] = r.ReadInt32();
            var m = new Mesh { name = name };
            if (nv > 65000) m.indexFormat = IndexFormat.UInt32;
            m.vertices = pos; m.colors = cf; m.SetUVs(2, cb); m.triangles = idx; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }

    // 批处理：导出树叶块（只读原场景，不存）
    public static void Export()
    {
        try
        {
            Directory.CreateDirectory(Work);
            var sc = EditorSceneManager.OpenScene(Fit, OpenSceneMode.Single);
            var parts = Parts(sc); long tot = 0;
            var list = new StringBuilder();
            foreach (var p in parts)
            {
                var m = p.r.GetComponent<MeshFilter>().sharedMesh;
                var v = m.vertices; var col = m.colors; var cbL = new List<Vector4>(); m.GetUVs(2, cbL);
                var remap = new Dictionary<int, int>(); var used = new List<int>();
                var idx = p.tri.Select(o => { if (!remap.TryGetValue(o, out var n)) { n = used.Count; remap[o] = n; used.Add(o); } return n; }).ToArray();
                var pos = used.Select(o => v[o]).ToArray();
                var cf = used.Select(o => col.Length == v.Length ? col[o] : Color.white).ToArray();
                var cb = used.Select(o => cbL.Count == v.Length ? cbL[o] : Vector4.zero).ToArray();
                int uniq = new HashSet<Vector3>(pos).Count;
                var d = Path.Combine(Work, p.name); Directory.CreateDirectory(d);
                WriteBin(Path.Combine(d, "leaf_hi.bin"), pos, cf, cb, idx);
                var b = new Bounds(p.r.transform.TransformPoint(pos[0]), Vector3.zero); foreach (var q in pos) b.Encapsulate(p.r.transform.TransformPoint(q));
                File.WriteAllText(Path.Combine(d, "meta.json"),
                    "{\n" +
                    $"  \"scene\": \"{Fit}\",\n  \"renderer\": \"{PathOf(p.r.transform)}\",\n  \"mesh_asset\": \"{AssetDatabase.GetAssetPath(m)}\",\n" +
                    $"  \"mesh\": \"{m.name}\",\n  \"submesh\": {p.sub},\n  \"material\": \"bv_leaf\",\n  \"piece_m\": {Piece},\n  \"piece_key\": [{p.key.x}, {p.key.y}],\n" +
                    $"  \"verts\": {pos.Length},\n  \"unique_positions\": {uniq},\n  \"tris\": {idx.Length / 3},\n" +
                    $"  \"world_center\": [{b.center.x:F2}, {b.center.y:F2}, {b.center.z:F2}],\n  \"world_size\": [{b.size.x:F2}, {b.size.y:F2}, {b.size.z:F2}],\n" +
                    $"  \"exported\": \"{DateTime.Now:yyyy-MM-dd HH:mm}\"\n}}\n", new UTF8Encoding(false));
                list.AppendLine($"{p.name}\t{idx.Length / 3}\t{pos.Length}\t{uniq}");
                tot += idx.Length / 3;
            }
            File.WriteAllText(Path.Combine(Work, "export_list.tsv"), "块\t三角\t顶点\t不同位置\n" + list, new UTF8Encoding(false));
            Log($"导出树叶块 {parts.Count} 个，共 {tot / 1000}k 三角 → {Work}");
        }
        catch (Exception e) { Log("FAIL " + e); }
        EditorApplication.Exit(0);
    }

    public class Result { public List<Renderer> hi = new List<Renderer>(), lo = new List<Renderer>(); public long triHi, triLo; }

    // 预览副本里装上：返回 近处原件 / 远处低模 renderer 对（低模 GameObject 先关着）
    public static Result Apply(UnityEngine.SceneManagement.Scene sc)
    {
        var res = new Result();
        if (!Directory.Exists(Work)) { Log("没有减面目录，不换树"); return res; }
        var parts = Parts(sc);
        var ready = parts.Where(p => File.Exists(Path.Combine(Work, p.name, "leaf_lo.bin"))).ToList();
        if (ready.Count == 0) { Log("没有减好的树叶块，不换树"); return res; }
        if (AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.DeleteAsset(MeshDir);
        AssetDatabase.CreateFolder("Assets/Temple/HmdPreview", "trees");
        int n = 0;
        foreach (var grp in ready.GroupBy(p => p.r))
        {
            var r = grp.Key; var mf = r.GetComponent<MeshFilter>(); var m = mf.sharedMesh; var mats = r.sharedMaterials;
            var subsOut = new HashSet<int>(grp.Select(p => p.sub));
            // 这些子网格里没切进 ready 的块（缺低模）要留在实体网格里
            var missing = parts.Where(p => p.r == r && subsOut.Contains(p.sub) && !ready.Contains(p)).ToList();
            if (missing.Count > 0) { Log($"{r.name} 有 {missing.Count} 块没减好，整件不换"); continue; }
            var keep = Enumerable.Range(0, m.subMeshCount).Where(s => !subsOut.Contains(s)).ToArray();
            if (keep.Length > 0)
            {
                var solid = Object.Instantiate(m); solid.name = r.name + "_实体";
                solid.subMeshCount = keep.Length;
                for (int j = 0; j < keep.Length; j++) solid.SetTriangles(m.GetTriangles(keep[j]), j, false);
                solid.RecalculateBounds();
                AssetDatabase.CreateAsset(solid, $"{MeshDir}/{n++}_solid.asset");
                mf.sharedMesh = solid; r.sharedMaterials = keep.Select(s => s < mats.Length ? mats[s] : mats.Last()).ToArray();
            }
            bool kill = keep.Length == 0;   // 全是树叶的块：原 renderer 最后删掉（只关 enabled 不行，TempleVR.Refresh 会把 bv_* 全部重新打开）
            foreach (var p in grp)
            {
                var d = Path.Combine(Work, p.name);
                var mh = ReadBin(Path.Combine(d, "leaf_hi.bin"), p.name + "_近"); var ml = ReadBin(Path.Combine(d, "leaf_lo.bin"), p.name + "_远");
                AssetDatabase.CreateAsset(mh, $"{MeshDir}/{n++}_hi.asset"); AssetDatabase.CreateAsset(ml, $"{MeshDir}/{n++}_lo.asset");
                Renderer Mk(Mesh mm, string nm, bool on)
                {
                    var go = new GameObject(nm) { layer = r.gameObject.layer };
                    go.transform.SetParent(r.transform, false);
                    GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(r.gameObject));
                    go.AddComponent<MeshFilter>().sharedMesh = mm;
                    var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterial = mats[p.sub];
                    nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows; nr.lightProbeUsage = r.lightProbeUsage; nr.reflectionProbeUsage = r.reflectionProbeUsage;
                    go.SetActive(on); return nr;
                }
                res.hi.Add(Mk(mh, "叶近_" + p.name, true)); res.lo.Add(Mk(ml, "叶远_" + p.name, false));
                res.triHi += mh.triangles.Length / 3; res.triLo += ml.triangles.Length / 3;
            }
            if (kill) Object.DestroyImmediate(r);
        }
        AssetDatabase.SaveAssets();
        Log($"树叶换远近两档：{res.hi.Count} 块，原件 {res.triHi / 1000}k 三角 → 低模 {res.triLo / 1000}k（网格副本在 {MeshDir}）");
        return res;
    }

    // 对比图：每站正前 原件 / 低模 各一张（低模全开、原件全关），拼成左右图存 trees\_对比\
    public static void Compare(Result res, List<Vector3> pos, List<float> face, List<string> ids)
    {
        if (res.hi.Count == 0) return;
        var dir = Path.Combine(Work, "_对比"); Directory.CreateDirectory(dir);
        const int Wd = 640, Ht = 640;
        var go = new GameObject("_tree_cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 90f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None;
        var rt = new RenderTexture(Wd, Ht, 24, RenderTextureFormat.ARGB32); rt.Create();
        Color32[] Shot()
        {
            RenderPipeline.SubmitRenderRequest(cam, new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(Wd, Ht, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, Wd, Ht), 0, 0); tex.Apply(); RenderTexture.active = old;
            var px = tex.GetPixels32(); Object.DestroyImmediate(tex); return px;
        }
        void Set(bool lo) { foreach (var r in res.hi) r.gameObject.SetActive(!lo); foreach (var r in res.lo) r.gameObject.SetActive(lo); }
        var rep = new StringBuilder("站\t差异像素\t占比\n");
        try
        {
            for (int s = 0; s < pos.Count; s++)
            {
                cam.transform.SetPositionAndRotation(pos[s], Quaternion.Euler(0, face[s], 0));
                Set(false); var a = Shot(); Set(true); var b = Shot();
                int dv = 0; for (int j = 0; j < a.Length; j++) if (Math.Max(Math.Abs(a[j].r - b[j].r), Math.Max(Math.Abs(a[j].g - b[j].g), Math.Abs(a[j].b - b[j].b))) > 24) dv++;
                var t = new Texture2D(Wd * 2, Ht, TextureFormat.RGB24, false); var o = new Color32[Wd * 2 * Ht];
                for (int y = 0; y < Ht; y++) for (int x = 0; x < Wd; x++) { o[y * Wd * 2 + x] = a[y * Wd + x]; o[y * Wd * 2 + Wd + x] = b[y * Wd + x]; }
                t.SetPixels32(o); t.Apply();
                var nm = $"站{s + 1:00}_{ids[s]}_左原件_右全低模.jpg";
                File.WriteAllBytes(Path.Combine(dir, nm), t.EncodeToJPG(88)); Object.DestroyImmediate(t);
                rep.AppendLine($"{s + 1:00} {ids[s]}\t{dv}\t{dv * 100.0 / a.Length:F2}%");
            }
        }
        finally { Set(false); rt.Release(); Object.DestroyImmediate(go); }
        File.WriteAllText(Path.Combine(dir, "差异像素.tsv"), rep.ToString(), new UTF8Encoding(false));
        Log("对比图 → " + dir);
    }
}
