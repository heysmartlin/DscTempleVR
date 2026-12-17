// 交互道具公共基类：挂点查找、客人"指"的悬停/确认反馈（游戏脚本 v2 第 5.9 节）、互动窗口、音效。
// 所有动态都走 Tick(dt)，运行时由 Update 调，编辑器测试可逐帧步进。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dsc.Interact
{
    public abstract class DscProp : MonoBehaviour
    {
        public static readonly List<DscProp> All = new List<DscProp>();

        [Header("道具")]
        public string propId = "";          // 资产编号，如 P03-01
        public string displayName = "";     // 中文名
        [Tooltip("只有开着互动窗口时才响应客人的指（同一时间只开一个窗口，见脚本 2.2）")]
        public bool requireWindow = true;

        [Header("音效")]
        public AudioClip hoverClip;
        public AudioClip confirmClip;       // 木鱼声：确认选中
        public AudioSource audioSource;

        [Header("事件")]
        public UnityEvent onHover = new UnityEvent();
        public UnityEvent onConfirm = new UnityEvent();

        public bool Hovered { get; private set; }
        public bool WindowOpen => windowLeft > 0f;
        float windowLeft;
        Action<DscProp> windowPick;
        readonly Dictionary<string, Transform> anchors = new Dictionary<string, Transform>();

        protected virtual void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }
        protected virtual void Update() { Tick(Time.deltaTime); }

        /// <summary>每帧推进；子类重写时要调 base.Tick。</summary>
        public virtual void Tick(float dt)
        {
            if (windowLeft > 0f) { windowLeft -= dt; if (windowLeft <= 0f) { windowLeft = 0f; windowPick = null; } }
        }

        // ---------- 挂点 ----------
        /// <summary>按名字找挂点：先精确匹配，再按后缀（GRIP_R、PLACE…）匹配第一个。</summary>
        public Transform Anchor(string name)
        {
            if (anchors.TryGetValue(name, out var t) && t) return t;
            t = null;
            foreach (var c in GetComponentsInChildren<Transform>(true)) if (c.name == name) { t = c; break; }
            if (!t) foreach (var c in GetComponentsInChildren<Transform>(true)) if (c.name.EndsWith(name, StringComparison.Ordinal)) { t = c; break; }
            anchors[name] = t; return t;
        }
        public IEnumerable<Transform> AnchorsOfType(string suffix)
        {
            foreach (var c in GetComponentsInChildren<Transform>(true)) if (c.name.EndsWith(suffix, StringComparison.Ordinal)) yield return c;
        }
        protected static Transform Find(Transform root, string name)
        {
            foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
            return null;
        }

        // ---------- 互动窗口 ----------
        /// <summary>开一个互动窗口：seconds 秒内客人指中（或确认）就回调 onPick。</summary>
        public void OpenWindow(float seconds, Action<DscProp> onPick = null) { windowLeft = seconds; windowPick = onPick; }
        public void CloseWindow() { windowLeft = 0f; windowPick = null; }
        public bool Accepts => !requireWindow || WindowOpen;

        // ---------- 客人指向 ----------
        public void HoverEnter()
        {
            if (Hovered) return; Hovered = true;
            Play(hoverClip, 0.5f); HoverReact(); onHover.Invoke();
        }
        public void HoverExit() { Hovered = false; }
        public void Confirm()
        {
            Play(confirmClip, 0.6f); OnConfirmed(); onConfirm.Invoke();
            var cb = windowPick; CloseWindow(); cb?.Invoke(this);
        }
        /// <summary>被客人确认选中时道具自己的动作（编辑器里逐帧测试也会走到，不靠 OnEnable 挂事件）。</summary>
        protected virtual void OnConfirmed() { }
        /// <summary>扫到停 0.2 秒时的轻微反应（红帖轻晃、门板吱一声那一类）。</summary>
        protected abstract void HoverReact();

        // ---------- 音效 ----------
        public void Play(AudioClip c, float vol = 1f)
        {
            if (!c) return;
            if (!audioSource) audioSource = GetComponent<AudioSource>();
            if (audioSource && audioSource.isActiveAndEnabled) audioSource.PlayOneShot(c, vol);
        }

        // ---------- 小工具 ----------
        protected static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        /// <summary>阻尼弹簧一步（半隐式欧拉）。</summary>
        protected static void Spring(ref float x, ref float v, float target, float omega, float zeta, float dt)
        {
            float a = omega * omega * (target - x) - 2f * zeta * omega * v; v += a * dt; x += v * dt;
        }
    }
}
