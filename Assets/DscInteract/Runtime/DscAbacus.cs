// P03 算盘：91 粒算珠逐粒可拨（13 档，上 2 下 5）。拨数、读数、抱着走时"哗啦"一响、门板后"磕响"。
// 12-15 加：客人手指拨珠（射线挑最近一粒，扳机拨动，连带同侧的珠子一起走，同真算盘）；
//           珠算动画：加、减（逐档进位/借位，先动左边的进位档）、乘（按乘数逐位加部分积）、逐档拨出一个数。
// 档序：r13（Unity -X 侧）是个位，正面朝 +Z 的人看过去最右边。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscAbacus : DscProp
    {
        [Serializable]
        public class Bead
        {
            public Transform t; public int col; public bool upper; public int order;   // order：1 = 离梁最近
            public Vector3 restLocal, activeLocal; public bool active;
            [NonSerialized] public float pos, vel, jit, hl;                          // pos 0=rest 1=active；hl 高亮 0..1
            [NonSerialized] public Vector3 baseScale;
        }
        public List<Bead> beads = new List<Bead>();
        public int columns = 13;
        public float beadSpeed = 6f;          // 每秒走完一个行程的次数
        [Tooltip("珠算动画每一步（拨一档）的间隔，秒")] public float stepTime = 0.22f;
        public AudioClip clickClip, rattleClip, knockClip;
        public UnityEvent onIdle = new UnityEvent();       // 排队的珠算动画走完
        float rattleT;

        void Awake() { Init(); }
        public void Init()
        {
            foreach (var b in beads) { b.pos = b.active ? 1f : 0f; b.vel = 0f; b.jit = 0f; b.hl = 0f; if (b.t) b.baseScale = b.t.localScale; }
            steps.Clear(); plan = null;
        }

        // ================= 状态 =================
        /// <summary>某一档设成 0–9；col 从 1 起，13 是个位。</summary>
        public void SetDigit(int col, int d)
        {
            d = Mathf.Clamp(d, 0, 9); int up = d >= 5 ? 1 : 0, lo = d % 5;
            foreach (var b in beads) if (b.col == col) b.active = b.upper ? b.order <= up : b.order <= lo;
        }
        public void SetNumber(long n)
        {
            n = Math.Max(0, n);
            for (int c = columns; c >= 1; c--) { SetDigit(c, (int)(n % 10)); n /= 10; }
        }
        public void Clear() { steps.Clear(); plan = null; for (int c = 1; c <= columns; c++) SetDigit(c, 0); }
        /// <summary>某一档当前的值（按珠子的目标状态算，上珠 5、下珠 1；拨乱了可以超过 9）。</summary>
        public int Digit(int col)
        {
            int d = 0; foreach (var b in beads) if (b.col == col && b.active) d += b.upper ? 5 : 1; return d;
        }
        public long ReadNumber()
        {
            long n = 0;
            for (int c = 1; c <= columns; c++)
            {
                int d = 0;
                foreach (var b in beads) if (b.col == c && b.pos > 0.5f) d += b.upper ? 5 : 1;
                n = n * 10 + d;
            }
            return n;
        }
        /// <summary>按目标状态读数（不等珠子走到位）。</summary>
        public long TargetNumber() { long n = 0; for (int c = 1; c <= columns; c++) n = n * 10 + Digit(c); return n; }

        // ================= 客人拨珠 =================
        /// <summary>射线挑一粒算珠：离射线最近、在 radius（世界米）以内、最靠前的那粒。</summary>
        public Bead BeadAt(Ray r, float radius = -1f)
        {
            if (radius <= 0f) radius = PickRadius;
            Bead best = null; float bestScore = float.MaxValue;
            foreach (var b in beads)
            {
                if (!b.t) continue;
                var oc = b.t.position - r.origin; float t = Vector3.Dot(oc, r.direction); if (t < 0f) continue;
                float d = (oc - r.direction * t).magnitude; if (d > radius) continue;
                float score = d + t * 0.002f; if (score < bestScore) { bestScore = score; best = b; }
            }
            return best;
        }
        /// <summary>挑珠半径：按相邻两档的间距算（随算盘缩放）。</summary>
        public float PickRadius
        {
            get
            {
                if (pickR > 0f) return pickR;
                Bead a = null, c = null;
                foreach (var b in beads) { if (b.upper || b.order != 1 || !b.t) continue; if (b.col == 1) a = b; if (b.col == 2) c = b; }
                pickR = a != null && c != null ? Vector3.Distance(a.t.position, c.t.position) * 0.45f : 0.012f;
                return pickR;
            }
        }
        float pickR = -1f;
        /// <summary>拨一粒：没靠梁的往梁上拨（它和它与梁之间的珠子一起走），靠梁的往外拨（它和它外侧的一起走）。</summary>
        public void Flick(Bead b)
        {
            if (b == null) return;
            steps.Clear(); plan = null;
            bool toBeam = !b.active;
            foreach (var x in beads)
                if (x.col == b.col && x.upper == b.upper && (toBeam ? x.order <= b.order : x.order >= b.order)) x.active = toBeam;
            Play(clickClip, 0.5f);
        }
        /// <summary>高亮一粒（手指指着时略放大）；传 null 取消。</summary>
        public void Highlight(Bead b) { hlBead = b; }
        Bead hlBead;
        [Tooltip("允许客人用手柄射线指珠、按扳机拨珠")] public bool guestFlick;
        public UnityEvent onGuestFlick = new UnityEvent();

        // ================= 珠算动画 =================
        readonly Queue<Vector2Int> steps = new Queue<Vector2Int>();    // x=档，y=该档新值
        int[] plan; float stepT;
        public bool Busy => steps.Count > 0;
        int[] Plan()
        {
            if (plan == null) { plan = new int[columns + 2]; for (int c = 1; c <= columns; c++) plan[c] = Mathf.Min(9, Digit(c)); }
            return plan;
        }
        void Push(int col, int d) { steps.Enqueue(new Vector2Int(col, d)); }
        static int Col(int columns, int k) => columns - k;     // k=0 个位

        /// <summary>逐档拨出 n（从左往右），不清盘就覆盖。</summary>
        public void AnimateSetNumber(long n)
        {
            var p = Plan(); n = Math.Max(0, n);
            var ds = new int[columns + 1];
            for (int c = columns; c >= 1; c--) { ds[c] = (int)(n % 10); n /= 10; }
            for (int c = 1; c <= columns; c++) if (p[c] != ds[c]) { p[c] = ds[c]; Push(c, ds[c]); }
        }
        public void AnimateClear() { AnimateSetNumber(0); }
        /// <summary>加 n：从 n 的最高位往个位逐位加，满十进一（先拨左边的进位档，再拨本档）。</summary>
        public void AnimateAdd(long n)
        {
            if (n < 0) { AnimateSubtract(-n); return; }
            var p = Plan(); var digits = new List<int>(); long m = n;
            while (m > 0) { digits.Add((int)(m % 10)); m /= 10; }
            for (int k = digits.Count - 1; k >= 0; k--)
            {
                int d = digits[k]; if (d == 0) continue; int c = Col(columns, k); if (c < 1) continue;
                p[c] += d;
                if (p[c] >= 10)
                {
                    int cc = c; var chain = new List<int>();
                    while (cc >= 1 && p[cc] >= 10) { p[cc] -= 10; chain.Add(cc); if (cc > 1) p[cc - 1] += 1; cc--; }
                    if (cc >= 1) Push(cc, p[cc]);                  // 进位落到的那档
                    for (int i = chain.Count - 1; i >= 0; i--) Push(chain[i], p[chain[i]]);
                }
                else Push(c, p[c]);
            }
        }
        /// <summary>减 n：逐位减，不够就向左借一（先拨借出的档，再拨本档）。结果小于 0 时清零。</summary>
        public void AnimateSubtract(long n)
        {
            if (n < 0) { AnimateAdd(-n); return; }
            var p = Plan(); long cur = 0; for (int c = 1; c <= columns; c++) cur = cur * 10 + p[c];
            if (n > cur) { AnimateSetNumber(0); return; }
            var digits = new List<int>(); long m = n;
            while (m > 0) { digits.Add((int)(m % 10)); m /= 10; }
            for (int k = digits.Count - 1; k >= 0; k--)
            {
                int d = digits[k]; if (d == 0) continue; int c = Col(columns, k);
                p[c] -= d;
                if (p[c] < 0)
                {
                    int cc = c; var chain = new List<int>();
                    while (cc >= 1 && p[cc] < 0) { p[cc] += 10; chain.Add(cc); if (cc > 1) p[cc - 1] -= 1; cc--; }
                    if (cc >= 1) Push(cc, p[cc]);
                    for (int i = chain.Count - 1; i >= 0; i--) Push(chain[i], p[chain[i]]);
                }
                else Push(c, p[c]);
            }
        }
        /// <summary>在盘上现有数的基础上加 a×b：按 b 的每一位加部分积 a×bᵢ×10ⁱ（从高位起）。</summary>
        public void AnimateMultiplyAdd(long a, long b)
        {
            var bd = new List<int>(); long m = Math.Abs(b);
            while (m > 0) { bd.Add((int)(m % 10)); m /= 10; }
            long scale = 1; var parts = new List<long>();
            for (int k = 0; k < bd.Count; k++) { parts.Add(a * bd[k] * scale); scale *= 10; }
            for (int k = parts.Count - 1; k >= 0; k--) if (parts[k] != 0) { if (b < 0) AnimateSubtract(parts[k]); else AnimateAdd(parts[k]); }
        }
        /// <summary>清盘后算 a×b。</summary>
        public void AnimateMultiply(long a, long b) { AnimateClear(); AnimateMultiplyAdd(a, b); }

        // ================= 声响 =================
        /// <summary>抱着走/放下时算珠哗啦一响：每粒在自己的空隙里抖一下。</summary>
        public void Rattle(float strength = 1f)
        {
            rattleT = 0.45f;
            foreach (var b in beads) b.vel += UnityEngine.Random.Range(-1f, 1f) * 2.5f * strength;
            Play(strength > 0.6f ? rattleClip : clickClip, Mathf.Clamp01(0.4f + strength * 0.6f));
        }
        /// <summary>门板后算盘磕一下（剧本 ①-2）。</summary>
        public void Knock() { Rattle(1f); Play(knockClip, 0.9f); }

        protected override void HoverReact() { Rattle(0.3f); }

        public override void Tick(float dt)
        {
            base.Tick(dt);
            if (rattleT > 0f) rattleT -= dt;
            if (steps.Count > 0)
            {
                stepT -= dt;
                if (stepT <= 0f)
                {
                    var s = steps.Dequeue(); SetDigit(s.x, s.y); stepT = stepTime;
                    if (steps.Count == 0) { plan = null; idlePending = true; }
                }
            }
            else if (idlePending && !Moving) { idlePending = false; onIdle.Invoke(); }
            if (guestFlick)
            {
                var ptr = DscPointer.Instance; Bead hb = null;
                if (ptr && ptr.HasRay && ptr.FromController && steps.Count == 0)
                {
                    hb = BeadAt(ptr.CurrentRay);
                    if (hb != null && ptr.TriggerDown) { Flick(hb); onGuestFlick.Invoke(); }
                }
                hlBead = hb;
            }
            foreach (var b in beads)
            {
                if (!b.t) continue;
                float target = b.active ? 1f : 0f;
                if (!Mathf.Approximately(b.pos, target))
                {
                    float p0 = b.pos; b.pos = Mathf.MoveTowards(b.pos, target, beadSpeed * dt);
                    if (Mathf.Approximately(b.pos, target) && Mathf.Abs(p0 - target) > 1e-4f) Play(clickClip, 0.35f);
                }
                // 抖动：弹簧回零，幅度限制在 ±0.15 个行程内（不越档）
                Spring(ref b.jit, ref b.vel, 0f, 38f, 0.25f, dt);
                b.jit = Mathf.Clamp(b.jit, -0.15f, 0.15f);
                float p = Mathf.Clamp01(b.pos + (b.active ? -Mathf.Abs(b.jit) : Mathf.Abs(b.jit)));
                b.t.localPosition = Vector3.LerpUnclamped(b.restLocal, b.activeLocal, p);
                float h = b == hlBead ? 1f : 0f; b.hl = Mathf.MoveTowards(b.hl, h, dt * 8f);
                if (b.baseScale == Vector3.zero) b.baseScale = b.t.localScale;
                b.t.localScale = b.baseScale * (1f + 0.18f * b.hl);
            }
        }
        bool idlePending;
        public bool Moving { get { foreach (var b in beads) if (!Mathf.Approximately(b.pos, b.active ? 1f : 0f)) return true; return false; } }
    }
}
