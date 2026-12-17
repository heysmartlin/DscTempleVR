// 12-16 摆放场景悬空/穿模检查：只读导出世界坐标网格，分析在 Blender 里做（C:\dsc_work\placecheck1216\pc_analyze.py）
// 用法：Unity -batchmode -projectPath ... -buildTarget Android -executeMethod DscPlaceCheck.Export -dscpcout=C:/dsc_work/placecheck1216/exp
// 不存场景。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DscPlaceCheck
{
    const string DefScene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    static StringBuilder log = new StringBuilder();
    static BinaryWriter bin; static StringBuilder idx; static bool firstRec; static long recs;

    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }
    static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    static string F(float v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    static string Path0(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

    static bool UnderLod1(Transform t, Transform stop)
    {
        for (var x = t; x && x != stop; x = x.parent) if (x.name.EndsWith("_LOD1")) return true;
        return false;
    }

    // 一个记录 = 一组三角形（世界坐标）
    static void Rec(string kind, string id, string room, string path, string mat, bool active, List<Vector3> v, List<int> t, string extra = "")
    {
        if (t.Count == 0) return;
        long off = bin.BaseStream.Position;
        bin.Write(v.Count); bin.Write(t.Count / 3);
        var b = new Bounds(v[0], Vector3.zero);
        foreach (var p in v) { bin.Write(p.x); bin.Write(p.y); bin.Write(p.z); b.Encapsulate(p); }
        foreach (var i in t) bin.Write(i);
        idx.Append(firstRec ? "" : ",\n"); firstRec = false;
        idx.Append("{\"kind\":\"" + kind + "\",\"id\":\"" + Esc(id) + "\",\"room\":\"" + Esc(room) + "\",\"path\":\"" + Esc(path) + "\",\"mat\":\"" + Esc(mat ?? "") +
                   "\",\"active\":" + (active ? "true" : "false") + ",\"off\":" + off + ",\"nv\":" + v.Count + ",\"nt\":" + (t.Count / 3) +
                   ",\"min\":[" + F(b.min.x) + "," + F(b.min.y) + "," + F(b.min.z) + "],\"max\":[" + F(b.max.x) + "," + F(b.max.y) + "," + F(b.max.z) + "]" + extra + "}");
        recs++;
    }

    static bool MeshOf(Renderer r, out Mesh m, out Matrix4x4 M)
    {
        m = null; M = r.transform.localToWorldMatrix;
        if (r is SkinnedMeshRenderer sk)
        {
            if (!sk.sharedMesh) return false;
            m = new Mesh(); sk.BakeMesh(m, true);
            M = Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one);
            return true;
        }
        var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return false;
        m = mf.sharedMesh; return true;
    }

    // 物件：把它所有 LOD0 渲染器的三角形并成一个记录
    static void ItemRec(string kind, string id, string room, GameObject go, string extra)
    {
        var v = new List<Vector3>(); var t = new List<int>(); var mats = new List<string>(); int nr = 0, skip = 0;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (!r.gameObject.activeInHierarchy || !r.enabled) { skip++; continue; }
            if (UnderLod1(r.transform, go.transform)) continue;
            var nm = r.gameObject.name;
            if (nm.Contains("提示") || nm.Contains("Hint") || nm.Contains("trigger") || nm.Contains("触发")) { skip++; continue; }
            if (!MeshOf(r, out var m, out var M)) continue;
            Vector3[] mv; try { mv = m.vertices; } catch (Exception e) { log.AppendLine("ERR 读网格 " + Path0(r.transform) + " " + e.Message); continue; }
            if (mv == null || mv.Length == 0) { log.AppendLine("WARN 空网格/不可读 " + Path0(r.transform)); continue; }
            int b0 = v.Count; foreach (var p in mv) v.Add(M.MultiplyPoint3x4(p));
            for (int s = 0; s < m.subMeshCount; s++)
            {
                if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                var tr = m.GetTriangles(s); foreach (var i in tr) t.Add(b0 + i);
                var sm = r.sharedMaterials; if (s < sm.Length && sm[s]) { var mn = sm[s].name; if (!mats.Contains(mn)) mats.Add(mn); }
            }
            nr++;
        }
        if (t.Count == 0) { log.AppendLine("NOMESH " + kind + " " + id + " " + Path0(go.transform) + " skip=" + skip); return; }
        Rec(kind, id, room, Path0(go.transform), string.Join("|", mats), go.activeInHierarchy, v, t, extra + ",\"nr\":" + nr + ",\"skipR\":" + skip);
    }

    // ---------- 问题件特写截图（修前/修后用同一机位）----------
    // 读 -dscpcreq=shots_req.json：[{key, focus:[x,y,z], size, boxes:[[minx,miny,minz,maxx,maxy,maxz],...], cam:[x,y,z]?}]
    // 输出 <out>/<key>.jpg + cams.json（机位，修后复用）
    [Serializable] class SReq { public string key; public float[] focus; public float size; public float[] boxes; public float[] cam; public float[] hint; }
    [Serializable] class SReqs { public SReq[] shots; }
    public static void Shots()
    {
        string o = Arg("-dscpcout=") ?? "C:/dsc_work/placecheck1216/shots"; int code = 0; Directory.CreateDirectory(o);
        try
        {
            var reqs = JsonUtility.FromJson<SReqs>(File.ReadAllText(Arg("-dscpcreq="), Encoding.UTF8));
            var sc = EditorSceneManager.OpenScene(Arg("-dscpcscene=") ?? DefScene, OpenSceneMode.Single);
            var tmp = new List<Component>();
            var troot = GameObject.Find("Temple");
            if (troot) foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || !mf.gameObject.activeInHierarchy || mf.GetComponent<Collider>()) continue;
                    if (!(mf.name.StartsWith("bt_"))) continue;
                    try { tmp.Add(mf.gameObject.AddComponent<MeshCollider>()); ((MeshCollider)tmp[tmp.Count - 1]).sharedMesh = mf.sharedMesh; } catch (Exception) { }
                }
            var froot = GameObject.Find("宗祠摆放_1213");   // 家具也挂临时碰撞体：机位不要被屏风/柜子挡住
            if (froot) foreach (var mf in froot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || !mf.gameObject.activeInHierarchy || mf.GetComponent<Collider>()) continue;
                    try { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; tmp.Add(mc); } catch (Exception) { }
                }
            Physics.SyncTransforms();
            foreach (var dk in UnityEngine.Object.FindObjectsOfType<DscSeaDeck>(true)) dk.gameObject.SetActive(true);
            var camGo = new GameObject("pc_cam"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f; cam.nearClipPlane = 0.03f; cam.farClipPlane = 300f; cam.clearFlags = CameraClearFlags.Skybox;
            var lgo = new GameObject("pc_fill"); var lt = lgo.AddComponent<Light>(); lt.type = LightType.Point; lt.range = 6f; lt.intensity = 0.8f; lt.shadows = LightShadows.None;
            var red = new Material(Shader.Find("Universal Render Pipeline/Unlit")); red.SetColor("_BaseColor", new Color(1f, 0.1f, 0.1f));
            var cams = new StringBuilder("{\n"); bool first = true;
            foreach (var r in reqs.shots)
            {
                var f = new Vector3(r.focus[0], r.focus[1], r.focus[2]);
                Vector3 eye;
                if (r.cam != null && r.cam.Length == 3) eye = new Vector3(r.cam[0], r.cam[1], r.cam[2]);
                else
                {
                    float dist = Mathf.Clamp(1.5f * r.size + 0.9f, 1.3f, 6f); float bestFree = -1; eye = f + new Vector3(0, 1, -1) * dist;
                    // 机位方向：有 hint（所在屋中心）时按离屋中心方向的夹角从小到大试，免得机位跑到墙外
                    float a0 = 0f;
                    if (r.hint != null && r.hint.Length == 2) a0 = Mathf.Atan2(r.hint[0] - f.x, r.hint[1] - f.z) * Mathf.Rad2Deg;
                    var order = new List<float>(); for (int a = 0; a < 12; a++) order.Add(a0 + a * 30f);
                    if (r.hint != null && r.hint.Length == 2) order = order.OrderBy(x => Mathf.Abs(Mathf.DeltaAngle(x, a0 + 35f))).ToList();
                    foreach (var angDeg in order)
                    {
                        float ang = angDeg * Mathf.Deg2Rad; var dir = new Vector3(Mathf.Sin(ang), 0.65f, Mathf.Cos(ang)).normalized;
                        float free = dist, skip = 0.5f * r.size + 0.05f;   // 件自己（和贴着它的件）不算遮挡
                        Physics.queriesHitBackfaces = true;
                        foreach (var h in Physics.RaycastAll(f, dir, dist).OrderBy(x => x.distance)) if (h.distance > skip) { free = h.distance; break; }
                        Physics.queriesHitBackfaces = false;
                        if (free > bestFree + 0.3f) { bestFree = free; eye = f + dir * Mathf.Max(0.6f, Mathf.Min(dist, free - 0.15f)); }
                        if (free >= dist) break;
                    }
                }
                camGo.transform.position = eye; camGo.transform.rotation = Quaternion.LookRotation(f - eye);
                lgo.transform.position = Vector3.Lerp(eye, f, 0.3f) + Vector3.up * 0.5f;
                // 红框：每个盒子 12 条细棱
                var marks = new List<GameObject>();
                if (r.boxes != null)
                    for (int b = 0; b + 5 < r.boxes.Length; b += 6)
                    {
                        var mn = new Vector3(r.boxes[b], r.boxes[b + 1], r.boxes[b + 2]); var mx = new Vector3(r.boxes[b + 3], r.boxes[b + 4], r.boxes[b + 5]);
                        float th = Mathf.Clamp(Vector3.Distance(eye, (mn + mx) / 2) * 0.004f, 0.003f, 0.02f);
                        var c = (mn + mx) / 2; var s = mx - mn;
                        for (int ax = 0; ax < 3; ax++)
                            for (int i = 0; i < 4; i++)
                            {
                                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
                                g.GetComponent<MeshRenderer>().sharedMaterial = red; marks.Add(g);
                                var sc3 = new Vector3(th, th, th); sc3[ax] = s[ax] + th; g.transform.localScale = sc3;
                                var p = c; int u = (ax + 1) % 3, v = (ax + 2) % 3;
                                p[u] += ((i & 1) == 0 ? -0.5f : 0.5f) * s[u]; p[v] += ((i & 2) == 0 ? -0.5f : 0.5f) * s[v];
                                g.transform.position = p;
                            }
                    }
                DscFit.Shot(cam, Path.Combine(o, r.key + ".jpg"), 1280, 900);
                foreach (var g in marks) UnityEngine.Object.DestroyImmediate(g);
                cams.Append(first ? "" : ",\n"); first = false;
                cams.Append("\"" + Esc(r.key) + "\":[" + F(eye.x) + "," + F(eye.y) + "," + F(eye.z) + "]");
            }
            cams.Append("\n}\n");
            File.WriteAllText(Path.Combine(o, "cams.json"), cams.ToString(), new UTF8Encoding(false));
            log.AppendLine("SHOTS " + reqs.shots.Length);
        }
        catch (Exception e) { log.AppendLine("ERR " + e); code = 1; }
        File.WriteAllText(Path.Combine(o, "shots_log.txt"), log.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }

    public static void Export()
    {
        string o = Arg("-dscpcout=") ?? "C:/dsc_work/placecheck1216/exp"; int code = 0;
        Directory.CreateDirectory(o);
        try
        {
            var sc = EditorSceneManager.OpenScene(Arg("-dscpcscene=") ?? DefScene, OpenSceneMode.Single);
            bin = new BinaryWriter(File.Create(Path.Combine(o, "geo.bin"))); idx = new StringBuilder("[\n"); firstRec = true;
            foreach (var root in sc.GetRootGameObjects())
            {
                log.AppendLine("ROOT " + root.name + " active=" + root.activeSelf + " children=" + root.transform.childCount);
                if (root.name == "Temple")
                {   // 建筑：每个渲染器每个子网格一条（树叶、墨线单独标）
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (!r.gameObject.activeInHierarchy || !r.enabled) continue;
                        var nm = r.gameObject.name; if (nm.StartsWith("lines_") || nm.StartsWith("lnc_")) continue;
                        var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                        var m = mf.sharedMesh; Vector3[] mv; try { mv = m.vertices; } catch (Exception e) { log.AppendLine("ERR 建筑网格 " + nm + " " + e.Message); continue; }
                        var M = r.transform.localToWorldMatrix; var wv = new List<Vector3>(mv.Length); foreach (var p in mv) wv.Add(M.MultiplyPoint3x4(p));
                        var sm = r.sharedMaterials;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                            var mn = s < sm.Length && sm[s] ? sm[s].name : "";
                            Rec("bld", nm + "#" + s, "", Path0(r.transform), mn, true, wv, new List<int>(m.GetTriangles(s)));
                        }
                    }
                    continue;
                }
                if (root.name == "宗祠摆放_1213")
                {
                    foreach (Transform rg in root.transform)
                    {
                        var room = rg.name.Split('_')[0];
                        foreach (Transform it in rg)
                        {
                            var n = it.name; string id = n; var us = n.IndexOf('_'); if (us > 0) { var us2 = n.IndexOf('_', us + 1); id = us2 > 0 ? n.Substring(0, us2) : n; }
                            var p = it.position;
                            ItemRec("item", id, room, it.gameObject, ",\"pos\":[" + F(p.x) + "," + F(p.y) + "," + F(p.z) + "],\"yaw\":" + F(it.eulerAngles.y));
                        }
                    }
                    continue;
                }
                // 其他根（动物、导览、互动等）：直接子物体各算一件
                var kids = new List<Transform>(); foreach (Transform c in root.transform) kids.Add(c);
                if (kids.Count == 0) kids.Add(root.transform);
                foreach (var c in kids) { var p = c.position; ItemRec("extra", c.name, root.name, c.gameObject, ",\"pos\":[" + F(p.x) + "," + F(p.y) + "," + F(p.z) + "]"); }
            }
            foreach (var ter in Terrain.activeTerrains)
            {   // 地形按 0.25 m 采样成网格
                var td = ter.terrainData; var tp = ter.transform.position; float step = 0.25f;
                int nx = Mathf.Max(2, Mathf.CeilToInt(td.size.x / step) + 1), nz = Mathf.Max(2, Mathf.CeilToInt(td.size.z / step) + 1);
                var v = new List<Vector3>(nx * nz); var t = new List<int>();
                for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
                    {
                        float x = Mathf.Min(td.size.x, i * step), z = Mathf.Min(td.size.z, j * step);
                        v.Add(new Vector3(tp.x + x, tp.y + td.GetInterpolatedHeight(x / td.size.x, z / td.size.z), tp.z + z));
                    }
                for (int j = 0; j < nz - 1; j++) for (int i = 0; i < nx - 1; i++) { int a = j * nx + i; t.Add(a); t.Add(a + nx); t.Add(a + 1); t.Add(a + 1); t.Add(a + nx); t.Add(a + nx + 1); }
                Rec("terrain", ter.name, "", Path0(ter.transform), "", true, v, t);
                log.AppendLine("TERRAIN " + ter.name + " " + nx + "x" + nz);
            }
            idx.Append("\n]\n"); bin.Close();
            File.WriteAllText(Path.Combine(o, "index.json"), idx.ToString(), new UTF8Encoding(false));
            log.AppendLine("DONE records=" + recs);
        }
        catch (Exception e) { log.AppendLine("ERR " + e); code = 1; if (bin != null) bin.Close(); }
        File.WriteAllText(Path.Combine(o, "export_log.txt"), log.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }
}
