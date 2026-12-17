// 少年世昌教客人打算盘（12-16）：在 WD10 账房柜台上、客人那把算盘的左手边再摆一把算盘，世昌14（DSC_C01）站在它后面，
// 挂 DscAbacusFinger（按口诀拨珠）+ DscAbacusTeacher（念 SPY001–047、示范、比赛）。
//   Attach：DscInteractBind 绑完 WD10 算盘小游戏后调（重建场景时自动带上）；
//   Batch：打开 Temple_摆放_1213 → 重新装一遍 → 存场景 → 编辑器逐帧模拟五关（客人自动答题）→ 出图 + 台词时刻表（离线混音）。
//   -executeMethod DscAbacusTeacherInstall.Batch
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Interact;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DscAbacusTeacherInstall
{
    const string R = "Assets/DscInteract/";
    const string Scene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    const string CharFbx = "Assets/DscZouwei/DSC/DSC_C01.fbx";
    const string IdleClip = "HL-EP05-S0067-C1";
    const string SpySrc = @"C:\3DProjects\DengShichang\算盘教学_世昌配音_20261215";
    const string W = @"C:\dsc_work\abacus_teach";
    public const string RootName = "WD10_世昌教算盘";
    static readonly List<string> L = new List<string>();
    static Action<string> log = s => { L.Add(s); Debug.Log("[TEACH] " + s); };

    [Serializable] class JLine { public string no, sec, when, text, file; public float dur; }
    [Serializable] class JSpy { public string voice; public JLine[] lines; }
    [Serializable] class JMat { public string name, tex; public float r, g, b, a; }
    [Serializable] class JMats { public JMat[] mats; }

    static Bounds Bnd(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer) && !(r is LineRenderer)).ToArray();
        if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
    static Transform F(Transform root, string n) { foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == n) return c; return null; }
    static float Ext(Bounds b, Vector3 dir) => Mathf.Abs(b.extents.x * dir.x) + Mathf.Abs(b.extents.y * dir.y) + Mathf.Abs(b.extents.z * dir.z);

    // ---------- 配音资源 ----------
    static List<(string no, string text, AudioClip clip)> Spy()
    {
        var js = JsonUtility.FromJson<JSpy>(File.ReadAllText(Path.Combine(SpySrc, "配音清单.json"), Encoding.UTF8));
        var dstA = R + "Audio/SPY_世昌教算盘/"; var dstK = R + "Audio/SPY_口诀/";
        Directory.CreateDirectory(dstA); Directory.CreateDirectory(dstK);
        var outp = new List<(string, string, string)>();
        foreach (var l in js.lines)
        {
            int no = int.Parse(l.no.Substring(3)); var src = Path.Combine(SpySrc, "wav", l.file); if (!File.Exists(src)) { log("WARN 缺配音 " + l.file); continue; }
            var dst = (no >= 48 ? dstK : dstA) + l.file; if (!File.Exists(dst)) File.Copy(src, dst);
            outp.Add((l.no, l.text, dst));
        }
        AssetDatabase.Refresh();
        return outp.Select(x => (x.Item1, x.Item2, AssetDatabase.LoadAssetAtPath<AudioClip>(x.Item3))).ToList();
    }

    // ---------- 世昌的材质（走位用的同一套：DSC/Mat/C01） ----------
    static void Dress(GameObject model)
    {
        var jp = "Assets/DscZouwei/DSC/DSC_C01.mat.json"; if (!File.Exists(jp)) { log("WARN 没有材质表"); return; }
        var jm = JsonUtility.FromJson<JMats>(File.ReadAllText(jp)); var map = new Dictionary<string, Material>();
        foreach (var m in jm.mats)
        {
            var safe = new string(m.name.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_').ToArray());
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/DscZouwei/DSC/Mat/C01/" + safe + ".mat"); if (mat) map[m.name] = mat;
        }
        string Base(string n) { int i = n.LastIndexOf('.'); return i > 0 && int.TryParse(n.Substring(i + 1), out _) ? n.Substring(0, i) : n; }
        int ok = 0, miss = 0;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name.Contains("碰撞")) { r.enabled = false; continue; }
            var ms = r.sharedMaterials;
            for (int k = 0; k < ms.Length; k++)
            {
                if (!ms[k]) continue; var n = ms[k].name;
                if (map.TryGetValue(n, out var nm) || map.TryGetValue(Base(n), out nm)) { ms[k] = nm; ok++; }
                else { var hit = map.Keys.FirstOrDefault(k2 => Base(k2) == Base(n)); if (hit != null) { ms[k] = map[hit]; ok++; } else miss++; }
            }
            r.sharedMaterials = ms;
        }
        log("世昌材质换上 " + ok + "，没对上 " + miss);
    }
    static AnimationClip Idle() => AssetDatabase.LoadAllAssetsAtPath(CharFbx).OfType<AnimationClip>().FirstOrDefault(c => c.name == IdleClip);
    static RuntimeAnimatorController IdleController(AnimationClip clip)
    {
        var path = R + "Anim/世昌14_站立.controller"; Directory.CreateDirectory(R + "Anim");
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (!ac) { ac = AnimatorController.CreateAnimatorControllerAtPath(path); }
        var sm = ac.layers[0].stateMachine; foreach (var st in sm.states.ToArray()) sm.RemoveState(st.state);
        var s = sm.AddState("站立"); s.motion = clip; sm.defaultState = s;
        EditorUtility.SetDirty(ac); AssetDatabase.SaveAssets();
        return ac;
    }

    /// <summary>装世昌（可重复调：先删旧的）。</summary>
    public static DscAbacusTeacher Attach(DscAbacusLesson lesson, DscTeaStocktake stock, Transform room, Action<string> logger = null)
    {
        if (logger != null) log = logger;
        if (!lesson || !lesson.abacus || !room) { log("WARN 世昌教算盘：没有算盘小游戏"); return null; }
        var old = room.Find(RootName); if (old) Object.DestroyImmediate(old.gameObject);
        var root = new GameObject(RootName); root.transform.SetParent(room, false);
        var ab = lesson.abacus; var abB = Bnd(ab.gameObject);
        // 客人站的一侧：算牌在算盘靠客人那边
        var front = lesson.cardRoot ? lesson.cardRoot.position - abB.center : -ab.transform.forward; front.y = 0; front.Normalize();
        var guestFwd = -front; var guestRight = Vector3.Cross(Vector3.up, guestFwd).normalized;
        // 柜台：算盘底下、面积最大的那件
        var probe = new Vector3(abB.center.x, abB.min.y - 0.02f, abB.center.z); Bounds counter = abB; float best = 0f;
        foreach (var r in room.GetComponentsInChildren<Renderer>(true))
        {
            if (r.transform.IsChildOf(ab.transform) || r.transform.IsChildOf(root.transform)) continue;
            var b = r.bounds; if (b.max.y < abB.min.y - 0.06f || b.max.y > abB.min.y + 0.04f) continue;
            if (probe.x < b.min.x || probe.x > b.max.x || probe.z < b.min.z || probe.z > b.max.z) continue;
            float area = b.size.x * b.size.z; if (area > best) { best = area; counter = b; }
        }
        float top = abB.min.y, hw = Ext(abB, guestRight), hd = Ext(abB, front);       // 算盘半宽、半深
        // 客人左手边、右手边：从客人算盘边到柜台头（或茶包摞）还空多少
        float Edge(Vector3 sd) => Vector3.Dot(counter.center - abB.center, sd) + Ext(counter, sd);
        float Room(Vector3 sd)
        {
            float edge = Edge(sd);
            foreach (var p in Object.FindObjectsOfType<DscTeaPack>())
            {
                var c = p.GetComponent<Collider>(); if (!c) continue; float d = Vector3.Dot(c.bounds.center - abB.center, sd) - Ext(c.bounds, sd);
                if (d > hw - 0.02f && d < edge) edge = d;
            }
            return edge - hw;
        }
        float roomL = Room(-guestRight), roomR = Room(guestRight); var side = roomL >= roomR ? -guestRight : guestRight; float roomS = Mathf.Max(roomL, roomR);
        Vector3 tCenter, dirT; string how;
        if (roomS >= 2f * hw + 0.10f)
        {   // 并排：两把算盘一字排开，世昌和客人并肩
            float gap = Mathf.Clamp(roomS - 2f * hw - 0.04f, 0.10f, 0.22f);
            tCenter = abB.center + side * (2f * hw + gap); dirT = guestFwd; how = $"并排（间隔 {gap:F2} m）";
        }
        else
        {   // 台面不够并排：世昌站柜台头，算盘横过来摆在柜台这一头（和客人成直角）
            tCenter = abB.center + side * (Edge(side) - 0.03f - hd);
            tCenter += front * Vector3.Dot(counter.center - tCenter, front);
            dirT = -side; how = $"柜台头（离客人算盘 {Edge(side) - 0.03f - 2f * hd - hw:F2} m）";
        }
        tCenter.y = abB.center.y;
        var rightT = Vector3.Cross(Vector3.up, dirT).normalized;
        log($"柜台 {counter.size.x:F2}×{counter.size.z:F2} 台面高 {top:F3}；客人左边空 {roomL:F2} m、右边空 {roomR:F2} m → 世昌在{(side == -guestRight ? "左" : "右")}手边，{how}");

        // 世昌的算盘：复制客人那把，不让客人指
        var tAbGo = Object.Instantiate(ab.gameObject, root.transform); tAbGo.name = "WD10_世昌的算盘";
        tAbGo.transform.SetPositionAndRotation(ab.transform.position + (tCenter - abB.center), ab.transform.rotation);
        foreach (var c in tAbGo.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        var tAb = tAbGo.GetComponent<DscAbacus>(); tAb.guestFlick = false; tAb.requireWindow = true; tAb.displayName = "世昌的算盘"; tAb.propId = "";
        tAb.onConfirm = new UnityEngine.Events.UnityEvent(); tAb.onIdle = new UnityEngine.Events.UnityEvent(); tAb.onGuestFlick = new UnityEngine.Events.UnityEvent();
        tAb.Init(); tAb.Clear(); foreach (var b in tAb.beads) { b.pos = b.active ? 1 : 0; b.t.localPosition = Vector3.Lerp(b.restLocal, b.activeLocal, b.pos); }
        {   // 上珠朝世昌前方
            var lo = tAb.beads.FirstOrDefault(x => x.col == 1 && !x.upper && x.order == 1); var up = tAb.beads.FirstOrDefault(x => x.col == 1 && x.upper && x.order == 1);
            if (lo != null && up != null)
            {
                var far = up.t.position - lo.t.position; far.y = 0;
                var rot = Quaternion.FromToRotation(far.normalized, dirT); var c0 = Bnd(tAbGo).center;
                tAbGo.transform.rotation = rot * tAbGo.transform.rotation; tAbGo.transform.position = c0 + rot * (tAbGo.transform.position - c0);
                tAbGo.transform.position += tCenter - Bnd(tAbGo).center;
            }
        }
        var tB = Bnd(tAbGo);

        // 世昌14
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharFbx); if (!prefab) { log("WARN 没有 " + CharFbx); return null; }
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform); model.name = "世昌14_C01";
        Dress(model);
        var tl = F(model.transform, "thigh_l"); var tr = F(model.transform, "thigh_r");
        var mFwd = tl && tr ? Vector3.Cross(tr.position - tl.position, Vector3.up) : model.transform.forward; mFwd.y = 0;
        model.transform.rotation = Quaternion.FromToRotation(mFwd.normalized, dirT) * model.transform.rotation;
        var feet = Bnd(model).min.y - model.transform.position.y;
        var pos = tCenter - dirT * (hd + 0.13f) + rightT * 0.07f; pos.y = counter.min.y - feet;
        model.transform.position = pos;
        var clip = Idle();
        if (clip)
        {
            var an = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            an.runtimeAnimatorController = IdleController(clip); an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }
        else log("WARN 没有站立动画 " + IdleClip + "（世昌会是 A 字站姿）");

        var head = F(model.transform, "head");
        var voice = (head ? head.gameObject : model).AddComponent<AudioSource>();
        voice.playOnAwake = false; voice.spatialBlend = 1f; voice.minDistance = 1.2f; voice.maxDistance = 12f; voice.rolloffMode = AudioRolloffMode.Linear;
        var spy = Spy();
        var fin = model.AddComponent<DscAbacusFinger>(); fin.abacus = tAb; fin.character = model.transform; fin.voice = voice; fin.rightHand = true; fin.holdWhenIdle = true;
        foreach (var s in spy.Where(x => int.Parse(x.no.Substring(3)) >= 48)) fin.kjClips.Add(new DscAbacusFinger.KjClip { text = s.text, clip = s.clip });
        var rest = new GameObject("左手扶算盘框").transform; rest.SetParent(root.transform, false);
        var restP = tCenter - rightT * (hw - 0.015f) - dirT * (hd * 0.35f); restP.y = tB.max.y - 0.035f; rest.position = restP;   // 左手扶着算盘框左头
        fin.otherHandRest = rest;
        var t = root.AddComponent<DscAbacusTeacher>(); t.lesson = lesson; t.stocktake = stock; t.finger = fin; t.voice = voice;
        t.head = head; t.neck = F(model.transform, "neck_01");
        foreach (var s in spy.Where(x => int.Parse(x.no.Substring(3)) < 48)) t.lines.Add(new DscAbacusTeacher.Line { no = s.no, text = s.text, clip = s.clip });
        log($"世昌14 站 {pos:F2}，面朝 {dirT:F2}；第二把算盘 {tCenter:F2}；台词 {t.lines.Count} 句、口诀 {fin.kjClips.Count} 句");
        return t;
    }

    // ====================== 批处理：装 + 模拟五关出图 ======================
    public static void Batch()
    {
        int code = 0;
        try { Run(); } catch (Exception e) { log("ERROR " + e); code = 1; }
        Directory.CreateDirectory(W); File.WriteAllLines(Path.Combine(W, "teach_log.txt"), L, Encoding.UTF8);
        EditorApplication.Exit(code);
    }
    static void Run()
    {
        Directory.CreateDirectory(Path.Combine(W, "frames")); foreach (var f in Directory.GetFiles(Path.Combine(W, "frames"))) File.Delete(f);
        var sc = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
        var lesson = Object.FindObjectOfType<DscAbacusLesson>(); var stock = Object.FindObjectOfType<DscTeaStocktake>();
        if (!lesson) throw new Exception("场景里没有算盘小游戏");
        var t = Attach(lesson, stock, lesson.transform.parent);
        if (!t) throw new Exception("世昌没装上");
        EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc); log("场景已存：" + Scene);
        if (Environment.GetCommandLineArgs().Contains("-teachNoSim")) return;
        Simulate(lesson, t);
    }

    static void Simulate(DscAbacusLesson lesson, DscAbacusTeacher t)
    {
        var fin = t.finger; var model = fin.character.gameObject; var clip = Idle();
        var an = model.GetComponent<Animator>(); if (an) an.enabled = false;
        fin.externalPose = clip != null;
        var gAb = lesson.abacus; var gB = Bnd(gAb.gameObject); var tB = Bnd(fin.abacus.gameObject);
        var front = lesson.cardRoot.position - gB.center; front.y = 0; front.Normalize(); var gRight = Vector3.Cross(Vector3.up, -front).normalized;
        float floorY = Bnd(model).min.y;
        // 机位 A：客人眼睛（站在自己算盘前 0.5 m，眼高 1.55）；机位 B：斜对面看世昌
        var camA = new GameObject("_机位A").AddComponent<Camera>(); camA.fieldOfView = 62; camA.nearClipPlane = 0.02f;
        var eye = gB.center + front * 0.50f; eye.y = floorY + 1.55f; camA.transform.position = eye;
        camA.transform.LookAt(Vector3.Lerp(gB.center, tB.center, 0.45f) + Vector3.up * 0.18f);
        var camB = new GameObject("_机位B").AddComponent<Camera>(); camB.fieldOfView = 45; camB.nearClipPlane = 0.02f;
        var hdp = t.head ? t.head.position : tB.center + Vector3.up * 0.6f;
        var dirT = model.transform.position - tB.center; dirT.y = 0; dirT = -dirT.normalized;          // 世昌面朝
        camB.transform.position = tB.center + dirT * 1.05f + front * 0.45f + Vector3.up * 0.62f;
        camB.transform.LookAt(Vector3.Lerp(tB.center, hdp, 0.42f));
        t.guest = camA.transform; if (lesson.hint) lesson.hint.viewer = camA;
        var evs = new List<string>();
        t.onSpeak += (no, c, tm) => evs.Add($"{tm:F3}\t{no}\t{(c ? Path.GetFileName(AssetDatabase.GetAssetPath(c)) : "")}");
        fin.onKoujue += (kj, tm) => { if (fin.speak) { var k = fin.kjClips.FirstOrDefault(x => x.text == kj); evs.Add($"{t.clock:F3}\t{kj}\t{(k != null && k.clip ? Path.GetFileName(AssetDatabase.GetAssetPath(k.clip)) : "")}"); } };
        var subs = new List<string>(); string lastSub = "";
        const float dt = 1f / 15f; int fr = 0; float guestWait = 2.2f; float tm0 = 0f;
        t.raceSeconds = new Vector2(11f, 11f);   // 测试：第三关第一题世昌赢、第二题客人赢
        t.Hook(); t.Greet();
        float greetT = 7.5f; bool begun = false; int[] maxQ = { 2, 1, 2, 1, 1 }; float slowRace = 7.5f;
        while (fr < 15 * 60 * 8)
        {
            float tnow = fr * dt;
            if (!begun) { greetT -= dt; if (greetT <= 0f) { lesson.Begin(0); begun = true; log($"{tnow:F1}s 开始第一关"); } }
            else if (lesson.running)
            {
                // 推进关卡：每关只做几题
                if (!lesson.levelDone && lesson.q >= maxQ[lesson.lv] && lesson.step == 0)
                {
                    if (lesson.lv == 4) { log($"{tnow:F1}s 模拟结束"); break; }
                    log($"{tnow:F1}s 第{lesson.lv + 1}关做了 {lesson.q} 题 → 下一关"); lesson.Begin(lesson.lv + 1); guestWait = 2.2f;
                }
                // 客人：能拨时隔几秒打出下一步
                if (gAb.guestFlick && !lesson.levelDone && lesson.step < lesson.targets.Count && gAb.TargetNumber() != lesson.targets[lesson.step])
                {
                    float w = lesson.lv == 2 && lesson.q == 0 ? slowRace : lesson.lv >= 3 ? 3.2f : 2.2f;
                    guestWait -= dt;
                    if (guestWait <= 0f) { gAb.SetNumber(lesson.targets[lesson.step]); guestWait = w; }
                }
                else if (!gAb.guestFlick) guestWait = 2.2f;
            }
            if (clip) clip.SampleAnimation(model, tnow % clip.length);
            lesson.Tick(dt); t.Tick(dt); fin.Tick(dt); gAb.Tick(dt); fin.abacus.Tick(dt); if (lesson.hint) lesson.hint.Tick(dt);
            fin.Apply(); t.Look(dt);
            Render(camA, Path.Combine(W, "frames", $"A_{fr:D5}.jpg"), model); Render(camB, Path.Combine(W, "frames", $"B_{fr:D5}.jpg"), model);
            var hs = lesson.hint ? lesson.hint.Get() : ""; if (hs != lastSub) { subs.Add($"{tnow:F3}\t{hs.Replace("\n", " | ")}"); lastSub = hs; }
            fr++;
        }
        File.WriteAllLines(Path.Combine(W, "voice_events.tsv"), evs, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(W, "hint_events.tsv"), subs, Encoding.UTF8);
        log($"共 {fr} 帧（{fr * dt:F1} 秒），台词/口诀 {evs.Count} 句；客人输赢 我 {lesson.win} : 世昌 {lesson.lose}");
    }

    static void Render(Camera cam, string path, GameObject skinRoot, int w = 960, int h = 540)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { antiAliasing = 4 }; rt.Create();
        var tmp = new List<GameObject>(); var hid = new List<SkinnedMeshRenderer>();
        foreach (var smr in skinRoot.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr.enabled || !smr.sharedMesh) continue;
            var bm = new Mesh(); smr.BakeMesh(bm, true);
            var go = new GameObject("_bake"); go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = bm; go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
            tmp.Add(go); hid.Add(smr); smr.enabled = false;
        }
        var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
        foreach (var go in tmp) { Object.DestroyImmediate(go.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(go); }
        foreach (var smr in hid) smr.enabled = true;
        var old = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToJPG(86));
        Object.DestroyImmediate(tex); RenderTexture.active = old; rt.Release(); Object.DestroyImmediate(rt);
    }
}
