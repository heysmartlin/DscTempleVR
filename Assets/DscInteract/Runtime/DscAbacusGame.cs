// 茶庄账房（WD10）算盘游戏：客人指一下杆秤 → 随机一包茶上秤、掌柜挪秤砣找平 → 木牌出题"每斤几文、秤得几斤、共该收几文"
// → 客人用手柄射线在柜台算盘上拨珠（扳机拨），盘上数等于答案并停稳 0.8 秒 = 算对；
// 想看答案就指木牌：算盘自己一档一档拨给你看（一斤价 × 整斤数，再加半斤价）。
// 用的都是场景里原有的件：柜台上的 P03 算盘、东南角的混元秤架 HB10。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public class DscAbacusGame : MonoBehaviour
    {
        public DscAbacus abacus; public DscSteelyard scale; public DscInfoBoard board;
        [Tooltip("一斤合多少公斤（清代库平一斤约 596.8 克）")] public float kgPerJin = 0.5968f;
        [Serializable] public class Tea { public string name; public int pricePerJin; }
        public List<Tea> teas = new List<Tea>
        {
            new Tea { name = "武夷岩茶", pricePerJin = 320 }, new Tea { name = "安溪铁观音", pricePerJin = 280 },
            new Tea { name = "祁门红茶", pricePerJin = 240 }, new Tea { name = "六安瓜片", pricePerJin = 260 },
            new Tea { name = "普洱茶饼", pricePerJin = 180 }, new Tea { name = "粗茶", pricePerJin = 60 },
        };
        [Tooltip("可能称出的斤数（按半斤取）")] public float[] weights = { 1f, 1.5f, 2f, 2.5f, 3f };
        public AudioClip rightClip;
        public UnityEvent onSolved = new UnityEvent();

        public enum State { Idle, Weighing, Asking, Showing, Solved }
        public State state = State.Idle;
        public Tea tea; public float jin; public long answer;
        public int seed = 0;
        System.Random rng; float rightT; long lastShown = -1; bool hooked;

        void Awake() { Hook(); }
        void Start() { if (state == State.Idle) Intro(); }
        /// <summary>挂事件（运行时 Awake 调；编辑器测试手动调）。</summary>
        public void Hook()
        {
            if (hooked || !abacus || !scale || !board) return; hooked = true;
            rng = seed != 0 ? new System.Random(seed) : new System.Random();
            abacus.requireWindow = true;          // 算盘不当"按钮"，只拨珠
            scale.requireWindow = false; board.requireWindow = false;
            scale.onConfirm.AddListener(OnScale); scale.onLevel.AddListener(OnLevel);
            board.onConfirm.AddListener(OnBoard); abacus.onIdle.AddListener(OnAbacusIdle);
        }
        public void Intro()
        {
            state = State.Idle; abacus.guestFlick = false;
            board.Set("茶庄算账\n指一下杆秤，\n称一包茶。");
        }

        void OnScale()
        {
            if (state == State.Weighing || state == State.Showing) return;
            if (rng == null) rng = new System.Random();
            tea = teas[rng.Next(teas.Count)]; jin = weights[rng.Next(weights.Length)];
            answer = (long)Mathf.Round(tea.pricePerJin * jin);
            scale.SetPoise(0f); scale.SetLoad(jin * kgPerJin); scale.AutoBalance();
            abacus.guestFlick = false; abacus.AnimateClear();
            state = State.Weighing; board.Set("称茶：" + tea.name + "\n掌柜在挪秤砣……");
        }
        void OnLevel()
        {
            if (state != State.Weighing) return;
            state = State.Asking; abacus.guestFlick = true; lastShown = -1; rightT = 0f;
            ShowQuestion(abacus.TargetNumber());
        }
        string JinText(float j) => Mathf.Approximately(j % 1f, 0f) ? ((int)j).ToString() + " 斤" : ((int)j).ToString() + " 斤半";
        void ShowQuestion(long onBoard)
        {
            lastShown = onBoard;
            board.Set(tea.name + " 每斤 " + tea.pricePerJin + " 文\n秤得 " + JinText(jin) + "\n共该收多少文？\n在算盘上拨出来\n盘上：" + onBoard + "\n（看答案：指木牌）");
        }
        void OnBoard()
        {
            if (state == State.Asking)
            {
                state = State.Showing; abacus.guestFlick = false;
                int whole = (int)jin; bool half = !Mathf.Approximately(jin % 1f, 0f);
                abacus.AnimateClear();
                if (whole > 0) abacus.AnimateMultiplyAdd(tea.pricePerJin, whole);
                if (half) abacus.AnimateAdd(tea.pricePerJin / 2);
                board.Set("看算盘：\n" + tea.pricePerJin + " × " + whole + (half ? " ＋ 半斤 " + tea.pricePerJin / 2 : "") + "\n＝ " + answer + " 文");
            }
            else if (state == State.Idle || state == State.Solved) Intro();
        }
        void OnAbacusIdle()
        {
            if (state != State.Showing) return;
            state = State.Solved;
            board.Set(tea.name + " " + JinText(jin) + "\n共 " + answer + " 文\n指一下杆秤，再称一包。");
        }

        void Update() { Tick(Time.deltaTime); }
        public void Tick(float dt)
        {
            if (state != State.Asking) return;
            long n = abacus.TargetNumber();
            if (n != lastShown) { ShowQuestion(n); rightT = 0f; }
            if (n == answer && !abacus.Moving)
            {
                rightT += dt;
                if (rightT > 0.8f)
                {
                    state = State.Solved; abacus.guestFlick = false; board.Play(rightClip ? rightClip : board.confirmClip, 0.8f);
                    board.Set("算对了！\n" + tea.name + " " + JinText(jin) + "\n共 " + answer + " 文\n指一下杆秤，再称一包。");
                    onSolved.Invoke();
                }
            }
            else rightT = 0f;
        }
    }
}
