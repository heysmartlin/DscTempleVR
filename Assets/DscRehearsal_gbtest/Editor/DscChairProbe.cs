// 12-18 水榭木摇椅（S01）：只读 Temple_摆放_1213，不存场景。摇椅、小桌、周边家具世界坐标网格 → OBJ（Unity 原始坐标，按物体分组）
using System.IO; using System.Linq; using System.Text; using System.Globalization;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine;
public static class DscChairProbe
{
    static string F(float v) => v.ToString("F5", CultureInfo.InvariantCulture);
    static int Dump(StringBuilder obj, Transform root, string grp, int vb)
    {
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable && false) continue; var M = mf.transform.localToWorldMatrix;
            obj.AppendLine($"o {grp}|{mf.name}");
            foreach (var v in m.vertices) { var w = M.MultiplyPoint3x4(v); obj.AppendLine($"v {F(w.x)} {F(w.y)} {F(w.z)}"); }
            var tr = m.triangles; for (int i = 0; i < tr.Length; i += 3) obj.AppendLine($"f {tr[i] + vb} {tr[i + 1] + vb} {tr[i + 2] + vb}");
            vb += m.vertexCount;
        }
        return vb;
    }
    public static void Run()
    {
        var outd = "C:/dsc_work/clipdiag1217/chair/";
        var sb = new StringBuilder();
        EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple_摆放_1213.unity", OpenSceneMode.Single);
        var all = Object.FindObjectsOfType<Transform>(true);
        var chair = all.First(t => t.name == "WD01_05_木摇椅");
        var table = all.FirstOrDefault(t => t.name.StartsWith("WD01_27"));
        var obj = new StringBuilder(); int vb = 1;
        vb = Dump(obj, chair, "CHAIR", vb);
        if (table) vb = Dump(obj, table, "TABLE", vb);
        File.WriteAllText(outd + "wd05_world.obj", obj.ToString());
        sb.AppendLine($"CHAIR {chair.name} pos {F(chair.position.x)} {F(chair.position.y)} {F(chair.position.z)} rot {F(chair.eulerAngles.y)} active {chair.gameObject.activeInHierarchy}");
        if (table) sb.AppendLine($"TABLE {table.name} pos {F(table.position.x)} {F(table.position.y)} {F(table.position.z)} rot {F(table.eulerAngles.y)}");
        // 周边：摇椅 2 m 内、尺寸 < 2.5 m 的网格（家具、台阶、门洞墙）
        var near = new StringBuilder(); int nb = 1; var c = chair.position;
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (!r.gameObject.activeInHierarchy) continue;
            var b = r.bounds; if (b.size.magnitude > 4f) continue;
            var d = new Vector2(b.center.x - c.x, b.center.z - c.z).magnitude; if (d > 2.2f || b.max.y < 1.2f || b.min.y > 2.6f) continue;
            if (r.transform.IsChildOf(chair) || (table && r.transform.IsChildOf(table))) continue;
            var path = r.name; var p = r.transform.parent; for (int k = 0; k < 3 && p; k++, p = p.parent) path = p.name + "/" + path;
            sb.AppendLine($"NEAR {path} center {F(b.center.x)} {F(b.center.y)} {F(b.center.z)} size {F(b.size.x)} {F(b.size.y)} {F(b.size.z)}");
            nb = Dump(near, r.transform, path.Replace(' ', '_'), nb);
        }
        File.WriteAllText(outd + "wd05_near.obj", near.ToString());
        foreach (var d in new[] { new Vector3(1.0f, 0, 0), new Vector3(-1.0f, 0, 0), new Vector3(0, 0, 1.0f), new Vector3(0, 0, -1.0f) })
        {
            var o = c + d + Vector3.up * 3f;
            if (Physics.Raycast(o, Vector3.down, out var h, 10f)) sb.AppendLine($"GROUND {F(o.x)} {F(o.z)} y {F(h.point.y)} hit {h.collider.name}"); else sb.AppendLine($"GROUND {F(o.x)} {F(o.z)} none");
        }
        File.WriteAllText(outd + "probe3.txt", sb.ToString(), Encoding.UTF8);
        EditorApplication.Exit(0);
    }
}
