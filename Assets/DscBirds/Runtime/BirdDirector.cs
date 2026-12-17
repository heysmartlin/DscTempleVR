// 导演接口：撒米 Scatter、动物插播 Interlude（给大模型出台词的等待时间打掩护）、全体安抚 CalmAll、叫声限流、
// 小鸡动作错开 HasRoom（任何一个动作同一时刻最多 MaxSameAmbient 只小鸡在做，逼着它们看起来各干各的；逃跑/警觉/护崽不受限）。
// 调试键（debugKeys 开时，编辑器和真机都有效）：F 往视线落点撒米，I 插播一段，B 打印每只鸟的状态。
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Birds
{
    public class BirdDirector : MonoBehaviour
    {
        public struct Food { public Vector3 pos; public float radius, until; public bool chicksOnly; }

        public bool debugKeys = true;
        [Tooltip("全场每秒最多几声鸡鸭叫")] public int maxVoicesPerSec = 3;

        static readonly List<Food> foods = new List<Food>();
        static readonly Queue<float> voiceTimes = new Queue<float>();
        static int voiceCap = 3;

        /// 小鸡的任何一个动作（Idle/Wander/Peck/.../Follow/Feed/Curious，逃跑/警觉/护崽不算）
        /// 同一时刻最多几只在做。
        public const int MaxSameAmbient = 5;   // 12-14 小鸡 24 只（原 3）
        /// 吃食（撒米 / 喂鸡游戏）名额大一些：一窝小鸡都会跑过来抢
        public const int MaxSameFeed = 26;   // 12-14 小鸡 24 只（原 16）

        void Awake() { voiceCap = maxVoicesPerSec; }
        void OnValidate() { voiceCap = maxVoicesPerSec; }

        /// 问一下：state 这个动作现在还有没有名额给小鸡占。实时数小鸡里有几只正处于这个状态，
        /// 不用额外登记/取消登记——15 只鸡 O(n) 扫一遍开销可以忽略，也不会有"状态卡死不释放"的bug。
        /// exclude：数的时候把这只鸡自己摘出去——它正占着这个位置、马上要让位重新选，不能把自己也算成"挤占"。
        public static bool HasRoom(BirdBrain.State state, BirdBrain exclude = null)
        {
            int n = 0;
            foreach (var b in BirdBrain.All)
                if (b && b != exclude && b.kind == BirdKind.Chick && b.Now == state) n++;
            return n < (state == BirdBrain.State.Feed ? MaxSameFeed : MaxSameAmbient);
        }

        /// 在 p 点撒一把米（半径 radius，持续 seconds 秒）。手势系统识别到"撒米"动作时调它。
        public static void Scatter(Vector3 p, float radius = 0.35f, float seconds = 10f, bool chicksOnly = false)
            => foods.Add(new Food { pos = p, radius = radius, until = Time.time + seconds, chicksOnly = chicksOnly });

        public static void ClearFood() => foods.Clear();

        public static bool NearestFood(Vector3 p, float maxDist, bool isChick, out Food f)
        {
            f = default; float best = maxDist; bool ok = false;
            for (int i = foods.Count - 1; i >= 0; i--)
            {
                if (Time.time > foods[i].until) { foods.RemoveAt(i); continue; }
                if (foods[i].chicksOnly && !isChick) continue;
                float d = BirdGuests.Flat(p, foods[i].pos);
                if (d < best) { best = d; f = foods[i]; ok = true; }
            }
            return ok;
        }

        public static bool VoiceToken()
        {
            float now = Time.time;
            while (voiceTimes.Count > 0 && now - voiceTimes.Peek() > 1f) voiceTimes.Dequeue();
            if (voiceTimes.Count >= voiceCap) return false;
            voiceTimes.Enqueue(now); return true;
        }

        /// 动物插播：挑一只在视野里、没在受惊的鸟表演一小段（母鸡刨地唤小鸡 / 鸭子嘎嘎 / 小鸡啄食），返回大约秒数；没有可用的返回 0。
        public static float Interlude()
        {
            var cam = Camera.main;
            BirdBrain best = null; float bestScore = -1f;
            foreach (var b in BirdBrain.All)
            {
                if (!b || !b.isActiveAndEnabled || !b.CanPerform) continue;
                float s = Random.value;
                if (b.kind == BirdKind.Hen && b.chicks.Count > 0) s += 1f;
                if (b.kind == BirdKind.Duck) s += 0.6f;
                if (cam)
                {
                    Vector3 v = cam.WorldToViewportPoint(b.transform.position);
                    if (v.z > 0f && v.x > 0.1f && v.x < 0.9f && v.y > 0.05f && v.y < 0.95f) s += 2f;
                }
                if (s > bestScore) { bestScore = s; best = b; }
            }
            return best ? best.Perform() : 0f;
        }

        public static void CalmAll() { foreach (var b in BirdBrain.All) if (b) b.Calm(); }

        void Update()
        {
            if (!debugKeys) return;
            if (Input.GetKeyDown(KeyCode.I)) Debug.Log("[DscBirds] 插播 " + Interlude().ToString("0.0") + " 秒");
            if (Input.GetKeyDown(KeyCode.F))
            {
                var cam = Camera.main;
                if (cam && BirdBrain.All.Count > 0)
                {
                    var ray = new Ray(cam.transform.position, cam.transform.forward);
                    var pl = new Plane(Vector3.up, BirdBrain.All[0].transform.position);
                    if (pl.Raycast(ray, out float t) && t < 10f) { Scatter(ray.GetPoint(t)); Debug.Log("[DscBirds] 撒米 " + ray.GetPoint(t)); }
                }
            }
            if (Input.GetKeyDown(KeyCode.B))
                foreach (var b in BirdBrain.All) if (b) Debug.Log("[DscBirds] " + b.name + " " + b.kind + " " + b.Now);
        }
    }
}
