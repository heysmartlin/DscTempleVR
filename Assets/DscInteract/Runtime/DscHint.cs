// 系统提示（12-17，取代场景里的实物木牌）：浮在互动件上方的半透明提示框，始终转向客人，客人走近（showDist 以内）才显示。
// 第一行是标题（金色），其余是正文。提示框本身可以被"指"：指住确认 = onConfirm（换下一题、再来一局等）。
// 字用 TextMesh（霞鹜文楷），材质是 URP 无光照透明；字体贴图运行时动态生成，换字时把最新贴图塞回材质。
using UnityEngine;

namespace Dsc.Interact
{
    public class DscHint : DscProp
    {
        [Header("提示框")]
        public Transform anchor;                    // 跟着谁（算盘、茶具、炮）；空 = 自己原地
        public Vector3 offset = new Vector3(0f, 0.42f, 0f);
        public Transform panel;                     // 底图 + 字的父物体（转向客人）
        public TextMesh title, body;
        public Renderer[] renderers;
        public float showDist = 3.2f;
        [Tooltip("正文每行最多几个汉字（字母数字算半个）")] public float wrap = 15f;
        public Camera viewer;                       // 空 = Camera.main
        float alpha; float pulse; Vector3 panelScale;
        Material titleMat, bodyMat;

        protected override void OnEnable() { base.OnEnable(); Font.textureRebuilt += OnRebuilt; }
        protected override void OnDisable() { base.OnDisable(); Font.textureRebuilt -= OnRebuilt; }
        void OnRebuilt(Font f) { BindTex(); }
        void BindTex()
        {
            foreach (var tm in new[] { title, body })
            {
                if (!tm || !tm.font) continue;
                var r = tm.GetComponent<MeshRenderer>(); if (!r || !r.sharedMaterial || !tm.font.material) continue;
                var tex = tm.font.material.mainTexture;
                if (r.sharedMaterial.HasProperty("_MainTex")) r.sharedMaterial.SetTexture("_MainTex", tex);   // Dsc/HintText：只取字形 alpha
                if (r.sharedMaterial.HasProperty("_BaseMap")) r.sharedMaterial.SetTexture("_BaseMap", tex);
            }
        }

        string cur = "";
        /// <summary>设提示：第一行标题，其余正文。</summary>
        public void Set(string s)
        {
            cur = s ?? ""; var nl = cur.IndexOf('\n');
            string t = nl < 0 ? cur : cur.Substring(0, nl), b = nl < 0 ? "" : Wrap(cur.Substring(nl + 1));
            if (title) { if (title.font) title.font.RequestCharactersInTexture(t, title.fontSize, title.fontStyle); title.text = t; }
            if (body) { if (body.font) body.font.RequestCharactersInTexture(b, body.fontSize, body.fontStyle); body.text = b; }
            BindTex(); pulse = 1f;
        }
        public string Get() => cur;
        /// <summary>客人在近处、提示框正显示着。</summary>
        public bool Shown => alpha > 0.02f;

        string Wrap(string s)
        {
            if (wrap <= 0f || string.IsNullOrEmpty(s)) return s;
            var sb = new System.Text.StringBuilder(); float n = 0f;
            foreach (var ch in s)
            {
                if (ch == '\n') { sb.Append(ch); n = 0f; continue; }
                float w = ch < 128 ? 0.5f : 1f;
                if (n + w > wrap) { sb.Append('\n'); n = 0f; }
                sb.Append(ch); n += w;
            }
            return sb.ToString();
        }

        protected override void HoverReact() { pulse = 1f; }

        Camera View => viewer ? viewer : Camera.main;
        /// <summary>立刻摆到位、按距离显示/隐藏（截图前调）。</summary>
        public void Snap() { Place(); alpha = Near() ? 1f : 0f; Apply(); }
        bool Near() { var c = View; return c && !string.IsNullOrEmpty(cur) && Vector3.Distance(c.transform.position, transform.position) < showDist; }
        void Place()
        {
            if (anchor) transform.position = anchor.position + offset;
            var c = View; if (!c || !panel) return;
            var d = panel.position - c.transform.position; if (d.sqrMagnitude < 1e-6f) return;
            panel.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);   // 正面（-Z）朝客人
        }
        void Apply()
        {
            if (renderers == null) return;
            bool on = alpha > 0.02f;
            foreach (var r in renderers) if (r) r.enabled = on;
            var col = GetComponentInChildren<Collider>(true); if (col) col.enabled = on;
            if (panel)
            {
                if (panelScale == Vector3.zero) panelScale = panel.localScale;
                float k = 0.9f + 0.1f * alpha + 0.03f * pulse; panel.localScale = panelScale * k;
            }
        }
        public override void Tick(float dt)
        {
            base.Tick(dt);
            Place();
            alpha = Mathf.MoveTowards(alpha, Near() ? 1f : 0f, dt * 4f);
            if (pulse > 0f) pulse = Mathf.Max(0f, pulse - dt * 3f);
            Apply();
        }
    }
}
