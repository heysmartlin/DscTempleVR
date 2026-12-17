// 12-16 头显预览：替身件标记。原件 renderer 与替身 renderer 都挂在这里——
//   DscMerge 见到被 MonoBehaviour 引用的件就不合并（替身方片靠物体中心做朝向，合并会坏）。
using UnityEngine;
public class DscImpostorLod : MonoBehaviour
{
    public Renderer[] originals;
    public Renderer impostor;
    public float switchDist = 3f;
}
