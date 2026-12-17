// 杆秤（12-15 起绑在宗祠里的混元秤架 HB10 上；原 P07 预制体同用）：秤杆绕提纽摆动（带阻尼，会自己起落几下再停）、秤砣沿杆滑、秤盘和秤砣始终竖直下垂（略滞后晃动）。
// 剧本 ①-5："别按。挪秤砣，等它自己平。"——AddLoad 往盘里添茶，AutoBalance 挪秤砣直到杆平，onLevel 事件报平。
// 刻度：MARK_0（定盘星）到 MARK_1KG 的距离 = 每公斤行程；读数 = 秤砣离定盘星的距离 / 每公斤行程。
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscSteelyard : DscProp
    {
        public Transform beam, pan, poise, stand, teaPile;
        public Transform mark0, mark1kg, hook;
        public bool useStand = true;
        [Header("状态")]
        public float load;                 // 盘里的货（kg）
        public float poiseKg;              // 秤砣所在刻度（kg）
        public float angle;                // 秤杆角度（度，正 = 秤钩一端下沉）
        [Header("手感")]
        public float degPerKg = 60f, maxDeg = 14f, omega = 5.5f, zeta = 0.18f, slideKgPerSec = 0.6f;
        public float teaKgFull = 1.5f;     // 茶堆满盘时的重量
        [Tooltip("盘里放的是整包茶（茶包盘点）时关掉散茶堆")] public bool showTeaPile = true;
        [Tooltip("秤砣从定盘星往外最多能走多远（米）")] public float travel = 0.55f;
        public UnityEvent onLevel = new UnityEvent();
        public AudioClip tickClip;

        Vector3 axis, poiseHome, teaScale; Quaternion beamHome, panHome, poiseHomeRot, panRel, poiseRel; float m0, kgLen, sgn = 1f;
        float vel, panSwing, panV, poSwing, poV, slideTarget = float.NaN, levelT; bool inited, levelSent;

        void Awake() { Init(); }
        public void Init()
        {
            if (inited || !beam || !mark0 || !mark1kg) return; inited = true;
            var d = mark1kg.localPosition - mark0.localPosition; kgLen = d.magnitude; axis = d / kgLen;
            m0 = Vector3.Dot(mark0.localPosition, axis);
            beamHome = beam.localRotation; panHome = pan ? pan.localRotation : Quaternion.identity;
            poiseHome = poise ? poise.localPosition : Vector3.zero; poiseHomeRot = poise ? poise.localRotation : Quaternion.identity;
            // 正角度要让秤钩一端往下：绕本地 Z 转正角会把 +X 一侧抬起
            if (hook) sgn = hook.localPosition.x > 0 ? -1f : 1f;
            if (teaPile) teaScale = teaPile.localScale;
            // 秤盘、秤砣按"相对整杆秤"的朝向记下，之后不管秤杆怎么转都直接摆回这个朝向 = 始终竖直下垂
            var inv = Quaternion.Inverse(transform.rotation);
            if (pan) panRel = inv * pan.rotation; if (poise) poiseRel = inv * poise.rotation;
            if (stand) stand.gameObject.SetActive(useStand);
            ApplyAll();
        }

        public float Reading => poiseKg;
        public float Imbalance => load - poiseKg;           // >0：货重，秤钩一端下沉
        public bool IsLevel => Mathf.Abs(angle) < 0.6f && Mathf.Abs(vel) < 3f;
        public void SetLoad(float kg) { load = Mathf.Max(0, kg); levelSent = false; UpdateTea(); }
        public void AddLoad(float kg) { SetLoad(load + kg); }
        public void SetPoise(float kg) { poiseKg = Mathf.Clamp(kg, -0.15f, MaxKg); slideTarget = float.NaN; levelSent = false; ApplyAll(); }
        public void SlidePoiseTo(float kg) { slideTarget = Mathf.Clamp(kg, -0.15f, MaxKg); levelSent = false; }
        /// <summary>挪秤砣找平：像人一样挪一下、等杆晃停、看它往哪边沉再挪（不直接跳到答案）。</summary>
        public void AutoBalance() { autoBal = true; levelSent = false; handWait = 0f; avgAng = angle; handTarget = float.NaN; }
        public bool Balancing => autoBal;
        bool autoBal; float handWait, avgAng, handTarget = float.NaN;
        public float MaxKg => (Vector3.Dot(poiseHome, axis) - m0 + travel) / Mathf.Max(1e-4f, kgLen);
        public void Nudge(float degPerSec) { vel += degPerSec; }

        void UpdateTea()
        {
            if (!teaPile) return;
            float k = Mathf.Clamp01(load / teaKgFull); teaPile.gameObject.SetActive(showTeaPile && load > 0.005f);
            float s = Mathf.Pow(k, 1f / 3f); teaPile.localScale = new Vector3(teaScale.x * (0.35f + 0.65f * s), teaScale.y * (0.25f + 0.75f * k), teaScale.z * (0.35f + 0.65f * s));
        }
        void ApplyAll()
        {
            if (!inited) return;
            beam.localRotation = beamHome * Quaternion.Euler(0, 0, sgn * angle);
            if (poise)
            {
                poise.localPosition = poiseHome + axis * (poiseKg * kgLen);
                poise.rotation = transform.rotation * poiseRel * Quaternion.Euler(0, 0, poSwing);
            }
            if (pan) pan.rotation = transform.rotation * panRel * Quaternion.Euler(0, 0, panSwing);
            UpdateTea();
        }

        protected override void HoverReact() { Nudge(9f); Play(tickClip, 0.3f); }

        public override void Tick(float dt)
        {
            base.Tick(dt); if (!inited) { Init(); if (!inited) return; }
            avgAng += (angle - avgAng) * Mathf.Min(1f, dt / 0.45f);       // 眼睛看到的"平均倾向"
            if (autoBal)
            {
                if (!float.IsNaN(handTarget))
                {
                    poiseKg = Mathf.MoveTowards(poiseKg, handTarget, slideKgPerSec * dt);
                    if (Mathf.Approximately(poiseKg, handTarget)) { handTarget = float.NaN; handWait = 0f; }
                }
                else if ((handWait += dt) > 0.8f)
                {
                    if (Mathf.Abs(avgAng) < 0.35f && Mathf.Abs(vel) < 3f) autoBal = false;       // 平了，松手
                    else
                    {   // 杆顶到止挡时看不出差多少：大步挪；快平了小步挪
                        float stepMax = Mathf.Abs(avgAng) > maxDeg * 0.85f ? 0.45f : 0.25f;
                        handTarget = Mathf.Clamp(poiseKg + Mathf.Clamp(avgAng / degPerKg * 0.85f, -stepMax, stepMax), -0.15f, MaxKg); Play(tickClip, 0.2f);
                    }
                }
            }
            else if (!float.IsNaN(slideTarget))
            {
                poiseKg = Mathf.MoveTowards(poiseKg, slideTarget, slideKgPerSec * dt);
                if (Mathf.Approximately(poiseKg, slideTarget)) slideTarget = float.NaN;
            }
            float eq = Mathf.Clamp(Imbalance * degPerKg, -maxDeg, maxDeg);
            Spring(ref angle, ref vel, eq, omega, zeta, dt);
            if (angle > maxDeg) { angle = maxDeg; vel = -vel * 0.25f; Play(tickClip, 0.4f); }      // 碰到秤架止挡
            if (angle < -maxDeg) { angle = -maxDeg; vel = -vel * 0.25f; Play(tickClip, 0.4f); }
            Spring(ref panSwing, ref panV, 0f, 6.5f, 0.15f, dt); panV += vel * dt * -2.2f;          // 秤盘、秤砣跟着晃一点
            Spring(ref poSwing, ref poV, 0f, 9f, 0.18f, dt); poV += vel * dt * -1.6f;
            ApplyAll();
            if (IsLevel) { levelT += dt; if (levelT > 0.5f && !levelSent && !autoBal && load > 0.005f) { levelSent = true; onLevel.Invoke(); } } else levelT = 0f;
        }
    }
}
