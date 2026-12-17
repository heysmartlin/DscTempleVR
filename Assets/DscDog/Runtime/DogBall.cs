// 互动狗的球。12-13 用户改：走进庭院（狗的活动区）右手的米箩就换成球；按一下右手扳机 = 顺着右手柄指的方向抛出去（狗追过去）。
// 12-14 用户改：扔多远由程序定（手柄方向定朝向，手柄抬高扔远、压低扔近，只落在狗走得到的地上）；球不再自己飘回，由狗叼回来送到手里。
// 只有掉出活动区 / 狗够不着 / 太久没人捡（25 秒）才飘回右手。拿在手里晃（相对头在动）狗会盯着球跟着走。离开庭院球收起来、换回米箩。
// 实地模式校准 / 布置时（扳机另有用处）球回到原处浮着，不响应。编辑器没头显：J 拿起、再按 J 扔（假手在视线前方）。
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;

namespace Dsc.Dog
{
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(150)]   // 在 DogLook(100) 转头之后再把球放到嘴里
    public class DogBall : MonoBehaviour
    {
        [Tooltip("扔出去最近 / 最远（米）：手柄压低到 -35° 扔最近，抬到 +15° 扔最远")] public float minThrow = 1.8f, maxThrow = 4.5f;
        [Tooltip("扔出去多少秒还没被狗叼走就飘回手里（兜底）")] public float maxFlight = 25f;
        [Tooltip("活动范围中心和半径（出了范围就飘回）")] public Vector3 areaCenter; public float areaRadius = 6f;
        [Tooltip("拿球的手：0 左手，1 右手")] public int holdHand = 1;
        [Tooltip("头离活动区中心多近算进了庭院（米，水平）：进来米箩换成球")] public float courtRadius = 5f;

        public static DogBall I;
        /// <summary>游客在庭院里（球在手、米箩收起）</summary>
        public static bool InCourt => I && I.inCourt;
        public static bool HeldAny => I && I.Held;
        bool inCourt; Renderer rend;

        public bool Held => hand >= 0;
        /// <summary>狗叼着</summary>
        public bool Carried => carrier != null;
        DogBrain carrier;
        [System.NonSerialized] public Vector3 lastAim;   // 最近一次程序算的落点（验证用）
        /// <summary>拿在手里晃着（相对头在动）——狗才会去盯着跟；光拿着走路不算</summary>
        public bool Shown => Held && (hand == 2 || waveT > 0f);
        public bool Rolling => !Held && backT >= 1f && rb && !rb.isKinematic && rb.velocity.magnitude > 0.15f;
        public float SinceThrow => Time.time - thrownAt;
        public Vector3 HandPos => handPos;

        Rigidbody rb; Camera cam;
        int hand = -1;                                   // -1 没拿，0 左手，1 右手，2 编辑器假手 / 批处理
        Vector3 restPos; Quaternion restRot;
        Vector3 handPos, prevHand, handVel, prevRel, relVel; Quaternion handRot = Quaternion.identity; bool prevTrig;
        float thrownAt = -99f, stillT, backT = 1f, waveT; Vector3 backFrom; bool backToHand;
        [System.NonSerialized] public Vector3? simHand;  // 批处理：假手位置（非空 = 用它）

        void Awake()
        {
            rb = GetComponent<Rigidbody>(); restPos = transform.position; restRot = transform.rotation; rend = GetComponent<Renderer>(); I = this;
        }
        void OnDestroy() { if (I == this) I = null; }

        public void ResetHome() { restPos = transform.position; restRot = transform.rotation; }
        /// <summary>扔出去落了地、没人拿着（不是在飘回）</summary>
        public bool Loose => !Held && !Carried && backT >= 1f && rb && !rb.isKinematic;
        int RetHand => simHand.HasValue ? 2 : holdHand;
        /// <summary>狗把球叼起来</summary>
        public void Carry(DogBrain d) { carrier = d; hand = -1; rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; backT = 1f; transform.position = d.Mouth; }   // 叼着时关插值，不然位置被物理插值盖掉
        /// <summary>狗松口：掉在地上</summary>
        public void Drop() { if (!carrier) return; carrier = null; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.isKinematic = false; rb.velocity = Vector3.down * 0.3f; rb.drag = 3f; thrownAt = Time.time; }
        /// <summary>狗送到游客跟前：球飞到手里（拿不到手就回原处）</summary>
        public void Deliver()
        {
            if (!carrier) return; carrier = null; rb.interpolation = RigidbodyInterpolation.Interpolate;
            if ((inCourt || simHand.HasValue) && !Blocked() && HandPose(RetHand, out _, out _)) { backFrom = transform.position; backT = 0f; rb.isKinematic = true; backToHand = true; backHand = RetHand; }
            else StartBackToRest();   // 手柄没跟踪上：球回原处（别掉地上让狗一直捡）
        }
        int backHand = 1; Vector3 lastGood;
        /// <summary>狗够不着的地方（花池上 / 墙那边）→ 飘回手里（拿不到手就回原处）</summary>
        public void ReturnHome() { if (Held || backT < 1f) return; StartBack(); }
        void StartBack() { backFrom = transform.position; backT = 0f; rb.isKinematic = true; stillT = 0f; backHand = RetHand; backToHand = (inCourt || simHand.HasValue) && !Blocked() && HandPose(backHand, out _, out _); }

        bool HandPose(int k, out Vector3 p, out Quaternion r)
        {
            p = default; r = Quaternion.identity;
            if (k == 2)
            {
                if (simHand.HasValue) { p = simHand.Value; return true; }
                if (!cam) return false; var t = cam.transform; Vector3 f = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                p = t.position + f * 0.45f - Vector3.up * 0.35f; r = t.rotation; return true;
            }
            var d = InputDevices.GetDeviceAtXRNode(k == 0 ? XRNode.LeftHand : XRNode.RightHand);
            if (!d.isValid || !d.TryGetFeatureValue(CommonUsages.devicePosition, out p)) return false;
            d.TryGetFeatureValue(CommonUsages.deviceRotation, out r);
            var o = cam ? cam.transform.parent : null; if (o) { p = o.TransformPoint(p); r = o.rotation * r; }
            return true;
        }
        static bool Trigger(int k)
        {
            var d = InputDevices.GetDeviceAtXRNode(k == 0 ? XRNode.LeftHand : XRNode.RightHand);
            return d.isValid && d.TryGetFeatureValue(CommonUsages.triggerButton, out bool g) && g;
        }
        // 实地模式校准 / 布置时扳机、握把另有用处 → 不响应（同喂鸡）
        static FieldInfo fmI, fmState; static bool fmLooked;
        public static bool Blocked()
        {
            if (!fmLooked)
            {
                fmLooked = true;
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    var tp = asm.GetType("FieldMode");
                    if (tp != null) { fmI = tp.GetField("I", BindingFlags.Public | BindingFlags.Static); fmState = tp.GetField("state", BindingFlags.Public | BindingFlags.Instance); break; }
                }
            }
            if (fmI == null || fmState == null) return false;
            var o = fmI.GetValue(null) as Object; if (!o) return false;
            string s = fmState.GetValue(o).ToString(); return s != "Off" && s != "Aligned";
        }

        /// <summary>批处理 / 编辑器：用假手拿起（true）或松手扔出（false，按假手最近的速度）</summary>
        public void SimGrab(bool on) { if (on && hand < 0) Grab(2); else if (!on && hand >= 0) Throw(handVel); }
        /// <summary>批处理：按扳机扔（手柄指向 dir）</summary>
        public void SimThrow(Vector3 dir) { if (hand < 0) return; transform.position += dir.normalized * 0.08f; Throw(AimVel(transform.position, dir)); }

        /// <summary>程序定扔多远：朝向取手柄水平方向，远近按手柄俯仰；顺着这个方向只落在狗能走到的地上，按抛物线算出手速度</summary>
        Vector3 AimVel(Vector3 from, Vector3 f)
        {
            f.Normalize(); Vector3 h = f; h.y = 0f;
            if (h.sqrMagnitude < 0.01f) { h = cam ? cam.transform.forward : Vector3.forward; h.y = 0f; }
            h.Normalize();
            float pitch = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            float D = Mathf.Lerp(minThrow, maxThrow, Mathf.InverseLerp(-35f, 15f, pitch));
            var br = DogBrain.I; float floor = br ? br.floorY : areaCenter.y; float best = D;
            if (br)
            {
                best = 0f; Vector3 o = from; o.y = floor;
                for (float s = 0.5f; s <= D + 1e-3f; s += 0.1f) if (br.Walkable(o + h * s)) best = s;   // 最远的一块能走的地（中间隔着矮花池也行，狗会跳过去）
                if (best < 0.8f) best = Mathf.Min(D, 0.8f);
            }
            Vector3 land = from + h * best; land.y = floor + 0.04f; lastAim = land;
            float T = 0.45f + 0.09f * best;
            return (land - from) / T - 0.5f * Physics.gravity * T;
        }

        void Grab(int k)
        {
            hand = k; rb.isKinematic = true; backT = 1f; prevTrig = true; waveT = 0f;
            if (HandPose(k, out var p, out var r)) { handPos = prevHand = p; handRot = r; } handVel = Vector3.zero;
            if (cam) prevRel = handPos - cam.transform.position; relVel = Vector3.zero;
        }
        void Throw(Vector3 v)
        {
            hand = -1; carrier = null; lastGood = Vector3.zero; rb.isKinematic = false; rb.drag = 0.15f; rb.velocity = Vector3.ClampMagnitude(v, 9f); rb.angularVelocity = Random.insideUnitSphere * 4f;
            thrownAt = Time.time; stillT = 0f;
        }

        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0f) return;
            cam = Camera.main;
            bool blocked = Blocked();
            if (cam) { Vector3 o = cam.transform.position - areaCenter; o.y = 0f; float d = o.magnitude; inCourt = inCourt ? d < courtRadius + 0.6f : d < courtRadius; }
            bool flying = hand < 0 && (backT < 1f || !rb.isKinematic);
            if (rend) rend.enabled = hand >= 0 || flying || Carried || inCourt || hand == 2 || simHand.HasValue || Application.isBatchMode;   // 不在庭院、也没在飞：收起来
            if (Carried) { transform.position = carrier.Mouth; rb.position = transform.position; return; }   // 狗叼着
            if (hand >= 0 && hand < 2 && !inCourt) { hand = -1; rb.isKinematic = true; transform.position = restPos; transform.rotation = restRot; backT = 1f; return; }   // 走出庭院：换回米箩
            if (hand < 0)
            {
                if (backT < 1f)   // 飘回：手里 / 原处
                {
                    backT = Mathf.Min(1f, backT + dt / 0.7f); float e = backT * backT * (3f - 2f * backT);
                    Vector3 to = restPos;
                    if (backToHand && HandPose(backHand, out var hp, out _)) to = hp; else backToHand = false;
                    transform.position = Vector3.Lerp(backFrom, to, e) + Vector3.up * (0.25f * Mathf.Sin(Mathf.PI * e));
                    if (backT >= 1f) { if (backToHand && !blocked) Grab(backHand); else { transform.rotation = restRot; rb.isKinematic = true; } }
                    return;
                }
                if (rb.isKinematic)   // 在原处浮着（实地模式校准中 / 手柄没连上）：能拿时直接飞到手里
                {
                    if (!blocked && inCourt && HandPose(holdHand, out _, out _)) Grab(holdHand);   // 进庭院：直接换到手里
                    else if (Application.isEditor && !blocked && Input.GetKeyDown(KeyCode.J)) Grab(2);
                    return;
                }
                // 扔出去了：落地后滚一小段就停（场景里墙没有碰撞，靠这里别滚进墙里）；丢了 / 太久没人捡 → 飘回
                var br = DogBrain.I; Vector3 bp = transform.position;
                bool onGround = br && bp.y < br.floorY + 0.12f && SinceThrow > 0.15f;
                if (onGround) rb.drag = 3f;
                if (br && onGround)
                {
                    if (br.Walkable(bp)) lastGood = bp;
                    else if (lastGood != Vector3.zero) { transform.position = new Vector3(lastGood.x, bp.y, lastGood.z); rb.velocity = Vector3.zero; }
                }
                else if (br && br.Walkable(bp)) lastGood = bp;
                Vector3 off = transform.position - areaCenter; off.y = 0f;
                bool lost = transform.position.y < areaCenter.y - 1f || off.magnitude > areaRadius;
                if (rb.velocity.magnitude < 0.05f) stillT += dt; else stillT = 0f;
                if (lost || SinceThrow > maxFlight || blocked) StartBack();
            }
            else
            {
                if (hand < 2 && blocked) { StartBackToRest(); return; }
                if (!HandPose(hand, out var p, out var r)) { StartBackToRest(); return; }
                handVel = Vector3.Lerp(handVel, (p - prevHand) / dt, 0.5f); prevHand = p; handPos = p; handRot = r;
                if (cam) { Vector3 rel = p - cam.transform.position; relVel = Vector3.Lerp(relVel, (rel - prevRel) / dt, 0.3f); prevRel = rel; }
                waveT = relVel.magnitude > 0.7f ? 1.2f : waveT - dt;
                transform.position = hand == 2 ? p : p + r * new Vector3(0f, -0.01f, 0.05f);
                bool tg = hand < 2 && Trigger(hand);
                bool go = (tg && !prevTrig) || (hand == 2 && !simHand.HasValue && Application.isEditor && Input.GetKeyDown(KeyCode.J));
                prevTrig = tg;
                if (go)
                {
                    Vector3 f = hand == 2 ? (cam ? cam.transform.forward : Vector3.forward) : r * Vector3.forward;
                    transform.position += f.normalized * 0.08f;
                    Throw(AimVel(transform.position, f));
                }
            }
        }
        void LateUpdate() { if (Carried) { transform.position = carrier.Mouth; rb.position = transform.position; } }   // 跟着嘴（动画、看向都叠完之后）
        void StartBackToRest() { carrier = null; rb.interpolation = RigidbodyInterpolation.Interpolate; hand = -1; backFrom = transform.position; backT = 0f; rb.isKinematic = true; backToHand = false; }
    }
}
