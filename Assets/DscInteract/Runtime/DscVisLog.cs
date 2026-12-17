// 12-17 头显预览诊断：在名字含 watch 的站，每 4 秒记一次「看得见的渲染件」三角面合计和最重的 15 件（DSC_VIS），找卡顿来源用
using System.Linq;
using System.Text;
using UnityEngine;
public class DscVisLog : MonoBehaviour
{
    public TempleVR vr; public string[] watch = { "正厅", "正厅檐下", "正门外" };
    Renderer[] rs; int[] tri; float t;
    void Start()
    {
        rs = FindObjectsOfType<Renderer>(true).Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        tri = rs.Select(r => { Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh; if (!m) return 0; long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i); return (int)(n / 3); }).ToArray();
    }
    void Update()
    {
        if (!vr || vr.ids == null) return; int c = vr.Cur; if (c < 0 || c >= vr.ids.Length || !watch.Contains(vr.ids[c])) return;
        t += Time.unscaledDeltaTime; if (t < 4f) return; t = 0;
        long sum = 0; var top = new System.Collections.Generic.List<(int, string)>();
        for (int i = 0; i < rs.Length; i++) { var r = rs[i]; if (!r || !r.isVisible || !r.enabled) continue; sum += tri[i]; top.Add((tri[i], r.transform.parent ? r.transform.parent.name + "/" + r.name : r.name)); }
        var sb = new StringBuilder($"DSC_VIS st={c} {vr.ids[c]} yaw={Camera.main.transform.eulerAngles.y:0} 可见 {top.Count} 件 {sum / 1000}k：");
        foreach (var (n, nm) in top.OrderByDescending(x => x.Item1).Take(15)) sb.Append($" {nm}={n / 1000f:0.0}k;");
        Debug.Log(sb.ToString());
    }
}
