// 导览模拟（只在编辑器里跑）：从 DscTourBuild「模拟走一遍」进 Play，像戴头显那样按 A 一站一站走完，
// 每站截 到站（过渡页）/ 站定 两张，过渡途中截 1–2 张；测一次"过渡中再按 A 直接到站"、一次 B 上一站、最后一站 A 从头再来。
// 结果：<输出目录>/sim/*.jpg + sim_log.txt，跑完退出 Play（批处理下退出编辑器）。
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Dsc.Tour
{
    public class TourSimDriver : MonoBehaviour
    {
        public const string Key = "dsctoursim";
        static string outDir;
        readonly StringBuilder L = new StringBuilder();
        int errors, stuck, shotN;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var o = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(o)) return;
            SessionState.EraseString(Key);
            outDir = Path.Combine(o, "sim"); Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.jpg")) File.Delete(f);
            var go = new GameObject("TourSimDriver"); DontDestroyOnLoad(go); go.AddComponent<TourSimDriver>();
        }

        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }
        void OnLog(string msg, string st, LogType t)
        {
            if (t == LogType.Exception || t == LogType.Error) { errors++; L.AppendLine("ERR " + msg + "\n" + st); }
            else if (msg.StartsWith("DSC_TOUR")) { L.AppendLine(Time.time.ToString("0.0") + " " + msg); if (msg.Contains("stuck")) stuck++; }
        }

        TourDirector dir; TempleVR tv; Camera shotCam; RenderTexture rt;

        IEnumerator Start()
        {
            float t0 = Time.realtimeSinceStartup;
            while ((dir = FindObjectOfType<TourDirector>()) == null || !dir.Running)
            {
                if (Time.realtimeSinceStartup - t0 > 40f) { L.AppendLine("FAIL director not running"); Finish(); yield break; }
                yield return null;
            }
            tv = FindObjectOfType<TempleVR>();
            var go = new GameObject("TourSimShotCam"); shotCam = go.AddComponent<Camera>(); shotCam.enabled = false;
            shotCam.fieldOfView = 80f; shotCam.nearClipPlane = 0.05f; shotCam.farClipPlane = 200f;
            var ud = go.AddComponent<UniversalAdditionalCameraData>(); ud.renderPostProcessing = false;
            rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            Time.timeScale = 2f;
            int n = dir.stations.Length;
            L.AppendLine("start stations=" + n);

            yield return Arrival(0);
            bool skipTested = false, backTested = false;
            for (int k = 0; k < n - 1; k++)
            {
                var a = dir.stations[k]; var b = dir.stations[k + 1];
                float ts = Time.time;
                dir.SimStep();
                yield return null;
                if (!dir.InTransit) { L.AppendLine("WARN no transit " + a.id + ">" + b.id); }
                // 途中截图：走到 1/3、2/3 时
                float est = TourDirector.PathLen(dir.legs[k].gpts) / Mathf.Clamp(TourDirector.PathLen(dir.legs[k].gpts) / 20f, 1f, dir.maxSpeed);
                bool skip = !skipTested && k == 2;
                int mid = 0;
                while (dir.InTransit)
                {
                    float el = Time.time - ts;
                    if (mid == 0 && el > est * 0.35f) { Shot(k + 1, b.id, "途中1"); mid++; if (skip) { dir.SimStep(); skipTested = true; L.AppendLine("TEST 过渡中按 A → 直接到站 " + b.id); } }
                    else if (mid == 1 && el > est * 0.7f) { Shot(k + 1, b.id, "途中2"); mid++; }
                    if (el > est * 3f + 30f) { L.AppendLine("FAIL transit timeout " + a.id + ">" + b.id); errors++; break; }
                    yield return null;
                }
                L.AppendLine("TRANSIT " + a.id + ">" + b.id + " " + (Time.time - ts).ToString("0.0") + "s (game) guide=" + dir.legs[k].guide);
                yield return Arrival(k + 1);
                if (!backTested && k + 1 == 4)
                {
                    tv.onStep(k);   // B：上一站
                    yield return new WaitForSeconds(1.5f);
                    L.AppendLine("TEST B 上一站 → cur=" + dir.stations[dir.Cur].id + (dir.Cur == k ? " OK" : " BAD"));
                    if (dir.Cur != k) errors++;
                    Shot(k, dir.stations[k].id, "按B回来");
                    tv.onStep(k + 1); yield return null;   // 再按 A 正常走过去（不截图）
                    while (dir.InTransit) yield return null;
                    yield return new WaitForSeconds(3f);
                    backTested = true;
                }
            }
            yield return new WaitForSeconds(7f);
            L.AppendLine("ended=" + dir.Ended);
            Shot(n, "END", "结束页");
            dir.SimStep(); yield return new WaitForSeconds(2f);
            L.AppendLine("TEST 最后 A 从头再来 → cur=" + dir.Cur + (dir.Cur == 0 ? " OK" : " BAD"));
            if (dir.Cur != 0) errors++;
            Finish();
        }

        IEnumerator Arrival(int k)
        {
            var st = dir.stations[k];
            yield return new WaitForSeconds(1.6f);
            Shot(k, st.id, "到站");
            yield return new WaitForSeconds(5.5f);
            Shot(k, st.id, "站定");
            if (Views.TryGetValue(st.id, out var vs)) foreach (var v in vs) ViewShot(k, st, v);
            var head = tv.view.transform;
            float dv = Flat(head.position - st.pos).magnitude;
            var g = dir.GuideNow;
            string gs = g ? (g.name + " active=" + g.gameObject.activeInHierarchy + " d_spot=" + Flat(g.transform.position - st.guideSpot).magnitude.ToString("0.00") + " dy=" + (g.transform.position.y - st.guideSpot.y).ToString("0.00")) : "none";
            if (g && (st.id == "S4" || st.id == "S5"))
            {
                var gp = g.transform.position; var side = g.transform.right * 1.1f + g.transform.forward * 0.5f;
                var e1 = gp + side + Vector3.up * 0.55f; Shot(k, st.id, "狗近景", e1, Quaternion.LookRotation(gp + Vector3.up * 0.3f - e1));
                L.AppendLine("DOG " + st.id + " pos=" + gp.ToString("F2") + " fwd=" + g.transform.forward.ToString("F2"));
            }
            int shown = 0; foreach (var p in dir.GetComponentsInChildren<TourProp>(false)) shown++;
            L.AppendLine("ARRIVE " + st.id + " viewer_d=" + dv.ToString("0.00") + " eye_y=" + (head.position.y - st.pos.y).ToString("0.00") + " guide " + gs + " props_shown=" + shown);
            if (dv > 0.3f) { L.AppendLine("WARN viewer off station"); }
        }

        // 装点总览：到这些站时额外从固定机位各拍一张（名字, 眼睛x,z, 看向x,z）
        struct View { public string n; public float ex, ez, lx, lz, eh, lh; public View(string n, float ex, float ez, float lx, float lz, float eh = 1.6f, float lh = 0.9f) { this.n = n; this.ex = ex; this.ez = ez; this.lx = lx; this.lz = lz; this.eh = eh; this.lh = lh; } }
        static readonly Dictionary<string, View[]> Views = new Dictionary<string, View[]>
        {
            { "S1-3", new[] { new View("门厅西间茶铺", -14.2f, -13.9f, -17.3f, -11.3f), new View("茶铺_西墙柜", -15.6f, -11.0f, -19.0f, -12.4f) } },
            { "S1-4", new[] { new View("账房_正墙", 7.4f, -7.9f, 7.4f, -2.4f), new View("账房_西柜台", 8.7f, -6.6f, 5.5f, -4.6f), new View("账房_东茶仓", 6.1f, -7.0f, 9.3f, -5.0f), new View("账房_西北衣柜", 8.9f, -5.2f, 5.6f, -1.5f) } },
            { "S1-5", new[] { new View("制茶院北晒青", 9.6f, -15.6f, 6.8f, -10.4f), new View("制茶院南摊晾", 8.6f, -12.4f, 6.0f, -17.0f), new View("制茶院东南茶青", 9.8f, -13.2f, 13.3f, -16.9f), new View("制茶院_秤台", 10.0f, -15.6f, 12.3f, -13.3f) } },
            { "S2-1", new[] { new View("喜堂", -0.6f, 15.0f, -0.6f, 20.6f), new View("喜堂_东墙", -1.6f, 16.4f, 2.2f, 17.2f), new View("天井_向南", -12.5f, 7.0f, -12.5f, -4.5f, 1.6f, 2.2f), new View("天井_向北", -12.5f, -7.4f, -12.3f, 6.0f, 1.6f, 2.2f),
                              new View("天井_仰望", -10.0f, -6.6f, -12.2f, 0.5f, 1.4f, 5.5f), new View("天井_西南角", -17.8f, -7.4f, -9.0f, 4.0f, 1.6f, 2.6f),
                              new View("天井西门红绸", -15.5f, -0.4f, -21.0f, -0.3f), new View("西厢小院_向南屋", -24.3f, 3.5f, -24.3f, -8.5f), new View("南屋送嫁", -25.6f, -9.7f, -22.6f, -13.6f),
                              new View("门厅天井_喜", -12.75f, -14.0f, -12.75f, -9.0f), new View("制茶院_喜", 9.4f, -17.5f, 9.4f, -9.4f, 1.6f, 2.6f), new View("闺房_正墙", -24.3f, -9.9f, -24.3f, -18.0f), new View("闺房_衣柜", -25.6f, -12.0f, -22.4f, -15.7f), new View("闺房_柜中红伞", -23.4f, -15.6f, -21.9f, -15.6f, 1.25f, 0.85f), new View("喜堂_红毯", -0.6f, 14.35f, -0.6f, 18.2f, 1.7f, 0.0f), new View("闺房_西墙", -23.0f, -12.2f, -26.8f, -16.0f), new View("西厢小院_向北屋", -24.3f, -4.0f, -24.3f, 8.0f) } },
            { "S5", new[] { new View("中庭_檐下案", -7.6f, 5.0f, -7.7f, 9.6f) } },
        };

        void ViewShot(int k, TourStation st, View v)
        {
            float y0 = st.pos.y + 1.5f;
            float fy = Physics.Raycast(new Vector3(v.ex, y0, v.ez), Vector3.down, out var h, 6f) ? h.point.y : st.pos.y;
            float ly = Physics.Raycast(new Vector3(v.lx, y0, v.lz), Vector3.down, out var h2, 6f) ? h2.point.y : fy;
            var eye = new Vector3(v.ex, fy + v.eh, v.ez);
            var look = new Vector3(v.lx, ly + v.lh, v.lz);
            Shot(k, st.id, "总览_" + v.n, eye, Quaternion.LookRotation(look - eye));
            if (v.n == "喜堂_红毯") { var cg = GameObject.Find("红毯·喜堂"); L.AppendLine("DIAG 红毯·喜堂 " + (cg ? ("active=" + cg.activeInHierarchy + " pos=" + cg.transform.position.ToString("F2") + " r=" + (cg.GetComponentInChildren<Renderer>(true) ? cg.GetComponentInChildren<Renderer>(true).enabled + "/" + cg.GetComponentInChildren<Renderer>(true).bounds.ToString("F2") : "none")) : "NOTFOUND") + " eye=" + eye.ToString("F2")); }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void Shot(int k, string id, string tag) { var head = tv.view.transform; Shot(k, id, tag, head.position, head.rotation); }
        void Shot(int k, string id, string tag, Vector3 pos, Quaternion rot)
        {
            shotCam.transform.SetPositionAndRotation(pos, rot);
            shotCam.targetTexture = rt; shotCam.Render(); shotCam.targetTexture = null;
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            var file = (++shotN).ToString("000") + "_" + k.ToString("00") + "_" + id + "_" + tag + ".jpg";
            File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToJPG(80));
            Destroy(tex);
        }

        void Finish()
        {
            Time.timeScale = 1f;
            L.AppendLine("SUMMARY errors=" + errors + " stuck=" + stuck + " shots=" + shotN);
            File.WriteAllText(Path.Combine(outDir, "sim_log.txt"), L.ToString(), new UTF8Encoding(false));
            if (rt) rt.Release();
            if (Application.isBatchMode) EditorApplication.Exit(errors > 0 ? 3 : 0); else EditorApplication.ExitPlaymode();
        }
    }
}
#endif
