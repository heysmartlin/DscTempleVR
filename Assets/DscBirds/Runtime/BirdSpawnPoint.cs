// 场景里鸡鸭的固定落位点（比如线稿祠堂的正门门洞）：菜单 DSC/禽类/… 生成鸡鸭时优先放这里，
// 并把活动范围 area、禁入区 noGo（墙 / 门槛 / 抱鼓石 / 柱子 / 家具）自动接到每只鸟上。
// 场景里挂了 BirdObstacle 的家具也会自动并进禁入区（运行开始时 + 菜单生成时 + 实地布置改动后 Rebuild）。
// 碰撞盒 enabled = false 的禁入区不算（实地布置里"停用"= 现场没有这件东西）。
// 母鸡 / 鸭的归队点（Return）= 运行开始时它们所在的位置，所以放在这里就等于把归队点设在这里。
using UnityEngine;

namespace Dsc.Birds
{
    [DefaultExecutionOrder(-200)]   // 12-17：先于 BirdBrain.Awake 把小鸡摆好，鸟记下的原位就是新位置
    public class BirdSpawnPoint : MonoBehaviour
    {
        [Tooltip("母鸡站位（15 只小鸡围着它摆两圈）")] public Transform brood;
        [Tooltip("鸭站位")] public Transform duck;
        [Tooltip("活动范围")] public BoxCollider area;
        [Tooltip("禁入区：墙、门槛、抱鼓石、柱子、家具")] public BoxCollider[] noGo;
        [Tooltip("闲逛拴在原位多大半径内（米）；受惊散开不受限，散完会走回原位")] public float homeRadius = 0.8f;

        [Header("巡游（母鸡领小鸡从左走到右，再回门前）")]
        [Tooltip("依次经过的点（站在门外面向正门：先左后右）；走完自动回母鸡原位")] public Transform[] paradePts;
        [Tooltip("开场后多久第一次巡游（秒）")] public float paradeFirst = 15f;
        [Tooltip("上一次走完后隔多久再巡游（秒，随机取范围内）")] public Vector2 paradeGap = new Vector2(70f, 110f);
        [Tooltip("客人离母鸡这么近就不开始巡游（米）")] public float paradeQuiet = 2.5f;
        [Tooltip("12-17 用户：没人时不自己走开 → 默认关。开着 = 照旧定时巡游")] public bool autoParade = false;

        [Header("小鸡（12-17 用户：只一群，只数取 2 的 N 次方，在原位随机散开，之后动作随机；只有游客/3D 人物走近才走开）")]
        [Tooltip("小鸡只数 = 2 的 N 次方（4 → 16 只）"), Range(0, 6)] public int chickPow = 4;
        [Tooltip("小鸡在母鸡原位多大半径内随机散开（米）")] public float chickScatter = 0.9f;
        [Tooltip("小鸡之间至少隔多远（米）")] public float chickGap = 0.16f;
        public int ChickCount => 1 << Mathf.Clamp(chickPow, 0, 6);

        BoxCollider[] last;
        BirdBrain hen; float nextParade; bool wasParading, paradeOnce;

        public BoxCollider[] AllNoGo()
        {
            var l = new System.Collections.Generic.List<BoxCollider>();
            if (noGo != null) foreach (var b in noGo) if (b && b.enabled && !l.Contains(b)) l.Add(b);
            foreach (var o in FindObjectsOfType<BirdObstacle>(true))
            {
                var b = o.GetComponent<BoxCollider>();
                if (b && b.enabled && !l.Contains(b)) l.Add(b);
            }
            return l.ToArray();
        }

        public void Apply(BirdBrain b) => Apply(b, AllNoGo());

        void Apply(BirdBrain b, BoxCollider[] all)
        {
            if (!b) return;
            b.area = area;
            b.noGo = all;
            b.leashHome = true; b.homeRadius = homeRadius;
        }

        void Awake() { ArrangeChicks(); Rebuild(); nextParade = Time.time + paradeFirst; }   // 运行时把场景里的家具障碍并进来（家具和鸡鸭分属两个预制体，互相引用存不进预制体）

        void Update()
        {
            if (paradePts == null || paradePts.Length == 0) return;
            if (!autoParade && !paradeOnce) return;   // 12-17：没人时待在原位附近，不自己巡游走开
            if (!hen) foreach (var b in GetComponentsInChildren<BirdBrain>()) if (b.kind == BirdKind.Hen) { hen = b; break; }
            if (!hen) return;
            if (wasParading && !hen.Parading) nextParade = Time.time + Random.Range(paradeGap.x, paradeGap.y);   // 间隔从走完算
            wasParading = hen.Parading;
            if (Time.time < nextParade) return;
            BirdGuests.Nearest(hen.transform.position, out float d);
            if (d < paradeQuiet || hen.Parading) { nextParade = Time.time + 5f; return; }
            var pts = new System.Collections.Generic.List<Vector3>();
            foreach (var t in paradePts) if (t) pts.Add(t.position);
            pts.Add(hen.Home);
            if (hen.StartParade(pts.ToArray())) { wasParading = true; paradeOnce = false; nextParade = Time.time + 9999f; }
            else nextParade = Time.time + 5f;
        }

        /// <summary>马上巡游一次（导览/调试用）</summary>
        public void ParadeNow() { nextParade = 0f; paradeOnce = true; }

        /// <summary>12-17：小鸡整理成一群——多的停用、少的复制，围着母鸡原位随机撒开（每次运行都不一样；seed≠0 = 固定，出图用）。</summary>
        public void ArrangeChicks(int seed = 0)
        {
            BirdBrain hen0 = null; var list = new System.Collections.Generic.List<BirdBrain>();
            foreach (var b in GetComponentsInChildren<BirdBrain>(true)) { if (b.kind == BirdKind.Hen) { if (!hen0) hen0 = b; } else if (b.kind == BirdKind.Chick) list.Add(b); }
            if (list.Count == 0) return;
            int n = ChickCount;
            while (Application.isPlaying && list.Count < n) { var c = Instantiate(list[0], list[0].transform.parent); c.name = list[0].name + "_" + list.Count; list.Add(c); }
            var keep = Random.state; if (seed != 0) Random.InitState(seed);
            Vector3 c0 = brood ? brood.position : (hen0 ? hen0.transform.position : transform.position);
            var placed = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (i >= n) { b.gameObject.SetActive(false); continue; }
                if (!b.gameObject.activeSelf) b.gameObject.SetActive(true);
                float y = b.transform.position.y; Vector3 p = new Vector3(c0.x, y, c0.z);
                for (int k = 0; k < 60; k++)
                {
                    var r = Random.insideUnitCircle * chickScatter;
                    var q = new Vector3(c0.x + r.x, y, c0.z + r.y);
                    bool ok = !hen0 || BirdGuests.Flat(q, hen0.transform.position) > 0.22f;
                    if (ok) foreach (var o in placed) if (BirdGuests.Flat(q, o) < chickGap) { ok = false; break; }
                    if (ok && noGo != null) foreach (var g in noGo) if (g && g.enabled && g.bounds.Contains(new Vector3(q.x, g.bounds.center.y, q.z))) { ok = false; break; }
                    p = q; if (ok) break;
                }
                placed.Add(p);
                b.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                if (hen0) b.mother = hen0;
            }
            if (seed != 0) Random.state = keep;
        }

        /// <summary>重新收集禁入区并发给鸟（实地布置新增 / 停用禁入盒后调）。可反复调。</summary>
        public void Rebuild()
        {
            var all = AllNoGo();
            foreach (var b in FindObjectsOfType<BirdBrain>())
            {
                if (b.transform.IsChildOf(transform) || (area && b.area == area)) Apply(b, all);
                else if ((last != null && b.noGo == last) || Shares(b.noGo)) b.noGo = all;   // 只换禁入区，不动它自己的活动参数
            }
            last = all;
        }

        bool Shares(BoxCollider[] l)   // 鸟的禁入区里有本落位点的墙/门槛等（例如单独放的公鸡）
        {
            if (l == null || noGo == null) return false;
            foreach (var x in l) if (x && System.Array.IndexOf(noGo, x) >= 0) return true;
            return false;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.1f);
            if (brood) Gizmos.DrawWireSphere(brood.position, 0.55f);
            if (duck) Gizmos.DrawWireSphere(duck.position, 0.25f);
            if (paradePts != null) { Gizmos.color = new Color(0.2f, 0.8f, 1f); Vector3 a = brood ? brood.position : transform.position; foreach (var t in paradePts) if (t) { Gizmos.DrawLine(a, t.position); Gizmos.DrawWireSphere(t.position, 0.2f); a = t.position; } if (brood) Gizmos.DrawLine(a, brood.position); }
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.6f);
            if (noGo != null)
                foreach (var b in noGo)
                    if (b) { Gizmos.matrix = b.transform.localToWorldMatrix; Gizmos.DrawWireCube(b.center, b.size); }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
