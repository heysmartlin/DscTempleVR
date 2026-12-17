// 头显预览专用：家具网格“里外翻”修正（只改预览副本里的网格引用，原模型/原场景不动）
// 12-16 账房小边几 WD10_12 头显上发白查到的原因：网格绕序和法线都朝里，编辑器里 glTF 双面着色器把背面法线翻回来看着正常，
// 真机上双面材质的背面会发白（对照：同一网格换单面材质颜色就对了但成空心；椅子网格配同一材质正常）。
// 判定：网格本地坐标下的有向体积为负、且绝对值不小于包围盒体积的 2%（片状/开口件体积接近 0，不动）。
// 修法：三角形反绕；原来法线和绕序一致（也朝里）的连法线一起取反。修好的网格存 Assets/Temple/HmdPreview/flip，清单写 C:\dsc_work\hmd_dec_20261216\flip\翻面清单.tsv
using System.Collections.Generic; using System.IO; using System.Linq; using System.Text;
using UnityEditor; using UnityEngine;
public static class DscFlipFix
{
    const string MeshDir = "Assets/Temple/HmdPreview/flip";
    const string Work = @"C:\dsc_work\hmd_dec_20261216\flip";
    static string PathOf(Transform t) { var n = t.name; for (var x = t.parent; x; x = x.parent) n = x.name + "/" + n; return n; }
    public static int Apply(UnityEngine.SceneManagement.Scene sc)
    {
        if (File.Exists(Path.Combine(Work, "不翻面.txt"))) { Debug.Log("HMDPACK 翻面修正：有 不翻面.txt，跳过"); return 0; }
        if (AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.DeleteAsset(MeshDir);
        Directory.CreateDirectory(MeshDir.Replace('/', Path.DirectorySeparatorChar)); AssetDatabase.Refresh();
        Directory.CreateDirectory(Work);
        var root = sc.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("宗祠摆放")); if (!root) return 0;
        var fixedOf = new Dictionary<Mesh, Mesh>(); var skip = new HashSet<Mesh>();
        var tsv = new StringBuilder("网格\t有向体积/包围盒体积\t法线与绕序一致比例\t用到的件\n"); int nR = 0;
        var uses = new Dictionary<Mesh, List<string>>();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || !mf.GetComponent<MeshRenderer>()) continue;
            if (skip.Contains(m)) continue;
            if (!fixedOf.TryGetValue(m, out var fm))
            {
                if (!m.isReadable) { skip.Add(m); continue; }
                var v = m.vertices; var nrm = m.normals; double vol = 0; long agree = 0, tot = 0;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                    var t = m.GetTriangles(s);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                        vol += Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
                        if (nrm.Length == v.Length) { var fn = Vector3.Cross(b - a, c - a); var vn = nrm[t[i]] + nrm[t[i + 1]] + nrm[t[i + 2]]; tot++; if (Vector3.Dot(fn, vn) > 0) agree++; }
                    }
                }
                var bs = m.bounds.size; double bv = (double)bs.x * bs.y * bs.z; double ratio = bv > 1e-12 ? vol / bv : 0;
                if (!(ratio < -0.02)) { skip.Add(m); continue; }
                double ag = tot > 0 ? (double)agree / tot : 0;
                fm = Object.Instantiate(m); fm.name = m.name + "_翻面";
                for (int s = 0; s < fm.subMeshCount; s++) { var t = fm.GetTriangles(s); for (int i = 0; i + 2 < t.Length; i += 3) { var x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; } fm.SetTriangles(t, s); }
                if (ag > 0.5 && nrm.Length == v.Length) fm.normals = nrm.Select(n => -n).ToArray();
                if (fm.tangents.Length > 0) fm.RecalculateTangents();
                var path = $"{MeshDir}/{fixedOf.Count:000}.asset"; AssetDatabase.CreateAsset(fm, path);
                fixedOf[m] = fm; uses[m] = new List<string>();
                tsv.Append($"{m.name}\t{ratio:F3}\t{ag:F2}\t");
                tsv.Append("#" + fixedOf.Count + "\n");
            }
            mf.sharedMesh = fm; nR++; uses[m].Add(PathOf(mf.transform));
        }
        var lines = tsv.ToString().Split('\n').ToList(); int li = 1;
        foreach (var kv in fixedOf) { if (li < lines.Count) lines[li] = lines[li].Substring(0, lines[li].LastIndexOf('\t') + 1) + string.Join(" ; ", uses[kv.Key]); li++; }
        File.WriteAllText(Path.Combine(Work, "翻面清单.tsv"), string.Join("\n", lines), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(Work, "README.md"), "# 头显预览：里外翻家具网格修正\n\n- 脚本：DscFlipFix.cs（DscHmdPack.Make 里调用，在烘遮挡/可见集/合并之前）\n- 原因：12-16 账房小边几 WD10_12 头显上发白，查到网格绕序和法线都朝里；真机上 glTF 双面材质的背面发白\n- 判定：本地有向体积 < -2% 包围盒体积\n- 修法：三角形反绕，法线原本与绕序一致的一起取反；只换预览场景里的网格引用，原 GLB/原场景不动\n- 清单：翻面清单.tsv（网格、体积比、法线一致比例、用到的件）\n- 回退：本目录放一个 不翻面.txt 再打包\n", new UTF8Encoding(false));
        Debug.Log($"HMDPACK 翻面修正：{fixedOf.Count} 个网格 / {nR} 个渲染件，清单 {Work}\\翻面清单.tsv");
        return fixedOf.Count;
    }
}
