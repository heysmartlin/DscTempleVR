// 12-16 婚嫁天井第八版（奇幻）：锦鲤在半空沿椭圆/螺旋游动，身子两段（摆1/摆2）左右摆尾，转弯时朝圈内侧倾
using UnityEngine;

namespace Dsc.Tour
{
    public class TourSwim : MonoBehaviour
    {
        public Vector3 c;              // 圈心（y＝地面高）
        public float a = 4f, b = 5f;   // 椭圆半轴（x / z，米）
        public float y0 = 3f, ya = 0.2f, yk = 2f, yph;   // 离地高度、上下起伏幅度、每圈起伏次数、起伏相位
        public float period = 40f;     // 游一圈（秒）
        public float phase;            // 圈上起点（弧度）
        public float dir = 1f;         // 1 逆时针 / -1 顺时针（俯视）
        public float wig = 14f, wigHz = 0.8f, bank = 12f;
        Transform s1, s2; Quaternion r1, r2; bool init;

        void Init()
        {
            if (init) return; init = true;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.Contains("摆1")) { s1 = t; r1 = t.localRotation; }
                else if (t.name.Contains("摆2")) { s2 = t; r2 = t.localRotation; }
            }
        }

        Vector3 Eval(float th) => new Vector3(c.x + a * Mathf.Cos(th), c.y + y0 + ya * Mathf.Sin(yk * th + yph), c.z + b * Mathf.Sin(th));

        public void Pose(float time)
        {
            Init();
            float th = phase + dir * time * 6.2832f / Mathf.Max(1f, period);
            Vector3 p = Eval(th), f = (Eval(th + dir * 0.01f) - p).normalized;
            Vector3 toC = new Vector3(c.x - p.x, 0f, c.z - p.z).normalized;
            Vector3 up = (Vector3.up + toC * Mathf.Tan(bank * Mathf.Deg2Rad)).normalized;
            transform.SetPositionAndRotation(p, Quaternion.LookRotation(f, up));
            float w = time * 6.2832f * wigHz;
            if (s1) s1.localRotation = r1 * Quaternion.Euler(0f, wig * 0.45f * Mathf.Sin(w), 0f);
            if (s2) s2.localRotation = r2 * Quaternion.Euler(0f, wig * Mathf.Sin(w - 1.1f), 0f);
        }

        void Update() { Pose(Time.time); }
    }
}
