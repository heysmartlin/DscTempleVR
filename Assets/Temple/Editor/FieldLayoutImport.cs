// 把头显上「现场布置」存的 field_layout.json 写回附加场景 unitylatest（禁入盒/活动范围/鸡窝/鸭/公鸡原位/新增禁入盒/校准点），
// 并出偏差表（md+csv）、偏差图（俯视：灰=线稿 彩=现场 白箭头=挪动）、重出 gate_map。
// 菜单：DSC/实地/导入现场布置（只写 unitylatest；主场景 Temple 里的道具只列不写）
//       DSC/实地/导入现场布置（含主场景 Temple）
// 批处理：-executeMethod FieldLayoutImport.Batch -fieldlayout=<json> [-includetemple] [-fielddry] [-fieldout=<目录>]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Birds;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FieldLayoutImport
{
    public const string Root = "C:/3DProjects/DengShichang/虚实场景落地";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";
    const string AddScenePath = "Assets/Temple/Scenes/unitylatest.unity";

    [MenuItem("DSC/实地/导入现场布置")] static void Menu() => MenuRun(false);
    [MenuItem("DSC/实地/导入现场布置（含主场景 Temple）")] static void MenuTemple() => MenuRun(true);

    static void MenuRun(bool includeTemple)
    {
        var dir = Root + "/现场数据"; Directory.CreateDirectory(dir);
        var path = EditorUtility.OpenFilePanel("选头显拉回来的 field_layout.json", dir, "json");
        if (string.IsNullOrEmpty(path)) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        int k = EditorUtility.DisplayDialogComplex("导入现场布置", "写回 unitylatest" + (includeTemple ? " 和 Temple" : "") + " 并保存场景，还是只出偏差表（场景不改）？", "写回并保存", "取消", "只出偏差表");
        if (k == 1) return;
        var outDir = Run(path, includeTemple, k == 2, null);
        if (outDir != null) EditorUtility.RevealInFinder(Path.Combine(outDir, "偏差表.md"));
    }

    public static void Batch()
    {
        string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }
        bool Flag(string k) => Environment.GetCommandLineArgs().Contains(k);
        var p = Arg("-fieldlayout=");
        var o = Run(p, Flag("-includetemple"), Flag("-fielddry"), Arg("-fieldout="));
        EditorApplication.Exit(o == null ? 1 : 0);
    }

    // ---------------- 主流程 ----------------
    class Row { public string name, kind, scene, src, status; public Vector3 c0, c; public Vector2 s0, s; public float yaw0, yaw; public bool en; public bool added; }

    static string PathOf(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }
    static Vector3 Flat(Vector3 a) { a.y = 0f; return a; }
    static Quaternion Ry(float y) => Quaternion.Euler(0f, y, 0f);

    public static string Run(string path, bool includeTemple, bool dry, string outDir)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Debug.LogError("DSC_IMPORT 没有文件 " + path); return null; }
        FieldLayout.LayoutJ j;
        try { j = JsonUtility.FromJson<FieldLayout.LayoutJ>(File.ReadAllText(path)); } catch (Exception e) { Debug.LogError("DSC_IMPORT 读不了 " + e.Message); return null; }
        if (j == null || j.items == null) { Debug.LogError("DSC_IMPORT 文件不是现场布置"); return null; }
        if (j.version > FieldLayout.Version) Debug.LogWarning("DSC_IMPORT 文件版本 " + j.version + " 比程序新（" + FieldLayout.Version + "）");
        outDir = outDir ?? Path.Combine(Root, "现场数据", DateTime.Now.ToString("yyyyMMdd_HHmmss") + (dry ? "_预览" : "_导入"));
        Directory.CreateDirectory(outDir);

        var main = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var add = EditorSceneManager.OpenScene(AddScenePath, OpenSceneMode.Additive);
        var scenes = new Dictionary<string, Scene> { { main.name, main }, { add.name, add } };
        var dirty = new HashSet<string>();

        // scene + 路径 → transform 列表（层级顺序；名字里可能有 "/"，所以整条路径比较，不拆分）
        var byPath = new Dictionary<string, List<Transform>>();
        foreach (var sc in scenes.Values)
            foreach (var r in sc.GetRootGameObjects())
                foreach (var t in r.GetComponentsInChildren<Transform>(true))
                {
                    var k = sc.name + ":" + PathOf(t);
                    if (!byPath.TryGetValue(k, out var l)) byPath[k] = l = new List<Transform>();
                    l.Add(t);
                }
        var sp = UnityEngine.Object.FindObjectsOfType<BirdSpawnPoint>(true).FirstOrDefault(x => x.gameObject.scene == add) ?? UnityEngine.Object.FindObjectOfType<BirdSpawnPoint>(true);
        var fm = UnityEngine.Object.FindObjectsOfType<FieldMode>(true).FirstOrDefault();
        var rows = new List<Row>();
        var calibItems = new Dictionary<string, FieldLayout.ItemJ>();

        foreach (var ij in j.items)
        {
            var row = new Row { name = ij.name, kind = ij.kind, scene = ij.scene, src = ij.src, c0 = ij.center0, c = ij.center, s0 = ij.size0, s = ij.size, yaw0 = ij.yaw0, yaw = ij.yaw, en = ij.enabled, added = ij.added };
            rows.Add(row);
            calibItems[ij.name] = ij;
            bool moved = Flat(ij.center - ij.center0).magnitude > 0.005f || Mathf.Abs(Mathf.DeltaAngle(ij.yaw, ij.yaw0)) > 0.2f || (ij.size - ij.size0).magnitude > 0.005f || !ij.enabled || ij.added;
            if (ij.scene == main.name && !includeTemple) { row.status = moved ? "主场景，未写回" : "未改"; continue; }
            if (!scenes.TryGetValue(ij.scene ?? "", out var scn)) { row.status = "场景不在：" + ij.scene; continue; }

            if (ij.added)
            {
                if (!sp) { row.status = "没有落位点，没法新增"; continue; }
                var root = sp.transform.Find(FieldLayout.AddedRoot);
                if (!root) { root = new GameObject(FieldLayout.AddedRoot).transform; root.SetParent(sp.transform, false); }
                var tr = root.Find(ij.name);
                if (!tr)
                {
                    var go = new GameObject(ij.name); go.transform.SetParent(root, false);
                    var nb = go.AddComponent<BoxCollider>(); nb.isTrigger = true; nb.size = new Vector3(0.5f, 1f, 0.5f); nb.center = new Vector3(0f, 0.5f, 0f);
                    go.AddComponent<BirdObstacle>(); tr = go.transform;
                }
                var bc = tr.GetComponent<BoxCollider>() ?? tr.gameObject.AddComponent<BoxCollider>();
                if (!tr.GetComponent<BirdObstacle>()) tr.gameObject.AddComponent<BirdObstacle>();
                tr.position = new Vector3(ij.center.x, FieldMode.Origin.y, ij.center.z);
                WriteBox(tr, bc, ij.center, ij.size, ij.yaw, ij.enabled);
                row.status = "新增"; dirty.Add(scn.name); continue;
            }

            var key = ij.id; int nth = 1;
            int tl = key.LastIndexOf('~');
            if (tl > 0 && int.TryParse(key.Substring(tl + 1), out var nn)) { nth = nn; key = key.Substring(0, tl); }
            if (!byPath.TryGetValue(key, out var cands) || cands.Count == 0) { row.status = "场景里找不到"; continue; }
            Transform t = null; BoxCollider box = null;
            var kind = ij.kind;
            if (kind == "Box" || kind == "Area")
            {
                // 同路径多个 → 取当前中心离 center0 最近的盒子（场景已导入过一次时也认得出）
                float best = float.MaxValue;
                foreach (var ct in cands) foreach (var b in ct.GetComponents<BoxCollider>())
                {
                    float d = Flat(b.transform.TransformPoint(b.center) - ij.center0).magnitude;
                    float d2 = Flat(b.transform.TransformPoint(b.center) - ij.center).magnitude;
                    d = Mathf.Min(d, d2);
                    if (d < best) { best = d; box = b; t = ct; }
                }
                if (!box) { row.status = "找不到碰撞盒"; continue; }
                WriteBox(t, box, ij.center, ij.size, ij.yaw, kind == "Area" || ij.enabled);
            }
            else
            {
                t = cands[Mathf.Clamp(nth - 1, 0, cands.Count - 1)];
                if (kind == "Brood" || kind == "Duck")
                {
                    var d = Flat(ij.center - t.position);
                    Undo.RecordObject(t, "导入现场布置");
                    t.position += d; Rec(t);
                    if (sp)
                        foreach (var b in UnityEngine.Object.FindObjectsOfType<BirdBrain>(true))
                        {
                            if (!(b.transform.IsChildOf(sp.transform) || (sp.area && b.area == sp.area))) continue;
                            bool mine = kind == "Duck" ? b.kind == BirdKind.Duck : (b.kind == BirdKind.Hen || b.kind == BirdKind.Chick);
                            if (!mine || b.transform.IsChildOf(t)) continue;
                            Undo.RecordObject(b.transform, "导入现场布置"); b.transform.position += d; Rec(b.transform);
                        }
                }
                else if (kind == "Rooster")
                {
                    Undo.RecordObject(t, "导入现场布置");
                    t.position = new Vector3(ij.center.x, t.position.y, ij.center.z); Rec(t);
                }
                else   // Prop：只改水平位置和朝向
                {
                    Undo.RecordObject(t, "导入现场布置");
                    float dy = Mathf.DeltaAngle(t.eulerAngles.y, ij.yaw); if (Mathf.Abs(dy) > 1e-3f) t.rotation = Ry(dy) * t.rotation;
                    t.position = new Vector3(ij.center.x, t.position.y, ij.center.z); Rec(t);
                }
            }
            row.status = moved ? "已写回" : "未改";
            dirty.Add(scn.name);
        }

        // 校准点：现场测过的用实测，否则按所在物件的新位姿推
        if (fm)
        {
            var cp = new Vector3[FieldMode.PtWorld.Length];
            string[] ids = { "gate_w", "gate_e", "col_w", "col_e" };
            for (int i = 0; i < cp.Length; i++)
            {
                cp[i] = FieldMode.PtWorld[i];
                var f = j.features?.FirstOrDefault(x => x.id == ids[i]);
                if (f != null && f.has) { cp[i] = f.measured; cp[i].y = FieldMode.Origin.y; continue; }
                string item = i < 2 ? "门槛" : i == 2 ? "檐柱_西" : "檐柱_东";
                if (f != null && calibItems.TryGetValue(item, out var ij))
                {
                    var l = Quaternion.Inverse(Ry(ij.yaw0)) * Flat(f.model - ij.center0);
                    var ls = new Vector3(ij.size0.x > 1e-4f ? l.x / ij.size0.x * ij.size.x : l.x, 0, ij.size0.y > 1e-4f ? l.z / ij.size0.y * ij.size.y : l.z);
                    cp[i] = Flat(ij.center) + Ry(ij.yaw) * ls; cp[i].y = FieldMode.Origin.y;
                }
            }
            Undo.RecordObject(fm, "导入现场布置");
            fm.calibPts = cp; Rec(fm);
            dirty.Add(fm.gameObject.scene.name);
            Debug.Log("DSC_IMPORT calibPts " + string.Join(" ", cp.Select(v => v.ToString("F3"))));
        }
        Physics.SyncTransforms();

        // 输出
        WriteTables(j, rows, path, outDir, dry, includeTemple);
        DrawMap(j, Path.Combine(outDir, "偏差图.png"));
        File.Copy(path, Path.Combine(outDir, Path.GetFileName(path)), true);
        try { GateMerge.Survey(outDir, false); } catch (Exception e) { Debug.LogWarning("DSC_IMPORT gate_map 没出来：" + e.Message); }

        if (!dry)
        {
            foreach (var n in dirty) if (scenes.TryGetValue(n, out var sc)) { EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc); }
            Debug.Log("DSC_IMPORT 已写回并保存 " + string.Join(",", dirty));
        }
        else
        {
            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);   // 丢弃内存里的修改
            Debug.Log("DSC_IMPORT 预览，场景未改");
        }
        Debug.Log("DSC_IMPORT out=" + outDir);
        return outDir;
    }

    static void Rec(UnityEngine.Object o) { if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o); EditorUtility.SetDirty(o); }

    static void WriteBox(Transform t, BoxCollider bc, Vector3 c, Vector2 s, float yaw, bool en)
    {
        Undo.RecordObject(t, "导入现场布置"); Undo.RecordObject(bc, "导入现场布置");
        float dy = Mathf.DeltaAngle(t.eulerAngles.y, yaw); if (Mathf.Abs(dy) > 1e-3f) t.rotation = Ry(dy) * t.rotation;
        var ls = t.lossyScale; var sz = bc.size;
        sz.x = Mathf.Max(0.02f, s.x) / Mathf.Max(1e-4f, Mathf.Abs(ls.x)); sz.z = Mathf.Max(0.02f, s.y) / Mathf.Max(1e-4f, Mathf.Abs(ls.z)); bc.size = sz;
        var w = t.TransformPoint(bc.center); t.position += new Vector3(c.x - w.x, 0f, c.z - w.z);
        bc.enabled = en;
        Rec(t); Rec(bc);
    }

    // ---------------- 偏差表 ----------------
    static string F(float v) => v.ToString("+0.00;-0.00;0.00");
    static void WriteTables(FieldLayout.LayoutJ j, List<Row> rows, string src, string outDir, bool dry, bool includeTemple)
    {
        var md = new StringBuilder(); var csv = new StringBuilder();
        md.AppendLine("# 现场布置偏差表");
        md.AppendLine();
        md.AppendLine("- 文件：" + src);
        md.AppendLine("- 头显保存：" + j.time + "，校准：" + j.calibTime + "，设备：" + j.device + "，版本 " + j.version + "，应用 " + j.app);
        md.AppendLine("- 本次：" + (dry ? "只出偏差表（场景未改）" : "已写回 unitylatest" + (includeTemple ? " 和 Temple" : "")) + "，" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        md.AppendLine("- Δ = 现场 − 线稿（米 / 度），x 东为正，z 门内（北）为正。按水平偏移从大到小排。");
        md.AppendLine();
        md.AppendLine("| 物件 | 类型 | 来源 | Δx | Δz | 偏移 | Δ朝向° | Δ宽 | Δ深 | 现场宽×深 | 启用 | 状态 |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
        csv.AppendLine("name,kind,src,dx,dz,dist,dyaw,dw,dd,w,d,enabled,status,scene");
        foreach (var r in rows.OrderByDescending(r => r.added ? 99f : Flat(r.c - r.c0).magnitude))
        {
            var d = Flat(r.c - r.c0); bool box = r.kind == "Box" || r.kind == "Area";
            string dw = box ? F(r.s.x - r.s0.x) : "", dd = box ? F(r.s.y - r.s0.y) : "", sz = box ? r.s.x.ToString("0.00") + "×" + r.s.y.ToString("0.00") : "";
            md.AppendLine("| " + r.name + " | " + KindName(r.kind) + " | " + r.src + " | " + (r.added ? "—" : F(d.x)) + " | " + (r.added ? "—" : F(d.z)) + " | " + (r.added ? "新增" : d.magnitude.ToString("0.00")) + " | " + (r.added ? "—" : F(Mathf.DeltaAngle(r.yaw0, r.yaw))) +
                " | " + (r.added ? "" : dw) + " | " + (r.added ? "" : dd) + " | " + sz + " | " + (r.kind == "Box" ? (r.en ? "是" : "**停用**") : "") + " | " + r.status + " |");
            csv.AppendLine(string.Join(",", Q(r.name), r.kind, r.src, d.x.ToString("0.000"), d.z.ToString("0.000"), d.magnitude.ToString("0.000"), Mathf.DeltaAngle(r.yaw0, r.yaw).ToString("0.0"),
                box ? (r.s.x - r.s0.x).ToString("0.000") : "", box ? (r.s.y - r.s0.y).ToString("0.000") : "", box ? r.s.x.ToString("0.000") : "", box ? r.s.y.ToString("0.000") : "", r.en, Q(r.status), r.scene));
        }
        md.AppendLine();
        md.AppendLine("## 现场特征点");
        md.AppendLine();
        md.AppendLine("| 点 | 名称 | 线稿 x,z | 现场 x,z | Δx | Δz | 距离 | 记录时间 |");
        md.AppendLine("|---|---|---|---|---|---|---|---|");
        if (j.features != null)
            foreach (var f in j.features)
            {
                if (!f.has) { md.AppendLine("| " + f.id + " | " + f.name + " | " + f.model.x.ToString("0.00") + "," + f.model.z.ToString("0.00") + " | 未记 | | | | |"); continue; }
                var d = Flat(f.measured - f.model);
                md.AppendLine("| " + f.id + " | " + f.name + " | " + f.model.x.ToString("0.00") + "," + f.model.z.ToString("0.00") + " | " + f.measured.x.ToString("0.00") + "," + f.measured.z.ToString("0.00") + " | " + F(d.x) + " | " + F(d.z) + " | " + d.magnitude.ToString("0.00") + " | " + f.time + " |");
            }
        md.AppendLine();
        md.AppendLine("偏差图：灰 = 线稿，青 = 现场禁入盒，暗灰 = 现场停用，紫 = 现场新增，绿 = 活动范围，黄/蓝/红圈 = 鸡窝/鸭/公鸡原位，白线 = 挪动方向，品红十字 = 线稿特征点，绿十字 = 现场实测点。");
        File.WriteAllText(Path.Combine(outDir, "偏差表.md"), md.ToString(), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(outDir, "偏差表.csv"), csv.ToString(), new UTF8Encoding(true));
    }
    static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    static string KindName(string k) => k == "Box" ? "禁入盒" : k == "Area" ? "活动范围" : k == "Brood" ? "鸡窝" : k == "Duck" ? "鸭原位" : k == "Rooster" ? "公鸡原位" : "道具";

    // ---------------- 偏差图 ----------------
    const float X0 = -18f, X1 = -6f, Z0 = -25f, Z1 = -8f, PPM = 60f;
    static Texture2D tex; static Color32[] px; static int W, H;
    static void Px(int x, int y, Color c) { if (x < 0 || y < 0 || x >= W || y >= H) return; px[y * W + x] = c; }
    static Vector2 P(Vector3 w) => new Vector2((w.x - X0) * PPM, (w.z - Z0) * PPM);
    static void Line(Vector2 a, Vector2 b, Color c, int th = 1)
    {
        int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y))) + 1;
        for (int i = 0; i <= n; i++)
        {
            var p = Vector2.Lerp(a, b, i / (float)n);
            for (int dx = -(th / 2); dx <= th / 2; dx++) for (int dy = -(th / 2); dy <= th / 2; dy++) Px(Mathf.RoundToInt(p.x) + dx, Mathf.RoundToInt(p.y) + dy, c);
        }
    }
    static void Rect(Vector3 c, Vector2 s, float yaw, Color col, int th)
    {
        var R = Ry(yaw); var cs = new Vector2[4];
        for (int i = 0; i < 4; i++) cs[i] = P(c + R * new Vector3((i == 0 || i == 3 ? -1 : 1) * s.x * .5f, 0, (i < 2 ? -1 : 1) * s.y * .5f));
        for (int i = 0; i < 4; i++) Line(cs[i], cs[(i + 1) % 4], col, th);
    }
    static void Circ(Vector3 c, float r, Color col, int th) { for (int i = 0; i < 36; i++) Line(P(c + new Vector3(Mathf.Cos(i * Mathf.PI / 18f), 0, Mathf.Sin(i * Mathf.PI / 18f)) * r), P(c + new Vector3(Mathf.Cos((i + 1) * Mathf.PI / 18f), 0, Mathf.Sin((i + 1) * Mathf.PI / 18f)) * r), col, th); }
    static void Cross(Vector3 c, float r, Color col) { Line(P(c - Vector3.right * r), P(c + Vector3.right * r), col, 2); Line(P(c - Vector3.forward * r), P(c + Vector3.forward * r), col, 2); }
    static void Arrow(Vector3 a, Vector3 b, Color col)
    {
        if (Flat(b - a).magnitude < 0.03f) return;
        Line(P(a), P(b), col, 2);
        var d = Flat(b - a).normalized; var n = new Vector3(-d.z, 0, d.x);
        Line(P(b), P(b - d * .18f + n * .09f), col, 2); Line(P(b), P(b - d * .18f - n * .09f), col, 2);
    }

    public static void DrawMap(FieldLayout.LayoutJ j, string file)
    {
        W = Mathf.RoundToInt((X1 - X0) * PPM); H = Mathf.RoundToInt((Z1 - Z0) * PPM);
        tex = new Texture2D(W, H, TextureFormat.RGB24, false); px = new Color32[W * H];
        var bg = new Color32(24, 24, 27, 255); for (int i = 0; i < px.Length; i++) px[i] = bg;
        var grid = new Color(0.17f, 0.17f, 0.19f);
        for (float x = Mathf.Ceil(X0); x <= X1; x += 1f) Line(P(new Vector3(x, 0, Z0)), P(new Vector3(x, 0, Z1)), grid);
        for (float z = Mathf.Ceil(Z0); z <= Z1; z += 1f) Line(P(new Vector3(X0, 0, z)), P(new Vector3(X1, 0, z)), grid);
        var gray = new Color(0.5f, 0.5f, 0.5f); var cyan = new Color(0.2f, 0.85f, 1f); var off = new Color(0.33f, 0.33f, 0.36f);
        var purple = new Color(0.75f, 0.4f, 1f); var green = new Color(0.3f, 0.9f, 0.4f);
        foreach (var it in j.items)
        {
            bool box = it.kind == "Box" || it.kind == "Area";
            if (box && !it.added) Rect(it.center0, it.size0, it.yaw0, gray, 1);
            if (it.kind == "Brood" || it.kind == "Duck" || it.kind == "Rooster") Circ(it.center0, it.kind == "Brood" ? .4f : .2f, gray, 1);
        }
        foreach (var it in j.items)
        {
            var col = it.kind == "Area" ? green : it.added ? purple : !it.enabled ? off : cyan;
            if (it.kind == "Box" || it.kind == "Area") Rect(it.center, it.size, it.yaw, col, it.kind == "Area" ? 2 : 2);
            else if (it.kind == "Brood") Circ(it.center, .4f, new Color(1f, 0.85f, 0.15f), 2);
            else if (it.kind == "Duck") Circ(it.center, .2f, new Color(0.3f, 0.65f, 1f), 2);
            else if (it.kind == "Rooster") Circ(it.center, .2f, new Color(1f, 0.35f, 0.35f), 2);
            else Circ(it.center, .08f, new Color(0.6f, 0.6f, 0.6f), 1);
            if (!it.added && it.kind != "Prop") Arrow(it.center0, it.center, Color.white);
        }
        if (j.features != null)
            foreach (var f in j.features) { Cross(f.model, .08f, new Color(1f, 0.25f, 0.85f)); if (f.has) Cross(f.measured, .1f, green); }
        Cross(FieldMode.Origin, .25f, Color.white);
        tex.SetPixels32(px); tex.Apply();
        File.WriteAllBytes(file, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex); tex = null; px = null;
    }
}
