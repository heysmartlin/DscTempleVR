// 挂在每件导览道具上：属于哪个时刻（-1 = 一直在）。导览按时刻显隐，客人看不见时才换。
using UnityEngine;

namespace Dsc.Tour
{
    public class TourProp : MonoBehaviour
    {
        public int moment = -1;
        [TextArea] public string note;     // 道具名 / 剧本出处 / 占位说明（只给验收看）
        [HideInInspector] public Bounds bounds;   // 搭建时记下的包围盒（关着的物体拿不到渲染器包围盒）
        [HideInInspector] public bool hasBounds;
    }
}
