// 世昌拨珠（12-16）：按珠算口诀把加法拆成一笔一笔的指法，右手伸到该档、手指照指法动，珠子在指尖碰到时才走。
//   指法：拇指上推下珠；食指下拨下珠；食指拨上珠靠梁（下五）/离梁（去五）；"上下"拇指食指双合；"上几去五"双分。
//   多位数从高位到低位一档一档加，满十先在本档"去"、再到左档"进一"（和 DscKoujue.Seq 念法一致）。
//   每句口诀开头放少年世昌的口诀配音（SPY048–073），默认等这句念完再拨下一句。
// 用法：PlayAdd(加数) / PlaySet(数) / PlayClear()；人物骨架用项目自绑的 UE 骨名（upperarm_r、index_01_r…）。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscAbacusFinger : MonoBehaviour
    {
        public DscAbacus abacus;
        [Tooltip("人物根：骨骼在它下面（UE 骨名）")] public Transform character;
        public AudioSource voice;
        [Serializable] public class KjClip { public string text; public AudioClip clip; }
        public List<KjClip> kjClips = new List<KjClip>();
        public bool rightHand = true;
        [Tooltip("手从上一处移到这一档")] public float travelTime = 0.28f;
        [Tooltip("指尖拨珠")] public float strokeTime = 0.24f;
        public float settleTime = 0.1f, blendTime = 0.35f, liftHeight = 0.03f;
        [Tooltip("手指朝前下倾的角度")] public float fingerTilt = 30f;
        public bool waitVoice = true;
        public float voiceGap = 0.15f;

        public enum Kind { ThumbUp, IndexLowerDown, IndexUpperDown, IndexUpperUp, Pinch, Split }
        [Serializable] public class Stroke { public int col, from, to; public Kind kind; public string kj; }
        public readonly List<Stroke> queue = new List<Stroke>();
        public bool Busy => queue.Count > 0 || cur != null;
        public event Action<string, float> onKoujue;      // 口诀, 内部时钟（离线测试混音用）
        public event Action<Stroke, float> onStroke;      // 指尖碰珠的时刻
        public float clock;
        [NonSerialized] public float lastTipError;        // 拨珠时指尖离接触点的距离（米），测试看

        // ================= 计划：口诀 → 指法 =================
        static int Up(int d) => d >= 5 ? 1 : 0;
        static int Lo(int d) => d % 5;
        void AddChange(int col, int from, int to, string kj)
        {
            int du = Up(to) - Up(from), dl = Lo(to) - Lo(from); bool first = true;
            void S(Kind k, int f, int t) { queue.Add(new Stroke { col = col, from = f, to = t, kind = k, kj = first ? kj : null }); first = false; }
            if (du > 0 && dl > 0) S(Kind.Pinch, from, to);
            else if (du < 0 && dl > 0) S(Kind.Split, from, to);
            else if (du > 0 && dl < 0) { S(Kind.IndexUpperDown, from, from + 5); S(Kind.IndexLowerDown, from + 5, to); }
            else if (du < 0 && dl < 0) { S(Kind.IndexLowerDown, from, from + dl); S(Kind.IndexUpperUp, from + dl, to); }
            else if (du > 0) S(Kind.IndexUpperDown, from, to);
            else if (du < 0) S(Kind.IndexUpperUp, from, to);
            else if (dl > 0) S(Kind.ThumbUp, from, to);
            else if (dl < 0) S(Kind.IndexLowerDown, from, to);
        }
        int[] Board()
        {
            int n = abacus.columns; var d = new int[n + 1];
            for (int c = 1; c <= n; c++) d[c] = Mathf.Min(9, abacus.Digit(c));
            if (cur != null && !applied) d[cur.col] = cur.to;               // 正在拨和排着队的笔画先算上
            foreach (var s in queue) d[s.col] = s.to;
            return d;
        }
        /// <summary>在盘上现有数的基础上加 b，按口诀一档一档拨。</summary>
        public void PlayAdd(long b)
        {
            if (!abacus || b <= 0) return;
            int n = abacus.columns; var d = Board(); var bd = new List<int>();
            for (long m = b; m > 0; m /= 10) bd.Add((int)(m % 10));
            void Carry(int c)
            {
                if (c < 1) return;
                string kj = (d[c] == 9 || d[c] % 5 == 4) ? DscKoujue.One(d[c], 1) : null;
                int nv = d[c] + 1;
                if (nv <= 9) { AddChange(c, d[c], nv, kj); d[c] = nv; }
                else { AddChange(c, d[c], 0, kj); d[c] = 0; Carry(c - 1); }
            }
            for (int k = bd.Count - 1; k >= 0; k--)
            {
                int x = bd[k], c = n - k; if (x == 0 || c < 1) continue;
                string kj = DscKoujue.One(d[c], x); int nv = d[c] + x;
                if (nv <= 9) { AddChange(c, d[c], nv, kj); d[c] = nv; }
                else { AddChange(c, d[c], nv - 10, kj); d[c] = nv - 10; Carry(c - 1); }
            }
        }
        /// <summary>见数打数：从左往右把每一档拨成 v 的这一位。</summary>
        public void PlaySet(long v)
        {
            if (!abacus) return;
            int n = abacus.columns; var d = Board(); var t = new int[n + 1];
            for (int c = n; c >= 1; c--) { t[c] = (int)(v % 10); v /= 10; }
            for (int c = 1; c <= n; c++) if (d[c] != t[c]) AddChange(c, d[c], t[c], null);
        }
        public void PlayClear() => PlaySet(0);
        public void Stop() { queue.Clear(); cur = null; }

        // ================= 执行 =================
        Stroke cur; float t; int phase; bool applied; float voiceWait, idleT;
        Vector3 fromPos, startC, endC; bool haveFrom; float weight;
        public void Tick(float dt)
        {
            clock += dt;
            if (voiceWait > 0f) voiceWait -= dt;
            if (cur == null && queue.Count > 0 && !(queue[0].kj != null && waitVoice && voiceWait > 0f))
            {
                cur = queue[0]; queue.RemoveAt(0); phase = 0; t = 0f; applied = false;
                Contact(cur, out startC, out endC);
                if (!haveFrom) { fromPos = startC + Normal() * liftHeight * 3f; haveFrom = true; }
                if (cur.kj != null) Say(cur.kj);
            }
            if (cur != null)
            {
                t += dt; idleT = 0f;
                float dur = phase == 0 ? travelTime : phase == 1 ? strokeTime : settleTime;
                if (phase == 1 && !applied && t >= strokeTime * 0.35f) { abacus.SetDigit(cur.col, cur.to); applied = true; onStroke?.Invoke(cur, clock); }
                if (t >= dur)
                {
                    t -= dur; phase++;
                    if (phase > 2) { if (!applied) abacus.SetDigit(cur.col, cur.to); fromPos = TipTarget(); cur = null; }
                }
            }
            else { idleT += dt; if (holdWhenIdle && haveFrom && idleT > 0.8f && inited) fromPos = Vector3.MoveTowards(fromPos, Home(), 0.25f * dt); }
            weight = Mathf.MoveTowards(weight, (cur != null || queue.Count > 0 || idleT < 0.6f || holdWhenIdle) && haveFrom ? 1f : 0f, dt / Mathf.Max(0.01f, blendTime));
            leanCur = Mathf.MoveTowards(leanCur, leanWant, 45f * dt);
            if (weight <= 0f) haveFrom = false;
        }
        void Say(string kj)
        {
            AudioClip clip = null;
            foreach (var k in kjClips) if (k.text == kj) { clip = k.clip; break; }
            if (!speak) { onKoujue?.Invoke(kj, clock); return; }
            if (clip && voice && Application.isPlaying) voice.PlayOneShot(clip);
            voiceWait = (clip ? clip.length : 0.7f) + voiceGap;
            onKoujue?.Invoke(kj, clock);
        }
        protected virtual void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }
        protected virtual void LateUpdate() { if (Application.isPlaying) Apply(); }

        // ================= 算盘几何 =================
        DscAbacus.Bead BeadOf(int col, bool upper, int order)
        {
            foreach (var b in abacus.beads) if (b.col == col && b.upper == upper && b.order == order) return b;
            return null;
        }
        static Vector3 W(DscAbacus.Bead b, bool active) => b.t.parent ? b.t.parent.TransformPoint(active ? b.activeLocal : b.restLocal) : (active ? b.activeLocal : b.restLocal);
        /// <summary>盘面法线（朝上）。</summary>
        public Vector3 Normal()
        {
            var a = BeadOf(1, false, 1); var c = BeadOf(abacus.columns, false, 1); var u = BeadOf(1, true, 1);
            if (a == null || c == null || u == null) return Vector3.up;
            var n = Vector3.Cross(W(c, false) - W(a, false), W(u, false) - W(a, false)).normalized;
            return Vector3.Dot(n, Vector3.up) < 0f ? -n : n;
        }
        /// <summary>从下珠指向上珠（拨珠人看过去是往前）。</summary>
        public Vector3 RodFar()
        {
            var a = BeadOf(1, false, 1); var u = BeadOf(1, true, 1);
            return a == null || u == null ? Vector3.forward : (W(u, false) - W(a, false)).normalized;
        }
        float Thick()
        {
            var a = BeadOf(1, false, 1); var b = BeadOf(1, false, 2);
            return a != null && b != null ? Vector3.Distance(W(a, false), W(b, false)) : 0.012f;
        }
        void Contact(Stroke s, out Vector3 a, out Vector3 b)
        {
            float h = Thick() * 0.5f; var up = Normal() * h * 0.8f; DscAbacus.Bead bd; Vector3 tb;
            switch (s.kind)
            {
                case Kind.ThumbUp:                   // 最外一颗要动的下珠，从外侧往梁推
                    bd = BeadOf(s.col, false, Lo(s.to)); tb = (W(bd, true) - W(bd, false)).normalized;
                    a = W(bd, false) - tb * h + up; b = a + (W(bd, true) - W(bd, false)); return;
                case Kind.IndexLowerDown:            // 离梁最近的一颗要动的下珠，从梁那侧往外拨
                    bd = BeadOf(s.col, false, Lo(s.to) + 1); tb = (W(bd, true) - W(bd, false)).normalized;
                    a = W(bd, true) + tb * h + up; b = a + (W(bd, false) - W(bd, true)); return;
                case Kind.IndexUpperDown:
                case Kind.Pinch:                     // 上珠从外侧往梁拨
                    bd = BeadOf(s.col, true, 1); tb = (W(bd, true) - W(bd, false)).normalized;
                    a = W(bd, false) - tb * h + up; b = a + (W(bd, true) - W(bd, false)); return;
                default:                             // 上珠从梁那侧往外拨
                    bd = BeadOf(s.col, true, 1); tb = (W(bd, true) - W(bd, false)).normalized;
                    a = W(bd, true) + tb * h + up; b = a + (W(bd, false) - W(bd, true)); return;
            }
        }
        bool ThumbLeads(Stroke s) => s.kind == Kind.ThumbUp;
        Vector3 TipTarget()
        {
            if (cur == null) return fromPos;
            var lift = Normal() * liftHeight;
            if (phase == 0)
            {
                float u = Mathf.Clamp01(t / travelTime);
                if (u < 0.7f) { float v = Smooth(u / 0.7f); return Vector3.Lerp(fromPos, startC + lift, v) + Normal() * Mathf.Sin(v * Mathf.PI) * liftHeight; }
                return Vector3.Lerp(startC + lift, startC, Smooth((u - 0.7f) / 0.3f));
            }
            if (phase == 1) return Vector3.Lerp(startC, endC, Smooth(Mathf.Clamp01(t / strokeTime)));
            return Vector3.Lerp(endC, endC + lift * 0.6f, Smooth(Mathf.Clamp01(t / settleTime)));
        }
        static float Smooth(float x) => x * x * (3f - 2f * x);

        // ================= 骨架 =================
        static readonly string[] FING = { "index", "middle", "ring", "pinky", "thumb" };
        class BoneRest { public Transform t; public Quaternion restLocal; public Vector3 axis, axis2, axis3; }
        readonly Dictionary<string, BoneRest> fb = new Dictionary<string, BoneRest>();
        class Arm { public Transform upper, lower, hand; public Quaternion handRestRoot; public Vector3 fRestRoot, nRestRoot; public float sideSign; }
        Arm main, other; Transform tipIndex, tipThumb; Vector3 tipIndexLocal, tipThumbLocal;
        Transform[] spine; Transform pelvis;
        [System.NonSerialized] public float lastReach;
        Vector3 rightRoot; bool inited;
        [Header("人物（教客人时）")]
        [Tooltip("没在拨珠时右手也搭在算盘个位上方（不放回动画姿势）")] public bool holdWhenIdle;
        [Tooltip("另一只手平放在这里（柜台上）；空 = 不管")] public Transform otherHandRest;
        [Tooltip("够不着时弯腰，最多几度")] public float maxLean = 32f;
        [Tooltip("念口诀出声；false = 只拨不念（和客人比赛时）")] public bool speak = true;
        float leanCur, leanWant;
        [Tooltip("姿势每帧由外部采样（离线测试）；运行时有 Animator 就自动算")] public bool externalPose;
        Animator animtr; Transform[] baseT; Quaternion[] baseQ;
        public bool PoseFresh => externalPose || (Application.isPlaying && animtr && animtr.isActiveAndEnabled);
        string S => rightHand ? "_r" : "_l";
        Transform Find(string n) { foreach (var x in character.GetComponentsInChildren<Transform>(true)) if (x.name == n) return x; return null; }
        public bool Init()
        {
            if (inited) return true;
            if (!character || !abacus) return false;
            pelvis = Find("pelvis"); spine = new[] { Find("spine_01"), Find("spine_02"), Find("spine_03") };
            var bind = new Dictionary<Transform, Matrix4x4>();
            foreach (var smr in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bp = smr.sharedMesh ? smr.sharedMesh.bindposes : null; if (bp == null) continue;
                for (int i = 0; i < smr.bones.Length && i < bp.Length; i++)
                    if (smr.bones[i] && !bind.ContainsKey(smr.bones[i])) bind[smr.bones[i]] = smr.transform.localToWorldMatrix * bp[i].inverse;
            }
            Vector3 P(Transform x) => x && bind.TryGetValue(x, out var m) ? (Vector3)m.GetColumn(3) : x ? x.position : Vector3.zero;
            Quaternion Q(Transform x) => x && bind.TryGetValue(x, out var m) ? m.rotation : x ? x.rotation : Quaternion.identity;
            var cr = Quaternion.Inverse(character.rotation);
            Arm MakeArm(string s)
            {
                var r = new Arm { upper = Find("upperarm" + s), lower = Find("lowerarm" + s), hand = Find("hand" + s) };
                if (!r.upper || !r.lower || !r.hand) return null;
                Transform B2(string f, int k) => Find(f + "_0" + k + s);
                var across = P(B2("index", 1)) - P(B2("pinky", 1)); var along = P(B2("middle", 3)) - P(B2("middle", 1));
                var n = Vector3.Cross(across, along).normalized;
                if (Vector3.Dot(n, P(pelvis) - P(r.hand)) < 0f) n = -n;                       // 掌心朝身体（A 姿势）
                r.handRestRoot = cr * Q(r.hand); r.nRestRoot = cr * n; r.fRestRoot = cr * (P(B2("middle", 1)) - P(r.hand)).normalized;
                return r;
            }
            main = MakeArm(S); other = MakeArm(rightHand ? "_l" : "_r");
            if (main == null) { Debug.LogWarning("DscAbacusFinger：找不到手臂骨"); return false; }
            Transform B(string f, int k) => Find(f + "_0" + k + S);
            {
                var across = P(B("index", 1)) - P(B("pinky", 1)); var along = P(B("middle", 3)) - P(B("middle", 1));
                var n = Vector3.Cross(across, along).normalized;
                if (Vector3.Dot(n, P(pelvis) - P(main.hand)) < 0f) n = -n;
                var pdir = (P(B("pinky", 1)) - P(B("index", 1))).normalized;
                foreach (var f in FING)
                    for (int k = 1; k <= 3; k++)
                    {
                        var x = B(f, k); if (!x) continue;
                        var par = x.parent; var r = new BoneRest { t = x, restLocal = Quaternion.Inverse(Q(par)) * Q(x) };
                        var nxt = k < 3 ? B(f, k + 1) : null;
                        var dir = nxt ? (P(nxt) - P(x)).normalized : (P(x) - P(B(f, k - 1))).normalized;
                        var inv = Quaternion.Inverse(Q(x));
                        if (f != "thumb") { r.axis = inv * Vector3.Cross(dir, n).normalized; r.axis2 = inv * n; }
                        else if (k == 1) { r.axis = inv * Vector3.Cross(dir, n).normalized; r.axis2 = inv * Vector3.Cross(dir, pdir).normalized; }
                        else r.axis = inv * Vector3.Cross(dir, (n + pdir).normalized).normalized;
                        fb[f + k] = r;
                    }
            }
            Vector3 TipLocal(string f, out Transform t3)
            {
                t3 = B(f, 3); var t2 = B(f, 2); if (!t3 || !t2) return Vector3.zero;
                var d = P(t3) - P(t2); return Quaternion.Inverse(Q(t3)) * (d * 0.9f);
            }
            tipIndexLocal = TipLocal("index", out tipIndex); tipThumbLocal = TipLocal("thumb", out tipThumb);
            rightRoot = cr * (other != null ? (rightHand ? P(main.upper) - P(other.upper) : P(other.upper) - P(main.upper)).normalized : character.right);
            if (holdWhenIdle) { fromPos = Home(); haveFrom = true; }
            animtr = character.GetComponentInChildren<Animator>();
            var bl = new List<Transform>(); foreach (var x in spine) if (x) bl.Add(x);
            foreach (var a in new[] { main, other }) if (a != null) { bl.Add(a.upper); bl.Add(a.lower); bl.Add(a.hand); }
            foreach (var n in new[] { "neck_01", "head" }) { var x = Find(n); if (x) bl.Add(x); }
            baseT = bl.ToArray(); baseQ = baseT.Select(x => x.localRotation).ToArray();
            inited = true; return true;
        }
        /// <summary>空闲时手搭的位置：个位下珠上方。</summary>
        public Vector3 Home()
        {
            var b = BeadOf(abacus.columns - 1, false, 3);
            return (b != null ? W(b, false) : abacus.transform.position) + Normal() * (liftHeight * 2.5f);
        }

        // 手型：四指 (指根, 中节, 末节)、拇指 (向掌心, 向小指, 中节, 末节)
        struct Pose { public Vector3 idx, oth; public Vector4 th; }
        static Pose Mk(Vector3 idx, Vector4 th) => new Pose { idx = idx, oth = new Vector3(60, 80, 45), th = th };
        static readonly Pose Ready = Mk(new Vector3(12, 18, 10), new Vector4(25, 12, 22, 15));
        static Pose Lerp(Pose a, Pose b, float u) => new Pose { idx = Vector3.Lerp(a.idx, b.idx, u), oth = Vector3.Lerp(a.oth, b.oth, u), th = Vector4.Lerp(a.th, b.th, u) };
        static void Ends(Kind k, out Pose a, out Pose b)
        {
            Vector4 thIn = new Vector4(28, 14, 38, 30), thOut = new Vector4(28, 14, 8, 2);
            switch (k)
            {
                case Kind.ThumbUp: a = Mk(new Vector3(2, 8, 6), thIn); b = Mk(new Vector3(2, 8, 6), thOut); return;
                case Kind.IndexLowerDown: a = Mk(new Vector3(6, 10, 6), Ready.th); b = Mk(new Vector3(38, 48, 26), Ready.th); return;
                case Kind.IndexUpperDown: a = Mk(new Vector3(6, 10, 6), Ready.th); b = Mk(new Vector3(30, 40, 22), Ready.th); return;
                case Kind.IndexUpperUp: a = Mk(new Vector3(30, 40, 22), Ready.th); b = Mk(new Vector3(0, 4, 2), Ready.th); return;
                case Kind.Pinch: a = Mk(new Vector3(6, 10, 6), thIn); b = Mk(new Vector3(30, 40, 22), thOut); return;
                default: a = Mk(new Vector3(30, 40, 22), thIn); b = Mk(new Vector3(0, 4, 2), thOut); return;
            }
        }
        Pose CurPose()
        {
            if (cur == null) return Ready;
            Ends(cur.kind, out var a, out var b);
            if (phase == 0) return Lerp(Ready, a, Smooth(Mathf.Clamp01(t / travelTime)));
            if (phase == 1) return Lerp(a, b, Smooth(Mathf.Clamp01(t / strokeTime)));
            return Lerp(b, Ready, Smooth(Mathf.Clamp01(t / settleTime)));
        }
        void SetFinger(string f, Vector3 ang)
        {
            for (int k = 1; k <= 3; k++)
                if (fb.TryGetValue(f + k, out var r)) r.t.localRotation = r.restLocal * Quaternion.AngleAxis(ang[k - 1], r.axis);
        }
        void SetThumb(Vector4 th)
        {
            if (fb.TryGetValue("thumb1", out var r1)) r1.t.localRotation = r1.restLocal * Quaternion.AngleAxis(th.x, r1.axis) * Quaternion.AngleAxis(th.y, r1.axis2);
            if (fb.TryGetValue("thumb2", out var r2)) r2.t.localRotation = r2.restLocal * Quaternion.AngleAxis(th.z, r2.axis);
            if (fb.TryGetValue("thumb3", out var r3)) r3.t.localRotation = r3.restLocal * Quaternion.AngleAxis(th.w, r3.axis);
        }
        /// <summary>手掌朝下、四指朝 fDir 时这只手的世界旋转。</summary>
        Quaternion PalmDown(Arm arm, Vector3 fDir, Vector3 nrm)
        {
            var cr = character.rotation;
            var rest = Quaternion.LookRotation(cr * arm.fRestRoot, cr * arm.nRestRoot);
            return Quaternion.LookRotation(fDir, -nrm) * Quaternion.Inverse(rest) * (cr * arm.handRestRoot);
        }
        /// <summary>两节 IK：手腕到 wrist，手转成 handRot；肘往下、往外、略往后。返回伸展比。</summary>
        float TwoBone(Arm arm, Vector3 wrist, Quaternion handRot, Vector3 outward)
        {
            Vector3 a = arm.upper.position;
            float la = (arm.lower.position - a).magnitude, lb = (arm.hand.position - arm.lower.position).magnitude;
            var at = wrist - a; float reach = at.magnitude / (la + lb);
            float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + 1e-4f, la + lb - 1e-4f); var dir = at.normalized;
            var fwd = Vector3.Cross(character.rotation * rightRoot, Vector3.up).normalized;
            var pole = -Vector3.up + outward * 0.7f - fwd * 0.2f; var pn = (pole - Vector3.Dot(pole, dir) * dir).normalized;
            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
            var elbow = a + dir * (la * cosA) + pn * (la * sinA);
            arm.upper.rotation = Quaternion.FromToRotation(arm.lower.position - a, elbow - a) * arm.upper.rotation;
            arm.lower.rotation = Quaternion.FromToRotation(arm.hand.position - arm.lower.position, a + dir * d - arm.lower.position) * arm.lower.rotation;
            arm.hand.rotation = handRot;
            return reach;
        }
        /// <summary>弯腰：脊柱三节平分，绕人物右轴往前。</summary>
        void Lean(float deg)
        {
            if (deg <= 0.01f || spine == null) return;
            var right = character.rotation * rightRoot; int n = 0; foreach (var s in spine) if (s) n++;
            foreach (var s in spine) if (s) s.rotation = Quaternion.AngleAxis(deg / n, right) * s.rotation;
        }
        float WantLean(Vector3 target)
        {
            if (!pelvis || maxLean <= 0f) return 0f;
            float la = (main.lower.position - main.upper.position).magnitude + (main.hand.position - main.lower.position).magnitude + 0.12f;
            var right = character.rotation * rightRoot; var piv = pelvis.position;
            for (float a = 0f; a <= maxLean; a += 2f)
                if (Vector3.Distance(piv + Quaternion.AngleAxis(a, right) * (main.upper.position - piv), target) <= la * 0.86f) return a;
            return maxLean;
        }

        /// <summary>摆姿势：弯腰 + 手指 + 手臂 IK + 另一只手搭柜台（在动画之后调；运行时 LateUpdate 自动调）。</summary>
        public void Apply()
        {
            if (!Init()) return;
            if (!PoseFresh) for (int i = 0; i < baseT.Length; i++) baseT[i].localRotation = baseQ[i];   // 没有动画时每帧从站姿重来，不累加
            var nrm = Normal(); var far = RodFar(); var cr = character.rotation;
            var right = cr * rightRoot;
            if (otherHandRest && other != null)
            {
                var od = Vector3.ProjectOnPlane(far, Vector3.up).normalized; if (od.sqrMagnitude < 0.5f) od = Vector3.Cross(right, Vector3.up);
                var oRot = PalmDown(other, (od + (rightHand ? right : -right) * 0.35f).normalized, Vector3.up);
                var wrist = otherHandRest.position + Vector3.up * 0.035f;
                TwoBone(other, wrist, oRot, rightHand ? -right : right);
            }
            if (weight <= 0f) return;
            var bones = new List<Transform> { main.upper, main.lower, main.hand }; foreach (var r in fb.Values) bones.Add(r.t);
            if (spine != null) foreach (var s in spine) if (s) bones.Add(s);
            var anim = new Quaternion[bones.Count]; for (int i = 0; i < bones.Count; i++) anim[i] = bones[i].localRotation;
            var target = TipTarget();
            leanWant = WantLean(target); Lean(leanCur * weight);
            var p = CurPose();
            SetFinger("index", p.idx); SetFinger("middle", p.oth); SetFinger("ring", p.oth + new Vector3(3, 2, 0)); SetFinger("pinky", p.oth + new Vector3(6, 4, 0)); SetThumb(p.th);
            // 手腕朝向：掌心朝盘面，四指往前（往上珠那边）下倾
            var fDes = (far * Mathf.Cos(fingerTilt * Mathf.Deg2Rad) - nrm * Mathf.Sin(fingerTilt * Mathf.Deg2Rad)).normalized;
            var handRot = PalmDown(main, fDes, nrm);
            bool thumb = cur != null && ThumbLeads(cur);
            var t3 = thumb ? tipThumb : tipIndex; var tl = thumb ? tipThumbLocal : tipIndexLocal;
            var aim = target; Vector3 tipNow = target;
            for (int it = 0; it < 4; it++)
            {
                main.hand.rotation = handRot;
                var off = Quaternion.Inverse(main.hand.rotation) * (t3.position + t3.rotation * tl - main.hand.position);
                lastReach = TwoBone(main, aim - handRot * off, handRot, rightHand ? right : -right);
                tipNow = t3.position + t3.rotation * tl;
                aim += target - tipNow;                                                 // 指尖没到位就把目标再推一点
            }
            if (cur != null && phase == 1) lastTipError = Vector3.Distance(tipNow, target);
            if (weight < 1f) for (int i = 0; i < bones.Count; i++) bones[i].localRotation = Quaternion.Slerp(anim[i], bones[i].localRotation, weight);
        }
    }
}
