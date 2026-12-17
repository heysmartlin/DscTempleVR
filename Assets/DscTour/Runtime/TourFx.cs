// 导览过渡效果（脚本 v2 第 2.7 / 5.8 / 5.11 条）：
//   换站：祠堂整体暗 20%（1 秒渐变，不黑屏），地面一串暖色光点指路（不出字），下一站地上一圈光圈；到站亮回来。
//   换时刻：过渡页（年份 + 时刻名 + 身份 + 带路提示），1 秒淡入、停留、1 秒淡出，跟着头慢慢转，不挡路。
//   ③ 进门：1 秒"水汽"。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Tour
{
    public class TourFx : MonoBehaviour
    {
        public Material dimMat, mistMat, dotMat, ringMat, cardEdgeMat, cardBgMat, textMat;
        [Range(0, 1)] public float dimAmount = 0.2f;
        public Color dotColor = new Color(1f, 0.78f, 0.42f, 0.95f), ringColor = new Color(1f, 0.8f, 0.45f, 0.9f);
        public float cardDist = 1.6f;

        Transform head;
        GameObject dim, mist, dots, ring, card;
        Material dimM, mistM, dotM, ringM, edgeM, bgM, txtM;
        float dimNow, dimWant, mistT = -9f, ringFade, ringWant, cardA, cardWant;
        TextMesh tYear, tTitle, tSub, tHint;
        static Font font;
        public bool CardShowing => cardA > 0.01f;
        public bool Dimmed => dimNow > 0.01f;
        // 过门（封闭的屋子没有门洞）：眼前渐黑 / 渐白（水汽），黑透了再把人挪进去
        float doorA, doorWant; bool doorMist;
        public bool DoorClosed => doorA > 0.97f;
        public bool DoorOpen => doorA < 0.01f;
        public void Door(bool on, bool misty) { doorWant = on ? 1f : 0f; if (on) { doorMist = misty; dim.SetActive(true); mist.SetActive(true); } }

        static Mesh Quad(float w, float h)
        {
            var m = new Mesh();
            m.vertices = new[] { new Vector3(-w / 2, -h / 2), new Vector3(w / 2, -h / 2), new Vector3(w / 2, h / 2), new Vector3(-w / 2, h / 2) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds(); return m;
        }

        GameObject Make(string n, Transform parent, Mesh mesh, Material mat, out Material inst)
        {
            var go = new GameObject(n); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); inst = new Material(mat); r.sharedMaterial = inst;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return go;
        }

        public void Init(Transform headT)
        {
            head = headT;
            var q = Quad(2f, 2f);
            dim = Make("换站压暗", head, q, dimMat, out dimM); dim.transform.localPosition = new Vector3(0, 0, 0.25f);
            mist = Make("水汽", head, q, mistMat, out mistM); mist.transform.localPosition = new Vector3(0, 0, 0.24f);
            dim.SetActive(false); mist.SetActive(false);

            ring = Make("到站光圈", transform, RingMesh(0.40f, 0.62f, 56), ringMat, out ringM); ring.SetActive(false);
            dots = Make("指路光点", transform, new Mesh(), dotMat, out dotM); dots.SetActive(false);

            card = new GameObject("过渡页"); card.transform.SetParent(transform, false);
            Make("边", card.transform, Quad(1.18f, 0.70f), cardEdgeMat, out edgeM);
            Make("纸", card.transform, Quad(1.15f, 0.67f), cardBgMat, out bgM);
            if (!font) font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Serif CJK SC", "Noto Sans CJK SC", "Source Han Serif CN", "Source Han Sans CN", "Droid Sans Fallback", "Microsoft YaHei", "SimSun", "sans-serif" }, 64);
            txtM = new Material(textMat) { mainTexture = font.material.mainTexture };
            Font.textureRebuilt += f => { if (f == font && txtM) txtM.mainTexture = font.material.mainTexture; };
            tYear = Txt("年份", 0.170f, 0.020f, new Color(0.56f, 0.16f, 0.14f));
            tTitle = Txt("时刻", 0.035f, 0.0105f, new Color(0.13f, 0.11f, 0.10f));
            tSub = Txt("身份", -0.115f, 0.0062f, new Color(0.30f, 0.26f, 0.22f));
            tHint = Txt("带路", -0.215f, 0.0058f, new Color(0.50f, 0.36f, 0.20f));
            card.SetActive(false);
        }

        TextMesh Txt(string n, float y, float size, Color c)
        {
            var go = new GameObject(n); go.transform.SetParent(card.transform, false); go.transform.localPosition = new Vector3(0, y, -0.002f);
            var t = go.AddComponent<TextMesh>(); t.font = font; t.fontSize = 64; t.characterSize = size; t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center; t.color = c;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = txtM; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        static Mesh RingMesh(float r0, float r1, int seg)
        {
            var m = new Mesh(); var v = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg; var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                v.Add(d * r0); uv.Add(new Vector2(i / (float)seg, 0)); v.Add(d * r1); uv.Add(new Vector2(i / (float)seg, 1)); c.Add(Color.white); c.Add(Color.white);
                if (i < seg) { int k = i * 2; tri.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 }); }
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateBounds(); return m;
        }

        // ———— 压暗 ————
        public void SetDim(bool on) { dimWant = on ? dimAmount : 0f; if (on) dim.SetActive(true); }

        // ———— 光点 ————
        public void ShowDots(Vector3[] pts, float every = 0.9f)
        {
            var m = dots.GetComponent<MeshFilter>().sharedMesh; m.Clear();
            if (pts == null || pts.Length < 2) { dots.SetActive(false); return; }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var c = new List<Color>(); var tri = new List<int>();
            float acc = 0f, next = 0.6f, h = 0.09f;
            for (int i = 1; i < pts.Length; i++)
            {
                var a = pts[i - 1]; var b = pts[i]; var ab = b - a; ab.y = 0; float L = ab.magnitude;
                while (next <= acc + L)
                {
                    var p = Vector3.Lerp(a, b, (next - acc) / Mathf.Max(L, 1e-4f)); p.y += 0.03f;
                    int k = v.Count;
                    v.Add(p + new Vector3(-h, 0, -h)); v.Add(p + new Vector3(h, 0, -h)); v.Add(p + new Vector3(h, 0, h)); v.Add(p + new Vector3(-h, 0, h));
                    uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                    for (int j = 0; j < 4; j++) { uv2.Add(new Vector2(-next, 0)); c.Add(Color.white); }
                    tri.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
                    next += every;
                }
                acc += L;
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetUVs(1, uv2); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateBounds();
            dotM.color = dotColor; dots.SetActive(v.Count > 0);
        }
        public void HideDots() { dots.SetActive(false); }

        // ———— 光圈 ————
        public void ShowRing(Vector3 p) { ring.transform.position = p + Vector3.up * 0.025f; ringWant = 1f; ring.SetActive(true); }
        public void HideRing() { ringWant = 0f; }

        // ———— 水汽 ————
        public void Mist() { mistT = Time.time; mist.SetActive(true); }

        // ———— 过渡页 ————
        public IEnumerator Card(string year, string title, string sub, string hint, float hold = 3.5f)
        {
            font.RequestCharactersInTexture(year + title + sub + hint, 64);
            tYear.text = year; tTitle.text = title; tSub.text = sub; tHint.text = hint;
            PlaceCard(true); card.SetActive(true); cardWant = 1f;
            float t0 = Time.time; while (Time.time - t0 < 1f + hold) yield return null;
            cardWant = 0f;
            while (cardA > 0.01f) yield return null;
            card.SetActive(false);
        }

        void PlaceCard(bool snap)
        {
            var f = head.forward; f.y = 0; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
            var want = head.position + f * cardDist + Vector3.down * 0.08f;
            if (snap) { card.transform.position = want; card.transform.rotation = Quaternion.LookRotation(f); return; }
            // 头转开超过 25° 才慢慢跟过去
            var cur = card.transform.position - head.position; cur.y = 0;
            if (Vector3.Angle(cur, f) > 25f)
            {
                card.transform.position = Vector3.Lerp(card.transform.position, want, Time.deltaTime * 2f);
                card.transform.rotation = Quaternion.Slerp(card.transform.rotation, Quaternion.LookRotation(f), Time.deltaTime * 2f);
            }
            else { var p = card.transform.position; p.y = Mathf.Lerp(p.y, want.y, Time.deltaTime * 2f); card.transform.position = p; }
        }

        void Update()
        {
            if (!head) return;
            dimNow = Mathf.MoveTowards(dimNow, dimWant, Time.deltaTime);          // ≥1 秒渐变
            doorA = Mathf.MoveTowards(doorA, doorWant, Time.deltaTime * 3f);      // 过门约 0.35 秒
            dimM.color = new Color(0, 0, 0, doorMist ? dimNow : Mathf.Max(dimNow, doorA * 0.97f));
            if (dimNow <= 0.001f && dimWant <= 0f && doorA <= 0.001f && dim.activeSelf) dim.SetActive(false);

            float mt = Time.time - mistT;
            if (doorMist && doorA > 0.001f) { mist.SetActive(true); mistM.color = new Color(0.92f, 0.95f, 0.97f, doorA * 0.96f); }
            else if (mt < 1f) { float a = Mathf.Sin(Mathf.Clamp01(mt) * Mathf.PI) * 0.45f; mistM.color = new Color(0.92f, 0.95f, 0.97f, a); }
            else if (mist.activeSelf) mist.SetActive(false);

            ringFade = Mathf.MoveTowards(ringFade, ringWant, Time.deltaTime);
            if (ring.activeSelf)
            {
                var c = ringColor; c.a *= ringFade * (0.75f + 0.25f * Mathf.Sin(Time.time * 2.4f)); ringM.color = c;
                if (ringFade <= 0.001f && ringWant <= 0f) ring.SetActive(false);
            }

            cardA = Mathf.MoveTowards(cardA, cardWant, Time.deltaTime);
            if (card.activeSelf)
            {
                PlaceCard(false);
                edgeM.SetFloat("_Fade", cardA); bgM.SetFloat("_Fade", cardA); txtM.SetFloat("_Fade", cardA);
            }
        }

        public void ResetAll()
        {
            StopAllCoroutines();
            dimNow = dimWant = 0f; doorA = doorWant = 0f; mistT = -9f; ringFade = ringWant = 0f; cardA = cardWant = 0f;
            if (dim) dim.SetActive(false); if (mist) mist.SetActive(false); if (ring) ring.SetActive(false); if (dots) dots.SetActive(false); if (card) card.SetActive(false);
        }

        public IEnumerable<Renderer> Renderers() { return GetComponentsInChildren<Renderer>(true); }
        public IEnumerable<Renderer> HeadRenderers() { if (dim) yield return dim.GetComponent<Renderer>(); if (mist) yield return mist.GetComponent<Renderer>(); }
    }
}
