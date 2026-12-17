// 程序化骨骼姿势。GLB 不带动画，这里每帧从静止姿势出发叠加：身体 → 腿 → 颈/头 → 翅 → 尾。
// 所有旋转都绕"鸟自身坐标轴"（由静止姿势 盆骨→头 的方向算出），和骨骼局部轴、导入手性无关。
// 骨名（Blender 绑骨 bl_birdrig.py 出的）：pelvis neck1..n head tail wing1.L/R wing2.L/R thigh/shank/foot.L/R
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Birds
{
    [System.Serializable]
    public struct BirdPose
    {
        public float bodyPitch, bodyRoll, bodyRise;          // 前倾(+低头,度) / 侧倾(度) / 抬高(占身高比例)
        public float neckPitch, neckYaw, headPitch, headYaw, headRoll; // 俯仰 +向下，偏航 +向右，歪头
        public float wingL, wingR;                           // 张翅 0..1
        public float tailLift, tailYaw;                      // 度
        public float legL, legR, liftL, liftR;               // 额外前后摆(度，+往前) / 抬脚 0..1

        public static BirdPose Lerp(BirdPose a, BirdPose b, float t, float th)
        {
            a.bodyPitch += (b.bodyPitch - a.bodyPitch) * t; a.bodyRoll += (b.bodyRoll - a.bodyRoll) * t; a.bodyRise += (b.bodyRise - a.bodyRise) * t;
            a.neckPitch += (b.neckPitch - a.neckPitch) * th; a.neckYaw += (b.neckYaw - a.neckYaw) * th;
            a.headPitch += (b.headPitch - a.headPitch) * th; a.headYaw += (b.headYaw - a.headYaw) * th; a.headRoll += (b.headRoll - a.headRoll) * th;
            a.wingL += (b.wingL - a.wingL) * t; a.wingR += (b.wingR - a.wingR) * t;
            a.tailLift += (b.tailLift - a.tailLift) * t; a.tailYaw += (b.tailYaw - a.tailYaw) * t;
            a.legL += (b.legL - a.legL) * t; a.legR += (b.legR - a.legR) * t; a.liftL += (b.liftL - a.liftL) * t; a.liftR += (b.liftR - a.liftR) * t;
            return a;
        }

        public static BirdPose operator +(BirdPose a, BirdPose b)
        {
            a.bodyPitch += b.bodyPitch; a.bodyRoll += b.bodyRoll; a.bodyRise += b.bodyRise;
            a.neckPitch += b.neckPitch; a.neckYaw += b.neckYaw; a.headPitch += b.headPitch; a.headYaw += b.headYaw; a.headRoll += b.headRoll;
            a.wingL += b.wingL; a.wingR += b.wingR; a.tailLift += b.tailLift; a.tailYaw += b.tailYaw;
            a.legL += b.legL; a.legR += b.legR; a.liftL += b.liftL; a.liftR += b.liftR;
            return a;
        }
    }

    [DisallowMultipleComponent]
    public class BirdRig : MonoBehaviour
    {
        [HideInInspector] public BirdProfile P;
        [HideInInspector] public BirdPose target;   // 姿势目标（平滑过去）
        [HideInInspector] public BirdPose add;      // 快动作（啄、抖、嘎），不平滑，每帧由大脑重写
        [HideInInspector] public float speed;       // 当前移动速度 m/s（腿跟着走）
        [HideInInspector] public float flap;        // 扇翅 0..1
        [HideInInspector] public float beak;        // 张嘴 0..1（大脑按叫声响度给；模型要有 jaw 骨）
        [Tooltip("身体/翅膀跟随速度、头颈跟随速度（越大越快）")] public float bodyRate = 10f, headRate = 22f;
        [Tooltip("看不见时不摆骨头（省 CPU）")] public bool skipWhenInvisible = true;

        public BirdPose cur;
        float gait, phase, flapPhase;
        bool posedOnce;
        bool inited;
        Transform pelvis, head, tail, jaw;
        Vector3 jawLatLocal;
        float beakCur;
        readonly List<Transform> neck = new List<Transform>();
        readonly Transform[] wing1 = new Transform[2], wing2 = new Transform[2], thigh = new Transform[2], shank = new Transform[2], foot = new Transform[2];
        readonly List<Transform> bones = new List<Transform>();
        Quaternion[] restRot;
        Vector3 pelvisRestPos, fwdLocal = Vector3.forward;
        Renderer rend;

        public bool Ok => pelvis && head;
        public Vector3 Forward => transform.TransformDirection(fwdLocal);   // 鸟的水平前向（世界）
        public Vector3 HeadPos => head ? head.position : transform.position + transform.up * (P != null ? P.height : 0.3f);
        public bool Visible => !rend || rend.isVisible;

        public string DebugWings()
        {
            Init();
            string N(Transform t) => t ? t.name : "NULL";
            var names = new System.Text.StringBuilder();
            foreach (var t in GetComponentsInChildren<Transform>(true)) names.Append(t.name).Append(",");
            string parentOf(Transform t) => t && t.parent ? t.parent.name : "NULL";
            return "wing1L=" + N(wing1[0]) + " wing1R=" + N(wing1[1]) + " wing2L=" + N(wing2[0]) + " wing2R=" + N(wing2[1])
                + " | wing1L.parent=" + parentOf(wing1[0]) + " wing2L.parent=" + parentOf(wing2[0])
                + " wing2L.isChildOfWing1L=" + (wing2[0] && wing1[0] && wing2[0].IsChildOf(wing1[0]))
                + " | allBones=" + names.ToString();
        }

        static string Key(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        void Awake() => Init();

        public void Init()
        {
            if (inited) return;
            inited = true;
            var map = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) { var k = Key(t.name); if (!map.ContainsKey(k)) map[k] = t; }
            Transform F(string k) => map.TryGetValue(k, out var t) ? t : null;
            pelvis = F("pelvis"); head = F("head"); tail = F("tail"); jaw = F("jaw");
            for (int i = 1; i <= 6; i++) { var n = F("neck" + i); if (n) neck.Add(n); }
            string[] sd = { "l", "r" };
            for (int s = 0; s < 2; s++)
            {
                wing1[s] = F("wing1" + sd[s]); wing2[s] = F("wing2" + sd[s]);
                thigh[s] = F("thigh" + sd[s]); shank[s] = F("shank" + sd[s]); foot[s] = F("foot" + sd[s]);
            }
            void A(Transform t) { if (t && !bones.Contains(t)) bones.Add(t); }
            A(pelvis); foreach (var n in neck) A(n); A(head); A(tail); A(jaw);
            for (int s = 0; s < 2; s++) { A(wing1[s]); A(wing2[s]); A(thigh[s]); A(shank[s]); A(foot[s]); }
            restRot = new Quaternion[bones.Count];
            for (int i = 0; i < bones.Count; i++) restRot[i] = bones[i].localRotation;
            rend = GetComponentInChildren<SkinnedMeshRenderer>();
            if (!rend) rend = GetComponentInChildren<Renderer>();
            if (!Ok) { Debug.LogWarning("[DscBirds] " + name + " 找不到 pelvis/head 骨骼，姿势不生效"); return; }
            pelvisRestPos = pelvis.localPosition;
            Vector3 f = Vector3.ProjectOnPlane(head.position - pelvis.position, transform.up);
            fwdLocal = f.sqrMagnitude > 1e-8f ? transform.InverseTransformDirection(f.normalized) : Vector3.forward;
            if (jaw) jawLatLocal = jaw.InverseTransformDirection(Vector3.Cross(transform.up, Forward));   // 下喙开合轴 = 静止时鸟的左右轴（跟着头一起转）
        }

        /// 静止姿势下 头骨→最低脚骨 的高度 ÷ 0.85 ≈ 模型身高（用于自动缩放，误差约 ±10%）
        public float MeasureHeight()
        {
            Init();
            if (!Ok) return 0f;
            float low = float.MaxValue; Vector3 up = transform.up;
            foreach (var t in foot) if (t) low = Mathf.Min(low, Vector3.Dot(t.position, up));
            foreach (var t in shank) if (t && low == float.MaxValue) low = Vector3.Dot(t.position, up);
            if (low == float.MaxValue) low = Vector3.Dot(transform.position, up);
            return (Vector3.Dot(head.position, up) - low) / 0.85f;
        }

        // 翅根转动：外段（wing2）不是翅根子骨时（公鸡模型）要一起绕翅根转，否则只转了半只翅膀
        void RotWing(int s, Quaternion q)
        {
            var w1 = wing1[s]; if (!w1) return;
            Vector3 pv = w1.position;
            w1.rotation = q * w1.rotation;
            var w2 = wing2[s];
            if (w2 && !w2.IsChildOf(w1)) w2.SetPositionAndRotation(pv + q * (w2.position - pv), q * w2.rotation);
        }

        static void Rot(Transform t, Vector3 axis, float deg)
        {
            if (t && deg != 0f && axis.sqrMagnitude > 1e-10f) t.rotation = Quaternion.AngleAxis(deg, axis.normalized) * t.rotation;
        }

        void LateUpdate()
        {
            if (!Ok) return;
            if (P == null) P = BirdProfile.Preset(BirdKind.Hen);
            float dt = Time.deltaTime;
            float ws = Mathf.Max(0.05f, P.walkSpeed);
            float sp = Mathf.Abs(speed);
            gait = Mathf.MoveTowards(gait, sp > 0.02f ? Mathf.Min(1f, 0.4f + sp / ws) : 0f, dt * 4f);
            if (gait > 0.001f) phase = Mathf.Repeat(phase + dt * P.stepHz * Mathf.Clamp(sp / ws, 0.6f, 2.5f), 1f);
            flapPhase = Mathf.Repeat(flapPhase + dt * P.flapHz, 1f);
            cur = BirdPose.Lerp(cur, target, 1f - Mathf.Exp(-bodyRate * dt), 1f - Mathf.Exp(-headRate * dt));
            beakCur = Mathf.MoveTowards(beakCur, Mathf.Clamp01(beak), dt * (beak > beakCur ? 14f : 8f));   // 张嘴快、合嘴稍慢
            if (skipWhenInvisible && !Visible && posedOnce) return;   // 至少摆一次：展翅模型的静止骨架是张翅的，没摆过就被看到会闪一帧张翅
            posedOnce = true;
            Apply(cur + add, sp);
        }

        void Apply(BirdPose p, float sp)
        {
            for (int i = 0; i < bones.Count; i++) bones[i].localRotation = restRot[i];
            pelvis.localPosition = pelvisRestPos;

            Vector3 up = transform.up, fwd = Forward, right = Vector3.Cross(up, fwd), down = -up;
            float w = phase * Mathf.PI * 2f;
            float H = P.height;
            float run = Mathf.Clamp01((sp - P.walkSpeed) / Mathf.Max(0.05f, P.runSpeed - P.walkSpeed));

            // —— 身体：起伏、前倾、侧倾 ——
            float bob = -gait * P.bobFrac * H * Mathf.Abs(Mathf.Sin(w));
            pelvis.position += up * (bob + p.bodyRise * H);
            float pitch = p.bodyPitch + run * P.runLean;
            float roll = p.bodyRoll + gait * P.waddleDeg * Mathf.Sin(w);
            Quaternion D = Quaternion.AngleAxis(roll, fwd) * Quaternion.AngleAxis(pitch, right);
            pelvis.rotation = D * pelvis.rotation;
            Quaternion Dinv = Quaternion.Inverse(D);

            // —— 腿：大腿反转回竖直，再按步态摆 ——
            Vector3 swingAx = Vector3.Cross(down, fwd);   // 正角 = 腿往前摆
            for (int s = 0; s < 2; s++)
            {
                if (!thigh[s]) continue;
                if (thigh[s].IsChildOf(pelvis)) thigh[s].rotation = Dinv * thigh[s].rotation;
                float ph = w + (s == 0 ? 0f : Mathf.PI);
                float swing = gait * P.strideDeg * Mathf.Sin(ph) + (s == 0 ? p.legL : p.legR);
                float lift = Mathf.Max(gait * Mathf.Max(0f, Mathf.Cos(ph)), s == 0 ? p.liftL : p.liftR);
                Rot(thigh[s], swingAx, swing + lift * P.liftDeg * 0.3f);
                Rot(shank[s], swingAx, -lift * P.liftDeg);
                Rot(foot[s], swingAx, lift * P.liftDeg * 0.7f);
            }

            // —— 颈、头 ——
            float thr = 0f;
            if (P.headBob && gait > 0.01f)
            {
                float u = Mathf.Repeat(phase * 2f, 1f);   // 每步一次：头定住（颈慢慢缩）→ 往前一顶
                thr = (u < 0.75f ? 1f - 2f * (u / 0.75f) : -1f + 2f * ((u - 0.75f) / 0.25f)) * gait * P.thrustDeg;
            }
            int n = neck.Count;
            float acc = 0f;
            for (int i = 0; i < n; i++)
            {
                float y = p.neckYaw / n; acc += y;
                Rot(neck[i], up, y);
                Rot(neck[i], Quaternion.AngleAxis(acc, up) * right, p.neckPitch / n + (i == 0 ? thr : 0f));
            }
            float yawTot = p.neckYaw + p.headYaw;
            Quaternion yq = Quaternion.AngleAxis(yawTot, up);
            Vector3 rightH = yq * right, fwdH = yq * fwd;
            Rot(head, up, p.headYaw);
            Rot(head, rightH, p.headPitch - thr);
            Rot(head, Quaternion.AngleAxis(pitch + p.neckPitch + p.headPitch, rightH) * fwdH, p.headRoll);
            if (jaw && P.jawDeg > 0f && beakCur > 0.001f) Rot(jaw, jaw.TransformDirection(jawLatLocal), beakCur * P.jawDeg);   // 正角 = 下喙往下张

            // —— 翅膀：从收拢方向转向"侧上方"，再绕前向轴扇 ——
            float fs = Mathf.Sin(flapPhase * Mathf.PI * 2f);
            for (int s = 0; s < 2; s++)
            {
                if (!wing1[s]) continue;
                float open = P.wingNoOpen ? 0f : Mathf.Clamp01(s == 0 ? p.wingL : p.wingR);
                Vector3 lat = s == 0 ? -right : right;
                Vector3 flapAx = Vector3.Cross(lat, up);  // 正角 = 往上甩
                // 收拢姿势（静止骨架张着翅膀的模型：下压 + 往后贴身）和张开姿势（侧上方）之间按 open 平滑过渡；
                // 12-13 原来两种转动各按比例叠加，半张（受惊、跑、扑腾时 0.15–0.75）会扭成一团
                float sb = s == 0 ? -1f : 1f;
                float fixD = s == 1 && P.wingRestFixDegR > -900f ? P.wingRestFixDegR : P.wingRestFixDeg, backD = s == 1 && P.wingRestBackDegR > -900f ? P.wingRestBackDegR : P.wingRestBackDeg;
                Quaternion qFold = Quaternion.AngleAxis(sb * backD, up) * Quaternion.AngleAxis(-fixD, flapAx);
                Quaternion qOpen = Quaternion.identity;
                if (wing2[s])
                {
                    Vector3 now = (wing2[s].position - wing1[s].position).normalized;
                    if (P.wingFoldToDir)
                    {
                        float dr = P.wingFoldDrop * Mathf.Deg2Rad;
                        Vector3 tf = (-fwd * Mathf.Cos(dr) - up * Mathf.Sin(dr) + lat * 0.12f).normalized;
                        qFold = Quaternion.AngleAxis(sb * P.wingFoldTwist, tf) * Quaternion.FromToRotation(now, tf);
                    }
                    Vector3 tgt = (lat + up * 0.35f).normalized;
                    Vector3 ax = Vector3.Cross(now, tgt);
                    if (ax.sqrMagnitude < 1e-8f) ax = fwd;
                    qOpen = Quaternion.AngleAxis(Vector3.Angle(now, tgt), ax.normalized);
                }
                if (P.wingFoldedRest)
                {
                    // 12-14：静止就是合拢的翅膀片（贴在身侧、往下垂），张开 = 绕身体前后轴把它从"朝下"掀到"侧上方"
                    float e = P.wingOpenElevDeg * Mathf.Deg2Rad;
                    qFold = Quaternion.identity;
                    qOpen = Quaternion.FromToRotation(-up, (lat * Mathf.Cos(e) + up * Mathf.Sin(e)).normalized);
                }
                RotWing(s, Quaternion.Slerp(qFold, qOpen, open));
                if (P.wingRestTipDeg != 0f && !P.wingFoldedRest) Rot(wing2[s], up, sb * P.wingRestTipDeg * (1f - open));
                // 12-13 晚：收着翅膀时不再抖（原来 max(open,0.3) 让收拢的翅膀在跑/警觉时乱甩）
                RotWing(s, Quaternion.AngleAxis(flap * fs * P.flapDeg * open, flapAx.normalized));
                Rot(wing2[s], flapAx, flap * Mathf.Sin(flapPhase * Mathf.PI * 2f - 0.9f) * P.flapDeg * 0.4f * open);
            }

            // —— 尾巴 ——
            if (tail)
            {
                Rot(tail, Vector3.Cross(-fwd, up), p.tailLift);
                Rot(tail, up, p.tailYaw + gait * P.tailWagDeg * Mathf.Sin(w));
            }
        }
    }
}
