// 客人登记：本机头显（相机 + 两只手柄）自动登记；同场其他客人由外部（联机/定位）调 SetRemote 喂进来。
// 编辑器里没戴头显：按住 H = 右手放低在面前（喂食），按住 C = 蹲下。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Dsc.Birds
{
    public class BirdGuests : MonoBehaviour
    {
        public class Guest
        {
            public int id; public bool local;
            public Vector3 head, fwd = Vector3.forward;
            public Vector3 handL, handR; public bool handLOk, handROk;
            public float speed, handSpeed;        // 头水平速度、两手较快那只 m/s（平滑过）
            public float handStillL, handStillR;  // 手连续静止秒数
            public float seen;
            internal Vector3 pHead, pL, pR; internal bool init;
        }

        [Tooltip("空 = Camera.main")] public Camera view;
        public bool useControllers = true;
        public bool editorKeys = true;
        [Tooltip("其他客人多久没更新就移除（秒）")] public float remoteTimeout = 1f;

        static BirdGuests inst;
        static readonly List<Guest> list = new List<Guest>();
        static readonly Guest localG = new Guest { id = 0, local = true };
        public static List<Guest> All => list;

        public static void Ensure()
        {
            if (inst) return;
            inst = FindObjectOfType<BirdGuests>();
            if (!inst) inst = new GameObject("BirdGuests").AddComponent<BirdGuests>();
        }

        void Awake() { inst = this; }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var cam = view ? view : Camera.main;
            if (cam)
            {
                var t = cam.transform;
                Vector3 head = t.position;
                bool keys = editorKeys && Application.isEditor;
                if (keys && Input.GetKey(KeyCode.C)) head -= Vector3.up * 0.7f;
                bool okL = false, okR = false; Vector3 l = default, r = default;
                if (useControllers) { okL = Hand(XRNode.LeftHand, t.parent, out l); okR = Hand(XRNode.RightHand, t.parent, out r); }
                if (keys && Input.GetKey(KeyCode.H))
                {
                    Vector3 f = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                    r = t.position + f * 0.55f; r.y = t.position.y - 1.45f; okR = true;   // 站姿眼高约 1.6m → 手离地约 0.15m
                }
                Feed(localG, head, t.forward, l, okL, r, okR, dt);
                if (!list.Contains(localG)) list.Add(localG);
            }
            for (int i = list.Count - 1; i >= 0; i--)
                if (!list[i].local && Time.time - list[i].seen > remoteTimeout) list.RemoveAt(i);
        }

        static bool Hand(XRNode node, Transform origin, out Vector3 p)
        {
            var d = InputDevices.GetDeviceAtXRNode(node);
            if (d.isValid && d.TryGetFeatureValue(CommonUsages.devicePosition, out p))
            {
                if (origin) p = origin.TransformPoint(p);
                return true;
            }
            p = default; return false;
        }

        static void Feed(Guest g, Vector3 head, Vector3 fwd, Vector3 l, bool okL, Vector3 r, bool okR, float dt)
        {
            if (!g.init) { g.pHead = head; g.pL = l; g.pR = r; g.init = true; }
            Vector3 v = head - g.pHead; v.y = 0f;
            float k = 1f - Mathf.Exp(-8f * dt);
            g.speed = Mathf.Lerp(g.speed, v.magnitude / dt, k);
            float sl = okL && g.handLOk ? (l - g.pL).magnitude / dt : 0f;
            float sr = okR && g.handROk ? (r - g.pR).magnitude / dt : 0f;
            g.handSpeed = Mathf.Lerp(g.handSpeed, Mathf.Max(sl, sr), k);
            g.handStillL = okL && sl < 0.15f ? g.handStillL + dt : 0f;
            g.handStillR = okR && sr < 0.15f ? g.handStillR + dt : 0f;
            g.head = head; g.fwd = fwd; g.handL = l; g.handR = r; g.handLOk = okL; g.handROk = okR;
            g.pHead = head; g.pL = l; g.pR = r; g.seen = Time.time;
        }

        /// 其他客人（另一台头显 / 定位系统）。id 用 1 起；手没有就传 null。建议每秒 ≥10 次。
        public static void SetRemote(int id, Vector3 head, Vector3 fwd, Vector3? handL = null, Vector3? handR = null)
        {
            Guest g = list.Find(x => !x.local && x.id == id);
            if (g == null) { g = new Guest { id = id, seen = Time.time }; list.Add(g); }
            float dt = Mathf.Max(0.01f, Time.time - g.seen);
            Feed(g, head, fwd, handL ?? default, handL.HasValue, handR ?? default, handR.HasValue, dt);
        }

        public static void RemoveRemote(int id) => list.RemoveAll(x => !x.local && x.id == id);

        public static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        public static Guest Nearest(Vector3 p, out float d)
        {
            Guest best = null; d = float.MaxValue;
            foreach (var g in list) { float x = Flat(p, g.head); if (x < d) { d = x; best = g; } }
            return best;
        }
    }
}
