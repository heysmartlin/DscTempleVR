// 客人的"指"（游戏脚本 v2 2.1 / 5.9）：手柄射线停 0.2 秒=悬停反应，停 0.5 秒或按扳机=确认；
// 没有手柄时用注视，停 1.5 秒确认。射线本身不画，只在射线前端 ≤20 cm 处画一个淡光点。
// 手势追踪（食指伸出、拇指食指捏合）等接入 PICO 手部接口后，往 Ray/Pinch 两处补即可。
using UnityEngine;
using UnityEngine.XR;

namespace Dsc.Interact
{
    public class DscPointer : MonoBehaviour
    {
        public static DscPointer Instance { get; private set; }
        [Tooltip("头显相机的父物体（追踪空间原点）；空则用 Camera.main 的父物体")]
        public Transform rig;
        public float maxDistance = 15f;
        public float hoverDelay = 0.2f, pointConfirm = 0.5f, gazeConfirm = 1.5f;
        public bool useGazeFallback = true;
        public Transform tipDot;                 // 淡光点（可空）
        public float tipLength = 0.2f;

        public Ray CurrentRay { get; private set; }
        public bool HasRay { get; private set; }
        public bool FromController { get; private set; }
        public bool TriggerHeld { get; private set; }
        public bool TriggerDown { get; private set; }   // 本帧刚按下（点放用）
        public DscProp Target { get; private set; }

        // 编辑器测试 / 无头显调试：设了就用它代替真实输入
        public bool simulate;
        public Ray simRay; public bool simTrigger; public bool simFromController = true;

        float dwell; bool trigPrev; bool confirmed;

        void OnEnable() { Instance = this; }
        /// <summary>编辑器测试里没有 OnEnable：手动设成当前指向。</summary>
        public void MakeCurrent() { Instance = this; }
        void OnDisable() { if (Instance == this) Instance = null; }
        void Update() { Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            ReadInput();
            DscProp hit = null; float dist = maxDistance;
            if (HasRay && Physics.Raycast(CurrentRay, out var h, maxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                hit = h.collider.GetComponentInParent<DscProp>(); dist = h.distance;
                if (hit && !hit.Accepts) hit = null;
            }
            if (hit != Target)
            {
                if (Target) Target.HoverExit();
                Target = hit; dwell = 0f; confirmed = false;
            }
            if (Target)
            {
                dwell += dt;
                if (dwell >= hoverDelay) Target.HoverEnter();
                float need = FromController ? pointConfirm : gazeConfirm;
                if (!confirmed && (dwell >= need || (FromController && TriggerDown && dwell >= hoverDelay)))
                { confirmed = true; Target.Confirm(); }
            }
            if (tipDot)
            {
                bool show = HasRay && FromController;
                tipDot.gameObject.SetActive(show);
                if (show) tipDot.position = CurrentRay.origin + CurrentRay.direction * Mathf.Min(tipLength, dist);
            }
        }

        void ReadInput()
        {
            if (simulate)
            {
                CurrentRay = simRay; HasRay = true; FromController = simFromController;
                TriggerDown = simTrigger && !trigPrev; TriggerHeld = simTrigger; trigPrev = simTrigger; return;
            }
            var cam = Camera.main; var space = rig ? rig : (cam ? cam.transform.parent : null);
            HasRay = false; FromController = false; bool trig = false;
            foreach (var node in new[] { XRNode.RightHand, XRNode.LeftHand })
            {
                var d = InputDevices.GetDeviceAtXRNode(node);
                if (!d.isValid || !d.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p)) continue;
                d.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion r);
                if (space) { p = space.TransformPoint(p); r = space.rotation * r; }
                CurrentRay = new Ray(p, r * Vector3.forward); HasRay = true; FromController = true;
                d.TryGetFeatureValue(CommonUsages.triggerButton, out trig);
                break;
            }
            if (!HasRay && useGazeFallback && cam) { CurrentRay = new Ray(cam.transform.position, cam.transform.forward); HasRay = true; }
            TriggerDown = trig && !trigPrev; TriggerHeld = trig; trigPrev = trig;
        }
    }
}
