using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Dsc.Dog
{
    // 毛发层数：12-15 用户定只留实地多面版——不管实地还是虚拟，一律 12 层（原虚拟版 8 层 / 近处 6 层已删）。
    // 层数在 Forward.asset 的三个 MultiPassFur 渲染特性里（每帧读取），运行时改、停用时还原，不改资源文件。
    [DefaultExecutionOrder(900)]
    public class DogFurLod : MonoBehaviour
    {
        public int layers = 12;
        public static int Force;              // >0：强制层数（验收截图用）
        public int Current { get; private set; }

        readonly List<(object s, FieldInfo f, int orig)> slots = new List<(object, FieldInfo, int)>();

        void OnEnable()
        {
            slots.Clear(); Current = 0;
            var rp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
            var fi = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            var list = rp && fi != null ? fi.GetValue(rp) as ScriptableRendererData[] : null;
            if (list == null) { Debug.Log("DOGFUR no renderer data"); return; }
            foreach (var rd in list)
            {
                if (!rd) continue;
                foreach (var feat in rd.rendererFeatures)
                {
                    if (!feat || !feat.GetType().Name.StartsWith("MultiPassFur")) continue;
                    var s = feat.GetType().GetField("settings")?.GetValue(feat);
                    var af = s?.GetType().GetField("ShellAmount");
                    if (af != null) slots.Add((s, af, (int)af.GetValue(s)));
                }
            }
            Debug.Log("DOGFUR slots=" + slots.Count);
        }

        void OnDisable() { foreach (var x in slots) x.f.SetValue(x.s, x.orig); Current = 0; }

        void LateUpdate()
        {
            int n = Force > 0 ? Force : layers;
            if (n == Current) return;
            foreach (var x in slots) x.f.SetValue(x.s, n);
            Current = n;
        }
    }
}
