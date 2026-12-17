// 互动狗：动画之上叠加的程序动作——头颈自动对准目标（看人 / 看手 / 看球）、摇尾巴、对着游客笑。
// 在 Animator 之后（LateUpdate）改骨骼，所以任何动作片段（走、坐、握手……）里都能看向目标、摇尾。
// 12-13 修：① 下颌、耳朵挂在 ORG-spine.011 下，不在 DEF 头颈链上——转头时把同样的转动加给它，嘴不再被撕开；
//          ② 头的左右 / 上下转角按身体限幅，不再扭到身后；③ 尾巴骨链父子顺序是反的（.003 挂在 .002 下），
//          改成整条尾巴绕尾根、沿垂直于尾巴的轴摆，不拧尾巴；④ 加“笑”：下颌微张 + 嘴角后拉（blendshape smile）+ 耳朵放松。
// 12-14：⑤ 眼球（DEF-eye.L / R，挂在头骨下，Blender 里按眼窝拟合的球）转向 eyeTarget（游客的头），相对眼睛正前方最多 eyeMax 度。
using UnityEngine;

namespace Dsc.Dog
{
    [DefaultExecutionOrder(100)]
    public class DogLook : MonoBehaviour
    {
        [Tooltip("颈到头，从根到头（DEF-spine.008 … DEF-spine.011）")] public Transform[] neck;
        [Tooltip("每节分到的转角比例（加起来 = 1）")] public float[] neckShare = { 0.25f, 0.3f, 0.25f, 0.2f };
        [Tooltip("尾巴骨（顺序不限）")] public Transform[] tail;
        [Tooltip("髋（DEF-spine.004）：头部位置就是尾根")] public Transform hips;
        [Tooltip("头每帧最多在动画姿势上再转多少度")] public float maxAngle = 50f;
        [Tooltip("相对身体：左右最多 / 抬头最多 / 低头最多（度）")] public float maxYaw = 45f, maxPitchUp = 30f, maxPitchDown = 40f;
        [Tooltip("头转向目标的平滑时间（秒）")] public float smoothTime = 0.18f;
        [Tooltip("尾尖摆角 = wagAmp × 这个倍数")] public float wagTipGain = 1.6f;
        [Tooltip("笑：下颌张开（度）、耳朵往后放（度）")] public float smileJaw = 12f, smileEar = 12f;
        [Tooltip("眼球骨（DEF-eye.L、DEF-eye.R）")] public Transform[] eyes;
        [Tooltip("眼球最多转多少度 / 跟目标的平滑时间（秒）")] public float eyeMax = 28f, eyeSmooth = 0.07f;

        // —— 由 DogBrain 每帧设置 ——
        [System.NonSerialized] public bool hasTarget;
        [System.NonSerialized] public Vector3 target;
        [System.NonSerialized] public float lookWeight;            // 0 = 完全按动画，1 = 对准目标
        [System.NonSerialized] public float wagAmp = 10f;          // 摇尾幅度（度）
        [System.NonSerialized] public float wagHz = 1.5f;          // 摇尾频率
        [System.NonSerialized] public float smile;                 // 0 = 平常，1 = 笑
        [System.NonSerialized] public bool hasEyeTarget;
        [System.NonSerialized] public Vector3 eyeTarget;           // 眼睛盯着的点（游客的头）
        Quaternion[] eyeRest; Vector3[] eyeFwd; Vector3 eTgt, eVel; bool eInit; float eW;
        /// <summary>验证用：眼睛现在偏离正前方多少度（左、右）</summary>
        public float EyeAngle(int i) => eyes != null && i < eyes.Length && eyes[i] && eyeRest != null ? Quaternion.Angle(eyes[i].localRotation, eyeRest[i]) : 0f;

        Transform body, headAttach, jaw; Transform[] ears; SkinnedMeshRenderer smr; int smileIdx = -1;
        Vector3 headFwdLocal, hipsUpLocal; bool ready;
        float w, wagA, wagF, phase, sm; Vector3 tgt, tgtVel; bool tgtInit;
        Vector3[] jt; Transform[] tailOrd; Vector3[] tp0, tpN; Quaternion[] tr0, trN; int[] tailGeo; bool tailHeadAtTip;
        Vector3 haLp, haSetLp; Quaternion haLr, haSetLr; bool haSet;     // ORG 骨可能没有动画曲线：上一帧改过、动画没覆盖，就先还原，免得越转越多

        public Vector3 HeadPos => neck != null && neck.Length > 0 ? neck[neck.Length - 1].position : transform.position;
        public Vector3 HeadFwd => ready ? neck[neck.Length - 1].TransformDirection(headFwdLocal) : transform.forward;

        static Transform Find(Transform r, string n) { foreach (var t in r.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
        static int Depth(Transform t) { int d = 0; while (t.parent) { t = t.parent; d++; } return d; }

        /// <summary>在绑定姿势（站立）下调用一次：记下头的“鼻子方向”和髋的“朝上方向”，找下颌 / 耳朵 / 笑的 blendshape</summary>
        public void Bind(Transform bodyT)
        {
            if (neck == null || neck.Length == 0 || !hips) return;
            body = bodyT;
            headFwdLocal = neck[neck.Length - 1].InverseTransformDirection(body.forward);
            hipsUpLocal = hips.InverseTransformDirection(body.up);
            headAttach = Find(transform, "ORG-spine.011");                       // 下颌、耳朵的共同父骨
            jaw = Find(transform, "DEF-jaw");
            ears = new[] { Find(transform, "DEF-ear1.L"), Find(transform, "DEF-ear1.R") };
            smr = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr && smr.sharedMesh) smileIdx = smr.sharedMesh.GetBlendShapeIndex("smile");
            if (tail != null && tail.Length > 0)
            {
                tailOrd = (Transform[])tail.Clone();
                System.Array.Sort(tailOrd, (a, b) => Depth(a).CompareTo(Depth(b)));    // 先父后子
                int n = tailOrd.Length;
                tp0 = new Vector3[n]; tr0 = new Quaternion[n]; tpN = new Vector3[n]; trN = new Quaternion[n];
                // 尾根 → 尾尖的顺序：骨链两端哪头离髋近哪头是尾根（父子顺序可能是反的；卷尾时不能按距离逐个排）
                var hp = hips.position; var to = tailOrd;
                bool rev = Vector3.Distance(to[n - 1].position, hp) < Vector3.Distance(to[0].position, hp);
                tailGeo = new int[n]; for (int i = 0; i < n; i++) tailGeo[i] = rev ? n - 1 - i : i;
                // 骨头原点在每节的尾尖一侧（Rigify 尾巴骨从尾尖指向身体）还是尾根一侧：看离髋最近那根骨头的原点是不是贴着髋
                float d0 = Vector3.Distance(to[tailGeo[0]].position, hp), seg = n > 1 ? Vector3.Distance(to[tailGeo[1]].position, to[tailGeo[0]].position) : d0;
                tailHeadAtTip = d0 > seg * 0.3f;
                var sb = new System.Text.StringBuilder("DOGTAIL bind headAtTip=" + tailHeadAtTip + " d0=" + d0.ToString("F3") + " seg=" + seg.ToString("F3") + " :");
                foreach (int i in tailGeo) sb.Append(" " + to[i].name + "(p=" + (to[i].parent ? to[i].parent.name : "-") + ")");
                Debug.Log(sb.ToString());
            }
            // 眼球：骨头 Y 轴（Blender 里 头→尾 = 眼睛朝向）一般就是正前方；挑和“头朝前 + 往外 30°”最像的那根轴，防止轴向换算出错
            if (eyes != null && eyes.Length > 0)
            {
                eyeRest = new Quaternion[eyes.Length]; eyeFwd = new Vector3[eyes.Length];
                var sb = new System.Text.StringBuilder("DOGEYE bind");
                for (int i = 0; i < eyes.Length; i++)
                {
                    var e = eyes[i]; if (!e) continue; eyeRest[i] = e.localRotation;
                    float side = Mathf.Sign(Vector3.Dot(e.position - neck[neck.Length - 1].position, body.right));
                    Vector3 expect = (body.forward + body.right * side * 0.55f).normalized;
                    Vector3[] ax = { Vector3.up, -Vector3.up, Vector3.forward, -Vector3.forward, Vector3.right, -Vector3.right };
                    Vector3 best = Vector3.up; float bd = -2f;
                    foreach (var a in ax) { float d = Vector3.Dot(e.TransformDirection(a), expect); if (d > bd) { bd = d; best = a; } }
                    eyeFwd[i] = best;
                    var wf = e.TransformDirection(best);
                    sb.Append(" " + e.name + " axis " + best + " dot " + bd.ToString("F2") + " yawOut " + Vector3.SignedAngle(body.forward, Vector3.ProjectOnPlane(wf, body.up), body.up).ToString("F0") + " pitch " + (Mathf.Asin(Mathf.Clamp(Vector3.Dot(wf, body.up), -1f, 1f)) * Mathf.Rad2Deg).ToString("F0"));
                }
                Debug.Log(sb.ToString());
            }
            ready = true;
        }

        void LateUpdate()
        {
            if (!ready) return;
            float dt = Time.deltaTime;
            var head = neck[neck.Length - 1];
            // —— 看向 ——
            float wantW = hasTarget ? Mathf.Clamp01(lookWeight) : 0f;
            w = Mathf.MoveTowards(w, wantW, dt * 2.2f);
            if (hasTarget)
            {
                if (!tgtInit) { tgt = target; tgtInit = true; }
                tgt = Vector3.SmoothDamp(tgt, target, ref tgtVel, smoothTime);
            }
            else tgtInit = false;
            if (headAttach)
            {
                if (haSet && headAttach.localPosition == haSetLp && headAttach.localRotation == haSetLr) headAttach.SetLocalPositionAndRotation(haLp, haLr);
                haLp = headAttach.localPosition; haLr = headAttach.localRotation;
            }
            Vector3 hp0 = head.position; Quaternion hr0 = head.rotation;
            if (w > 0.001f && tgtInit)
            {
                Vector3 fwd = head.TransformDirection(headFwdLocal);
                Vector3 want = tgt - head.position;
                if (want.sqrMagnitude > 1e-4f)
                {
                    // 相对身体限幅：左右 ±maxYaw，抬头 maxPitchUp，低头 maxPitchDown
                    Vector3 lw = body.InverseTransformDirection(want);
                    float yaw = Mathf.Atan2(lw.x, lw.z) * Mathf.Rad2Deg;
                    float pit = Mathf.Atan2(lw.y, new Vector2(lw.x, lw.z).magnitude) * Mathf.Rad2Deg;
                    yaw = Mathf.Clamp(yaw, -maxYaw, maxYaw); pit = Mathf.Clamp(pit, -maxPitchDown, maxPitchUp);
                    want = body.TransformDirection(Quaternion.Euler(-pit, yaw, 0f) * Vector3.forward);
                    Quaternion d = Quaternion.FromToRotation(fwd, want.normalized);
                    d.ToAngleAxis(out float ang, out Vector3 ax);
                    if (ang > 180f) ang -= 360f;
                    ang = Mathf.Clamp(ang, -maxAngle, maxAngle) * w;
                    for (int i = 0; i < neck.Length; i++)
                    {
                        float s = i < neckShare.Length ? neckShare[i] : 0f;
                        neck[i].rotation = Quaternion.AngleAxis(ang * s, ax) * neck[i].rotation;
                    }
                }
            }
            // 下颌、耳朵跟着头走（它们挂在 ORG 链上，不随 DEF 头颈转）
            if (headAttach)
            {
                Quaternion dq = head.rotation * Quaternion.Inverse(hr0);
                headAttach.SetPositionAndRotation(head.position + dq * (headAttach.position - hp0), dq * headAttach.rotation);
                haSetLp = headAttach.localPosition; haSetLr = headAttach.localRotation; haSet = true;
            }
            // —— 眼睛：每帧从静止姿势起算，转向目标（限幅）——
            if (eyes != null && eyeRest != null)
            {
                eW = Mathf.MoveTowards(eW, hasEyeTarget ? 1f : 0f, dt * 3f);
                if (hasEyeTarget) { if (!eInit) { eTgt = eyeTarget; eInit = true; } eTgt = Vector3.SmoothDamp(eTgt, eyeTarget, ref eVel, eyeSmooth); }
                for (int i = 0; i < eyes.Length; i++)
                {
                    var e = eyes[i]; if (!e) continue;
                    e.localRotation = eyeRest[i];
                    if (eW < 0.001f || !eInit) continue;
                    // 中性视线 = 头的正前方（狗看正前方时瞳孔在眼眶正中；眼球本身朝外斜 25° 左右，不能拿它当中性）
                    Vector3 f0 = head.TransformDirection(headFwdLocal), want = eTgt - e.position;
                    if (want.sqrMagnitude < 1e-6f) continue;
                    Quaternion q = Quaternion.FromToRotation(f0, want.normalized); q.ToAngleAxis(out float ang, out Vector3 ax);
                    if (ang > 180f) ang -= 360f;
                    e.rotation = Quaternion.AngleAxis(Mathf.Clamp(ang, -eyeMax, eyeMax) * eW, ax) * e.rotation;
                }
            }
            // —— 笑 ——
            sm = Mathf.MoveTowards(sm, Mathf.Clamp01(smile), dt * 2.5f);
            if (sm > 0.001f)
            {
                Vector3 right = Vector3.Cross(Vector3.up, head.TransformDirection(headFwdLocal)).normalized;
                if (jaw) jaw.rotation = Quaternion.AngleAxis(smileJaw * sm, right) * jaw.rotation;
                foreach (var e in ears) if (e) e.rotation = Quaternion.AngleAxis(-smileEar * sm, right) * e.rotation;
            }
            if (smileIdx >= 0) smr.SetBlendShapeWeight(smileIdx, sm * 100f);
            // —— 摇尾：按尾根 → 尾尖一节节传下去（每节只多转一点，尾尖慢半拍），转轴垂直于尾根那一节，左右摆 ——
            wagA = Mathf.MoveTowards(wagA, wagAmp, dt * 40f);
            wagF = Mathf.MoveTowards(wagF, wagHz, dt * 3f);
            phase += dt * wagF * Mathf.PI * 2f;
            if (tailOrd != null && wagA > 0.05f)
            {
                int n = tailOrd.Length;
                for (int i = 0; i < n; i++) { tp0[i] = tailOrd[i].position; tr0[i] = tailOrd[i].rotation; }
                // 关节点 J0..Jn：骨头原点在尾尖一侧时 J0 = 髋（尾根）、J(k+1) = 第 k 节原点；在尾根一侧时 Jk = 第 k 节原点、尾尖外推
                var J = jt != null && jt.Length == n + 1 ? jt : (jt = new Vector3[n + 1]);
                if (tailHeadAtTip) { J[0] = hips.position; for (int k = 0; k < n; k++) J[k + 1] = tp0[tailGeo[k]]; }
                else
                {
                    for (int k = 0; k < n; k++) J[k] = tp0[tailGeo[k]];
                    J[n] = n > 1 ? J[n - 1] + (J[n - 1] - J[n - 2]) : J[0] - body.forward * 0.1f;
                }
                Vector3 ax = Vector3.Cross(J[1] - J[0], body.right);
                if (ax.sqrMagnitude < 1e-8f) ax = body.up;
                ax.Normalize();
                Quaternion acc = Quaternion.identity; Vector3 nj = J[0];
                for (int k = 0; k < n; k++)
                {
                    float a = wagA * wagTipGain / n * Mathf.Sin(phase - k * 0.45f);
                    acc = Quaternion.AngleAxis(a, ax) * acc;
                    Vector3 nj1 = nj + acc * (J[k + 1] - J[k]);
                    int i = tailGeo[k];
                    tpN[i] = tailHeadAtTip ? nj1 : nj; trN[i] = acc * tr0[i];
                    nj = nj1;
                }
                for (int i = 0; i < n; i++) tailOrd[i].SetPositionAndRotation(tpN[i], trN[i]);   // 先父后子写回
            }
        }
    }
}
