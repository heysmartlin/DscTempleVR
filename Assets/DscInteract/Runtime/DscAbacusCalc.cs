// 门厅茶铺（WD12）算盘计算：指系统提示框 → 掌柜在算盘上一档一档打一道题（加、减、乘，满十进一、不够借一），
// 打完提示框报结果；再指换下一题。客人也可以自己用手柄射线拨珠，提示框实时显示盘上的数。（12-17：木牌删了，改系统提示）
// 题目写法：数字和 + - × 组成，乘号先算，如 "3×240+2×85"、"1200-365"。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscAbacusCalc : MonoBehaviour
    {
        public DscAbacus abacus; public DscHint board;
        public string title = "掌柜打算盘";
        public List<string> problems = new List<string> { "3×240+2×85", "1863+457", "1200-365", "125×16", "56×38+44" };
        public int index = -1;
        public bool demoing;
        long lastShown = -1; bool hooked;

        void Awake() { Hook(); }
        void Start() { if (index < 0) Intro(); }
        public void Hook()
        {
            if (hooked || !abacus || !board) return; hooked = true;
            abacus.requireWindow = true; abacus.guestFlick = true; if (board) board.requireWindow = false;
            if (board) board.onConfirm.AddListener(Next); abacus.onIdle.AddListener(OnIdle);
        }
        public void Intro() { if (board) board.Set(title + "\n指这条提示：看掌柜打一道题\n也可以自己拨珠"); lastShown = -1; }

        /// <summary>把题拆成若干项：每项 (符号, a, b)，b=1 表示不是乘法。</summary>
        public static List<(int sign, long a, long b)> Parse(string s)
        {
            var terms = new List<(int, long, long)>(); int sign = 1; long a = 0, b = 1; bool inB = false; long cur = 0; bool has = false;
            void Flush() { if (!has) return; if (inB) b = cur; else a = cur; terms.Add((sign, a, inB ? b : 1)); a = 0; b = 1; inB = false; cur = 0; has = false; }
            foreach (var ch in s.Replace(" ", ""))
            {
                if (char.IsDigit(ch)) { cur = cur * 10 + (ch - '0'); has = true; }
                else if (ch == '×' || ch == '*' || ch == 'x') { a = cur; cur = 0; inB = true; }
                else if (ch == '+' || ch == '-' || ch == '＋' || ch == '－') { Flush(); sign = (ch == '-' || ch == '－') ? -1 : 1; }
            }
            Flush(); return terms;
        }
        public static long Eval(string s) { long r = 0; foreach (var (sg, a, b) in Parse(s)) r += sg * a * b; return r; }

        public void Next()
        {
            if (demoing || problems.Count == 0) return;
            index = (index + 1) % problems.Count; var p = problems[index];
            demoing = true; abacus.AnimateClear();
            foreach (var (sg, a, b) in Parse(p))
            {
                if (b == 1) { if (sg > 0) abacus.AnimateAdd(a); else abacus.AnimateSubtract(a); }
                else abacus.AnimateMultiplyAdd(a, sg * b);
            }
            if (board) board.Set(title + "\n" + p + " ＝ ？\n掌柜在打……");
        }
        void OnIdle()
        {
            if (!demoing) return; demoing = false;
            var p = problems[index]; lastShown = abacus.TargetNumber();
            if (board) board.Set(title + "\n" + p + " ＝ " + Eval(p) + "\n指这条提示换下一题");
        }

        void Update() { Tick(Time.deltaTime); }
        public void Tick(float dt)
        {
            if (demoing || abacus.Busy) return;
            long n = abacus.TargetNumber();
            if (lastShown >= 0 && n != lastShown) { lastShown = n; if (board) board.Set(title + "\n盘上：" + n + "\n指这条提示：看掌柜打一道题"); }
            else if (lastShown < 0) lastShown = n;
        }
    }
}
