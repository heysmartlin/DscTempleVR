// 12-17 只读探针 2：树池里那株小树在合并网格里的连通块；树池/书房/门前地面高度
using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement; using System.IO; using System.Text; using System.Collections.Generic;
public static class DscR7Probe2 {
    static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    public static float GroundY(float x, float z, float maxY) {
        float best = -99; var o = new Vector3(x, maxY, z);
        foreach (var mf in Object.FindObjectsOfType<MeshFilter>()) {
            var r = mf.GetComponent<Renderer>(); if (!r || !r.enabled || !mf.sharedMesh) continue;
            var b = r.bounds; if (x < b.min.x || x > b.max.x || z < b.min.z || z > b.max.z || b.min.y > maxY) continue;
            if (mf.sharedMesh.vertexCount > 200000 || !mf.sharedMesh.isReadable) continue;
            var v = mf.sharedMesh.vertices; var t = mf.sharedMesh.triangles; var m = mf.transform.localToWorldMatrix;
            for (int i = 0; i < t.Length; i += 3) {
                Vector3 a = m.MultiplyPoint3x4(v[t[i]]), bb = m.MultiplyPoint3x4(v[t[i + 1]]), c = m.MultiplyPoint3x4(v[t[i + 2]]);
                var n = Vector3.Cross(bb - a, c - a); if (Mathf.Abs(n.y) < 1e-6f) continue;
                // 重心坐标判断 (x,z) 在三角形里
                float d = (bb.z - c.z) * (a.x - c.x) + (c.x - bb.x) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                float l1 = ((bb.z - c.z) * (x - c.x) + (c.x - bb.x) * (z - c.z)) / d, l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d, l3 = 1 - l1 - l2;
                if (l1 < 0 || l2 < 0 || l3 < 0) continue; float y = l1 * a.y + l2 * bb.y + l3 * c.y;
                if (y <= maxY && y > best) best = y;
            }
        }
        return best;
    }
    public static void Batch() {
        var sb = new StringBuilder();
        EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple_摆放_1213.unity");
        var P = new Vector2(14.42f, 16.5f);
        foreach (var mf in Object.FindObjectsOfType<MeshFilter>(true)) {
            var r = mf.GetComponent<Renderer>(); if (!r || !mf.sharedMesh) continue; var b = r.bounds;
            if (P.x < b.min.x - 3 || P.x > b.max.x + 3 || P.y < b.min.z - 3 || P.y > b.max.z + 3) continue;
            if (!Path(mf.transform).StartsWith("Temple/")) continue;
            var me = mf.sharedMesh; if (!me.isReadable) { sb.AppendLine($"不可读 {Path(mf.transform)}"); continue; }
            var v = me.vertices; var t = me.triangles; var m = mf.transform.localToWorldMatrix;
            // 按位置焊接的并查集
            var key = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 1000); if (!key.TryGetValue(k, out var j)) { j = key.Count; key[k] = j; } id[i] = j; }
            var par = new int[key.Count]; for (int i = 0; i < par.Length; i++) par[i] = i;
            int F(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            for (int i = 0; i < t.Length; i += 3) { int a = F(id[t[i]]), bq = F(id[t[i + 1]]), c = F(id[t[i + 2]]); par[bq] = a; par[F(c)] = a; }
            var comp = new Dictionary<int, (Vector3 mn, Vector3 mx, int n)>();
            for (int i = 0; i < t.Length; i += 3) {
                int c = F(id[t[i]]); var w = m.MultiplyPoint3x4(v[t[i]]);
                if (!comp.TryGetValue(c, out var q)) q = (w, w, 0);
                for (int k = 0; k < 3; k++) { var ww = m.MultiplyPoint3x4(v[t[i + k]]); q.mn = Vector3.Min(q.mn, ww); q.mx = Vector3.Max(q.mx, ww); }
                q.n++; comp[c] = q;
            }
            foreach (var q in comp.Values) {
                var c = (q.mn + q.mx) / 2; if ((new Vector2(c.x, c.z) - P).magnitude > 2.2f) continue;
                if (q.mx.x - q.mn.x > 5 || q.mx.z - q.mn.z > 5) continue;
                sb.AppendLine($"{Path(mf.transform)} act={mf.gameObject.activeInHierarchy} mat={r.sharedMaterial?.name} 块 ({q.mn.x:F2},{q.mn.y:F2},{q.mn.z:F2})–({q.mx.x:F2},{q.mx.y:F2},{q.mx.z:F2}) tris={q.n}");
            }
        }
        foreach (var p in new[] { new Vector2(14.42f, 16.5f), new Vector2(13.6f, 16.5f), new Vector2(15.2f, 16.0f), new Vector2(12.98f, 15.45f), new Vector2(16.4f, 15.9f), new Vector2(12.8f, 16.5f), new Vector2(12.6f, 16.5f) })
            sb.AppendLine($"地面 ({p.x},{p.y}) y={GroundY(p.x, p.y, 3f):F3}");
        File.WriteAllText(@"C:\dsc_work\r7_1217\probe2.txt", sb.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(0);
    }
}
