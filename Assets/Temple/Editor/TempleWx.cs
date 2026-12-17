// 11-18 外销界画·清晨：DSC/Baked 运行时按材质底色换色，要每个顶点知道自己的底色 _C。
// 有砖瓦的烘焙块当初存了顶点色，没有砖瓦的块（地坪、木作、门…）没存 → 这里只给 Baked/bt_*.asset 里缺顶点色的网格补上 colors。
// 做法：按 TempleBuild.BuildStyled 同样的规则重算每块（faces_gi_x_y）每个子网格的材质名，与 Generated 里存下的 faces 网格逐子网格核对三角数，
//      再按三角形重心把烘焙块的三角形对回 faces 的子网格 → 材质 m_<名>.mat 的 _C。
// 不重烘、不动场景、不跑 TempleBuild.Setup / TempleBake.Bake；只改网格的顶点色通道。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class TempleWx
{
    const string Root = "Assets/Temple";
    const float CS = 8f;
    static Vector3Int Key(Vector3 c) => new Vector3Int(Mathf.RoundToInt(c.x * 500f), Mathf.RoundToInt(c.y * 500f), Mathf.RoundToInt(c.z * 500f));

    public static void AddColors()
    {
        var face = new HashSet<string>();
        foreach (var line in File.ReadAllLines(Root + "/Model/mats.txt")) { var p = line.Split(' '); if (p.Length >= 21 && p[1] == "face") face.Add(p[0]); }
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/temple.glb");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(glb); inst.transform.rotation = Quaternion.Euler(0, 180, 0);
        var chunkMats = new Dictionary<string, List<(string name, int n)>>();
        int gi = 0;
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
        {
            var m = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials; var M = r.transform.localToWorldMatrix;
            var wv = m.vertices.Select(v => M.MultiplyPoint3x4(v)).ToArray();
            var subs = new List<int[]>(); var names = new List<string>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                string name = s < mats.Length && mats[s] ? mats[s].name : "";
                if (m.GetTopology(s) != MeshTopology.Triangles || !face.Contains(name)) continue;
                subs.Add(m.GetIndices(s)); names.Add(name);
            }
            if (subs.Count == 0) continue;
            var cells = new Dictionary<Vector2Int, int[]>();
            for (int s = 0; s < subs.Count; s++)
            {
                var I = subs[s];
                for (int t = 0; t + 2 < I.Length; t += 3)
                {
                    var c = (wv[I[t]] + wv[I[t + 1]] + wv[I[t + 2]]) / 3f; var k = new Vector2Int(Mathf.FloorToInt(c.x / CS), Mathf.FloorToInt(c.z / CS));
                    if (!cells.TryGetValue(k, out var arr)) cells[k] = arr = new int[subs.Count];
                    arr[s] += 3;
                }
            }
            foreach (var cell in cells)
            {
                var L = new List<(string, int)>(); for (int s = 0; s < subs.Count; s++) if (cell.Value[s] > 0) L.Add((names[s], cell.Value[s]));
                chunkMats[gi + "_" + cell.Key.x + "_" + cell.Key.y] = L;
            }
            gi++;
        }
        UnityEngine.Object.DestroyImmediate(inst);

        var col = new Dictionary<string, Color>();
        Color C(string name)
        {
            if (!col.TryGetValue(name, out var c)) { var mm = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/m_" + name + ".mat"); var v = mm.GetVector("_C"); col[name] = c = new Color(v.x, v.y, v.z, 1f); }
            return c;
        }
        int nMesh = 0, nSkip = 0, nBad = 0; long nTri = 0, nMiss = 0;
        foreach (var path in Directory.GetFiles(Root + "/Baked", "bt_*.asset"))
        {
            var rm = AssetDatabase.LoadAssetAtPath<Mesh>(path.Replace('\\', '/'));
            if (!rm || rm.colors.Length > 0) { nSkip++; continue; }
            string id = Path.GetFileNameWithoutExtension(path).Substring(3); if (id.EndsWith("p")) id = id.Substring(0, id.Length - 1);
            var fm = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/Generated/faces_" + id + ".asset");
            chunkMats.TryGetValue(id, out var L);
            if (!fm || L == null || L.Count != fm.subMeshCount) { Debug.LogWarning("DSC_WX_NOMATCH " + path + " sub=" + (fm ? fm.subMeshCount : -1) + " calc=" + (L != null ? L.Count : -1)); nBad++; continue; }
            bool ok = true; for (int s = 0; s < L.Count; s++) if (fm.GetIndices(s).Length != L[s].n) ok = false;
            if (!ok) { Debug.LogWarning("DSC_WX_COUNT_MISMATCH " + path); nBad++; continue; }
            var FP = fm.vertices; var tri = new Dictionary<Vector3Int, string>();
            for (int s = 0; s < L.Count; s++) { var I = fm.GetIndices(s); for (int t = 0; t + 2 < I.Length; t += 3) tri[Key((FP[I[t]] + FP[I[t + 1]] + FP[I[t + 2]]) / 3f)] = L[s].name; }
            var P = rm.vertices; var vc = new Color[P.Length]; var set = new bool[P.Length];
            for (int s = 0; s < rm.subMeshCount; s++)
            {
                var I = rm.GetIndices(s);
                for (int t = 0; t + 2 < I.Length; t += 3)
                {
                    nTri++;
                    if (!tri.TryGetValue(Key((P[I[t]] + P[I[t + 1]] + P[I[t + 2]]) / 3f), out var name)) { nMiss++; continue; }
                    var c = C(name); for (int k = 0; k < 3; k++) { vc[I[t + k]] = c; set[I[t + k]] = true; }
                }
            }
            for (int i = 0; i < P.Length; i++) if (!set[i]) vc[i] = Color.white;   // 对不上的 = 白（运行时查不到表，不换色）
            rm.colors = vc; EditorUtility.SetDirty(rm); nMesh++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("DSC_WX_COLORS meshes=" + nMesh + " skipped(has colors)=" + nSkip + " bad=" + nBad + " tris=" + nTri + " miss=" + nMiss);
    }
}
