// P29 速射炮（57 毫米哈乞开斯六磅）：剧本 ③-4 十六发打靶。
// 转台（方向）、摇架（俯仰）带阻尼且限最大角速度（脚本 5.9：防甩炮，无准星界面）；
// 炮长 Load()：开闩→推弹入膛→合闩；客人点放 Fire()：后坐 0.18 m→复进→开闩抛壳；
// 炮口火光亮度封顶（脚本 5.8），炮烟粒子 ≤200；Judge() 按炮弹飞行时间判 中/偏左/偏右（活靶要打提前量）。
using System;
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscDeckGun : DscProp
    {
        public Transform yoke, cradle, barrel, breech, handwheel, muzzle, chamber, eject;
        public GameObject shellPrefab, casePrefab;
        public Light flash; public ParticleSystem smoke, sparks;
        [Header("瞄准")]
        public float yaw, pitch;                          // 当前（度）
        public float targetYaw, targetPitch;
        public float maxDegPerSec = 22f, smoothTime = 0.35f;
        public Vector2 yawLimit = new Vector2(-150, 150), pitchLimit = new Vector2(-5, 15);
        public bool pitchLocked = true; public float lockedPitch = 2f;
        public bool guestControl;                        // 客人掌炮：跟着客人的指向转，扳机点放
        [Header("射击")]
        public float recoil = 0.18f, recoilTime = 0.05f, returnTime = 0.6f, breechDrop = 0.13f, breechTime = 0.25f;
        public float shellFlightTime = 2f;               // 脚本：炮弹飞约 2 秒
        public float flashMax = 3f;
        public bool loaded;
        public AudioClip fireClip, breechClip, caseClip;
        [Serializable] public class FireEvent : UnityEvent<Vector3, Vector3> { }
        public FireEvent onFired = new FireEvent();       // 炮口位置、炮口方向

        Quaternion yokeHome, cradleHome, wheelHome; Vector3 barrelHome, breechHome;
        float yawV, pitchV, recoilT = -1f, breechOpen, breechTarget, flashT = -1f, wheelAngle, hoverT;
        GameObject liveShell; float loadT = -1f; float caseT = -1f; Transform caseObj; Vector3 caseV;
        bool inited;

        void Awake() { Init(); }
        public void Init()
        {
            if (inited || !yoke || !cradle || !barrel) return; inited = true;
            yokeHome = yoke.localRotation; cradleHome = cradle.localRotation; barrelHome = barrel.localPosition;
            breechHome = breech ? breech.localPosition : Vector3.zero; wheelHome = handwheel ? handwheel.localRotation : Quaternion.identity;
            if (flash) flash.intensity = 0f;
            if (pitchLocked) targetPitch = pitch = lockedPitch;
            Apply();
        }

        /// <summary>转到对准世界坐标点（仰角锁死时只转方向）。</summary>
        public void AimAt(Vector3 world)
        {
            var l = transform.InverseTransformPoint(world) - transform.InverseTransformPoint(cradle.position);
            targetYaw = Mathf.Clamp(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, yawLimit.x, yawLimit.y);
            if (!pitchLocked) targetPitch = Mathf.Clamp(Mathf.Atan2(l.y, new Vector2(l.x, l.z).magnitude) * Mathf.Rad2Deg, pitchLimit.x, pitchLimit.y);
        }
        public void AimDirection(Vector3 worldDir) { AimAt(cradle.position + worldDir * 100f); }

        /// <summary>炮长装填：开闩、推弹入膛、合闩（约 dur 秒）。</summary>
        public void Load(float dur = 1.4f)
        {
            if (loaded || loadT >= 0f) return;
            loadT = 0f; loadDur = Mathf.Max(0.6f, dur); breechTarget = 1f; Play(breechClip, 0.6f);
            if (shellPrefab && chamber)
            {
                liveShell = Instantiate(shellPrefab, chamber); liveShell.name = "炮弹_装填中";
                liveShell.transform.localRotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward);
            }
        }
        float loadDur = 1.4f;
        public bool Busy => loadT >= 0f || recoilT >= 0f;

        /// <summary>点放：有弹才响；返回是否发射。</summary>
        public bool Fire()
        {
            if (!loaded || Busy) return false;
            loaded = false; recoilT = 0f; flashT = 0f;
            Play(fireClip, 1f);
            if (smoke) smoke.Emit(40); if (sparks) sparks.Emit(12);
            if (liveShell) { Destroy0(liveShell); liveShell = null; }
            onFired.Invoke(muzzle.position, muzzle.forward);
            return true;
        }

        /// <summary>判靶：炮口方向射出、shellFlightTime 秒后落到靶所在的竖直面上，和那时的靶位比横向偏差。</summary>
        public static string Judge(Vector3 muzzlePos, Vector3 muzzleDir, Vector3 targetPos, Vector3 targetVel, float halfWidth, float flightTime)
        {
            var at = targetPos + targetVel * flightTime;
            var d = new Vector3(muzzleDir.x, 0, muzzleDir.z).normalized;
            var to = at - muzzlePos; to.y = 0;
            var right = Vector3.Cross(Vector3.up, d);
            float along = Vector3.Dot(to, d); if (along <= 0) return "未放";
            float side = Vector3.Dot(to, right);        // 靶在弹道线右边多少
            if (Mathf.Abs(side) <= halfWidth) return "中";
            return side > 0 ? "偏左" : "偏右";          // 靶在右边 = 炮打偏左了
        }

        protected override void HoverReact() { hoverT = 0.25f; }

        public override void Tick(float dt)
        {
            base.Tick(dt); if (!inited) { Init(); if (!inited) return; }
            if (guestControl && DscPointer.Instance && DscPointer.Instance.HasRay)
            {
                AimDirection(DscPointer.Instance.CurrentRay.direction);
                if (DscPointer.Instance.TriggerDown) Fire();
            }
            if (pitchLocked) targetPitch = lockedPitch;
            float y0 = yaw;
            yaw = Mathf.SmoothDamp(yaw, targetYaw, ref yawV, smoothTime, maxDegPerSec, dt);
            pitch = Mathf.SmoothDamp(pitch, targetPitch, ref pitchV, smoothTime, maxDegPerSec, dt);
            wheelAngle += (yaw - y0) * 6f;
            // 装填
            if (loadT >= 0f)
            {
                loadT += dt; float k = loadT / loadDur;
                if (liveShell && chamber)
                {
                    float push = Smooth01((k - 0.25f) / 0.45f);           // 0.25–0.7：推弹入膛
                    liveShell.transform.localPosition = new Vector3(0, 0, Mathf.Lerp(-0.45f, 0.075f, push));   // 弹底最后落在膛口（炮尾环前壁）
                }
                if (k > 0.75f && breechTarget > 0f) { breechTarget = 0f; Play(breechClip, 0.5f); }
                if (k >= 1f) { loadT = -1f; loaded = true; if (liveShell) liveShell.name = "炮弹_在膛"; }
            }
            // 后坐/复进，复进后开闩抛壳
            float rec = 0f;
            if (recoilT >= 0f)
            {
                recoilT += dt;
                rec = recoilT < recoilTime ? recoilT / recoilTime : 1f - Smooth01((recoilT - recoilTime) / returnTime);
                if (recoilT >= recoilTime + returnTime) { recoilT = -1f; rec = 0f; breechTarget = 1f; Play(breechClip, 0.6f); EjectCase(); }
            }
            breechOpen = Mathf.MoveTowards(breechOpen, breechTarget, dt / breechTime);
            if (flashT >= 0f)
            {
                flashT += dt; float f = flashT < 0.03f ? flashT / 0.03f : 1f - (flashT - 0.03f) / 0.12f;   // 亮度 ≥1 秒内不再闪
                if (flash) flash.intensity = Mathf.Clamp01(f) * flashMax;
                if (flashT > 0.15f) { flashT = -1f; if (flash) flash.intensity = 0f; }
            }
            if (caseT >= 0f && caseObj)
            {
                caseT += dt; caseV += Physics.gravity * dt; caseObj.position += caseV * dt;
                float floor = transform.position.y + 0.035f;
                if (caseObj.position.y < floor) { var p = caseObj.position; p.y = floor; caseObj.position = p; if (caseV.y < -0.5f) Play(caseClip, 0.5f); caseV = new Vector3(caseV.x * 0.4f, -caseV.y * 0.25f, caseV.z * 0.4f); }
                caseObj.Rotate(Vector3.right, 400f * dt * Mathf.Clamp01(caseV.magnitude), Space.Self);
                if (caseT > 2.5f) caseT = -1f;
            }
            float hw = 0f; if (hoverT > 0f) { hoverT -= dt; hw = Mathf.Sin(hoverT * 40f) * 0.4f * hoverT; }
            Apply(rec, hw);
        }
        void EjectCase()
        {
            if (!casePrefab || !eject) return;
            if (caseObj) Destroy0(caseObj.gameObject);
            caseObj = Instantiate(casePrefab, eject.position, eject.rotation * Quaternion.FromToRotation(Vector3.up, Vector3.forward)).transform;
            caseObj.name = "弹壳"; caseT = 0f; caseV = -muzzle.forward * 1.7f + Vector3.up * 1.1f + yoke.right * 0.3f;   // 往炮尾后上方抛出
        }
        void Apply(float rec = 0f, float hoverWiggle = 0f)
        {
            yoke.localRotation = yokeHome * Quaternion.Euler(0, yaw + hoverWiggle, 0);
            cradle.localRotation = cradleHome * Quaternion.Euler(-pitch, 0, 0);
            barrel.localPosition = barrelHome + Vector3.back * recoil * rec;
            if (breech) breech.localPosition = breechHome + Vector3.down * breechDrop * Smooth01(breechOpen);
            if (handwheel) handwheel.localRotation = wheelHome * Quaternion.Euler(wheelAngle, 0, 0);
        }
        static void Destroy0(GameObject g) { if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }
    }
}
