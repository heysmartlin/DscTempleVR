// 头显预览（12-16）：按格预计算的可见集（PVS）。只在预览副本里用，原场景不挂。
//   · 可走区域按 cell 米的平面网格分格，每格 = 可走面以上一段高度；编辑器里打射线算出每格看得见哪些 renderer（位集）。
//   · 运行时相机换格才切换：可见集外的 renderer 设 forceRenderingOff（不碰 enabled / SetActive，跟甲板、时刻、实地模式各管各的，自然取“与”）。
//   · 相机不在任何格里、甲板模式、实地模式：全部打开（退回不用可见集）。
//   · 狗、鸡鸭、交互道具、提示框、时刻卡、半透明/镂空件不归它管（烘的时候就没收进 rends）。
//   · 换格时 logcat 一行 DSC_PVS（格号、可见 renderer 数、可见三角面）。
using UnityEngine;

namespace Dsc.Interact
{
    public class DscPvs : MonoBehaviour
    {
        public TempleVR vr;
        public DscSeaDeck deck;
        public Renderer[] rends;
        public int[] tris;                 // 每个 renderer 的三角面（日志用）
        public Vector3 origin; public float cell = 2.5f; public int nx, nz;
        public int[] colStart, colCount;   // 每列（ix + iz*nx）在 cell 数组里的起点 / 个数
        public float[] cy0, cy1;           // 每格眼高范围（世界 y）
        public int words;                  // 每格位集占几个 ulong
        public ulong[] bits;               // cell k 的位集 = bits[k*words .. k*words+words-1]
        public bool usePvs = true;
        // 远处树低模（12-16）：lodHi[p] / lodLo[p] 是 rends 里的下标，lodB[p] 是树叶块包围盒；相机到包围盒近于 lodNear 用原件，否则用低模（±0.5 m 回差）
        public int[] lodHi, lodLo; public Bounds[] lodB; public float lodNear = 15f;
        bool[] lodFar; float lodT;
        int cur = -2; MonoBehaviour field;

        void Start()
        {
            // 对比测量用：persistentDataPath 下有 nopvs.txt 就不用可见集
            if (System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "nopvs.txt"))) usePvs = false;
            Debug.Log("DSC_PVS 启动 usePvs=" + usePvs + " 管辖 " + (rends != null ? rends.Length : 0));
            foreach (var mb in FindObjectsOfType<MonoBehaviour>(true)) if (mb && mb.GetType().Name == "FieldMode") { field = mb; break; }
        }

        public int CellAt(Vector3 p)
        {
            int ix = Mathf.FloorToInt((p.x - origin.x) / cell), iz = Mathf.FloorToInt((p.z - origin.z) / cell);
            if (ix < 0 || iz < 0 || ix >= nx || iz >= nz) return -1;
            int c = ix + iz * nx;
            for (int k = colStart[c], e = colStart[c] + colCount[c]; k < e; k++) if (p.y >= cy0[k] && p.y <= cy1[k]) return k;
            return -1;
        }

        bool FieldOn()
        {
            if (!field) return false;
            var pi = field.GetType().GetProperty("Active"); if (pi != null) return (bool)pi.GetValue(field);
            var fi = field.GetType().GetField("Active"); return fi != null && (bool)fi.GetValue(field);
        }

        void LateUpdate()
        {
            if (!vr || !vr.view) return;
            var cp = vr.view.transform.position;
            int k = (!usePvs || (deck && deck.IsOn) || FieldOn()) ? -1 : CellAt(cp);
            bool lodChanged = false;
            if (lodHi != null && lodHi.Length > 0 && (lodFar == null || Time.unscaledTime >= lodT))
            {
                lodT = Time.unscaledTime + 0.2f;
                if (lodFar == null) { lodFar = new bool[lodHi.Length]; for (int p = 0; p < lodFar.Length; p++) lodFar[p] = lodB[p].SqrDistance(cp) > lodNear * lodNear; lodChanged = true; }
                else for (int p = 0; p < lodFar.Length; p++)
                {
                    float d = Mathf.Sqrt(lodB[p].SqrDistance(cp));
                    bool far = lodFar[p] ? d > lodNear - 0.5f : d > lodNear + 0.5f;
                    if (far != lodFar[p]) { lodFar[p] = far; lodChanged = true; }
                }
            }
            if (k != cur) Apply(k);
            else if (lodChanged) ApplyLod(k);
        }

        bool Vis(int k, int i) => k < 0 || i < 0 || (bits[k * words + (i >> 6)] & (1UL << (i & 63))) != 0;

        void ApplyLod(int k)
        {
            if (lodHi == null || lodFar == null) return;
            for (int p = 0; p < lodHi.Length; p++)
            {
                bool v = Vis(k, lodHi[p]) || Vis(k, lodLo[p]);
                var h = lodHi[p] >= 0 ? rends[lodHi[p]] : null; var l = rends[lodLo[p]];
                if (h) h.forceRenderingOff = !(v && !lodFar[p]);
                if (l) l.forceRenderingOff = !(v && lodFar[p]);
            }
        }

        public void Apply(int k)
        {
            cur = k; long t = 0; int n = 0;
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i]; if (!r) continue;
                bool vis = k < 0 || (bits[k * words + (i >> 6)] & (1UL << (i & 63))) != 0;
                r.forceRenderingOff = !vis;
            }
            ApplyLod(k);
            for (int i = 0; i < rends.Length; i++) if (rends[i] && !rends[i].forceRenderingOff) { n++; t += tris[i]; }
            Debug.Log($"DSC_PVS cell={k} vis={n}/{rends.Length} tris={t / 1000}k");
        }

        void OnDisable()
        {
            foreach (var r in rends) if (r) r.forceRenderingOff = false;
            if (lodLo != null) foreach (var i in lodLo) if (rends[i]) rends[i].forceRenderingOff = true;   // 不用可见集时远处低模别跟原件叠着
            cur = -2;
        }
    }
}
