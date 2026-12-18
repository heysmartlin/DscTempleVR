// 12-17 用户：「目前多了很多写了字的木板……已经添加的都删掉」，四类全删（用户勾选）：
//   ① 木招牌/喜牌/执事牌 ② 互动提示框(DscHint) + 浮靶号数 ③ 匾额（喜匾上的红绸花球随匾一起删）④ 对联、福字、囍字、红布茶幌子
// 幂等：再跑一次只是找不到。删前删后各拍一张（每件一张），另把小鸡按新规则（一群 2^N 只原位随机散开）摆一次拍图（不存盘）。
// 以后没有用户允许，不许再往场景里加写字的木板。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dsc.Birds;
using Dsc.Interact;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DscNoBoards1217
{
    const string Scene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    public static readonly string[] Ids = {
        "WD12_13", "WD12P_08", "WD12P_21", "WD06_10", "WD06_11", "TJ_70", "TJ_71",                 // ① 木招牌、喜牌、执事牌
        "WD13_11", "WD10_10", "WD06_15", "WD06_16", "WD01_10",                                     // ③ 匾额（WD06_16 = 喜匾上的红绸花球）
        "TJ_27", "TJ_28", "WD07_93", "WD07_94", "WD06_12", "WD06_47", "WD06_48",                   // ④ 对联、福字、囍字
        "WD12_14", "WD12_15", "WD12P_10", "WD12P_23",                                             // ④ 红布「茶」字幌子
        "WD07_17", "WD07_18", "WD06_13", "WD06_14", "WD06_60", "WD06_61", "WD06_62", "WD06_63" };  // 第二遍补：餐厅楹聯（漆金字薄板）、喜堂喜聯（红纸薄板）、喜幛四幅
    // 第二遍补：12-17 我自己加的正门婚礼布置里带字的（婚联两条、囍字斗方、灯笼上的囍字）；灯笼本身、红绸、红毡、鞭炮不带字，留着
    static readonly string[] GateText = { "婚联_上联", "婚联_下联", "囍字斗方", "灯笼囍字" };
    static string Out = @"C:\dsc_work\noboards1217";
    static string Shots => Environment.GetEnvironmentVariable("DSC_NB_SHOTS") ?? "shots";
    static void Log(string s) { Debug.Log("NOBOARDS " + s); File.AppendAllText(Out + "/noboards_log.txt", DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); }

    public static void Batch()
    {
        try { Run(); EditorApplication.Exit(0); }
        catch (Exception e) { Log("ERROR " + e); EditorApplication.Exit(1); }
    }

    static Bounds Bnd(GameObject g)
    {
        var rr = g.GetComponentsInChildren<Renderer>(true).Where(r => r.bounds.size.sqrMagnitude > 1e-8f).ToArray();
        if (rr.Length == 0) return new Bounds(g.transform.position, Vector3.one * 0.3f);
        var b = rr[0].bounds; foreach (var r in rr) b.Encapsulate(r.bounds); return b;
    }

    static void Run()
    {
        Directory.CreateDirectory(Out + "/" + Shots);
        File.AppendAllText(Out + "/noboards_log.txt", "==== " + Shots + "\n");
        var sc = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
        var all = sc.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();

        var kill = new List<(string tag, GameObject go)>();
        foreach (var id in Ids)
        {
            var hits = all.Where(t => t && (t.name == id || t.name.StartsWith(id + "_")) && !t.name.Contains("_提示_")).Select(t => t.gameObject).ToList();
            hits = hits.Where(h => !hits.Any(o => o != h && h.transform.IsChildOf(o.transform))).ToList();   // 只留最外层
            if (hits.Count == 0) Log("没找到 " + id + "（已删过或不在场景里）");
            foreach (var h in hits) kill.Add((id, h));
        }
        var gateRoot = all.FirstOrDefault(t => t && t.name == "正门婚礼布置_1217");
        if (gateRoot) foreach (var t in gateRoot.GetComponentsInChildren<Transform>(true).Where(t => GateText.Contains(t.name))) kill.Add(("正门婚礼带字", t.gameObject));
        foreach (var h in Object.FindObjectsOfType<DscHint>(true)) kill.Add(("提示框", h.gameObject));
        foreach (var t in all.Where(t => t && t.name == "号数" && t.GetComponent<TextMesh>())) kill.Add(("浮靶号数", t.gameObject));
        foreach (var b in Object.FindObjectsOfType<DscInfoBoard>(true)) kill.Add(("木牌DscInfoBoard", b.gameObject));
        kill = kill.GroupBy(k => k.go).Select(g => g.First()).ToList();

        // 引用：互动脚本里指向要删的提示框的字段清掉（脚本已判空）
        int nref = 0;
        foreach (var g in Object.FindObjectsOfType<DscGunnery>(true)) { int c = g.hints.RemoveAll(x => !x || kill.Any(k => k.go == x.gameObject)); nref += c; EditorUtility.SetDirty(g); }

        var cam = new GameObject("拍图相机").AddComponent<Camera>(); cam.fieldOfView = 50f; cam.nearClipPlane = 0.05f;
        int i = 0;
        var plans = new List<(string file, Vector3 pos, Vector3 look)>();
        foreach (var k in kill)
        {
            var b = Bnd(k.go);
            var room = k.go.transform; while (room.parent && room.parent.parent) room = room.parent;   // 房间根（宗祠摆放_1213 下一层）
            var rb = Bnd(room.gameObject);
            Vector3 dir = rb.center - b.center; dir.y = 0f; if (dir.sqrMagnitude < 0.01f) dir = -k.go.transform.forward; dir.Normalize();
            float dist = Mathf.Clamp(b.size.magnitude * 1.8f, 1.6f, 9f);
            var pos = b.center + dir * dist + Vector3.up * Mathf.Min(0.6f, dist * 0.2f);
            string path = k.go.name; for (var p = k.go.transform.parent; p; p = p.parent) path = p.name + "/" + path;
            string file = $"NB{++i:00}_{San(k.go.name)}";
            Log($"{file} [{k.tag}] {path} 中心 {b.center.ToString("F2")} 尺寸 {b.size.ToString("F2")}");
            plans.Add((file, pos, b.center));
            Shot(cam, pos, b.center, file + "_删前");
        }
        foreach (var k in kill) if (k.go) { if (PrefabUtility.IsPartOfPrefabInstance(k.go) && PrefabUtility.GetOutermostPrefabInstanceRoot(k.go) != k.go) PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(k.go), PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction); Object.DestroyImmediate(k.go); }
        foreach (var p in plans) Shot(cam, p.pos, p.look, p.file + "_删后");
        Log($"删掉 {kill.Count} 件；炮术提示引用清掉 {nref} 个");
        Object.DestroyImmediate(cam.gameObject);
        EditorSceneManager.MarkSceneDirty(sc);
        if (!EditorSceneManager.SaveScene(sc)) throw new Exception("存场景失败");
        Log("场景已存");

        // 小鸡预览：按新规则摆一次拍图，不存盘
        var sp = Object.FindObjectsOfType<BirdSpawnPoint>(true).FirstOrDefault(s => s.GetComponentsInChildren<BirdBrain>(true).Any(b => b.kind == BirdKind.Chick));
        if (sp)
        {
            var cam2 = new GameObject("拍图相机2").AddComponent<Camera>(); cam2.fieldOfView = 45f; cam2.nearClipPlane = 0.05f;
            var hen = sp.GetComponentsInChildren<BirdBrain>(true).First(b => b.kind == BirdKind.Hen);
            Vector3 c0 = sp.brood ? sp.brood.position : hen.transform.position;
            var chicks0 = sp.GetComponentsInChildren<BirdBrain>(true).Where(b => b.kind == BirdKind.Chick).ToList();
            Log($"鸡群 {sp.name}：母鸡 {hen.name} 原位 {c0.ToString("F2")}，预制体里小鸡 {chicks0.Count} 只 → 2^{sp.chickPow} = {sp.ChickCount} 只，散开半径 {sp.chickScatter} m，autoParade={sp.autoParade}");
            Vector3 f = Vector3.ProjectOnPlane(hen.transform.forward, Vector3.up).normalized; if (f.sqrMagnitude < 0.1f) f = Vector3.forward;
            Shot(cam2, c0 + f * 2.6f + Vector3.up * 1.9f, c0, "XJ00_小鸡_改前");
            Shot(cam2, c0 + Vector3.up * 3.2f + f * 0.2f, c0, "XJ00_小鸡_改前_俯视");
            for (int s = 1; s <= 3; s++)
            {
                sp.ArrangeChicks(1217 + s);
                var act = sp.GetComponentsInChildren<BirdBrain>(false).Where(b => b.kind == BirdKind.Chick).ToList();
                float maxR = act.Max(b => BirdGuests.Flat(b.transform.position, c0));
                float minGap = float.MaxValue; for (int a = 0; a < act.Count; a++) for (int c = a + 1; c < act.Count; c++) minGap = Mathf.Min(minGap, BirdGuests.Flat(act[a].transform.position, act[c].transform.position));
                Log($"小鸡第 {s} 种随机：在场 {act.Count} 只，离原位最远 {maxR:F2} m，最近两只相距 {minGap:F2} m");
                Shot(cam2, c0 + f * 2.6f + Vector3.up * 1.9f, c0, $"XJ0{s}_小鸡_随机{s}");
                Shot(cam2, c0 + Vector3.up * 3.2f + f * 0.2f, c0, $"XJ0{s}_小鸡_随机{s}_俯视");
            }
        }
        else Log("没找到鸡群落位点");
        Log("DONE");
        File.WriteAllText(Out + "/DONE_noboards.txt", "ok");
    }

    static string San(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Length > 40 ? s.Substring(0, 40) : s; }

    static void Shot(Camera cam, Vector3 pos, Vector3 look, string name)
    {
        cam.transform.position = pos; cam.transform.LookAt(look);
        var rt = new RenderTexture(1600, 1000, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt; cam.Render();
        var old = RenderTexture.active; RenderTexture.active = rt;
        var tx = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tx.Apply();
        RenderTexture.active = old; cam.targetTexture = null; Object.DestroyImmediate(rt);
        File.WriteAllBytes(Out + "/" + Shots + "/" + name + ".jpg", tx.EncodeToJPG(90)); Object.DestroyImmediate(tx);
    }
}
