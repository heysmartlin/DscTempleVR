// 12-17 只在某几个时刻显示的场景件（时刻 1–5）。DscStoryMoments.ApplyMoment 换时刻时统一开关。
// 用法：挂在物体上，填 from / to（含两端）。例：时刻一树苗 1–1，后花园米箩 5–5。
using UnityEngine;
namespace Dsc.Interact
{
    public class DscMomentOnly : MonoBehaviour
    {
        [Range(1, 5)] public int from = 1;
        [Range(1, 5)] public int to = 5;
        static DscMomentOnly[] all;
        public static void Apply(int m)
        {
            if (all == null) all = FindObjectsOfType<DscMomentOnly>(true);
            foreach (var a in all) if (a) a.gameObject.SetActive(m >= a.from && m <= a.to);
        }
        public static void Reset() { all = null; }
    }
}
