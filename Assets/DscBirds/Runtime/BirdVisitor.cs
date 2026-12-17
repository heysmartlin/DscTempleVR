// 场景里摆一个代表"访客/路人"的标记物：不用戴头显也能让鸡鸭对它有反应。
// 挂在任意 Transform 上（挪动/用动画/脚本驱动都行），每帧把自己的位置喂给 BirdGuests，
// 鸟群按跟真人头显完全一样的距离规则警戒/逃跑/散开。禁用或销毁这个物体 = 访客离开，鸟群会自己冷静、归队。
using UnityEngine;

namespace Dsc.Birds
{
    public class BirdVisitor : MonoBehaviour
    {
        [Tooltip("和本机头显（固定用 id=0）及其他访客区分开；留空（负数）按实例自动分配")] public int id = -1;
        static int nextId = 1;

        void OnEnable() { if (id < 0) id = nextId++; }
        void Update() => BirdGuests.SetRemote(id, transform.position, transform.forward);
        void OnDisable() => BirdGuests.RemoveRemote(id);
    }
}
