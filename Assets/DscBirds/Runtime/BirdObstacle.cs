// 家具 / 摆件上挂这个（连同 BoxCollider）：场景里的 BirdSpawnPoint 会把它自动算进鸡鸭的禁入区，散开时绕着走、不穿过去。
using UnityEngine;

namespace Dsc.Birds
{
    [RequireComponent(typeof(BoxCollider))]
    public class BirdObstacle : MonoBehaviour { }
}
