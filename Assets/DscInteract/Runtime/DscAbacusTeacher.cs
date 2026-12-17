// 少年世昌教客人打算盘（12-16）：世昌站在客人左手边、自己面前一把算盘，跟着算盘小游戏五关走。
//   盘点完：念 SPY001「先生，茶包数齐了……我教您，五盘就会。」
//   每关开局：念这一关的讲解（配音稿「开局讲解」两句），同时在自己的算盘上示范（DscAbacusFinger 按口诀拨、念口诀），
//             示范完清盘，客人才能动珠子。第一关最后补一句 SPY002「来，手指着珠子，扣一下，就拨一颗。」
//   每题开头：轮流念这一关的指点（提示框里「世昌说」那一句就是这句）。
//   客人打对一步：念这一步的口诀（SPY048–073）。输赢、过关、五关打完：念对应那句（SPY036–047）。
//   第二关：世昌也抽五张牌，在自己的算盘上一张张加（不出声）。第三关：世昌和客人同时打这三张牌，谁先打出得数谁赢。
//   头：说话时看客人，拨珠时看自己的算盘。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsc.Interact
{
    [DefaultExecutionOrder(100)]
    public class DscAbacusTeacher : MonoBehaviour
    {
        public DscAbacusLesson lesson;
        public DscTeaStocktake stocktake;
        [Tooltip("世昌身上的拨珠组件（abacus = 世昌自己那把）")] public DscAbacusFinger finger;
        public AudioSource voice;
        [Serializable] public class Line { public string no, text; public AudioClip clip; }
        [Tooltip("SPY001–047：世昌教算盘的台词")] public List<Line> lines = new List<Line>();
        public Transform head, neck;
        [Tooltip("看谁：空 = Camera.main（客人）")] public Transform guest;
        [Tooltip("第三关世昌打完三张牌用多少秒（越大越好赢）")] public Vector2 raceSeconds = new Vector2(12f, 18f);
        public float lineGap = 0.25f;

        // 离线测试用：每句话开始的时刻、文件名
        public event Action<string, AudioClip, float> onSpeak;
        public float clock;

        class Say { public string no; public AudioClip clip; public string text; public bool low; }
        readonly List<Say> queue = new List<Say>();
        float talkT;                      // 正在念的这句还剩几秒
        bool speaking => talkT > 0f;
        enum Mode { Idle, Demo, Race, Play }
        Mode mode; int demoStage; bool introDone; int lastLv = -1; bool greeted;
        float raceDelay; readonly List<long> raceAdds = new List<long>(); long raceGoal;
        System.Random rng = new System.Random();
        Quaternion headPrev; bool headInit;

        static readonly Dictionary<int, string[]> Intro = new Dictionary<int, string[]>
        {
            { 0, new[] { "SPY003", "SPY004" } }, { 1, new[] { "SPY010", "SPY011" } }, { 2, new[] { "SPY017", "SPY018" } },
            { 3, new[] { "SPY024", "SPY025" } }, { 4, new[] { "SPY030", "SPY031" } },
        };
        static readonly Dictionary<int, string[]> Tips = new Dictionary<int, string[]>
        {
            { 0, new[] { "SPY005", "SPY006", "SPY007", "SPY008", "SPY009" } }, { 1, new[] { "SPY012", "SPY013", "SPY014", "SPY015", "SPY016" } },
            { 2, new[] { "SPY019", "SPY020", "SPY021", "SPY022", "SPY023" } }, { 3, new[] { "SPY026", "SPY027", "SPY028", "SPY029" } },
            { 4, new[] { "SPY032", "SPY033", "SPY034", "SPY035" } },
        };
        static readonly Dictionary<string, string> Result = new Dictionary<string, string>
        {
            { "right", "SPY036" }, { "skip", "SPY038" }, { "win2", "SPY039" }, { "lose2", "SPY040" }, { "tie2", "SPY041" },
            { "win3", "SPY042" }, { "lose3", "SPY043" }, { "win5", "SPY044" }, { "fun5", "SPY045" },
        };

        Line L(string no) => lines.FirstOrDefault(x => x.no == no);
        void Start() { Hook(); }
        bool hooked;
        public void Hook()
        {
            if (hooked || !lesson) return; hooked = true;
            lesson.sayLabel = "世昌说"; lesson.rivalName = "世昌"; lesson.externalRival = true;
            lesson.sayOverride = Enumerable.Range(0, 5).Select(lv => Tips[lv].Select(n => L(n)?.text ?? "").ToArray()).ToArray();
            lesson.onLevelStart += OnLevelStart; lesson.onQuestion += OnQuestion; lesson.onStep += OnStep;
            lesson.onResult += OnResult; lesson.onLevelDone += OnLevelDone; lesson.onStop += OnStop;
            if (stocktake) stocktake.onDone.AddListener(Greet);
            if (finger) { finger.holdWhenIdle = true; finger.Init(); }
        }

        /// <summary>盘点完那句（运行时由盘点的 onDone 调）。</summary>
        public void Greet() { if (!greeted) { greeted = true; Enqueue("SPY001"); } }

        void Enqueue(string no, bool low = false)
        {
            var l = L(no); if (l == null) return;
            queue.Add(new Say { no = no, clip = l.clip, text = l.text, low = low });
        }
        void EnqueueKj(string kj)
        {
            if (!finger) return;
            foreach (var k in kj.Split('，'))
            {
                var c = finger.kjClips.FirstOrDefault(x => x.text == k);
                if (c != null) queue.Add(new Say { no = "口诀", clip = c.clip, text = k, low = true });
            }
        }
        void Interrupt() { queue.RemoveAll(x => x.low); }

        // ---------------- 小游戏事件 ----------------
        void OnLevelStart(int lv)
        {
            Interrupt(); finger?.Stop(); lastLv = lv;
            introDone = false; demoStage = 0; mode = Mode.Demo;
            lesson.abacus.guestFlick = false;                    // 先听讲、看示范
            foreach (var n in Intro[lv]) Enqueue(n);
            if (lv == 0) Enqueue("SPY002");
        }
        void OnQuestion(int lv, int q)
        {
            var tips = Tips[lv]; Enqueue(tips[q % tips.Length], true);
            StartOwnPlay(lv);
        }
        void OnStep(string kj) { Interrupt(); EnqueueKj(kj); }
        void OnResult(string r)
        {
            if (lesson.lv == 0 || lesson.lv == 3) { if (r == "right") { Interrupt(); Enqueue(rng.Next(2) == 0 ? "SPY036" : "SPY037"); } else if (Result.TryGetValue(r, out var n0)) { Interrupt(); Enqueue(n0); } return; }
            if (Result.TryGetValue(r, out var n)) { Interrupt(); Enqueue(n); }
            if (r == "win3" && finger) { finger.Stop(); mode = Mode.Idle; }   // 客人先打出来：世昌停手
        }
        void OnLevelDone(int lv) { Interrupt(); Enqueue(lv < DscAbacusLesson.Levels.Length - 1 ? "SPY046" : "SPY047"); finger?.Stop(); }
        void OnStop() { queue.Clear(); talkT = 0f; if (voice) voice.Stop(); finger?.Stop(); mode = Mode.Idle; }

        // 世昌自己的那把：示范 / 比赛
        void Demo(int lv)
        {
            if (!finger) return;
            finger.speak = true; if (finger.abacus.TargetNumber() != 0) finger.PlayClear();
            switch (lv)
            {
                case 0: finger.PlaySet(7); break;                                 // 看见几就拨几：七 = 上珠一颗五 + 下珠两颗
                case 1: finger.PlayAdd(3); finger.PlayAdd(2); finger.PlayAdd(4); break;   // 三上三、二下五去三、四上四……
                case 2: finger.PlayAdd(6); finger.PlayAdd(8); break;              // 六上下、八去二进一
                case 3: finger.speak = false; finger.PlaySet(42); break;           // 先见数打数，再念着口诀加 31
                default: finger.speak = false; finger.PlaySet(12345); break;
            }
        }
        void DemoAdd(int lv)
        {
            if (!finger) return;
            finger.speak = true;
            if (lv == 3) finger.PlayAdd(31); else if (lv == 4) finger.PlayAdd(54321);
        }
        void StartOwnPlay(int lv)
        {
            if (!finger) return;
            raceAdds.Clear(); finger.Stop(); finger.speak = false; if (finger.abacus.TargetNumber() != 0) finger.PlayClear();
            if (lv == 1) { foreach (var c in lesson.rivalCards) raceAdds.Add(c); mode = Mode.Play; raceDelay = 2.5f; }
            else if (lv == 2)
            {
                long prev = 0; foreach (var t in lesson.targets) { raceAdds.Add(t - prev); prev = t; }
                raceGoal = lesson.FinalTarget; mode = Mode.Race;
                float total = Mathf.Lerp(raceSeconds.x, raceSeconds.y, (float)rng.NextDouble());
                raceDelay = total / Mathf.Max(1, raceAdds.Count) - 1.2f;
            }
            else mode = Mode.Idle;
        }

        void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }
        public void Tick(float dt)
        {
            clock += dt;
            // 念台词
            if (talkT > 0f) talkT -= dt;
            if (talkT <= 0f && queue.Count > 0 && !(finger && finger.Busy && finger.speak))
            {
                var s = queue[0]; queue.RemoveAt(0);
                if (s.clip && voice && Application.isPlaying) voice.PlayOneShot(s.clip);
                talkT = (s.clip ? s.clip.length : 1.5f) + lineGap;
                onSpeak?.Invoke(s.no == "口诀" ? s.text : s.no, s.clip, clock);
            }
            if (!lesson || !lesson.running) return;
            // 开局：讲第一句时开始示范；讲完、示范完、清盘 → 客人开打
            if (mode == Mode.Demo)
            {
                bool introLeft = queue.Any(x => !x.low);
                if (demoStage == 0 && (lastLv == 0 ? speaking : !introLeft && !speaking)) { Demo(lastLv); demoStage = 1; }
                else if (demoStage == 1 && finger && !finger.Busy && (lastLv == 3 || lastLv == 4)) { DemoAdd(lastLv); demoStage = 2; }
                else if (demoStage >= 1 && (!finger || !finger.Busy) && !introLeft && !speaking)
                {
                    if (finger && finger.abacus.TargetNumber() != 0) { finger.speak = false; finger.PlayClear(); }
                    else { demoStage = 9; lesson.abacus.guestFlick = true; StartOwnPlay(lastLv); }
                }
            }
            // 第二关：慢慢把自己的五张牌加完；第三关：按节奏一张张加，打完就赢
            if ((mode == Mode.Play || mode == Mode.Race) && finger && !finger.Busy && lesson.abacus.guestFlick)
            {
                raceDelay -= dt;
                if (raceDelay <= 0f)
                {
                    if (raceAdds.Count > 0)
                    {
                        finger.PlayAdd(raceAdds[0]); raceAdds.RemoveAt(0);
                        raceDelay = mode == Mode.Race ? Mathf.Max(0.3f, (raceSeconds.x + raceSeconds.y) * 0.5f / 3f - 1.2f) : 1.6f;
                    }
                    else if (mode == Mode.Race && finger.abacus.TargetNumber() == raceGoal) { mode = Mode.Idle; lesson.RivalFinished(); }
                    else if (mode == Mode.Play) mode = Mode.Idle;
                }
                if (mode == Mode.Race) lesson.rival = Mathf.Clamp01((float)finger.abacus.TargetNumber() / Mathf.Max(1, raceGoal));
            }
        }

        // 头：说话看客人，拨珠看自己的算盘（脖子 35%、头 65%，最多转 55°）
        Vector3 faceLocal; bool faceInit;
        void LateUpdate() { if (Application.isPlaying) Look(Time.deltaTime); }
        public void Look(float dt)
        {
            if (!head || !finger || !finger.character) return;
            if (!faceInit) { faceLocal = Quaternion.Inverse(head.rotation) * finger.character.forward; faceInit = true; }   // 首帧（站直）时头的脸朝向
            var g = guest ? guest : (Camera.main ? Camera.main.transform : null);
            bool atGuest = speaking && !finger.Busy && g;
            Vector3 tgt = atGuest ? g.position : finger.abacus.transform.position;
            var face = head.rotation * faceLocal;
            var delta = Quaternion.FromToRotation(face, (tgt - head.position).normalized);
            delta.ToAngleAxis(out var ang, out var ax); if (ang > 180f) ang -= 360f;
            var target = float.IsNaN(ax.x) ? Quaternion.identity : Quaternion.AngleAxis(Mathf.Clamp(ang, -55f, 55f), ax);
            if (!headInit) { headPrev = target; headInit = true; }
            headPrev = Quaternion.Slerp(headPrev, target, Mathf.Clamp01(dt * 5f));
            if (neck) neck.rotation = Quaternion.Slerp(Quaternion.identity, headPrev, 0.35f) * neck.rotation;
            head.rotation = Quaternion.Slerp(Quaternion.identity, headPrev, neck ? 0.65f : 1f) * head.rotation;
        }
    }
}
