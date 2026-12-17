// 12-13 线稿截图：按 tour_layout 搭建（同 DscTourBuild.Build）→ 每个机位拍三遍：原色 / 墨线（建筑刷白只留 lines_ink）/ 物体 ID 色，供 Python 合成线稿。只截图，不改场景文件。
using System; using System.IO; using System.Linq; using System.Text; using System.Reflection; using System.Globalization; using System.Collections.Generic;
using UnityEditor; using UnityEngine; using UnityEngine.SceneManagement;
using Dsc.Tour;
public static class DscLineArt
{
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }
    public static void Batch()
    {
        var o = Arg("-dsclineout=") ?? "C:/dsc_work/lineart1213";
        Directory.CreateDirectory(o);
        var L = new StringBuilder(); int code = 0;
        try
        {
            var bm = typeof(DscTourBuild).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Static);
            int bad = (int)bm.Invoke(null, new object[] { Path.Combine(o, "build") });
            L.AppendLine("build bad=" + bad);
            if (bad > 0) { code = 2; throw new Exception("build failed"); }
            var ul = SceneManager.GetSceneByPath("Assets/Temple/Scenes/unitylatest.unity");
            var root = ul.GetRootGameObjects().First(g => g.name == DscTourBuild.RootName);
            var dir = root.GetComponent<TourDirector>();
            var hide = new HashSet<string>(dir.hideNames);
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var t in g.GetComponentsInChildren<Transform>(true))
                        if (hide.Contains(t.name) && !t.IsChildOf(root.transform)) foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.StartsWith("DscTour/")) r.enabled = false;
            int M = int.Parse(Arg("-dsclinem=") ?? "0");
            foreach (var tp in root.GetComponentsInChildren<TourProp>(true)) tp.gameObject.SetActive(tp.moment < 0 || tp.moment == M);
            foreach (var g in root.GetComponentsInChildren<TourGuide>(true)) g.gameObject.SetActive(false);
            Physics.SyncTransforms();
            // 渲染器分组：建筑（Temple 下）/ 墨线 / 其他物体（按最近的 TourProp 或场景根下一级分组）
            var all = new List<Renderer>();
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var r in g.GetComponentsInChildren<Renderer>(false)) if (r.enabled && !(r is ParticleSystemRenderer)) all.Add(r);
            var inkR = new List<Renderer>();
            for (int s2 = 0; s2 < SceneManager.sceneCount; s2++)
                foreach (var g in SceneManager.GetSceneAt(s2).GetRootGameObjects())
                    if (g.name == "Temple") foreach (var r in g.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("lines_ink")) inkR.Add(r);
            all.RemoveAll(r => inkR.Contains(r));
            var inkOrig = inkR.ToDictionary(r => r, r => r.sharedMaterials);
            var lights = UnityEngine.Object.FindObjectsOfType<Light>(); var shOrig = lights.ToDictionary(l => l, l => l.shadows);
            L.AppendLine("ink renderers=" + inkR.Count + " lights=" + lights.Length);
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Func<Color, Material> Mk = c => { var m = new Material(unlit); m.SetColor("_BaseColor", c); m.color = c; return m; };
            var white = Mk(Color.white); var black = Mk(Color.black);
            var nsh = Shader.Find("Hidden/DscLineNormal"); L.AppendLine("nsh=" + (nsh != null)); var nrmM = new Material(nsh); nrmM.SetFloat("_Mode", 0f); var depM = new Material(nsh); depM.SetFloat("_Mode", 1f);
            var orig = all.ToDictionary(r => r, r => r.sharedMaterials);
            var groupOf = new Dictionary<Renderer, int>(); var gkeys = new Dictionary<Transform, int>();
            foreach (var r in all)
            {
                var t = r.transform; Transform key = null;
                var tp = r.GetComponentInParent<TourProp>(); if (tp) key = tp.transform;
                else { var top = t; while (top.parent && top.parent.parent) top = top.parent; key = top; }
                bool bld = t.root.name == "Temple";
                if (bld) { groupOf[r] = t.name.StartsWith("lines_ink") ? -2 : -1; continue; }
                if (!gkeys.TryGetValue(key, out var id)) { id = gkeys.Count + 1; gkeys[key] = id; }
                groupOf[r] = id;
            }
            L.AppendLine("renderers=" + all.Count + " groups=" + gkeys.Count);
            var idMat = new Dictionary<int, Material>();
            Func<int, Material> IdM = id => { if (!idMat.TryGetValue(id, out var m)) { int v = id * 2654435 + 12345; var c = new Color(((v >> 0) & 255) / 255f, ((v >> 8) & 255) / 255f, ((v >> 16) & 127) / 255f + 0.5f * 0); c.a = 1; if (c.r > 0.95f && c.g > 0.95f && c.b > 0.95f) c.r = 0.5f; m = Mk(c); idMat[id] = m; } return m; };
            Action<Func<Renderer, Material>> Apply = f => { foreach (var r in all) { var n = orig[r].Length; var arr = new Material[n]; var m = f(r); for (int i = 0; i < n; i++) arr[i] = m; r.sharedMaterials = arr; } };
            Action Restore = () => { foreach (var r in all) r.sharedMaterials = orig[r]; };
            var camGo = new GameObject("line_cam"); var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.fieldOfView = float.Parse(Arg("-dsclinefov=") ?? "70", CultureInfo.InvariantCulture);
            int W = 3200, H = 1800; cam.aspect = W / (float)H;
            var shots = (Arg("-dsclineshots=") ?? "").Split(';').Where(s => s.Length > 0).ToArray();
            bool fog0 = RenderSettings.fog;
            foreach (var sh in shots)
            {
                var f = sh.Split(','); string nm = f[0];
                float ex = float.Parse(f[1], CultureInfo.InvariantCulture), ez = float.Parse(f[2], CultureInfo.InvariantCulture), lx = float.Parse(f[3], CultureInfo.InvariantCulture), lz = float.Parse(f[4], CultureInfo.InvariantCulture);
                float fy = Physics.Raycast(new Vector3(ex, 3f, ez), Vector3.down, out var h, 8f) ? h.point.y : 0f;
                var eye = new Vector3(ex, fy + 1.6f, ez); var lk = new Vector3(lx, fy + 1.45f, lz);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lk - eye));
                L.AppendLine("shot " + nm + " eye=" + eye + " floor=" + fy);
                foreach (var pass in new[] { "color", "id", "nrm", "dep" })
                {
                    foreach (var r in inkR) { r.enabled = pass == "ink"; if (pass == "ink") { var a = new Material[inkOrig[r].Length]; for (int i = 0; i < a.Length; i++) a[i] = black; r.sharedMaterials = a; } }
                    foreach (var l in lights) l.shadows = shOrig[l];
                    if (pass == "color") { Restore(); RenderSettings.fog = fog0; cam.clearFlags = CameraClearFlags.Skybox; }
                    else
                    {
                        RenderSettings.fog = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = pass == "nrm" ? new Color(0.5f, 0.5f, 0.5f) : Color.white;
                        if (pass == "ink") Apply(r => groupOf[r] == -2 ? black : white);
                        else if (pass == "id") Apply(r => groupOf[r] < 0 ? white : IdM(groupOf[r]));
                        else if (pass == "nrm") Apply(r => nrmM);
                        else Apply(r => depM);
                    }
                    var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, pass == "color" ? RenderTextureReadWrite.Default : RenderTextureReadWrite.Linear) { antiAliasing = pass == "color" ? 4 : 1 }; rt.Create();
                    var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                    var oldRt = RenderTexture.active; RenderTexture.active = rt;
                    var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                    File.WriteAllBytes(Path.Combine(o, nm + "_" + pass + ".png"), tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex); RenderTexture.active = oldRt; rt.Release();
                }
            }
            Restore(); RenderSettings.fog = fog0; foreach (var r in inkR) { r.sharedMaterials = inkOrig[r]; }
            L.AppendLine("done");
        }
        catch (Exception e) { L.AppendLine("ERR " + e); if (code == 0) code = 1; }
        File.WriteAllText(Path.Combine(o, "line_log.txt"), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }

    // 12-13 俯视高度图：正交相机从上往下，范围对齐俯视图底图（3130×4000，px=90+40(x+40)，py=110+40(51-z)），输出 top_color（带屋顶）与 top_h（世界高度，厘米编码）
    public static void BatchTop()
    {
        var o = Arg("-dsclineout=") ?? "C:/dsc_work/roofmap1213"; Directory.CreateDirectory(o);
        var L = new StringBuilder(); int code = 0;
        try
        {
            var bm = typeof(DscTourBuild).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Static);
            int bad = (int)bm.Invoke(null, new object[] { Path.Combine(o, "build") }); L.AppendLine("build bad=" + bad);
            var ul = SceneManager.GetSceneByPath("Assets/Temple/Scenes/unitylatest.unity");
            var root = ul.GetRootGameObjects().First(g => g.name == DscTourBuild.RootName);
            root.SetActive(false);
            var bld = new List<Renderer>(); var other = new List<Renderer>();
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var r in g.GetComponentsInChildren<Renderer>(false)) { if (!r.enabled || r is ParticleSystemRenderer) continue; if (g.name == "Temple" && !r.name.StartsWith("lines_ink")) bld.Add(r); else other.Add(r); }
            L.AppendLine("bld=" + bld.Count + " other=" + other.Count);
            var nsh = Shader.Find("Hidden/DscLineNormal"); var hM = new Material(nsh); hM.SetFloat("_Mode", 2f);
            int W = 3130, H = 4000; float x0 = -42.25f, x1 = 36f, z1 = 53.75f, z0 = -46.25f;
            var camGo = new GameObject("top_cam"); var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = (z1 - z0) / 2f; cam.aspect = W / (float)H; cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 200f;
            cam.transform.SetPositionAndRotation(new Vector3((x0 + x1) / 2f, 80f, (z0 + z1) / 2f), Quaternion.Euler(90f, 0f, 0f));
            bool fog0 = RenderSettings.fog;
            foreach (var pass in new[] { "color", "h" })
            {
                if (pass == "h")
                {
                    RenderSettings.fog = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
                    foreach (var r in other) r.enabled = false;
                    foreach (var r in bld) { var a = new Material[r.sharedMaterials.Length]; for (int i = 0; i < a.Length; i++) a[i] = hM; r.sharedMaterials = a; }
                }
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, pass == "color" ? RenderTextureReadWrite.Default : RenderTextureReadWrite.Linear) { antiAliasing = pass == "color" ? 4 : 1 }; rt.Create();
                var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                var oldRt = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(o, "top_" + pass + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex); RenderTexture.active = oldRt; rt.Release();
            }
            RenderSettings.fog = fog0; L.AppendLine("done");
        }
        catch (Exception e) { L.AppendLine("ERR " + e); code = 1; }
        File.WriteAllText(Path.Combine(o, "top_log.txt"), L.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(code);
    }
}
