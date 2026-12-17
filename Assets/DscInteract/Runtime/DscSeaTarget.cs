// 海上浮靶（12-17）：木排 + 帆布靶幕 + 小旗，随浪起伏；被 DscGunnery 判命中后靶幕倒下、小旗落下，几秒后扶起。
using UnityEngine;

namespace Dsc.Interact
{
    public class DscSeaTarget : MonoBehaviour
    {
        public int number = 1;
        public float distance;                 // 离炮的水平距离（米），只用于提示
        public Transform screen, flag;         // 靶幕（命中倒下）、小旗（命中落下）
        public float bobAmp = 0.25f, bobPeriod = 4.5f, phase;
        public bool down; public int hits;
        float t, hitT = -1f; Vector3 basePos; Quaternion screenRot0; Vector3 flagPos0; bool inited;
        public void Init() { if (inited) return; inited = true; basePos = transform.position; if (screen) screenRot0 = screen.localRotation; if (flag) flagPos0 = flag.localPosition; }
        public void Hit() { Init(); hits++; hitT = 0f; down = true; }
        void Update() { Tick(Time.deltaTime); }
        public void Tick(float dt)
        {
            Init(); t += dt;
            float w = 2f * Mathf.PI / bobPeriod;
            transform.position = basePos + Vector3.up * Mathf.Sin(t * w + phase) * bobAmp;
            transform.rotation = Quaternion.Euler(Mathf.Sin(t * w * 0.9f + phase) * 4f, transform.eulerAngles.y, Mathf.Cos(t * w * 0.7f + phase) * 3f);
            if (hitT >= 0f)
            {
                hitT += dt;
                float k = hitT < 0.6f ? Mathf.SmoothStep(0f, 1f, hitT / 0.6f) : hitT < 5f ? 1f : Mathf.SmoothStep(1f, 0f, (hitT - 5f) / 1.2f);
                if (screen) screen.localRotation = screenRot0 * Quaternion.Euler(-80f * k, 0, 0);
                if (flag) flag.localPosition = flagPos0 + Vector3.down * 0.9f * k;
                if (hitT > 6.2f) { hitT = -1f; down = false; }
            }
        }
    }

}
