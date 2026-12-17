using UnityEngine;

namespace Dsc.Interact
{
    /// <summary>砚身组上的碰撞转发。</summary>
    [ExecuteAlways]
    public class DscInkstoneHit : MonoBehaviour
    {
        public DscInkstone owner;
        void OnCollisionEnter(Collision c) { if (owner) owner.OnHit(c); }
    }
}
