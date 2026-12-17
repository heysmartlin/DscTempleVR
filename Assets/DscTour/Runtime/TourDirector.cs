// 导览总控（12-11 新路线）：接管 TempleVR 的站位，按时刻换布景、换带路动物、换站过渡。
//   头显（TempleVR 开着）：A 下一站 → 祠堂暗 20%、地上光点、终点光圈，带路动物在前面走，客人每秒往前"跳"到它身后 1.8 m（只平移不转向）；
//                          过渡中再按 A = 直接到站；B = 上一站（直接到）；最后一站按 A = 从头再来。
//   实地模式（FieldMode）：导览让路——从实地入口启动就不启动；中途进实地则暂停，旧内容和借来的公鸡原样还回去，退出实地后回到原站。
//   换时刻：过渡页（剧本原文：年份 / 时刻名 / 身份），布景只在客人看不见时切换（脚本 v2 第 5.11 条），③ 进门 1 秒水汽。
//   测试 / 模拟（DscLaunch.Test、FieldSimRunner）在场时整套不启用，场景照旧。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dsc.Tour
{
    [Serializable] public class TourMoment
    {
        public string key, year, title, who, hint;
    }

    [Serializable] public class TourStation
    {
        public string id, beat;            // beat 只给验收看，不显示
        public int moment;
        public Vector3 pos;                // 客人站位（地面）
        public float face;                 // 北 = 0 顺时针
        public Vector3 guideSpot;          // 带路动物到站后待的位置
        public float guideYaw;
        public string act;                 // look / crow / circle / sit
        public Vector3 actCenter;
    }

    [Serializable] public class TourLeg
    {
        public Vector3[] pts;              // 客人走的路（地面点，0.5 m 一个）
        public Vector3[] gpts;             // 带路动物走的路（从本站 guideSpot 到下一站 guideSpot）
        public int guide;                  // 0 公鸡 1 白鹭 2 狗
        public float mistAt = -1f;         // 沿客人路径多少米处过"水汽"门（-1 没有）
        public float[] cross;              // 封闭屋子的"门"：沿客人路径的距离（这里没有门洞，过门 = 渐黑/渐白一下把人挪进去）
        public float[] gcross;             // 同一道门沿带路动物路径的距离
        public bool[] crossMist;           // 这道门用水汽（白）还是渐黑
        public float[] crossEnd, gcrossEnd; // 过渡的终点（门 = 起点；隔墙不连通的一段 = 对面那头）
        public float[] gskipFrom, gskipTo;  // 只有带路动物路线上不通的一段：动物自己悄悄跳过
    }

    [DefaultExecutionOrder(50)]
    public class TourDirector : MonoBehaviour
    {
        public TempleVR tv;
        public TourFx fx;
        public TourGuide[] guides = new TourGuide[3];
        [Tooltip("guides[0] 空着时，运行时借场景里这个名字的公鸡带路")] public string roosterName = "公鸡";
        public TourMoment[] moments;
        public TourStation[] stations;
        public TourLeg[] legs;
        [Tooltip("导览开着时藏起来的旧内容（按名字找，只关渲染器不停物体，退出 / 进实地时还原）")]
        public string[] hideNames = { "S2_婚礼摆件_1210", "线稿家具（落位json）", "线稿祠堂道具" };
        public float hopEvery = 1f, hopBehind = 1.8f;
        [Tooltip("头显带路最快 m/s（长路按 20 秒走完提速，不超过这个）")] public float maxSpeed = 1.5f;
        public string endYear = "", endTitle = "导览结束", endSub = "", endHint = "按 A 从头再来";

        // 运行态
        public int Cur => cur;
        public bool InTransit => transit != null;
        public bool Running => running;
        public bool Ended => ended;
        public string LastEvent = "";

        Transform head; Camera cam;
        int cur = -1, curMoment = -1, transitTo = -1;
        bool running, ended, paused;
        Coroutine transit, arrive;
        readonly Dictionary<Renderer, bool> orig = new Dictionary<Renderer, bool>();   // 旧内容渲染器原本开没开（只记第一次）

        class Item { public GameObject go; public int moment; public Bounds b; }
        readonly List<Item> items = new List<Item>();
        // 看不见时再做的事（换布景 / 换带路动物）
        class Pending { public Vector3 at; public float r; public Action act; public string key; }
        readonly List<Pending> pend = new List<Pending>();
        Plane[] planes = new Plane[6];

        // ———————————————— 启动 ————————————————
        IEnumerator Start()
        {
            yield return null;   // 等 GateAddLoader / FieldMode / 测试脚本都起来
            bool sim = false;
#if UNITY_EDITOR
            sim = FindObjectOfType<FieldSimRunner>() != null;
#endif
            if (DscLaunch.Test != null || DscLaunch.Mode == "field" || FieldMode.Active || sim)
            {
                Debug.Log("DSC_TOUR off (test/sim/field)");
                SetTourVisible(false); enabled = false; yield break;
            }
            if (!tv) tv = FindObjectOfType<TempleVR>();
            if (!tv || stations == null || stations.Length == 0) { Debug.Log("DSC_TOUR off (no TempleVR / no data)"); SetTourVisible(false); enabled = false; yield break; }
            cam = tv.view; head = cam.transform;
            if (!guides[0]) guides[0] = BorrowRooster();
            if (!guides[0]) { Debug.Log("DSC_TOUR off (no rooster)"); SetTourVisible(false); enabled = false; yield break; }
            CollectItems();
            TakeOver();
            fx.Init(head);
            foreach (var g in guides) if (g) g.Hide();
            running = true;
            JumpTo(0, true);
            Debug.Log("DSC_TOUR start stations=" + stations.Length + " legs=" + legs.Length);
        }

        void SetTourVisible(bool on) { foreach (Transform c in transform) c.gameObject.SetActive(on); }

        // 场景里现成的公鸡（不另造第二只）；导览结束 / 进实地时 Release 原样还回去
        TourGuide BorrowRooster()
        {
            foreach (var b in FindObjectsOfType<Dsc.Birds.BirdBrain>(true))
            {
                if (b.name != roosterName || b.transform.IsChildOf(transform)) continue;
                var g = b.GetComponent<TourGuide>(); if (!g) g = b.gameObject.AddComponent<TourGuide>();
                g.kind = TourGuide.Kind.Rooster; g.walkSpeed = 0.6f; g.vrSpeed = 1.0f;
                return g;
            }
            return null;
        }

        void CollectItems()
        {
            items.Clear();
            foreach (var p in GetComponentsInChildren<TourProp>(true))
            {
                var it = new Item { go = p.gameObject, moment = p.moment };
                bool had = p.hasBounds; if (had) it.b = p.bounds;
                if (!had) foreach (var r in p.GetComponentsInChildren<Renderer>(true)) { if (!had) { it.b = r.bounds; had = true; } else it.b.Encapsulate(r.bounds); }
                if (!had) it.b = new Bounds(p.transform.position, Vector3.one);
                items.Add(it);
            }
        }

        void TakeOver()
        {
            if (tv.pvs != null) foreach (var g in tv.pvs) if (g) g.SetActive(false);
            if (tv.figures != null) foreach (var g in tv.figures) if (g) g.SetActive(false);
            tv.pvs = new GameObject[0]; tv.figures = new GameObject[0];
            int n = stations.Length;
            tv.ids = new string[n]; tv.stationPos = new Vector3[n]; tv.stationFace = new float[n];
            for (int i = 0; i < n; i++) { tv.ids[i] = stations[i].id; tv.stationPos[i] = stations[i].pos; tv.stationFace[i] = stations[i].face; }
            tv.onStep = OnStep;
            HideOld();
        }

        void HideOld()
        {
            var want = new HashSet<string>(hideNames);
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                var sc = SceneManager.GetSceneAt(s); if (!sc.isLoaded) continue;
                foreach (var root in sc.GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (!want.Contains(t.name) || t.IsChildOf(transform)) continue;
                        foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { if (!orig.ContainsKey(r)) orig[r] = r.enabled; r.enabled = false; }
                    }
            }
            Debug.Log("DSC_TOUR hide old " + orig.Count);
        }

        // all=false（进实地）：只还 FieldMode 在透视里要显示的那几组，其余它自己关着、退出时按它的快照恢复
        void RestoreOld(bool all) { foreach (var kv in orig) if (kv.Key && (all || FieldKeeps(kv.Key.transform))) kv.Key.enabled = kv.Value; }

        static bool FieldKeeps(Transform t)   // 同 FieldMode.Keep
        {
            for (var p = t; p; p = p.parent) { var n = p.name; if (n == "正门鸡鸭群" || n == "线稿祠堂道具" || n == "公鸡" || n.StartsWith("Field")) return true; }
            return false;
        }

        void OnDestroy()
        {
            if (!running) return;
            RestoreOld(true);
            foreach (var g in guides) if (g) g.Release();
            if (tv && tv.onStep == (Func<int, bool>)OnStep) tv.onStep = null;
        }

        // ———————————————— 按键（TempleVR 的 A / B / N 先问这里） ————————————————
        bool OnStep(int next)
        {
            if (!running || paused) return false;
            if (transit != null) { FinishTransitNow(); return true; }
            if (ended || next == 0 && cur == stations.Length - 1) { JumpTo(0, true); return true; }
            if (next == cur + 1) { transit = StartCoroutine(VrTransit(cur, next)); return true; }
            JumpTo(next, false);
            return true;
        }

        // ———————————————— 直接到站（开头 / 上一站 / 从头再来） ————————————————
        public void JumpTo(int k, bool forceCard)
        {
            if (transit != null) { StopCoroutine(transit); transit = null; }
            if (arrive != null) { StopCoroutine(arrive); arrive = null; }
            pend.Clear();
            ended = false;
            foreach (var g in guides) if (g) g.StopLead();
            bool momentChanged = stations[k].moment != curMoment;
            tv.Go(k);
            ApplyMoment(stations[k].moment, true);
            // 该站该有的带路动物：领进来的那只放到待命点；要换动物的站，下一只也放好
            for (int i = 0; i < guides.Length; i++) if (guides[i]) guides[i].Hide();
            var gi = GuideAt(k); var st = stations[k];
            guides[gi].Place(st.guideSpot, st.guideYaw);
            PrePlaceNext(k, true);
            cur = k;
            arrive = StartCoroutine(Arrive(k, forceCard || momentChanged));
        }

        int GuideAt(int k) => k == 0 ? legs[0].guide : legs[Mathf.Min(k, legs.Length) - 1].guide;
        int GuideOut(int k) => k < legs.Length ? legs[k].guide : -1;

        // 要换带路动物的站：下一只先放在下一段路上约 3 m 处（看不见时才放）
        void PrePlaceNext(int k, bool now)
        {
            int go = GuideOut(k), here = GuideAt(k);
            if (go < 0 || go == here || !guides[go]) return;
            var leg = legs[k];
            var g = guides[go];
            float d = 0f; for (int i = 1; i < leg.gpts.Length && d < 3f; i++) d += Flat(leg.gpts[i] - leg.gpts[i - 1]).magnitude;
            var p = PathAt(leg.gpts, Mathf.Min(3f, d));
            var back = Flat(stations[k].pos - p); float yaw = back.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(back).eulerAngles.y : 0f;
            if (now) g.Place(p, yaw);
            else Later("guide" + go, p, 1f, () => g.Place(p, yaw));
        }

        // ———————————————— 到站 ————————————————
        IEnumerator Arrive(int k, bool card)
        {
            cur = k; var st = stations[k];
            LastEvent = "arrive " + st.id;
            Debug.Log("DSC_TOUR arrive " + st.id + " (" + st.beat + ")");
            fx.SetDim(false); fx.HideDots(); fx.ShowRing(st.pos);
            ApplyMoment(st.moment, false);
            if (card && st.moment >= 0 && st.moment < moments.Length)
            {
                var m = moments[st.moment];
                StartCoroutine(fx.Card(m.year, m.title, m.who, m.hint));
            }
            // 领进来的那只朝客人做到站动作
            var g = guides[GuideAt(k)];
            if (g && g.gameObject.activeInHierarchy) yield return g.Act(st.act, st.actCenter, head);
            yield return new WaitForSeconds(2.5f);
            fx.HideRing();
            // 别的动物（上一时刻的）看不见了就收起来
            for (int i = 0; i < guides.Length; i++)
            {
                if (!guides[i] || i == GuideAt(k) || i == GuideOut(k) || !guides[i].gameObject.activeSelf) continue;
                var gg = guides[i]; Later("guide" + i, gg.transform.position, 1f, gg.Hide);
            }
            if (k == stations.Length - 1)
            {
                yield return new WaitForSeconds(6f);
                ended = true;
                StartCoroutine(fx.Card(endYear, endTitle, endSub, endHint, 4f));
            }
            arrive = null;
        }

        // ———————————————— 头显：跟着动物一跳一跳往前 ————————————————
        IEnumerator VrTransit(int a, int b)
        {
            if (arrive != null) { StopCoroutine(arrive); arrive = null; }
            transitTo = b;
            var leg = legs[a]; var g = guides[leg.guide];
            LastEvent = "transit " + stations[a].id + "→" + stations[b].id;
            Debug.Log("DSC_TOUR " + LastEvent + " guide=" + g.kind + " len=" + PathLen(leg.pts).ToString("0.0"));
            RunPendingFor("guide" + leg.guide);                       // 还没放好的带路动物，现在必须放
            if (!g.gameObject.activeSelf) g.Place(leg.gpts[0], stations[a].guideYaw);
            fx.SetDim(true); fx.ShowDots(leg.pts); fx.ShowRing(stations[b].pos);
            if (stations[b].moment != curMoment) RequestMoment(stations[b].moment);
            float spd = Mathf.Clamp(PathLen(leg.gpts) / 20f, g.vrSpeed, maxSpeed);   // 长路走快些，单段不超过约 20 秒
            g.Lead(leg.gpts, spd, null, 0f);
            g.skipFrom = leg.gskipFrom; g.skipTo = leg.gskipTo;

            float total = PathLen(leg.pts), sHop = 0f, tHop = Time.time;
            int nCross = leg.cross != null && leg.gcross != null ? Mathf.Min(leg.cross.Length, leg.gcross.Length) : 0, ci = 0;
            float limit = Time.time + PathLen(leg.gpts) / Mathf.Max(0.2f, spd) * 2f + 10f + nCross * 6f;
            g.gateLook = head;
            g.gate = nCross > 0 ? leg.gcross[0] : -1f;
            bool misted = false;
            float gateT = -1f;
            while (true)
            {
                // 封闭门：动物先到门前停下回头，客人跟到门前 → 渐黑（白）→ 人和动物一起挪进门里 → 亮
                if (ci < nCross && g.AtGate)
                {
                    if (gateT < 0f) gateT = Time.time;
                    float want0 = leg.cross[ci] - 0.9f;
                    if (sHop < want0 - 0.3f && Time.time - tHop >= hopEvery) { sHop = Mathf.Max(sHop, want0); PlaceViewer(PathAt(leg.pts, sHop)); tHop = Time.time; }
                    if (sHop >= want0 - 0.3f && Time.time - gateT > 1.2f)
                    {
                        bool m = leg.crossMist != null && ci < leg.crossMist.Length && leg.crossMist[ci];
                        Debug.Log("DSC_TOUR door " + (ci + 1) + "/" + nCross + (m ? " mist" : " dark"));
                        fx.Door(true, m);
                        while (!fx.DoorClosed) yield return null;
                        for (int pi = pend.Count - 1; pi >= 0; pi--) if (pend[pi].key.StartsWith("item")) { var pa = pend[pi].act; pend.RemoveAt(pi); pa(); }   // 黑场里把待换的布置一次换完（喜堂红毯这类一直在视野里的）
                        float ge = leg.gcrossEnd != null && ci < leg.gcrossEnd.Length ? leg.gcrossEnd[ci] : leg.gcross[ci];
                        float ce = leg.crossEnd != null && ci < leg.crossEnd.Length ? leg.crossEnd[ci] : leg.cross[ci];
                        g.JumpTo(ge + 1.0f);
                        sHop = Mathf.Min(total, ce + 0.9f); PlaceViewer(PathAt(leg.pts, sHop));
                        ci++; g.gate = ci < nCross ? leg.gcross[ci] : -1f; gateT = -1f;
                        yield return new WaitForSeconds(m ? 0.5f : 0.25f);
                        fx.Door(false, m); tHop = Time.time;
                    }
                    if (Time.time > limit) break;
                    yield return null; continue;
                }
                float sg = ProjectOn(leg.pts, g.transform.position);
                bool done = !g.Leading;
                if (Time.time - tHop >= hopEvery || done)
                {
                    float want = done ? total : Mathf.Max(sHop, sg - hopBehind);
                    if (want - sHop > 0.4f || done)
                    {
                        if (!misted && leg.mistAt >= 0f && sHop < leg.mistAt && want >= leg.mistAt) { fx.Mist(); misted = true; yield return new WaitForSeconds(0.45f); }
                        sHop = want; PlaceViewer(PathAt(leg.pts, sHop));
                    }
                    tHop = Time.time;
                }
                if (done || Time.time > limit) break;
                yield return null;
            }
            g.StopLead(); g.gate = -1f; g.skipFrom = g.skipTo = null;
            if (!fx.DoorOpen) fx.Door(false, false);
            transit = null; transitTo = -1;
            tv.Go(b);
            PrePlaceNext(b, false);
            arrive = StartCoroutine(Arrive(b, stations[b].moment != stations[a].moment));
        }

        void FinishTransitNow()
        {
            int b = transitTo, a = cur;
            if (transit != null) StopCoroutine(transit);
            transit = null; transitTo = -1;
            if (b < 0) return;
            var leg = legs[a]; var g = guides[leg.guide];
            g.StopLead(); g.gate = -1f; g.skipFrom = g.skipTo = null;
            g.Teleport(stations[b].guideSpot, stations[b].guideYaw);
            bool anyMist = leg.mistAt >= 0f; if (leg.crossMist != null) foreach (var cm in leg.crossMist) anyMist |= cm;
            if (!fx.DoorOpen) fx.Door(false, false);
            if (anyMist) fx.Mist();
            if (stations[b].moment != curMoment || pend.Exists(p => p.key.StartsWith("item"))) ApplyMoment(stations[b].moment, true);
            tv.Go(b);
            PrePlaceNext(b, false);
            arrive = StartCoroutine(Arrive(b, stations[b].moment != stations[a].moment));
        }

        // 把头（水平）放到 p 上；只平移不转向；高度按 TempleVR.Go 的规则
        void PlaceViewer(Vector3 p)
        {
            var rig = tv.transform;
            var o = head.position - rig.position;
            float hy = head.localPosition.y;
            rig.position = new Vector3(p.x - o.x, p.y + (hy < .5f ? 1.6f : 0f), p.z - o.z);
        }

        // ———————————————— 换布景（看不见时才换） ————————————————
        void RequestMoment(int m)
        {
            curMoment = m;
            foreach (var it in items)
            {
                bool want = it.moment == m || it.moment < 0;
                if (it.go.activeSelf == want) continue;
                var x = it; Later("item" + it.go.GetInstanceID(), it.b.center, it.b.extents.magnitude, () => Show(x, want));
            }
        }

        void ApplyMoment(int m, bool now)
        {
            if (!now) { if (m != curMoment) RequestMoment(m); return; }
            curMoment = m;
            pend.RemoveAll(p => p.key.StartsWith("item"));
            foreach (var it in items) Show(it, it.moment == m || it.moment < 0);
        }

        void Show(Item it, bool on) { it.go.SetActive(on); }

        void Later(string key, Vector3 at, float r, Action act)
        {
            pend.RemoveAll(p => p.key == key);
            pend.Add(new Pending { key = key, at = at, r = r, act = act });
        }

        void RunPendingFor(string key)
        {
            for (int i = pend.Count - 1; i >= 0; i--) if (pend[i].key == key) { var a = pend[i].act; pend.RemoveAt(i); a(); }
        }

        bool Visible(Vector3 c, float r)
        {
            if (!cam) return false;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            // 头显视场比中心相机宽，再放宽 1 m
            return GeometryUtility.TestPlanesAABB(planes, new Bounds(c, Vector3.one * (r + 1f) * 2f));
        }

        // ———————————————— 每帧 ————————————————
        void Update()
        {
            if (!running) return;
            if (FieldMode.Active != paused) { if (FieldMode.Active) Pause(); else Resume(); }
            if (paused) return;
            for (int i = pend.Count - 1; i >= 0; i--)
            {
                if (i >= pend.Count) continue;
                var p = pend[i];
                if (Visible(p.at, p.r)) continue;
                pend.RemoveAt(i); p.act();
            }
        }

        // 进实地：停下导览，旧内容、借来的公鸡原样还回去，导览自己的东西全收起
        void Pause()
        {
            paused = true;
            Debug.Log("DSC_TOUR pause (field)");
            if (transit != null) { StopCoroutine(transit); transit = null; transitTo = -1; }
            if (arrive != null) { StopCoroutine(arrive); arrive = null; }
            StopAllCoroutines(); pend.Clear();
            foreach (var g in guides) if (g) g.Release();
            RestoreOld(false);
            fx.ResetAll();
            SetTourVisible(false);
        }

        void Resume()
        {
            paused = false;
            Debug.Log("DSC_TOUR resume");
            SetTourVisible(true);
            HideOld();
            curMoment = -1;
            JumpTo(Mathf.Clamp(cur, 0, stations.Length - 1), false);
        }

        // ———————————————— 工具 ————————————————
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        public static float PathLen(Vector3[] p) { float d = 0; for (int i = 1; i < p.Length; i++) d += Flat(p[i] - p[i - 1]).magnitude; return d; }
        public static Vector3 PathAt(Vector3[] p, float d)
        {
            if (p.Length == 1 || d <= 0f) return p[0];
            for (int i = 1; i < p.Length; i++)
            {
                float L = Flat(p[i] - p[i - 1]).magnitude;
                if (d <= L) return Vector3.Lerp(p[i - 1], p[i], d / Mathf.Max(1e-4f, L));
                d -= L;
            }
            return p[p.Length - 1];
        }
        public static float ProjectOn(Vector3[] p, Vector3 x)
        {
            float best = 0f, bd = float.MaxValue, acc = 0f;
            for (int i = 1; i < p.Length; i++)
            {
                var a = Flat(p[i - 1]); var ab = Flat(p[i]) - a; float L = ab.magnitude;
                float t = L < 1e-4f ? 0f : Mathf.Clamp01(Vector3.Dot(Flat(x) - a, ab) / (L * L));
                float e = (Flat(x) - (a + ab * t)).sqrMagnitude;
                if (e < bd) { bd = e; best = acc + t * L; }
                acc += L;
            }
            return best;
        }

        // 编辑器模拟用
        public void SimStep() { if (tv) OnStep((cur + 1) % stations.Length); }
        public TourGuide GuideNow => guides[transit != null ? legs[cur].guide : GuideAt(Mathf.Max(0, cur))];
    }
}
