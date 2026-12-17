// 头显预览（12-16）：静态家具按材质合并成网格副本，减 draw call。只在预览副本里做，原件、坐标、原网格资源都不动，不减面。
//   用户之前同意「把静态家具合并成一次画出，原件不动」；规则（剧情场景会话转达）：
//   · 只合可见集管辖的家具（宗祠摆放_1213 下），同房间、同材质、同 2 m 方格的件合成一个副本；
//   · 时刻二婚礼件（DscStoryMoments.weddingOnly）只跟同组婚礼件合，副本挂进 weddingOnly，由时刻脚本整组开关（再与可见集取“与”）；
//   · 不合：交互件/提示框（名字带 交互、提示，或被任何脚本引用——时刻婚礼件、交互道具、动物都在这里排掉）、
//     带 Animator/Animation/蒙皮/刚体/布料的件、半透明/镂空材质、有 MaterialPropertyBlock 的、墨线块、远近树叶；
//   · 副本的可见集位 = 组成它的原件可见位的并集（宁多不漏）；原件 renderer 关掉（组件、碰撞体、坐标不动，交互射线照旧打原件）；
//   · 合并前 / 后在 17 站 × 4 方向按各站的格渲图做差，写进 merge_check.txt；
//   · 过程文件：C:\dsc_work\hmd_dec_20261216\merge\（映射表 merge_map.tsv、每个副本一个 .obj、README）；
//     那个目录里放一个 不合并.txt 就整步跳过（回退）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Dsc.Interact;
using Object = UnityEngine.Object;

public static class DscMerge
{
    public const string Work = @"C:\dsc_work\hmd_dec_20261216\merge";
    const string MeshDir = "Assets/Temple/HmdPreview/merge";
    public const float Grid = 2f;   // 12-16 第二轮由 4 m 改 2 m：副本包围盒太大时整块过视锥/遮挡测试，门厅、餐厅三角面反涨
    static StreamWriter W;
    static void Log(string s) { Debug.Log("HMDPACK MERGE " + s); if (W != null) { W.WriteLine(s); W.Flush(); } }
    static string PathOf(Transform t) { var n = t.name; for (var x = t.parent; x; x = x.parent) n = x.name + "/" + n; return n; }

    struct Entry { public int ri; public int sub; public Material mat; }

    public static void Run(UnityEngine.SceneManagement.Scene sc, DscPvs pvs, DscStoryMoments story, DscSeaDeck deck, List<Vector3> stPos, List<float> stFace, List<int> moms, List<string> ids)
    {
        Directory.CreateDirectory(Work);
        if (File.Exists(Path.Combine(Work, "不合并.txt"))) { Debug.Log("HMDPACK MERGE 有 不合并.txt，跳过合并"); return; }
        foreach (var f in Directory.GetFiles(Work, "*.obj")) File.Delete(f);
        W = new StreamWriter(Path.Combine(Work, "merge_check.txt"), false, new UTF8Encoding(false));
        try { RunInner(sc, pvs, story, deck, stPos, stFace, moms, ids); }
        finally { W.Close(); W = null; }
    }

    static void RunInner(UnityEngine.SceneManagement.Scene sc, DscPvs pvs, DscStoryMoments story, DscSeaDeck deck, List<Vector3> stPos, List<float> stFace, List<int> moms, List<string> ids)
    {
        if (story) story.ApplyMoment(2);   // 可见集烘焙最后停在别的时刻时婚礼件是关着的，会全被当成“未启用”（12-16 第一次跑婚礼组 0 个就是这个）
        // 被脚本引用的物体（DscPvs 自己的表不算）
        var refd = new HashSet<Transform>();
        foreach (var mb in Object.FindObjectsOfType<MonoBehaviour>(true))
        {
            if (!mb || mb is DscPvs) continue;
            var so = new SerializedObject(mb); var it = so.GetIterator();
            while (it.NextVisible(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || !it.objectReferenceValue) continue;
                if (mb is DscStoryMoments && it.propertyPath.StartsWith("weddingOnly")) continue;   // 婚礼件名单不算“单独引用”
                var o = it.objectReferenceValue;
                var t = o is Component c ? c.transform : o is GameObject g ? g.transform : null;
                if (t) refd.Add(t);
            }
        }
        var wedSet = new HashSet<Transform>(story && story.weddingOnly != null ? story.weddingOnly.Where(g => g).Select(g => g.transform) : new Transform[0]);
        var lodSet = new HashSet<int>((pvs.lodHi ?? new int[0]).Concat(pvs.lodLo ?? new int[0]));
        var why = new Dictionary<string, int>(); void No(string k) { why[k] = why.TryGetValue(k, out var n) ? n + 1 : 1; }
        var ents = new List<Entry>(); var keyOf = new Dictionary<int, string>();
        for (int i = 0; i < pvs.rends.Length; i++)
        {
            var r = pvs.rends[i] as MeshRenderer;
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) { No("未启用"); continue; }
            if (lodSet.Contains(i) || r.name.StartsWith(DscPvsBake.LinePrefix)) { No("墨线/树叶"); continue; }
            var chain = new List<Transform>(); for (var x = r.transform; x; x = x.parent) chain.Add(x); chain.Reverse();
            if (chain.Count < 3 || !chain[0].name.StartsWith("宗祠摆放")) { No("不是家具"); continue; }
            var item = chain[2];
            var path = PathOf(r.transform);
            if (path.Contains("交互") || path.Contains("提示")) { No("交互/提示"); continue; }
            if (chain.Any(t => refd.Contains(t)) || refd.Any(t => t.IsChildOf(item))) { No("被脚本引用"); continue; }
            if (item.GetComponentsInChildren<Component>(true).Any(c => c is Animator || c is Animation || c is SkinnedMeshRenderer || c is Rigidbody || c is Cloth) || chain.Any(t => t.GetComponent<Animator>() || t.GetComponent<Animation>())) { No("动画/刚体"); continue; }
            if (r.HasPropertyBlock()) { No("属性块"); continue; }
            var mf = r.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null;
            if (!m || !m.isReadable) { No("网格不可读"); continue; }
            var mats = r.sharedMaterials;
            if (mats.Length < m.subMeshCount || mats.Any(x => !x || x.renderQueue >= 2450 || x.IsKeywordEnabled("_ALPHATEST_ON") || x.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))) { No("材质透明/缺"); continue; }
            if (Enumerable.Range(0, m.subMeshCount).Any(s => m.GetTopology(s) != MeshTopology.Triangles)) { No("非三角"); continue; }
            var c0 = r.bounds.center;
            var wed = chain.FirstOrDefault(t => wedSet.Contains(t));
            keyOf[i] = (wed ? "婚礼|" : "常驻|") + $"{chain[1].name}|{Mathf.FloorToInt(c0.x / Grid)}_{Mathf.FloorToInt(c0.z / Grid)}";
            for (int s = 0; s < m.subMeshCount; s++) ents.Add(new Entry { ri = i, sub = s, mat = mats[s] });
        }
        // 分组；某 renderer 有一个子网格落单就整件不合，反复到稳定
        var bad = new HashSet<int>(); Dictionary<string, List<Entry>> groups;
        while (true)
        {
            groups = ents.Where(e => !bad.Contains(e.ri)).GroupBy(e => keyOf[e.ri] + "|" + e.mat.GetInstanceID()).ToDictionary(g => g.Key, g => g.ToList());
            var lone = groups.Values.Where(g => g.Select(e => e.ri).Distinct().Count() < 2).SelectMany(g => g.Select(e => e.ri)).ToList();
            if (lone.Count == 0 || lone.All(bad.Contains)) break;
            foreach (var x in lone) bad.Add(x);
        }
        groups = groups.Where(g => g.Value.Select(e => e.ri).Distinct().Count() >= 2).ToDictionary(g => g.Key, g => g.Value);
        Log("不合的原因：" + string.Join("，", why.Select(kv => kv.Key + " " + kv.Value)) + $"；落单不合 {bad.Count}");

        // 合并前截图（各站所在格的可见集）
        var before = Shots(pvs, story, deck, stPos, stFace, moms, ids);

        if (AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.DeleteAsset(MeshDir);
        AssetDatabase.CreateFolder("Assets/Temple/HmdPreview", "merge");
        var root = new GameObject("合并副本_头显预览");
        var map = new StringBuilder("副本\t时刻\t材质\t房间|方格\t原件数\t顶点\t三角\t原件\n");
        var wedAdd = new List<GameObject>();
        var newR = new List<Renderer>(); var srcIdx = new List<int[]>(); var merged = new HashSet<int>();
        int gi = 0; long tri = 0;
        foreach (var kv in groups.OrderBy(k => k.Key))
        {
            var list = kv.Value; var mat = list[0].mat;
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tan = new List<Vector4>(); var col = new List<Color>(); var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var idx = new List<int>();
            bool hasT = false, hasC = false, hasU1 = false;
            foreach (var e in list) { var m = pvs.rends[e.ri].GetComponent<MeshFilter>().sharedMesh; hasT |= m.HasVertexAttribute(VertexAttribute.Tangent); hasC |= m.HasVertexAttribute(VertexAttribute.Color); hasU1 |= m.HasVertexAttribute(VertexAttribute.TexCoord1); }
            foreach (var e in list)
            {
                var r = pvs.rends[e.ri]; var m = r.GetComponent<MeshFilter>().sharedMesh; var l2w = r.transform.localToWorldMatrix; var nm = l2w.inverse.transpose;
                bool flip = l2w.determinant < 0;
                var tri3 = m.GetTriangles(e.sub); var used = new Dictionary<int, int>();
                var v = m.vertices; var n = m.normals; var t = m.tangents; var c = m.colors; var a = m.uv; var b = m.uv2;
                for (int j = 0; j < tri3.Length; j += 3)
                {
                    int i0 = tri3[j], i1 = flip ? tri3[j + 2] : tri3[j + 1], i2 = flip ? tri3[j + 1] : tri3[j + 2];
                    foreach (var o in new[] { i0, i1, i2 })
                    {
                        if (!used.TryGetValue(o, out var ni))
                        {
                            ni = pos.Count; used[o] = ni;
                            pos.Add(l2w.MultiplyPoint3x4(v[o]));
                            nrm.Add(n.Length == v.Length ? nm.MultiplyVector(n[o]).normalized : Vector3.up);
                            if (hasT) { if (t.Length == v.Length) { var tw = l2w.MultiplyVector(new Vector3(t[o].x, t[o].y, t[o].z)).normalized; tan.Add(new Vector4(tw.x, tw.y, tw.z, flip ? -t[o].w : t[o].w)); } else tan.Add(new Vector4(1, 0, 0, 1)); }
                            if (hasC) col.Add(c.Length == v.Length ? c[o] : Color.white);
                            uv0.Add(a.Length == v.Length ? a[o] : Vector2.zero);
                            if (hasU1) uv1.Add(b.Length == v.Length ? b[o] : Vector2.zero);
                        }
                        idx.Add(ni);
                    }
                }
            }
            var gname = $"合并_{gi:000}"; bool isWed = kv.Key.StartsWith("婚礼|");
            var mesh = new Mesh { name = gname };
            if (pos.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(pos); mesh.SetNormals(nrm); if (hasT) mesh.SetTangents(tan); if (hasC) mesh.SetColors(col); mesh.SetUVs(0, uv0); if (hasU1) mesh.SetUVs(1, uv1);
            mesh.SetTriangles(idx, 0); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{MeshDir}/{gi:000}.asset");
            var r0 = pvs.rends[list[0].ri];
            var go = new GameObject(gname) { layer = r0.gameObject.layer }; go.transform.SetParent(root.transform, false);   // CreateAsset 会把网格改名，GO 名用事先拼好的
            if (isWed) wedAdd.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = r0.shadowCastingMode; mr.receiveShadows = r0.receiveShadows; mr.lightProbeUsage = r0.lightProbeUsage; mr.reflectionProbeUsage = r0.reflectionProbeUsage;
            var srcs = list.Select(e => e.ri).Distinct().ToArray();
            newR.Add(mr); srcIdx.Add(srcs); foreach (var s in srcs) merged.Add(s);
            WriteObj(Path.Combine(Work, $"合并_{gi:000}.obj"), pos, nrm, uv0, idx);
            var key2 = kv.Key.Substring(0, kv.Key.LastIndexOf('|')); key2 = key2.Substring(key2.IndexOf('|') + 1);
            map.AppendLine($"合并_{gi:000}\t{(isWed ? "时刻二（婚礼）" : "常驻")}\t{mat.name}\t{key2}\t{srcs.Length}\t{pos.Count}\t{idx.Count / 3}\t" + string.Join(" ; ", srcs.Select(s => PathOf(pvs.rends[s].transform))));
            tri += idx.Count / 3; gi++;
        }
        AssetDatabase.SaveAssets();
        foreach (var s in merged) pvs.rends[s].enabled = false;
        if (story && wedAdd.Count > 0) { story.weddingOnly = (story.weddingOnly ?? new GameObject[0]).Concat(wedAdd).ToArray(); EditorUtility.SetDirty(story); }
        DscPvsBake.AppendDerived(pvs, newR, srcIdx);
        File.WriteAllText(Path.Combine(Work, "merge_map.tsv"), map.ToString(), new UTF8Encoding(false));
        Log($"合并：{merged.Count} 个原件 renderer → {newR.Count} 个副本（其中时刻二婚礼组 {wedAdd.Count} 个，已挂进 weddingOnly；{tri / 1000}k 三角，不减面）；网格副本在 {MeshDir}，原件 renderer 已关");

        // 合并后截图对比
        var after = Shots(pvs, story, deck, stPos, stFace, moms, ids);
        int badN = 0;
        foreach (var k in before.Keys)
        {
            var a = before[k]; var p = after[k]; int diff = 0;
            for (int j = 0; j < a.Length; j++) if (Math.Max(Math.Abs(a[j].r - p[j].r), Math.Max(Math.Abs(a[j].g - p[j].g), Math.Abs(a[j].b - p[j].b))) > 24) diff++;
            Log($"{k} 合并前后差异像素 {diff}（{100.0 * diff / a.Length:F2}%）");
            if (diff > 200) badN++;
        }
        Log($"合并检查：差异超过 200 像素的画面 {badN} 个");
    }

    static Dictionary<string, Color32[]> Shots(DscPvs pvs, DscStoryMoments story, DscSeaDeck deck, List<Vector3> stPos, List<float> stFace, List<int> moms, List<string> ids)
    {
        const int Wd = 512, Ht = 512; string[] dn = { "正前", "右", "后", "左" };
        var res = new Dictionary<string, Color32[]>();
        var go = new GameObject("_merge_cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 100f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None;
        var rt = new RenderTexture(Wd, Ht, 24, RenderTextureFormat.ARGB32); rt.Create();
        var done = new HashSet<string>();
        try
        {
            for (int i = 0; i < stPos.Count; i++)
            {
                if (!done.Add(ids[i] + "|" + moms[i])) continue;
                if (story) story.ApplyMoment(moms[i]);
                var e = stPos[i] + Vector3.up * 1.6f; int k = pvs.CellAt(e);
                pvs.Apply(k);
                if (pvs.lodLo != null) foreach (var li in pvs.lodLo) pvs.rends[li].forceRenderingOff = true;
                for (int d = 0; d < 4; d++)
                {
                    go.transform.position = e; go.transform.rotation = Quaternion.Euler(d == 0 ? 8f : 4f, stFace[i] + 90f * d, 0f);
                    RenderPipeline.SubmitRenderRequest(cam, new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt });
                    var old = RenderTexture.active; RenderTexture.active = rt;
                    var tex = new Texture2D(Wd, Ht, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, Wd, Ht), 0, 0); tex.Apply(); RenderTexture.active = old;
                    res[$"站 {i + 1:00} {ids[i]} {dn[d]}"] = tex.GetPixels32(); Object.DestroyImmediate(tex);
                }
            }
        }
        finally { pvs.Apply(-1); if (pvs.lodLo != null) foreach (var li in pvs.lodLo) pvs.rends[li].forceRenderingOff = true; rt.Release(); Object.DestroyImmediate(go); }
        return res;
    }

    static void WriteObj(string path, List<Vector3> p, List<Vector3> n, List<Vector2> uv, List<int> idx)
    {
        var ci = CultureInfo.InvariantCulture;
        using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
        {
            w.WriteLine("# 头显预览合并副本（世界坐标，Unity 左手系原样写出）");
            foreach (var v in p) w.WriteLine(string.Format(ci, "v {0:F5} {1:F5} {2:F5}", v.x, v.y, v.z));
            foreach (var v in uv) w.WriteLine(string.Format(ci, "vt {0:F5} {1:F5}", v.x, v.y));
            foreach (var v in n) w.WriteLine(string.Format(ci, "vn {0:F4} {1:F4} {2:F4}", v.x, v.y, v.z));
            for (int j = 0; j < idx.Count; j += 3) w.WriteLine($"f {idx[j] + 1}/{idx[j] + 1}/{idx[j] + 1} {idx[j + 1] + 1}/{idx[j + 1] + 1}/{idx[j + 1] + 1} {idx[j + 2] + 1}/{idx[j + 2] + 1}/{idx[j + 2] + 1}");
        }
    }
}
