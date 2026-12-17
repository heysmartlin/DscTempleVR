// 12-17 头显预览副本：天井戏曲人物换减面版（Assets/XQFigures/hmd/XQnn_hmd.glb，1.2 万面、1024 贴图；原件 4 万面不动），
//   挂三折切换（左手 X）和可见件诊断。过程文件 C:\dsc_work\hmd_dec_20261216\xq
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
public static class DscXqHmd
{
    static void Log(string s) { Debug.Log("HMDPACK XQ " + s); }
    public static void Apply(Scene sc)
    {
        var op = Object.FindObjectsOfType<Dsc.Stage.WeddingOpera17>(true).FirstOrDefault();
        if (!op) { Log("没有三折戏台"); return; }
        int n = 0; long t0 = 0, t1 = 0;
        foreach (var f in op.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("XQ0") && t.parent && t.parent.name.StartsWith("戏位_")).ToArray())
        {
            var code = f.name.Substring(0, 4);
            var hp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/XQFigures/hmd/" + code + "_hmd.glb");
            if (!hp) { Log("缺减面件 " + code); continue; }
            var rs0 = f.GetComponentsInChildren<Renderer>(true); var b0 = rs0[0].bounds; foreach (var r in rs0) b0.Encapsulate(r.bounds);
            t0 += f.GetComponentsInChildren<MeshFilter>(true).Sum(m => m.sharedMesh ? m.sharedMesh.triangles.Length / 3 : 0);
            var h = (GameObject)Object.Instantiate(hp, f.parent);
            h.name = f.name + "_hmd"; h.transform.localPosition = f.localPosition; h.transform.localRotation = f.localRotation; h.transform.localScale = f.localScale;
            var rs1 = h.GetComponentsInChildren<Renderer>(true); var b1 = rs1[0].bounds; foreach (var r in rs1) b1.Encapsulate(r.bounds);
            var off = new Vector3(b0.center.x - b1.center.x, b0.min.y - b1.min.y, b0.center.z - b1.center.z);
            if (off.magnitude > 0.02f) h.transform.position += off;
            foreach (var r in rs1) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            DscWed1217.Gauze(rs1);
            t1 += h.GetComponentsInChildren<MeshFilter>(true).Sum(m => m.sharedMesh ? m.sharedMesh.triangles.Length / 3 : 0);
            Log($"{f.name}（{op.transform.Cast<Transform>().FirstOrDefault(s => f.IsChildOf(s))?.name}）换减面版，包围盒差 {off.magnitude:F3} m{(off.magnitude > 0.02f ? "（已对齐）" : "")}，尺寸 {b0.size.ToString("F2")} → {b1.size.ToString("F2")}");
            Object.DestroyImmediate(f.gameObject); n++;
        }
        Log($"戏曲人物换减面 {n} 个：{t0 / 1000}k → {t1 / 1000}k 面");
        var sw = op.GetComponent<DscOperaSwitch>() ?? op.gameObject.AddComponent<DscOperaSwitch>(); sw.op = op; EditorUtility.SetDirty(op.gameObject);
        var vr = Object.FindObjectOfType<TempleVR>();
        if (vr) { var vl = vr.GetComponent<DscVisLog>() ?? vr.gameObject.AddComponent<DscVisLog>(); vl.vr = vr; EditorUtility.SetDirty(vr.gameObject); }
        Log("挂三折切换（左手 X）和可见件诊断");
    }
}
