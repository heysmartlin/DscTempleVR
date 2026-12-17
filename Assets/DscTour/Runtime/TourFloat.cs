// 婚嫁天井的"震撼"装点：悬空灯笼/囍字缓缓上下浮动、慢慢自转（不讲物理，只求好看）。
using UnityEngine;

namespace Dsc.Tour
{
    public class TourFloat : MonoBehaviour
    {
        public float amp = 0.12f;      // 上下浮动幅度（m）
        public float period = 5f;      // 一个来回（秒）
        public float spin;             // 自转（度/秒）
        public float phase;
        Vector3 basePos; bool init;

        void OnEnable() { if (!init) { basePos = transform.localPosition; init = true; } }

        void Update()
        {
            float t = Time.time * 6.2832f / Mathf.Max(0.5f, period) + phase;
            transform.localPosition = basePos + Vector3.up * (Mathf.Sin(t) * amp);
            if (spin != 0f) transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
        }
    }
}
