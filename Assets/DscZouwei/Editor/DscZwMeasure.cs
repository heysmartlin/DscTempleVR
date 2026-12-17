// 邓世昌走位动作 · 场景测量 12-13（只读，不存盘）
// 读 <out>/req.json：每场的时刻、测量范围、射线起点高度 y0
// → 每场一份高度图 hm_ZWnn.bin：5 cm 一格，每格从 y0 往下连续打射线，记下最多 4 个朝上的面（高度 / 法线y / 物体号）
// → objs.json：物体号 → 名字、来源（建筑 / 导览道具 / 走位虚拟道具）、时刻、包围盒
// 道具按该场所在时刻显隐（导览 TourProp.moment），走位_1211 里只开该场那一组；胶囊（角色）本来就没有碰撞体。
// 批处理：-executeMethod DscZwMeasure.Batch -zmout=C:/dsc_work/zwdsc/measure
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Tour;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DscZwMeasure
{
    [Serializable] class RS { public string no; public int moment; public float x0, z0, x1, z1, y0; }
    [Serializable] class Req { public float res; public RS[] scenes; }

    static readonly StringBuilder L = new StringBuilder();
    static void Log(string s) { L.AppendLine(s); Debug.Log("DSC_ZM " + s); }
    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }
    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", " ");
    static string PathOf(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

    public static void Batch()
    {
        var o = Arg("-zmout=") ?? "C:/dsc_work/zwdsc/measure";
        Directory.CreateDirectory(o);
        int r = 1;
        try { r = Run(o); } catch (Exception e) { Log("ERR " + e); }
        File.WriteAllText(Path.Combine(o, "zm_log.txt"), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(r);
    }

    static bool TriMesh(Mesh m)
    {
        if (!m) return false;
        for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) return false;
        return true;
    }

    class Obj { public int id; public string name, path, kind; public int moment = -99; public Bounds b; }

    static int Run(string o)
    {
        var req = JsonUtility.FromJson<Req>(File.ReadAllText(Path.Combine(o, "req.json")));
        float res = req.res > 0 ? req.res : 0.05f;
        var temple = EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple.unity", OpenSceneMode.Single);
        var ul = EditorSceneManager.OpenScene("Assets/Temple/Scenes/unitylatest.unity", OpenSceneMode.Additive);
        Physics.queriesHitBackfaces = false;

        // 1) 建筑：bt_/bv_ 加网格碰撞（和走位、导览搭建一样）
        int nc = 0;
        var troot = GameObject.Find("Temple");
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; if (!(n.StartsWith("bt_") || n.StartsWith("bv_"))) continue;
            if (!mf.gameObject.activeInHierarchy || !TriMesh(mf.sharedMesh) || mf.GetComponent<Collider>()) continue;
            mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; nc++;
        }
        // 2) 不参与测量的：会动的动物、我自己的走位动作组
        foreach (var g in ul.GetRootGameObjects().Concat(temple.GetRootGameObjects()))
            if (g.name.StartsWith("互动狗") || g.name.StartsWith("正门鸡鸭") || g.name.StartsWith("邓世昌走位动作")) g.SetActive(false);
        var tour = ul.GetRootGameObjects().FirstOrDefault(g => g.name == "导览_1211");
        var props = tour ? tour.GetComponentsInChildren<TourProp>(true).ToList() : new List<TourProp>();
        if (tour) foreach (var gd in tour.GetComponentsInChildren<TourGuide>(true)) gd.gameObject.SetActive(false);
        foreach (var p in props)
            foreach (var mf in p.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!TriMesh(mf.sharedMesh) || mf.GetComponent<Collider>()) continue;
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; nc++;
            }
        var zw = ul.GetRootGameObjects().FirstOrDefault(g => g.name == "走位_1211");
        if (zw) foreach (var t in zw.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("虚拟·") && !t.GetComponent<Collider>()) { t.gameObject.AddComponent<BoxCollider>(); nc++; }
        Log("colliders +" + nc + " tourProps " + props.Count + " zw " + (zw ? "yes" : "no"));

        // 3) 物体表：碰撞体 → 报告用的物体（导览道具 / 虚拟道具 / 建筑网格）
        var objs = new List<Obj>(); var byGo = new Dictionary<GameObject, Obj>(); var byCol = new Dictionary<Collider, Obj>();
        Obj ObjOf(Collider col)
        {
            if (byCol.TryGetValue(col, out var hit)) return hit;
            GameObject go = col.gameObject; string kind = "other"; int mo = -99;
            var tp = col.GetComponentInParent<TourProp>(true);
            if (tp) { go = tp.gameObject; kind = "prop"; mo = tp.moment; }
            else if (col.name.StartsWith("虚拟·")) kind = "virt";
            else if (col.name.StartsWith("bt_") || col.name.StartsWith("bv_")) kind = "temple";
            if (!byGo.TryGetValue(go, out var ob))
            {
                ob = new Obj { id = objs.Count, name = go.name, path = PathOf(go.transform), kind = kind, moment = mo };
                var rends = go.GetComponentsInChildren<Renderer>(true).Where(r0 => r0.enabled).ToList();
                ob.b = rends.Count > 0 ? rends.Select(r0 => r0.bounds).Aggregate((b1, b2) => { b1.Encapsulate(b2); return b1; }) : col.bounds;
                objs.Add(ob); byGo[go] = ob;
            }
            byCol[col] = ob; return ob;
        }

        // 4) 每场高度图
        var hitsY = new float[4]; var hitsN = new float[4]; var hitsI = new int[4];
        var manifest = new StringBuilder("[");
        int si = 0;
        foreach (var rs in req.scenes)
        {
            foreach (var p in props) p.gameObject.SetActive(p.moment < 0 || p.moment == rs.moment);
            if (zw) foreach (Transform c in zw.transform) c.gameObject.SetActive(c.name.StartsWith(rs.no + " "));
            Physics.SyncTransforms();
            int nx = Mathf.FloorToInt((rs.x1 - rs.x0) / res) + 1, nz = Mathf.FloorToInt((rs.z1 - rs.z0) / res) + 1;
            var hy = new float[nx * nz * 4]; var hn = new byte[nx * nz * 4]; var hid = new short[nx * nz * 4];
            int nray = 0, nempty = 0;
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    int cnt = 0;
                    var org = new Vector3(rs.x0 + ix * res, rs.y0, rs.z0 + iz * res);
                    float remain = rs.y0 + 6f;
                    for (int k = 0; k < 12 && remain > 0f; k++)
                    {
                        nray++;
                        if (!Physics.Raycast(org, Vector3.down, out var h, remain, ~0, QueryTriggerInteraction.Ignore)) break;
                        if (h.normal.y > 0.3f && cnt < 4) { hitsY[cnt] = h.point.y; hitsN[cnt] = h.normal.y; hitsI[cnt] = ObjOf(h.collider).id; cnt++; }
                        float ny = h.point.y - 0.004f; remain -= org.y - ny; org.y = ny;
                    }
                    int b = (iz * nx + ix) * 4;
                    for (int k = 0; k < 4; k++)
                    {
                        hy[b + k] = k < cnt ? hitsY[k] : float.NaN;
                        hn[b + k] = (byte)(k < cnt ? Mathf.RoundToInt(Mathf.Clamp01(hitsN[k]) * 200f) : 0);
                        hid[b + k] = (short)(k < cnt ? hitsI[k] : -1);
                    }
                    if (cnt == 0) nempty++;
                }
            using (var fs = new FileStream(Path.Combine(o, "hm_" + rs.no + ".bin"), FileMode.Create))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(nx); bw.Write(nz); bw.Write(rs.x0); bw.Write(rs.z0); bw.Write(res);
                foreach (var v in hy) bw.Write(v);
                bw.Write(hn);
                foreach (var v in hid) bw.Write(v);
            }
            // 这一刻场景里开着的导览道具（不论在不在范围里，给对照用）
            var act = props.Where(p => p.gameObject.activeInHierarchy).Select(p =>
            {
                var rr = p.GetComponentsInChildren<Renderer>(true).Where(r1 => r1.enabled).ToList();
                var bb = rr.Count > 0 ? rr.Select(r1 => r1.bounds).Aggregate((b3, b4) => { b3.Encapsulate(b4); return b3; }) : new Bounds(p.transform.position, Vector3.zero);
                return "{\"name\":\"" + Esc(p.name) + "\",\"c\":[" + F(bb.center.x) + "," + F(bb.center.y) + "," + F(bb.center.z) + "],\"s\":[" + F(bb.size.x) + "," + F(bb.size.y) + "," + F(bb.size.z) + "],\"yaw\":" + F(p.transform.eulerAngles.y) + "}";
            });
            manifest.Append((si++ > 0 ? "," : "") + "{\"no\":\"" + rs.no + "\",\"nx\":" + nx + ",\"nz\":" + nz + ",\"x0\":" + F(rs.x0) + ",\"z0\":" + F(rs.z0) + ",\"res\":" + F(res) + ",\"props\":[" + string.Join(",", act) + "]}");
            Log(rs.no + " m" + rs.moment + " " + nx + "x" + nz + " rays " + nray + " 空格 " + nempty);
        }
        manifest.Append("]");
        File.WriteAllText(Path.Combine(o, "scenes.json"), manifest.ToString(), new UTF8Encoding(false));
        var oj = new StringBuilder("[");
        for (int i = 0; i < objs.Count; i++)
        {
            var ob = objs[i];
            oj.Append((i > 0 ? "," : "") + "{\"id\":" + ob.id + ",\"name\":\"" + Esc(ob.name) + "\",\"path\":\"" + Esc(ob.path) + "\",\"kind\":\"" + ob.kind + "\",\"moment\":" + ob.moment
                + ",\"c\":[" + F(ob.b.center.x) + "," + F(ob.b.center.y) + "," + F(ob.b.center.z) + "],\"s\":[" + F(ob.b.size.x) + "," + F(ob.b.size.y) + "," + F(ob.b.size.z) + "]}");
        }
        oj.Append("]");
        File.WriteAllText(Path.Combine(o, "objs.json"), oj.ToString(), new UTF8Encoding(false));
        Log("objs " + objs.Count + " DONE");
        return 0;
    }
}
