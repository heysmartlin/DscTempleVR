// 虚实场景落地用的测量导出（主场景 Temple + 附加场景 unitylatest）。12-10 起旧的 Temple_正门鸡鸭 已删，搬场景的 MakeAdd 一并去掉。
// 批处理：-executeMethod GateMerge.Survey
// 导入现场布置（FieldLayoutImport）后会调 Survey(输出目录, reopen:false) 用当前已打开的场景重出 gate_map。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Birds;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GateMerge
{
    const string AddScene = "Assets/Temple/Scenes/unitylatest.unity";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";
    const string Out = "C:/dsc_work/dscmain/survey";

    static string V(Vector3 v) => v.x.ToString("0.00") + "," + v.y.ToString("0.00") + "," + v.z.ToString("0.00");
    static string Box(BoxCollider b)
    {
        var t = b.transform;
        return "c=" + V(t.TransformPoint(b.center)) + " size=" + V(Vector3.Scale(b.size, t.lossyScale)) + " yaw=" + t.eulerAngles.y.ToString("0.0");
    }
    static Bounds RB(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    public static void Survey() => Survey(Out);

    public static void Survey(string Out, bool reopen = true)
    {
        var sb = new StringBuilder(); Directory.CreateDirectory(Out);
        try
        {
            if (reopen)
            {
                EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
                EditorSceneManager.OpenScene(AddScene, OpenSceneMode.Additive);
            }
            Physics.SyncTransforms();
            var tv = Object.FindObjectOfType<TempleVR>();
            for (int i = 0; i < tv.ids.Length; i++) sb.AppendLine("STATION " + tv.ids[i] + " " + V(tv.stationPos[i]) + " face=" + tv.stationFace[i]);
            foreach (var sp in Object.FindObjectsOfType<BirdSpawnPoint>())
            {
                sb.AppendLine("SPAWN " + sp.name + " area " + Box(sp.area) + " brood=" + V(sp.brood.position) + " duck=" + V(sp.duck.position) + " homeR=" + sp.homeRadius);
                foreach (var b in sp.noGo) if (b) sb.AppendLine("NOGO " + b.name + " " + Box(b) + (b.enabled ? "" : " disabled"));
            }
            foreach (var o in Object.FindObjectsOfType<BirdObstacle>()) { var b = o.GetComponent<BoxCollider>(); if (b) sb.AppendLine("OBST " + o.name + " " + Box(b)); }
            foreach (var bb in Object.FindObjectsOfType<BirdBrain>()) sb.AppendLine("BIRD " + bb.name + " " + bb.kind + " " + V(bb.transform.position) + " yaw=" + bb.transform.eulerAngles.y.ToString("0"));
            foreach (var rn in new[] { "线稿祠堂道具", "线稿家具（落位json）", "线稿祠堂家具" })
            {
                var root = GameObject.Find(rn); if (!root) continue;
                foreach (Transform c in root.transform) { var b = RB(c.gameObject); sb.AppendLine("ITEM " + rn + " | " + c.name + " pos=" + V(c.position) + " yaw=" + c.eulerAngles.y.ToString("0") + " bmin=" + V(b.min) + " bmax=" + V(b.max)); }
            }
            // 正门附近的建筑碰撞体（名字+范围）
            var cols = Object.FindObjectsOfType<Collider>().Where(c => c.bounds.Intersects(new Bounds(new Vector3(-12.25f, 1f, -16f), new Vector3(14f, 4f, 16f)))).ToList();
            foreach (var c in cols.OrderBy(c => c.name)) sb.AppendLine("COL " + c.GetType().Name + " " + c.name + " root=" + c.transform.root.name + " bmin=" + V(c.bounds.min) + " bmax=" + V(c.bounds.max));

            // 高度图：x[-18,-6] z[-25,-8] 5cm，从 y=2.2 往下打；占位：y=1.0 / 0.35 小盒子
            float x0 = -18f, x1 = -6f, z0 = -25f, z1 = -8f, s = 0.05f;
            int nx = Mathf.RoundToInt((x1 - x0) / s), nz = Mathf.RoundToInt((z1 - z0) / s);
            var h = new float[nx, nz]; var occ1 = new bool[nx, nz]; var occ0 = new bool[nx, nz];
            var hn = new Dictionary<string, Vector4>();
            int mask = Physics.DefaultRaycastLayers;
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                float x = x0 + (i + .5f) * s, z = z0 + (j + .5f) * s;
                h[i, j] = float.NaN;
                if (Physics.Raycast(new Vector3(x, 2.2f, z), Vector3.down, out var hit, 4f, mask, QueryTriggerInteraction.Ignore))
                {
                    h[i, j] = hit.point.y;
                    var key = hit.collider.name; if (!hn.ContainsKey(key)) hn[key] = new Vector4(0, 0, 0, 0); hn[key] += new Vector4(1, 0, 0, 0);
                }
                occ1[i, j] = Physics.CheckBox(new Vector3(x, 1.0f, z), new Vector3(s * .5f, .15f, s * .5f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                occ0[i, j] = Physics.CheckBox(new Vector3(x, 0.45f, z), new Vector3(s * .5f, .1f, s * .5f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            }
            foreach (var kv in hn.OrderByDescending(k => k.Value.x)) sb.AppendLine("HITNAME " + kv.Key + " cells=" + kv.Value.x);
            // 剖面：x=-12.25 沿 z；以及若干 z 处沿 x
            sb.AppendLine("PROFILE_Z x=-12.25");
            int ic = Mathf.FloorToInt((-12.25f - x0) / s);
            for (int j = 0; j < nz; j++) sb.Append((z0 + (j + .5f) * s).ToString("0.00") + ":" + h[ic, j].ToString("0.000") + (occ0[ic, j] ? "o" : "") + (occ1[ic, j] ? "O" : "") + " ");
            sb.AppendLine();
            using (var w = new StreamWriter(Out + "/heightmap.csv"))
            {
                w.WriteLine("x0=" + x0 + " z0=" + z0 + " s=" + s + " nx=" + nx + " nz=" + nz + " ; row=j(z) col=i(x) ; value=h ; flags o=occ0.45 O=occ1.0");
                for (int j = 0; j < nz; j++)
                {
                    var line = new StringBuilder();
                    for (int i = 0; i < nx; i++) { line.Append(float.IsNaN(h[i, j]) ? "nan" : h[i, j].ToString("0.000")); if (occ0[i, j]) line.Append("o"); if (occ1[i, j]) line.Append("O"); line.Append(i < nx - 1 ? "," : ""); }
                    w.WriteLine(line);
                }
            }
            // 俯视图 PNG（每格 3px）：高度灰度、占位色、鸟活动范围/禁入区/家具/鸟/道具/站位叠加
            int k = 3; var tex = new Texture2D(nx * k, nz * k, TextureFormat.RGB24, false);
            System.Func<float, float, Vector2Int> P = (x, z) => new Vector2Int(Mathf.RoundToInt((x - x0) / s * k), Mathf.RoundToInt((z - z0) / s * k));
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                Color c = float.IsNaN(h[i, j]) ? new Color(.15f, .15f, .2f) : Color.Lerp(new Color(.25f, .25f, .25f), Color.white, Mathf.InverseLerp(-.6f, .8f, h[i, j]));
                if (occ0[i, j]) c = new Color(1f, .6f, .1f); if (occ1[i, j]) c = new Color(.75f, .1f, .1f);
                for (int a = 0; a < k; a++) for (int b = 0; b < k; b++) tex.SetPixel(i * k + a, j * k + b, c);
            }
            for (float gx = Mathf.Ceil(x0); gx <= x1; gx += 1f) for (int py = 0; py < nz * k; py += 2) tex.SetPixel(P(gx, 0).x, py, Mathf.Approximately(gx % 5f, 0f) ? Color.cyan : new Color(.3f, .5f, .9f));
            for (float gz = Mathf.Ceil(z0); gz <= z1; gz += 1f) for (int px = 0; px < nx * k; px += 2) tex.SetPixel(px, P(0, gz).y, Mathf.Approximately(gz % 5f, 0f) ? Color.cyan : new Color(.3f, .5f, .9f));
            System.Action<BoxCollider, Color> DrawBox = (bc, col) =>
            {
                var t = bc.transform; var hs = bc.size * .5f;
                var cs = new[] { new Vector3(-hs.x, 0, -hs.z), new Vector3(hs.x, 0, -hs.z), new Vector3(hs.x, 0, hs.z), new Vector3(-hs.x, 0, hs.z) }.Select(v => t.TransformPoint(bc.center + v)).ToArray();
                for (int e = 0; e < 4; e++) Line(tex, P(cs[e].x, cs[e].z), P(cs[(e + 1) % 4].x, cs[(e + 1) % 4].z), col);
            };
            foreach (var o in Object.FindObjectsOfType<BirdObstacle>()) { var b = o.GetComponent<BoxCollider>(); if (b) DrawBox(b, new Color(.2f, .4f, 1f)); }
            foreach (var sp in Object.FindObjectsOfType<BirdSpawnPoint>()) { DrawBox(sp.area, Color.green); foreach (var b in sp.noGo) if (b) DrawBox(b, b.enabled ? Color.red : Color.gray); }
            foreach (var bb in Object.FindObjectsOfType<BirdBrain>()) Dot(tex, P(bb.transform.position.x, bb.transform.position.z), 2, Color.yellow);
            var pr = GameObject.Find("线稿祠堂道具"); if (pr) foreach (Transform c in pr.transform) Dot(tex, P(c.position.x, c.position.z), 3, Color.magenta);
            for (int i = 0; i < tv.ids.Length; i++) Dot(tex, P(tv.stationPos[i].x, tv.stationPos[i].z), 5, Color.cyan);
            tex.Apply(); File.WriteAllBytes(Out + "/gate_map.png", tex.EncodeToPNG());
            sb.AppendLine("MAP x0=" + x0 + " z0=" + z0 + " px_per_m=" + (k / s) + " (y up = +z north)");
            sb.AppendLine("SURVEY_OK");
        }
        catch (System.Exception e) { sb.AppendLine("SURVEY_ERR " + e); }
        File.WriteAllText(Out + "/survey.txt", sb.ToString());
    }

    static void Dot(Texture2D t, Vector2Int p, int r, Color c) { for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++) if (a * a + b * b <= r * r) t.SetPixel(p.x + a, p.y + b, c); }
    static void Line(Texture2D t, Vector2Int a, Vector2Int b, Color c)
    {
        int n = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), 1);
        for (int i = 0; i <= n; i++) t.SetPixel(a.x + (b.x - a.x) * i / n, a.y + (b.y - a.y) * i / n, c);
    }
}
