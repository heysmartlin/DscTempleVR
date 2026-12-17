// 12-17 只读探针：檐彩 TJ_S1–S4、鼎、Yun19 子件（找扇子/花）的包围盒与结构，不存盘
using System.IO; using System.Linq; using System.Text;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
public static class DscWedProbe
{
    public static void Batch()
    {
        var sb = new StringBuilder();
        EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple_摆放_1213.unity", OpenSceneMode.Single);
        Bounds B(GameObject g) { var rs = g.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
        int Tri(GameObject g) => g.GetComponentsInChildren<MeshFilter>(true).Sum(m => m.sharedMesh && m.sharedMesh.isReadable ? m.sharedMesh.triangles.Length / 3 : 0);
        string P(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
        void D(GameObject g, int depth, int maxd)
        {
            var b = B(g); sb.AppendLine($"{new string(' ', depth * 2)}{g.name} act={g.activeInHierarchy} min={b.min.ToString("F2")} max={b.max.ToString("F2")} tri={Tri(g)} kids={g.transform.childCount} mats={string.Join(",", g.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name).Distinct().Take(6))}");
            if (depth < maxd) foreach (Transform c in g.transform) D(c.gameObject, depth + 1, maxd);
        }
        var all = Object.FindObjectsOfType<Transform>(true);
        sb.AppendLine("== 檐彩");
        foreach (var t in all.Where(t => t.name.StartsWith("TJ_S"))) { sb.AppendLine(P(t)); D(t.gameObject, 1, 2); }
        sb.AppendLine("== 鼎");
        foreach (var t in all.Where(t => t.name.Contains("鼎") || t.name.ToLower().Contains("ding"))) { sb.AppendLine(P(t)); D(t.gameObject, 1, 0); }
        sb.AppendLine("== Yun19");
        var y = all.FirstOrDefault(t => t.name == "Yun19"); if (y) D(y.gameObject, 0, 2);
        sb.AppendLine("== 正门婚礼布置");
        var gte = all.FirstOrDefault(t => t.name == "正门婚礼布置_1217"); if (gte) D(gte.gameObject, 0, 1);
        File.WriteAllText(@"C:\dsc_work\wed1217\probe_wed.txt", sb.ToString(), new UTF8Encoding(true));
        EditorApplication.Exit(0);
    }
}
