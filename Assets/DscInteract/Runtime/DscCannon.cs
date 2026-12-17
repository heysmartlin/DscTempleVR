// 甲板（WD04）上的两门前装舰炮（Poly Haven cannon_01，带骨骼）：直接驱动它自己的骨骼。
//   方向：整门炮连炮车绕中心转（手推撬棍那样慢，限 ±20°、每秒 ≤8°）；
//   俯仰：炮管骨 def_barrel 绕炮耳轴转（-4°～+9°），炮尾下的楔块骨 def_quoin 跟着进退；
//   装填 Load()：炮车边上的实心弹（ball_01..03，依次用）飞到炮口、推进炮膛；
//   点放 Fire()：火光（亮度封顶）、炮烟、火星、炮声 → 炮车后坐 0.6 m、轮子跟着倒转 → 2.5 秒后被拉回原位；
//   判靶沿用速射炮的 DscDeckGun.Judge（活靶要打提前量）。
// 12-16 炮弹出膛落海：开火后实心弹沿抛物线飞向海上（射程随仰角，慢放到看得清，带一道淡烟迹），
//   落到海面掀起水柱 + 水雾 + 白沫（水花贴图取自 Unity 官方 BoatAttack 示例，Unity Companion License），隔声速的时间传来落水声。
// 客人掌炮 guestControl：炮跟着手柄指向转，扳机：没装弹就装填，装好了就开火。客人指着炮停 0.5 秒 = 同上一步。
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscCannon : DscProp
    {
        [Header("骨骼（导入时自动找）")]
        public Transform carriage;                 // 整门炮（模型根），方向转它
        public Transform barrel, quoin; public Transform[] wheels = new Transform[0];
        public Renderer[] balls = new Renderer[0];
        [Header("几何（编辑器 Bake 算好）")]
        public Vector3 muzzleLocal;                // 炮口中心，炮管骨本地坐标
        public Vector3 boreDirLocal = Vector3.forward;   // 炮膛方向，炮管骨本地
        public Vector3 trunnionAxisLocal = Vector3.right;  // 炮耳轴，炮管骨本地
        public float wheelRadius = 0.15f, elevSign = 1f;
        public Transform muzzle;                   // 炮口挂点（Bake 时建在炮管骨下）
        [Header("瞄准")]
        public float yaw, elev, targetYaw, targetElev;
        public Vector2 yawLimit = new Vector2(-20, 20), elevLimit = new Vector2(-4, 9);
        public float yawDegPerSec = 8f, elevDegPerSec = 4f;
        public bool guestControl;
        [Tooltip("客人（主相机）离炮多近才跟着手柄转；0 = 不限")] public float controlDist = 0f;
        [Header("射击")]
        public float recoil = 0.6f, recoilTime = 0.12f, runOutTime = 2.5f, flashMax = 3f, shellFlightTime = 2f;
        public bool loaded;
        public Light flash; public ParticleSystem smoke, sparks;
        public AudioClip fireClip, loadClip, rollClip;
        [System.Serializable] public class FireEvent : UnityEvent<Vector3, Vector3> { }
        public FireEvent onFired = new FireEvent();
        [Header("炮弹出膛落海")]
        public float seaY = float.NaN;                         // 海面高度（绑定时从甲板海面取）
        public float rangeAt0 = 75f, rangePerDeg = 12f, shellSpeed = 90f;
        public ParticleSystem splash, spray, foam;              // 水柱、水雾、海面白沫
        public Material trailMat;
        public AudioSource splashAudio; public AudioClip splashClip, whistleClip;
        [System.Serializable] public class SplashEvent : UnityEvent<Vector3> { }
        public SplashEvent onSplash = new SplashEvent();
        public Vector3 lastImpact; public float lastRange;
        public bool ShellFlying => shotT >= 0f;
        public Transform Shot => shot;
        Transform shot; TrailRenderer trail; Renderer shotR; Vector3 shotFrom, shotFlat; float shotT = -1f, shotDur, shotTan, shotA, splashSoundT = -1f, trailOff = -1f;

        Vector3 carHomePos; Quaternion carHomeRot, barrelHome, quoinHomeRot; Vector3 quoinHome; Quaternion[] wheelHome;
        float recoilT = -1f, flashT = -1f, loadT = -1f, rolled, hoverT; int ballNext; Transform flyBall; Vector3 flyFrom;
        bool inited;

        void Awake() { Init(); }
        public void Init()
        {
            if (inited || !carriage || !barrel) return; inited = true;
            carHomePos = carriage.localPosition; carHomeRot = carriage.localRotation; barrelHome = barrel.localRotation;
            if (quoin) { quoinHome = quoin.localPosition; quoinHomeRot = quoin.localRotation; }
            wheelHome = new Quaternion[wheels.Length]; for (int i = 0; i < wheels.Length; i++) wheelHome[i] = wheels[i].localRotation;
            if (flash) flash.intensity = 0f;
            Apply(0f);
        }

        public Vector3 MuzzlePos => barrel.TransformPoint(muzzleLocal);
        public Vector3 BoreDir => barrel.TransformDirection(boreDirLocal).normalized;

        /// <summary>对准世界坐标点：方向限 ±20°，俯仰限 -4°～+9°。</summary>
        public void AimAt(Vector3 world) { AimDirection(world - MuzzlePos); }
        public void AimDirection(Vector3 d)
        {
            var homeFwd = Vector3.ProjectOnPlane(HomeBore(), Vector3.up).normalized;
            var flat = Vector3.ProjectOnPlane(d, Vector3.up);
            if (flat.sqrMagnitude > 1e-6f) targetYaw = Mathf.Clamp(Vector3.SignedAngle(homeFwd, flat, Vector3.up), yawLimit.x, yawLimit.y);
            targetElev = Mathf.Clamp(Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg, elevLimit.x, elevLimit.y);
        }
        Vector3 HomeBore()
        {
            // 炮在原位、仰角 0 时的炮膛方向（世界）
            var parentRot = carriage.parent ? carriage.parent.rotation : Quaternion.identity;
            var carW = parentRot * carHomeRot; var curCarW = carriage.rotation;
            return carW * Quaternion.Inverse(curCarW) * BoreDir;
        }

        /// <summary>编辑器里调一次：找骨骼、量炮口/炮膛方向/炮耳轴/轮半径，建炮口挂点。</summary>
        public void Bake()
        {
            if (!carriage) carriage = transform.childCount > 0 ? transform.GetChild(0) : transform;
            foreach (var t in carriage.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "def_barrel") barrel = t; else if (t.name == "def_quoin") quoin = t;
            }
            var wl = new System.Collections.Generic.List<Transform>();
            foreach (var t in carriage.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("def_wheel")) wl.Add(t);
            wheels = wl.ToArray();
            var bl = new System.Collections.Generic.List<Renderer>(); SkinnedMeshRenderer bsmr = null, wsmr = null;
            foreach (var r in carriage.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("ball")) bl.Add(r);
                if (r.name.EndsWith("barrel") && r is SkinnedMeshRenderer a) bsmr = a;
                if (r.name.Contains("wheel") && r is SkinnedMeshRenderer w && !wsmr) wsmr = w;
            }
            bl.Sort((x, y) => string.CompareOrdinal(x.name, y.name)); balls = bl.ToArray();
            if (!barrel || !bsmr) { Debug.LogWarning("[DscCannon] 找不到炮管骨/炮管网格 " + name); return; }
            var m = new Mesh(); bsmr.BakeMesh(m, true);
            var M = Matrix4x4.TRS(bsmr.transform.position, bsmr.transform.rotation, Vector3.one);
            var vs = m.vertices; var piv = barrel.position; Vector3 far = piv; float fd = -1f;
            for (int i = 0; i < vs.Length; i++) { vs[i] = M.MultiplyPoint3x4(vs[i]); float d = (vs[i] - piv).sqrMagnitude; if (d > fd) { fd = d; far = vs[i]; } }
            var dir = (far - piv).normalized; float mx = float.MinValue;
            foreach (var v in vs) mx = Mathf.Max(mx, Vector3.Dot(v - piv, dir));
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var v in vs) if (Vector3.Dot(v - piv, dir) > mx - 0.03f) { sum += v; n++; }
            var mw = n > 0 ? sum / n : far;
            // 炮膛方向 = 炮耳到炮口中心
            var bore = (mw - piv).normalized;
            muzzleLocal = barrel.InverseTransformPoint(mw); boreDirLocal = barrel.InverseTransformDirection(bore).normalized;
            var ax = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(bore, Vector3.up).normalized);
            trunnionAxisLocal = barrel.InverseTransformDirection(ax).normalized;
            var r0 = barrel.localRotation; float y0 = MuzzlePos.y;
            barrel.localRotation = r0 * Quaternion.AngleAxis(5f, trunnionAxisLocal); elevSign = MuzzlePos.y > y0 ? 1f : -1f; barrel.localRotation = r0;
            if (wsmr) wheelRadius = Mathf.Max(0.05f, wsmr.bounds.size.y / 2f);
            if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
            if (!muzzle) { muzzle = new GameObject("炮口").transform; muzzle.SetParent(barrel, false); }
            muzzle.localPosition = muzzleLocal; muzzle.rotation = Quaternion.LookRotation(bore);
        }

        public bool Busy => loadT >= 0f || recoilT >= 0f;
        /// <summary>装填：炮车边的一颗实心弹飞到炮口、推进炮膛（约 dur 秒）。</summary>
        public void Load(float dur = 1.6f)
        {
            if (loaded || Busy) return;
            loadT = 0f; loadDur = dur; Play(loadClip, 0.7f);
            if (balls.Length > 0)
            {
                if (ballNext >= balls.Length) { foreach (var b in balls) if (b) b.enabled = true; ballNext = 0; }
                var src = balls[ballNext++];
                if (src)
                {
                    var go = new GameObject("装填中的炮弹"); go.transform.SetParent(transform, true);
                    Mesh m;
                    if (src is SkinnedMeshRenderer smr) { m = new Mesh(); smr.BakeMesh(m, true); go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation); }
                    else { m = src.GetComponent<MeshFilter>().sharedMesh; go.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation); go.transform.localScale = src.transform.lossyScale; }
                    go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterials = src.sharedMaterials;
                    src.enabled = false;
                    // 弹的中心：用网格包围盒中心
                    var c = go.GetComponent<Renderer>().bounds.center; var holder = new GameObject("炮弹"); holder.transform.SetParent(transform, true);
                    holder.transform.position = c; go.transform.SetParent(holder.transform, true);
                    flyBall = holder.transform; flyFrom = c;
                }
            }
        }
        float loadDur = 1.6f;

        /// <summary>点放：装了弹才响；返回是否发射。</summary>
        public bool Fire()
        {
            if (!loaded || Busy) return false;
            loaded = false; recoilT = 0f; flashT = 0f;
            Play(fireClip, 1f);
            if (smoke) { smoke.transform.position = MuzzlePos; smoke.transform.rotation = Quaternion.LookRotation(BoreDir); smoke.Emit(45); }
            if (sparks) { sparks.transform.position = MuzzlePos; sparks.transform.rotation = Quaternion.LookRotation(BoreDir); sparks.Emit(14); }
            onFired.Invoke(MuzzlePos, BoreDir);
            LaunchShell();
            return true;
        }
        float Sea => float.IsNaN(seaY) ? MuzzlePos.y - 3f : seaY;
        /// <summary>实心弹出膛：抛物线经过炮口、出膛仰角 = 炮管仰角（至少 1.5°），落点在海面，射程随仰角。</summary>
        void LaunchShell()
        {
            var from = MuzzlePos; var flat = Vector3.ProjectOnPlane(BoreDir, Vector3.up).normalized;
            float th = Mathf.Max(elev, 1.5f) * Mathf.Deg2Rad;
            lastRange = Mathf.Clamp(rangeAt0 + elev * rangePerDeg, 60f, 420f);
            shotTan = Mathf.Tan(th); float h0 = from.y - Sea;
            shotA = (h0 + shotTan * lastRange) / (lastRange * lastRange);
            shotDur = 0.5f + lastRange / Mathf.Max(20f, shellSpeed); shotT = 0f; shotFrom = from; shotFlat = flat;
            if (!shot) MakeShot();
            if (shot)
            {
                shot.gameObject.SetActive(true); shot.position = from; if (shotR) shotR.enabled = true;
                if (trail) { trail.Clear(); trail.emitting = true; }
            }
            trailOff = -1f; Play(whistleClip, 0.35f);
        }
        void MakeShot()
        {
            var g = new GameObject("出膛炮弹"); g.transform.SetParent(transform, true); shot = g.transform;
            var src = balls.Length > 0 ? balls[0] : null;
            if (src)
            {
                Mesh m; if (src is SkinnedMeshRenderer smr) { m = new Mesh(); smr.BakeMesh(m, true); } else m = src.GetComponent<MeshFilter>().sharedMesh;
                var mg = new GameObject("弹"); mg.transform.SetParent(shot, false);
                mg.AddComponent<MeshFilter>().sharedMesh = m; shotR = mg.AddComponent<MeshRenderer>(); shotR.sharedMaterials = src.sharedMaterials;
                mg.transform.localScale = src.transform.lossyScale; mg.transform.rotation = src.transform.rotation;
                var c = shotR.bounds.center; mg.transform.position += shot.position - c;
            }
            trail = g.AddComponent<TrailRenderer>(); trail.time = 0.7f; trail.minVertexDistance = 0.4f;
            trail.widthCurve = AnimationCurve.Linear(0, 0.35f, 1, 0.03f); trail.numCapVertices = 2; trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(new Color(0.85f, 0.84f, 0.80f), 0), new GradientColorKey(new Color(0.9f, 0.9f, 0.9f), 1) }, new[] { new GradientAlphaKey(0.45f, 0), new GradientAlphaKey(0f, 1) });
            trail.colorGradient = gr; if (trailMat) trail.sharedMaterial = trailMat;
        }
        public Vector3 ShotPos(float s) { float x = s * lastRange; return shotFrom + shotFlat * x + Vector3.up * (shotTan * x - shotA * x * x); }
        void Splash(Vector3 p)
        {
            lastImpact = new Vector3(p.x, Sea, p.z);
            var up = Quaternion.Euler(-90f, 0f, 0f);
            if (splash) { splash.transform.SetPositionAndRotation(lastImpact, up); splash.Emit(50); }
            if (spray) { spray.transform.SetPositionAndRotation(lastImpact, up); spray.Emit(70); }
            if (foam) { foam.transform.SetPositionAndRotation(lastImpact + Vector3.up * 0.05f, up); foam.Emit(16); }
            splashSoundT = Vector3.Distance(lastImpact, MuzzlePos) / 340f;
            if (splashAudio) splashAudio.transform.position = lastImpact;
            onSplash.Invoke(lastImpact);
        }

        bool GuestNear()
        {
            if (controlDist <= 0f) return true;
            var c = Camera.main; if (!c) return false;
            var d = c.transform.position - transform.position; d.y = 0f; return d.magnitude < controlDist;
        }
        /// <summary>没装就装，装好了就放（客人扳机/指向确认都走这个）。</summary>
        public void Act() { if (loaded) Fire(); else Load(); }

        protected override void HoverReact() { hoverT = 0.3f; }
        protected override void OnConfirmed() { Act(); }

        public override void Tick(float dt)
        {
            base.Tick(dt); if (!inited) { Init(); if (!inited) return; }
            if (guestControl && DscPointer.Instance && DscPointer.Instance.HasRay && GuestNear())
            {
                AimDirection(DscPointer.Instance.CurrentRay.direction);
                if (DscPointer.Instance.TriggerDown) Act();
            }
            if (recoilT < 0f)
            {
                float y0 = yaw;
                yaw = Mathf.MoveTowards(yaw, targetYaw, yawDegPerSec * dt);
                rolled += (yaw - y0) * Mathf.Deg2Rad * 0.6f / Mathf.Max(0.05f, wheelRadius);   // 转向时轮子也跟着蹭
                if (!Mathf.Approximately(y0, yaw) && Mathf.Abs(yaw - targetYaw) < 0.01f) Play(rollClip, 0.3f);
            }
            elev = Mathf.MoveTowards(elev, targetElev, elevDegPerSec * dt);
            // 装填
            if (loadT >= 0f)
            {
                loadT += dt; float k = loadT / loadDur;
                if (flyBall)
                {
                    var mouth = MuzzlePos + BoreDir * 0.05f; var inside = MuzzlePos - BoreDir * 0.45f;
                    if (k < 0.6f) { float a = Smooth01(k / 0.6f); flyBall.position = Vector3.Lerp(flyFrom, mouth, a) + Vector3.up * Mathf.Sin(a * Mathf.PI) * 0.35f; }
                    else { float a = Smooth01((k - 0.6f) / 0.4f); flyBall.position = Vector3.Lerp(mouth, inside, a); }
                }
                if (k >= 1f) { loadT = -1f; loaded = true; if (flyBall) { Destroy0(flyBall.gameObject); flyBall = null; } }
            }
            // 后坐/拉回
            float rec = 0f;
            if (recoilT >= 0f)
            {
                recoilT += dt;
                rec = recoilT < recoilTime ? Smooth01(recoilT / recoilTime) : 1f - Smooth01((recoilT - recoilTime) / runOutTime);
                if (recoilT >= recoilTime + runOutTime) { recoilT = -1f; rec = 0f; }
            }
            if (flashT >= 0f)
            {
                flashT += dt; float f = flashT < 0.03f ? flashT / 0.03f : 1f - (flashT - 0.03f) / 0.12f;
                if (flash) { flash.transform.position = MuzzlePos + BoreDir * 0.25f; flash.intensity = Mathf.Clamp01(f) * flashMax; }
                if (flashT > 0.15f) { flashT = -1f; if (flash) flash.intensity = 0f; }
            }
            // 炮弹飞行 / 落海
            if (shotT >= 0f && shot)
            {
                shotT += dt; float s = Mathf.Clamp01(shotT / shotDur);
                shot.position = ShotPos(s);
                if (s >= 1f) { Splash(shot.position); shotT = -1f; if (shotR) shotR.enabled = false; if (trail) trail.emitting = false; trailOff = 1f; }
            }
            if (trailOff >= 0f) { trailOff -= dt; if (trailOff < 0f && shot) shot.gameObject.SetActive(false); }
            if (splashSoundT >= 0f) { splashSoundT -= dt; if (splashSoundT < 0f && splashAudio && splashClip && splashAudio.isActiveAndEnabled) splashAudio.PlayOneShot(splashClip, 1f); }
            float hw = 0f; if (hoverT > 0f) { hoverT -= dt; hw = Mathf.Sin(hoverT * 40f) * 0.25f * hoverT; }
            Apply(rec, hw);
        }
        float lastRec;
        void Apply(float rec, float hoverWiggle = 0f)
        {
            // 方向：绕炮车自己的竖轴转
            carriage.localRotation = Quaternion.Euler(0, yaw + hoverWiggle, 0) * carHomeRot;
            // 后坐：沿炮膛反方向（水平）往后退
            var back = carriage.parent ? carriage.parent.InverseTransformDirection(Vector3.ProjectOnPlane(-BoreDir, Vector3.up).normalized) : -BoreDir;
            var ps = carriage.parent ? carriage.parent.lossyScale.x : 1f;
            carriage.localPosition = carHomePos + back * (recoil * rec / Mathf.Max(1e-4f, ps));
            rolled -= (rec - lastRec) * recoil / Mathf.Max(0.05f, wheelRadius); lastRec = rec;
            barrel.localRotation = barrelHome * Quaternion.AngleAxis(elevSign * elev, trunnionAxisLocal);
            if (quoin && quoin.parent)
            {   // 抬炮口 = 把楔块往炮尾外抽（每度约 6 毫米）
                var flat = Vector3.ProjectOnPlane(barrel.TransformDirection(boreDirLocal), Vector3.up).normalized;
                quoin.localPosition = quoinHome + quoin.parent.InverseTransformDirection(flat) * (-elev * 0.006f / Mathf.Max(1e-4f, quoin.parent.lossyScale.x));
            }
            for (int i = 0; i < wheels.Length; i++) if (wheels[i]) wheels[i].localRotation = wheelHome[i] * Quaternion.AngleAxis(rolled * Mathf.Rad2Deg, wheels[i].InverseTransformDirection(barrel.TransformDirection(trunnionAxisLocal)));
        }
        static void Destroy0(GameObject g) { if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }


    }
}
