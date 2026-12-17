// 甲板炮术操练（12-17，意见 JK45「海面上应该放什么帮助练习」）：
//   北洋水师平时打靶用的是"浮靶"——木排上立一面帆布靶幕、插一面小旗，抛锚在海上，远近分几座。
//   这里在炮口所对的海面上摆三座浮靶（一号 100 米、二号 140 米、三号 180 米，略错开），随浪起伏。
//   炮弹落海后报落点：落在靶 hitRadius 以内算命中（靶幕倒下、小旗落下，5 秒后扶起）；没中就报"偏左/偏右几米、近/远几米"。
//   提示走系统提示框（每门炮上方一个）。
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscGunnery : MonoBehaviour
    {
        public List<DscCannon> guns = new List<DscCannon>();
        public List<DscHint> hints = new List<DscHint>();
        public List<DscSeaTarget> targets = new List<DscSeaTarget>();
        public float hitRadius = 9f;
        public AudioClip hitClip;
        public string lastReport = ""; public DscSeaTarget lastHit;
        static readonly string[] CN = { "零", "一", "二", "三", "四", "五" };

        void Awake() { Hook(); }
        public void Hook()
        {
            for (int i = 0; i < guns.Count; i++)
            {
                var g = guns[i]; int k = i; if (!g) continue;
                g.onSplash.RemoveAllListeners(); g.onSplash.AddListener(p => OnSplash(k, p));
            }
            Intro();
        }
        public void Intro()
        {
            var s = "炮术操练\n海上三座浮靶：" + string.Join("、", targets.Select(t => CN[t.number] + "号 " + Mathf.RoundToInt(t.distance) + " 米")) +
                    "。\n站到炮后，手柄朝海面指：炮跟着转、抬高压低。扣扳机（或指住炮）先装填，再扣一下开火。抬高打得远，压低打得近。";
            foreach (var h in hints) if (h) h.Set(s);
        }
        void OnSplash(int gi, Vector3 p)
        {
            var g = guns[gi]; if (!g) return;
            DscSeaTarget best = null; float bd = float.MaxValue;
            foreach (var t in targets) { if (!t) continue; var d = Flat(t.transform.position - p).magnitude; if (d < bd) { bd = d; best = t; } }
            if (!best) return;
            string s;
            if (bd <= hitRadius)
            {
                best.Hit(); lastHit = best; if (hitClip && hints.Count > gi && hints[gi]) hints[gi].Play(hitClip, 0.9f);
                s = "命中！\n" + CN[best.number] + "号浮靶（" + Mathf.RoundToInt(best.distance) + " 米），靶幕倒了。\n这一炮打了 " + Mathf.RoundToInt(g.lastRange) + " 米。";
            }
            else
            {
                lastHit = null;
                var muz = g.MuzzlePos; var fwd = Flat(best.transform.position - muz).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                var off = Flat(p - best.transform.position); float lr = Vector3.Dot(off, right), fb = Vector3.Dot(off, fwd);
                string side = Mathf.Abs(lr) < 2f ? "左右正好" : (lr > 0 ? "偏右 " : "偏左 ") + Mathf.RoundToInt(Mathf.Abs(lr)) + " 米";
                string far = Mathf.Abs(fb) < 2f ? "远近正好" : (fb > 0 ? "远了 " : "近了 ") + Mathf.RoundToInt(Mathf.Abs(fb)) + " 米";
                string tip = fb > 2f ? "炮口压低一点。" : fb < -2f ? "炮口抬高一点。" : Mathf.Abs(lr) >= 2f ? "炮身往" + (lr > 0 ? "左" : "右") + "转一点。" : "";
                s = "没打中\n离" + CN[best.number] + "号浮靶最近：" + side + "，" + far + "。\n" + tip;
            }
            lastReport = s;
            if (hints.Count > gi && hints[gi]) hints[gi].Set(s);
        }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        public void Tick(float dt) { foreach (var t in targets) if (t) t.Tick(dt); }
    }
}
