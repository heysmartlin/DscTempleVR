// P05 砚台：完好/缺角两态、砚盖开合、被脚尖带落（刚体）落地"咔"一声当场缺角并崩出碎块（剧本 ①-4），
// 之后一直是缺角版（②-6 爹从木匣里取出的也是它）。砚身、缺角版、碎块、砚盖都在 stoneGroup 下，整组可被手拿走。
// 12-15 加研墨（书房书桌上那方，用砚台自带的墨锭、水滴）：AddWater() 水滴提起、倾斜点几滴进砚堂（出一汪清水）；
// Grind(秒) 墨锭立起来在砚堂里画圈磨，水慢慢变黑、变大；PutBack() 墨锭放回原位。客人指着砚台停一下 = 下一步（加水→研墨→放回）。
using UnityEngine;

namespace Dsc.Interact
{
    public class DscInkstone : DscProp
    {
        public Transform stoneGroup;            // 砚身组（落地/被拿走时整体动）
        public GameObject body, bodyChipped, chipPiece, lid;
        public bool chipped;
        public bool lidOn = true;
        public Vector3 lidClosedLocal, lidOpenLocal; public Quaternion lidClosedRot = Quaternion.identity, lidOpenRot = Quaternion.identity;
        public float lidTime = 0.8f;
        public float chipSpeed = 1.2f;          // 撞击相对速度超过它就磕裂
        public AudioClip kaClip, tapClip, grindClip, dripClip;
        [Header("研墨")]
        public Transform inkstick, dropper;
        public Vector3 wellLocal;                // 砚堂研磨面中心（stoneGroup 本地，编辑器 BakeWell 量好）
        public float wellRadius = 0.03f;         // 墨锭画圈的半径（世界米）
        public Material inkMat;                  // 墨汁：颜色随浓度从清水变黑
        public float ink;                        // 0 = 清水，1 = 浓墨
        public float water;                      // 0 = 干，1 = 一汪
        public int step;                         // 客人指一下走一步：0 加水，1 研墨，2 放回
        public bool grinding => grindLeft > 0f;
        Transform pool; Vector3 stickHome, dropHome; Quaternion stickHomeRot, dropHomeRot; float grindLeft, grindPhase, dropT = -1f, backT = -1f, stickBlend;

        float lidT = 1f; bool lidTarget = true; float hoverLift;
        Rigidbody rb; bool falling; Vector3 groupHomeLocal; Quaternion groupHomeRot; Transform groupHomeParent;

        bool inited;
        void Awake() { Init(); }
        public void Init()
        {
            if (inited) return; inited = true;
            if (stoneGroup) { groupHomeParent = stoneGroup.parent; groupHomeLocal = stoneGroup.localPosition; groupHomeRot = stoneGroup.localRotation; }
            lidTarget = lidOn; lidT = 1f; ApplyChip(); ApplyLid(1f);
            if (inkstick) { stickHome = inkstick.localPosition; stickHomeRot = inkstick.localRotation; }
            if (dropper) { dropHome = dropper.localPosition; dropHomeRot = dropper.localRotation; }
            if (stoneGroup && wellLocal != Vector3.zero)
            {
                var pg = GameObject.CreatePrimitive(PrimitiveType.Cylinder); pg.name = "砚堂墨汁";
                var col = pg.GetComponent<Collider>(); if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
                pg.transform.SetParent(stoneGroup, false); pg.transform.localPosition = wellLocal; pool = pg.transform;
                if (inkMat) pg.GetComponent<Renderer>().sharedMaterial = inkMat;
                ApplyPool();
            }
        }

        /// <summary>编辑器里调：从砚身上方往下打，量砚堂研磨面的中心高度（存 wellLocal）。</summary>
        public void BakeWell()
        {
            var b = body ? body.GetComponent<Renderer>() : null; if (!b || !stoneGroup) return;
            var mf = body.GetComponent<MeshFilter>(); if (!mf) return;
            var mc = body.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; Physics.SyncTransforms();
            var bb = b.bounds; Vector3 best = bb.center; float bestY = float.MaxValue; float r = Mathf.Min(bb.extents.x, bb.extents.z);
            // 在中间一圈里找"最低的那块平面"附近：砚堂比砚边低
            Vector3 sum = Vector3.zero; int n = 0; var hs = new System.Collections.Generic.List<Vector3>();
            for (int i = -3; i <= 3; i++) for (int j = -3; j <= 3; j++)
            {
                var o = bb.center + new Vector3(i * r * 0.15f, bb.extents.y + 0.1f, j * r * 0.15f);
                if (mc.Raycast(new Ray(o, Vector3.down), out var h, 1f)) hs.Add(h.point);
            }
            if (hs.Count > 0)
            {
                hs.Sort((x, y) => x.y.CompareTo(y.y)); float floor = hs[0].y;
                foreach (var p in hs) if (p.y < floor + 0.004f) { sum += p; n++; }
                best = sum / n; bestY = floor;
            }
            wellLocal = stoneGroup.InverseTransformPoint(best + Vector3.up * 0.0015f);
            wellRadius = Mathf.Clamp(r * 0.25f, 0.012f, 0.04f);
            if (Application.isPlaying) Destroy(mc); else DestroyImmediate(mc);
        }

        // ---------- 研墨 ----------
        /// <summary>水滴提起、倾斜点几滴进砚堂（约 1.6 秒），出一汪清水。</summary>
        public void AddWater() { if (!dropper || dropT >= 0f) return; dropT = 0f; }
        /// <summary>墨锭立起来在砚堂里画圈磨 seconds 秒，水越磨越黑。没水先自动加水。</summary>
        public void Grind(float seconds = 4f)
        {
            if (!inkstick) return;
            if (water < 0.3f && dropT < 0f) AddWater();
            grindLeft = seconds; backT = -1f; Play(grindClip, 0.5f);
        }
        /// <summary>墨锭放回原位。</summary>
        public void PutBack() { if (!inkstick) return; grindLeft = 0f; backT = 0f; }
        /// <summary>客人指一下：加水 → 研墨 → 放回，循环。</summary>
        public void NextStep()
        {
            if (lidOn && lid && lid.activeSelf) { SetLid(false); return; }
            switch (step) { case 0: AddWater(); break; case 1: Grind(4f); break; default: PutBack(); break; }
            step = (step + 1) % 3;
        }
        void ApplyPool()
        {
            if (!pool) return;
            bool on = water > 0.02f; pool.gameObject.SetActive(on); if (!on) return;
            float r = wellRadius * Mathf.Lerp(0.6f, 1.35f, water) * Mathf.Lerp(1f, 1.15f, ink);
            var ps = stoneGroup.lossyScale; pool.localScale = new Vector3(2f * r / ps.x, 0.0008f / ps.y, 2f * r / ps.z);
            var mr = pool.GetComponent<Renderer>();
            if (mr) { var mpb = new MaterialPropertyBlock(); mr.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", Color.Lerp(new Color(0.55f, 0.58f, 0.6f, 0.35f), new Color(0.03f, 0.03f, 0.035f, 0.95f), ink)); mr.SetPropertyBlock(mpb); }
        }
        void TickInk(float dt)
        {
            var wellW = stoneGroup ? stoneGroup.TransformPoint(wellLocal) : transform.position;
            if (dropT >= 0f && dropper)
            {
                dropT += dt; var home = dropper.parent.TransformPoint(dropHome); var over = wellW + Vector3.up * 0.07f;
                float k;
                if (dropT < 0.5f) { k = Smooth01(dropT / 0.5f); dropper.position = Vector3.Lerp(home, over, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.04f; dropper.localRotation = dropHomeRot; }
                else if (dropT < 1.1f)
                {
                    k = Smooth01((dropT - 0.5f) / 0.2f); dropper.position = over;
                    var ax = Vector3.Cross(Vector3.up, (over - home).normalized); dropper.rotation = Quaternion.AngleAxis(35f * k, ax) * dropper.parent.rotation * dropHomeRot;
                    float w0 = water; water = Mathf.Min(1f, water + dt * 1.6f); if ((int)(w0 * 4) != (int)(water * 4)) Play(dripClip, 0.4f);
                }
                else if (dropT < 1.6f) { k = Smooth01((dropT - 1.1f) / 0.5f); dropper.position = Vector3.Lerp(over, home, k); dropper.localRotation = dropHomeRot; }
                else { dropper.localPosition = dropHome; dropper.localRotation = dropHomeRot; dropT = -1f; }
                ink = Mathf.Min(ink, 1f - water * 0.3f);
            }
            if (inkstick)
            {
                if (grindLeft > 0f && dropT < 0f)
                {
                    grindLeft -= dt; grindPhase += dt * 2f * Mathf.PI * 1.1f; stickBlend = Mathf.MoveTowards(stickBlend, 1f, dt * 2.5f);
                    if (stickBlend >= 1f) ink = Mathf.Min(1f, ink + dt * 0.22f);
                }
                else if (backT >= 0f) { backT += dt; stickBlend = Mathf.MoveTowards(stickBlend, 0f, dt * 1.5f); if (stickBlend <= 0f) backT = -1f; }
                if (stickBlend > 0f)
                {
                    var homeW = inkstick.parent.TransformPoint(stickHome); var homeR = inkstick.parent.rotation * stickHomeRot;
                    // 立起来：墨锭最长的那条轴转到竖直，下端抵着砚堂
                    var b = inkstick.GetComponent<Renderer>(); var ext = b ? b.localBounds.extents : Vector3.one * 0.03f;
                    var longAx = ext.x > ext.y && ext.x > ext.z ? Vector3.right : ext.z > ext.y ? Vector3.forward : Vector3.up;
                    float half = Vector3.Scale(ext, longAx).magnitude * inkstick.lossyScale.x;
                    var upR = Quaternion.FromToRotation(homeR * longAx, Vector3.up) * homeR;
                    var circle = new Vector3(Mathf.Cos(grindPhase), 0, Mathf.Sin(grindPhase)) * wellRadius * 0.6f;
                    var at = wellW + circle + Vector3.up * (half + 0.001f);
                    float k = Smooth01(stickBlend);
                    inkstick.position = Vector3.Lerp(homeW, at, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.05f;
                    inkstick.rotation = Quaternion.Slerp(homeR, upR, k);
                }
                else { inkstick.localPosition = stickHome; inkstick.localRotation = stickHomeRot; }
            }
            ApplyPool();
        }

        public void SetChipped(bool v) { chipped = v; ApplyChip(); }
        void ApplyChip()
        {
            if (body) body.SetActive(!chipped);
            if (bodyChipped) bodyChipped.SetActive(chipped);
        }
        /// <summary>开盖/合盖（dur 秒；0 = 立刻）。</summary>
        public void SetLid(bool on, float dur = -1f)
        {
            if (on == lidTarget && lidT >= 1f) return;
            lidTarget = on; lidOn = on; lidTime = dur < 0 ? lidTime : dur; lidT = lidTime <= 0 ? 1f : 0f;
            if (lidTime <= 0) ApplyLid(1f);
            Play(tapClip, 0.5f);
        }
        void ApplyLid(float k)
        {
            if (!lid) return;
            float s = Smooth01(k);
            Vector3 a = lidTarget ? lidOpenLocal : lidClosedLocal, b = lidTarget ? lidClosedLocal : lidOpenLocal;
            Quaternion ra = lidTarget ? lidOpenRot : lidClosedRot, rb_ = lidTarget ? lidClosedRot : lidOpenRot;
            var p = Vector3.Lerp(a, b, s); p.y += Mathf.Sin(s * Mathf.PI) * 0.06f + hoverLift;
            lid.transform.localPosition = p; lid.transform.localRotation = Quaternion.Slerp(ra, rb_, s);
        }

        /// <summary>脚尖带落：砚身组变刚体并给一个冲量（世界坐标，N·s）。落地时按速度判定磕裂。</summary>
        public void Knock(Vector3 impulse)
        {
            if (!stoneGroup || falling) return;
            falling = true; stoneGroup.SetParent(null, true);
            rb = stoneGroup.GetComponent<Rigidbody>(); if (!rb) rb = stoneGroup.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = false; rb.mass = 1.6f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var rel = stoneGroup.gameObject.GetComponent<DscInkstoneHit>(); if (!rel) rel = stoneGroup.gameObject.AddComponent<DscInkstoneHit>();
            rel.owner = this;
            rb.AddForce(impulse, ForceMode.Impulse);
            rb.AddTorque(Vector3.Cross(Vector3.up, impulse) * 0.08f, ForceMode.Impulse);
        }
        internal void OnHit(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v < 0.4f) return;
            Play(kaClip, Mathf.Clamp01(v / 3f));
            if (chipped || v < chipSpeed) return;
            SetChipped(true);
            if (chipPiece)
            {
                chipPiece.SetActive(true); chipPiece.transform.SetParent(null, true);
                var cr = chipPiece.GetComponent<Rigidbody>(); if (!cr) cr = chipPiece.AddComponent<Rigidbody>();
                if (!chipPiece.GetComponent<Collider>()) { var bc = chipPiece.AddComponent<BoxCollider>(); }
                cr.mass = 0.05f; cr.velocity = (rb ? rb.velocity * 0.5f : Vector3.zero) + new Vector3(Random.Range(-0.6f, 0.6f), 0.9f, Random.Range(-0.6f, 0.6f));
                cr.angularVelocity = Random.insideUnitSphere * 12f;
            }
        }
        /// <summary>收拾回原位（排练/重置用）：砚身组回到桌上，碎块收回隐藏，状态不变。</summary>
        public void ResetHome(bool keepChipped = true)
        {
            if (!stoneGroup) return;
            if (rb) { DestroyImmediate(rb); rb = null; }
            stoneGroup.SetParent(groupHomeParent, false); stoneGroup.localPosition = groupHomeLocal; stoneGroup.localRotation = groupHomeRot; falling = false;
            if (chipPiece) { var cr = chipPiece.GetComponent<Rigidbody>(); if (cr) DestroyImmediate(cr); chipPiece.transform.SetParent(stoneGroup, true); chipPiece.SetActive(false); }
            if (!keepChipped) SetChipped(false);
        }

        protected override void HoverReact() { hoverLift = 0.006f; Play(tapClip, 0.3f); }
        [Tooltip("客人指一下 = 走一步研墨（书房那方打开；剧本 ①-4 那方关着）")] public bool confirmGrinds;
        protected override void OnConfirmed() { if (confirmGrinds) NextStep(); }

        public override void Tick(float dt)
        {
            base.Tick(dt);
            if (lidT < 1f) { lidT = Mathf.Min(1f, lidT + dt / Mathf.Max(0.01f, lidTime)); ApplyLid(lidT); }
            else if (hoverLift > 0f) { hoverLift = Mathf.Max(0f, hoverLift - dt * 0.03f); ApplyLid(1f); }
            if (!inited) Init();   // 编辑器里逐帧测试时没有 Awake
            if (inited && !falling) TickInk(dt);
        }
    }
}
