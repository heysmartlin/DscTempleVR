// 全剧排练 · 运行时播放器：一场一个（ZWnn），挂在「排练_xxxx/ZWnn …」组上。
// 按 planu.json 的时间轴驱动本场人物：走位（梯形速度、地面射线）、待机/本句动作/走路三层混合、心情、逐帧口型、视线；
// 每句配音在说话人头部的 3D 声源上播放。DscRig16（脚 IK/平衡/视线）、DscRig16Late（次级动力学/表情）照常工作。
// Play 模式：勾 autoPlay 或由 DscRehearsalDirector 依次开场。编辑器批处理（DscRehearsal.Batch）手动推进时间出图。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DscRh
{
    [Serializable] public class JClip { public string clip; public float t0, len, s0; }
    [Serializable] public class JLine { public int no, lookKind; public string actor, text, lookActor, wav; public float t0, t1, yaw, lx, lz, w0, w1, fx, fz, tx, tz, wdur; public bool walk, down, offstage; public JClip[] clips; public string[] moodK; public float[] moodV; public float[] vis; }
    [Serializable] public class JStart { public string jk; public float x, z, yaw; }
    [Serializable] public class JScene { public string no, id, title; public float sx, sz, sface, y0, dur; public string[] cast; public JStart[] start; public JLine[] lines; }
    [Serializable] public class JActor { public string jk, name; public float scale = 1f, height; }
    [Serializable] public class JPlan { public float fps; public string idle; public string[] walk; public JActor[] actors; public JScene[] scenes; }
}

public class DscRehearsalPlayer : MonoBehaviour
{
    [Serializable]
    public class Actor
    {
        public string jk, name;
        public Transform root, model;
        public DscRig16 rig;
        public float walkSpeed = 1.2f, yawOffset;
        public Transform headT; public Vector3 hUpL, hFwdL;      // 静止姿势（绑定姿势）下头骨里的「上」「前」，用来扶正歪头
        public List<AnimationClip> clips = new List<AnimationClip>();
        public AudioSource voice;
        [NonSerialized] public DscRig16Late late;
        [NonSerialized] public Dictionary<string, AnimationClip> byName;
        [NonSerialized] public Transform[] bones; [NonSerialized] public Vector3[] ap; [NonSerialized] public Quaternion[] ar;
        [NonSerialized] public List<DscRh.JLine> lines;
        [NonSerialized] public bool visible; [NonSerialized] public float yaw, groundY; [NonSerialized] public Vector3 pos;
        [NonSerialized] public HashSet<string> moods;
        [NonSerialized] public int idleSeed;
    }

    public TextAsset plan;
    public string sceneNo;
    public List<Actor> actors = new List<Actor>();
    public List<AudioClip> lineAudio = new List<AudioClip>();   // 和本场 lines 一一对应（没配音的是空）
    public Transform visitor;                                    // 空 = Camera.main
    public bool autoPlay, loop;
    public float time;
    public bool finished;

    [NonSerialized] DscRh.JPlan P; [NonSerialized] DscRh.JScene S; [NonSerialized] bool ready;
    [NonSerialized] DscRh.JLine lastSpeak; [NonSerialized] int nextAudio;
    public DscRh.JScene Scene => S;
    public DscRh.JPlan Plan => P;
    public float Duration => S != null ? S.dur : 0f;

    // 地面：宗祠建筑网格（Temple 下 bt_/bv_）本身没有碰撞体，第一次用时临时补 MeshCollider（不存盘）。
    // 射线从 y0（场次的搜索顶，3.2 m，屋檐以下）往下，取第一个朝上的面；跳过人物自己的胶囊。
    static bool collidersReady;
    public static int EnsureColliders()
    {
        if (collidersReady) return 0; collidersReady = true; int n = 0;
        var troot = GameObject.Find("Temple");
        if (troot) foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
            {
                var nm = mf.name; if (!(nm.StartsWith("bt_") || nm.StartsWith("bv_"))) continue;
                if (!mf.sharedMesh || mf.GetComponent<Collider>()) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.hideFlags = HideFlags.DontSave; n++;
            }
        Physics.SyncTransforms();
        return n;
    }
    public static float Ground(float x, float z, float top)
    {
        EnsureColliders();
        var org = new Vector3(x, top, z); float remain = 8f;
        for (int k = 0; k < 12 && remain > 0f; k++)
        {
            if (!Physics.Raycast(org, Vector3.down, out var h, remain, ~0, QueryTriggerInteraction.Ignore)) break;
            if (h.normal.y > 0.6f && !h.collider.GetComponentInParent<DscRig16>()) return h.point.y;
            float ny = h.point.y - 0.004f; remain -= org.y - ny; org.y = ny;
        }
        return top;
    }
    static Transform FindDeep(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; } return null; }

    public bool Prepare()
    {
        if (ready) return true;
        if (!plan) return false;
        P = JsonUtility.FromJson<DscRh.JPlan>(plan.text);
        S = Array.Find(P.scenes, s => s.no == sceneNo);
        if (S == null) return false;
        foreach (var a in actors)
        {
            if (!a.model) continue;
            var an = a.model.GetComponent<Animator>(); if (an) an.enabled = false;
            a.byName = new Dictionary<string, AnimationClip>(); foreach (var c in a.clips) if (c) a.byName[c.name] = c;
            var hip = FindDeep(a.model, "pelvis");
            a.bones = hip ? hip.GetComponentsInChildren<Transform>(true) : new Transform[0];
            a.ap = new Vector3[a.bones.Length]; a.ar = new Quaternion[a.bones.Length];
            a.lines = new List<DscRh.JLine>(); foreach (var l in S.lines) if (l.actor == a.jk) a.lines.Add(l);
            a.visible = a.lines.Count == 0 || a.lines.Exists(l => !l.offstage);
            var st = Array.Find(S.start, s => s.jk == a.jk);
            a.pos = st != null ? new Vector3(st.x, 0, st.z) : a.root.position; a.yaw = st != null ? st.yaw : a.root.eulerAngles.y;
            a.groundY = Ground(a.pos.x, a.pos.z, S.y0); a.pos.y = a.groundY;
            a.root.SetPositionAndRotation(a.pos, Quaternion.Euler(0, a.yaw, 0));
            a.moods = new HashSet<string>(); foreach (var l in a.lines) if (l.moodK != null) foreach (var k in l.moodK) a.moods.Add(k);
            a.idleSeed = Mathf.Abs(a.jk.GetHashCode()) % 7;
            if (!a.rig) a.rig = a.model.GetComponent<DscRig16>();
            if (a.rig && !a.rig.ok) a.rig.Bind();
            a.late = a.model.GetComponent<DscRig16Late>();
            a.root.gameObject.SetActive(a.visible);
        }
        time = 0; nextAudio = 0; lastSpeak = null; finished = false; ready = true;
        return true;
    }

    public void Restart() { ready = false; Prepare(); }

    void OnEnable() { if (Application.isPlaying && autoPlay) Restart(); }
    void Update()
    {
        if (!Application.isPlaying || !ready || finished) return;
        float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, .05f);
        time += dt;
        if (time > Duration) { if (loop) Restart(); else { finished = true; return; } }
        Evaluate(time, dt, true);
    }

    public Vector3 VisitorPos => visitor ? visitor.position : (Camera.main ? Camera.main.transform.position : new Vector3(S.sx, S.y0 + 1.6f, S.sz));

    public DscRh.JLine Speaking(float t)
    {
        foreach (var a in actors) if (a.lines != null) foreach (var l in a.lines) if (!string.IsNullOrEmpty(l.wav) && t >= l.t0 && t < l.t0 + l.wdur + .1f) return l;
        return null;
    }
    public DscRh.JLine LastSpeaker => lastSpeak;
    public Actor Find(string jk) => actors.Find(x => x.jk == jk);

    /// 本场在时刻 t 的姿势/表情/视线（不做 DscRig16.Tick：Play 模式由它们自己的 LateUpdate 做，批处理由调用者做）
    public void Evaluate(float t, float dt, bool audio)
    {
        if (!Prepare()) return;
        var sp = Speaking(t); if (sp != null) lastSpeak = sp;
        if (audio && Application.isPlaying)
            while (nextAudio < S.lines.Length && S.lines[nextAudio].t0 <= t)
            {
                var l = S.lines[nextAudio]; var clip = nextAudio < lineAudio.Count ? lineAudio[nextAudio] : null; var a = Find(l.actor);
                if (clip && a != null && a.voice) a.voice.PlayOneShot(clip, l.offstage ? .55f : 1f);
                nextAudio++;
            }
        var vis = VisitorPos;
        foreach (var a in actors) Drive(a, t, dt, vis, sp);
    }

    static float Ramp(float t, float a, float b, float fin, float fout)
    {
        if (t <= a || t >= b) return 0;
        return Mathf.SmoothStep(0, 1, Mathf.Min(1, (t - a) / Mathf.Max(1e-3f, fin), (b - t) / Mathf.Max(1e-3f, fout)));
    }
    static float WalkFrac(float u, float T)   // 梯形速度：起步/停步各 0.35 s
    {
        const float r = .35f; if (T < 2 * r + .05f) return Mathf.SmoothStep(0, 1, u / T);
        float v = 1f / (T - r);
        if (u < r) return .5f * v * u * u / r;
        if (u < T - r) return v * (u - r * .5f);
        float q = T - u; return 1f - .5f * v * q * q / r;
    }

    // 扶正歪头：动作捕捉片段里头常带侧倾（GEM-X 头部估计偏），切换片段时更明显。
    // 每帧按绑定姿势的头部「上」方向量头相对世界的侧倾，保留 ±6° 的自然歪头，超出部分转回去（低头/仰头不动）。
    static void LevelHead(Actor a)
    {
        var h = a.headT; if (!h || a.hUpL == Vector3.zero || a.hFwdL == Vector3.zero) return;
        var fw = h.TransformDirection(a.hFwdL); if (Mathf.Abs(fw.y) > .85f) return;   // 深低头/仰头时侧倾没意义
        var wu = Vector3.ProjectOnPlane(Vector3.up, fw); var pu = Vector3.ProjectOnPlane(h.TransformDirection(a.hUpL), fw);
        if (wu.sqrMagnitude < 1e-4f || pu.sqrMagnitude < 1e-4f) return;
        float roll = Vector3.SignedAngle(pu, wu, fw), corr = roll - Mathf.Clamp(roll, -6f, 6f);
        if (Mathf.Abs(corr) > .01f) h.rotation = Quaternion.AngleAxis(corr, fw) * h.rotation;
    }

    readonly List<(AnimationClip c, float t, float w)> layers = new List<(AnimationClip, float, float)>();
    static void Pose(Actor a, List<(AnimationClip c, float t, float w)> L, string idleName)
    {
        float acc = 0;
        foreach (var (c, t, w) in L)
        {
            if (!c || w < 1e-3f) continue;
            bool lp = c.isLooping && (c.name == idleName || c.name == "RB-walk_loop");   // 只有待机/走路循环，其余动作只做一次
            c.SampleAnimation(a.model.gameObject, lp ? Mathf.Repeat(t, c.length) : Mathf.Clamp(t, 0, c.length));
            if (acc <= 0) { for (int i = 0; i < a.bones.Length; i++) { a.ap[i] = a.bones[i].localPosition; a.ar[i] = a.bones[i].localRotation; } acc = w; continue; }
            float k = w / (acc + w); acc += w;
            for (int i = 0; i < a.bones.Length; i++) { a.ap[i] = Vector3.Lerp(a.ap[i], a.bones[i].localPosition, k); a.ar[i] = Quaternion.Slerp(a.ar[i], a.bones[i].localRotation, k); }
        }
        if (acc > 0) for (int i = 0; i < a.bones.Length; i++) { a.bones[i].localPosition = a.ap[i]; a.bones[i].localRotation = a.ar[i]; }
    }

    void Drive(Actor a, float t, float dt, Vector3 visitorPos, DscRh.JLine speak)
    {
        if (!a.visible || !a.rig || !a.rig.ok || a.lines == null) return;
        DscRh.JLine cur = null; foreach (var l in a.lines) { float s = l.walk ? Mathf.Min(l.w0, l.t0) : l.t0; if (s <= t) cur = l; }
        float desiredYaw = a.yaw; bool walking = false; float walkW = 0;
        if (cur != null)
        {
            if (cur.walk && t < cur.w1)
            {
                var from = new Vector3(cur.fx, 0, cur.fz); var to = new Vector3(cur.tx, 0, cur.tz);
                float T = cur.w1 - cur.w0, u = Mathf.Clamp(t - cur.w0, 0, T);
                var p = Vector3.Lerp(from, to, WalkFrac(u, T)); a.pos.x = p.x; a.pos.z = p.z;
                var d = to - from; desiredYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; walking = true;
                walkW = Ramp(t, cur.w0, cur.w1, .3f, .35f);
            }
            else { a.pos.x = cur.tx; a.pos.z = cur.tz; desiredYaw = cur.yaw; }
        }
        float ty = Ground(a.pos.x, a.pos.z, S.y0); a.groundY = Mathf.Lerp(a.groundY, ty, 1f - Mathf.Exp(-dt * 12f)); a.pos.y = a.groundY;
        a.yaw = Mathf.MoveTowardsAngle(a.yaw, desiredYaw, (walking ? 360f : 150f) * dt);
        a.root.SetPositionAndRotation(a.pos, Quaternion.Euler(0, a.yaw, 0));

        // 动作层：待机 + 本句片段 + 走路
        if (a.late) a.late.PreAnim();
        layers.Clear(); float lineW = 0;
        foreach (var l in a.lines)
        {
            if (l.clips == null) continue;
            foreach (var c in l.clips)
            {
                if (!a.byName.TryGetValue(c.clip, out var ac)) continue;
                float s0 = l.t0 + c.t0, s1 = s0 + c.len; float w = Ramp(t, s0 - .25f, s1 + .25f, .35f, .35f);
                if (w <= 0) continue;
                layers.Add((ac, c.s0 + (t - s0), w)); lineW = Mathf.Max(lineW, w);
            }
        }
        if (a.byName.TryGetValue(P.idle, out var idle)) layers.Insert(0, (idle, t + a.idleSeed, Mathf.Max(1f - lineW, .001f)));
        if (walkW > 0 && a.byName.TryGetValue("RB-walk_loop", out var wl))
        {
            for (int i = 0; i < layers.Count; i++) layers[i] = (layers[i].c, layers[i].t, layers[i].w * (1 - walkW));
            float spd = new Vector2(cur.tx - cur.fx, cur.tz - cur.fz).magnitude / Mathf.Max(.3f, cur.w1 - cur.w0 - .35f);
            layers.Add((wl, (t - cur.w0) * Mathf.Clamp(spd / a.walkSpeed, .6f, 1.5f), walkW));
        }
        Pose(a, layers, P.idle);
        LevelHead(a);

        // 心情 + 口型
        bool mine = cur != null && t >= cur.t0 && t < cur.t1 + .4f;
        foreach (var k in a.moods)
        {
            float v = 0;
            if (mine && cur.moodK != null) for (int i = 0; i < cur.moodK.Length; i++) if (cur.moodK[i] == k) v = cur.moodV[i];
            a.rig.SetMood(k, v);
        }
        float o0 = 0, aa = 0, e = 0, o = 0, u_ = 0, mbp = 0;
        if (cur != null && !string.IsNullOrEmpty(cur.wav) && !cur.offstage && cur.vis != null)
        {
            int f = Mathf.FloorToInt((t - cur.t0) * P.fps);
            if (f >= 0 && (f + 1) * 6 <= cur.vis.Length) { int b = f * 6; o0 = cur.vis[b]; aa = cur.vis[b + 1]; e = cur.vis[b + 2]; o = cur.vis[b + 3]; u_ = cur.vis[b + 4]; mbp = cur.vis[b + 5]; }
        }
        a.rig.Speak(o0 > .06f ? Mathf.Clamp01(.35f + o0) : 0f);
        a.rig.Viseme("V_AA", aa); a.rig.Viseme("V_E", e * .7f); a.rig.Viseme("V_I", e * .35f); a.rig.Viseme("V_O", o); a.rig.Viseme("V_U", u_); a.rig.Viseme("V_MBP", mbp);

        // 视线：说话的人按剧本看（游客/某人/某点）；其他人看说话的人；没人说话时看上一个说话的人
        Vector3 look = visitorPos;
        var who = speak ?? lastSpeak;
        if (who != null && who.actor == a.jk && mine)
        {
            if (who.lookKind == 2) { var x = Find(who.lookActor); if (x != null && x.visible && x.rig && x.rig.ok) look = x.rig.head.position; }
            else if (who.lookKind == 3) look = new Vector3(who.lx, a.groundY + 1.3f, who.lz);
        }
        else if (who != null && who.actor != a.jk)
        {
            var x = Find(who.actor); if (x != null && x.visible && x.rig && x.rig.ok) look = x.rig.head.position;
        }
        if (mine && cur.down) look = a.rig.head.position + a.root.forward * .8f + Vector3.down * 1.1f;
        a.rig.LookAt(look, 1f, .3f, 1);
    }
}
