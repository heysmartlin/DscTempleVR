// 12-16 婚嫁天井：悬浮牡丹花头——缓慢上下浮动，花脸（本地 +Z）自动转向游客（主相机 = 头显）
// 游客离得太远（> maxDist）就回到初始朝向；转向用角速度上限，不会一下扭过去
using UnityEngine;

namespace Dsc.Tour
{
    public class TourFaceVisitor : MonoBehaviour
    {
        public float bob = 0.12f;        // 上下浮动幅度（米）
        public float period = 6f;        // 浮动一个来回（秒）
        public float turnSpeed = 60f;    // 转向角速度上限（度/秒）
        public float sway = 4f;          // 花脸轻微摇摆（度）
        public float maxDist = 30f;      // 游客在这个距离内才转向
        Vector3 basePos; Quaternion idle; float ph; bool init;

        void Init()
        {
            if (init) return; init = true;
            basePos = transform.position; idle = transform.rotation;
            ph = (GetInstanceID() & 1023) / 1023f * 6.283f;
        }

        static Transform Viewer()
        {
            var c = Camera.main;
            if (c) return c.transform;
            foreach (var x in Camera.allCameras) if (x.enabled && x.targetTexture == null) return x.transform;
            return null;
        }

        Quaternion Look(Vector3 eye, float t)
        {
            var d = eye - transform.position;
            if (d.sqrMagnitude < 1e-4f) return transform.rotation;
            return Quaternion.LookRotation(d.normalized, Vector3.up) * Quaternion.Euler(0, 0, sway * Mathf.Sin(t * 0.7f + ph));
        }

        /// 编辑器里截图用：立刻朝向给定的眼睛位置
        public void FaceTo(Vector3 eye) { Init(); transform.rotation = Look(eye, 0f); }

        public static void FaceAllTo(Vector3 eye)
        {
            foreach (var f in Object.FindObjectsOfType<TourFaceVisitor>(true)) f.FaceTo(eye);
        }

        void Update()
        {
            Init();
            float t = Time.time;
            transform.position = basePos + Vector3.up * (bob * Mathf.Sin(t * 6.283f / Mathf.Max(0.5f, period) + ph));
            var v = Viewer();
            var target = idle;
            if (v && (v.position - transform.position).magnitude < maxDist) target = Look(v.position, t);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
        }
    }
}
