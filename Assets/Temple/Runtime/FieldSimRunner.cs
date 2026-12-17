// 不到现场的模拟验证（只在编辑器里跑）：在 Temple 里造一个"假现场"——门槛宽/进深、抱鼓石、柱子、矮栏、活动范围各自错位（±0.3~1.5 m），
// 少两件家具、多一块展板，跟踪坐标系随机平移+转向；模拟用户用"手柄"（FieldMode.SimPad）走完整流程：
//   校准 → 布置前鸡鸭测试 → 现场布置（记点、选/抓/转/改尺寸/对角定盒/停用/新加、撤销、长按恢复默认再撤销）→ 保存 → 退出重载 → 自动套用 → 布置后鸡鸭测试。
// 指标：校准残差、对齐误差、各物件与真值的误差、重载前后差、鸡鸭进入真实障碍/跑出真实范围的次数、归队率、报错数。
// 启动：菜单「DSC/实地/模拟验证（假现场）」或 batchmode -executeMethod FieldSimMenu.Batch -dscfieldsimout=<输出目录>
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Birds;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class FieldSimRunner : MonoBehaviour
{
    public const string Key = "dscfieldsim";
    public const string DataRoot = "C:/dsc_work/fsim/data";
    static string outDir;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var o = SessionState.GetString(Key, "");
        if (string.IsNullOrEmpty(o)) return;
        SessionState.EraseString(Key);
        outDir = o;
        var go = new GameObject("FieldSimRunner"); DontDestroyOnLoad(go); go.AddComponent<FieldSimRunner>();
    }

    // ---------------- 场景组 ----------------
    class Scn { public int k, seed, calibN; public bool zero, smallCols; public float rigYaw; public Vector3 rigPos; public string note; }
    static readonly Scn[] Scns =
    {
        new Scn { k = 0, seed = 0, calibN = 2, zero = true, rigYaw = 30f, rigPos = new Vector3(1.0f, 0f, 2.0f), note = "无扰动（线稿=现场），只有跟踪坐标系平移+转向" },
        new Scn { k = 1, seed = 11, calibN = 4, rigYaw = 137f, rigPos = new Vector3(-2.3f, 0f, 1.1f), note = "全扰动；先试 4 点校准（檐柱错位大→应出警告→B 重来只点门槛两点）" },
        new Scn { k = 2, seed = 22, calibN = 2, rigYaw = 251f, rigPos = new Vector3(3.1f, 0f, -2.7f), note = "全扰动；门槛两点校准" },
        new Scn { k = 3, seed = 33, calibN = 2, rigYaw = -64f, rigPos = new Vector3(-0.8f, 0f, -3.4f), note = "全扰动；门槛两点校准" },
        new Scn { k = 4, seed = 44, calibN = 4, smallCols = true, rigYaw = 199f, rigPos = new Vector3(2.2f, 0f, 3.3f), note = "全扰动但檐柱只差 ±0.1 m；4 点校准直接通过" },
    };

    // ---------------- 真值（"现场"，用 Unity 世界坐标表达：理想对齐时现场物体应在的位置）----------------
    class TBox { public string name; public Vector3 c; public Vector2 s; public float yaw; public bool present = true, isNew, isArea; }
    readonly Dictionary<string, TBox> truth = new Dictionary<string, TBox>();
    Vector3 tBrood, tDuck, tRooster;
    Quaternion R0; float yaw0; Vector3 P0;
    System.Random rnd;
    float U(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

    // ---------------- 模拟手柄 ----------------
    FieldMode.FieldPad P;
    enum Btn { Trig, A, B, Grip, X, Y, LTrig, LClick, RClick }
    void Set(Btn b, bool v)
    {
        switch (b)
        {
            case Btn.Trig: P.trig = v; break; case Btn.A: P.a = v; break; case Btn.B: P.b = v; break; case Btn.Grip: P.grip = v; break;
            case Btn.X: P.x = v; break; case Btn.Y: P.y = v; break; case Btn.LTrig: P.lTrig = v; break; case Btn.LClick: P.lClick = v; break; case Btn.RClick: P.rClick = v; break;
        }
    }
    IEnumerator F(int n = 1) { for (int i = 0; i < n; i++) yield return null; }
    IEnumerator Tap(Btn b) { Set(b, true); yield return F(2); Set(b, false); yield return F(2); }
    IEnumerator Hold(Btn b, float secs) { Set(b, true); yield return F(Mathf.CeilToInt(secs * 60f)); Set(b, false); yield return F(2); }
    IEnumerator Flick(float x) { P.ls = new Vector2(x, 0); yield return F(2); P.ls = Vector2.zero; yield return F(2); }

    FieldMode fm; FieldLayout lay; BirdSpawnPoint sp;
    Vector3 L(Vector3 w) => Quaternion.Inverse(R0) * (w - P0);                         // 现场 → 跟踪空间（rig 本地）
    Vector3 Real(Vector3 virt) => P0 + R0 * fm.Rig.InverseTransformPoint(virt);          // 虚拟世界 → 现场
    float RealYaw(float virtYaw) => virtYaw - fm.Rig.eulerAngles.y + yaw0;
    Vector3 Noise() { float a = U(0, Mathf.PI * 2), r = U(0.01f, 0.02f); return new Vector3(Mathf.Cos(a) * r, U(-0.005f, 0.005f), Mathf.Sin(a) * r); }
    void TipReal(Vector3 w, bool noise = true) { w.y = 0f; P.tipOk = true; P.tip = L(w) + (noise ? Noise() : Vector3.zero); }
    void TipVirt(Vector3 v) { P.tipOk = true; P.tip = fm.Rig.InverseTransformPoint(new Vector3(v.x, 0f, v.z)); }
    static Vector3 Flat(Vector3 a) { a.y = 0f; return a; }

    void Head(Vector3 realPos, float realYaw)
    {
        fm.simHead = true; var l = L(new Vector3(realPos.x, 0f, realPos.z)); l.y = 1.6f;
        fm.simHeadPos = l; fm.simHeadYaw = realYaw - yaw0; fm.simHeadPitch = 30f;
    }

    // ---------------- 结果 ----------------
    class ItemErr { public string name, kind, note; public float dc, dyaw, ds, dc0; public bool enOk = true; }
    class BirdRes { public int viol, violFrames, outEv, frames, birds, back, nBirds; public float maxDepth, nestErr; public string detail = ""; }
    class Res
    {
        public Scn s; public int calibN, calibTries; public bool warned; public float resid, widthDiff, alignCm, alignDeg, alignH;
        public List<ItemErr> pre = new List<ItemErr>(), post = new List<ItemErr>();
        public float reloadDiff, reloadRig; public int reloadMiss;
        public BirdRes bPre, bPost; public int errors; public string undoOk = "", restoreOk = "", ops = "";
        public List<string> fails = new List<string>();
    }
    readonly List<Res> results = new List<Res>();
    int errors; readonly List<string> errMsgs = new List<string>();
    readonly StringBuilder log = new StringBuilder();
    void Log(string s) { log.AppendLine(s); Debug.Log("DSC_SIM " + s); }

    void OnLog(string c, string st, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errMsgs.Count < 30) errMsgs.Add(t + ": " + c.Split('\n')[0]); }
    }

    // ================= 主流程 =================
    IEnumerator Start()
    {
        Time.captureDeltaTime = 1f / 60f;
        Application.logMessageReceived += OnLog;
        FieldMode.SimPad = () => P;
        FieldLayout.Log = s => log.AppendLine("  " + s);
        Directory.CreateDirectory(outDir);
        Log("out=" + outDir);
        yield return WaitScene();
        foreach (var s in Scns)
        {
            Res r = null; var e0 = errors;
            var it = RunScn(s, x => r = x);
            while (true)
            {
                object cur;
                try { if (!it.MoveNext()) break; cur = it.Current; }
                catch (Exception ex) { Log("S" + s.k + " EXC " + ex); errors++; break; }
                yield return cur;
            }
            if (r != null) { r.errors = errors - e0; results.Add(r); }
            WriteResults();
        }
        WriteResults();
        Log("DONE errors=" + errors);
        FieldMode.SimPad = null; FieldMode.DataDir = null; FieldLayout.Log = null;
        Application.logMessageReceived -= OnLog;
        Time.captureDeltaTime = 0f;
        if (Application.isBatchMode) EditorApplication.Exit(errors > 0 ? 3 : 0); else EditorApplication.ExitPlaymode();
    }

    IEnumerator WaitScene()
    {
        for (int i = 0; i < 600; i++)
        {
            if (FieldMode.I && FieldMode.I.Rig && SceneManager.GetSceneByName(GateAddLoader.AddScene).isLoaded && FindObjectOfType<BirdSpawnPoint>()) break;
            yield return null;
        }
        yield return F(60);
        fm = FieldMode.I; sp = FindObjectOfType<BirdSpawnPoint>();
    }

    IEnumerator Reload()
    {
        SceneManager.LoadScene("Temple", LoadSceneMode.Single);
        yield return F(3);
        SceneManager.LoadScene(GateAddLoader.AddScene, LoadSceneMode.Additive);
        yield return F(3);
        yield return WaitScene();
    }

    // 真值生成（在 Scan 之后：用线稿默认值做底）
    void MakeTruth(Scn s)
    {
        rnd = new System.Random(s.seed * 7919 + 17);
        truth.Clear();
        foreach (var it in lay.items)
        {
            if (!it.IsBox || it.added) continue;
            truth[it.name] = new TBox { name = it.name, c = it.c0, s = it.s0, yaw = it.yaw0, isArea = it.kind == FieldLayout.Kind.Area };
        }
        Vector3 Pos(FieldLayout.Kind k) => lay.items.First(i => i.kind == k).c0;
        Vector3 brood0 = Pos(FieldLayout.Kind.Brood), duck0 = Pos(FieldLayout.Kind.Duck), roo0 = Pos(FieldLayout.Kind.Rooster);
        tBrood = brood0; tDuck = duck0; tRooster = roo0;
        if (s.zero) return;
        TBox T(string n) => truth.TryGetValue(n, out var b) ? b : null;
        var g = T("门槛");
        float zOut = g.c.z - g.s.y * .5f, w = g.s.x + U(-.3f, .3f), d = U(.2f, .5f), dw = (w - g.s.x) * .5f;
        g.s = new Vector2(w, d); g.c = new Vector3(g.c.x, g.c.y, zOut + d * .5f);
        var ww = T("头门前墙_西"); if (ww != null) ww.c.x -= dw;
        var we = T("头门前墙_东"); if (we != null) we.c.x += dw;
        Vector3 drumAvg = Vector3.zero;
        foreach (var n in new[] { "抱鼓石_西", "抱鼓石_东" })
        {
            var b = T(n); var dlt = new Vector3(U(-.4f, .4f), 0, U(-.3f, .3f));
            b.c += dlt; drumAvg += dlt * .5f; b.yaw += U(-10f, 10f); b.s = new Vector2(b.s.x * U(.7f, 1.4f), b.s.y * U(.7f, 1.4f));
        }
        float cm = s.smallCols ? .1f : 1.5f;
        foreach (var n in new[] { "檐柱_西", "檐柱_东" }) { var b = T(n); b.c += new Vector3(U(-cm, cm), 0, U(-cm, cm)); }
        foreach (var n in new[] { "堂柱_西前", "堂柱_东前" }) { var b = T(n); b.c += new Vector3(U(-1f, 1f), 0, U(-1f, 1f)); }
        var rail = T("红色矮栏"); rail.c += new Vector3(U(-1f, 1f), 0, U(-1f, 1f)); rail.yaw += U(-10f, 10f);
        var ar = T("活动范围");
        float x0 = ar.c.x - ar.s.x * .5f + U(-1f, 1f), x1 = ar.c.x + ar.s.x * .5f + U(-1f, 1f), z0 = ar.c.z - ar.s.y * .5f + U(-1f, 1f), z1 = ar.c.z + ar.s.y * .5f + U(-1f, 1f);
        ar.c = new Vector3((x0 + x1) * .5f, ar.c.y, (z0 + z1) * .5f); ar.s = new Vector2(x1 - x0, z1 - z0);
        var plank = T("长木板"); if (plank != null) { plank.c += new Vector3(U(-.5f, .5f), 0, U(-.5f, .5f)); plank.yaw += rnd.NextDouble() > .5 ? 12f : -12f; }
        foreach (var n in new[] { "S2_席桌_八仙桌", "竹匾铁架" }) { var b = T(n); if (b != null) b.present = false; }
        truth["展板"] = new TBox { name = "展板", isNew = true, c = new Vector3(FieldMode.Origin.x + 2.0f + U(-.3f, .3f), 0.5f, -17.0f + U(-.3f, .3f)), s = new Vector2(1.2f, 0.3f), yaw = 0f };
        // 窝/原位：抱鼓石跟着走 ±0.2 m、鸭 ±0.3 m、公鸡 ±1 m；不能落在障碍里
        Vector3 Place(Vector3 baseP, float r)
        {
            for (int i = 0; i < 80; i++)
            {
                var p = baseP + new Vector3(U(-r, r), 0, U(-r, r));
                if (Clear(p, 0.45f) && InArea(p, 0.4f)) return p;
            }
            Log("WARN place fallback " + baseP); return baseP;
        }
        tBrood = Place(brood0 + drumAvg, .2f); tDuck = Place(duck0, .3f); tRooster = Place(roo0, 1f);
    }

    bool InBox(TBox b, Vector3 p, float m = 0f)
    {
        var l = Quaternion.Inverse(FieldLayout.Ry(b.yaw)) * Flat(p - b.c);
        return Mathf.Abs(l.x) < b.s.x * .5f + m && Mathf.Abs(l.z) < b.s.y * .5f + m;
    }
    float Depth(TBox b, Vector3 p)
    {
        var l = Quaternion.Inverse(FieldLayout.Ry(b.yaw)) * Flat(p - b.c);
        return Mathf.Min(b.s.x * .5f - Mathf.Abs(l.x), b.s.y * .5f - Mathf.Abs(l.z));
    }
    bool Clear(Vector3 p, float m) { foreach (var b in truth.Values) if (b.present && !b.isArea && InBox(b, p, m)) return false; return true; }
    bool InArea(Vector3 p, float m = 0f) { var a = truth["活动范围"]; return InBox(a, p, -m); }

    Vector3 Corner(TBox b, Vector2 local) { var p = b.c + FieldLayout.Ry(b.yaw) * new Vector3(local.x * b.s.x * .5f, 0, local.y * b.s.y * .5f); p.y = 0f; return p; }
    Vector3 FeatTruth(FieldLayout.Feat f) => Corner(truth[f.item.name], f.local);

    // 真值几何画出来（挂在 rig 下 = 跟着现场走），给截图用
    GameObject truthRoot;
    void DrawTruth()
    {
        if (truthRoot) Destroy(truthRoot);
        truthRoot = new GameObject("FieldSimTruth"); truthRoot.transform.SetParent(fm.Rig, false);
        void Quad(string n, Vector3 c, Vector2 s, float yaw, float y, Color col)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "FieldSimTruth_" + n; Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(truthRoot.transform, false);
            var l = L(c); l.y = y; g.transform.localPosition = l; g.transform.localRotation = Quaternion.Euler(0, yaw - yaw0, 0);
            g.transform.localScale = new Vector3(s.x, 0.01f, s.y);
            var m = new Material(fm.lineMat); m.color = col; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
        foreach (var b in truth.Values)
        {
            if (!b.present) continue;
            if (b.isArea) Quad(b.name, b.c, b.s, b.yaw, -0.05f, new Color(0.12f, 0.28f, 0.16f));
            else Quad(b.name, b.c, b.s, b.yaw, -0.03f, b.isNew ? new Color(0.55f, 0.25f, 0.75f) : new Color(0.75f, 0.42f, 0.12f));
        }
        Quad("鸡窝", tBrood, new Vector2(.5f, .5f), 45f, -0.02f, new Color(0.85f, 0.75f, 0.1f));
        Quad("鸭", tDuck, new Vector2(.35f, .35f), 45f, -0.02f, new Color(0.2f, 0.6f, 0.95f));
        Quad("公鸡", tRooster, new Vector2(.35f, .35f), 45f, -0.02f, new Color(0.95f, 0.3f, 0.3f));
    }

    void Shot(string file)
    {
        var hud = GameObject.Find("FieldHUD"); bool hudOn = hud && hud.activeSelf; if (hud) hud.SetActive(false);
        var tip = GameObject.Find("FieldTip"); bool tipOn = tip && tip.activeSelf; if (tip) tip.SetActive(false);
        var go = new GameObject("FieldSimShotCam"); var cam = go.AddComponent<Camera>(); cam.enabled = false;
        cam.orthographic = true; cam.orthographicSize = 7.5f; cam.aspect = 1f;
        cam.transform.position = new Vector3(FieldMode.Origin.x + 0.6f, 40f, FieldMode.Origin.z + 0.4f); cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.13f, 0.13f, 0.14f); cam.nearClipPlane = 1f; cam.farClipPlane = 80f;
        var ud = go.AddComponent<UniversalAdditionalCameraData>(); ud.renderPostProcessing = false; ud.renderShadows = false;
        var rt = new RenderTexture(1050, 1050, 24, RenderTextureFormat.ARGB32); rt.antiAliasing = 4;
        cam.targetTexture = rt; cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        RenderTexture.active = prev; cam.targetTexture = null;
        File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
        Destroy(tex); rt.Release(); Destroy(rt); Destroy(go);
        if (hud) hud.SetActive(hudOn); if (tip) tip.SetActive(tipOn);
        Log("SHOT " + file);
    }

    // ================= 一个场景 =================
    IEnumerator RunScn(Scn s, Action<Res> done)
    {
        var r = new Res { s = s }; done(r);
        Log("===== S" + s.k + " " + s.note);
        if (s.k > 0) yield return Reload();
        FieldMode.DataDir = DataRoot + "/S" + s.k;
        if (Directory.Exists(FieldMode.DataDir)) Directory.Delete(FieldMode.DataDir, true);
        Directory.CreateDirectory(FieldMode.DataDir);
        P = new FieldMode.FieldPad { rot = Quaternion.identity };
        yaw0 = s.rigYaw; R0 = FieldLayout.Ry(yaw0); P0 = s.rigPos;

        fm.Enter(); yield return F(5);
        lay = fm.Layout;
        MakeTruth(s);
        var stand = new Vector3(FieldMode.Origin.x + 0.3f, 0, FieldMode.Origin.z - 3.0f);
        Head(stand, 0f);
        DrawTruth();
        foreach (var bb in BirdBrain.All) if (bb && bb.kind == BirdKind.Rooster) Log("ROOSTER renderers on=" + bb.GetComponentsInChildren<Renderer>().Count(x => x.enabled) + "/" + bb.GetComponentsInChildren<Renderer>().Length + " path=" + bb.transform.root.name);
        if (fm.state != FieldMode.St.Calib) { r.fails.Add("进入后不是校准状态：" + fm.state); yield break; }

        // ---- 校准 ----
        int n = s.calibN;
        while (true)
        {
            r.calibTries++;
            for (int i = 0; i < n; i++)
            {
                var f = lay.feats.First(x => x.calib == i);
                TipReal(FeatTruth(f)); yield return Tap(Btn.Trig);
            }
            if (n < FieldMode.PtWorld.Length) yield return Tap(Btn.A);
            yield return F(3);
            if (fm.state != FieldMode.St.Preview) { r.fails.Add("校准后没进预览：" + fm.state); yield break; }
            float mx = fm.lastResid.Length > 0 ? fm.lastResid.Max() : 0f;
            bool warn = fm.lastResid.Length > 2 && mx > 0.3f;
            Log("CALIB n=" + n + " maxResid=" + mx.ToString("0.000") + " widthDiff=" + fm.lastWidthDiff.ToString("0.000") + " warn=" + warn);
            if (warn && n > 2) { r.warned = true; r.ops += "4点校准残差 " + (mx * 100).ToString("0") + " cm→出警告→B 重来只点门槛两点；"; yield return Tap(Btn.B); n = 2; continue; }
            r.calibN = n; r.resid = mx; r.widthDiff = fm.lastWidthDiff;
            break;
        }
        yield return Tap(Btn.A);   // 确认
        yield return F(3);
        if (fm.state != FieldMode.St.Aligned) { r.fails.Add("确认后不是已对齐：" + fm.state); yield break; }
        var gateMidL = L(FieldMode.Origin);
        r.alignCm = Flat(fm.Rig.TransformPoint(gateMidL) - FieldMode.Origin).magnitude * 100f;
        r.alignDeg = Mathf.Abs(Mathf.DeltaAngle(fm.Rig.eulerAngles.y, yaw0));
        r.alignH = Mathf.Abs(fm.Rig.position.y - P0.y) * 100f;
        Log("ALIGN " + r.alignCm.ToString("0.0") + "cm " + r.alignDeg.ToString("0.00") + "deg h=" + r.alignH.ToString("0.0") + "cm");
        DrawTruth();

        // ---- 布置前：误差 + 鸡鸭测试 + 截图 ----
        r.pre = Errors();
        fm.ShowGuides(true);
        Shot("S" + s.k + "_布置前.png");
        r.bPre = new BirdRes(); yield return BirdTest(r.bPre, "布置前");
        Head(stand, 0f); yield return F(10);

        // ---- 现场布置 ----
        yield return Tap(Btn.A);
        if (fm.state != FieldMode.St.Layout) { r.fails.Add("A 没进现场布置：" + fm.state); yield break; }
        // 记点页：按清单顺序拨到每个未记的点并记下；step_w 先故意点错、拨回、左扳机清掉再重点
        bool wrongDone = false;
        for (int fi = 0; fi < lay.feats.Count; fi++)
        {
            var f = lay.feats[fi];
            if (f.has && f.calib >= 0) continue;
            int guard = 0;
            while (lay.cur != fi && guard++ < 40)
            {
                int fwd = (fi - lay.cur + lay.feats.Count) % lay.feats.Count;
                yield return Flick(fwd <= lay.feats.Count / 2 ? 1f : -1f);
            }
            if (lay.cur != fi) { r.fails.Add("拨不到点 " + f.id); continue; }
            if (f.id == "step_w" && !wrongDone)
            {
                wrongDone = true;
                TipReal(FeatTruth(f) + new Vector3(0.6f, 0, 0.4f)); yield return Tap(Btn.Trig);
                if (!f.has) r.fails.Add("记点失败 " + f.id);
                yield return Flick(-1f);
                if (lay.cur != fi) r.fails.Add("拨回失败 cur=" + lay.cur);
                yield return Tap(Btn.LTrig);
                if (f.has) r.fails.Add("左扳机没清掉 " + f.id);
                r.ops += "点错 step_w→左摇杆拨回→左扳机清掉→重点；";
            }
            TipReal(FeatTruth(f)); yield return Tap(Btn.Trig);
            if (!f.has) r.fails.Add("没记上 " + f.id);
        }
        Log("POINTS done has=" + lay.feats.Count(x => x.has) + "/" + lay.feats.Count);

        yield return Tap(Btn.X);   // 调物页
        if (lay.page != FieldLayout.Page.Items) r.fails.Add("X 没切到调物页");

        if (!s.zero)
        {
            // 鸡窝 / 鸭 / 公鸡：选中→握把抓住→挪到真位置
            yield return GrabTo(r, "鸡窝（母鸡+小鸡）", tBrood, 0f);
            yield return GrabTo(r, "鸭原位", tDuck, 0f);
            yield return GrabTo(r, "公鸡原位", tRooster, 0f);
            // 长木板：抓着挪+转
            var pl = truth.TryGetValue("长木板", out var tp) ? tp : null;
            if (pl != null) { var it = Item("长木板"); yield return GrabTo(r, "长木板", pl.c, Mathf.DeltaAngle(RealYaw(it.yaw), pl.yaw)); }
            // 现场没有的家具：停用
            foreach (var nm in new[] { "S2_席桌_八仙桌", "竹匾铁架" })
            {
                var it = Item(nm); if (it == null) continue;
                yield return Select(r, nm, it.c);
                yield return Tap(Btn.LClick);
                if (it.en) r.fails.Add("停用失败 " + nm);
            }
            // 新加展板：右摇杆按下新加 → 右摇杆改宽（测试）→ 左扳机两个对角定盒
            var tb = truth["展板"];
            TipReal(tb.c); yield return Tap(Btn.RClick);
            var added = lay.sel;
            if (added == null || !added.added) r.fails.Add("新加禁入盒失败");
            else
            {
                tb.name = added.name; truth.Remove("展板"); truth[added.name] = tb;
                float w0 = added.s.x; P.rs = new Vector2(1f, 0f); yield return F(60); P.rs = Vector2.zero; yield return F(3);
                Log("RS width " + w0.ToString("0.000") + "→" + added.s.x.ToString("0.000"));
                if (added.s.x - w0 < 0.2f) r.fails.Add("右摇杆改宽无效");
                TipReal(Corner(tb, new Vector2(-1, -1))); yield return Tap(Btn.LTrig);
                TipReal(Corner(tb, new Vector2(1, 1))); yield return Tap(Btn.LTrig);
            }
            // 活动范围：选中（贴边点，可能要连按换候选）→ 左扳机点真实范围的两个对角
            {
                var it = Item("活动范围"); var ta = truth["活动范围"];
                var edge = it.c + FieldLayout.Ry(it.yaw) * new Vector3(it.s.x * .5f, 0, it.s.y * .25f);
                yield return Select(r, "活动范围", edge);
                TipReal(Corner(ta, new Vector2(-1, -1))); yield return Tap(Btn.LTrig);
                TipReal(Corner(ta, new Vector2(1, 1))); yield return Tap(Btn.LTrig);
            }
        }

        // 误操作 → B 撤销：把屏风抓走 1 m，再撤销，核对完全还原
        {
            var it = Item("S2_屏风_四扇");
            if (it != null)
            {
                var before = Snap();
                yield return Select(r, it.name, it.c);
                TipVirt(it.c); Set(Btn.Grip, true); yield return F(3);
                var t0 = P.tip; for (int i = 1; i <= 30; i++) { P.tip = t0 + new Vector3(1f, 0, 0.3f) * (i / 30f); yield return null; }
                Set(Btn.Grip, false); yield return F(3);
                bool moved = Diff(before, Snap()) > 0.5f;
                yield return Tap(Btn.B);
                float d = Diff(before, Snap());
                r.undoOk = (moved ? "误抓屏风挪开 " : "（屏风没挪动）") + "→B 撤销后最大差 " + (d * 100).ToString("0.000") + " cm";
                if (!moved || d > 1e-4f) r.fails.Add("撤销不完全 " + d);
            }
        }
        // 长按 Y 2 秒恢复线稿默认 → B 撤销，核对完全回到恢复前
        {
            var before = Snap();
            yield return Hold(Btn.Y, 2.3f);
            bool isDef = lay.items.All(i => (i.added && !i.alive) || (!i.added && Flat(i.c - i.c0).magnitude < 1e-4f && i.en == i.en0));
            if (fm.state != FieldMode.St.Layout) r.fails.Add("长按 Y 后退出了布置");
            yield return Tap(Btn.B);
            float d = Diff(before, Snap());
            r.restoreOk = "长按 Y 恢复线稿默认（" + (isDef ? "全部回默认" : "未全部回默认") + "）→B 撤销后最大差 " + (d * 100).ToString("0.000") + " cm";
            if (!isDef || d > 1e-4f) r.fails.Add("恢复默认/撤销不对 " + d);
        }

        yield return Tap(Btn.A);   // 保存
        if (!File.Exists(FieldLayout.FilePath)) r.fails.Add("A 保存后没有 field_layout.json");
        yield return Tap(Btn.Y);   // 短按退出
        yield return F(3);
        if (fm.state != FieldMode.St.Aligned) r.fails.Add("Y 短按后不是已对齐：" + fm.state);
        r.post = Errors();
        var saved = lay.ToJ(); var rigPos = fm.Rig.position; var rigYaw = fm.Rig.eulerAngles.y;
        int nItems = saved.items.Count;

        // ---- 退出 → 重载场景 → 再进实地模式（应自动对齐 + 自动套用）----
        fm.Exit(); yield return F(5);
        yield return Reload();
        fm.Enter(); yield return F(5);
        lay = fm.Layout;
        if (fm.state != FieldMode.St.Aligned) r.fails.Add("重载后没自动对齐：" + fm.state);
        Head(stand, 0f);
        r.reloadRig = (fm.Rig.position - rigPos).magnitude * 100f + Mathf.Abs(Mathf.DeltaAngle(fm.Rig.eulerAngles.y, rigYaw));
        var again = lay.ToJ();
        float md = 0f; int miss = 0;
        foreach (var a in saved.items)
        {
            var b = again.items.FirstOrDefault(x => x.id == a.id);
            if (b == null) { miss++; continue; }
            md = Mathf.Max(md, (a.center - b.center).magnitude, (a.size - b.size).magnitude, Mathf.Abs(Mathf.DeltaAngle(a.yaw, b.yaw)) * Mathf.Deg2Rad);
            if (a.enabled != b.enabled) miss++;
        }
        // 场景里实际的碰撞盒/窝也核一遍（不只是内存里的值）
        foreach (var it in lay.items)
        {
            if (!it.alive || !it.t) continue;
            if (it.IsBox) { var c = it.t.TransformPoint(it.bc.center); md = Mathf.Max(md, Flat(c - it.c).magnitude); if (it.kind == FieldLayout.Kind.Box && it.bc.enabled != it.en) miss++; }
            else if (it.kind == FieldLayout.Kind.Rooster) md = Mathf.Max(md, Flat(it.bird.Home - it.c).magnitude);
            else if (it.kind != FieldLayout.Kind.Prop) md = Mathf.Max(md, Flat(it.t.position - it.c).magnitude);
        }
        r.reloadDiff = md * 100f; r.reloadMiss = miss + Math.Abs(again.items.Count - nItems);
        Log("RELOAD diff=" + r.reloadDiff.ToString("0.000") + "cm miss=" + r.reloadMiss + " rig=" + r.reloadRig.ToString("0.000"));
        DrawTruth(); fm.ShowGuides(true);
        yield return F(30);
        Shot("S" + s.k + "_布置后.png");
        r.bPost = new BirdRes(); yield return BirdTest(r.bPost, "布置后");
        Shot("S" + s.k + "_布置后_鸡鸭测试结束.png");
        File.Copy(FieldLayout.FilePath, Path.Combine(outDir, "S" + s.k + "_field_layout.json"), true);
        fm.Exit(); yield return F(3);
    }

    FieldLayout.Item Item(string name) => lay.items.FirstOrDefault(i => i.alive && i.name == name);

    IEnumerator Select(Res r, string name, Vector3 virt)
    {
        TipVirt(virt);
        for (int k = 0; k < 7; k++)
        {
            yield return Tap(Btn.Trig);
            if (lay.sel != null && lay.sel.name == name) { if (k > 0) r.ops += "选「" + name + "」连按 " + (k + 1) + " 次；"; yield break; }
        }
        r.fails.Add("选不中 " + name + "（最后选中 " + (lay.sel?.name ?? "无") + "）");
    }

    IEnumerator GrabTo(Res r, string name, Vector3 realTarget, float dYaw)
    {
        var it = Item(name); if (it == null) { r.fails.Add("没有物件 " + name); yield break; }
        yield return Select(r, name, it.c);
        if (lay.sel != it) yield break;
        TipVirt(it.c); var t0 = P.tip; var t1 = L(new Vector3(realTarget.x, 0, realTarget.z)) + Noise(); t1.y = t0.y;
        Set(Btn.Grip, true); yield return F(3);
        for (int i = 1; i <= 40; i++) { float u = i / 40f; P.tip = Vector3.Lerp(t0, t1, u); P.rot = Quaternion.Euler(0, dYaw * u, 0); yield return null; }
        yield return F(2);
        Set(Btn.Grip, false); yield return F(3);
        P.rot = Quaternion.identity;
    }

    // 快照（核对撤销用）
    class SnapI { public Vector3 c; public Vector2 s; public float yaw; public bool en, alive; }
    List<SnapI> Snap() => lay.items.Select(i => new SnapI { c = i.c, s = i.s, yaw = i.yaw, en = i.en, alive = i.alive }).ToList();
    float Diff(List<SnapI> a, List<SnapI> b)
    {
        float d = 0f;
        for (int i = 0; i < Mathf.Max(a.Count, b.Count); i++)
        {
            if (i >= a.Count) { if (b[i].alive) d = Mathf.Max(d, 99f); continue; }
            if (i >= b.Count) { if (a[i].alive) d = Mathf.Max(d, 99f); continue; }
            if (a[i].alive != b[i].alive || a[i].en != b[i].en) d = Mathf.Max(d, 99f);
            d = Mathf.Max(d, (a[i].c - b[i].c).magnitude, (a[i].s - b[i].s).magnitude, Mathf.Abs(Mathf.DeltaAngle(a[i].yaw, b[i].yaw)) * Mathf.Deg2Rad);
        }
        return d;
    }

    // 各物件（虚拟摆位换到现场坐标）与真值比
    List<ItemErr> Errors()
    {
        var l = new List<ItemErr>();
        foreach (var it in lay.items)
        {
            if (!it.alive || it.kind == FieldLayout.Kind.Prop) continue;
            var e = new ItemErr { name = it.name, kind = it.kind.ToString() };
            var rc = Real(it.c);
            if (it.IsBox)
            {
                if (!truth.TryGetValue(it.name, out var tb)) continue;
                if (!tb.present) { e.note = "现场没有"; e.enOk = !it.en; e.dc = float.NaN; l.Add(e); continue; }
                e.dc = Flat(rc - tb.c).magnitude * 100f; e.dc0 = Flat(tb.c - it.c0).magnitude * 100f;
                e.dyaw = Mathf.Abs(Mathf.DeltaAngle(RealYaw(it.yaw), tb.yaw));
                e.ds = Mathf.Max(Mathf.Abs(it.s.x - tb.s.x), Mathf.Abs(it.s.y - tb.s.y)) * 100f;
                if (it.kind == FieldLayout.Kind.Box) e.enOk = it.en;
                if (tb.isNew) e.note = "现场新增";
            }
            else
            {
                var t = it.kind == FieldLayout.Kind.Brood ? tBrood : it.kind == FieldLayout.Kind.Duck ? tDuck : tRooster;
                e.dc = Flat(rc - t).magnitude * 100f; e.dc0 = Flat(t - it.c0).magnitude * 100f;
            }
            l.Add(e);
        }
        // 现场有、场景里还没有的（新增展板没加时）
        foreach (var tb in truth.Values) if (tb.isNew && Item(tb.name) == null) l.Add(new ItemErr { name = tb.name, kind = "Box", note = "现场新增（未加）", dc = float.NaN, enOk = false });
        return l;
    }

    // 鸡鸭测试：访客（佩戴者）从门外 2.5 m 走进门洞到门内 3 m，再绕开走远，然后等 40 s；逐帧查鸟是否进了真实障碍 / 出了真实活动范围
    IEnumerator BirdTest(BirdRes br, string tag)
    {
        var birds = BirdBrain.All.Where(b => b && (b.area == sp.area || b.transform.IsChildOf(sp.transform) || b.kind == BirdKind.Rooster)).ToList();
        br.nBirds = birds.Count;
        var o = FieldMode.Origin;
        var wps = new[] { new Vector3(o.x, 0, o.z - 2.5f), new Vector3(o.x, 0, o.z + 3f), new Vector3(o.x - 2.2f, 0, o.z + 3.7f), new Vector3(o.x - 2.2f, 0, o.z + 7.5f) };
        var inside = new Dictionary<BirdBrain, bool>(); var outside = new Dictionary<BirdBrain, bool>();
        foreach (var b in birds) { inside[b] = false; outside[b] = false; }
        var hit = new Dictionary<string, int>();
        void Check()
        {
            br.frames++;
            foreach (var b in birds)
            {
                if (!b) continue;
                var p = Real(b.transform.position);
                bool inBox = false;
                foreach (var tb in truth.Values)
                {
                    if (!tb.present || tb.isArea || !InBox(tb, p)) continue;
                    inBox = true; br.maxDepth = Mathf.Max(br.maxDepth, Depth(tb, p));
                    if (!inside[b]) { var k = b.name + "→" + tb.name; hit[k] = hit.TryGetValue(k, out var c) ? c + 1 : 1; }
                }
                if (inBox) br.violFrames++;
                if (inBox && !inside[b]) br.viol++;
                inside[b] = inBox;
                bool outA = !InArea(p);
                if (outA && !outside[b]) br.outEv++;
                outside[b] = outA;
            }
        }
        Head(wps[0], 0f); yield return F(30);
        for (int i = 1; i < wps.Length; i++)
        {
            var a = wps[i - 1]; var bp = wps[i]; float len = Flat(bp - a).magnitude; int nf = Mathf.CeilToInt(len / 1.0f * 60f);
            var dir = Flat(bp - a).normalized; float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            for (int f = 1; f <= nf; f++) { Head(Vector3.Lerp(a, bp, f / (float)nf), yaw); Check(); yield return null; }
        }
        for (int f = 0; f < 40 * 60; f++) { Check(); yield return null; }
        // 归队：母鸡/鸭/公鸡离原位 ≤ 1.2 m，小鸡离母鸡 ≤ 1.0 m
        var hen = birds.FirstOrDefault(b => b.kind == BirdKind.Hen);
        foreach (var b in birds)
        {
            bool ok = b.kind == BirdKind.Chick ? (hen && Flat(b.transform.position - hen.transform.position).magnitude <= 1.0f) : Flat(b.transform.position - b.Home).magnitude <= 1.2f;
            if (ok) br.back++;
        }
        br.birds = birds.Count;
        if (hen) br.nestErr = Flat(Real(hen.Home) - tBrood).magnitude * 100f;
        br.detail = string.Join("，", hit.OrderByDescending(x => x.Value).Take(6).Select(x => x.Key + "×" + x.Value));
        Log("BIRDS " + tag + " n=" + br.birds + " viol=" + br.viol + " violFrames=" + br.violFrames + " depth=" + br.maxDepth.ToString("0.00") + " out=" + br.outEv + " back=" + br.back + "/" + br.birds + " nestErr=" + br.nestErr.ToString("0") + " " + br.detail);
    }

    // ================= 输出 =================
    static string N(float v, string f = "0.0") => float.IsNaN(v) ? "—" : v.ToString(f);
    void WriteResults()
    {
        var sb = new StringBuilder(); var csv = new StringBuilder();
        sb.AppendLine("# 现场定位模拟结果（假现场）");
        sb.AppendLine();
        sb.AppendLine("生成：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "，Unity " + Application.unityVersion + "，编辑器 PlayMode，固定步长 1/60 s；取点噪声 1–2 cm。");
        sb.AppendLine();
        sb.AppendLine("| 场景 | 说明 | 校准点数 | 最大残差 cm | 门宽差 cm | 对齐误差 cm | 朝向误差 ° | 物件误差 布置前 最大/平均 cm | 布置后 最大/平均 cm | 布置后 朝向最大 ° | 尺寸最大 cm | 重载差 cm | 违规 前→后 | 越界 前→后 | 归队 前→后 | 窝位误差 前→后 cm | 报错 | 流程问题 |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        csv.AppendLine("scene,calibN,warned,maxResidCm,widthDiffCm,alignCm,alignDeg,preMaxCm,preMeanCm,postMaxCm,postMeanCm,postYawMax,postSizeMax,reloadDiffCm,reloadMiss,violPre,violPost,violFramesPre,violFramesPost,outPre,outPost,backPre,backPost,birds,nestPreCm,nestPostCm,errors,fails");
        foreach (var r in results)
        {
            var pre = r.pre.Where(e => !float.IsNaN(e.dc)).ToList(); var post = r.post.Where(e => !float.IsNaN(e.dc)).ToList();
            float pm = pre.Count > 0 ? pre.Max(e => e.dc) : 0, pa = pre.Count > 0 ? pre.Average(e => e.dc) : 0;
            float qm = post.Count > 0 ? post.Max(e => e.dc) : 0, qa = post.Count > 0 ? post.Average(e => e.dc) : 0;
            float qy = post.Count > 0 ? post.Max(e => e.dyaw) : 0, qs = post.Count > 0 ? post.Max(e => e.ds) : 0;
            var bp = r.bPre ?? new BirdRes(); var bq = r.bPost ?? new BirdRes();
            sb.AppendLine("| S" + r.s.k + " | " + r.s.note + " | " + r.calibN + (r.warned ? "（4点出警告后改2点）" : "") + " | " + N(r.resid * 100) + " | " + (r.widthDiff * 100).ToString("+0.0;-0.0;0") + " | " + N(r.alignCm) + " | " + N(r.alignDeg, "0.00") +
                " | " + N(pm) + " / " + N(pa) + " | " + N(qm) + " / " + N(qa) + " | " + N(qy) + " | " + N(qs) + " | " + N(r.reloadDiff, "0.000") + (r.reloadMiss > 0 ? "（缺 " + r.reloadMiss + "）" : "") +
                " | " + bp.viol + "→" + bq.viol + " | " + bp.outEv + "→" + bq.outEv + " | " + bp.back + "/" + bp.birds + "→" + bq.back + "/" + bq.birds + " | " + N(bp.nestErr, "0") + "→" + N(bq.nestErr, "0") + " | " + r.errors + " | " + (r.fails.Count == 0 ? "无" : string.Join("；", r.fails)) + " |");
            csv.AppendLine(string.Join(",", "S" + r.s.k, r.calibN, r.warned, N(r.resid * 100), N(r.widthDiff * 100), N(r.alignCm), N(r.alignDeg, "0.00"), N(pm), N(pa), N(qm), N(qa), N(qy), N(qs), N(r.reloadDiff, "0.000"), r.reloadMiss,
                bp.viol, bq.viol, bp.violFrames, bq.violFrames, bp.outEv, bq.outEv, bp.back, bq.back, bq.birds, N(bp.nestErr, "0"), N(bq.nestErr, "0"), r.errors, "\"" + string.Join("；", r.fails) + "\""));
        }
        sb.AppendLine();
        sb.AppendLine("口径：物件误差 = 虚拟禁入盒/窝/原位换到现场坐标后与真值中心的水平距离（不含仅装饰的道具）；对齐误差 = 门槛外沿中点处的水平偏差；违规 = 鸟进入真实障碍盒的次数（每只鸟每次进入算 1）；越界 = 鸟走出真实活动范围的次数；归队 = 测试结束时母鸡/鸭/公鸡离原位 ≤1.2 m、小鸡离母鸡 ≤1.0 m 的只数；窝位误差 = 母鸡原位与真实鸡窝的距离。");
        foreach (var r in results)
        {
            sb.AppendLine();
            sb.AppendLine("## S" + r.s.k + " 逐项");
            sb.AppendLine();
            if (!string.IsNullOrEmpty(r.ops)) sb.AppendLine("- 操作：" + r.ops);
            sb.AppendLine("- 撤销：" + r.undoOk);
            sb.AppendLine("- " + r.restoreOk);
            sb.AppendLine("- 重载：场景/存档最大差 " + N(r.reloadDiff, "0.000") + " cm，rig 位姿差 " + N(r.reloadRig, "0.000") + "（cm+°），缺项 " + r.reloadMiss);
            if (r.bPre != null) sb.AppendLine("- 布置前鸡鸭：进入真实障碍 " + r.bPre.viol + " 次（" + r.bPre.violFrames + " 鸟·帧，最深 " + N(r.bPre.maxDepth * 100, "0") + " cm），出范围 " + r.bPre.outEv + " 次；" + r.bPre.detail);
            if (r.bPost != null) sb.AppendLine("- 布置后鸡鸭：进入真实障碍 " + r.bPost.viol + " 次（" + r.bPost.violFrames + " 鸟·帧，最深 " + N(r.bPost.maxDepth * 100, "0") + " cm），出范围 " + r.bPost.outEv + " 次；" + r.bPost.detail);
            sb.AppendLine();
            sb.AppendLine("| 物件 | 类型 | 线稿与真值差 cm | 布置前误差 cm | 布置后误差 cm | 布置后朝向差 ° | 布置后尺寸差 cm | 备注 |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var e in r.post)
            {
                var p0 = r.pre.FirstOrDefault(x => x.name == e.name);
                sb.AppendLine("| " + e.name + " | " + e.kind + " | " + N(e.dc0) + " | " + (p0 != null ? N(p0.dc) : "—") + " | " + N(e.dc) + " | " + N(e.dyaw) + " | " + N(e.ds) + " | " + (e.note ?? "") + (e.enOk ? "" : "【启用状态不对】") + " |");
            }
        }
        if (errMsgs.Count > 0) { sb.AppendLine(); sb.AppendLine("## 报错"); foreach (var m in errMsgs) sb.AppendLine("- " + m); }
        File.WriteAllText(Path.Combine(outDir, "模拟结果.md"), sb.ToString(), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(outDir, "模拟结果.csv"), csv.ToString(), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(outDir, "模拟过程.log"), log.ToString(), new UTF8Encoding(true));
    }
}
#endif
