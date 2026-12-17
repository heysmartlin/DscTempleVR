// 第十六版 · 人物运行时：重心与质量 → 手 IK → 平衡（髋部补偿）→ 脚 IK（贴地）→ 视线（脊柱/颈/头）。
// 次级动力学与表情在 DscRig16Late（执行顺序 32000，排在 Codex 的 DscContact15=31000 之后）。
// 只在运行时改骨骼，不改资源。由 DscRig16Boot 自动挂到场景里所有带 pelvis/hips 骨的人物上。
using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(30500)]
public sealed class DscRig16 : MonoBehaviour
{
    // ---------------- 开关 ----------------
    public bool footIK = true, handIK = true, balance = true, gaze = true;
    [Range(0, 1)] public float gazeWeight = .9f;
    [Tooltip("有 DscZwActor 等程序驱动时只做眼睛与重心统计，头/脚/手交给它")] public bool externalDriver;
    public DscProfile16 profile;
    public static readonly List<DscRig16> All = new List<DscRig16>();
    public static Vector3 Wind;              // 全局风（m/s），次级动力学用
    public static bool manualClock; public static float clock;   // 编辑器核验时手动推进
    public static float T => manualClock ? clock : Time.time;

    // ---------------- 骨骼 ----------------
    [NonSerialized] public Transform pelvis, spine1, spine2, spine3, neck, head, jaw;
    [NonSerialized] public readonly Transform[] uarm = new Transform[2], larm = new Transform[2], hand = new Transform[2], thigh = new Transform[2], calf = new Transform[2], foot = new Transform[2], ball = new Transform[2];
    [NonSerialized] public bool ok;
    [NonSerialized] public float size = 1f, legLen = .9f, height = 1.65f, mass = 60f;
    Vector3 headFwdL, headUpL, chestFwdL;
    float footH0;

    // ---------------- 输出 ----------------
    [NonSerialized] public Vector3 com, comVel, comGround;
    [NonSerialized] public bool comInside = true, seated, grounded;
    [NonSerialized] public float comMargin;                    // >0 在支撑面内的距离，<0 出界
    [NonSerialized] public readonly List<Vector3> support = new List<Vector3>();
    [NonSerialized] public float eyeYaw, eyePitch;             // 眼睛相对头（度）：yaw 正=看向人物右边，pitch 正=向上
    [NonSerialized] public bool eyesAvailable;                 // 表情层报告：有没有眼球转动键
    [NonSerialized] public float saccade;                      // 本帧扫视幅度（度），表情层据此加眨眼
    [NonSerialized] public Vector3 gazePoint;
    [NonSerialized] public float footErr, handErr;             // 核验用
    [NonSerialized] public Vector3 balanceShift;

    // ---------------- API 状态 ----------------
    sealed class ReachSlot { public Transform t; public Vector3 p, offset; public float w, wt, speed = 3f; public bool rot; }
    readonly ReachSlot[] reach = { new ReachSlot(), new ReachSlot() };
    Transform lookT; bool lookIsT; Vector3 lookP; float lookW, lookUntil = -1f; int lookPri;
    DscRig16Late late;

    // ================= 公开接口 =================
    public static DscRig16 Of(Component c) { return c ? c.GetComponentInParent<DscRig16>() : null; }
    /// 看向某物（hold&lt;0 一直看，直到 ClearLook）；priority 高的覆盖低的
    public void LookAt(Transform t, float weight = 1f, float hold = -1f, int priority = 1)
    { if (priority < lookPri && T < lookUntil) return; lookT = t; lookIsT = t; lookW = weight; lookPri = priority; lookUntil = hold < 0 ? float.MaxValue : T + hold; }
    public void LookAt(Vector3 p, float weight = 1f, float hold = 2f, int priority = 1)
    { if (priority < lookPri && T < lookUntil) return; lookT = null; lookIsT = false; lookP = p; lookW = weight; lookPri = priority; lookUntil = hold < 0 ? float.MaxValue : T + hold; }
    public void ClearLook() { lookT = null; lookUntil = -1f; lookPri = 0; }
    /// 手伸向目标：side 0=左 1=右；blend 秒数内渐入；target=null 时放下
    public void Reach(int side, Transform target, float weight = 1f, float blend = .35f, bool matchRotation = false, Vector3 offset = default)
    { var r = reach[side & 1]; r.t = target; r.wt = target ? weight : 0f; r.speed = 1f / Mathf.Max(.05f, blend); r.rot = matchRotation; r.offset = offset; }
    public void Reach(int side, Vector3 point, float weight = 1f, float blend = .35f)
    { var r = reach[side & 1]; r.t = null; r.p = point; r.wt = weight; r.speed = 1f / Mathf.Max(.05f, blend); r.rot = false; }
    public void Release(int side, float blend = .35f) { var r = reach[side & 1]; r.wt = 0f; r.speed = 1f / Mathf.Max(.05f, blend); }
    // 表情（转发到表情层）
    public void SetMood(string preset, float w) { if (late && late.face != null) late.face.SetMood(preset, w); }
    public void Express(string preset, float peak = 1f, float attack = .15f, float hold = .8f, float release = .5f) { if (late && late.face != null) late.face.Pulse(preset, peak, attack, hold, release); }
    public void Speak(float level) { if (late && late.face != null) late.face.speechLevel = level; }
    public void Viseme(string v, float w) { if (late && late.face != null) late.face.SetViseme(v, w); }
    public float Mass => mass;

    // ================= 初始化 =================
    static string N(string s) { int i = s.LastIndexOf(':'); return (i < 0 ? s : s.Substring(i + 1)).ToLowerInvariant().Replace(" ", ""); }
    public static bool IsHip(string n) { var a = N(n); return a == "pelvis" || a == "hips"; }

    public bool Bind()
    {
        Transform hip = null;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (IsHip(t.name)) { hip = t; break; }
        if (!hip) return false;
        var d = new Dictionary<string, Transform>();
        foreach (var t in hip.GetComponentsInChildren<Transform>(true)) { var k = N(t.name); if (!d.ContainsKey(k)) d[k] = t; }
        Transform F(params string[] n) { foreach (var x in n) if (d.TryGetValue(x, out var v)) return v; return null; }
        pelvis = hip;
        spine1 = F("spine_01", "spine"); spine2 = F("spine_02", "spine1"); spine3 = F("spine_03", "spine2", "chest");
        neck = F("neck_01", "neck"); head = F("head"); jaw = F("jaw");
        for (int i = 0; i < 2; i++)
        {
            string s = i == 0 ? "_l" : "_r", f = i == 0 ? "left" : "right";
            uarm[i] = F("upperarm" + s, f + "arm"); larm[i] = F("lowerarm" + s, f + "forearm"); hand[i] = F("hand" + s, f + "hand");
            thigh[i] = F("thigh" + s, f + "upleg"); calf[i] = F("calf" + s, f + "leg"); foot[i] = F("foot" + s, f + "foot"); ball[i] = F("ball" + s, f + "toebase");
        }
        if (!spine3) spine3 = spine2 ? spine2 : spine1;
        ok = head && spine3 && uarm[0] && uarm[1] && larm[0] && larm[1] && hand[0] && hand[1] && thigh[0] && thigh[1] && calf[0] && calf[1] && foot[0] && foot[1];
        if (!ok) return false;
        var right = thigh[1].position - thigh[0].position; right.y = 0; right.Normalize();
        var fwd = Vector3.Cross(right, Vector3.up).normalized;
        headFwdL = head.InverseTransformDirection(fwd); headUpL = head.InverseTransformDirection(Vector3.up);
        chestFwdL = spine3.InverseTransformDirection(fwd);
        size = Mathf.Clamp(Vector3.Distance(uarm[0].position, larm[0].position) / .285f, .35f, 1.5f);
        legLen = Vector3.Distance(thigh[0].position, calf[0].position) + Vector3.Distance(calf[0].position, foot[0].position);
        footH0 = Mathf.Max(.02f, Mathf.Min(foot[0].position.y, foot[1].position.y) - transform.position.y);
        if (footH0 > .25f) footH0 = .08f * size;
        profile = DscProfiles16.Find(name);
        float hgt = (head.position.y - Mathf.Min(foot[0].position.y, foot[1].position.y)) * 1.1f + footH0 + .02f;
        height = profile != null ? profile.height : hgt;
        float age = profile != null ? profile.age : (height < 1.35f ? Mathf.Lerp(4f, 12f, Mathf.InverseLerp(1.0f, 1.5f, height)) : 30f);
        mass = profile != null && profile.mass > 1 ? profile.mass : DscMass16.EstimateMass(height, age);
        BuildSegs(profile != null ? profile.sex : "m", age);
        late = GetComponent<DscRig16Late>(); if (!late) late = gameObject.AddComponent<DscRig16Late>();
        late.rig = this; late.Init();
        var zw = Type.GetType("DscZwActor"); if (zw != null && (GetComponentInChildren(zw, true) || GetComponentInParent(zw))) externalDriver = true;
        return true;
    }

    void Awake() { if (!ok) Bind(); }
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    // ================= 重心与质量 =================
    struct Seg { public int kind; public int side; public float m; public float at; }
    readonly List<Seg> segs = new List<Seg>();
    void BuildSegs(string sex, float age)
    {
        segs.Clear(); int s = sex == "f" ? 1 : 0;
        float headF = DscMass16.HeadFrac(DscMass16.T["head"][s], age), extra = headF - DscMass16.T["head"][s];
        float cloth = profile != null ? profile.clothMass : 0f, tot = mass + cloth;
        void Add(int kind, int side, string key, float massAdd = 0) { var t = DscMass16.T[key]; float f = key == "head" ? headF : t[s]; if (key == "midtrunk") f -= extra; segs.Add(new Seg { kind = kind, side = side, m = f * mass + massAdd, at = key == "head" ? .5f : t[2 + s] }); }
        Add(0, 0, "head"); Add(1, 0, "uptrunk", cloth * .35f); Add(2, 0, "midtrunk", cloth * .2f); Add(3, 0, "lowtrunk", cloth * .15f);
        for (int i = 0; i < 2; i++) { Add(4, i, "uarm", cloth * .04f); Add(5, i, "farm"); Add(6, i, "hand"); Add(7, i, "thigh", cloth * .08f); Add(8, i, "shank", cloth * .03f); Add(9, i, "foot"); }
        mass = tot - cloth; massTotal = tot;
    }
    [NonSerialized] public float massTotal;
    Vector3 HipMid => (thigh[0].position + thigh[1].position) * .5f;
    Vector3 SegCom(Seg g)
    {
        int i = g.side;
        switch (g.kind)
        {
            case 0: return head.position + head.TransformDirection(headUpL) * (.075f * size) + head.TransformDirection(headFwdL) * (.012f * size);
            case 1: return Vector3.Lerp(neck ? neck.position : spine3.position + Vector3.up * .12f * size, spine3.position, g.at);
            case 2: return Vector3.Lerp(spine3.position, spine1 ? spine1.position : pelvis.position, g.at);
            case 3: return Vector3.Lerp(spine1 ? spine1.position : pelvis.position, HipMid, g.at);
            case 4: return Vector3.Lerp(uarm[i].position, larm[i].position, g.at);
            case 5: return Vector3.Lerp(larm[i].position, hand[i].position, g.at);
            case 6: return hand[i].position + (hand[i].position - larm[i].position).normalized * (.075f * size);
            case 7: return Vector3.Lerp(thigh[i].position, calf[i].position, g.at);
            case 8: return Vector3.Lerp(calf[i].position, foot[i].position, g.at);
            default: return ball[i] ? Vector3.Lerp(foot[i].position, ball[i].position, g.at) - Vector3.up * .02f * size : foot[i].position + Fwd() * .06f * size;
        }
    }
    Vector3 prevCom; bool havePrev;
    public Vector3 ComputeCom()
    {
        Vector3 c = Vector3.zero; float m = 0;
        foreach (var g in segs) { c += SegCom(g) * g.m; m += g.m; }
        return m > 0 ? c / m : pelvis.position;
    }
    Vector3 Fwd() { var f = spine3.TransformDirection(chestFwdL); f.y = 0; return f.sqrMagnitude > 1e-6f ? f.normalized : transform.forward; }

    // ================= 每帧 =================
    void LateUpdate() { if (!manualClock) Tick(Mathf.Clamp(Time.deltaTime, 1e-4f, .05f)); }
    [NonSerialized] public double lastMs;
    public void Tick(float dt)
    {
        if (!ok) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (!externalDriver)
        {
            if (handIK) Hands(dt);
            com = ComputeCom();
            seated = pelvis.position.y - GroundY(pelvis.position, out _) < .62f * legLen;
            if (footIK) { Feet(dt, balance && !seated); if (handIK) Hands(0f); }
            if (gaze) Gaze(dt, false);
        }
        else if (gaze) Gaze(dt, true);
        if (levelHead) LevelRoll();
        com = ComputeCom();
        if (havePrev) comVel = Vector3.Lerp(comVel, (com - prevCom) / dt, .3f);
        prevCom = com; havePrev = true;
        Support();
        lastMs = sw.Elapsed.TotalMilliseconds;
    }

    // ---------- 地面 ----------
    static readonly RaycastHit[] hits = new RaycastHit[16];
    float GroundY(Vector3 from, out Vector3 normal) { return Ground(from + Vector3.up * .3f, 3f, out normal, out _) ? lastHit.y : transform.position.y; }
    Vector3 lastHit;
    bool Ground(Vector3 origin, float dist, out Vector3 normal, out float y)
    {
        normal = Vector3.up; y = 0; int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, dist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; bool got = false;
        for (int i = 0; i < n; i++)
        {
            var h = hits[i]; if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance < best) { best = h.distance; normal = h.normal; y = h.point.y; lastHit = h.point; got = true; }
        }
        return got;
    }

    // ---------- 脚 IK + 平衡 ----------
    readonly float[] footOff = new float[2], plantW = new float[2];
    float pelvisOff; Vector3 shiftCur;
    void Feet(float dt, bool doBalance)
    {
        float k = 1f - Mathf.Exp(-dt * 12f);
        var fp = new Vector3[2]; var fr = new Quaternion[2]; var nrm = new Vector3[2]; bool any = false;
        for (int i = 0; i < 2; i++)
        {
            fp[i] = foot[i].position; fr[i] = foot[i].rotation;
            float hAnim = fp[i].y - transform.position.y;
            plantW[i] = 1f - Mathf.Clamp01((hAnim - footH0 - .03f * size) / (.12f * size));
            float want = 0f; nrm[i] = Vector3.up;
            if (Ground(fp[i] + Vector3.up * legLen * .6f, legLen * .6f + .45f, out var n, out var gy)) { want = Mathf.Clamp(gy - transform.position.y, -.35f, .45f); nrm[i] = n; any = true; }
            footOff[i] = Mathf.Lerp(footOff[i], want, k);
        }
        grounded = any;
        if (!any) { pelvisOff = Mathf.Lerp(pelvisOff, 0, k); shiftCur = Vector3.Lerp(shiftCur, Vector3.zero, k); }
        float po = Mathf.Min(footOff[0], footOff[1]);
        pelvisOff = Mathf.Lerp(pelvisOff, po, k);
        // 平衡：重心投影出支撑面 → 髋部水平补偿（腿质量不跟着动，故增益 1/0.7）
        Vector3 shift = Vector3.zero;
        if (doBalance && plantW[0] + plantW[1] > .5f)
        {
            BuildSupport(fp, plantW);
            var c = new Vector2(com.x, com.z);
            float sd = PolyDist(c, out var close);
            if (sd < .015f * size) { var d = close - c; float need = .015f * size - sd; var dir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.zero; shift = new Vector3(dir.x, 0, dir.y) * Mathf.Min(need / .7f, .08f * size); }
        }
        shiftCur = Vector3.Lerp(shiftCur, shift, 1f - Mathf.Exp(-dt * 6f));
        balanceShift = shiftCur;
        pelvis.position += Vector3.up * pelvisOff + shiftCur;
        footErr = 0;
        for (int i = 0; i < 2; i++)
        {
            float w = plantW[i];
            var target = fp[i] + Vector3.up * footOff[i];
            if (!any) target = fp[i];
            var kneePole = calf[i].position + Fwd() * .4f + (i == 0 ? -1f : 1f) * Vector3.Cross(Vector3.up, Fwd()) * .05f;
            TwoBone(thigh[i], calf[i], foot[i], target, kneePole, 1f);
            foot[i].rotation = fr[i];
            if (any && w > .01f)
            {
                var q = Quaternion.FromToRotation(Vector3.up, nrm[i]);
                float ang = Quaternion.Angle(Quaternion.identity, q); if (ang > 30f) q = Quaternion.Slerp(Quaternion.identity, q, 30f / ang);
                foot[i].rotation = Quaternion.Slerp(Quaternion.identity, q, w) * fr[i];
            }
            footErr = Mathf.Max(footErr, Vector3.Distance(foot[i].position, target));
        }
    }
    readonly List<Vector2> poly = new List<Vector2>();
    void BuildSupport(Vector3[] fp, float[] w)
    {
        var pts = new List<Vector2>(); var F = Fwd(); var R = Vector3.Cross(Vector3.up, F);
        for (int i = 0; i < 2; i++)
        {
            if (w[i] < .5f) continue;
            var heel = fp[i] - F * .05f * size; var toe = ball[i] ? ball[i].position + F * .05f * size : fp[i] + F * .18f * size;
            foreach (var p in new[] { heel + R * .045f * size, heel - R * .045f * size, toe + R * .045f * size, toe - R * .045f * size }) pts.Add(new Vector2(p.x, p.z));
        }
        Hull(pts, poly);
    }
    void Support()
    {
        // 每帧按当前脚位重建支撑面（不沿用 Feet 里可能过期的那份）；两脚都离地时按双脚算
        var fpn = new[] { foot[0].position, foot[1].position }; var wn = new float[2];
        for (int i = 0; i < 2; i++) wn[i] = 1f - Mathf.Clamp01((fpn[i].y - transform.position.y - footH0 - .03f * size) / (.12f * size));
        if (wn[0] < .5f && wn[1] < .5f) wn[0] = wn[1] = 1f;
        BuildSupport(fpn, wn);
        support.Clear(); foreach (var p in poly) support.Add(new Vector3(p.x, transform.position.y, p.y));
        comGround = new Vector3(com.x, transform.position.y, com.z);
        if (poly.Count >= 3) { comMargin = PolyDist(new Vector2(com.x, com.z), out _); comInside = comMargin >= 0; } else { comMargin = 0; comInside = true; }
    }
    static void Hull(List<Vector2> p, List<Vector2> o)
    {
        o.Clear(); if (p.Count < 3) { o.AddRange(p); return; }
        p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        float Cr(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        var h = new List<Vector2>();
        foreach (var q in p) { while (h.Count >= 2 && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
        int lo = h.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--) { var q = p[i]; while (h.Count >= lo && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
        h.RemoveAt(h.Count - 1); o.AddRange(h);
    }
    /// 正=在多边形内离边界的距离，负=在外；close=边界最近点
    float PolyDist(Vector2 c, out Vector2 close)
    {
        close = c; if (poly.Count < 3) return 1f;
        float best = float.MaxValue; bool inside = true;
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count]; var e = b - a;
            if (e.x * (c.y - a.y) - e.y * (c.x - a.x) < 0) inside = false;
            float t = Mathf.Clamp01(Vector2.Dot(c - a, e) / Mathf.Max(1e-8f, e.sqrMagnitude)); var q = a + e * t;
            float d = (c - q).magnitude; if (d < best) { best = d; close = q; }
        }
        return inside ? best : -best;
    }

    // ---------- 手 IK ----------
    void Hands(float dt)
    {
        handErr = 0;
        for (int i = 0; i < 2; i++)
        {
            var r = reach[i];
            if (dt > 0) r.w = Mathf.MoveTowards(r.w, r.wt, dt * r.speed);
            if (r.w < 1e-3f) continue;
            if (r.t == null && r.wt > 0 && r.p == Vector3.zero) continue;
            var T = r.t ? r.t.TransformPoint(r.offset) : r.p;
            var keep = hand[i].rotation;
            var elbowPole = larm[i].position + (larm[i].position - (uarm[i].position + hand[i].position) * .5f).normalized * .3f - Vector3.up * .05f;
            TwoBone(uarm[i], larm[i], hand[i], T, elbowPole, r.w);
            hand[i].rotation = r.rot && r.t ? Quaternion.Slerp(keep, r.t.rotation, r.w) : keep;
            if (r.w > .95f) handErr = Mathf.Max(handErr, Vector3.Distance(hand[i].position, T));
        }
    }

    /// 两节 IK：a→b→c，c 到 target，弯曲平面朝 pole；w 为权重（对局部旋转插值）
    public static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        if (w <= 1e-4f) return;
        var la0 = a.localRotation; var lb0 = b.localRotation;
        Vector3 pa = a.position, pb = b.position, pc = c.position;
        float l1 = (pb - pa).magnitude, l2 = (pc - pb).magnitude;
        var d = target - pa; float dl = d.magnitude; if (dl < 1e-5f || l1 < 1e-5f || l2 < 1e-5f) return;
        var dir = d / dl; dl = Mathf.Clamp(dl, Mathf.Abs(l1 - l2) + 1e-4f, (l1 + l2) * .9995f);
        var pv = pole - pa; var bend = pv - Vector3.Dot(pv, dir) * dir;
        if (bend.sqrMagnitude < 1e-8f) { var cur = pb - pa; bend = cur - Vector3.Dot(cur, dir) * dir; }
        if (bend.sqrMagnitude < 1e-8f) bend = Vector3.Cross(dir, Vector3.right);
        bend.Normalize();
        float x = (l1 * l1 - l2 * l2 + dl * dl) / (2f * dl), h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - x * x));
        var mid = pa + dir * x + bend * h;
        a.rotation = Quaternion.FromToRotation(pb - pa, mid - pa) * a.rotation;
        pb = b.position; pc = c.position;
        b.rotation = Quaternion.FromToRotation(pc - pb, pa + dir * dl - pb) * b.rotation;
        if (w < .9999f) { var la = a.localRotation; var lb = b.localRotation; a.localRotation = Quaternion.Slerp(la0, la, w); b.localRotation = Quaternion.Slerp(lb0, lb, w); }
    }

    // ---------- 视线 ----------
    float bodyYaw, bodyPitch, byv, bpv;            // 头颈脊柱承担的角度（相对胸口）
    float eyeYawCur, eyePitchCur, nextIdle, attendUntil, awayUntil;
    Vector3 idleDir = Vector3.forward; float autoW;
    Vector3 PickTarget(out float w)
    {
        w = 0f;
        if (T < lookUntil && (!lookIsT || lookT)) { w = lookW; return lookIsT ? lookT.position : lookP; }
        var eye = head.position + head.TransformDirection(headUpL) * .07f * size;
        var F = Fwd();
        // 游客（主相机）在 4 米内、身前 100° 内 → 注视 2–5 秒，偶尔移开 0.6–1.5 秒
        var cam = Camera.main;
        if (cam)
        {
            var cp = cam.transform.position; var v = cp - eye; float dist = v.magnitude;
            float ang = Vector3.Angle(F, new Vector3(v.x, 0, v.z));
            if (dist < 4f && ang < 100f)
            {
                if (T > attendUntil && T > awayUntil) { attendUntil = T + UnityEngine.Random.Range(2f, 5f); awayUntil = attendUntil + UnityEngine.Random.Range(.6f, 1.5f); }
                if (T < attendUntil) { w = 1f; return cp; }
            }
        }
        // 说话的人
        DscRig16 best = null; float bd = 4f;
        foreach (var o in All)
        {
            if (o == this || !o.ok || o.late == null || o.late.face == null || o.late.face.speechLevel < .08f) continue;
            float dd = Vector3.Distance(o.head.position, eye);
            if (dd < bd && Vector3.Angle(F, o.head.position - eye) < 110f) { bd = dd; best = o; }
        }
        if (best) { w = .9f; return best.head.position + Vector3.up * .05f; }
        // 闲看
        if (T > nextIdle)
        {
            nextIdle = T + UnityEngine.Random.Range(2f, 6f);
            idleDir = Quaternion.AngleAxis(UnityEngine.Random.Range(-25f, 25f), Vector3.up) * Quaternion.AngleAxis(UnityEngine.Random.Range(-5f, 14f), Vector3.Cross(Vector3.up, F)) * F;
        }
        w = .6f; return eye + idleDir * 2f;
    }
    void Gaze(float dt, bool eyesOnly)
    {
        var target = PickTarget(out float tw);
        gazePoint = target;
        var F = Fwd();
        var eye = head.position + head.TransformDirection(headUpL) * .07f * size + head.TransformDirection(headFwdL) * .08f * size;
        var v = target - eye; if (v.sqrMagnitude < 1e-4f) return;
        var vd = v.normalized;
        float yaw = Vector3.SignedAngle(F, new Vector3(vd.x, 0, vd.z), Vector3.up);
        float pitch = Mathf.Asin(Mathf.Clamp(vd.y, -1f, 1f)) * Mathf.Rad2Deg;
        float behind = Mathf.Clamp01((Mathf.Abs(yaw) - 110f) / 40f);
        float W = gazeWeight * tw * (1f - behind);
        autoW = Mathf.MoveTowards(autoW, W, dt * 2f);
        // 头颈脊柱承担的部分：小于 8°/6° 只动眼；更大时头补上 85%/80%（无眼球键时全给头）
        float dz = eyesAvailable ? 8f : 0f, pz = eyesAvailable ? 6f : 0f, gy = eyesAvailable ? .85f : 1f, gp = eyesAvailable ? .8f : 1f;
        float by = eyesOnly ? 0f : Mathf.Sign(yaw) * Mathf.Clamp((Mathf.Abs(yaw) - dz) * gy, 0f, 95f);
        float bp = eyesOnly ? 0f : Mathf.Sign(pitch) * Mathf.Max(0f, Mathf.Abs(pitch) - pz) * gp;
        bp = Mathf.Clamp(bp, -40f, 30f);
        bodyYaw = Mathf.SmoothDamp(bodyYaw, by * autoW, ref byv, .22f, 400f, dt);
        bodyPitch = Mathf.SmoothDamp(bodyPitch, bp * autoW, ref bpv, .22f, 300f, dt);
        if (!eyesOnly)
        {
            // 动画里头本来的朝向（相对胸口）→ 只补差值
            var hf = head.TransformDirection(headFwdL);
            float hy = Vector3.SignedAngle(F, new Vector3(hf.x, 0, hf.z), Vector3.up), hp = Mathf.Asin(Mathf.Clamp(hf.y, -1f, 1f)) * Mathf.Rad2Deg;
            float wantY = Mathf.LerpAngle(hy, bodyYaw, autoW), wantP = Mathf.Lerp(hp, bodyPitch, autoW);
            float dy = Mathf.DeltaAngle(hy, wantY), dp = wantP - hp;
            float spineY = Mathf.Sign(dy) * Mathf.Max(0f, Mathf.Abs(dy) - 60f);
            float restY = dy - spineY;
            Turn(spine3, spineY, 0f, F);
            if (neck) Turn(neck, restY * .4f, dp * .4f, F);
            Turn(head, neck ? restY * .6f : restY, neck ? dp * .6f : dp, F);
        }
        // 眼睛：补剩下的，快速扫视（600°/s）
        var hf2 = head.TransformDirection(headFwdL);
        var hup = head.TransformDirection(headUpL); var hr = Vector3.Cross(hup, hf2).normalized;
        var lv = new Vector3(Vector3.Dot(vd, hr), Vector3.Dot(vd, hup), Vector3.Dot(vd, hf2));
        float ey = Mathf.Atan2(lv.x, lv.z) * Mathf.Rad2Deg, ep = Mathf.Asin(Mathf.Clamp(lv.y, -1f, 1f)) * Mathf.Rad2Deg;
        float wy = Mathf.Clamp(ey, -30f, 30f) * autoW, wp = Mathf.Clamp(ep, -25f, 20f) * autoW;
        float jump = Mathf.Sqrt((wy - eyeYawCur) * (wy - eyeYawCur) + (wp - eyePitchCur) * (wp - eyePitchCur));
        saccade = jump > 12f ? jump : 0f;
        eyeYawCur = Mathf.MoveTowards(eyeYawCur, wy, 600f * dt); eyePitchCur = Mathf.MoveTowards(eyePitchCur, wp, 600f * dt);
        eyeYaw = eyeYawCur; eyePitch = eyePitchCur;
    }
    // 扶正歪头：所有 IK/视线之后最后做。按绑定姿势的头部「上」量头相对世界的侧倾，保留 ±6° 自然歪头，超出转回（低头/仰头不动）
    public bool levelHead = true;
    void LevelRoll()
    {
        if (!head || headUpL == Vector3.zero || headFwdL == Vector3.zero) return;
        var fw = head.TransformDirection(headFwdL).normalized; if (Mathf.Abs(fw.y) > .85f) return;
        var wu = Vector3.ProjectOnPlane(Vector3.up, fw); var pu = Vector3.ProjectOnPlane(head.TransformDirection(headUpL), fw);
        if (wu.sqrMagnitude < 1e-4f || pu.sqrMagnitude < 1e-4f) return;
        float roll = Vector3.SignedAngle(pu, wu, fw), corr = roll - Mathf.Clamp(roll, -6f, 6f);
        if (Mathf.Abs(corr) > .01f) head.rotation = Quaternion.AngleAxis(corr, fw) * head.rotation;
    }
    void Turn(Transform t, float yawDeg, float pitchDeg, Vector3 F)
    {
        if (!t) return;
        var right = Vector3.Cross(Vector3.up, F).normalized;      // 人物右手方向
        t.rotation = Quaternion.AngleAxis(yawDeg, Vector3.up) * Quaternion.AngleAxis(-pitchDeg, Quaternion.AngleAxis(yawDeg, Vector3.up) * right) * t.rotation;
    }

    void OnDrawGizmosSelected()
    {
        if (!ok) return;
        Gizmos.color = comInside ? Color.green : Color.red; Gizmos.DrawSphere(com, .03f); Gizmos.DrawLine(com, comGround);
        Gizmos.color = Color.yellow; for (int i = 0; i < support.Count; i++) Gizmos.DrawLine(support[i], support[(i + 1) % support.Count]);
        Gizmos.color = Color.cyan; if (head) Gizmos.DrawLine(head.position, gazePoint);
    }
}
