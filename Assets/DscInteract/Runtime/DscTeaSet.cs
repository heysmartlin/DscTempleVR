// 水榭（WD01）P21 茶具倒茶：壶提起 → 壶嘴移到杯口上方 → 前倾出水（茶水线 + 杯里茶面慢慢升起）→ 回正 → 下一杯 → 放回原位。
// 两种用法：
//   1) 演示/客人指一下：PourAll() 或 PourInto(i)，壶自己走（壶盖跟着壶）；
//   2) 邓世昌手拿着倒：把壶交给手（壶的挂点 pot_GRIP_R 对准右手握点，SetHandHeld(true)），
//      之后只看壶的姿态——壶嘴比壶把低到一定程度就出水，水线竖直落下，落进哪只杯哪只杯的茶面就升。
// 壶嘴尖：壶网格上离把手挂点最远、又最高的那一点（不靠模型朝向约定）。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscTeaSet : DscProp
    {
        public Transform pot, potLid, grip; public List<Transform> cups = new List<Transform>();
        public Color teaColor = new Color(0.55f, 0.33f, 0.10f, 0.9f);
        public Material teaMat;
        [Header("倒茶")]
        public float lift = 0.09f, aboveCup = 0.06f, tiltDeg = 48f, pourSec = 1.6f, moveSec = 0.7f;
        [Range(0, 1)] public float fullLevel = 0.75f;
        public bool handHeld;                       // 邓世昌手里拿着：不自动走，只看姿态出水
        public float pourDrop = 0.012f;             // 手持时：壶嘴比壶把低多少米开始出水
        public float flowPerSec = 0.5f;             // 手持时：每秒灌满一杯的比例
        public AudioClip pourClip;
        public UnityEvent onPoured = new UnityEvent();

        public float[] fill = new float[0];
        [Tooltip("壶嘴尖在壶本地坐标里的位置（编辑器里 BakeSpout 算好存下）")] public Vector3 spoutLocal; public bool spoutSet;
        Vector3 tiltAxisHome, potHomePos; Quaternion potHomeRot, lidRel; Vector3 lidRelPos; float tiltSign = 1f;
        Transform[] discs; LineRenderer stream; float[] cupR, cupBottom, cupH; bool inited;
        readonly Queue<int> queue = new Queue<int>(); int cur = -1; float t; int phase;

        void Awake() { Init(); }
        public void Init()
        {
            if (inited || !pot) return; inited = true;
            potHomePos = pot.position; potHomeRot = pot.rotation;
            if (potLid) { lidRel = Quaternion.Inverse(pot.rotation) * potLid.rotation; lidRelPos = pot.InverseTransformPoint(potLid.position); }
            if (!spoutSet) BakeSpout();
            var best = SpoutWorld; tiltAxisHome = TiltAxis();
            // 哪个方向转是"壶嘴往下"
            var y0 = best.y;
            var p1 = pot.position + Quaternion.AngleAxis(10f, tiltAxisHome) * (best - pot.position);
            tiltSign = p1.y < y0 ? 1f : -1f;
            // 杯子：半径、杯底、杯高
            int n = cups.Count; fill = new float[n]; cupR = new float[n]; cupBottom = new float[n]; cupH = new float[n]; discs = new Transform[n];
            for (int i = 0; i < n; i++)
            {
                var b = RBounds(cups[i]); cupR[i] = Mathf.Min(b.extents.x, b.extents.z) * 0.78f; cupBottom[i] = b.min.y - cups[i].position.y; cupH[i] = b.size.y;
                var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder); d.name = "茶面_" + (i + 1); DestroyIt(d.GetComponent<Collider>());
                d.transform.SetParent(transform, true); if (teaMat) d.GetComponent<Renderer>().sharedMaterial = teaMat; d.SetActive(false); discs[i] = d.transform;
            }
            var sg = new GameObject("茶水线"); sg.transform.SetParent(transform, false);
            stream = sg.AddComponent<LineRenderer>(); stream.positionCount = 2; stream.useWorldSpace = true;
            stream.startWidth = 0.007f; stream.endWidth = 0.005f; stream.numCapVertices = 2; if (teaMat) stream.sharedMaterial = teaMat; stream.enabled = false;
        }
        /// <summary>壶嘴尖：壶网格上离把手挂点最远、又最高的那一点（编辑器里调，存进 spoutLocal）。</summary>
        public void BakeSpout()
        {
            var g = grip ? grip.position : pot.position;
            Vector3 best = pot.position; float bs = float.MinValue;
            foreach (var mf in pot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var w = mf.transform.TransformPoint(v); var h = w - g; float horiz = new Vector2(h.x, h.z).magnitude;
                    float sc = horiz + 0.6f * (w.y - g.y); if (sc > bs) { bs = sc; best = w; }
                }
            }
            spoutLocal = pot.InverseTransformPoint(best); spoutSet = bs > float.MinValue;
        }
        static void DestroyIt(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        static Bounds RBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
        Vector3 Grip => grip ? grip.position : pot.position;
        public Vector3 SpoutWorld => pot.TransformPoint(spoutLocal);
        Vector3 TiltAxis()
        {
            var d = SpoutWorld - Grip; d.y = 0; if (d.sqrMagnitude < 1e-8f) d = pot.right;
            return Vector3.Cross(Vector3.up, d.normalized);
        }

        // ---------- 自动倒 ----------
        public bool Pouring => cur >= 0 || queue.Count > 0;
        public void PourAll() { for (int i = 0; i < cups.Count; i++) queue.Enqueue(i); }
        public void PourInto(int i) { if (i >= 0 && i < cups.Count) queue.Enqueue(i); }
        public void EmptyCups() { for (int i = 0; i < fill.Length; i++) fill[i] = 0f; UpdateDiscs(); }
        public void SetHandHeld(bool v) { handHeld = v; if (!v) { pot.SetPositionAndRotation(potHomePos, potHomeRot); FollowLid(); } }

        protected override void HoverReact() { hoverT = 0.3f; }
        protected override void OnConfirmed() { if (!Pouring && !handHeld) { EmptyCups(); PourAll(); } }
        float hoverT;

        public override void Tick(float dt)
        {
            base.Tick(dt); if (!inited) { Init(); if (!inited) return; }
            bool flowing = false; Vector3 from = Vector3.zero, to = Vector3.zero;
            if (handHeld)
            {
                var s = SpoutWorld;
                if (Grip.y - s.y > pourDrop)
                {
                    flowing = true; from = s; to = s + Vector3.down * 0.4f;
                    for (int i = 0; i < cups.Count; i++)
                    {
                        var c = cups[i].position; if (new Vector2(c.x - s.x, c.z - s.z).magnitude > cupR[i]) continue;
                        float surf = c.y + cupBottom[i] + cupH[i] * fill[i] * 0.95f; if (surf > s.y) continue;
                        fill[i] = Mathf.Min(1f, fill[i] + flowPerSec * dt); to = new Vector3(s.x, surf, s.z);
                    }
                }
            }
            else if (cur >= 0 || queue.Count > 0)
            {
                if (cur < 0) { cur = queue.Dequeue(); t = 0; phase = 0; startSpout = SpoutWorld; Play(pourClip, 0.6f); }
                t += dt; var cup = cups[cur];
                var target = cup.position + Vector3.up * (cupBottom[cur] + cupH[cur] + aboveCup);
                float tilt = 0f; Vector3 spoutAt;
                if (phase == 0)
                {
                    float k = Smooth01(t / moveSec); spoutAt = Vector3.Lerp(startSpout, target, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * lift;
                    if (t >= moveSec) { phase = 1; t = 0; }
                }
                else if (phase == 1)
                {
                    float k = Smooth01(t / 0.35f); tilt = tiltDeg * k; spoutAt = target;
                    if (k > 0.6f)
                    {
                        flowing = true; float pk = Mathf.Clamp01((t - 0.2f) / pourSec);
                        fill[cur] = Mathf.Max(fill[cur], fullLevel * pk);
                        from = target; to = cup.position + Vector3.up * (cupBottom[cur] + cupH[cur] * fill[cur] * 0.95f);
                    }
                    if (t >= pourSec + 0.35f) { phase = 2; t = 0; }
                }
                else
                {
                    float k = Smooth01(t / 0.3f); tilt = tiltDeg * (1f - k); spoutAt = target;
                    if (t >= 0.3f)
                    {
                        cur = -1;
                        if (queue.Count == 0) { homing = true; homeT = 0; homeFrom = pot.position; homeFromRot = pot.rotation; }
                        onPoured.Invoke();
                    }
                }
                if (cur >= 0 || !homing)
                {
                    pot.rotation = Quaternion.AngleAxis(tiltSign * tilt, TiltAxisHome()) * potHomeRot;
                    pot.position += spoutAt - SpoutWorld;
                }
            }
            else if (homing)
            {
                homeT += dt; float k = Smooth01(homeT / moveSec);
                pot.rotation = Quaternion.Slerp(homeFromRot, potHomeRot, k);
                pot.position = Vector3.Lerp(homeFrom, potHomePos, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * lift * 0.6f;
                if (k >= 1f) homing = false;
            }
            else if (hoverT > 0f)
            {
                hoverT -= dt; pot.rotation = Quaternion.AngleAxis(Mathf.Sin(hoverT * 30f) * 3f * hoverT, TiltAxisHome()) * potHomeRot;
                if (hoverT <= 0f) pot.rotation = potHomeRot;
            }
            FollowLid();
            if (stream) { stream.enabled = flowing; if (flowing) { stream.SetPosition(0, from); stream.SetPosition(1, to); } }
            UpdateDiscs();
        }
        Vector3 startSpout, homeFrom; Quaternion homeFromRot; bool homing; float homeT;
        Vector3 TiltAxisHome() => tiltAxisHome;
        void FollowLid()
        {
            if (!potLid) return;
            potLid.SetPositionAndRotation(pot.TransformPoint(lidRelPos), pot.rotation * lidRel);
        }
        void UpdateDiscs()
        {
            if (discs == null) return;
            for (int i = 0; i < discs.Length; i++)
            {
                if (!discs[i]) continue; bool on = fill[i] > 0.02f; discs[i].gameObject.SetActive(on); if (!on) continue;
                var c = cups[i].position; float r = cupR[i] * Mathf.Lerp(0.72f, 1f, fill[i]);
                discs[i].position = new Vector3(c.x, c.y + cupBottom[i] + cupH[i] * (0.08f + fill[i] * 0.87f), c.z);
                discs[i].rotation = Quaternion.identity;
                var ps = discs[i].parent ? discs[i].parent.lossyScale : Vector3.one;
                discs[i].localScale = new Vector3(2f * r / ps.x, 0.0015f / ps.y, 2f * r / ps.z);
            }
        }
    }
}
