// 头显预览（12-15）：按剧本动线切站位时的场景逻辑与转场。盯 TempleVR.Cur 的变化，不走 onStep（onStep 非空会关掉自由行走）。
//   · 每个站位属于一个时刻（1–5）；只在时刻二显示的婚礼件（喜堂、餐厅灯笼鞭炮、天井婚礼布置）随时刻显隐。
//   · 同一时刻内换站：黑场 0.4 s 淡入，再在眼前出 3 秒「编号 场次 · 地点」小字。
//   · 跨时刻换站（含开机第一站、B 往回跨）：全黑中显示约 2.5 s 时刻卡（两行），再淡入、出小字。
//   · 黑场 / 时刻卡期间按 A 或 B：不往下跳，退回当前站，只提前结束时刻卡、直接淡入（免得用户以为卡住多按一下就跳过一站）。
//   · 性能：每 2 秒 logcat 一行 DSC_PERF（Draw Calls / Batches / SetPass / 三角面，ProfilerRecorder，发布包也能读）。
//   · 自动巡站（不用戴）：persistentDataPath 下有 autotour.txt 时，每站停 tourHold 秒，四个方向各拍一张 shots/NN_站名_方向.jpg，拍完一圈删掉 autotour.txt。
//   · 狗：每 2 秒 logcat 一行 DSC_DOG（位置、离人多远、是否被画出来）；到「有狗」的站时，狗离站位太远就把它挪到站位前的预设点。
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Rendering;

namespace Dsc.Interact
{
    public class DscStoryMoments : MonoBehaviour
    {
        public TempleVR vr;
        public int[] moment;                 // 每站的时刻 1–5
        public string[] labels;              // 每站小字
        public string[] cardTitle, cardSub;  // 按时刻（下标 = 时刻 - 1）
        public GameObject[] weddingOnly;     // 只在时刻二显示
        public GameObject[] afterWedding;   // 12-17 只在婚嫁之后（时刻三起）显示：互动狗
        public float afterWeddingRange = 25f; public Vector3 afterWeddingAt;   // 12-17 狗窝位置（打包时写入，不再从狗身上读 home）   // 12-17 且只在当前站离狗窝 25 m 内才加载（只在换站时判断）（狗开着时毛发 12 层约 +12 万面，远处站隔墙也照画）
        [Header("小字")] public Transform labelPanel; public TextMesh labelText; public Renderer[] labelR;
        [Header("黑片 / 时刻卡")] public Transform fade; public Renderer fadeR; public Transform card; public TextMesh card1, card2; public Renderer[] cardR;
        public float fadeIn = 0.4f, cardHold = 2.5f, labelShow = 3f, labelFade = 0.5f;

        [Header("狗")] public MonoBehaviour dog; public Renderer[] dogR; public bool[] dogHere; public Vector3[] dogSpot;
        float dogT;
        [Header("自动巡站 / 性能")] public DscSeaDeck deck; public float tourHold = 26f;
        ProfilerRecorder rDc, rBat, rSp, rTri; float perfT, perfMaxDt; int perfN, tourDir;
        bool tour; int tourK = -1, tourDone; float tourT; string shotDir;

        void OnEnable()
        {
            rDc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            rBat = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            rSp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            rTri = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var flag = System.IO.Path.Combine(Application.persistentDataPath, "autotour.txt");
            tour = System.IO.File.Exists(flag);
            if (tour) { shotDir = System.IO.Path.Combine(Application.persistentDataPath, "shots"); if (System.IO.Directory.Exists(shotDir)) System.IO.Directory.Delete(shotDir, true); System.IO.Directory.CreateDirectory(shotDir); Debug.Log("DSC_TOUR 开始 → " + shotDir); }
        }
        void OnDisable() { rDc.Dispose(); rBat.Dispose(); rSp.Dispose(); rTri.Dispose(); }

        void Update()
        {
            perfT += Time.unscaledDeltaTime; perfN++; perfMaxDt = Mathf.Max(perfMaxDt, Time.unscaledDeltaTime);
            if (perfT >= 2f)
            {
                // dir = 巡站时朝向（0 正前 1 右 2 后 3 左，-1 = 不在巡站）；pause=1 表示这 2 秒里头显休眠过（有一帧 >0.5 s），算 fps 时剔掉
                Debug.Log($"DSC_PERF st={(vr ? vr.Cur : -1)} dir={(tour ? tourDir : -1)} pause={(perfMaxDt > 0.5f ? 1 : 0)} fps={perfN / perfT:F1} dc={rDc.LastValue} batches={rBat.LastValue} setpass={rSp.LastValue} tris={rTri.LastValue / 1000}k occl={(vr && vr.view ? vr.view.useOcclusionCulling : false)}");
                perfT = 0f; perfN = 0; perfMaxDt = 0f;
            }
            if (vr && vr.view && deck) vr.view.useOcclusionCulling = !deck.IsOn;   // 甲板模式把墙都藏了，烘的遮挡数据会把海挡掉
            if (!tour || !vr) return;
            vr.fixedView = true;   // 不戴时相机朝向随机：巡站时固定在站位 1.6 m、朝站位方向，每轮可比
            tourT += Time.unscaledDeltaTime;
            if (tourK < 0 || (shotsTaken && tourT >= tourHold))   // 头显不戴会间歇休眠，时间会跳：拍完才换站
            {
                tourK++; tourT = 0f; shotsTaken = false; tourDir = 0;
                if (tourK >= vr.ids.Length) { tour = false; vr.fixedView = false; System.IO.File.Delete(System.IO.Path.Combine(Application.persistentDataPath, "autotour.txt")); Debug.Log("DSC_TOUR 完成 " + tourDone + " 张"); return; }
                vr.Go(tourK);
            }
            // 每站正前 / 右 / 后 / 左各测 6 秒（原地右转 90°），24 秒转回正前
            if (tourDir < 4 && tourT >= 6f * (tourDir + 1)) { vr.transform.RotateAround(vr.view.transform.position, Vector3.up, 90f); tourDir++; }
            if (!shotsTaken && tourT >= tourHold - 1.5f) { shotsTaken = true; TourShots(tourK); }
        }
        bool shotsTaken;

        void TourShots(int k)
        {
            var go = new GameObject("_tour_cam"); var cam = go.AddComponent<Camera>(); cam.enabled = false;
            cam.fieldOfView = 90f; cam.aspect = 1f; cam.nearClipPlane = 0.05f; cam.farClipPlane = vr.view ? vr.view.farClipPlane : 300f;
            cam.clearFlags = CameraClearFlags.Skybox; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.useOcclusionCulling = vr.view ? vr.view.useOcclusionCulling : true;
            if (vr.view) cam.cullingMask = vr.view.cullingMask;
            var rt = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 }; rt.Create(); cam.targetTexture = rt;
            var eye = vr.stationPos[k] + Vector3.up * 1.6f; string[] dn = { "正前", "右", "后", "左" };
            // 不戴时手柄 / 手里的球停在眼前，会挡满整张图：离眼 0.6 m 内的东西拍照时先藏
            var near = new System.Collections.Generic.List<Renderer>();
            foreach (var r in FindObjectsOfType<Renderer>()) if (r.enabled && r.bounds.size.magnitude < 1.2f && r.bounds.SqrDistance(eye) < 0.36f) { r.enabled = false; near.Add(r); }   // 只藏小件（球、手柄），地面、墙这些包住眼睛的大件不能藏
            for (int d = 0; d < 4; d++)
            {
                go.transform.SetPositionAndRotation(eye, Quaternion.Euler(5f, vr.stationFace[k] + 90f * d, 0f));
                var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else cam.Render();
                var old = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(1024, 1024, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0); tex.Apply(); RenderTexture.active = old;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(shotDir, $"{k + 1:00}_{vr.ids[k]}_{dn[d]}.jpg"), tex.EncodeToJPG(85)); Destroy(tex); tourDone++;
            }
            foreach (var r in near) if (r) r.enabled = true;
            cam.targetTexture = null; rt.Release(); Destroy(rt); Destroy(go);
            Debug.Log("DSC_TOUR 拍完 " + (k + 1) + " " + vr.ids[k]);
        }

        enum Ph { None, Card, FadeIn, Label }
        Ph ph = Ph.None; float t; int last = -1, curM = -1;
        MaterialPropertyBlock mpb;

        void Start() { SetAlpha(labelR, 0f); SetAlpha(cardR, 0f); SetAlpha(fadeR, 0f); }

        public void ApplyMoment(int m)
        {
            if (weddingOnly != null) foreach (var g in weddingOnly) if (g) g.SetActive(m == 2);
            if (afterWedding != null) foreach (var g in afterWedding) if (g) g.SetActive(m >= 3);
            DscMomentOnly.Apply(m);   // 12-18 挂 DscMomentOnly 的件（门前鸡鸭/杂物 1–5 跳过 2、时刻一树苗、时刻五米箩）原来没接上，头显里一直全开
        }

        void LateUpdate()
        {
            if (!vr || moment == null || moment.Length == 0) return;
            int k = vr.Cur; if (k < 0 || k >= moment.Length) return;
            if (k != last && last >= 0 && (ph == Ph.Card || (ph == Ph.FadeIn && t < fadeIn * 0.5f)))
            {
                // 黑着的时候按了 A / B：退回原站，时刻卡提前收，直接淡入
                Debug.Log("DSC_SKIPCARD 黑场中按键，留在 " + last + "，不跳到 " + k);
                vr.Go(last); k = last; ph = Ph.FadeIn; t = 0f;
            }
            if (k != last)
            {
                if (dog && dogHere != null && k < dogHere.Length && dogHere[k] && k < dogSpot.Length)
                {
                    var sp = vr.stationPos[k]; var dp = dog.transform.position;
                    if (new Vector2(dp.x - sp.x, dp.z - sp.z).magnitude > 4f)
                    {
                        dog.transform.position = dogSpot[k];
                        var f = dog.GetType().GetField("home"); if (f != null) f.SetValue(dog, dogSpot[k]);
                        Debug.Log("DSC_DOG 挪到站前 " + dogSpot[k].ToString("F2"));
                    }
                }
                int m = moment[k]; bool cross = m != curM;
                last = k; if (cross) { ApplyMoment(m); curM = m; }
                if (afterWedding != null && k < vr.stationPos.Length)
                    foreach (var g in afterWedding) if (g)
                    {
                        var sp = vr.stationPos[k]; var hf = dog ? dog.GetType().GetField("home") : null; var ap = afterWeddingAt != Vector3.zero ? afterWeddingAt : (hf != null ? (Vector3)hf.GetValue(dog) : g.transform.position);   // 按狗窝（水榭站旁）算，狗跑到花园也不会因为离站远被卸载
                        bool on = m >= 3 && new Vector2(ap.x - sp.x, ap.z - sp.z).magnitude < afterWeddingRange;
                        if (g.activeSelf != on) { g.SetActive(on); Debug.Log("DSC_DOG " + (on ? "加载" : "不加载") + " 站 " + k + " 时刻 " + m); }
                    }
                if (labelText) labelText.text = k < labels.Length ? labels[k] : "";
                if (cross && card1 && m >= 1 && m <= cardTitle.Length) { card1.text = cardTitle[m - 1]; card2.text = cardSub[m - 1]; ph = Ph.Card; }
                else ph = Ph.FadeIn;
                t = 0f;
            }
            t += Time.unscaledDeltaTime;
            dogT += Time.unscaledDeltaTime;
            if (dog && dogT >= 2f)
            {
                dogT = 0f; bool vis = false; if (dogR != null) foreach (var r in dogR) if (r && r.isVisible) vis = true;
                var c = vr.view ? vr.view.transform.position : Vector3.zero;
                Debug.Log("DSC_DOG pos=" + dog.transform.position.ToString("F2") + " dist=" + Vector3.Distance(c, dog.transform.position).ToString("F1") + " vis=" + vis + " active=" + dog.isActiveAndEnabled + " st=" + vr.Cur);
            }
            float black = 0f, cardA = 0f, labA = 0f;
            switch (ph)
            {
                case Ph.Card: black = 1f; cardA = Mathf.Clamp01(Mathf.Min(t / 0.3f, (cardHold - t) / 0.3f)); if (t >= cardHold) { ph = Ph.FadeIn; t = 0f; } break;
                case Ph.FadeIn: black = 1f - Mathf.Clamp01(t / fadeIn); if (t >= fadeIn) { ph = Ph.Label; t = 0f; } break;
                case Ph.Label: labA = t < labelShow ? 1f : 1f - Mathf.Clamp01((t - labelShow) / labelFade); if (labA <= 0f) ph = Ph.None; break;
            }
            var cam = vr.view ? vr.view.transform : (Camera.main ? Camera.main.transform : null);
            if (cam)
            {
                if (fade && black > 0f) { fade.position = cam.position + cam.forward * 0.12f; fade.rotation = cam.rotation; }
                if (card && cardA > 0f) { card.position = cam.position + cam.forward * 1.3f; card.rotation = Quaternion.LookRotation(card.position - cam.position, cam.up); }
                if (labelPanel && labA > 0f)
                {
                    var f = cam.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
                    labelPanel.position = cam.position + f * 1.4f - Vector3.up * 0.12f;
                    labelPanel.rotation = Quaternion.LookRotation(labelPanel.position - cam.position);   // TextMesh 从 -Z 面读
                }
            }
            SetAlpha(fadeR, black); SetAlpha(cardR, cardA); SetAlpha(labelR, labA);
        }

        void SetAlpha(Renderer r, float a) { if (r) SetAlpha(new[] { r }, a); }
        void SetAlpha(Renderer[] rs, float a)
        {
            if (rs == null) return; mpb ??= new MaterialPropertyBlock();
            foreach (var r in rs)
            {
                if (!r) continue; r.enabled = a > 0.01f; if (!r.enabled) continue;
                var c = r.sharedMaterial && r.sharedMaterial.HasProperty("_Color") ? r.sharedMaterial.GetColor("_Color") : Color.white;
                r.GetPropertyBlock(mpb); c.a *= a; mpb.SetColor("_Color", c); r.SetPropertyBlock(mpb);
            }
        }
    }
}
