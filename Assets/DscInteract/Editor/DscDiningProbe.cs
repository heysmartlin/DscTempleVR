// 12-18 只读：餐厅桌椅「碎」排查——摆放场景 vs 头显预览场景，站位看 + 每类桌椅特写，记网格来源/面数/材质双面
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DscDiningProbe
{
    const string Out = @"C:\dsc_work\dining1218";
    public static void Batch()
    {
        try { Run(); EditorApplication.Exit(0); }
        catch (Exception e) { File.AppendAllText(Out + "/probe_log.txt", "ERROR " + e + "\n"); EditorApplication.Exit(1); }
    }
    static readonly string[] Pick = { "WD07_01_", "WD07_35_", "WD07_11_", "WD07_13_", "WD07_14_", "WD07_41_", "WD07_70_", "WD07_02_", "WD07_26_", "WD07_06_" };
    static void Run()
    {
        Directory.CreateDirectory(Out + "/" + (Environment.GetEnvironmentVariable("DSC_DN_SHOTS") ?? "shots"));
        var sb = new StringBuilder();
        foreach (var (tag, path) in new[] { ("摆放", "Assets/Temple/Scenes/Temple_摆放_1213.unity"), ("头显", "Assets/Temple/Scenes/Temple_头显预览.unity") })
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            // 头显场景里 PVS / 时刻显隐都先全打开，只看几何
            var room = Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t.name == "WD07_餐厅");
            if (!room) { sb.AppendLine(tag + " 没找到 WD07_餐厅"); continue; }
            foreach (var t in room.GetComponentsInChildren<Transform>(true)) if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); }
            for (var p = room; p; p = p.parent) p.gameObject.SetActive(true);
            sb.AppendLine("==== " + tag);
            foreach (Transform it in room)
            {
                if (!Pick.Any(k => it.name.StartsWith(k))) continue;
                var mfs = it.GetComponentsInChildren<MeshFilter>(true);
                int tris = mfs.Where(m => m.sharedMesh).Sum(m => m.sharedMesh.triangles.Length / 3);
                var srcs = mfs.Where(m => m.sharedMesh).Select(m => AssetDatabase.GetAssetPath(m.sharedMesh)).Distinct().ToArray();
                var mats = it.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().Select(m => m.name + "(" + m.shader.name + (m.HasProperty("_Cull") ? " cull=" + m.GetFloat("_Cull") : "") + ")").ToArray();
                int offR = it.GetComponentsInChildren<Renderer>(true).Count(r => !r.enabled);
                sb.AppendLine($"{it.name}  面 {tris}  renderer {mfs.Length}（关着 {offR}）  网格 {string.Join(" ; ", srcs.Take(3))}  材质 {string.Join(" ; ", mats.Take(4))}");
            }
            var cam = new GameObject("cam").AddComponent<Camera>(); cam.fieldOfView = 90f; cam.nearClipPlane = 0.05f;
            var eye = new Vector3(7.58f, 1.45f, 3.85f);
            for (int a = 0; a < 360; a += 90) Shot(cam, eye, Quaternion.Euler(18f, 180f + a, 0f), $"{tag}_站位_{a:000}");
            cam.fieldOfView = 50f;
            foreach (Transform it in room)   // 多角度：东南西北平视 + 斜上俯视
            {
                if (!Pick.Any(k => it.name.StartsWith(k))) continue;
                var rr = it.GetComponentsInChildren<Renderer>(true); if (rr.Length == 0) continue;
                var b = rr[0].bounds; foreach (var r in rr) b.Encapsulate(r.bounds);
                float dist = Mathf.Max(1.1f, b.size.magnitude * 1.2f);
                string id = it.name.Substring(0, Math.Min(7, it.name.Length));
                for (int a = 0; a < 360; a += 90)
                {
                    var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                    var pos = b.center + dir * dist + Vector3.up * 0.35f;
                    cam.transform.position = pos; cam.transform.LookAt(b.center);
                    Shot(cam, pos, cam.transform.rotation, $"{tag}_{id}_平{a:000}");
                }
                var top = b.center + new Vector3(0.5f, 1.4f, 0.5f).normalized * dist * 1.1f;
                cam.transform.position = top; cam.transform.LookAt(b.center);
                Shot(cam, top, cam.transform.rotation, $"{tag}_{id}_俯");
            }
            Object.DestroyImmediate(cam.gameObject);
        }
        File.WriteAllText(Out + "/probe_log.txt", sb.ToString());
        File.WriteAllText(Out + "/DONE_probe.txt", "ok");
    }
    static void Shot(Camera cam, Vector3 pos, Quaternion rot, string name)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        var rt = new RenderTexture(1400, 1000, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
        var old = RenderTexture.active; RenderTexture.active = rt;
        var tx = new Texture2D(1400, 1000, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, 1400, 1000), 0, 0); tx.Apply();
        RenderTexture.active = old; cam.targetTexture = null; Object.DestroyImmediate(rt);
        File.WriteAllBytes(Out + "/" + (Environment.GetEnvironmentVariable("DSC_DN_SHOTS") ?? "shots") + "/" + name + ".jpg", tx.EncodeToJPG(88)); Object.DestroyImmediate(tx);
    }
}
