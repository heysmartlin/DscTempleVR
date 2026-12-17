using System;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class DscFit
{
    static string PathOf(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

    // 探测：所有激活网格加碰撞体，沿给定射线列出全部命中
    public static void BatchProbe()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/fit1213/out_Probe"; int code = 0;
        try
        {
            EditorSceneManager.OpenScene(FitScene, OpenSceneMode.Single);
            int nc = 0;
            foreach (var mf in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                var m = mf.sharedMesh; if (!m || mf.GetComponent<Collider>()) continue;
                bool tri = true; for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) tri = false;
                if (!tri) continue;
                var r = mf.GetComponent<MeshRenderer>(); if (!r || !r.enabled) continue;
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m; nc++;
            }
            Physics.SyncTransforms(); Physics.queriesHitBackfaces = true;
            Log("probe colliders " + nc);
            var rays = (Arg("-dscfitrays=") ?? "").Split(';');
            foreach (var rs in rays)
            {
                if (rs.Trim() == "") continue;
                var a = rs.Split(',').Select(P).ToArray();   // ox,oy,oz,dx,dz,len
                var org = new Vector3(a[0], a[1], a[2]); var dir = (a.Length > 6 ? new Vector3(a[3], a[6], a[4]) : new Vector3(a[3], 0, a[4])).normalized;
                var hits = Physics.RaycastAll(org, dir, a[5]).OrderBy(h => h.distance);
                Log($"RAY o=({a[0]:F2},{a[1]:F2},{a[2]:F2}) d=({dir.x:F0},{dir.y:F0},{dir.z:F0})");
                foreach (var h in hits)
                {
                    var mr = h.collider.GetComponent<MeshRenderer>();
                    string mat = mr && mr.sharedMaterial ? mr.sharedMaterial.name : "-";
                    Log($"  hit {h.distance:F2} p=({h.point.x:F2},{h.point.y:F2},{h.point.z:F2}) n=({h.normal.x:F1},{h.normal.z:F1}) {PathOf(h.collider.transform)} mat={mat} active={h.collider.gameObject.activeInHierarchy}");
                }
            }
        }
        catch (Exception e) { Log("ERR " + e); code = 1; }
        Finish(o, "probe_log.txt", code);
    }
}
