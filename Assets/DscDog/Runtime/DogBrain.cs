// 互动狗（VR 线稿场景）。动作片段都是原地的，位移 / 转向由这里按片段速度推着走，头看向和摇尾由 DogLook 叠加。
// 没人：低头边走边嗅 → 趴下 → 团起来睡；人走近：醒来，跑过去围着人蹦跳一圈、扑起来搭一下、伏身邀玩，之后跟在人身边。
// 手势（左右手柄都行）：
//   手放低伸到狗鼻子前停住    → 坐下握手（抬右前爪，手拿开放下）
//   弯腰把手放低引它 / 拿着球 → 头颈对准手或球，脚跟着走；球扔出去就追过去
//   手在狗附近水平画一两圈    → 原地转圈；狗趴着时画圈 → 打滚
//   手往下一压                → 趴下
// 12-14：球扔出去狗追过去叼起来、送回游客跟前坐下、球飞回手里；路上顶到矮障碍（≤0.6 m）就跳过去，高的扑上去够一下再绕开。
// 12-14 二：① 寻路改 A*（按能走的格子绕墙 / 井 / 花池），不再贴墙硬顶；② 鼻尖、屁股也不许进墙（狗放大后头会戳进墙）；
//         ③ 更主动地跳：路线上的矮障碍能跳就直接冲过去跳（不等顶住）；没事时会自己找矮障碍来回跳着玩；陪人时也会扑起来搭人；
//         ④ 不穿过游客：路上绕开人，人走到狗身上时狗让开；⑤ 眼睛跟着游客（DogLook 眼球骨）。
// 编辑器没头显：数字键 1 握手 2 趴 3 打滚 4 转圈 5 坐 6 围着蹦跳 7 睡 8 嗅；J 拿球、再按 J 扔（DogBall）。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Dsc.Dog
{
    [System.Serializable]
    public class DogClip { public string name; public float length; public bool loop; public float speed; public float yawDegPerSec; public float radius; }

    public enum Posture { Stand, Sit, Paw, Lie, Sleep, Busy }

    public class DogBrain : MonoBehaviour
    {
        public static DogBrain I;
        public Animator anim;
        public DogLook look;
        public DogBall ball;
        [Tooltip("活动范围中心（= 放置位置）和半径（米）")] public Vector3 home; public float areaRadius = 3.5f;
        [Tooltip("地面高度兜底（射线打不到地时用）")] public float floorY;
        public DogClip[] clips;
        [Header("距离（米）")]
        public float greetDist = 4f, wakeDist = 2.6f, leaveDist = 6.5f, attendDist = 1.0f, circleRadius = 0.8f;
        [Header("声音（可空）")] public AudioSource voice; public AudioClip[] barks;
        [Tooltip("体型倍数（鼻子 / 嘴等偏移按 0.55 m 的狗写的，乘它）")] public float sizeK = 1f;
        [Header("跳障碍（米）")] public float jumpMaxH = 0.6f, jumpMaxSpan = 1.6f;

        // —— 对外（验证 / 调试）——
        public Posture posture = Posture.Stand;
        public string Routine => routine;
        public string AnimState => curState;
        public float Speed => spd;
        public readonly List<string> log = new List<string>();
        [System.NonSerialized] public Vector3? simHead, simHand;   // 批处理：假人头、假手

        readonly Dictionary<string, DogClip> C = new Dictionary<string, DogClip>();
        Camera cam;
        Coroutine cur; string routine = ""; int level = -1;
        string curState = "";
        float spd, transEnd; Posture pending = Posture.Stand;
        bool present, greeted; float awayT, presentT, cmdCool, lastHandFollow = -9f, lastBallSeen = -9f, bodyHitT;
        enum Mood { Calm, Happy, Excited, Sleep }
        Mood mood = Mood.Calm;
        enum LookMode { None, Visitor, Point }
        LookMode lookMode = LookMode.None; Vector3 lookPt; float lookW = 1f;

        void Awake()
        {
            I = this;
            if (clips != null) foreach (var c in clips) C[c.name] = c;
            if (look) look.Bind(transform);
            if (home == Vector3.zero) home = transform.position;
            if (!GetComponent<DogFurLod>()) gameObject.AddComponent<DogFurLod>();   // 毛发层数：固定 12 层（12-15 只留实地多面版）
            FindJumpSpots();
        }
        void OnDestroy() { if (I == this) I = null; }
        void OnEnable() { Run(Autonomous(), "autonomous", 0); }

        float Len(string n) => C.TryGetValue(n, out var c) ? c.length : 1f;
        float ClipSpeed(string n) => C.TryGetValue(n, out var c) && c.speed > 0.01f ? c.speed : 1f;
        void Log(string s) { log.Add(Time.time.ToString("F1") + " " + s); if (log.Count > 400) log.RemoveAt(0); }

        // ———————————————— 人、手 ————————————————
        public float VisitorDist => Flat(Head, transform.position);
        Vector3 Head => simHead ?? (cam ? cam.transform.position : transform.position + transform.forward * 50f);
        Vector3 Feet(Vector3 p) { p.y = Ground(p); return p; }
        float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
        public Vector3 Nose => transform.position + transform.forward * (0.32f * sizeK) + Vector3.up * (0.3f * sizeK);
        /// <summary>叼球的位置（嘴里）</summary>
        /// <summary>叼球的位置：头骨（DEF-spine.011，长约 0.10 m，末端就是鼻尖）往前 0.125、往下颌方向 0.045 m（按 0.82 m 的狗），每帧跟着动画</summary>
        public Vector3 Mouth
        {
            get
            {
                if (!look) return Nose;
                Vector3 f = look.HeadFwd, r = Vector3.Cross(Vector3.up, f); if (r.sqrMagnitude < 1e-4f) r = transform.right;
                Vector3 dn = Vector3.Cross(r.normalized, f).normalized;            // 头的“下方”（低头时跟着转）
                return look.HeadPos + f * (0.084f * sizeK) + dn * (0.03f * sizeK);
            }
        }

        class Hand { public bool ok; public Vector3 p, v; public readonly List<(float t, Vector3 p)> hist = new List<(float, Vector3)>(); public float circ; public float prevAng; public bool hasAng; public float stillT; }
        readonly Hand[] hands = { new Hand(), new Hand(), new Hand() };
        bool HandPos(int k, out Vector3 p)
        {
            p = default;
            if (k == 2) { if (simHand.HasValue) { p = simHand.Value; return true; } return false; }
            var d = InputDevices.GetDeviceAtXRNode(k == 0 ? XRNode.LeftHand : XRNode.RightHand);
            if (!d.isValid || !d.TryGetFeatureValue(CommonUsages.devicePosition, out p)) return false;
            var o = cam ? cam.transform.parent : null; if (o) p = o.TransformPoint(p);
            return true;
        }
        // 每帧更新手势；返回本帧触发的事件
        bool evShake, evCircle, evDown; int shakeHand = -1; Vector3 followPt; bool followHand;
        void Gestures(float dt)
        {
            evShake = evCircle = evDown = false; followHand = false;
            if (DogBall.Blocked()) return;
            float t = Time.time; float fy = Ground(transform.position);
            for (int k = 0; k < 3; k++)
            {
                var h = hands[k];
                if (!HandPos(k, out var p)) { h.ok = false; h.hist.Clear(); h.hasAng = false; h.circ = 0f; continue; }
                h.v = h.ok && dt > 0 ? Vector3.Lerp(h.v, (p - h.p) / dt, 0.4f) : Vector3.zero; h.p = p; h.ok = true;
                h.hist.Add((t, p)); while (h.hist.Count > 0 && h.hist[0].t < t - 1.0f) h.hist.RemoveAt(0);
                if (ball && ball.Held && Vector3.Distance(ball.HandPos, p) < 0.05f) continue;    // 拿球那只手只当“球”
                float hy = p.y - fy; float dd = Flat(p, transform.position); float sp = h.v.magnitude;
                // 画圈：在狗附近水平画圈（不必绕着狗）——手的水平运动方向连续转过 330° 以上
                Vector2 hv = new Vector2(h.v.x, h.v.z);
                if (dd < 2.0f && hy > 0.2f && hy < 1.9f && hv.magnitude > 0.25f)
                {
                    float a = Mathf.Atan2(hv.y, hv.x) * Mathf.Rad2Deg;
                    if (h.hasAng) h.circ += Mathf.Clamp(Mathf.DeltaAngle(h.prevAng, a), -30f, 30f);
                    h.prevAng = a; h.hasAng = true;
                    h.circ = Mathf.MoveTowards(h.circ, 0f, dt * 90f);                    // 慢慢衰减：要连续画
                    if (Mathf.Abs(h.circ) > 330f) { evCircle = true; h.circ = 0f; }
                }
                else { h.hasAng = false; h.circ = Mathf.MoveTowards(h.circ, 0f, dt * 200f); }
                // 往下一压：0.8 秒内降 0.28 米以上，水平移动小，落在狗前面低处
                float maxY = p.y; Vector3 top = p;
                foreach (var e in h.hist) if (e.t > t - 0.8f && e.p.y > maxY) { maxY = e.p.y; top = e.p; }
                if (maxY - p.y > 0.28f && Flat(top, p) < 0.6f * (maxY - p.y) && hy < 0.75f && dd < 1.6f && Vector3.Dot(transform.forward, p - transform.position) > -0.2f) { evDown = true; h.hist.Clear(); }
                // 握手：手低、在鼻子前、停住
                bool atNose = hy > 0.1f && hy < 0.7f && Flat(p, Nose) < 0.45f;
                h.stillT = atNose && sp < 0.15f ? h.stillT + dt : 0f;
                if (h.stillT > (routine == "follow_hand" ? 1.2f : 0.8f)) { evShake = true; shakeHand = k; h.stillT = -2f; }
                // 跟手：手放低（弯腰 / 伸手引狗）在动；手自然垂在身边走路不算（离头水平 0.3 米内）
                if (hy < 0.65f && dd < 2.5f && sp > 0.2f && !atNose && Flat(p, Head) > 0.3f) { followHand = true; followPt = p; lastHandFollow = t; }
            }
        }
        bool HandNear(out Vector3 p, float maxD)
        {
            p = default; float best = maxD;
            for (int k = 0; k < 3; k++) { var h = hands[k]; if (!h.ok) continue; float d = Vector3.Distance(h.p, Nose); if (d < best) { best = d; p = h.p; } }
            return best < maxD;
        }

        // ———————————————— 地面、移动 ————————————————
        public float Ground(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, floorY + 1.6f, p.z), Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (ball && h.collider.attachedRigidbody && h.collider.attachedRigidbody.gameObject == ball.gameObject) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.point.y > floorY + 0.35f) continue;                                // 太高的是桌面 / 栏杆，不是地
                if (h.point.y > best) best = h.point.y;
            }
            return float.IsNegativeInfinity(best) ? floorY : best;
        }
        void Cross(string st, float fade = 0.2f, bool force = false, float offset = 0f)
        {
            if (!anim || (!force && st == curState)) return;
            if (jumpPhase != 0 && st != airState) return;
            if (offset > 0f) anim.CrossFadeInFixedTime(st, fade, 0, offset * Len(st)); else anim.CrossFadeInFixedTime(st, fade, 0);
            curState = st;
        }
        // —— 能走的格子（搭建时按墙 / 井 / 花池 / 家具烘好，只留和站位连通的地面，已按狗半个身宽收窄）——
        [HideInInspector] public Vector3 gridOrigin; [HideInInspector] public float gridCell = 0.1f; [HideInInspector] public int gridW, gridH; [HideInInspector] public byte[] walk;
        [HideInInspector] public byte[] obstH;                                          // 不能走的格子上障碍有多高（2 厘米一级）
        [HideInInspector] public byte[] clear;                                          // 离最近障碍 / 不连通处几格（鼻尖 / 屁股不进墙用）
        bool HasGrid => walk != null && walk.Length == gridW * gridH && gridW > 0;
        int Cell(Vector3 p) { int i = Mathf.FloorToInt((p.x - gridOrigin.x) / gridCell), j = Mathf.FloorToInt((p.z - gridOrigin.z) / gridCell); return i < 0 || j < 0 || i >= gridW || j >= gridH ? -1 : j * gridW + i; }
        Vector3 CellPos(int k) => new Vector3(gridOrigin.x + (k % gridW + 0.5f) * gridCell, transform.position.y, gridOrigin.z + (k / gridW + 0.5f) * gridCell);
        /// <summary>离最近障碍多远（米）；没烘 / 格子外按很远算</summary>
        public float Clear(Vector3 p) { if (clear == null || clear.Length != gridW * gridH) return 9f; int k = Cell(p); return k < 0 ? 9f : clear[k] * gridCell; }
        float NoseFwd => 0.27f * sizeK; float TailBack => 0.22f * sizeK;
        /// <summary>身体放得下：中心在能走的格子上，鼻尖、屁股都不在墙里</summary>
        bool BodyOK(Vector3 p, Vector3 fwd)
        {
            if (!Walkable(p)) return false;
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) return true; fwd.Normalize();
            return Clear(p + fwd * NoseFwd) >= 0.06f && Clear(p - fwd * TailBack) >= 0.04f;
        }
        public float ObstH(Vector3 p)
        {
            if (obstH == null || obstH.Length != gridW * gridH || gridW == 0) return 0f;
            int i = Mathf.FloorToInt((p.x - gridOrigin.x) / gridCell), j = Mathf.FloorToInt((p.z - gridOrigin.z) / gridCell);
            if (i < 0 || j < 0 || i >= gridW || j >= gridH) return 0f;                // 格子外：不知道，按平地算（不乱扑）
            return obstH[j * gridW + i] * 0.02f;
        }
        public bool Walkable(Vector3 p)
        {
            Vector3 o = p - home; o.y = 0f; if (o.magnitude > areaRadius) return false;
            if (walk == null || walk.Length != gridW * gridH || gridW == 0) return true;
            int i = Mathf.FloorToInt((p.x - gridOrigin.x) / gridCell), j = Mathf.FloorToInt((p.z - gridOrigin.z) / gridCell);
            return i >= 0 && j >= 0 && i < gridW && j < gridH && walk[j * gridW + i] != 0;
        }
        bool blocked;
        bool Reachable(Vector3 p)
        {
            if (Walkable(p)) return true;
            for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4f; if (Walkable(p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.35f)) return true; }
            return false;
        }
        void Place(Vector3 p)
        {
            if (jumpPhase != 0) return;                                                // 跳 / 扑的时候位置由 AirTick 管
            Vector3 cur = transform.position; blocked = false; Vector3 f = transform.forward;
            if (!BodyOK(p, f))
            {
                var a = new Vector3(p.x, p.y, cur.z); var b = new Vector3(cur.x, p.y, p.z);      // 贴着墙滑
                if (BodyOK(a, f)) p = a; else if (BodyOK(b, f)) p = b; else p = cur;
                blocked = true;
            }
            p.y = Ground(p); transform.position = p;
        }
        /// <summary>转身后鼻尖 / 屁股进了墙：顺着身体前后挪一点</summary>
        void FixBody()
        {
            if (jumpPhase != 0 || !HasGrid) return;
            var p = transform.position; var f = transform.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) return; f.Normalize();
            if (BodyOK(p, f) || !Walkable(p)) return;
            for (int i = 1; i <= 6; i++)
                foreach (float sg in new[] { -1f, 1f })
                {
                    var q = p + f * (sg * 0.03f * i);
                    if (BodyOK(q, f)) { q.y = Ground(q); transform.position = q; return; }
                }
        }

        // ———————————————— 寻路（A*，8 邻接，走能走的格子；离墙越近代价越高）————————————————
        bool LineWalk(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0f; float L = d.magnitude; if (L < 1e-3f) return true; d /= L;
            for (float s = 0.05f; s < L; s += 0.05f) if (!Walkable(a + d * s)) return false;
            return Walkable(b);
        }
        Vector3 NearestWalk(Vector3 p, float maxR = 1.2f)
        {
            if (Walkable(p)) return p;
            for (float r = 0.1f; r <= maxR + 1e-3f; r += 0.1f)
                for (int k = 0; k < 16; k++) { float a = k * Mathf.PI / 8f; var q = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r; if (Walkable(q)) return q; }
            return p;
        }
        float[] gS; int[] came; bool[] closedC; int[] heap; float[] heapF; int heapN;
        void HPush(int k, float f) { int i = heapN++; heap[i] = k; heapF[i] = f; while (i > 0) { int pa = (i - 1) / 2; if (heapF[pa] <= heapF[i]) break; (heap[pa], heap[i]) = (heap[i], heap[pa]); (heapF[pa], heapF[i]) = (heapF[i], heapF[pa]); i = pa; } }
        int HPop() { int r = heap[0]; heapN--; heap[0] = heap[heapN]; heapF[0] = heapF[heapN]; int i = 0; while (true) { int l = 2 * i + 1, rr = l + 1, m = i; if (l < heapN && heapF[l] < heapF[m]) m = l; if (rr < heapN && heapF[rr] < heapF[m]) m = rr; if (m == i) break; (heap[m], heap[i]) = (heap[i], heap[m]); (heapF[m], heapF[i]) = (heapF[i], heapF[m]); i = m; } return r; }
        /// <summary>A*：从 from 到 to 的路点（已拉直，最后一个 = to）。走不到返回 false</summary>
        bool AStar(Vector3 from, Vector3 to, List<Vector3> outPath, out float len)
        {
            outPath.Clear(); len = 0f; if (!HasGrid) return false;
            if (!Walkable(from)) from = NearestWalk(from, 0.6f);
            int s = Cell(from), g = Cell(to); if (s < 0 || g < 0 || walk[s] == 0 || walk[g] == 0) return false;
            int n = gridW * gridH;
            if (gS == null || gS.Length != n) { gS = new float[n]; came = new int[n]; closedC = new bool[n]; heap = new int[n * 8]; heapF = new float[n * 8]; }
            for (int k = 0; k < n; k++) { gS[k] = float.MaxValue; closedC[k] = false; }
            heapN = 0; gS[s] = 0f; came[s] = -1; HPush(s, 0f);
            int gx = g % gridW, gy = g / gridW; bool found = false;
            while (heapN > 0)
            {
                int k = HPop(); if (closedC[k]) continue; closedC[k] = true;
                if (k == g) { found = true; break; }
                int x = k % gridW, y = k / gridW;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= gridW || ny >= gridH) continue;
                        int kk = ny * gridW + nx; if (walk[kk] == 0 || closedC[kk]) continue;
                        if (dx != 0 && dy != 0 && (walk[y * gridW + nx] == 0 || walk[ny * gridW + x] == 0)) continue;   // 不切墙角
                        float c = (dx != 0 && dy != 0 ? 1.4142f : 1f);
                        if (clear != null && clear.Length == n) c += Mathf.Max(0, 6 - clear[kk]) * 0.12f;         // 贴墙走代价高
                        float ng = gS[k] + c; if (ng >= gS[kk] || heapN >= heap.Length) continue;
                        gS[kk] = ng; came[kk] = k;
                        int hx = Mathf.Abs(nx - gx), hy = Mathf.Abs(ny - gy);
                        HPush(kk, ng + Mathf.Max(hx, hy) + 0.4142f * Mathf.Min(hx, hy));
                    }
            }
            if (!found) return false;
            var cells = new List<Vector3>(); for (int k = g; k >= 0; k = came[k]) cells.Add(CellPos(k)); cells.Reverse();
            cells[cells.Count - 1] = new Vector3(to.x, from.y, to.z);
            // 拉直：从当前点往后找最远一个直线走得通的点
            Vector3 cur = from; int i0 = 0;
            while (i0 < cells.Count - 1)
            {
                int best = i0 + 1;
                for (int j = cells.Count - 1; j > i0 + 1; j--) if (LineWalk(cur, cells[j])) { best = j; break; }
                outPath.Add(cells[best]); len += Flat(cur, cells[best]); cur = cells[best]; i0 = best;
            }
            if (outPath.Count == 0) { outPath.Add(cells[cells.Count - 1]); len = Flat(from, to); }
            return true;
        }
        /// <summary>直线上的障碍全都能跳（矮于 jumpMaxH、每段不超过 jumpMaxSpan）且终点能站：返回第一个障碍离起点多远，不行返回 −1</summary>
        float JumpLine(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0f; float L = d.magnitude; if (L < 0.3f || !Walkable(b)) return -1f; d /= L;
            float first = -1f, seg = -1f, hmax = 0f;
            for (float s = 0.05f; s < L; s += 0.05f)
            {
                var p = a + d * s;
                if (Walkable(p)) { seg = -1f; continue; }
                float h = ObstH(p); if (h > jumpMaxH) return -1f; hmax = Mathf.Max(hmax, h);
                if (seg < 0f) { seg = s; if (first < 0f) first = s; }
                if (s - seg > jumpMaxSpan - 0.2f) return -1f;
            }
            return first >= 0f && hmax >= 0.06f ? first : -1f;
        }
        readonly List<Vector3> path = new List<Vector3>(); Vector3 pathGoal; float pathT = -9f, pathLen; bool steerJump; float steerJumpAt;
        [System.NonSerialized] public bool preferJump;                                  // 跳着玩：能跳就跳，不绕
        /// <summary>下一步往哪走：直线通就直走；矮障碍挡着且绕路远（或正想跳）→ 直冲过去跳；否则按 A* 路点绕</summary>
        Vector3 Steer(Vector3 target)
        {
            Vector3 pos = transform.position; target.y = pos.y; steerJump = false;
            if (!HasGrid || LineWalk(pos, target)) { path.Clear(); return target; }
            bool replan = path.Count == 0 || (target - pathGoal).sqrMagnitude > 0.09f || Time.time - pathT > 0.6f;
            if (replan)
            {
                pathGoal = target; pathT = Time.time;
                if (!AStar(pos, NearestWalk(target), path, out pathLen)) { path.Clear(); pathLen = 999f; }
            }
            float direct = Flat(pos, target), jl = JumpLine(pos, target);
            float detour = path.Count > 0 ? pathLen - direct : 999f;
            bool eager = preferJump || mood == Mood.Excited;
            if (jl >= 0f && (detour > (eager ? 0f : mood == Mood.Happy ? 0.25f : 1.0f))) { steerJump = true; steerJumpAt = jl; return target; }   // 12-14：更主动地跳
            // 目标本身到不了（在墙那边）：走到离它最近的地方后，朝它顶过去（顶住就扑一下）
            if (path.Count > 0 && Flat(pos, path[path.Count - 1]) < 0.2f && !Walkable(target)) { path.Clear(); pathT = Time.time; return target; }
            while (path.Count > 1 && LineWalk(pos, path[1])) path.RemoveAt(0);
            if (path.Count > 1 && Flat(pos, path[0]) < 0.15f) path.RemoveAt(0);
            return path.Count > 0 ? path[0] : target;
        }
        float VisitorToBody()
        {
            Vector3 v = Head, p = transform.position, f = transform.forward; v.y = p.y = 0f; f.y = 0f; f.Normalize();
            Vector3 a = p - f * TailBack, b = p + f * NoseFwd, ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(v - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return Vector3.Distance(v, a + ab * t);
        }
        /// <summary>验证用：A* 路长（走不到 −1）；身体此刻有没有戳进墙</summary>
        public float PathLen(Vector3 a, Vector3 b) { var l = new List<Vector3>(); return AStar(a, b, l, out float len) ? len : -1f; }
        public bool BodyClearNow => !HasGrid || !Walkable(transform.position) || BodyOK(transform.position, transform.forward);
        /// <summary>朝目标走一步；gait 为 null 用走/小跑/奔跑混合。到了返回 true</summary>
        bool MoveStep(Vector3 target, float maxSpeed, float stopDist, string gait = null)
        {
            float dt = Time.deltaTime;
            if (jumpPhase != 0) return false;
            Vector3 to = target - transform.position; to.y = 0f; float d = to.magnitude;
            Vector3 wp = d > stopDist + 0.05f ? Steer(target) : target;
            Vector3 tw = wp - transform.position; tw.y = 0f; float dw = tw.magnitude;
            // 绕开游客：人在路上（比目标近）就往旁边让
            Vector3 vh = Head; vh.y = transform.position.y; Vector3 rv = transform.position - vh; rv.y = 0f; float dv = rv.magnitude;
            if (dw > 0.02f && dv > 1e-3f && dv < 0.85f && Flat(vh, target) > 0.45f && dv < d)
            {
                Vector3 side = Vector3.Cross(Vector3.up, tw / dw); if (Vector3.Dot(side, rv) < 0f) side = -side;
                tw = tw / dw + side * (0.85f - dv) * 2.2f; dw = tw.magnitude; tw *= 1f;
            }
            float want = d > stopDist ? Mathf.Min(maxSpeed, (d - stopDist) * 1.8f + 0.15f) : 0f;
            if (dw > 0.02f)
            {
                float ang = Vector3.SignedAngle(transform.forward, tw, Vector3.up);
                if (Mathf.Abs(ang) > 70f) want = Mathf.Min(want, 0.4f);
                float rate = Mathf.Lerp(160f, 280f, spd / 2f);
                if (d > stopDist || Mathf.Abs(ang) > 25f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(tw / dw), rate * dt);
            }
            // 主动跳：路线就是跳过去的那条，冲到障碍前 0.25–0.55 米（看速度）就起跳，不等顶住
            if (steerJump && jumpCool <= 0f && spd > 0.05f && steerJumpAt <= 0.25f + 0.3f * spd && FaceErr(target) < 25f)
            { TryJump(to / Mathf.Max(d, 1e-3f)); if (jumpPhase != 0) return false; }
            spd = Mathf.MoveTowards(spd, want, (want > spd ? 2.5f : 3.5f) * dt);
            Vector3 before = transform.position;
            Place(transform.position + transform.forward * spd * dt); if (blocked) spd = Mathf.Min(spd, 0.25f);   // 顶到墙就别原地猛跑
            // 顶住走不动（不是贴墙滑）超过 0.25 秒：矮的跳过去，高的扑上去
            float moved = Flat(transform.position, before);
            if (blocked && want > 0.3f && d > stopDist + 0.3f && moved < 0.35f * Mathf.Max(0.01f, spd * dt)) blockT += dt; else blockT = 0f;
            if (blockT > 0.25f && jumpCool <= 0f) { blockT = 0f; TryJump(dw > 0.02f ? tw / dw : transform.forward); if (jumpPhase != 0) return false; }
            if (gait == null) { Cross("Loco"); anim.SetFloat("Speed", spd); }
            else { Cross(gait); anim.SetFloat("Mul", Mathf.Max(0.25f, spd / ClipSpeed(gait))); }
            return d <= stopDist + 0.03f && spd < 0.05f;
        }
        void Face(Vector3 p, float rate = 220f)
        {
            Vector3 to = p - transform.position; to.y = 0f; if (to.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), rate * Time.deltaTime);
        }
        float FaceErr(Vector3 p) { Vector3 to = p - transform.position; to.y = 0f; return to.sqrMagnitude < 1e-4f ? 0f : Mathf.Abs(Vector3.SignedAngle(transform.forward, to, Vector3.up)); }

        // ———————————————— 跳过矮障碍 / 扑高障碍 ————————————————
        int jumpPhase; float jT, jDur, jApex, blockT, jumpCool; Vector3 jFrom, jTo; string airState = "";
        public int JumpCount { get; private set; }
        public int ScrambleCount { get; private set; }
        public bool InAir => jumpPhase != 0;
        void TryJump(Vector3 dir)
        {
            dir.y = 0f; if (dir.sqrMagnitude < 1e-4f) return; dir.Normalize();
            Vector3 o = transform.position; float maxH = 0f; bool sawBlock = false; Vector3 land = default; bool found = false;
            for (float s = 0.1f; s <= jumpMaxSpan + 1e-3f; s += 0.05f)
            {
                var p = o + dir * s;
                if (Walkable(p)) { if (sawBlock) { var p2 = p + dir * 0.2f; land = BodyOK(p2, dir) ? p2 : p; found = true; break; } continue; }
                sawBlock = true; maxH = Mathf.Max(maxH, ObstH(p));
            }
            if (!sawBlock || (!found && maxH < 0.3f)) return;                          // 活动区边上 / 没有真障碍：不跳不扑
            transform.rotation = Quaternion.LookRotation(dir);
            if (found && maxH <= jumpMaxH)
            {
                jumpPhase = 1; jT = 0f; jFrom = o; jTo = land; jTo.y = Ground(land);
                float span = Flat(jFrom, jTo); jDur = 0.4f + 0.2f * span; jApex = maxH + 0.12f * sizeK;
                airState = "gallop"; Cross("gallop", 0.08f, true, 0.25f); anim.SetFloat("Mul", 1.3f);
                JumpCount++; Log("JUMP over h " + maxH.ToString("F2") + " span " + span.ToString("F2"));
                if (Random.value < 0.4f) Bark();
            }
            else
            {
                jumpPhase = 2; jT = 0f; jDur = Mathf.Min(Len("jump_up"), 1.4f); spd = 0f;
                airState = "jump_up"; Cross("jump_up", 0.12f, true);
                ScrambleCount++; Log("SCRAMBLE h " + maxH.ToString("F2") + (found ? " too high" : " no landing"));
            }
        }
        void AirTick(float dt)
        {
            if (jumpPhase == 0) return;
            jT += dt;
            if (jumpPhase == 1)
            {
                float u = Mathf.Clamp01(jT / jDur);
                Vector3 p = Vector3.Lerp(jFrom, jTo, u); p.y += 4f * jApex * u * (1f - u);
                transform.position = p; spd = Flat(jFrom, jTo) / jDur;
                if (u >= 1f) { jumpPhase = 0; airState = ""; jumpCool = 0.8f; spd = Mathf.Min(spd, ClipSpeed("trot")); Cross("Loco", 0.15f, true); anim.SetFloat("Speed", spd); Log("JUMP land"); }
            }
            else if (jT >= jDur) { jumpPhase = 0; airState = ""; jumpCool = 3.5f; Cross("Loco", 0.2f, true); anim.SetFloat("Speed", 0f); }
        }

        // ———————————————— 姿势切换 ————————————————
        IEnumerator Once(string st, Posture after, float offset = 0f)
        {
            posture = Posture.Busy; pending = after; Cross(st, 0.15f, true, offset);
            transEnd = Time.time + Len(st) * (1f - offset) - 0.05f;
            while (Time.time < transEnd) yield return null;
            posture = after;
        }
        IEnumerator Settle()
        {
            while (posture == Posture.Busy && Time.time < transEnd) yield return null;
            if (posture == Posture.Busy) posture = pending;
        }
        IEnumerator Stop()
        {
            while (spd > 0.03f) { spd = Mathf.MoveTowards(spd, 0f, 3.5f * Time.deltaTime); Place(transform.position + transform.forward * spd * Time.deltaTime); Cross("Loco"); anim.SetFloat("Speed", spd); yield return null; }
            spd = 0f; if (anim) anim.SetFloat("Speed", 0f);
        }
        IEnumerator ToStand()
        {
            yield return Settle();
            if (posture == Posture.Paw) yield return Once("paw_down", Posture.Sit);
            if (posture == Posture.Sleep) yield return Once("wake", Posture.Lie);
            if (posture == Posture.Sit) yield return Once("sit_up", Posture.Stand);
            if (posture == Posture.Lie) yield return Once("lie_up", Posture.Stand);
            posture = Posture.Stand;
        }
        IEnumerator ToSit()
        {
            yield return Settle();
            if (posture == Posture.Paw) { yield return Once("paw_down", Posture.Sit); Cross("sit_idle"); yield break; }
            if (posture == Posture.Sit) { Cross("sit_idle"); yield break; }
            if (posture != Posture.Stand) yield return ToStand();
            yield return Stop();
            yield return Once("sit_down", Posture.Sit); Cross("sit_idle");
        }
        // 先转过来正对游客再坐（人不在就原地坐）；已经坐着且大致朝着人就不动
        IEnumerator SitFacing()
        {
            yield return Settle();
            if (!present) { yield return ToSit(); yield break; }
            if ((posture == Posture.Sit || posture == Posture.Paw) && FaceErr(Feet(Head)) < 35f) { yield return ToSit(); yield break; }
            if (posture != Posture.Stand) yield return ToStand();
            yield return Stop();
            float t = 0f;
            while (t < 2.5f && FaceErr(Feet(Head)) > 8f)
            {
                Face(Feet(Head), 260f); Cross("Loco"); anim.SetFloat("Speed", 0.25f);   // 原地小碎步转身
                t += Time.deltaTime; yield return null;
            }
            anim.SetFloat("Speed", 0f);
            yield return ToSit();
            Log("SITFACE err " + FaceErr(Feet(Head)).ToString("F0"));
        }
        IEnumerator ToLie()
        {
            yield return Settle();
            if (posture == Posture.Sleep) { yield return Once("wake", Posture.Lie); Cross("lie_idle"); yield break; }
            if (posture == Posture.Lie) { Cross("lie_idle"); yield break; }
            if (posture == Posture.Paw) yield return Once("paw_down", Posture.Sit);
            if (posture == Posture.Sit) { yield return Once("lie_down", Posture.Lie, 0.4f); Cross("lie_idle"); yield break; }   // 从坐姿接趴下的后半段
            yield return Stop();
            yield return Once("lie_down", Posture.Lie); Cross("lie_idle");
        }

        // ———————————————— 行为 ————————————————
        void Run(IEnumerator r, string name, int lv)
        {
            if (cur != null) StopCoroutine(cur);
            if (ball && ball.Carried && name != "fetch") { ball.Drop(); Log("FETCH dropped"); }
            routine = name; level = lv; Log("BEGIN " + name + " posture " + posture);
            if (lv >= 3 && present) greeted = true;                                  // 游客已经在跟它玩了，就不再重复迎客
            cur = StartCoroutine(Wrap(r, name));
        }
        IEnumerator Wrap(IEnumerator r, string name) { yield return r; Log("END " + name); cur = null; routine = ""; level = -1; }
        IEnumerator Hold(float sec) { float t = 0f; while (t < sec) { t += Time.deltaTime; yield return null; } }
        Vector3 RandomPoint()
        {
            for (int i = 0; i < 40; i++)
            {
                Vector2 c = Random.insideUnitCircle * (areaRadius - 0.3f); var p = home + new Vector3(c.x, 0f, c.y);
                if (Flat(p, transform.position) > 0.8f && Walkable(p) && Walkable(Vector3.Lerp(p, transform.position, 0.5f))) return p;
            }
            return home;
        }

        // ———————————————— 自己找矮障碍跳着玩 ————————————————
        public readonly List<(Vector3 a, Vector3 b, float h)> jumpSpots = new List<(Vector3, Vector3, float)>();
        void FindJumpSpots()
        {
            jumpSpots.Clear(); if (!HasGrid || obstH == null || obstH.Length != gridW * gridH) return;
            var rnd = new System.Random(1214);
            for (int t = 0; t < 6000 && jumpSpots.Count < 40; t++)
            {
                int k = rnd.Next(gridW * gridH); if (walk[k] == 0) continue;
                var a = CellPos(k); a.y = floorY; float ang = (float)rnd.NextDouble() * Mathf.PI * 2f; var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                if (Walkable(a + dir * 0.2f) || !Walkable(a)) continue;               // 起跳点就在障碍边上
                for (float L = 0.7f; L <= jumpMaxSpan + 0.2f; L += 0.1f)
                {
                    var b = a + dir * L; if (!BodyOK(b, dir)) continue;
                    if (JumpLine(a, b) < 0f) break;
                    float h = 0f; for (float s = 0.05f; s < L; s += 0.05f) h = Mathf.Max(h, ObstH(a + dir * s));
                    if (h < 0.1f) break;
                    bool dup = false; foreach (var sp in jumpSpots) if (Flat(sp.a, a) < 0.5f && Flat(sp.b, b) < 0.5f) dup = true;
                    if (!dup) jumpSpots.Add((a, b, h));
                    break;
                }
            }
            Log("JUMPSPOTS " + jumpSpots.Count);
        }
        bool PickSpot(Vector3 near, float maxD, out Vector3 a, out Vector3 b)
        {
            a = b = default; var ok = new List<int>();
            for (int i = 0; i < jumpSpots.Count; i++) if (Flat(jumpSpots[i].a, near) < maxD || Flat(jumpSpots[i].b, near) < maxD) ok.Add(i);
            if (ok.Count == 0) return false;
            var sp = jumpSpots[ok[Random.Range(0, ok.Count)]];
            if (Flat(sp.b, transform.position) < Flat(sp.a, transform.position)) { a = sp.b; b = sp.a; } else { a = sp.a; b = sp.b; }   // 从近的那边跳
            return true;
        }
        /// <summary>来回跳矮障碍玩：退后两步助跑，冲过去跳</summary>
        IEnumerator JumpPlay(int times, Vector3 near, float maxD)
        {
            mood = Mood.Excited; preferJump = true;
            yield return ToStand();
            for (int i = 0; i < times; i++)
            {
                if (!PickSpot(near, maxD, out var a, out var b)) break;
                Vector3 dir = b - a; dir.y = 0f; dir.Normalize();
                Vector3 run = NearestWalk(a - dir * 0.6f, 0.4f);
                float t = 0f; while (t < 8f && !MoveStep(run, ClipSpeed("trot"), 0.15f)) { t += Time.deltaTime; yield return null; }
                int j0 = JumpCount + ScrambleCount; t = 0f;
                while (t < 4f && JumpCount + ScrambleCount == j0) { MoveStep(b, ClipSpeed("gallop"), 0.1f); t += Time.deltaTime; yield return null; }
                while (InAir) yield return null;
                Log("JUMPPLAY " + i + (JumpCount + ScrambleCount > j0 ? " jumped" : " no jump"));
                t = 0f; while (t < 1.5f && !MoveStep(b + dir * 0.4f, ClipSpeed("trot"), 0.2f)) { t += Time.deltaTime; yield return null; }
                if (Random.value < 0.5f) { yield return Stop(); yield return Once("play_bow", Posture.Stand); }
            }
            preferJump = false; mood = Mood.Happy;
        }

        IEnumerator Autonomous()
        {
            mood = Mood.Calm; lookMode = LookMode.None;
            while (true)
            {
                yield return ToStand();
                if (jumpSpots.Count > 0 && Random.value < 0.5f) { yield return JumpPlay(Random.Range(1, 3), transform.position, 3f); mood = Mood.Calm; lookMode = LookMode.None; }
                int n = Random.Range(2, 4);
                for (int i = 0; i < n; i++)
                {
                    var p = RandomPoint(); float t = 0f;
                    while (!MoveStep(p, ClipSpeed("sniff_walk"), 0.1f, "sniff_walk") && t < 15f) { t += Time.deltaTime; yield return null; }
                    spd = 0f; Cross("sniff_idle", 0.3f); yield return Hold(Random.Range(2.5f, 4.5f));
                }
                yield return ToLie(); yield return Hold(Random.Range(10f, 16f));
                mood = Mood.Sleep; yield return Once("curl_down", Posture.Sleep); Cross("sleep", 0.3f);
                yield return Hold(Random.Range(40f, 70f));
                mood = Mood.Calm; yield return Once("wake", Posture.Lie); Cross("lie_idle"); yield return Hold(2f);
            }
        }
        IEnumerator Greet()
        {
            mood = Mood.Excited; lookMode = LookMode.Visitor; Bark();
            yield return ToStand();
            float t = 0f;
            while (t < 10f)
            {
                var v = Feet(Head); float d = Flat(v, transform.position);
                if (MoveStep(v, d > 3f ? ClipSpeed("gallop") : ClipSpeed("trot"), circleRadius) || d < circleRadius + 0.05f) break;
                t += Time.deltaTime; yield return null;
            }
            // 围着人蹦跳一圈多（逆时针看）
            float done = 0f, prevA = float.NaN; t = 0f;
            while (done < 420f && t < 9f)
            {
                var c = Feet(Head); Vector3 r = transform.position - c; r.y = 0f; if (r.sqrMagnitude < 0.01f) r = transform.right * 0.5f;
                float a = Mathf.Atan2(r.z, r.x) * Mathf.Rad2Deg; if (!float.IsNaN(prevA)) done += Mathf.Abs(Mathf.DeltaAngle(prevA, a)); prevA = a;
                float lead = (a + 35f) * Mathf.Deg2Rad; var tgt = c + new Vector3(Mathf.Cos(lead), 0f, Mathf.Sin(lead)) * circleRadius;
                MoveStep(tgt, ClipSpeed("hop"), 0.02f, "hop"); t += Time.deltaTime; yield return null;
            }
            // 凑到人跟前扑起来搭一下，再伏身邀玩
            t = 0f;
            while (t < 3f) { var v = Feet(Head); if (MoveStep(v, ClipSpeed("trot"), 0.7f) && FaceErr(v) < 15f) break; Face(v); t += Time.deltaTime; yield return null; }
            yield return Stop(); Bark();
            yield return Once("jump_up", Posture.Stand);
            yield return Once("play_bow", Posture.Stand);
            greeted = true; Cross("Loco"); anim.SetFloat("Speed", 0f);
        }
        IEnumerator Attend()
        {
            mood = Mood.Happy; lookMode = LookMode.Visitor; float idle = 0f, nextSpin = Random.Range(2.5f, 4.5f);
            while (true)
            {
                var v = Feet(Head); float d = Flat(v, transform.position);
                if (posture == Posture.Sit || posture == Posture.Lie)
                {
                    idle += Time.deltaTime;
                    if (d > attendDist + 1.2f || (posture == Posture.Lie && idle > 25f)) { yield return ToStand(); idle = 0f; }
                    else if (posture == Posture.Sit && idle > 3f && FaceErr(v) > 45f) { yield return SitFacing(); idle = 0f; }   // 人绕到旁边：起身转过来再坐
                    else if (posture == Posture.Sit && idle > nextSpin + 12f)                                                   // 坐一会儿又想转圈
                    { yield return Spin(Random.value < 0.6f ? 1 : 2); mood = Mood.Happy; lookMode = LookMode.Visitor; idle = 0f; nextSpin = Random.Range(8f, 14f); }
                    yield return null; continue;
                }
                if (d > attendDist + 0.7f) { MoveStep(v, d > 3f ? ClipSpeed("trot") : ClipSpeed("walk") * 1.6f, attendDist); idle = 0f; }
                else
                {
                    if (spd > 0.03f) MoveStep(transform.position, 0f, 0f); else { Cross("Loco"); anim.SetFloat("Speed", 0f); }
                    if (FaceErr(v) > 30f) Face(v, 150f);
                    idle += Time.deltaTime;
                    if (idle > nextSpin)
                    {
                        float r = Random.value;
                        if (r < 0.35f) yield return Spin(Random.value < 0.6f ? 1 : 2);
                        else if (r < 0.7f && PickSpot(v, 2.8f, out _, out _)) yield return JumpPlay(Random.Range(1, 3), v, 2.8f);
                        else if (d < 1.4f && FaceErr(v) < 30f) { mood = Mood.Excited; yield return Stop(); Bark(); yield return Once("jump_up", Posture.Stand); Log("JUMPUP visitor"); }
                        else { yield return Stop(); yield return Once("play_bow", Posture.Stand); Log("BOW visitor"); }
                        if (posture != Posture.Sit) yield return SitFacing();
                        mood = Mood.Happy; lookMode = LookMode.Visitor; idle = 0f; nextSpin = Random.Range(6f, 11f);
                    }
                }
                yield return null;
            }
        }
        IEnumerator Follow(bool isBall)
        {
            mood = isBall ? Mood.Excited : Mood.Happy; lookMode = LookMode.Point;
            yield return ToStand();
            float lost = 0f;
            while (lost < 1.5f)
            {
                bool ok; Vector3 tgt;
                if (isBall) { ok = ball && (ball.Shown || ball.Rolling || (!ball.Held && ball.SinceThrow < 4f)); tgt = ball ? ball.transform.position : default; }
                else { ok = Time.time - lastHandFollow < 0.3f; tgt = followPt; }
                if (ok) { lost = 0f; lookPt = tgt; } else lost += Time.deltaTime;
                float d = Flat(lookPt, transform.position);
                float vmax = isBall && ball && !ball.Held ? ClipSpeed("gallop") : (d > 1.5f ? ClipSpeed("trot") : ClipSpeed("walk") * 1.8f);
                MoveStep(lookPt, vmax, 0.42f);
                yield return null;
            }
        }
        // 叼球：追到球跟前低头叼起 → 小跑回游客跟前 → 转过来坐下 → 球飞回手里
        IEnumerator Fetch()
        {
            mood = Mood.Excited; lookMode = LookMode.Point; Bark();
            yield return ToStand();
            float t = 0f;
            while (t < 14f && ball && ball.Loose)
            {
                lookPt = ball.transform.position;
                if (Flat(Mouth, lookPt) < 0.16f * sizeK && !ball.Rolling) break;
                MoveStep(lookPt, ClipSpeed("gallop"), 0.3f * sizeK);
                if (spd < 0.05f && !InAir && Flat(transform.position, lookPt) < 0.5f * sizeK && !ball.Rolling) break;
                t += Time.deltaTime; yield return null;
            }
            if (!ball || !ball.Loose) yield break;
            if (Flat(transform.position, ball.transform.position) > 0.75f * sizeK) { Log("FETCH gave up"); ball.ReturnHome(); yield break; }
            yield return Stop(); Face(ball.transform.position, 720f);
            Cross("sniff_idle", 0.12f); yield return Hold(0.4f);                        // 低头
            ball.Carry(this); Log("FETCH picked"); mood = Mood.Happy; lookMode = LookMode.Visitor;
            t = 0f;
            while (t < 15f && present)
            {
                var v = Feet(Head); if (MoveStep(v, Flat(v, transform.position) > 2.5f ? ClipSpeed("trot") : ClipSpeed("walk") * 1.6f, 0.8f)) break;
                t += Time.deltaTime; yield return null;
            }
            yield return SitFacing();
            if (ball && ball.Carried) { ball.Deliver(); Log("FETCH delivered"); }
            yield return Hold(1.2f);
        }
        IEnumerator Shake(int k)
        {
            mood = Mood.Happy; lookMode = LookMode.Point; lookPt = hands[k].ok ? hands[k].p : Nose;
            yield return ToSit();
            float t = 0f; while (t < 0.6f && hands[k].ok && FaceErr(hands[k].p) > 12f) { Face(hands[k].p, 120f); t += Time.deltaTime; yield return null; }
            yield return Once("paw_up", Posture.Paw); Cross("paw_hold"); Log("SHAKE paw up");
            t = 0f;
            while (t < 6f) { bool near = hands[k].ok && Vector3.Distance(hands[k].p, Nose) < 0.6f; if (hands[k].ok) lookPt = hands[k].p; if (!near && t > 1.5f) break; t += Time.deltaTime; yield return null; }
            yield return Once("paw_down", Posture.Sit); Cross("sit_idle"); lookMode = LookMode.Visitor;
            yield return Hold(2f);
        }
        IEnumerator LieCmd() { mood = Mood.Happy; lookMode = LookMode.Visitor; yield return ToLie(); yield return Hold(8f); }
        IEnumerator Roll()
        {
            mood = Mood.Excited; lookMode = LookMode.None;
            yield return ToLie(); yield return Once("roll", Posture.Lie); Cross("lie_idle"); Log("ROLL done");
            lookMode = LookMode.Visitor; yield return Hold(3f);
        }
        IEnumerator Spin(int turns = 2)
        {
            mood = Mood.Excited; lookMode = LookMode.None;
            yield return ToStand(); yield return Stop();
            var c = C.TryGetValue("spin", out var cc) ? cc : null; float v = c != null ? c.speed : 1.2f; float w = c != null ? c.yawDegPerSec : 360f;
            Cross("spin", 0.15f); anim.SetFloat("Mul", 1f);
            float total = 360f * turns, done = 0f;
            while (done < total)
            {
                float dt = Time.deltaTime; float a = w * dt; done += a;
                transform.Rotate(0f, -a, 0f);                                          // 片段是向左转（俯视逆时针）
                Place(transform.position + transform.forward * v * dt);
                yield return null;
            }
            Cross("Loco", 0.2f); anim.SetFloat("Speed", 0f); Log("SPIN done " + turns);
            mood = Mood.Happy; lookMode = LookMode.Visitor;
            yield return SitFacing(); yield return Hold(1.5f);
        }
        IEnumerator SitCmd() { mood = Mood.Happy; lookMode = LookMode.Visitor; yield return SitFacing(); yield return Hold(6f); }
        IEnumerator SleepCmd() { mood = Mood.Sleep; lookMode = LookMode.None; yield return ToLie(); yield return Once("curl_down", Posture.Sleep); Cross("sleep", 0.3f); yield return Hold(20f); }

        void Bark() { if (voice && barks != null && barks.Length > 0) voice.PlayOneShot(barks[Random.Range(0, barks.Length)]); }

        // ———————————————— 决策 ————————————————
        public void Command(string c)
        {
            switch (c)
            {
                case "shake": Run(Shake(2), "shake", 4); break;
                case "lie": Run(LieCmd(), "lie", 4); break;
                case "roll": Run(Roll(), "roll", 4); break;
                case "spin": Run(Spin(), "spin", 4); break;
                case "sit": Run(SitCmd(), "sit", 4); break;
                case "greet": greeted = false; Run(Greet(), "greet", 2); break;
                case "sleep": Run(SleepCmd(), "sleep", 4); break;
                case "sniff": Run(Autonomous(), "autonomous", 0); break;
            }
        }
        /// <summary>验证用：走到某点（路上会跳 / 扑）</summary>
        public void GoTo(Vector3 p) { Run(GoToR(p), "goto", 4); }
        /// <summary>验证用：跳着玩</summary>
        public void Play() { Run(JumpPlay(2, transform.position, 4f), "jumpplay", 4); }
        public int YieldCount { get; private set; }
        IEnumerator MoveAway()
        {
            mood = Mood.Happy; lookMode = LookMode.Visitor; YieldCount++;
            yield return ToStand();
            Vector3 v = Feet(Head), away = transform.position - v; away.y = 0f; if (away.sqrMagnitude < 1e-4f) away = -transform.forward; away.Normalize();
            Vector3 goal = NearestWalk(v + away * 1.0f, 0.8f);
            float t = 0f; while (t < 3f && !MoveStep(goal, ClipSpeed("trot"), 0.15f)) { t += Time.deltaTime; yield return null; }
            yield return SitFacing();
        }
        IEnumerator GoToR(Vector3 p)
        {
            mood = Mood.Happy; lookMode = LookMode.None; yield return ToStand();
            float t = 0f; while (t < 15f && !MoveStep(p, ClipSpeed("trot"), 0.15f)) { t += Time.deltaTime; yield return null; }
        }

        void LateUpdate() { FixBody(); }
        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0f || !anim) return;
            cam = Camera.main;
            AirTick(dt); jumpCool -= dt;
            Gestures(dt);
            cmdCool -= dt;
            // 人来人走
            float vd = Flat(Head, transform.position);
            if (present) presentT += dt;
            if (vd < greetDist) { if (!present) presentT = 0f; present = true; awayT = 0f; }
            else if (present && vd > leaveDist) { awayT += dt; if (awayT > 6f) { present = false; greeted = false; Log("VISITOR left"); } }
            if (ball && (ball.Shown || ball.Rolling)) lastBallSeen = Time.time;
            if (ball && ball.Loose && !ball.Rolling && ball.SinceThrow > 2.5f && !Reachable(ball.transform.position)) { ball.ReturnHome(); Log("BALL unreachable → home"); }

            // 编辑器快捷键
            if (Application.isEditor && !Application.isBatchMode)
            {
                string[] ks = { "shake", "lie", "roll", "spin", "sit", "greet", "sleep", "sniff" };
                for (int i = 0; i < ks.Length; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Command(ks[i]);
            }

            // 手势命令（优先级 4）
            if (cmdCool <= 0f && jumpPhase == 0 && (level < 4 || routine == "lie" || routine == "sit" || routine == "sleep"))   // 趴着 / 坐着 / 睡着等指令时可以接着下一个手势
            {
                if (evShake && posture != Posture.Sleep) { Run(Shake(shakeHand), "shake", 4); cmdCool = 1.5f; }
                else if (evCircle) { if (posture == Posture.Lie || posture == Posture.Sleep) Run(Roll(), "roll", 4); else Run(Spin(), "spin", 4); cmdCool = 1.5f; }
                else if (evDown && posture != Posture.Lie && posture != Posture.Sleep) { Run(LieCmd(), "lie", 4); cmdCool = 1.5f; }
            }
            // 跟球 / 跟手（3）
            bool wantBall = ball && (ball.Shown || ball.Rolling) && Flat(ball.transform.position, transform.position) < areaRadius * 2f && present;
            bool wantFetch = ball && ball.Loose && present && posture != Posture.Sleep && Flat(ball.transform.position, transform.position) < areaRadius * 2f;
            if (wantFetch && routine != "fetch" && (level < 3 || routine == "follow_ball")) Run(Fetch(), "fetch", 3);
            else if (level < 3 && wantBall && !ball.Loose && !ball.Carried) Run(Follow(true), "follow_ball", 3);
            else if (level < 3 && followHand && present && posture != Posture.Sleep) Run(Follow(false), "follow_hand", 3);
            // 打招呼（2）/ 陪着（1）/ 自己玩（0）
            if ((level < 2 || routine == "sleep" || routine == "lie" || routine == "sit") && present && !greeted)
            {
                bool resting = posture == Posture.Sleep || (routine == "autonomous" && posture == Posture.Lie);
                if (!resting || vd < wakeDist || presentT > 3f) Run(Greet(), "greet", 2);   // 睡着的：人走近或者人来了 3 秒就醒
            }
            // 人走到狗身上：站着就往旁边让一步；坐 / 趴着被踩超过半秒就起来走开
            if (present && jumpPhase == 0 && routine != "fetch" && routine != "shake" && level < 4)
            {
                float vb = VisitorToBody();
                if (vb < 0.32f)
                {
                    bodyHitT += dt;
                    if (posture == Posture.Stand && routine != "moveaway") { Vector3 aw = transform.position - Head; aw.y = 0f; if (aw.sqrMagnitude > 1e-4f) Place(transform.position + aw.normalized * 0.9f * dt); }
                    if (bodyHitT > 0.5f && routine != "moveaway") { Run(MoveAway(), "moveaway", 3); bodyHitT = 0f; }
                }
                else bodyHitT = 0f;
            }
            if (cur == null)
            {
                if (present && greeted) Run(Attend(), "attend", 1);
                else if (!present) Run(Autonomous(), "autonomous", 0);
            }
            else if ((level == 1 || level == 2) && !present) Run(Autonomous(), "autonomous", 0);

            // 看向 + 摇尾
            if (look)
            {
                bool rolling = curState == "roll" || curState == "curl_down" || curState == "sleep" || curState == "wake" || curState == "spin";
                bool sniff = curState.StartsWith("sniff");
                Vector3 hp; bool handNear = HandNear(out hp, 0.9f);
                if (rolling || sniff || lookMode == LookMode.None) { look.hasTarget = false; }
                else if (lookMode == LookMode.Point) { look.hasTarget = true; look.target = lookPt; }
                else if (present) { look.hasTarget = true; look.target = handNear ? hp : Head; }
                else look.hasTarget = false;
                look.lookWeight = lookW;
                // 眼睛：醒着、人在就盯着人（追球 / 跟球时看球）
                bool chasing = routine == "fetch" || routine == "follow_ball";
                look.hasEyeTarget = present && posture != Posture.Sleep && curState != "sleep" && curState != "curl_down" && curState != "roll";
                look.eyeTarget = chasing && lookMode == LookMode.Point ? lookPt : Head;
                // 笑：游客在跟前（2.5 m 内、狗大致朝着人），心情高兴 / 兴奋
                look.smile = present && !rolling && !sniff && (mood == Mood.Happy || mood == Mood.Excited) && Flat(Head, transform.position) < 2.5f && FaceErr(Head) < 70f ? 1f : 0f;
                switch (mood)
                {
                    case Mood.Excited: look.wagAmp = 32f; look.wagHz = 3.6f; break;
                    case Mood.Happy: look.wagAmp = 20f; look.wagHz = 2.4f; break;
                    case Mood.Calm: look.wagAmp = 6f; look.wagHz = 1.0f; break;
                    default: look.wagAmp = 0f; look.wagHz = 0.5f; break;
                }
                if (rolling && mood != Mood.Excited) look.wagAmp = 0f;
            }
        }
    }
}
