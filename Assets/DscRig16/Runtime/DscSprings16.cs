// 第十六版 · 次级动力学：辫子 / 衣摆 / 坠饰的弹簧骨链（Verlet + 回位弹簧 + 身体胶囊碰撞 + 定长约束），
// 质量来自 Blender 实测（DscRig16Profiles.json 的 chains[].mass），越重越拖、越难被拉回。
// 链的识别：档案里列出的骨链；没有档案时按骨名 braid_01…、dyn16_<类>_<名>_01… 自动成链。
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

public sealed class DscSprings16
{
    sealed class Chain
    {
        public string kind; public Transform[] b; public Transform tipT; public Vector3 tipLocal;
        public Quaternion[] rest; public Vector3[] x, xp, tPrev; public float[] len;
        public float stiff, stiffTip, damp, grav, radius, massPer; public bool init;
    }
    sealed class Cap { public Transform a, b; public Vector3 offA, offB; public float r; public int mask; public string seg; }
    readonly List<Chain> chains = new List<Chain>();
    readonly List<Cap> caps = new List<Cap>();
    DscRig16 rig;
    public int Count => chains.Count;
    public string report = "";
    // 碰撞层：1 头颈 2 躯干 4 手臂 8 腿
    const int HEAD = 1, TORSO = 2, ARM = 4, LEG = 8;
    static readonly Dictionary<string, (float stiff, float tip, float damp, float grav, float r, int mask, float refMass)> Kind = new Dictionary<string, (float, float, float, float, float, int, float)> {
        {"braid",   (.35f, .25f,  .35f, 1f,  .018f, TORSO|ARM, .03f)},   // 辫子：自然垂下、几乎不动（重阻尼、强回位到垂挂方向）；不和头碰（辫根在头里，碰头会被顶到一边甩出去）
        {"hem",     (.22f, .06f,  .16f, .8f, .022f, LEG|TORSO,       .08f)},
        {"pendant", (.12f, .03f,  .12f, 1f,  .015f, TORSO|ARM,       .03f)},
    };

    public void Build(DscRig16 r)
    {
        rig = r; chains.Clear(); caps.Clear();
        var all = new Dictionary<string, Transform>();
        foreach (var t in r.GetComponentsInChildren<Transform>(true)) if (!all.ContainsKey(t.name)) all[t.name] = t;
        var used = new HashSet<Transform>();
        if (r.profile != null)
            foreach (var c in r.profile.chains)
            {
                var bs = new List<Transform>(); foreach (var n in c.bones) if (all.TryGetValue(n, out var t)) bs.Add(t);
                if (bs.Count == 0) continue;
                Add(c.kind, bs, c.mass, c); foreach (var t in bs) used.Add(t);
            }
        // 自动：braid_01..  dyn16_xxx_01..
        var heads = new List<Transform>();
        foreach (var t in all.Values) if (!used.Contains(t) && Regex.IsMatch(t.name, @"^(braid|dyn16_[a-z]+_[^_]+)_0*1$", RegexOptions.IgnoreCase)) heads.Add(t);
        foreach (var h in heads)
        {
            var bs = new List<Transform> { h }; var stem = Regex.Replace(h.name, @"_0*1$", "");
            for (var cur = h; ;)
            {
                Transform nx = null; foreach (Transform ch in cur) if (ch.name.StartsWith(stem + "_") && !ch.name.EndsWith("_end")) { nx = ch; break; }
                if (!nx) break; bs.Add(nx); cur = nx;
            }
            string kind = h.name.StartsWith("braid") ? "braid" : h.name.Split('_')[1];
            if (kind == "braid") continue;   // 12-17 用户定：辫子静态，不做骨链（导出时辫子权重已改成头→胸渐变）
            if (!Kind.ContainsKey(kind)) kind = "pendant";
            Add(kind, bs, kind == "braid" ? .25f : kind == "hem" ? .12f : .05f, null);
        }
        BuildCaps();
        report = $"骨链{chains.Count}（" + string.Join("，", CountKinds()) + $"） 碰撞胶囊{caps.Count}";
    }
    IEnumerable<string> CountKinds() { var d = new Dictionary<string, int>(); foreach (var c in chains) d[c.kind] = (d.TryGetValue(c.kind, out var v) ? v : 0) + 1; foreach (var kv in d) yield return kv.Key + kv.Value; }

    void Add(string kind, List<Transform> bs, float mass, DscChain16 cfg)
    {
        var k = Kind.TryGetValue(kind, out var kk) ? kk : Kind["pendant"];
        var c = new Chain { kind = kind, b = bs.ToArray() };
        int n = c.b.Length;
        c.rest = new Quaternion[n]; for (int i = 0; i < n; i++) c.rest[i] = c.b[i].localRotation;
        // 链尖：有 _end 子骨用它；否则沿最后一节延长（档案 tipLen 或上一节长度）
        var last = c.b[n - 1];
        foreach (Transform ch in last) if (ch.name.EndsWith("_end")) { c.tipT = ch; break; }
        if (!c.tipT)
        {
            Vector3 dir = n > 1 ? (last.position - c.b[n - 2].position) : (last.position - last.parent.position);
            float L = cfg != null && cfg.tipLen > 0 ? cfg.tipLen : dir.magnitude;
            c.tipLocal = last.InverseTransformVector(dir.normalized * L);
        }
        int m = n + 1;
        c.x = new Vector3[m]; c.xp = new Vector3[m]; c.tPrev = new Vector3[m]; c.len = new float[m];
        c.stiff = cfg != null ? cfg.stiff : k.stiff; c.stiffTip = cfg != null ? cfg.stiffTip : k.tip; c.damp = cfg != null ? cfg.damp : k.damp;
        c.grav = cfg != null ? cfg.grav : k.grav; c.radius = cfg != null ? cfg.radius : k.r * rig.size;
        c.massPer = Mathf.Max(.002f, mass / n);
        float massScale = Mathf.Clamp(Mathf.Sqrt(k.refMass / c.massPer), .5f, 1.8f);
        c.stiff *= massScale; c.stiffTip *= massScale;
        if (c.kind == "braid") { c.stiff = Mathf.Max(c.stiff, .35f); c.stiffTip = Mathf.Max(c.stiffTip, .25f); c.damp = Mathf.Max(c.damp, .35f); }
        chains.Add(c);
    }
    Vector3 Tip(Chain c) => c.tipT ? c.tipT.position : c.b[c.b.Length - 1].TransformPoint(c.tipLocal);

    void BuildCaps()
    {
        var r = rig; float s = r.size; var p = r.profile;
        void C(string seg, Transform a, Transform b, float rad, int mask, Vector3 offB = default)
        { if (!a) return; caps.Add(new Cap { a = a, b = b ? b : a, offB = offB, r = p != null ? p.Radius(seg, rad * s) : rad * s, mask = mask, seg = seg }); }
        C("head", r.head, r.head, .095f, HEAD, Vector3.up * .1f);
        C("neck", r.neck ? r.neck : r.spine3, r.head, .055f, HEAD);
        C("chest", r.spine2 ? r.spine2 : r.spine1, r.neck ? r.neck : r.head, .15f, TORSO);
        C("belly", r.spine1 ? r.spine1 : r.pelvis, r.spine2 ? r.spine2 : r.spine3, .145f, TORSO);
        C("pelvis", r.pelvis, r.spine1 ? r.spine1 : r.spine2, .15f, TORSO);
        for (int i = 0; i < 2; i++)
        {
            string sd = i == 0 ? "_l" : "_r";
            C("uarm" + sd, r.uarm[i], r.larm[i], .055f, ARM); C("farm" + sd, r.larm[i], r.hand[i], .045f, ARM);
            C("thigh" + sd, r.thigh[i], r.calf[i], .085f, LEG); C("calf" + sd, r.calf[i], r.foot[i], .06f, LEG);
        }
    }

    /// Update() 里调用（动画之前）：把链骨摆回静止局部姿态，动画若有曲线会覆盖
    public void ResetPose() { foreach (var c in chains) for (int i = 0; i < c.b.Length; i++) if (c.b[i]) c.b[i].localRotation = c.rest[i]; }

    public float maxStretch, maxPen; // 核验
    public void Step(float dt)
    {
        maxStretch = 0; maxPen = 0;
        int sub = Mathf.Clamp(Mathf.CeilToInt(dt * 90f), 1, 6); float h = dt / sub;
        float ground = rig.transform.position.y + .005f;
        var g = Physics.gravity;
        foreach (var c in chains)
        {
            int n = c.b.Length, m = n + 1;
            if (!c.b[0]) continue;
            // 目标（静止姿态下的位置）
            var T = new Vector3[m]; for (int i = 0; i < n; i++) T[i] = c.b[i].position; T[n] = Tip(c);
            if (!c.init || (T[0] - c.x[0]).sqrMagnitude > .36f)
            {
                for (int i = 0; i < m; i++) { c.x[i] = c.xp[i] = c.tPrev[i] = T[i]; }
                for (int i = 1; i < m; i++) c.len[i] = (T[i] - T[i - 1]).magnitude;
                c.init = true;
            }
            var k = Kind.TryGetValue(c.kind, out var kk) ? kk : Kind["pendant"];
            for (int st = 1; st <= sub; st++)
            {
                float a = (float)st / sub;
                c.x[0] = Vector3.Lerp(c.tPrev[0], T[0], a);
                for (int i = 1; i < m; i++)
                {
                    var ti = Vector3.Lerp(c.tPrev[i], T[i], a);
                    if (c.kind == "braid")   // 垂挂目标：从上一节往下，方向 = 静止方向和正下方 1:3 混合（贴着后背自然垂下，碰撞把它推到背上）
                    {
                        var rd = T[i] - T[i - 1]; var dn = rd.sqrMagnitude > 1e-8f ? Vector3.Lerp(rd.normalized, Vector3.down, .75f).normalized : Vector3.down;
                        ti = c.x[i - 1] + dn * c.len[i];
                    }
                    var v = c.x[i] - c.xp[i]; c.xp[i] = c.x[i];
                    var wind = DscRig16.Wind * (.002f / Mathf.Max(.005f, c.massPer));
                    c.x[i] += v * (1f - c.damp) + (g * c.grav + wind) * h * h;
                    float kf = Mathf.Lerp(c.stiff, c.stiffTip, (i - 1f) / Mathf.Max(1, m - 2));
                    c.x[i] = Vector3.Lerp(c.x[i], ti, Mathf.Clamp01(kf * h * 60f));
                }
                for (int it = 0; it < 2; it++)
                {
                    for (int i = 1; i < m; i++)
                    {
                        foreach (var cp in caps) if ((cp.mask & k.mask) != 0) Push(ref c.x[i], cp, c.radius);
                        if (c.x[i].y < ground) c.x[i].y = ground;
                        var d = c.x[i] - c.x[i - 1]; float L = d.magnitude;
                        if (L > 1e-6f) c.x[i] = c.x[i - 1] + d * (c.len[i] / L);
                    }
                }
            }
            for (int i = 0; i < m; i++) c.tPrev[i] = T[i];
            // 写回骨骼旋转（根到尖）
            for (int i = 0; i < n; i++)
            {
                var from = (i + 1 < n ? c.b[i + 1].position : Tip(c)) - c.b[i].position;
                var to = c.x[i + 1] - c.b[i].position;
                if (from.sqrMagnitude > 1e-10f && to.sqrMagnitude > 1e-10f) c.b[i].rotation = Quaternion.FromToRotation(from, to) * c.b[i].rotation;
            }
            for (int i = 1; i < m; i++)
            {
                var p0 = i < n ? c.b[i].position : Tip(c); var p1 = i - 1 < n ? c.b[i - 1].position : Tip(c);
                maxStretch = Mathf.Max(maxStretch, Mathf.Abs((p0 - p1).magnitude - c.len[i]));
                foreach (var cp in caps) if ((cp.mask & k.mask) != 0) maxPen = Mathf.Max(maxPen, Pen(c.x[i], cp, c.radius));
            }
        }
    }
    static void Seg(Cap cp, out Vector3 a, out Vector3 b) { a = cp.a.TransformPoint(cp.offA); b = cp.a == cp.b ? cp.a.TransformPoint(cp.offB) : cp.b.position; }
    static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b) { var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude)); return a + ab * t; }
    static void Push(ref Vector3 p, Cap cp, float r)
    {
        Seg(cp, out var a, out var b); var q = Closest(p, a, b); var d = p - q; float R = cp.r + r, L = d.magnitude;
        if (L < R) p = L > 1e-6f ? q + d * (R / L) : q + Vector3.back * R;
    }
    static float Pen(Vector3 p, Cap cp, float r) { Seg(cp, out var a, out var b); var q = Closest(p, a, b); return Mathf.Max(0, cp.r + r - (p - q).magnitude - .001f); }
}
