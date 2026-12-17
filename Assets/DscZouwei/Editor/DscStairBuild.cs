// 12-14 水榭东北角加台阶（用户点名）：水榭台面约 1.25 m、东边园子约 0.80 m，中间 0.45 m 直坎没有踏步（④ 邓世昌在这里上下）。
// 在 unitylatest 建根「水榭东北角台阶_1214」：贴着水榭东沿做两级踏步（三个 15 cm 踢面：园子→踏步→踏步→台面），宽 1.2 m、踏面深 0.30 m。
// 踏步块名字用 bt_ 开头：走位测量把它当建筑地面（能踩）。材质取水榭东沿立面的石材。
// 批处理：-executeMethod DscStairBuild.Batch  → 日志 C:/dsc_work/zwdsc/stair_log.txt；菜单 DSC/走位/水榭东北角台阶
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DscStairBuild
{
    const string ROOT = "水榭东北角台阶_1214";
    const float ZC = 42.5f, WIDTH = 1.2f, TREAD = 0.30f;
    static readonly StringBuilder L = new StringBuilder();
    static void Log(string s) { L.AppendLine(s); Debug.Log("DSC_ST " + s); }
    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static void Batch()
    {
        int code = 0;
        try { Run(); } catch (Exception e) { Log("ERR " + e); code = 1; }
        File.WriteAllText("C:/dsc_work/zwdsc/stair_log.txt", L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }

    [MenuItem("DSC/走位/水榭东北角台阶（重建）")]
    public static void Menu() { Run(); }

    static bool Down(float x, float z, float y0, out RaycastHit hit)
    {
        var org = new Vector3(x, y0, z);
        for (int k = 0; k < 8; k++)
        {
            if (!Physics.Raycast(org, Vector3.down, out hit, 10f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y > 0.7f) return true;
            org.y = hit.point.y - 0.004f;
        }
        hit = default; return false;
    }

    static Material MatAt(RaycastHit h)
    {
        var mc = h.collider as MeshCollider; var r = h.collider.GetComponent<Renderer>();
        if (!r) return null;
        var mats = r.sharedMaterials;
        if (mc && mc.sharedMesh && h.triangleIndex >= 0)
        {
            var m = mc.sharedMesh; int ti = h.triangleIndex * 3;
            for (int i = 0; i < m.subMeshCount; i++)
            {
                var sm = m.GetSubMesh(i);
                if (ti >= sm.indexStart && ti < sm.indexStart + sm.indexCount) return i < mats.Length ? mats[i] : mats[0];
            }
        }
        return mats.Length > 0 ? mats[0] : null;
    }

    static void Run()
    {
        var temple = EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple.unity", OpenSceneMode.Single);
        var ul = EditorSceneManager.OpenScene("Assets/Temple/Scenes/unitylatest.unity", OpenSceneMode.Additive);
        foreach (var g in ul.GetRootGameObjects()) if (g.name == ROOT) { UnityEngine.Object.DestroyImmediate(g); Log("删掉旧的 " + ROOT); }
        // 建筑网格临时加碰撞（Temple 场景不保存）
        var troot = GameObject.Find("Temple"); int nc = 0;
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; if (!(n.StartsWith("bt_") || n.StartsWith("bv_"))) continue;
            if (!mf.gameObject.activeInHierarchy || mf.GetComponent<Collider>() || !mf.sharedMesh) continue;
            if (mf.sharedMesh.GetTopology(0) != MeshTopology.Triangles) continue;
            mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; nc++;
        }
        Physics.SyncTransforms();
        Log("临时碰撞 " + nc);
        // 1) 量水榭东沿：三条线（z = 中、南、北）从西往东扫，台面 → 园子的跳变处
        float hi = 0, lo = 0; var edges = new List<float>(); string hiName = "", loName = "";
        foreach (var z in new[] { ZC, ZC - WIDTH / 2 + 0.05f, ZC + WIDTH / 2 - 0.05f })
        {
            float prev = float.NaN, xe = float.NaN;
            for (float x = 16.3f; x <= 17.6f; x += 0.005f)
            {
                if (!Down(x, z, 2.6f, out var h)) continue;
                if (!float.IsNaN(prev) && prev - h.point.y > 0.3f) { xe = x - 0.0025f; break; }
                prev = h.point.y;
            }
            Log("z " + F(z) + " 东沿 x " + F(xe));
            if (!float.IsNaN(xe)) edges.Add(xe);
        }
        if (edges.Count == 0) throw new Exception("找不到水榭东沿");
        edges.Sort(); float XE = edges[edges.Count / 2];
        if (Down(XE - 0.15f, ZC, 2.6f, out var ht)) { hi = ht.point.y; hiName = ht.collider.name; }
        if (Down(XE + 0.80f, ZC, 2.6f, out var hl)) { lo = hl.point.y; loName = hl.collider.name; }
        float rise = hi - lo;
        Log("台面 " + F(hi) + "（" + hiName + "） 园子 " + F(lo) + "（" + loName + "） 高差 " + F(rise) + "  东沿 x " + F(XE) + " （三条线 " + string.Join(",", edges.ConvertAll(F)) + "）");
        if (rise < 0.25f || rise > 0.7f) throw new Exception("高差不对：" + rise);
        int nr = Mathf.Max(2, Mathf.RoundToInt(rise / 0.15f)); float h1 = rise / nr;
        // 2) 材质：水榭东沿立面（从园子往西水平打）
        Material mat = null;
        if (Physics.Raycast(new Vector3(XE + 1.0f, lo + rise * 0.5f, ZC), Vector3.left, out var hv, 2f, ~0, QueryTriggerInteraction.Ignore))
        { mat = MatAt(hv); Log("立面 " + hv.collider.name + " 材质 " + (mat ? mat.name : "无") + " 立面 x " + F(hv.point.x)); }
        if (!mat) { mat = MatAt(ht); Log("用台面材质 " + (mat ? mat.name : "无")); }
        // 3) 踏步块（nr-1 级，从台面往东一级级下到园子）
        var root = new GameObject(ROOT);
        SceneManagerMove(root, ul);
        for (int i = 1; i < nr; i++)
        {
            float top = hi - i * h1;
            float x0 = XE + (i - 1) * TREAD, x1 = XE + i * TREAD;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "bt_水榭台阶_" + i;
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3((x0 + x1) / 2f, (top + lo - 0.05f) / 2f, ZC);
            go.transform.localScale = new Vector3(x1 - x0, top - lo + 0.05f, WIDTH);
            if (mat) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            Log("踏步 " + i + "：踏面高 " + F(top) + "，x " + F(x0) + "–" + F(x1) + "，z " + F(ZC - WIDTH / 2) + "–" + F(ZC + WIDTH / 2));
        }
        Log("共 " + nr + " 个踢面，每个 " + F(h1) + " m；踏面深 " + F(TREAD) + " m，宽 " + F(WIDTH) + " m");
        EditorSceneManager.MarkSceneDirty(ul);
        EditorSceneManager.SaveScene(ul);
        Log("已保存 unitylatest（Temple 没保存）");
    }

    static void SceneManagerMove(GameObject g, UnityEngine.SceneManagement.Scene s) { UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, s); }
}
