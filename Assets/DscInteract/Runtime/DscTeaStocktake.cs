// 茶庄账房（WD10）茶包盘点（12-17 重做，对齐剧本 ①-4「一包也少不得」，用户 12-15 定稿：少两包）：
//   账上五摞，一摞三包，十五包。开局时柜台上只有十三包：
//     一包在根叔怀里（①-2 在天井就攥着没放下），一包被妹妹从边上那摞抱走、搂在怀里。
//   客人指一摞 → 掌柜（少年）一包一包点 → 阿忠在柜台算盘上把这摞的数加上去（珠子一档一档走，提示里念口诀）。
//   五摞点完：算盘上十三、账上十五 → 阿忠「少了两包！我真数过的，没漏！」世昌「没少，你没数错」
//   → 客人指出矮了一截的摞：根叔那摞 = 根叔掏出那包放回摞顶；妹妹那摞 = 世昌从妹妹怀里接回那包；每回一包算盘加一 → 十四、十五，齐了。
//   之后指算盘 = 开始「算盘小游戏」（五关，DscAbacusLesson）；指提示框 = 再盘一次。
//   场景里还没有根叔、妹妹的人物：两包先放在 genshuSpot（等候长凳）/ hideSpot（高脚凳）上，人物落位后把这两个点改成人物手上的挂点即可。
// 不用秤（12-17 用户要求删掉秤砣互动），也不用木牌（提示都走系统提示框 DscHint）。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscTeaStocktake : MonoBehaviour
    {
        public List<DscTeaPack> stacks = new List<DscTeaPack>();
        public DscAbacus abacus; public DscHint hint; public DscAbacusLesson lesson;
        [Tooltip("妹妹搂着的那一包放在哪（放在它顶面上；以后可换成妹妹手上的挂点）")] public Transform hideSpot;
        [Tooltip("根叔攥着的那一包放在哪（放在它顶面上；以后可换成根叔手上的挂点）")] public Transform genshuSpot;
        public int ledgerTotal = 15;
        public int seed = 0;
        public AudioClip rightClip, wrongClip, dropClip;
        public UnityEvent onDone = new UnityEvent();

        public enum State { Idle, Counting, Tallying, Short, Returning, Done, Lesson }
        public State state = State.Idle;
        [Serializable] public class Miss { public string who; public DscTeaPack stack; public Transform pack; public Transform spot; public bool back; }
        public List<Miss> misses = new List<Miss>();
        public Miss flying;
        public int MissingLeft => misses.Count(m => !m.back);
        public long tally;
        System.Random rng; float flyT = -1f; Vector3 flyFrom; Quaternion flyFromRot; DscTeaPack pending; string lastKj = "";
        const float FlyDur = 1.4f;

        void Awake() { Hook(); }
        void Start() { if (misses.Count == 0) NewRound(); }
        public void Hook()
        {
            if (rng == null) rng = seed != 0 ? new System.Random(seed) : new System.Random();
            foreach (var s in stacks) { s.requireWindow = false; s.onPicked = OnStack; s.onTick = OnTick; s.onDone = OnStackDone; }
            if (hint) { hint.requireWindow = false; hint.onConfirm.RemoveListener(OnHint); hint.onConfirm.AddListener(OnHint); }
            if (abacus) { abacus.onConfirm.RemoveListener(OnAbacus); abacus.onConfirm.AddListener(OnAbacus); abacus.onIdle.RemoveListener(OnAbacusIdle); abacus.onIdle.AddListener(OnAbacusIdle); }
        }

        /// <summary>开一局：各摞复位、算盘清零；根叔那包、妹妹那包各从一摞上拿走（妹妹拿的是边上那摞）。</summary>
        public void NewRound()
        {
            if (rng == null) rng = seed != 0 ? new System.Random(seed) : new System.Random();
            if (lesson) lesson.Stop();
            foreach (var m in misses) if (!m.back && m.pack && m.stack) m.stack.PutBack(m.pack);
            misses.Clear(); flying = null; flyT = -1f; pending = null; tally = 0; lastKj = "";
            foreach (var s in stacks) s.ResetCount();
            if (abacus) { abacus.Clear(); abacus.guestFlick = false; abacus.requireWindow = true; }
            // 剧本：妹妹从"边上那摞"抱走一包 → 两头两摞里挑一摞；根叔那包是别的摞的
            var edge = (stacks.Count > 1 ? new List<DscTeaPack> { stacks[0], stacks[stacks.Count - 1] } : stacks.ToList()).Where(s => s.Present > 1).ToList();
            var mm = edge.Count > 0 ? edge[rng.Next(edge.Count)] : null;
            var rest = stacks.Where(s => s != mm && s.Present > 1).ToList();
            var gs = rest.Count > 0 ? rest[rng.Next(rest.Count)] : null;
            if (gs) misses.Add(Take("根叔", gs, genshuSpot));
            if (mm) misses.Add(Take("妹妹", mm, hideSpot));
            state = State.Idle;
            Say("茶包盘点\n账上五摞，一摞三包，共十五包。\n指一摞茶包：掌柜一包一包点，阿忠在算盘上记数。");
        }
        Miss Take(string who, DscTeaPack s, Transform spot)
        {
            var p = s.TakeTop();
            if (spot)
            {
                var top = TopOf(spot);
                p.SetParent(spot, true);
                var b = Bnd(p);
                p.position += new Vector3(top.x - b.center.x, top.y + 0.002f - b.min.y, top.z - b.center.z);
            }
            else p.gameObject.SetActive(false);
            return new Miss { who = who, stack = s, pack = p, spot = spot };
        }

        public int Counted => stacks.Count(s => s.counted >= 0 && !s.Counting);
        void OnStack(DscTeaPack s)
        {
            switch (state)
            {
                case State.Short:
                    var m = misses.FirstOrDefault(x => !x.back && x.stack == s);
                    if (m != null)
                    {
                        state = State.Returning; flying = m; flyT = 0f;
                        if (!m.pack.gameObject.activeSelf) { m.pack.gameObject.SetActive(true); m.pack.position = s.transform.position + Vector3.up * 0.6f; }
                        flyFrom = m.pack.position; flyFromRot = m.pack.rotation;
                        m.pack.SetParent(s.transform, true);
                        Say(m.who == "根叔"
                            ? "一包在根叔怀里\n世昌：刚才在天井就攥着没放下。\n根叔掏出那包，放回" + s.teaName + "摞顶。"
                            : "一包在囡囡怀里\n世昌蹲下，从妹妹怀里接回那包，\n放回" + s.teaName + "。");
                    }
                    else if (misses.Any(x => x.stack == s)) { Play(wrongClip, 0.7f); Say("这摞补齐了\n" + s.teaName + "已经三包。还有一摞矮了一截，再找找。"); }
                    else { Play(wrongClip, 0.7f); Say("这摞是齐的\n" + s.teaName + "三包，不矮。再看看哪一摞矮了一截？"); }
                    return;
                case State.Idle: case State.Counting:
                    if (stacks.Any(x => x.Counting) || pending) return;
                    if (s.counted >= 0) { Say("这摞点过了\n" + s.teaName + "：" + s.counted + " 包。再指别的摞。"); return; }
                    s.StartCount(); state = State.Counting;
                    Say("在点：" + s.teaName + "\n一包一包点……");
                    return;
            }
        }
        void OnTick(DscTeaPack s) { if (state == State.Counting) Say("在点：" + s.teaName + "\n第 " + s.counted + " 包……"); }
        void OnStackDone(DscTeaPack s)
        {
            long before = tally; tally += s.counted; lastKj = DscKoujue.Seq(before, s.counted);
            pending = s; state = State.Tallying;
            if (abacus) abacus.AnimateAdd(s.counted); else OnAbacusIdle();
            Say(s.teaName + "：点得 " + s.counted + " 包\n阿忠拨算盘：" + lastKj + "……");
        }
        void OnAbacusIdle()
        {
            if (state == State.Tallying && pending)
            {
                var s = pending; pending = null;
                int left = stacks.Count - Counted;
                if (left > 0)
                {
                    state = State.Counting;
                    Say(s.teaName + "：点得 " + s.counted + " 包\n阿忠拨算盘：" + lastKj + "。盘上 " + tally + " 包。\n还有 " + left + " 摞没点，指下一摞。");
                }
                else if (tally < ledgerTotal)
                {
                    state = State.Short; Play(wrongClip, 0.6f);
                    Say("少了两包？\n五摞点完：算盘上 " + tally + " 包，账上 " + ledgerTotal + " 包。\n阿忠：少爷，少了两包！我真数过的，没漏！\n世昌：没少，你没数错。——哪两摞矮了一截？指出来。");
                }
                else Finish();
            }
            else if (state == State.Returning && flyT < 0f)
            {
                if (MissingLeft > 0) { state = State.Short; Say("盘上 " + tally + " 包\n阿忠拨算盘：" + lastKj + "。还差 " + MissingLeft + " 包。\n还有一摞矮了一截，指出来。"); }
                else Finish();
            }
        }
        void Finish()
        {
            state = State.Done; Play(rightClip, 0.8f);
            if (abacus) abacus.requireWindow = false;   // 现在可以指算盘开小游戏
            Say("齐了，一包不少\n阿忠：十四、十五！齐了！盘上 " + tally + " 包，账实相符。\n指算盘：玩算盘小游戏（五关）\n指这条提示：再盘一次");
            onDone.Invoke();
        }
        void OnHint() { if (state == State.Done) NewRound(); }
        void OnAbacus()
        {
            if (state != State.Done || !lesson) return;
            state = State.Lesson; abacus.requireWindow = true; lesson.Begin(0);
        }

        void Update() { Tick(Time.deltaTime); }
        [Tooltip("玩算盘小游戏时客人走开（提示框收起）多少秒后，回到盘点开局")] public float lessonIdleReset = 30f;
        float awayT;
        public void Tick(float dt)
        {
            if (state == State.Lesson && hint)
            {
                awayT = (hint && hint.Shown) ? 0f : awayT + dt;
                if (awayT > lessonIdleReset) { awayT = 0f; NewRound(); }
                return;
            }
            if (flyT < 0f || flying == null) return;
            var fm = flying;
            flyT += dt; float k = Mathf.Clamp01(flyT / FlyDur); float e = k * k * (3f - 2f * k);
            fm.stack.HomeWorld(fm.pack, out var to, out var toRot);
            fm.pack.position = Vector3.Lerp(flyFrom, to, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.3f;
            fm.pack.rotation = Quaternion.Slerp(flyFromRot, toRot, e);
            if (k >= 1f)
            {
                fm.stack.PutBack(fm.pack); fm.back = true; flying = null; flyT = -1f;
                fm.stack.counted = fm.stack.Present; Play(dropClip, 0.7f);
                long before = tally; tally += 1; lastKj = DscKoujue.Seq(before, 1);
                if (abacus) abacus.AnimateAdd(1); else OnAbacusIdle();
                Say((MissingLeft > 0 ? "十四……" : "十四、十五……") + "\n阿忠拨算盘：" + lastKj);
            }
        }

        void Say(string s) { if (hint) hint.Set(s); }
        void Play(AudioClip c, float v) { if (c && hint) hint.Play(c, v); }
        static Vector3 TopOf(Transform t) { var b = Bnd(t); return new Vector3(b.center.x, b.max.y, b.center.z); }
        static Bounds Bnd(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
    }
}
