// 交互道具演示：进 Play 后每件道具轮流做一遍剧本里的动作（只用于测试场景，正式场景不放）。
using System.Collections;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscInteractDemo : MonoBehaviour
    {
        public float gap = 2f;
        IEnumerator Start()
        {
            var w = new WaitForSeconds(gap);
            while (true)
            {
                foreach (var a in FindObjectsOfType<DscAbacus>()) { a.SetNumber(Random.Range(100, 99999)); yield return w; a.Rattle(1f); }
                foreach (var k in FindObjectsOfType<DscInkstone>()) { k.SetLid(false); yield return w; k.SetLid(true); yield return w; }
                foreach (var s in FindObjectsOfType<DscSteelyard>()) { s.SetLoad(0f); s.SetPoise(0f); yield return w; s.AddLoad(Random.Range(0.3f, 1.2f)); yield return w; s.AutoBalance(); yield return new WaitForSeconds(gap * 3); }
                foreach (var g in FindObjectsOfType<DscGoSet>()) { g.SetLid(true, true); g.SetLid(false, true); yield return w; for (int n = 0; n < 4; n++) { g.Place(n % 2 == 0, Random.Range(0, 19), Random.Range(0, 19)); yield return new WaitForSeconds(0.6f); } g.SetLid(true, false); g.SetLid(false, false); }
                foreach (var u in FindObjectsOfType<DscUmbrella>()) { u.Close(); yield return w; u.Open(); yield return w; }
                foreach (var gun in FindObjectsOfType<DscDeckGun>()) { gun.targetYaw = Random.Range(-40f, 40f); yield return w; gun.Load(); yield return w; gun.Fire(); yield return w; }
            }
        }
    }
}
