// 12-16 头显预览：房间角落的小件换八面体替身（只在预览副本里；原件、坐标不动）
//   选件：摆放场景房间里、离两面墙都 <0.9 m 的角落件，≥800 面，最长边 ≤2 m，顶高低于站位眼高-0.2 m，离所有站位水平 ≥2.2 m，
//         不是婚礼时刻件、不带脚本/动画/灯/粒子。
//   做法：LODGroup，近处（<3 m）原件，远处替身方片（DscOctImpostor 着色器，2 个三角）。
//   多角度检查（用户要求）：每件单独拍 正前/右/背/左/俯视/平视 6 个方向 + 最近站位眼高看过去，原件/替身各一张，出到 C:\dsc_work\hmd_dec_20261216\impostor\qc
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class DscImpostorBake
{
    const string Dir = "Assets/Temple/HmdPreview/impostors/";
    const string QcDir = @"C:\dsc_work\hmd_dec_20261216\impostor\qc";
    const string Layout = @"C:\dsc_work\fit1213\fit_layout.json";
    const int G = 8, T = 128, L = 30;
    static void Log(string s) { Debug.Log("HMDPACK IMPOSTOR " + s); }
    [System.Serializable] class Room { public string no; public string name; public float x0, z0, x1, z1; }
    [System.Serializable] class Lay { public Room[] rooms; }

    static Vector3 Decode(float u, float v)
    {
        float px = u * 2 - 1, py = v * 2 - 1; float x = (px + py) * 0.5f, z = (px - py) * 0.5f; float y = 1 - Mathf.Abs(x) - Mathf.Abs(z);
        return new Vector3(x, Mathf.Max(y, 0.0005f), z).normalized;
    }

    public static int Apply(Scene sc, List<Vector3> stations, HashSet<GameObject> wedding)
    {
        if (File.Exists(Path.Combine(@"C:\dsc_work\hmd_dec_20261216\impostor", "不做替身.txt"))) { Log("有 不做替身.txt，跳过"); return 0; }
        var lay = JsonUtility.FromJson<Lay>(File.ReadAllText(Layout));
        var root = sc.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("宗祠摆放"));
        if (!root || lay?.rooms == null) { Log("没找到摆放根或布局"); return 0; }
        Directory.CreateDirectory(Dir); Directory.CreateDirectory(QcDir);
        var quad = MakeQuad();
        // 12-17 多角度检查后剔除的件（替身与原件颜色有差别：金属反光/釉色变淡），一行一个物体名前缀
        var noImp = new List<string>(); var nf = Path.Combine(@"C:\dsc_work\hmd_dec_20261216\impostor", "不做替身件.txt");
        if (File.Exists(nf)) noImp = File.ReadAllLines(nf).Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("#")).ToList();
        if (File.Exists(nf)) noImp = File.ReadAllLines(nf).Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("#")).ToList();
        var sel = new List<(GameObject item, Renderer[] rs, Bounds b, Room room)>();
        foreach (var room in lay.rooms)
        {
            var rg = root.transform.Find(room.no + "_" + room.name); if (!rg) continue;
            foreach (Transform it in rg)
            {
                var go = it.gameObject; if (!go.activeInHierarchy) continue;
                if (noImp.Any(p => go.name.StartsWith(p))) { Log("按检查结果不做替身：" + go.name); continue; }
                if (wedding != null && (wedding.Contains(go) || wedding.Any(w => w && it.IsChildOf(w.transform)))) continue;
                if (go.GetComponentsInChildren<Component>(true).Any(c => c is MonoBehaviour || c is Animator || c is Animation || c is SkinnedMeshRenderer || c is ParticleSystem || c is Light || c is LODGroup)) continue;
                var rs = go.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh).ToArray();
                if (rs.Length == 0) continue;
                long tris = rs.Sum(r => { var m = r.GetComponent<MeshFilter>().sharedMesh; long n = 0; for (int k = 0; k < m.subMeshCount; k++) n += m.GetIndexCount(k) / 3; return n; });
                if (tris < 800) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                if (Mathf.Max(b.size.x, b.size.y, b.size.z) > 2f) continue;
                var c = b.center;
                float dx = Mathf.Min(c.x - room.x0, room.x1 - c.x), dz = Mathf.Min(c.z - room.z0, room.z1 - c.z);
                if (dx > 0.9f || dz > 0.9f) continue;
                var near = stations.OrderBy(s => new Vector2(s.x - c.x, s.z - c.z).magnitude).First();
                if (new Vector2(near.x - c.x, near.z - c.z).magnitude < 2.2f) continue;
                if (b.max.y > near.y + 1.6f - 0.2f) continue;
                sel.Add((go, rs, b, room));
            }
        }
        Log($"角落候选 {sel.Count} 件");
        var camGo = new GameObject("__impcam"); var cam = camGo.AddComponent<Camera>(); cam.enabled = false;
        var ad = camGo.AddComponent<UniversalAdditionalCameraData>(); ad.renderPostProcessing = false; ad.antialiasing = AntialiasingMode.None; ad.renderShadows = true;
        cam.allowHDR = false; cam.allowMSAA = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.cullingMask = 1 << L;
        var rt = new RenderTexture(T, T, 24, RenderTextureFormat.ARGB32); rt.antiAliasing = 1;
        int n = 0; long saved = 0;
        foreach (var (item, rs, b, room) in sel)
        {
            float rad = b.extents.magnitude * 1.03f; var ctr = b.center;
            var yaw = Quaternion.Euler(0, item.transform.eulerAngles.y, 0);
            var layers = rs.Select(r => r.gameObject.layer).ToArray();
            foreach (var r in rs) r.gameObject.layer = L;
            var atlas = new Texture2D(T * G, T * G, TextureFormat.RGBA32, false);
            var blk = new Texture2D(T, T, TextureFormat.RGBA32, false); var wht = new Texture2D(T, T, TextureFormat.RGBA32, false);
            cam.orthographic = true; cam.orthographicSize = rad; cam.aspect = 1; cam.nearClipPlane = 0.01f; cam.farClipPlane = rad * 10; cam.targetTexture = rt;
            for (int i = 0; i < G; i++) for (int j = 0; j < G; j++)
            {
                var dl = Decode((i + 0.5f) / G, (j + 0.5f) / G); var dw = yaw * dl;
                var upw = Mathf.Abs(dl.y) > 0.999f ? yaw * Vector3.forward : Vector3.up;
                camGo.transform.position = ctr + dw * rad * 4f; camGo.transform.rotation = Quaternion.LookRotation(-dw, upw);
                Grab(cam, rt, blk, Color.black); Grab(cam, rt, wht, Color.white);
                var pb = blk.GetPixels(); var pw = wht.GetPixels(); var o = new Color[pb.Length];
                for (int k = 0; k < pb.Length; k++)
                {
                    float a = Mathf.Clamp01(1f - ((pw[k].r - pb[k].r) + (pw[k].g - pb[k].g) + (pw[k].b - pb[k].b)) / 3f);
                    o[k] = a > 0.01f ? new Color(pb[k].r / a, pb[k].g / a, pb[k].b / a, a) : new Color(0, 0, 0, 0);
                }
                atlas.SetPixels(i * T, j * T, T, T, o);
            }
            foreach (var (r, l) in rs.Zip(layers, (r, l) => (r, l))) r.gameObject.layer = l;
            atlas.Apply();
            var safe = new string(item.name.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());
            var png = Dir + safe + ".png"; File.WriteAllBytes(png, atlas.EncodeToPNG()); AssetDatabase.ImportAsset(png);
            var ti = (TextureImporter)AssetImporter.GetAtPath(png); ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = T * G; ti.sRGBTexture = true; ti.SaveAndReimport();
            var mat = new Material(Shader.Find("Dsc/OctImpostor")); mat.SetTexture("_Atlas", AssetDatabase.LoadAssetAtPath<Texture2D>(png)); mat.SetFloat("_Grid", G);
            AssetDatabase.CreateAsset(mat, Dir + safe + ".mat");
            var ig = new GameObject("__impostor"); ig.transform.SetParent(item.transform, false);
            ig.transform.position = ctr; ig.transform.rotation = yaw;
            var ls = item.transform.lossyScale; ig.transform.localScale = new Vector3(2 * rad / ls.x, 2 * rad / ls.y, 2 * rad / ls.z);
            ig.AddComponent<MeshFilter>().sharedMesh = quad; var ir = ig.AddComponent<MeshRenderer>(); ir.sharedMaterial = mat;
            ir.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; ir.receiveShadows = false;
            var lg = item.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.5f, rs), new LOD(0.002f, new Renderer[] { ir }) });
            lg.RecalculateBounds();
            float wsize = lg.size * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
            float h0 = Mathf.Clamp(wsize / (2f * 3f * Mathf.Tan(45f * Mathf.Deg2Rad)), 0.005f, 0.9f);   // 约 3 m 处切换（按 90° 视场估；LODGroup.size 是本地单位，乘缩放）
            lg.SetLODs(new[] { new LOD(h0, rs), new LOD(0.002f, new Renderer[] { ir }) });
            var mk = item.AddComponent<DscImpostorLod>(); mk.originals = rs; mk.impostor = ir; mk.switchDist = 3f;
            long tris = rs.Sum(r => { var m = r.GetComponent<MeshFilter>().sharedMesh; long t = 0; for (int k = 0; k < m.subMeshCount; k++) t += m.GetIndexCount(k) / 3; return t; });
            saved += tris;
            var near = stations.OrderBy(s => (s - ctr).sqrMagnitude).First();
            Qc(cam, item, rs, ir, lg, ctr, rad, near + Vector3.up * 1.6f, safe);
            Log($"{item.name} 房间 {room.name} 原 {tris} 面 → 远处 2 面，半径 {rad:F2} m，切换高度 {h0:F3}");
            n++;
        }
        Object.DestroyImmediate(camGo); rt.Release();
        AssetDatabase.SaveAssets();
        Log($"做了 {n} 件替身，远处省 {saved / 1000}k 面（近处 3 m 内仍是原件）");
        return n;
    }

    // 12-17 只重拍多角度检查图（不重烘）：打开头显预览场景，对已有替身件重拍 v0–v5；v6（站位眼高）保留打包时拍的
    public static void RunQc()
    {
        var sc = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple_头显预览.unity");
        Directory.CreateDirectory(QcDir);
        var camGo = new GameObject("__impqc"); var cam = camGo.AddComponent<Camera>(); cam.enabled = false;
        var ad = camGo.AddComponent<UniversalAdditionalCameraData>(); ad.renderPostProcessing = false; ad.antialiasing = AntialiasingMode.None;
        cam.allowHDR = false; cam.allowMSAA = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.cullingMask = 1 << L;
        int n = 0;
        foreach (var mk in Object.FindObjectsOfType<DscImpostorLod>(true))
        {
            var item = mk.gameObject; var lg = item.GetComponent<LODGroup>(); if (!lg || !mk.impostor) continue;
            var safe = new string(item.name.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());
            var ctr = mk.impostor.transform.position; float rad = mk.impostor.transform.lossyScale.x * 0.5f;
            Qc(cam, item, mk.originals, mk.impostor, lg, ctr, rad, Vector3.zero, safe, false);
            n++;
        }
        Object.DestroyImmediate(camGo);
        File.WriteAllText(Path.Combine(QcDir, "RUNQC_DONE.txt"), "qc " + n);
        EditorApplication.Exit(0);
    }

    static void Grab(Camera cam, RenderTexture rt, Texture2D dst, Color bg)
    {
        cam.backgroundColor = new Color(bg.r, bg.g, bg.b, 0); cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt; dst.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); dst.Apply(); RenderTexture.active = prev;
    }

    static Mesh MakeQuad()
    {
        var p = Dir + "impostor_quad.asset"; var m = AssetDatabase.LoadAssetAtPath<Mesh>(p); if (m) return m;
        m = new Mesh { name = "impostor_quad" };
        m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
        m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 1.5f);
        AssetDatabase.CreateAsset(m, p); return m;
    }

    // 多角度检查：替身件单独放到检查层，6 个方向 + 站位眼高，各拍原件/替身（替身用透视相机从 3.5 m 外看，和头显里切到替身时距离一致）
    static void Qc(Camera cam, GameObject item, Renderer[] rs, Renderer ir, LODGroup lg, Vector3 ctr, float rad, Vector3 eye, string tag, bool withEye = true)
    {
        var all = rs.Concat(new[] { ir }).ToArray(); var layers = all.Select(r => r.gameObject.layer).ToArray();
        foreach (var r in all) r.gameObject.layer = L;
        var qrt = new RenderTexture(300, 300, 24, RenderTextureFormat.ARGB32); var tex = new Texture2D(300, 300, TextureFormat.RGBA32, false);
        cam.useOcclusionCulling = false;   // 12-17：检查图不受遮挡剔除影响（角落件从墙外方向拍会被剔掉）
        cam.orthographic = false; cam.targetTexture = qrt; cam.backgroundColor = new Color(0.24f, 0.24f, 0.24f, 1); cam.nearClipPlane = 0.05f; cam.farClipPlane = 50;
        var views = new List<(Vector3 pos, string nm)>();
        var yaw = Quaternion.Euler(0, item.transform.eulerAngles.y, 0);
        foreach (var (az, el, nm) in new[] { (0f, 15f, "v0"), (90f, 15f, "v1"), (180f, 15f, "v2"), (270f, 15f, "v3"), (30f, 70f, "v4"), (45f, 2f, "v5") })
        {
            var d = yaw * (Quaternion.Euler(el, az, 0) * Vector3.back);   /* 12-17 修：原来 -el 是从下往上看 */ views.Add((ctr + d * 3.5f, nm));
        }
        if (withEye) views.Add((eye, "v6"));
        foreach (var (pos, nm) in views)
        {
            float dist = (pos - ctr).magnitude; cam.fieldOfView = 2 * Mathf.Atan(rad * 1.25f / dist) * Mathf.Rad2Deg;
            cam.transform.position = pos; cam.transform.rotation = Quaternion.LookRotation(ctr - pos, Vector3.up);
            foreach (var (lod, lab) in new[] { (0, "orig"), (1, "imp") })
            {
                lg.ForceLOD(lod);
                foreach (var r in rs) r.enabled = lod == 0; ir.enabled = lod == 1;
                cam.Render(); var prev = RenderTexture.active; RenderTexture.active = qrt; tex.ReadPixels(new Rect(0, 0, 300, 300), 0, 0); tex.Apply(); RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(QcDir, $"{tag}__{lab}__{nm}.png"), tex.EncodeToPNG());
            }
        }
        lg.ForceLOD(-1); foreach (var r in rs) r.enabled = true; ir.enabled = true;
        for (int k = 0; k < all.Length; k++) all[k].gameObject.layer = layers[k];
        qrt.Release();
    }
}
