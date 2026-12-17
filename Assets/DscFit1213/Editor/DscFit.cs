// 宗祠六间屋子摆放设计（2026-12-13）：空场景、房间扫描、开窗、摆家具、截图
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class DscFit
{
    public const string TempleScene = "Assets/Temple/Scenes/Temple.unity";
    public const string EmptyScene = "Assets/Temple/Scenes/Temple_空_1213.unity";
    public const string FitScene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    static StringBuilder L = new StringBuilder();
    static void Log(string s) { L.AppendLine(s); Debug.Log("DSCFIT " + s); }
    static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);
    static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }

    static void Finish(string outDir, string logName, int code)
    {
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, logName), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }

    // ---------- 空场景：Temple.unity 另存一份，删掉后放进去的家具/摆件 ----------
    public static void BatchEmpty()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/fit1213/out"; int code = 0;
        try { MakeEmpty(); } catch (Exception e) { Log("ERR " + e); code = 1; }
        Finish(o, "empty_log.txt", code);
    }

    static void MakeEmpty()
    {
        var src = EditorSceneManager.OpenScene(TempleScene, OpenSceneMode.Single);
        if (!EditorSceneManager.SaveScene(src, EmptyScene, true)) throw new Exception("另存失败");
        AssetDatabase.Refresh();
        var sc = EditorSceneManager.OpenScene(EmptyScene, OpenSceneMode.Single);
        foreach (var g in sc.GetRootGameObjects())
        {
            int n = g.GetComponentsInChildren<Transform>(true).Length;
            var pr = PrefabUtility.IsPartOfPrefabInstance(g) ? AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(g)) : "";
            Log("ROOT " + g.name + " active=" + g.activeSelf + " nodes=" + n + " prefab=" + pr);
            foreach (Transform c in g.transform)
            {
                var cp = PrefabUtility.IsPartOfPrefabInstance(c.gameObject) ? AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(c.gameObject)) : "";
                if (g.name != "Temple" || cp != "" || !(c.name.StartsWith("bt_") || c.name.StartsWith("bv_") || c.name.StartsWith("lines_")))
                    Log("   child " + c.name + " active=" + c.gameObject.activeSelf + " prefab=" + cp);
            }
        }
        // 家具/摆件：S2 婚礼摆件（预制体实例）、任何来自 DscProps / DscFurniture / DscTour 的实例
        var kill = new List<GameObject>();
        foreach (var g in sc.GetRootGameObjects())
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
            {
                if (!PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject) && !(t.name.StartsWith("S2_婚礼摆件"))) continue;
                var p = PrefabUtility.IsPartOfPrefabInstance(t.gameObject) ? AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject)) : "";
                if (t.name.StartsWith("S2_婚礼摆件") || p.Contains("/DscProps/") || p.Contains("/DscFurniture/") || p.Contains("/DscTour/"))
                    if (!kill.Any(k => t.IsChildOf(k.transform))) kill.Add(t.gameObject);
            }
        foreach (var k in kill) { Log("DELETE " + k.name); Object.DestroyImmediate(k); }
        EditorSceneManager.MarkSceneDirty(sc);
        if (!EditorSceneManager.SaveScene(sc)) throw new Exception("存空场景失败");
        Log("EMPTY OK " + EmptyScene + " deleted=" + kill.Count);
    }

    // ---------- 建筑碰撞体（只在内存里） ----------
    public static int AddColliders()
    {
        int nc = 0;
        var troot = GameObject.Find("Temple");
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; if (!(n.StartsWith("bt_") || n.StartsWith("bv_"))) continue;
            var m = mf.sharedMesh; if (!m || !mf.gameObject.activeInHierarchy) continue;
            bool tri = true; for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) tri = false;
            if (tri && !mf.GetComponent<Collider>()) { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m; nc++; }
        }
        Physics.SyncTransforms();
        return nc;
    }

    // ---------- 房间扫描 ----------
    public class RoomDef { public string no; public float x0, z0, x1, z1; }
    public static List<RoomDef> ReadRooms(string path)
    {
        var res = new List<RoomDef>();
        foreach (var ln in File.ReadAllLines(path))
        {
            var s = ln.Trim(); if (s == "" || s.StartsWith("#")) continue;
            var a = s.Split(',');
            res.Add(new RoomDef { no = a[0], x0 = P(a[1]), z0 = P(a[2]), x1 = P(a[3]), z1 = P(a[4]) });
        }
        return res;
    }

    public static void BatchScan()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/fit1213/scan"; int code = 0;
        try
        {
            string sceneArg = Arg("-dscfitscene=") ?? EmptyScene;
            EditorSceneManager.OpenScene(sceneArg, OpenSceneMode.Single);
            Log("colliders +" + AddColliders());
            foreach (var r in ReadRooms(Arg("-dscfitrooms=") ?? "C:/dsc_work/fit1213/rooms.txt")) ScanRoom(r, o);
            if (Arg("-dscfitshots=") != "0") foreach (var r in ReadRooms(Arg("-dscfitrooms=") ?? "C:/dsc_work/fit1213/rooms.txt")) RoomShots(r, o, "scan");
        }
        catch (Exception e) { Log("ERR " + e); code = 1; }
        Finish(o, "scan_log.txt", code);
    }

    public static float FloorRef(RoomDef r)
    {
        var ys = new List<float>();
        for (float x = r.x0 + 1.8f; x <= r.x1 - 1.8f; x += 0.25f)
            for (float z = r.z0 + 1.8f; z <= r.z1 - 1.8f; z += 0.25f)
                if (Physics.Raycast(new Vector3(x, 2.6f, z), Vector3.down, out var h, 5f)) ys.Add(h.point.y);
        if (ys.Count == 0) return 0f;
        ys.Sort(); return ys[ys.Count / 2];
    }

    // 表面检测：每格一个小盒子，四个高度（离地 0.3/1.0/1.6/2.2）有没有碰到网格面；另记天花（向上射线）
    static readonly float[] ScanH = { 0.3f, 1.0f, 1.6f, 2.2f };
    static void ScanRoom(RoomDef r, string o)
    {
        const float step = 0.05f;
        int W = Mathf.CeilToInt((r.x1 - r.x0) / step), H = Mathf.CeilToInt((r.z1 - r.z0) / step);
        Physics.queriesHitBackfaces = false;
        float yRef = FloorRef(r);
        var fy = new float[W * H]; var fl = new byte[W * H]; var ce = new float[W * H];
        var he = new Vector3(step * 0.5f, 0.04f, step * 0.5f);
        for (int j = 0; j < H; j++)
            for (int i = 0; i < W; i++)
            {
                float x = r.x0 + (i + 0.5f) * step, z = r.z0 + (j + 0.5f) * step; int k = j * W + i;
                Physics.queriesHitBackfaces = false;
                if (Physics.Raycast(new Vector3(x, yRef + 1.2f, z), Vector3.down, out var h, 3f)) fy[k] = h.point.y; else { fy[k] = -99f; fl[k] |= 16; }
                for (int hi = 0; hi < ScanH.Length; hi++)
                    if (Physics.CheckBox(new Vector3(x, yRef + ScanH[hi], z), he)) fl[k] |= (byte)(1 << hi);
                Physics.queriesHitBackfaces = true;
                ce[k] = Physics.Raycast(new Vector3(x, yRef + 1.2f, z), Vector3.up, out var hu, 12f) ? hu.point.y - yRef : 99f;
            }
        Physics.queriesHitBackfaces = false;
        using (var bw = new BinaryWriter(File.Create(Path.Combine(o, "scan_" + r.no + ".bin"))))
        {
            bw.Write(W); bw.Write(H); bw.Write(r.x0); bw.Write(r.z0); bw.Write(step); bw.Write(yRef);
            foreach (var v in fy) bw.Write(v);
            bw.Write(fl);
            foreach (var v in ce) bw.Write(v);
        }
        Log("SCAN " + r.no + " W=" + W + " H=" + H + " yRef=" + F(yRef));
    }

    // ---------- 截图 ----------
    public static void Shot(Camera cam, string path, int W, int H)
    {
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { antiAliasing = 4 }; rt.Create();
        var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
        var oldRt = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToJPG(90));
        Object.DestroyImmediate(tex); RenderTexture.active = oldRt; rt.Release();
    }

    // 每间屋子：中心 1.6 m 高四个方向 + 剖切俯视（切掉 2.5 m 以上）
    public static void RoomShots(RoomDef r, string o, string tag, float[] eye = null)
    {
        Physics.queriesHitBackfaces = false;
        float yRef = FloorRef(r);
        float cx = (r.x0 + r.x1) / 2f, cz = (r.z0 + r.z1) / 2f;
        var camGo = new GameObject("fit_cam"); var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 80f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 200f; cam.clearFlags = CameraClearFlags.Skybox;
        var lgo = new GameObject("fit_fill"); var lt = lgo.AddComponent<Light>(); lt.type = LightType.Point; lt.range = 9f; lt.intensity = 1.2f; lt.shadows = LightShadows.None;
        lgo.transform.position = new Vector3(cx, yRef + 2.4f, cz);
        string[] dn = { "N", "E", "S", "W" };
        for (int k = 0; k < 4; k++)
        {
            camGo.transform.position = new Vector3(cx, yRef + 1.6f, cz);
            camGo.transform.rotation = Quaternion.Euler(8f, k * 90f, 0);
            Shot(cam, Path.Combine(o, tag + "_" + r.no + "_" + dn[k] + ".jpg"), 1600, 1000);
        }
        cam.orthographic = true; cam.nearClipPlane = 0.01f; cam.farClipPlane = 6f;
        float w = r.x1 - r.x0, h = r.z1 - r.z0; int PW = 1200, PH = Mathf.RoundToInt(1200 * h / w);
        cam.orthographicSize = h / 2f;
        camGo.transform.position = new Vector3(cx, yRef + 1.8f, cz);
        camGo.transform.rotation = Quaternion.Euler(90f, 0, 0);
        Shot(cam, Path.Combine(o, tag + "_" + r.no + "_top.jpg"), PW, PH);
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(lgo);
        Log("SHOTS " + r.no + " yRef=" + F(yRef));
    }
}
