// P19 红伞：开合（4 个形态键依次此消彼长：close_025→050→075→100，不能直接拉 close_100），
// 伞骨滑套挂点 GRIP_L 随收伞沿伞杆下移 0.231 m；剧本 ②-7 合着立在门侧，②-8 长辈撑开候在轿边。
using UnityEngine;

namespace Dsc.Interact
{
    public class DscUmbrella : DscProp
    {
        public SkinnedMeshRenderer smr;
        public int[] closeShapes = { 0, 1, 2, 3 };   // close_025/050/075/100 的形态键序号
        [Range(0, 1)] public float open = 1f;        // 1 = 撑开，0 = 收拢
        public Transform gripL; public Vector3 gripLOpenLocal; public float runnerOffset = -0.231f;
        public AudioClip openClip;
        float target = 1f, speed = 1f / 1.1f, wob, wobV;
        Quaternion baseRot; bool baseSet;

        void Awake() { Init(); }
        public void Init() { target = open; Apply(); }
        public void Open(float dur = 1.1f) { SetTarget(1f, dur); }
        public void Close(float dur = 1.1f) { SetTarget(0f, dur); }
        public void SetOpen(float v) { open = target = Mathf.Clamp01(v); Apply(); }
        void SetTarget(float t, float dur) { if (Mathf.Approximately(t, target)) return; target = t; speed = 1f / Mathf.Max(0.05f, dur); Play(openClip, 0.6f); }
        public bool Moving => !Mathf.Approximately(open, target);

        void Apply()
        {
            float c = (1f - open) * 4f;                      // 0..4
            if (smr)
                for (int i = 0; i < 4 && i < closeShapes.Length; i++)
                {
                    float w = Mathf.Clamp01(1f - Mathf.Abs(c - (i + 1)));      // 帐篷函数：相邻两个此消彼长
                    if (i == 3 && c >= 4f) w = 1f;
                    if (closeShapes[i] >= 0 && closeShapes[i] < smr.sharedMesh.blendShapeCount) smr.SetBlendShapeWeight(closeShapes[i], w * FullWeight(closeShapes[i]));
                }
            if (gripL) gripL.localPosition = gripLOpenLocal + Vector3.up * runnerOffset * (1f - open);
        }

        /// <summary>形态键"满值"：glTF 导入的帧权重是 1（FBX 是 100），超过满值 Unity 会外推变形，所以按帧权重给。</summary>
        public float FullWeight(int shape) { var m = smr.sharedMesh; int n = m.GetBlendShapeFrameCount(shape); return n > 0 ? m.GetBlendShapeFrameWeight(shape, n - 1) : 100f; }
        /// <summary>某个收伞键当前占满值的百分比（0–100）。</summary>
        public float ShapePercent(int i) => smr ? smr.GetBlendShapeWeight(closeShapes[i]) / FullWeight(closeShapes[i]) * 100f : -1f;

        protected override void HoverReact() { wobV += 40f; }

        public override void Tick(float dt)
        {
            base.Tick(dt);
            if (Moving) { open = Mathf.MoveTowards(open, target, speed * dt); Apply(); }
            if (smr)
            {
                if (!baseSet) { baseRot = smr.transform.localRotation; baseSet = true; }
                Spring(ref wob, ref wobV, 0f, 14f, 0.25f, dt);
                smr.transform.localRotation = baseRot * Quaternion.Euler(0f, wob, 0f);   // 绕伞杆轻轻一转
            }
        }
    }
}
