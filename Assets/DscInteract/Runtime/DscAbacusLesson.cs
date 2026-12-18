// 算盘小游戏（12-17 从网页版「算盘小游戏_20261212」搬进 WD10 账房，用柜台上那把算盘）：五关对五课。
//   第一关 视觉加触觉：翻一张牌，在最右一档打出这个数。
//   第二关 加加看：只用 1–5 的牌，五张连加；对手也抽五张，比谁的和大。
//   第三关 加加我最大：1–9 三张连加，和计时的对手比谁先打出得数。
//   第四关 加的快：两位数加两位数（前三题是课上例题）。
//   第五关 五位加的快：五位数加五位数；第五题是"趣味打法"123456789 逢几加几三遍再加 9。
// 牌面是实物算牌，摆在算盘前面；题目、口诀、老师说、输赢都走系统提示框。客人用手柄射线指珠、按扳机拨珠（DscAbacus.guestFlick）。
// 口诀不预先给表：每打对一步才在提示里显示这一步的口诀。示范视频没有搬（课程视频授权未确认）。
// 12-16：少年世昌当老师和对手（DscAbacusTeacher 挂这些事件）：开关讲解、指点、输赢都由他念；第二、三关他在自己那把算盘上真打。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscAbacusLesson : MonoBehaviour
    {
        public DscAbacus abacus; public DscHint hint;
        [Tooltip("算牌摆放处：牌面朝 -Z（朝客人），X 往右排")] public Transform cardRoot;
        public Material cardMat;                    // 算牌图集：11 列（0–9、+）× 4 行（蓝红绿橙）
        public float cardW = 0.062f, cardH = 0.088f;
        public AudioClip rightClip, wrongClip;
        public int seed = 0;
        [Header("世昌当老师（DscAbacusTeacher 设）")]
        public string sayLabel = "老师说", rivalName = "对手";
        [Tooltip("每关的指点换成这几句（和配音同稿）；空 = 用 Levels 里的")] public string[][] sayOverride;
        [Tooltip("第三关对手的进度由外部给（世昌真打）：外部设 rival 0..1，打完调 RivalFinished()")] public bool externalRival;
        public event Action<int> onLevelStart;            // 关号
        public event Action<int, int> onQuestion;         // 关号, 题号
        public event Action<string> onStep;               // 客人打对一步：这一步的口诀（"，"连）
        public event Action<string> onResult;             // right / skip / win2 / lose2 / tie2 / win3 / lose3 / win5 / fun5
        public event Action<int> onLevelDone;             // 关号
        public event Action onStop;
        public List<int> rivalCards = new List<int>();    // 第二关对手的五张牌

        public class Level { public string name, goal; public string[] say; }
        public static readonly Level[] Levels =
        {
            new Level { name = "第一关 视觉加触觉", goal = "翻一张牌，立刻在最右一档打出这个数：数字对珠子",
                say = new[] { "上珠一颗当五，下珠一颗当一。", "底珠不离底，上珠不离顶：下珠要拨第五颗，就换成上面一个五；两个五就是十，往左进一。", "食指管上珠，拇指管下珠往上推。", "大人手势对就行。不说对错，也不纠正孩子的指法。", "清盘：上珠顶到天，底珠抓到底。" } },
            new Level { name = "第二关 加加看", goal = "只用 1 到 5 的牌。五张一张一张加上去；对手也抽五张，谁的和大谁赢这十张牌",
                say = new[] { "加，就是多拨几颗珠子。要慢，不要快。", "加错了，牌归加对的人，所以打完互相核一下。", "二下五去三：要加二，下面已经有三颗，就下一个五、去掉三。", "口诀不用背。看着手怎么凑五、怎么凑十，口诀自己就懂了。", "五是从上面往下来的，说\"五下五\"。六七八九说\"六上下\"。" } },
            new Level { name = "第三关 加加我最大", goal = "1 到 9 都用上。亮出三张牌，和对手同时开打，先打出得数的赢这三张",
                say = new[] { "拨对了也算赢；算盘上没打出来，光口算不算赢。", "算盘的加法就是凑五和凑十。", "凡是带\"进\"字的口诀，一定是离了天或者离了地。", "口诀是指挥手的操作指令：遇到哪个，说哪个。", "比赛不讲对错，只记输赢。想赢，就愿意学。" } },
            new Level { name = "第四关 加的快", goal = "两张牌摆成一个两位数。先见数打数，再把加号后面的两位数加上去",
                say = new[] { "数的位置对应档的位置：十位上的数，在十位那一档上加。", "见这个数在这儿打，见那个数在那儿打。打完清零再来。", "先看动作、听口诀，不看整面的口诀表。", "五是从上往下走，应该说\"五下五\"。" } },
            new Level { name = "第五关 五位加的快", goal = "五张牌摆成五位数，先正确打出来；再翻五张，一档一档加上去",
                say = new[] { "说出得数，算盘上也是这个数，才赢这十张牌。", "见几打几，逢几加几，这就覆盖了全部加法口诀。", "五位数笔算要一列一列写，算盘上是见一个数加一个数。", "减法用加法验算：398 减 219 得 179，就打 219 加 179。", "压轴\"趣味打法\"：打出 123456789，逢几加几连加三遍，最后加一个 9。" } },
        };
        static readonly long[][] EX4 = { new long[] { 42, 31 }, new long[] { 31, 84 }, new long[] { 92, 22 } };
        static readonly long[][] EX5 = { new long[] { 84245, 83257 }, new long[] { 83139, 51196 }, new long[] { 58621, 72145 } };
        public const int PerLevel = 5;

        // ---- 状态（公开给测试看）
        public bool running; public int lv, q, step; public List<long> targets = new List<long>(); public List<string> asks = new List<string>();
        public string msg = "", kj = ""; public int win, lose; public bool levelDone;
        public long rivalSum; public float rival, rivalT; float qT, holdT = -1f; long lastSeen = -1;
        System.Random rng;

        public void Begin(int level)
        {
            if (rng == null) rng = seed != 0 ? new System.Random(seed) : new System.Random();
            running = true; lv = Mathf.Clamp(level, 0, Levels.Length - 1); q = 0; win = 0; lose = 0; levelDone = false;
            abacus.guestFlick = true; abacus.requireWindow = true;
            if (hint) { hint.onConfirm.RemoveListener(OnHint); hint.onConfirm.AddListener(OnHint); }
            NewQuestion(); onLevelStart?.Invoke(lv);
        }
        public void Stop()
        {
            running = false; holdT = -1f; ClearCards();
            if (abacus) abacus.guestFlick = false;
            if (hint) hint.onConfirm.RemoveListener(OnHint);
            onStop?.Invoke();
        }
        int R(int a, int b) => a + rng.Next(b - a + 1);
        static List<long> Cum(IList<int> c) { var r = new List<long>(); long s = 0; foreach (var x in c) { s += x; r.Add(s); } return r; }

        void NewQuestion()
        {
            abacus.Clear(); step = 0; kj = ""; msg = ""; holdT = -1f; lastSeen = 0; qT = 0f; rival = 0f;
            targets.Clear(); asks.Clear();
            if (lv == 0) { int n = R(1, 9); targets.Add(n); asks.Add("打出 " + n); ShowCards(new[] { new[] { n.ToString() } }); }
            else if (lv == 1)
            {
                var c = Enumerable.Range(0, 5).Select(_ => R(1, 5)).ToList(); targets = Cum(c);
                asks = c.Select((x, i) => (i > 0 ? "加 " : "打出 ") + x).ToList(); ShowCards(new[] { c.Select(x => x.ToString()).ToArray() });
                rivalCards = Enumerable.Range(0, 5).Select(_ => R(1, 5)).ToList(); rivalSum = rivalCards.Sum();
            }
            else if (lv == 2)
            {
                var c = new List<int> { R(1, 9), R(1, 9), R(1, 9) }; targets = Cum(c);
                asks = c.Select((x, i) => (i > 0 ? "加 " : "打出 ") + x).ToList(); ShowCards(new[] { c.Select(x => x.ToString()).ToArray() });
                rivalT = 14f + (float)rng.NextDouble() * 6f;
            }
            else if (lv == 4 && q == PerLevel - 1)
            {
                targets = new List<long> { 123456789, 246913578, 493827156, 987654312, 987654321 };
                asks = new List<string> { "打出 123456789", "逢几加几（第一遍）", "逢几加几（第二遍）", "逢几加几（第三遍）", "再在个位加一个 9" };
                ShowCards(new[] { "123456789".Select(ch => ch.ToString()).ToArray() });
            }
            else
            {
                int n = lv == 3 ? 2 : 5; long lo = (long)Math.Pow(10, n - 1);
                var ex = lv == 3 ? (q < EX4.Length ? EX4[q] : null) : (q < EX5.Length ? EX5[q] : null);
                long a = ex != null ? ex[0] : lo + (long)(rng.NextDouble() * (lo * 9 - 1)), b = ex != null ? ex[1] : lo + (long)(rng.NextDouble() * (lo * 9 - 1));
                if (lv == 4) { a = NoZero(a); b = NoZero(b); }   // 第五课去掉了 10 的牌，牌面没有 0
                targets.Add(a); targets.Add(a + b); asks.Add("打出 " + a); asks.Add("加上 " + b);
                ShowCards(new[] { a.ToString().Select(ch => ch.ToString()).ToArray(), new[] { "+" }.Concat(b.ToString().Select(ch => ch.ToString())).ToArray() });
            }
            Refresh(); if (q > 0) onQuestion?.Invoke(lv, q);
        }
        long NoZero(long v) { var s = v.ToString().Select(ch => ch == '0' ? (char)('0' + R(1, 9)) : ch).ToArray(); return long.Parse(new string(s)); }

        void Next()
        {
            q++;
            if (q >= PerLevel)
            {
                levelDone = true; ClearCards(); Play(rightClip, 0.8f);
                msg = lv < Levels.Length - 1 ? "这一关打完了！指这条提示进下一关。" : "五关都打完了！指这条提示从头再来。";
                Refresh(); onLevelDone?.Invoke(lv); return;
            }
            NewQuestion();
        }
        void OnHint()
        {
            if (!running) return;
            if (levelDone) { Begin(lv < Levels.Length - 1 ? lv + 1 : 0); return; }
            if (holdT < 0f) { msg = "跳过这题"; onResult?.Invoke("skip"); Next(); }
        }

        void OnChange(long v)
        {
            if (levelDone || holdT >= 0f) return;
            long tgt = targets[step];
            if (v != tgt) { Refresh(); return; }
            Play(rightClip, 0.6f);
            if (step > 0) { kj = DscKoujue.Seq(targets[step - 1], tgt - targets[step - 1]); onStep?.Invoke(kj); }
            if (step == targets.Count - 1)
            {
                msg = "对了！得数 " + v; float hold = 1.8f; string res = "right";
                if (lv == 1) { hold = 3.2f; if (v > rivalSum) { win += 10; res = "win2"; msg = "我 " + v + "，" + rivalName + " " + rivalSum + "：我大，赢这十张牌"; } else if (v < rivalSum) { lose += 10; res = "lose2"; msg = "我 " + v + "，" + rivalName + " " + rivalSum + "：" + rivalName + "大，十张牌归" + rivalName; } else { res = "tie2"; msg = "我 " + v + "，" + rivalName + " " + rivalSum + "：一样大，各拿回自己的牌"; } }
                if (lv == 2) { win += 3; res = "win3"; msg = "先打出 " + v + "，赢这三张牌"; }
                if (lv == 4) { win += 10; hold = 3.2f; res = targets.Count > 2 ? "fun5" : "win5"; msg = targets.Count > 2 ? "987654321，趣味打法打成了！" : "得数 " + v + "，说对了，赢这十张牌"; }
                holdT = hold; onResult?.Invoke(res);
            }
            else { step++; msg = "好，接着" + asks[step]; }
            Refresh();
        }

        void Update() { Tick(Time.deltaTime); }
        public void Tick(float dt)
        {
            if (!running) return;
            if (holdT >= 0f) { holdT -= dt; if (holdT < 0f) Next(); return; }
            if (levelDone) return;
            qT += dt;
            if (lv == 2 && !externalRival)
            {
                rival = qT / rivalT;
                if (rival >= 1f) { RivalFinished(); return; }
            }
            long v = abacus.TargetNumber();
            if (v != lastSeen) { lastSeen = v; OnChange(v); }
        }

        /// <summary>第三关对手先打出得数。</summary>
        public void RivalFinished()
        {
            if (!running || lv != 2 || levelDone || holdT >= 0f) return;
            rival = 1f; lose += 3; msg = rivalName + "先打出 " + targets[targets.Count - 1] + "，这三张牌归" + rivalName; Play(wrongClip, 0.6f); holdT = 2.4f; Refresh();
            onResult?.Invoke("lose3");
        }
        /// <summary>第三关对手现在要打的数（三张牌的累加）。</summary>
        public long FinalTarget => targets.Count > 0 ? targets[targets.Count - 1] : 0;

        public void Refresh()
        {
            if (!hint) return;
            var L = Levels[lv]; var sb = new System.Text.StringBuilder(L.name + "\n");
            if (levelDone) { sb.Append(msg).Append('\n'); if (lv != 0) sb.Append("白纸记输赢：我赢 " + win + " 张，" + rivalName + " " + lose + " 张"); if (hint) hint.Set(sb.ToString().TrimEnd()); return; }
            if (q == 0 && step == 0 && string.IsNullOrEmpty(msg)) sb.Append(L.goal).Append('\n');
            sb.Append("第 " + (q + 1) + "/" + PerLevel + " 题：" + asks[step] + "\n");
            sb.Append("算盘上：" + abacus.TargetNumber() + "\n");
            if (!string.IsNullOrEmpty(kj)) sb.Append("口诀：" + (kj.Length > 40 ? kj.Substring(0, 39) + "…" : kj) + "\n");
            if (!string.IsNullOrEmpty(msg)) sb.Append(msg + "\n");
            else { var say = sayOverride != null && lv < sayOverride.Length && sayOverride[lv] != null && sayOverride[lv].Length > 0 ? sayOverride[lv] : L.say; sb.Append(sayLabel + "：" + say[q % say.Length] + "\n"); }
            if (lv == 2) sb.Append(rivalName + "：" + new string('■', Mathf.Clamp(Mathf.FloorToInt(rival * 10f), 0, 10)) + new string('□', 10 - Mathf.Clamp(Mathf.FloorToInt(rival * 10f), 0, 10)) + "\n");
            if (lv == 1 || lv == 2 || lv == 4) sb.Append("我赢 " + win + " 张：" + rivalName + " " + lose + " 张");
            if (hint) hint.Set(sb.ToString().TrimEnd());
        }

        // ---------------- 算牌 ----------------
        readonly List<GameObject> cards = new List<GameObject>();
        public int CardCount => cards.Count;
        void ClearCards() { foreach (var c in cards) if (c) { if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); } cards.Clear(); }
        void ShowCards(string[][] rows)
        {
            ClearCards(); if (!cardRoot || !cardMat) return;
            for (int ri = 0; ri < rows.Length; ri++)
            {
                var row = rows[ri];
                for (int i = 0; i < row.Length; i++)
                {
                    int col = row[i] == "+" ? 10 : row[i][0] - '0', color = (ri + i) % 4;
                    var g = new GameObject("算牌_" + row[i]); g.transform.SetParent(cardRoot, false);
                    g.transform.localPosition = new Vector3((i - (row.Length - 1) / 2f) * (cardW + 0.006f), (rows.Length - 1 - ri) * (cardH + 0.006f), 0f);
                    g.AddComponent<MeshFilter>().sharedMesh = CardMesh(col, color);
                    var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = cardMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    cards.Add(g);
                }
            }
        }
        static readonly Dictionary<int, Mesh> meshCache = new Dictionary<int, Mesh>();
        Mesh CardMesh(int col, int row)
        {
            int key = row * 16 + col; if (meshCache.TryGetValue(key, out var m) && m) return m;
            float u0 = col / 11f, u1 = (col + 1) / 11f, v1 = 1f - row / 4f, v0 = 1f - (row + 1) / 4f, hw = cardW / 2f;
            m = new Mesh { name = "算牌" };
            m.vertices = new[] { new Vector3(-hw, 0, 0), new Vector3(hw, 0, 0), new Vector3(hw, cardH, 0), new Vector3(-hw, cardH, 0) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 }; m.RecalculateNormals(); m.RecalculateBounds();
            meshCache[key] = m; return m;
        }
        void Play(AudioClip c, float v) { if (c && hint) hint.Play(c, v); }
    }
}
