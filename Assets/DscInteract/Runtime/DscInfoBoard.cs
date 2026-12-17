// 小木牌：游戏里给客人看的题目/读数/结果。字用 TextMesh（字体霞鹜文楷），材质是 URP 无光照透明（头显单通道立体也能显示），
// 字体贴图在运行时动态生成，换字时把最新的贴图塞回材质。牌子本身可以被"指"：指住确认 = onConfirm（看答案、换下一题）。
using UnityEngine;

namespace Dsc.Interact
{
    public class DscInfoBoard : DscProp
    {
        public TextMesh text;
        public Transform face;
        [Tooltip("每行最多几个汉字（字母数字算半个），超出自动换行")] public float wrap = 12f;
        float pulse; Vector3 faceScale; Material mat;

        protected override void OnEnable() { base.OnEnable(); Font.textureRebuilt += OnRebuilt; }
        protected override void OnDisable() { base.OnDisable(); Font.textureRebuilt -= OnRebuilt; }
        void OnRebuilt(Font f) { if (text && f == text.font) BindTex(); }
        void BindTex()
        {
            if (!text || !text.font) return;
            var r = text.GetComponent<MeshRenderer>(); if (!r) return;
            mat = r.sharedMaterial; if (mat && text.font.material) mat.SetTexture("_BaseMap", text.font.material.mainTexture);
        }

        public void Set(string s)
        {
            if (!text) return;
            var w = Wrap(s);
            if (text.font) text.font.RequestCharactersInTexture(w, text.fontSize, text.fontStyle);
            text.text = w; BindTex();
        }
        public string Get() => text ? text.text : "";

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

        public override void Tick(float dt)
        {
            base.Tick(dt);
            if (!face) return;
            if (faceScale == Vector3.zero) faceScale = face.localScale;
            if (pulse > 0f) { pulse = Mathf.Max(0f, pulse - dt * 3f); face.localScale = Vector3.Scale(faceScale, new Vector3(1f + 0.04f * pulse, 1f + 0.04f * pulse, 1f)); }
        }
    }
}
