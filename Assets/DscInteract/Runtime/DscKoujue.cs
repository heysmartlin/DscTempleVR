// 珠算加法口诀（按算盘小游戏 12-12 版、录音里老师的念法）：
//   本档 d 加 b：不进位时"三上三 / 二下五去三 / 五下五 / 六上下"；进位时"一去九进一 / 六上一去五进一"。
//   多位数相加从高位到低位一档一档加，进位落在 9 或 4 上时多念一句（与课上念法一致）。
using System.Collections.Generic;
using System.Text;

namespace Dsc.Interact
{
    public static class DscKoujue
    {
        const string CN = "零一二三四五六七八九";
        public static string One(int d, int b)
        {
            bool up = d >= 5; int low = d % 5; char c = CN[b];
            if (d + b <= 9)
            {
                if (b < 5) return low + b <= 4 ? $"{c}上{c}" : $"{c}下五去{CN[5 - b]}";
                if (b == 5) return "五下五";
                return $"{c}上下";
            }
            int s = 10 - b;
            if (s == 5 ? up : low >= s) return $"{c}去{CN[s]}进一";
            if (b > 5 && up) return $"{c}上{CN[b - 5]}去五进一";
            return $"{c}去{CN[s]}进一";
        }
        /// <summary>a 加 b 的口诀序列，用"，"连。</summary>
        public static string Seq(long a, long b)
        {
            var d = Digits(a); var bd = Digits(b); var outp = new List<string>();
            void Carry(int p)
            {
                if (p < 0) return;
                if (d[p] == 9 || d[p] % 5 == 4) outp.Add(One(d[p], 1));
                d[p]++; if (d[p] > 9) { d[p] -= 10; Carry(p - 1); }
            }
            for (int p = 0; p < 14; p++)
                if (bd[p] != 0)
                {
                    outp.Add(One(d[p], bd[p])); d[p] += bd[p];
                    if (d[p] > 9) { d[p] -= 10; Carry(p - 1); }
                }
            return string.Join("，", outp);
        }
        static int[] Digits(long n)
        {
            var s = n.ToString().PadLeft(14, '0'); var r = new int[14];
            for (int i = 0; i < 14; i++) r[i] = s[s.Length - 14 + i] - '0';
            return r;
        }
        public static string Cn(long n)
        {
            if (n <= 10) return n == 10 ? "十" : CN[(int)n].ToString();
            if (n < 20) return "十" + CN[(int)(n - 10)];
            if (n < 100) return CN[(int)(n / 10)] + "十" + (n % 10 == 0 ? "" : CN[(int)(n % 10)].ToString());
            return n.ToString();
        }
    }
}
