// 实地模式（去邓世昌馆现场用）：开视频透视，只显示鸡鸭和道具；线稿/建筑/家具/人物都不渲染，
// 家具碰撞盒、禁入区照样给鸡鸭用（看不见）。访客 = 佩戴者本人（BirdGuests 自动读头和手柄）。
// 进入：从「实地」入口启动（activity-alias FieldEntry / intent extra dscmode=field），或两手握把同时按住 2 秒（再按 2 秒回线稿模式）。
// 校准：右手柄前端的小球依次对准真实正门的特征点按扳机（门槛两端必点，后面可选，按 A 结束）
//       → 按最小二乘算朝向+平移+高度 → 预览线框（禁入区/活动范围）→ 摇杆微调 → A 确认，存空间锚点（下次开机自动对齐）。
// 现场布置（对齐后按 A）：记真实特征点、挪禁入盒/窝/原位/活动范围，存 field_layout.json，下次进实地模式自动套用（见 FieldLayout）。
// 编辑器里没有头显：鼠标指地面 = 小球，左键 = 扳机，右键 = 握把（按住时滚轮转向），Enter = A，Backspace = B，X / Y，
//   Z = 左扳机，Tab / Shift+Tab = 左摇杆左右拨，方向键 = 右摇杆，L / K = 左 / 右摇杆按下，WASD 走、Q/E 转身。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Dsc.Birds;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

public class FieldMode : MonoBehaviour
{
    public Material lineMat, textMat;
    [Tooltip("校准点的虚拟坐标（导入现场布置时写回；空 = 用 PtWorld）")] public Vector3[] calibPts = new Vector3[0];
    [Tooltip("手柄姿态原点 → 取点小球（手柄本地，米）")] public Vector3 tipOffset = new Vector3(0f, -0.02f, 0.06f);

    // ===== 校准特征点（Unity 世界坐标，来源：GateMerge.Survey 量的线稿模型；见《虚实场景落地》）=====
    // 站在门外（街面）面向正门：左 = 西（-x），右 = 东（+x）
    public static string[] PtName = { "门槛西端 外沿与地面交角", "门槛东端 外沿与地面交角", "西檐柱 柱脚北侧（朝门）中点", "东檐柱 柱脚北侧（朝门）中点" };
    public static Vector3[] PtWorld = { new Vector3(-13.25f, 0f, -15.2f), new Vector3(-11.25f, 0f, -15.2f), new Vector3(-15.0f, 0f, -17.8f), new Vector3(-9.6f, 0f, -17.8f) };
    public static Vector3 Origin = new Vector3(-12.25f, 0f, -15.2f);   // 正门锚点：门槛外沿中点（地面高）
    public const int MinPts = 2;

    public enum St { Off, Load, Calib, Preview, Aligned, Layout }
    public static FieldMode I;
    public St state = St.Off;
    public static bool Active => I && I.state != St.Off;

    TempleVR tv; Camera cam; Transform rig;
    readonly List<KeyValuePair<Renderer, bool>> hidden = new List<KeyValuePair<Renderer, bool>>();
    CameraClearFlags oldClear; Color oldBg; bool oldPost, oldFog;
    readonly List<Vector3> pts = new List<Vector3>();
    readonly List<GameObject> ptBalls = new List<GameObject>();
    GameObject hud, tipBall, guides; TextMesh text; static Font font;
    ulong anchor; bool hasAnchor; Vector3 aWorldPos; Quaternion aWorldRot = Quaternion.identity;
    float anchorT, fpsT, hudHideT, gripT; int frames;
    [NonSerialized] public bool testHead; [NonSerialized] public Vector3 testHeadPos; [NonSerialized] public float testHeadYaw;
    // 头在跟踪空间（rig 本地）的模拟位姿：编辑器键鼠模拟 / FieldSimRunner 用
    [NonSerialized] public bool simHead; [NonSerialized] public Vector3 simHeadPos; [NonSerialized] public float simHeadYaw, simHeadPitch;
    [NonSerialized] public float[] lastResid = new float[0]; [NonSerialized] public float lastWidthDiff;
    public bool HasAnchor => hasAnchor;
    public Transform Rig => rig;
    public Camera Cam => cam;
    public FieldLayout Layout => lay;
    public int PtCount => pts.Count;
    FieldLayout lay;

    // ---------------- 输入（真手柄 / 编辑器键鼠 / 模拟器统一成一份）----------------
    public struct FieldPad
    {
        public bool tipOk; public Vector3 tip; public Quaternion rot;   // 右手柄取点小球、朝向（跟踪空间 = rig 本地）
        public bool trig, a, b, grip, x, y, lTrig, lGrip, lClick, rClick;
        public Vector2 ls, rs;
    }
    public static Func<FieldPad> SimPad;          // 不为空 = 用模拟输入（FieldSimRunner）
    [NonSerialized] public FieldPad pad, prev;
    float kbYaw;

    // 存档目录（默认 persistentDataPath；模拟时改到临时目录）
    public static string DataDir;
    public static string Dir => string.IsNullOrEmpty(DataDir) ? Application.persistentDataPath : DataDir;
    static string CalibPath => Path.Combine(Dir, "field_calib.json");
    [Serializable] public class CalibData { public string uuid; public Vector3 wpos; public Quaternion wrot; public string time; public float widthDiff; public float[] resid; public int n; public Vector3 rigPos; public float rigYaw; }
    public static CalibData ReadCalib() { try { if (File.Exists(CalibPath)) return JsonUtility.FromJson<CalibData>(File.ReadAllText(CalibPath)); } catch (Exception) { } return null; }
    [NonSerialized] public string calibTime = "";

    // 校准点 i 的虚拟坐标：现场布置里实测过的 > 场景里写回的 calibPts > 线稿 PtWorld
    public Vector3 Target(int i)
    {
        if (lay != null && lay.CalibMeasured(i, out var m)) return m;
        if (calibPts != null && calibPts.Length == PtWorld.Length) return calibPts[i];
        return PtWorld[i];
    }

    void Awake() { I = this; }

    IEnumerator Start()
    {
        yield return null;
        tv = FindObjectOfType<TempleVR>(); if (tv) { rig = tv.transform; cam = tv.view; }
        if (!tv) { Debug.Log("DSC_FIELD no TempleVR"); yield break; }
        if (DscLaunch.Mode == "field") Enter();
    }

    void OnApplicationFocus(bool f)
    {
        if (!f || !tv) return;
        DscLaunch.Load(true);
        if (DscLaunch.Mode == "field" && !Active) Enter();
    }

    // ---------------- 进出 ----------------
    static bool Keep(Transform t)
    {
        for (var p = t; p; p = p.parent) { var n = p.name; if (n == "正门鸡鸭群" || n == "线稿祠堂道具" || n == "公鸡" || n.StartsWith("互动狗") || n.StartsWith("Field")) return true; }
        return false;
    }

    public void Enter()
    {
        if (state != St.Off || !tv) return;
        tv.enabled = false; tv.fixedView = false;
        hidden.Clear();
        foreach (var r in FindObjectsOfType<Renderer>(true)) { if (Keep(r.transform)) continue; hidden.Add(new KeyValuePair<Renderer, bool>(r, r.enabled)); r.enabled = false; }
        oldClear = cam.clearFlags; oldBg = cam.backgroundColor;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
        var ud = cam.GetComponent<UniversalAdditionalCameraData>(); if (ud) { oldPost = ud.renderPostProcessing; ud.renderPostProcessing = false; }
        oldFog = RenderSettings.fog; RenderSettings.fog = false;
        try { PXR_Manager.EnableVideoSeeThrough = true; } catch (Exception e) { Debug.Log("DSC_FIELD vst err " + e.Message); }
        SetFloor();
        rig.rotation = Quaternion.identity; rig.position = Vector3.zero;
        if (Application.isEditor && SimPad == null && !testHead && !Dev(XRNode.Head).isValid)
        { simHead = true; simHeadPos = rig.InverseTransformPoint(cam.transform.position); simHeadPos.y = 1.6f; simHeadYaw = cam.transform.eulerAngles.y; simHeadPitch = 35f; }
        if (lay == null) lay = new FieldLayout(this);
        lay.Scan(); lay.LoadAndApply();
        BuildUi();
        state = St.Load;
        Debug.Log("DSC_FIELD ENTER hidden=" + hidden.Count + " vst=" + PXR_Manager.EnableVideoSeeThrough);
        LoadAnchor();
    }

    public void Exit()
    {
        if (state == St.Off) return;
        if (state == St.Layout) lay.End(true);
        if (lay != null) lay.RestoreScene();
        foreach (var kv in hidden) if (kv.Key) kv.Key.enabled = kv.Value;
        hidden.Clear();
        cam.clearFlags = oldClear; cam.backgroundColor = oldBg;
        var ud = cam.GetComponent<UniversalAdditionalCameraData>(); if (ud) ud.renderPostProcessing = oldPost;
        RenderSettings.fog = oldFog;
        try { PXR_Manager.EnableVideoSeeThrough = false; } catch (Exception) { }
        foreach (var b in ptBalls) if (b) Destroy(b); ptBalls.Clear(); pts.Clear();
        if (hud) Destroy(hud); if (tipBall) Destroy(tipBall); if (guides) Destroy(guides);
        state = St.Off; testHead = false; simHead = false;
        tv.enabled = true; tv.Go(tv.Cur);
        Debug.Log("DSC_FIELD EXIT");
    }

    void SetFloor()
    {
        var subs = new List<XRInputSubsystem>(); SubsystemManager.GetInstances(subs);
        bool ok = false; foreach (var s in subs) ok |= s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        Debug.Log("DSC_FIELD floor=" + ok);
    }

    // ---------------- 界面 ----------------
    void BuildUi()
    {
        if (!font)
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans CJK SC", "Noto Sans SC", "NotoSansCJK", "Source Han Sans CN", "Droid Sans Fallback", "Microsoft YaHei", "sans-serif" }, 48);
            var names = Font.GetOSInstalledFontNames();
            Debug.Log("DSC_FIELD fonts n=" + names.Length + " cjk=" + Array.FindAll(names, n => n.Contains("CJK") || n.Contains("Fallback") || n.Contains("SC")).Length + " : " + string.Join("|", Array.FindAll(names, n => n.Contains("CJK") || n.Contains("Fallback"))));
        }
        hud = new GameObject("FieldHUD");
        text = hud.AddComponent<TextMesh>(); text.font = font; text.fontSize = 48; text.characterSize = 0.011f;
        text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.color = new Color(1f, 0.95f, 0.6f);
        var mr = hud.GetComponent<MeshRenderer>(); mr.sharedMaterial = new Material(textMat) { mainTexture = font.material.mainTexture };
        Font.textureRebuilt += f => { if (f == font && mr) mr.sharedMaterial.mainTexture = font.material.mainTexture; };
        tipBall = Ball("FieldTip", 0.012f, new Color(1f, 0.3f, 0.2f));
        guides = BuildGuides(); guides.SetActive(false);
    }

    GameObject Ball(string n, float r, Color c)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.name = n;
        var col = g.GetComponent<Collider>(); if (col) Destroy(col);
        g.transform.localScale = Vector3.one * r * 2f;
        var m = new Material(lineMat); m.color = c; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        g.GetComponent<MeshRenderer>().sharedMaterial = m; return g;
    }

    // 预览线框：禁入区（门槛/抱鼓石/柱/墙/家具）、鸟活动范围、特征点十字
    GameObject BuildGuides()
    {
        var v = new List<Vector3>(); var idx = new List<int>();
        void Seg(Vector3 a, Vector3 b) { idx.Add(v.Count); v.Add(a); idx.Add(v.Count); v.Add(b); }
        void BoxL(BoxCollider bc)
        {
            var t = bc.transform; var h = bc.size * .5f; var c = new Vector3[8];
            for (int i = 0; i < 8; i++) c[i] = t.TransformPoint(bc.center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z));
            int[,] e = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
            for (int i = 0; i < 12; i++) Seg(c[e[i, 0]], c[e[i, 1]]);
        }
        var sp = FindObjectOfType<BirdSpawnPoint>();
        if (sp) { foreach (var b in sp.AllNoGo()) if (b) BoxL(b); if (sp.area) BoxL(sp.area); }
        for (int i = 0; i < PtWorld.Length; i++) { var p = Target(i); Seg(p + Vector3.left * .1f, p + Vector3.right * .1f); Seg(p + Vector3.back * .1f, p + Vector3.forward * .1f); Seg(p, p + Vector3.up * .4f); }
        var go = new GameObject("FieldGuides");
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetIndices(idx, MeshTopology.Lines, 0);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = lineMat;
        return go;
    }

    public void RebuildGuides()
    {
        if (!guides) return;
        bool on = guides.activeSelf; Destroy(guides); guides = BuildGuides(); guides.SetActive(on);
    }
    public void ShowGuides(bool on) { if (guides) guides.SetActive(on); }
    public GameObject MakeBall(string n, float r, Color c) => Ball(n, r, c);

    public void Say(string s, float hideAfter = 0f) { msg = s; if (text) text.text = s; if (hud) hud.SetActive(true); hudHideT = hideAfter > 0 ? Time.time + hideAfter : 0f; Debug.Log("DSC_FIELD SAY " + s.Replace("\n", " / ")); }
    string msg = "";

    string Prompt(int i)
    {
        var s = "校准 第" + (i + 1) + "点（共需 " + MinPts + "~" + PtWorld.Length + " 点）\n把右手柄前端的红色小球对准\n【" + PtName[i] + "】\n按扳机记下";
        if (i >= MinPts) s += "\n按 A 结束取点（柱子和线稿差得多时只点门槛两点更准）";
        return s + "\nB 重来";
    }

    // ---------------- 主循环 ----------------
    static InputDevice Dev(XRNode n) => InputDevices.GetDeviceAtXRNode(n);
    static bool Btn(InputDevice d, InputFeatureUsage<bool> u) => d.isValid && d.TryGetFeatureValue(u, out var v) && v;
    static Vector2 Ax(InputDevice d) { if (d.isValid && d.TryGetFeatureValue(CommonUsages.primary2DAxis, out var v)) return v.magnitude < .2f ? Vector2.zero : v; return Vector2.zero; }

    void Update()
    {
        if (!tv) return;
        var ld = Dev(XRNode.LeftHand); var rd = Dev(XRNode.RightHand);
        if (Btn(ld, CommonUsages.gripButton) && Btn(rd, CommonUsages.gripButton))
        {
            gripT += Time.unscaledDeltaTime;
            if (gripT > 2f) { gripT = -1000f; if (Active) Exit(); else Enter(); }
        }
        else gripT = 0f;
        if (Application.isEditor && SimPad == null && Input.GetKeyDown(KeyCode.M)) { if (Active) Exit(); else Enter(); }
        if (!Active) return;

        Head();
        prev = pad; pad = ReadPad(ld, rd);
        bool Dn(bool now, bool was) => now && !was;
        if (tipBall) { tipBall.SetActive((state == St.Calib || state == St.Layout) && pad.tipOk); if (pad.tipOk) tipBall.transform.position = rig.TransformPoint(pad.tip); }
        switch (state)
        {
            case St.Calib:
                if (Dn(pad.trig, prev.trig) && pad.tipOk) Capture(pad.tip);
                if (Dn(pad.a, prev.a) && pts.Count >= MinPts) Solve();
                if (Dn(pad.b, prev.b)) StartCalib();
                break;
            case St.Preview:
                Adjust(pad.ls, pad.rs);
                if (Dn(pad.a, prev.a)) Confirm();
                if (Dn(pad.b, prev.b)) StartCalib();
                break;
            case St.Aligned:
                if (Dn(pad.y, prev.y)) { state = St.Preview; guides.SetActive(true); Say(PreviewText()); }
                if (Dn(pad.b, prev.b)) StartCalib();
                if (Dn(pad.x, prev.x)) guides.SetActive(!guides.activeSelf);
                if (Dn(pad.a, prev.a)) BeginLayout();
                TrackAnchor();
                break;
            case St.Layout:
                lay.Tick();
                TrackAnchor();
                break;
        }

        if (hud && hud.activeSelf)
        {
            if (hudHideT > 0f && Time.time > hudHideT) hud.SetActive(false);
            var f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up); if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
            var want = cam.transform.position + f * 1.3f - Vector3.up * 0.15f;
            hud.transform.position = Vector3.Lerp(hud.transform.position, want, Time.deltaTime * 3f);
            hud.transform.rotation = Quaternion.LookRotation(hud.transform.position - cam.transform.position);
        }
        frames++; fpsT += Time.unscaledDeltaTime;
        if (fpsT >= 2f)
        {
            var h = cam.transform.position;
            Debug.Log("DSC_FIELD_FPS " + state + " " + (frames / fpsT).ToString("0.0") + " head=(" + h.x.ToString("0.00") + "," + h.y.ToString("0.00") + "," + h.z.ToString("0.00") + ") yaw=" + cam.transform.eulerAngles.y.ToString("0") + " anchor=" + hasAnchor);
            frames = 0; fpsT = 0f;
        }
    }

    public void BeginLayout()
    {
        if (state != St.Aligned && state != St.Preview) return;
        guides.SetActive(false); state = St.Layout; lay.Begin();
    }

    // 布置结束（FieldLayout 调）：回到已对齐
    public void EndLayout()
    {
        if (state != St.Layout) return;
        state = St.Aligned; RebuildGuides(); guides.SetActive(false);
        Say("已对齐\nA 现场布置  Y 微调  B 重新校准  X 线框", 8f);
    }

    FieldPad ReadPad(InputDevice ld, InputDevice rd)
    {
        if (SimPad != null) return SimPad();
        var p = new FieldPad { rot = Quaternion.identity };
        if (rd.isValid || ld.isValid)
        {
            p.tipOk = TipLocal(rd, out p.tip, out p.rot);
            p.trig = Btn(rd, CommonUsages.triggerButton); p.a = Btn(rd, CommonUsages.primaryButton); p.b = Btn(rd, CommonUsages.secondaryButton);
            p.grip = Btn(rd, CommonUsages.gripButton); p.rClick = Btn(rd, CommonUsages.primary2DAxisClick); p.rs = Ax(rd);
            p.x = Btn(ld, CommonUsages.primaryButton); p.y = Btn(ld, CommonUsages.secondaryButton); p.lTrig = Btn(ld, CommonUsages.triggerButton);
            p.lGrip = Btn(ld, CommonUsages.gripButton); p.lClick = Btn(ld, CommonUsages.primary2DAxisClick); p.ls = Ax(ld);
            return p;
        }
        if (!Application.isEditor) return p;
        // 编辑器键鼠：鼠标射线打地面（跟踪空间地面 = rig 的 y=0）
        var ray = cam.ScreenPointToRay(Input.mousePosition);
        var pl = new Plane(rig.up, rig.position);
        if (pl.Raycast(ray, out var dist)) { p.tipOk = true; p.tip = rig.InverseTransformPoint(ray.GetPoint(dist)) + Vector3.up * 0.01f; }
        p.trig = Input.GetMouseButton(0); p.grip = Input.GetMouseButton(1);
        if (p.grip) kbYaw += Input.mouseScrollDelta.y * 5f;
        p.rot = Quaternion.Euler(0, kbYaw, 0);
        p.a = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter); p.b = Input.GetKey(KeyCode.Backspace);
        p.x = Input.GetKey(KeyCode.X); p.y = Input.GetKey(KeyCode.Y); p.lTrig = Input.GetKey(KeyCode.Z);
        p.lClick = Input.GetKey(KeyCode.L); p.rClick = Input.GetKey(KeyCode.K);
        bool sh = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (Input.GetKey(KeyCode.Tab)) p.ls.x = sh ? -1f : 1f;
        p.rs = new Vector2((Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f), (Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.DownArrow) ? 1f : 0f));
        if (simHead)
        {
            float dt = Time.deltaTime;
            var q = Quaternion.Euler(0, simHeadYaw, 0);
            var mv = new Vector3((Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f), 0f, (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));
            simHeadPos += q * mv * 1.2f * dt;
            simHeadYaw += ((Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f)) * 60f * dt;
        }
        return p;
    }

    void Head()
    {
        if (testHead) { cam.transform.position = testHeadPos; cam.transform.rotation = Quaternion.Euler(0, testHeadYaw, 0); return; }
        if (simHead) { cam.transform.localPosition = simHeadPos; cam.transform.localRotation = Quaternion.Euler(simHeadPitch, simHeadYaw, 0); return; }
        var hd = Dev(XRNode.Head);
        if (!hd.isValid) return;
        if (hd.TryGetFeatureValue(CommonUsages.devicePosition, out var p)) cam.transform.localPosition = p;
        if (hd.TryGetFeatureValue(CommonUsages.deviceRotation, out var r)) cam.transform.localRotation = r;
    }

    bool TipLocal(InputDevice d, out Vector3 p, out Quaternion rot)
    {
        p = default; rot = Quaternion.identity;
        if (!d.isValid || !d.TryGetFeatureValue(CommonUsages.devicePosition, out var pos) || !d.TryGetFeatureValue(CommonUsages.deviceRotation, out rot)) return false;
        p = pos + rot * tipOffset; return true;
    }

    // ---------------- 校准 ----------------
    public void StartCalib()
    {
        foreach (var g in ptBalls) if (g) Destroy(g); ptBalls.Clear(); pts.Clear();
        if (guides) guides.SetActive(false);
        state = St.Calib; Say(Prompt(0));
    }

    public void Capture(Vector3 trackingLocal)
    {
        if (state != St.Calib) return;
        pts.Add(trackingLocal);
        var g = Ball("FieldPt" + pts.Count, 0.015f, new Color(0.2f, 1f, 0.4f)); g.transform.SetParent(rig, false); g.transform.localPosition = trackingLocal; ptBalls.Add(g);
        Debug.Log("DSC_FIELD PT " + pts.Count + " " + PtName[pts.Count - 1] + " local=" + trackingLocal.ToString("F3"));
        if (pts.Count >= PtWorld.Length) Solve(); else Say(Prompt(pts.Count));
    }

    public void Solve()
    {
        int n = Mathf.Min(pts.Count, PtWorld.Length);
        var v = new List<Vector3>(); for (int i = 0; i < n; i++) v.Add(Target(i));
        lastResid = new float[n];
        if (!Fit(pts, v, out var pos, out var yaw, lastResid)) { Say("点数不够，至少 " + MinPts + " 点\nB 重来"); return; }
        rig.position = pos; rig.rotation = Quaternion.Euler(0, yaw, 0);
        lastWidthDiff = Vector3.Distance(Flat(pts[0]), Flat(pts[1])) - Vector3.Distance(Flat(Target(0)), Flat(Target(1)));
        state = St.Preview; guides.SetActive(true);
        Debug.Log("DSC_FIELD FIT n=" + n + " yaw=" + yaw.ToString("0.00") + " pos=" + pos.ToString("F3") + " resid=" + string.Join(",", Array.ConvertAll(lastResid, r => r.ToString("0.000"))) + " widthDiff=" + lastWidthDiff.ToString("0.000"));
        Say(PreviewText());
    }

    string PreviewText()
    {
        float mx = 0f; foreach (var r in lastResid) mx = Mathf.Max(mx, r);
        var warn = lastResid.Length > 2 && mx > 0.3f ? "【柱子和线稿差太多（" + (mx * 100f).ToString("0") + " cm），建议 B 重来、只点门槛两点】\n" : "";
        return warn + "对齐预览：青色线框应贴住真门槛/抱鼓石/柱子\n各点偏差最大 " + (mx * 100f).ToString("0") + " cm，门宽差 " + (lastWidthDiff * 100f).ToString("+0;-0;0") + " cm\n左摇杆 平移  右摇杆 左右=转向 上下=高度\nA 确认保存   B 重新点";
    }

    static Vector3 Flat(Vector3 a) { a.y = 0f; return a; }

    // 平面刚体最小二乘（绕 y 转 + 平移，高度取平均差）：world = R(yaw)*p + pos
    public static bool Fit(IList<Vector3> p, IList<Vector3> v, out Vector3 pos, out float yaw, float[] resid)
    {
        int n = Mathf.Min(p.Count, v.Count); pos = default; yaw = 0f;
        if (n < 2) return false;
        Vector3 pc = Vector3.zero, vc = Vector3.zero;
        for (int i = 0; i < n; i++) { pc += p[i]; vc += v[i]; }
        pc /= n; vc /= n;
        double sn = 0, cs = 0;
        for (int i = 0; i < n; i++) { var a = p[i] - pc; var b = v[i] - vc; sn += b.x * a.z - b.z * a.x; cs += a.x * b.x + a.z * b.z; }
        yaw = (float)(Math.Atan2(sn, cs) * Mathf.Rad2Deg);
        var R = Quaternion.Euler(0, yaw, 0);
        pos = vc - R * pc;
        if (resid != null) for (int i = 0; i < n && i < resid.Length; i++) resid[i] = Vector3.Distance(R * p[i] + pos, v[i]);
        return true;
    }

    void Adjust(Vector2 l, Vector2 r)
    {
        float dt = Time.deltaTime;
        if (l == Vector2.zero && r == Vector2.zero) return;
        var f = Flat(cam.transform.forward).normalized; var rt = Flat(cam.transform.right).normalized;
        rig.position -= (rt * l.x + f * l.y) * 0.15f * dt;          // 虚拟物体跟着摇杆方向走
        rig.position -= Vector3.up * r.y * 0.05f * dt;
        rig.RotateAround(Origin, Vector3.up, -r.x * 3f * dt);
    }

    public void Confirm()
    {
        state = St.Aligned; guides.SetActive(false);
        calibTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        var w = new List<Vector3>(); foreach (var p in pts) w.Add(rig.TransformPoint(p));
        lay.RecordCalib(w);                    // 门槛两端（和柱脚）记成现场特征点，门槛宽/墙跟着改，并存 field_layout.json
        RebuildGuides(); guides.SetActive(false);
        Say("已对齐，正在保存空间锚点…\nA 现场布置  Y 再微调  B 重新校准  X 线框开关\n两手握把按住 2 秒 回线稿模式", 8f);
        if (Application.isEditor) SaveEditorCalib(); else SaveAnchor();
    }

    CalibData NewCalib(string uuid) => new CalibData { uuid = uuid, wpos = aWorldPos, wrot = aWorldRot, time = calibTime, widthDiff = lastWidthDiff, resid = lastResid, n = lastResid.Length, rigPos = rig.position, rigYaw = rig.eulerAngles.y };

    // 编辑器没有空间锚点：直接存 rig 位姿（模拟"锚点找回"）
    void SaveEditorCalib()
    {
        aWorldPos = Origin; aWorldRot = Quaternion.identity;
        Directory.CreateDirectory(Dir);
        File.WriteAllText(CalibPath, JsonUtility.ToJson(NewCalib("editor"), true));
        Debug.Log("DSC_FIELD CALIB saved(editor) rig=" + rig.position.ToString("F3") + " yaw=" + rig.eulerAngles.y.ToString("0.00"));
        Say("已对齐（编辑器：校准已存）\nA 现场布置  Y 微调  B 重新校准  X 线框", 8f);
    }

    // ---------------- 空间锚点 ----------------
    static async Task<(bool ok, T val)> TO<T>(Task<T> t, int ms) { var w = await Task.WhenAny(t, Task.Delay(ms)); return w == t ? (true, t.Result) : (false, default(T)); }

    async void SaveAnchor()
    {
        try
        {
            var aLocal = rig.InverseTransformPoint(Origin); var aRot = Quaternion.Inverse(rig.rotation);
            if (hasAnchor) { try { await TO(PXR_MixedReality.UnPersistSpatialAnchorAsync(anchor), 5000); PXR_MixedReality.DestroyAnchor(anchor); } catch (Exception) { } hasAnchor = false; }
            await TO(PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SpatialAnchor), 5000);
            var c = await TO(PXR_MixedReality.CreateSpatialAnchorAsync(aLocal, aRot), 8000);
            Debug.Log("DSC_FIELD ANCHOR create ok=" + c.ok + " res=" + c.val.result + " uuid=" + c.val.uuid);
            if (!c.ok || c.val.result != PxrResult.SUCCESS) { Say("已对齐（锚点没存上：" + (c.ok ? c.val.result.ToString() : "超时") + "）\n下次开机需要重新校准", 8f); return; }
            anchor = c.val.anchorHandle; aWorldPos = Origin; aWorldRot = Quaternion.identity; hasAnchor = true;
            var pr = await TO(PXR_MixedReality.PersistSpatialAnchorAsync(anchor), 8000);
            Debug.Log("DSC_FIELD ANCHOR persist ok=" + pr.ok + " res=" + pr.val);
            var d = NewCalib(c.val.uuid.ToString());
            Directory.CreateDirectory(Dir);
            File.WriteAllText(CalibPath, JsonUtility.ToJson(d, true));
            Say(pr.ok && pr.val == PxrResult.SUCCESS ? "已对齐，锚点已保存（下次开机自动对齐）\nA 现场布置  Y 微调  B 重新校准  X 线框" : "已对齐（锚点保存失败：" + (pr.ok ? pr.val.ToString() : "超时") + "）\n下次开机需要重新校准", 8f);
        }
        catch (Exception e) { Debug.Log("DSC_FIELD ANCHOR err " + e.Message); Say("已对齐（锚点出错，下次需重新校准）", 8f); }
    }

    async void LoadAnchor()
    {
        Say("实地模式：正在找上次的校准…");
        var d = ReadCalib();
        if (d == null || string.IsNullOrEmpty(d.uuid)) { Debug.Log("DSC_FIELD LOAD none"); StartCalib(); return; }
        calibTime = d.time ?? "";
        if (Application.isEditor)
        {
            if (d.uuid != "editor") { Debug.Log("DSC_FIELD LOAD headset calib in editor → calib"); StartCalib(); return; }
            rig.position = d.rigPos; rig.rotation = Quaternion.Euler(0, d.rigYaw, 0); lastResid = d.resid ?? new float[0]; lastWidthDiff = d.widthDiff;
            state = St.Aligned; guides.SetActive(true);
            Say("已按 " + d.time + " 的校准自动对齐（编辑器）\nA 现场布置  Y 微调  B 重新校准  X 线框", 10f);
            Debug.Log("DSC_FIELD LOAD editor rig=" + rig.position.ToString("F3") + " yaw=" + rig.eulerAngles.y.ToString("0.00"));
            return;
        }
        try
        {
            await TO(PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SpatialAnchor), 5000);
            var q = await TO(PXR_MixedReality.QuerySpatialAnchorAsync(new[] { new Guid(d.uuid) }), 8000);
            Debug.Log("DSC_FIELD LOAD query ok=" + q.ok + " res=" + (q.ok ? q.val.result.ToString() : "-") + " n=" + (q.ok && q.val.anchorHandleList != null ? q.val.anchorHandleList.Count : -1));
            if (q.ok && q.val.result == PxrResult.SUCCESS && q.val.anchorHandleList != null && q.val.anchorHandleList.Count > 0)
            {
                anchor = q.val.anchorHandleList[0]; aWorldPos = d.wpos; aWorldRot = d.wrot;
                for (int i = 0; i < 40 && state == St.Load; i++)
                {
                    var r = PXR_MixedReality.LocateAnchor(anchor, out var p, out var rot);
                    if (r == PxrResult.SUCCESS && p != Vector3.zero)
                    {
                        hasAnchor = true; ApplyAnchor(p, rot); lastResid = d.resid ?? new float[0]; lastWidthDiff = d.widthDiff;
                        state = St.Aligned; guides.SetActive(true);
                        Say("已按 " + d.time + " 的校准自动对齐\n线框贴不住真门就按 B 重新校准，Y 微调\nA 现场布置  X 线框开关", 10f);
                        Debug.Log("DSC_FIELD LOAD located " + p.ToString("F3") + " rig=" + rig.position.ToString("F3") + " yaw=" + rig.eulerAngles.y.ToString("0.0"));
                        return;
                    }
                    await Task.Delay(250);
                }
            }
        }
        catch (Exception e) { Debug.Log("DSC_FIELD LOAD err " + e.Message); }
        if (state == St.Load) { Debug.Log("DSC_FIELD LOAD fail → calib"); StartCalib(); }
    }

    void ApplyAnchor(Vector3 a, Quaternion q)
    {
        var ry = Quaternion.Euler(0, aWorldRot.eulerAngles.y - q.eulerAngles.y, 0);
        rig.rotation = ry; rig.position = aWorldPos - ry * a;
    }

    void TrackAnchor()      // 戴着时系统重定位/重新对正后，跟着锚点把整套虚拟物体挪回去
    {
        if (!hasAnchor || Time.time < anchorT) return;
        anchorT = Time.time + 0.5f;
        try { if (PXR_MixedReality.LocateAnchor(anchor, out var p, out var r) == PxrResult.SUCCESS && p != Vector3.zero) ApplyAnchor(p, r); } catch (Exception) { }
    }

    // ---------------- 测试用（DscHmdTest 调；正式使用不走这里）----------------
    public IEnumerator ProbeRoutine() { var t = ProbeAsync(); while (!t.IsCompleted) yield return null; }

    async Task ProbeAsync()
    {
        try { Debug.Log("DSC_PROBE legacyApi=" + PXR_Plugin.MixedReality.UPxr_UseMRLegacyApi()); } catch (Exception e) { Debug.Log("DSC_PROBE legacyApi err " + e.Message); }
        Debug.Log("DSC_PROBE vst=" + PXR_Manager.EnableVideoSeeThrough);
        try
        {
            var s = await TO(PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SpatialAnchor), 5000);
            var st = PXR_MixedReality.GetSenseDataProviderState(PxrSenseDataProviderType.SpatialAnchor, out var state0);
            Debug.Log("DSC_PROBE senseStart ok=" + s.ok + " res=" + s.val + " stateRes=" + st + " state=" + state0);
            var lp = cam.transform.localPosition + Vector3.forward; var lr = Quaternion.Euler(0, 30, 0);
            var c = await TO(PXR_MixedReality.CreateSpatialAnchorAsync(lp, lr), 8000);
            Debug.Log("DSC_PROBE create ok=" + c.ok + " res=" + c.val.result + " handle=" + c.val.anchorHandle + " uuid=" + c.val.uuid);
            if (!c.ok || c.val.result != PxrResult.SUCCESS) return;
            var h = c.val.anchorHandle;
            await Task.Delay(500);
            var lr0 = PXR_MixedReality.LocateAnchor(h, out var p0, out var r0);
            Debug.Log("DSC_PROBE locate res=" + lr0 + " pos=" + p0.ToString("F3") + " want=" + lp.ToString("F3") + " yaw=" + r0.eulerAngles.y.ToString("0.0") + " want=30");
            var pr = await TO(PXR_MixedReality.PersistSpatialAnchorAsync(h), 8000);
            Debug.Log("DSC_PROBE persist ok=" + pr.ok + " res=" + pr.val);
            var q = await TO(PXR_MixedReality.QuerySpatialAnchorAsync(new[] { c.val.uuid }), 8000);
            Debug.Log("DSC_PROBE query ok=" + q.ok + " res=" + (q.ok ? q.val.result.ToString() : "-") + " n=" + (q.ok && q.val.anchorHandleList != null ? q.val.anchorHandleList.Count : -1));
            var up = await TO(PXR_MixedReality.UnPersistSpatialAnchorAsync(h), 8000);
            Debug.Log("DSC_PROBE unpersist ok=" + up.ok + " res=" + up.val + " destroy=" + PXR_MixedReality.DestroyAnchor(h));
        }
        catch (Exception e) { Debug.Log("DSC_PROBE err " + e.GetType().Name + " " + e.Message); }
    }

    // 模拟点验证：随机给一个"真实跟踪空间 ↔ 虚拟世界"的变换，按它生成手柄点（加噪声/门宽误差），看拟合能不能还原
    public static void SelfTestFit(IList<Vector3> checkPts)
    {
        var rnd = new System.Random(7);
        float G() { double u1 = 1.0 - rnd.NextDouble(), u2 = rnd.NextDouble(); return (float)(Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2)); }
        var cfgs = new (float noise, float wErr, int n)[] { (0f, 0f, 2), (0.01f, 0f, 2), (0.02f, 0f, 2), (0.01f, 0f, 4), (0.02f, 0f, 4), (0.01f, 0.10f, 2), (0.01f, 0.10f, 4), (0.01f, 0.30f, 4) };
        foreach (var cfg in cfgs)
        {
            float yawMax = 0f, gateMax = 0f, farMax = 0f, residMax = 0f; double gateSum = 0;
            int T = 200;
            for (int t = 0; t < T; t++)
            {
                float y0 = (float)(rnd.NextDouble() * 360.0); var R0 = Quaternion.Euler(0, y0, 0);
                var P0 = new Vector3((float)(rnd.NextDouble() * 20 - 10), (float)(rnd.NextDouble() * .6 - .3), (float)(rnd.NextDouble() * 20 - 10));
                var p = new List<Vector3>(); var v = new List<Vector3>();
                var ax = Flat(PtWorld[1] - PtWorld[0]).normalized;
                for (int i = 0; i < cfg.n; i++)
                {
                    var real = PtWorld[i];
                    if (i == 0) real -= ax * cfg.wErr * .5f; else if (i == 1) real += ax * cfg.wErr * .5f;   // 真门比模型宽 wErr
                    p.Add(Quaternion.Inverse(R0) * (real - P0) + new Vector3(G(), G(), G()) * cfg.noise);
                    v.Add(PtWorld[i]);
                }
                var res = new float[cfg.n];
                Fit(p, v, out var pos, out var yaw, res);
                var R = Quaternion.Euler(0, yaw, 0);
                yawMax = Mathf.Max(yawMax, Mathf.Abs(Mathf.DeltaAngle(yaw, y0)));
                foreach (var r in res) residMax = Mathf.Max(residMax, r);
                foreach (var q in checkPts)
                {
                    var local = Quaternion.Inverse(R0) * (q - P0); var e = Vector3.Distance(R * local + pos, q);
                    if (Vector3.Distance(Flat(q), Flat(Origin)) < 8f) { gateMax = Mathf.Max(gateMax, e); gateSum += e; } else farMax = Mathf.Max(farMax, e);
                }
            }
            Debug.Log("DSC_FIELD SELFTEST noise=" + cfg.noise + " widthErr=" + cfg.wErr + " pts=" + cfg.n + " trials=" + T + " yawErrMax=" + yawMax.ToString("0.00") + "deg gateErrMax=" + (gateMax * 100).ToString("0.0") + "cm farErrMax=" + (farMax * 100).ToString("0.0") + "cm residMax=" + (residMax * 100).ToString("0.0") + "cm");
        }
    }
}
