// 茶庄账房（WD10）茶包盘点：一摞纸包茶叶（场景里摆的混元 HD22「纸包茶叶一摞」，每份拆成三包，一摞可叠几份）。
// 客人指一摞 = 掌柜从上往下逐包点数：每包轻轻提起一下、"嚓"一声纸响，木牌上跟着报数。
// 盘点里少的那一包放在秤盘上（DscTeaStocktake 管），称过之后飞回这一摞的顶上。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscTeaPack : DscProp
    {
        [Header("茶包")]
        public string teaName = "";
        public int ledger;                                   // 账上应存几包
        public List<Transform> packs = new List<Transform>(); // 由下往上
        public float perPack = 0.42f, lift = 0.016f;
        public AudioClip tickClip;
        public int counted = -1;                             // -1 = 还没点
        public Action<DscTeaPack> onTick, onDone, onPicked;

        public bool Counting => cur >= 0;
        public int Present { get { int n = 0; foreach (var p in packs) if (p && Home(p)) n++; return n; } }
        public int CountingIndex => cur;

        readonly Dictionary<Transform, (Transform parent, Vector3 pos, Quaternion rot, Vector3 scale)> home = new Dictionary<Transform, (Transform, Vector3, Quaternion, Vector3)>();
        readonly HashSet<Transform> away = new HashSet<Transform>();
        int cur = -1; float t, hoverT; bool inited;

        void Awake() { Init(); }
        public void Init()
        {
            if (inited) return; inited = true;
            foreach (var p in packs) if (p) home[p] = (p.parent, p.localPosition, p.localRotation, p.localScale);
        }
        bool Home(Transform p) => !away.Contains(p);

        /// <summary>开始逐包点数（从最上面那包往下）。</summary>
        public void StartCount()
        {
            Init(); if (Counting) return;
            counted = 0; cur = NextBelow(packs.Count); t = 0f;
            if (cur < 0) { onDone?.Invoke(this); }
        }
        int NextBelow(int i) { for (int k = i - 1; k >= 0; k--) if (packs[k] && Home(packs[k])) return k; return -1; }
        int TopIndex() => NextBelow(packs.Count);

        /// <summary>取走最上面一包（拿去秤盘）；返回那一包。</summary>
        public Transform TakeTop()
        {
            Init(); int i = TopIndex(); if (i < 0) return null;
            var p = packs[i]; away.Add(p); return p;
        }
        /// <summary>这一包回到原位（局部坐标复原）。</summary>
        public void PutBack(Transform p)
        {
            if (!p || !home.TryGetValue(p, out var h)) return;
            p.SetParent(h.parent, false); p.localPosition = h.pos; p.localRotation = h.rot; p.localScale = h.scale; away.Remove(p);
        }
        /// <summary>这一包原位的世界坐标与朝向（飞回动画用）。</summary>
        public void HomeWorld(Transform p, out Vector3 pos, out Quaternion rot)
        {
            var h = home[p]; pos = h.parent ? h.parent.TransformPoint(h.pos) : h.pos; rot = (h.parent ? h.parent.rotation : Quaternion.identity) * h.rot;
        }
        public void ResetCount() { counted = -1; if (cur >= 0) { Lift(packs[cur], 0f); cur = -1; } }

        void Lift(Transform p, float k)
        {
            if (!p || !home.TryGetValue(p, out var h)) return;
            var up = h.parent ? h.parent.InverseTransformVector(Vector3.up * lift) : Vector3.up * lift;
            p.localPosition = h.pos + up * k;
        }

        protected override void HoverReact() { hoverT = 0.25f; }
        protected override void OnConfirmed() { onPicked?.Invoke(this); }

        public override void Tick(float dt)
        {
            base.Tick(dt); if (!inited) Init();
            if (hoverT > 0f && !Counting)
            {
                hoverT -= dt; int top = TopIndex();
                if (top >= 0) Lift(packs[top], Mathf.Sin(Mathf.Clamp01(1f - hoverT / 0.25f) * Mathf.PI) * 0.35f);
            }
            if (cur < 0) return;
            t += dt; float k = Mathf.Clamp01(t / perPack);
            Lift(packs[cur], Mathf.Sin(k * Mathf.PI));
            if (t >= perPack)
            {
                Lift(packs[cur], 0f); counted++; Play(tickClip, 0.6f); onTick?.Invoke(this);
                cur = NextBelow(cur); t = 0f;
                if (cur < 0) onDone?.Invoke(this);
            }
        }
    }
}
