// 喂鸡小游戏（正门鸡鸭群）。12-13 用户改：进场米箩就拿在右手里（进了庭院换成球，见 DogBall），按一下右手扳机 = 抓一把米顺着右手柄指的方向撒出去
// （手柄往下指撒得近、平指撒得远），米落到地上鸡鸭跑过来啄。不用握把、不用甩手，也不再亮提示牌。
// 实地模式在校准 / 预览 / 布置时不响应（那时扳机有别的用处），米箩回到地上原处。
// 编辑器没头显：G 拿起 / 放下，T 往视线方向撒一把。批处理验证用 SimGrab / SimThrow。
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;

namespace Dsc.Birds
{
    public class FeedGame : MonoBehaviour
    {
        public static FeedGame I;
        /// <summary>有客人拿着米箩（正在喂鸡）</summary>
        public static bool Holding => I && I.hand >= 0;
        /// <summary>拿米箩那只手的位置（世界）</summary>
        public static Vector3 HolderPos => I ? I.handPos : Vector3.zero;

        [Tooltip("米箩（放在本物体下面，初始位置 = 放回的位置）")] public Transform bowl;
        [Tooltip("提示牌：没拿起时（伸手拿米箩）")] public GameObject signIdle;
        [Tooltip("提示牌：拿起后（甩手撒米）")] public GameObject signHold;
        public Material riceMat;
        [Tooltip("活动范围（米落点夹在里面；空 = 不夹）")] public BoxCollider area;
        [Tooltip("客人离米箩多近亮提示牌（米）")] public float showSignDist = 4.5f;
        [Tooltip("手离米箩多近按握把算拿起（米）")] public float grabDist = 0.28f;
        [Tooltip("甩手：手速超过这个（米/秒）算甩")] public float flickSpeed = 1.1f;
        [Tooltip("米撒出去的距离范围（米，离手水平距离）")] public float throwMin = 1.6f, throwMax = 3.0f;
        public int grainsPerThrow = 70;
        [Tooltip("撒下的米鸡鸭能吃多久（秒）")] public float foodSeconds = 12f;
        [Tooltip("走开多远自动放回（米）")] public float walkAway = 6f;
        public AudioSource sfx; public AudioClip throwClip;

        int hand = -1;                       // -1 没拿，0 左手，1 右手，2 编辑器假手
        Vector3 restPos; Quaternion restRot; float backT = 1f; Vector3 backFrom; Quaternion backFromRot;
        Vector3 handPos, prevHand; Quaternion handRot = Quaternion.identity; Vector3 vel; float peak; Vector3 peakVel; float peakT, cool;
        bool[] prevGrip = new bool[2];
        float holdT; int throws;
        Camera cam;

        class Grain { public Transform t; public Vector3 a, b; public float t0, dur, h, until; public bool live; }
        readonly List<Grain> grains = new List<Grain>();
        int nextGrain;
        static Mesh grainMesh;

        public int Throws => throws;

        void Awake()
        {
            I = this;
            if (bowl) { restPos = bowl.position; restRot = bowl.rotation; }
            if (signIdle) signIdle.SetActive(false);
            if (signHold) signHold.SetActive(false);
        }

        void OnDestroy() { if (I == this) I = null; }

        // ———————————— 手柄 ————————————
        bool HandPose(int k, out Vector3 p, out Quaternion r)
        {
            p = default; r = Quaternion.identity;
            if (k == 2) { if (!cam) return false; var t = cam.transform; Vector3 f = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized; p = t.position + f * 0.45f - Vector3.up * 0.35f; r = Quaternion.LookRotation(f); return true; }
            var d = InputDevices.GetDeviceAtXRNode(k == 0 ? XRNode.LeftHand : XRNode.RightHand);
            if (!d.isValid || !d.TryGetFeatureValue(CommonUsages.devicePosition, out p)) return false;
            d.TryGetFeatureValue(CommonUsages.deviceRotation, out r);
            var o = cam ? cam.transform.parent : null;
            if (o) { p = o.TransformPoint(p); r = o.rotation * r; }
            return true;
        }

        static bool Grip(int k)
        {
            var d = InputDevices.GetDeviceAtXRNode(k == 0 ? XRNode.LeftHand : XRNode.RightHand);
            return d.isValid && d.TryGetFeatureValue(CommonUsages.gripButton, out bool g) && g;
        }
        static bool Trigger(int k)
        {
            var d = InputDevices.GetDeviceAtXRNode(k == 0 ? XRNode.LeftHand : XRNode.RightHand);
            return d.isValid && d.TryGetFeatureValue(CommonUsages.triggerButton, out bool g) && g;
        }
        [Tooltip("拿米箩的手：0 左手，1 右手")] public int holdHand = 1;
        [Tooltip("撒米：手柄往下指多少度撒最近、往上指多少度撒最远")] public float aimNearDeg = -60f, aimFarDeg = 15f;
        bool prevTrig;

        // 实地模式在校准 / 预览 / 布置时握把另有用处 → 不响应（用反射，不依赖 FieldMode 代码）
        static FieldInfo fmI, fmState; static bool fmLooked;
        static bool Blocked()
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
            var o = fmI.GetValue(null) as Object;
            if (!o) return false;
            string s = fmState.GetValue(o).ToString();
            return s != "Off" && s != "Aligned";
        }

        // ———————————— 主循环 ————————————
        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0f || !bowl) return;
            cam = Camera.main;
            cool -= dt;
            bool blocked = Blocked();

            bool court = Dsc.Dog.DogBall.InCourt;   // 12-13 用户：进了庭院（狗那里）米箩换成球
            if (court && hand >= 0 && hand < 2) { hand = -1; backT = 1f; bowl.position = restPos; bowl.rotation = restRot; prevTrig = true; }
            if (hand < 0)
            {
                // 没拿着（在庭院 / 实地模式校准中 / 手柄没连上）：米箩放在地上原处；能拿时直接到手里
                if (!blocked && !court && HandPose(holdHand, out _, out _)) Grab(holdHand);
                else if (Application.isEditor && !blocked && Input.GetKeyDown(KeyCode.G)) Grab(2);
                else if (backT < 1f)
                {
                    backT = Mathf.Min(1f, backT + dt / 0.6f); float e = backT * backT * (3f - 2f * backT);
                    bowl.position = Vector3.Lerp(backFrom, restPos, e); bowl.rotation = Quaternion.Slerp(backFromRot, restRot, e);
                }
                else { bowl.position = restPos; bowl.rotation = restRot; }
            }
            else
            {
                bool still = hand == 2 ? !(Application.isEditor && Input.GetKeyDown(KeyCode.G)) : true;
                if (!HandPose(hand, out var p, out var r)) still = false;
                if (blocked) still = false;
                if (!still) { Release(); }
                else
                {
                    prevHand = handPos; handPos = p; handRot = r; holdT += dt;
                    bowl.position = handPos + r * new Vector3(0f, -0.03f, 0.07f);
                    bowl.rotation = Quaternion.Euler(0f, r.eulerAngles.y, 0f);
                    // 按一下扳机：顺着手柄指向撒一把（往下指近、平指远）
                    bool tg = hand < 2 && Trigger(hand);
                    if (tg && !prevTrig && cool <= 0f && holdT > 0.2f)
                    {
                        Vector3 f = r * Vector3.forward;
                        float pitch = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
                        float dist = Mathf.Lerp(throwMin, throwMax, Mathf.InverseLerp(aimNearDeg, aimFarDeg, pitch));
                        Throw(Flat(f), dist / 1.1f);
                    }
                    prevTrig = tg;
                    if (Application.isEditor && hand == 2 && Input.GetKeyDown(KeyCode.T) && cam) Throw(cam.transform.forward * 2.2f, 2.2f);
                }
            }

            // 提示牌：面向客人（只转水平）
            // 12-13：米箩一直在手里，不再亮提示牌
            if (signIdle && signIdle.activeSelf) signIdle.SetActive(false);
            if (signHold && signHold.activeSelf) signHold.SetActive(false);
            if (cam) foreach (var s in new[] { signIdle, signHold })
                    if (s && s.activeSelf)
                    {
                        Vector3 d = Flat(s.transform.position - cam.transform.position);
                        if (d.sqrMagnitude > 1e-4f) s.transform.rotation = Quaternion.LookRotation(d);
                    }

            TickGrains();
        }

        void Grab(int k)
        {
            hand = k; holdT = 0f; throws = 0; peak = 0f; peakT = 0f; cool = 0.3f; vel = Vector3.zero; prevTrig = true;
            if (HandPose(k, out var p, out var r)) { handPos = prevHand = p; handRot = r; }
            Debug.Log("[DscBirds] 喂鸡：拿起米箩 hand=" + k);
        }

        void Release()
        {
            Debug.Log("[DscBirds] 喂鸡：放回米箩，撒了 " + throws + " 把");
            hand = -1; backT = 0f; backFrom = bowl.position; backFromRot = bowl.rotation; prevGrip[0] = prevGrip[1] = true; prevTrig = true;
        }

        // ———————————— 撒米 ————————————
        void Throw(Vector3 v, float speed)
        {
            Vector3 dir = Flat(v);
            if (dir.sqrMagnitude < 0.04f && cam) dir = Flat(cam.transform.forward);
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();
            float dist = Mathf.Clamp(speed * 1.1f, throwMin, throwMax);
            float gy = transform.position.y;
            Vector3 land = new Vector3(handPos.x, gy, handPos.z) + dir * dist;
            if (area && Vector3.Distance(ClampBox(area, land, 0f), land) < 3f) land = ClampBox(area, land, 0.25f);   // 在鸡群附近撒才夹进活动范围
            else if (cam && cam.transform.parent) { var o = cam.transform.parent; land.y = cam.transform.localPosition.y > 0.5f ? o.position.y : cam.transform.position.y - 1.6f; }   // 别处：落到脚下地面（rig 原点 = 地面）
            cool = 0.6f; throws++;
            Vector3 from = bowl.position + Vector3.up * 0.05f;
            float t0 = Time.time;
            for (int i = 0; i < grainsPerThrow; i++)
            {
                var g = NextGrain();
                var c = Random.insideUnitCircle * 0.32f;
                g.a = from + Random.insideUnitSphere * 0.04f; g.b = land + new Vector3(c.x, 0.004f, c.y);
                g.t0 = t0 + Random.Range(0f, 0.08f); g.dur = Random.Range(0.42f, 0.62f); g.h = Random.Range(0.25f, 0.45f);
                g.until = t0 + foodSeconds; g.live = true;
                g.t.position = g.a; g.t.rotation = Random.rotation; g.t.localScale = Vector3.one; g.t.gameObject.SetActive(true);
            }
            // 米落地那一刻鸡鸭才看得见（BirdDirector 的撒米）
            pendingLand = land; pendingAt = t0 + 0.45f;
            if (sfx && throwClip) sfx.PlayOneShot(throwClip);
            Debug.Log("[DscBirds] 喂鸡：撒第 " + throws + " 把 → " + land.ToString("F2") + " 距离 " + dist.ToString("F2"));
        }
        Vector3 pendingLand; float pendingAt = -1f;

        /// <summary>批处理验证：拿起（假手 = 相机前下方）/ 放下</summary>
        public void SimGrab(bool on) { if (on && hand < 0) Grab(2); else if (!on && hand >= 0) Release(); }
        /// <summary>批处理验证：往 dir 方向撒一把（speed 决定距离）</summary>
        public void SimThrow(Vector3 dir, float speed = 2.2f) { if (hand < 0) Grab(2); if (HandPose(hand, out var p, out _)) handPos = p; Throw(dir * speed, speed); }

        Grain NextGrain()
        {
            if (grainMesh == null) grainMesh = MakeGrainMesh();
            if (grains.Count < grainsPerThrow * 5)
            {
                var go = new GameObject("米粒"); go.transform.SetParent(transform, true);
                go.AddComponent<MeshFilter>().sharedMesh = grainMesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = riceMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                var g = new Grain { t = go.transform }; grains.Add(g); return g;
            }
            var o = grains[nextGrain]; nextGrain = (nextGrain + 1) % grains.Count; return o;
        }

        void TickGrains()
        {
            float now = Time.time;
            if (pendingAt > 0f && now >= pendingAt) { BirdDirector.Scatter(pendingLand, 0.35f, foodSeconds - 0.45f); pendingAt = -1f; }
            foreach (var g in grains)
            {
                if (!g.live) continue;
                float u = (now - g.t0) / g.dur;
                if (u < 0f) { g.t.position = g.a; continue; }
                if (u < 1f)
                {
                    Vector3 p = Vector3.Lerp(g.a, g.b, u);
                    p.y = Mathf.Lerp(g.a.y, g.b.y, u * u) + g.h * 4f * u * (1f - u);   // 先往上抛再落下
                    g.t.position = p;
                }
                else g.t.position = g.b;
                float left = g.until - now;   // 快吃完时慢慢变小消失
                if (left < 1.5f) g.t.localScale = Vector3.one * Mathf.Max(0f, left / 1.5f);
                if (left <= 0f) { g.live = false; g.t.gameObject.SetActive(false); }
            }
        }

        static Mesh MakeGrainMesh()   // 一粒米：放大到约 12×6×6 毫米（头显里远处也看得见一片白）
        {
            var m = new Mesh { name = "米粒" };
            float x = 0.006f, y = 0.003f, z = 0.003f;
            var v = new List<Vector3>(); var tr = new List<int>();
            Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in n)
            {
                Vector3 a = d.x != 0 ? Vector3.up : Vector3.right, b = Vector3.Cross(d, a);
                int i0 = v.Count;
                foreach (var s in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    Vector3 p = d + a * s.Item1 + b * s.Item2;
                    v.Add(new Vector3(p.x * x, p.y * y, p.z * z));
                }
                tr.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
            }
            m.SetVertices(v); m.SetTriangles(tr, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>米箩网格（编辑器生成一次存成资产）：竹编浅箩 + 里面一堆米。子网格 0 = 箩，1 = 米</summary>
        public static Mesh BuildBowlMesh()
        {
            var m = new Mesh { name = "米箩" };
            var v = new List<Vector3>(); var t0 = new List<int>(); var t1 = new List<int>();
            const int seg = 40;
            // 箩：外壁轮廓（底中心 → 底边 → 口沿外 → 口沿顶 → 口沿内 → 内底）
            Vector2[] prof = { new Vector2(0f, 0f), new Vector2(0.09f, 0f), new Vector2(0.15f, 0.075f), new Vector2(0.158f, 0.085f), new Vector2(0.148f, 0.088f), new Vector2(0.14f, 0.078f), new Vector2(0.085f, 0.01f), new Vector2(0f, 0.01f) };
            int rows = prof.Length;
            for (int r = 0; r < rows; r++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * prof[r].x, prof[r].y, Mathf.Sin(a) * prof[r].x));
                }
            for (int r = 0; r < rows - 1; r++)
                for (int i = 0; i < seg; i++)
                {
                    int a = r * (seg + 1) + i, b = a + seg + 1;
                    t0.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            // 米堆：压扁的半球
            int baseV = v.Count; const int rr = 8;
            for (int r = 0; r <= rr; r++)
                for (int i = 0; i <= seg; i++)
                {
                    float th = r / (float)rr * Mathf.PI * 0.5f, a = i * Mathf.PI * 2f / seg;
                    float rad = Mathf.Cos(th) * 0.128f, h = 0.045f + Mathf.Sin(th) * 0.035f;
                    v.Add(new Vector3(Mathf.Cos(a) * rad, h, Mathf.Sin(a) * rad));
                }
            for (int r = 0; r < rr; r++)
                for (int i = 0; i < seg; i++)
                {
                    int a = baseV + r * (seg + 1) + i, b = a + seg + 1;
                    t1.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            m.SetVertices(v); m.subMeshCount = 2; m.SetTriangles(t0, 0); m.SetTriangles(t1, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        static Vector3 ClampBox(BoxCollider b, Vector3 p, float margin)
        {
            var t = b.transform;
            Vector3 l = t.InverseTransformPoint(p) - b.center, h = b.size * 0.5f;
            Vector3 s = t.lossyScale;
            float mx = margin / Mathf.Max(1e-4f, Mathf.Abs(s.x)), mz = margin / Mathf.Max(1e-4f, Mathf.Abs(s.z));
            l.x = Mathf.Clamp(l.x, -h.x + mx, h.x - mx); l.z = Mathf.Clamp(l.z, -h.z + mz, h.z - mz);
            Vector3 w = t.TransformPoint(l + b.center); w.y = p.y;
            return w;
        }
    }
}
