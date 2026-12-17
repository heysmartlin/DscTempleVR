// 宗祠摆放场景（Temple_摆放_1213）里，把互动机制绑到场景原有的件上。
// 由 DscFit.BatchBuild 在摆完家具、清临时碰撞体之前调 Apply；存场景、拍完房间照之后调 TestAndShoot 在场景里逐项走一遍并截图。
//   12-17（修改意见 1524）：木牌全部删掉，提示都走系统提示框 DscHint；秤砣互动删掉。
//   WD10 茶庄账房：柜台上五摞混元纸包茶叶 HD22（一摞三包、账上十五包）+ 柜台算盘 WD10_02 → 茶包盘点 DscTeaStocktake（对齐剧本 ①-4）
//                  盘点完指算盘 → 算盘小游戏五关 DscAbacusLesson（网页版「算盘小游戏_20261212」搬进来，算牌平放在算盘前）
//   WD12 门厅茶铺：柜台算盘 WD12_10、记账桌算盘 WD12_32 → 算盘计算 DscAbacusCalc（提示框浮在算盘上方）
//   WD13 书房：书桌上的砚台 WD13_14 → 研墨（加水、磨墨、放回）
//   WD01 水榭：茶具 WD01_02（铜官窑茶壶 + 青花杯托 + 蓝印花布茶席）→ 倒茶 DscTeaSet
//   WD04 甲板：两门前装炮 WD04_20/21 炮口朝海（舷墙开炮门）→ DscCannon；海上三座浮靶 + 炮术提示 → DscGunnery
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Interact;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DscInteractBind
{
    const string IR = "Assets/DscInteract/";
    static Action<string> log = s => Debug.Log("[BIND] " + s);
    static readonly List<string> T = new List<string>();
    static void Test(string name, bool ok, string detail) { T.Add((ok ? "PASS" : "FAIL") + "\t" + name + "\t" + detail); log((ok ? "PASS " : "FAIL ") + name + " " + detail); }

    public class Bound
    {
        public DscAbacusGame game; public DscTeaStocktake stock; public List<DscAbacusCalc> calcs = new List<DscAbacusCalc>();
        public DscInkstone ink; public DscTeaSet tea; public List<DscCannon> guns = new List<DscCannon>();
        public DscAbacusLesson lesson; public DscGunnery gunnery; public List<DscHint> hints = new List<DscHint>();
    }
    public static Bound last;

    static AudioClip Sfx(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>(IR + "Audio/" + n + ".wav");
    static Bounds Bnd(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer) && !(r is LineRenderer)).ToArray();
        if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
    static Material MatAsset(string name, Func<Material> make)
    {
        Directory.CreateDirectory(IR + "Materials");
        var p = IR + "Materials/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m) { m = make(); AssetDatabase.CreateAsset(m, p); }
        return m;
    }
    static Material Lit(string name, Color c, float smooth = 0.2f, bool transparent = false)
    {
        var m = MatAsset(name, () => new Material(Shader.Find("Universal Render Pipeline/Lit")));
        m.shader = Shader.Find("Universal Render Pipeline/Lit"); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        if (transparent)
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        }
        EditorUtility.SetDirty(m); return m;
    }
    static Material TextMat()
    {
        var m = MatAsset("木牌字", () => new Material(Shader.Find("Universal Render Pipeline/Unlit")));
        m.shader = Shader.Find("Universal Render Pipeline/Unlit"); m.SetColor("_BaseColor", new Color(0.08f, 0.06f, 0.05f, 1f));
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3001; m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 2f);
        EditorUtility.SetDirty(m); return m;
    }
    static AudioSource Src(GameObject g, float maxD = 12f)
    {
        var a = g.GetComponent<AudioSource>(); if (!a) a = g.AddComponent<AudioSource>();
        a.playOnAwake = false; a.spatialBlend = 1f; a.minDistance = 0.6f; a.maxDistance = maxD; a.rolloffMode = AudioRolloffMode.Logarithmic; return a;
    }
    static void Trigger(GameObject g, Bounds wb, float grow = 0.02f)
    {
        var bc = g.AddComponent<BoxCollider>(); bc.isTrigger = true;
        bc.center = g.transform.InverseTransformPoint(wb.center);
        var s = g.transform.InverseTransformVector(wb.size + Vector3.one * grow);
        bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
    }
    static Transform Find(Transform root, string name) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t; return null; }

    // ---------------------------------------------------------------- 木牌
    /// <summary>一块立在台面上的小木牌：底座 + 后仰 12° 的牌身 + 浅色纸面 + 黑字（TextMesh，霞鹜文楷）。</summary>
    public static DscInfoBoard MakeBoard(string name, Transform parent, Vector3 basePos, Vector3 faceDir, float w = 0.40f, float h = 0.30f)
    {
        var root = new GameObject(name); root.transform.SetParent(parent, true);
        root.transform.position = basePos; root.transform.rotation = Quaternion.LookRotation(-Vector3.ProjectOnPlane(faceDir, Vector3.up).normalized, Vector3.up);
        // 约定：牌的正面朝 root 的 -Z（Quad/TextMesh 默认朝 -Z 可读）
        var wood = Lit("木牌_木", new Color(0.30f, 0.17f, 0.09f), 0.25f);
        var paper = Lit("木牌_纸", new Color(0.93f, 0.88f, 0.76f), 0.05f);
        var foot = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(foot.GetComponent<Collider>());
        foot.name = "底座"; foot.transform.SetParent(root.transform, false); foot.transform.localPosition = new Vector3(0, 0.012f, 0.03f); foot.transform.localScale = new Vector3(w * 0.7f, 0.024f, 0.10f);
        foot.GetComponent<Renderer>().sharedMaterial = wood;
        var tilt = new GameObject("牌身"); tilt.transform.SetParent(root.transform, false); tilt.transform.localPosition = new Vector3(0, 0.024f, 0.02f); tilt.transform.localRotation = Quaternion.Euler(-12f, 0, 0);
        var slab = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(slab.GetComponent<Collider>());
        slab.name = "牌"; slab.transform.SetParent(tilt.transform, false); slab.transform.localPosition = new Vector3(0, h / 2f, 0); slab.transform.localScale = new Vector3(w, h, 0.018f);
        slab.GetComponent<Renderer>().sharedMaterial = wood;
        var face = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(face.GetComponent<Collider>());
        face.name = "纸面"; face.transform.SetParent(tilt.transform, false); face.transform.localPosition = new Vector3(0, h / 2f, -0.0095f); face.transform.localScale = new Vector3(w - 0.03f, h - 0.03f, 1f);
        face.GetComponent<Renderer>().sharedMaterial = paper;
        var tg = new GameObject("字"); tg.transform.SetParent(tilt.transform, false); tg.transform.localPosition = new Vector3(0, h / 2f, -0.0105f);
        var tm = tg.AddComponent<TextMesh>(); tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.font = AssetDatabase.LoadAssetAtPath<Font>(IR + "Fonts/LXGWWenKaiTC-Medium.ttf");
        tm.fontSize = 64; tm.characterSize = 0.0042f * (h / 0.30f); tm.lineSpacing = 1.05f; tm.color = Color.black; tm.richText = false;
        var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = TextMat(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var b = root.AddComponent<DscInfoBoard>(); b.text = tm; b.face = tilt.transform; b.wrap = 11f; b.displayName = "木牌"; b.requireWindow = false;
        b.confirmClip = Sfx("confirm_muyu"); b.hoverClip = null; b.audioSource = Src(root);
        Trigger(root, Bnd(root));
        return b;
    }

    /// <summary>木牌放在算盘旁边：先试右边、再左边、再后面，挑台面上空着的一处。</summary>
    static void Unpack(GameObject g)
    {
        foreach (var t in g.GetComponentsInChildren<Transform>(true))
            if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject))
            { var r = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject); if (r) PrefabUtility.UnpackPrefabInstance(r, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction); }
    }
    static T Comp<T>(Dictionary<string, GameObject> placed, string id) where T : Component
    {
        if (!placed.TryGetValue(id, out var g) || !g) { log("WARN 没摆出来 " + id); return null; }
        var c = g.GetComponentInChildren<T>(true); if (!c) log("WARN " + id + " 上没有 " + typeof(T).Name);
        return c;
    }
    static void DropLod(GameObject g)
    {
        var lg = g.GetComponent<LODGroup>(); if (lg) Object.DestroyImmediate(lg);
        foreach (Transform c in g.transform.Cast<Transform>().ToArray()) if (c.name.EndsWith("_LOD1")) Object.DestroyImmediate(c.gameObject);
    }

    // ---------------------------------------------------------------- 绑定
    public static Bound Apply(Dictionary<string, GameObject> placed, Dictionary<string, GameObject> rooms, Action<string> logger)
    {
        if (logger != null) log = logger;
        var B = new Bound(); last = B;
        Physics.SyncTransforms();
        var muyu = Sfx("confirm_muyu");

        // ---- WD10 茶包盘点 + 算盘（12-17：对齐剧本 ①-4「一包也少不得」——五摞一摞三包、账上十五包；阿忠在柜台算盘上记数；
        //      不用秤、不立木牌，提示都走系统提示框；盘点完指算盘 = 算盘小游戏五关）
        {
            var ab = Comp<DscAbacus>(placed, "WD10_02");
            var defs = new[] { ("祁门红茶", "WD10_120"), ("武夷岩茶", "WD10_121"), ("安溪铁观音", "WD10_122"), ("六安瓜片", "WD10_123"), ("凤凰单丛", "WD10_124") };
            var stacks = new List<DscTeaPack>();
            foreach (var (tea, id) in defs)
            {
                if (!placed.TryGetValue(id, out var pg) || !pg) { log("WARN 茶包摞没摆出来 " + tea); continue; }
                DropLod(pg); Unpack(pg);
                var packs = pg.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("pack_")).OrderBy(t => t.position.y).ToList();
                var sg = new GameObject("WD10_茶包摞_" + tea); sg.transform.SetParent(rooms["WD10"].transform, false);
                var st = sg.AddComponent<DscTeaPack>(); st.teaName = tea; st.ledger = packs.Count; st.packs = packs; st.requireWindow = false; st.displayName = tea + "茶包";
                st.tickClip = Sfx("paper_tick"); st.confirmClip = muyu; st.audioSource = Src(sg);
                var bb = new Bounds(packs[0].position, Vector3.zero); foreach (var pk in packs) foreach (var r in pk.GetComponentsInChildren<Renderer>()) bb.Encapsulate(r.bounds);
                Trigger(sg, bb); stacks.Add(st);
                log("BIND WD10 茶包摞 " + tea + " " + packs.Count + " 包 at " + bb.center.ToString("F2"));
            }
            if (ab && stacks.Count > 0)
            {
                ab.requireWindow = true; ab.guestFlick = false; ab.displayName = "算盘"; ab.confirmClip = muyu;
                var abB = Bnd(ab.gameObject); var front = Front(ab);   // 客人站的一侧
                // 提示框：立在算盘后面略高处（客人看算盘、算牌时提示框在同一视野里）
                var all = abB; foreach (var s in stacks) all.Encapsulate(s.GetComponent<Collider>().bounds);
                var hint = MakeHint("WD10_提示_茶包盘点", rooms["WD10"].transform, new Vector3(abB.center.x, abB.min.y + 0.31f, abB.center.z) - front * (Mathf.Abs(Vector3.Dot(abB.extents, new Vector3(Mathf.Abs(front.x), 0, Mathf.Abs(front.z)))) + 0.10f), null, Vector3.zero, 0.58f, 0.38f, 0.024f);
                hint.showDist = 3.4f;
                // 算牌：平放在算盘靠客人一侧的台面上，牌头朝里（客人正着读）
                var cardRoot = new GameObject("WD10_算牌位").transform; cardRoot.SetParent(rooms["WD10"].transform, false);
                cardRoot.position = new Vector3(abB.center.x, abB.min.y + 0.0015f, abB.center.z) + front * (Mathf.Abs(Vector3.Dot(abB.extents, new Vector3(Mathf.Abs(front.x), 0, Mathf.Abs(front.z)))) + 0.205f);
                cardRoot.rotation = Quaternion.LookRotation(Vector3.down, -front);
                var lg = new GameObject("WD10_算盘小游戏"); lg.transform.SetParent(rooms["WD10"].transform, false);
                var lesson = lg.AddComponent<DscAbacusLesson>(); lesson.abacus = ab; lesson.hint = hint; lesson.cardRoot = cardRoot;
                lesson.cardMat = CardMat(); lesson.rightClip = Sfx("right_ding"); lesson.wrongClip = Sfx("wood_tap");
                var g = new GameObject("WD10_茶包盘点"); g.transform.SetParent(rooms["WD10"].transform, false);
                var game = g.AddComponent<DscTeaStocktake>(); game.stacks = stacks; game.abacus = ab; game.hint = hint; game.lesson = lesson;
                game.hideSpot = placed.TryGetValue("WD10_05", out var stool) && stool ? stool.transform : null;
                if (stool) Unpack(stool);   // 妹妹那包要挂到高脚凳下：预制体实例先解包
                game.genshuSpot = placed.TryGetValue("WD10_74", out var bench) && bench ? bench.transform : null;   // 根叔那包：门边等候长凳（场景里还没有根叔）
                if (bench) Unpack(bench);
                game.ledgerTotal = stacks.Sum(s => s.ledger);
                game.rightClip = Sfx("right_ding"); game.wrongClip = Sfx("wood_tap"); game.dropClip = Sfx("pack_drop");
                game.Hook(); B.stock = game; B.lesson = lesson; B.hints.Add(hint);   // 开局（根叔、妹妹各拿走一包）在运行时 Start 里做，存进场景的是五摞齐全
                DscAbacusTeacherInstall.Attach(lesson, game, rooms["WD10"].transform, log);   // 12-16 少年世昌站客人旁边教算盘（第二把算盘 + 示范 + 配音）
                log("BIND WD10 茶包盘点：" + stacks.Count + " 摞共 " + game.ledgerTotal + " 包，算盘 " + ab.name + "，妹妹那包 " + (game.hideSpot ? game.hideSpot.name : "无") + "，根叔那包 " + (game.genshuSpot ? game.genshuSpot.name : "无") + "，提示 " + hint.transform.position.ToString("F2") + " 算牌 " + cardRoot.position.ToString("F2"));
            }
            else log("WARN WD10 算盘或茶包没摆出来，盘点没绑");
        }
        // ---- WD12 算盘计算（两把）：提示框浮在算盘上方
        foreach (var (id, title, probs) in new[] {
            ("WD12_10", "柜台算盘", new List<string> { "3×240+2×85", "1863+457", "1200-365", "125×16", "56×38+44" }),
            ("WD12_32", "记账桌算盘", new List<string> { "48×25", "2046-879", "36×75+128", "999+1", "64×64" }) })
        {
            var ab = Comp<DscAbacus>(placed, id); if (!ab) continue;
            var front = Front(ab);
            var hint = MakeHint(id + "_提示_算盘计算", rooms["WD12"].transform, Vector3.zero, ab.transform, Vector3.up * 0.40f - front * 0.08f, 0.50f, 0.30f, 0.024f);
            var g = new GameObject(id + "_算盘计算"); g.transform.SetParent(rooms["WD12"].transform, false);
            var c = g.AddComponent<DscAbacusCalc>(); c.abacus = ab; c.board = hint; c.title = title; c.problems = probs;
            c.Intro(); B.calcs.Add(c); B.hints.Add(hint);
            log("BIND " + id + " 算盘计算，提示 " + hint.transform.position.ToString("F2"));
        }
        // ---- WD13 书房砚台：研墨
        {
            var k = Comp<DscInkstone>(placed, "WD13_14");
            if (k)
            {
                var root = k.transform;
                k.inkstick = Find(root, "ink_stick"); k.dropper = Find(root, "ink_dropper");
                if (k.lid) { k.lid.SetActive(false); }         // 场景原件没有盖：盖子收起不显示（剧本 ①-4 那一方另用预制体）
                k.lidOn = false; k.requireWindow = false; k.confirmGrinds = true;
                k.BakeWell();
                k.inkMat = Lit("墨汁", new Color(0.05f, 0.05f, 0.06f, 0.9f), 0.75f, true);
                k.grindClip = Sfx("ink_grind"); k.dripClip = Sfx("water_drip");
                B.ink = k;
                log("BIND WD13_14 砚台研墨 well=" + k.wellLocal.ToString("F3") + " r=" + k.wellRadius.ToString("F3") + " 墨锭=" + (k.inkstick ? "有" : "无") + " 水滴=" + (k.dropper ? "有" : "无"));
            }
        }
        // ---- WD01 水榭茶具：倒茶
        if (placed.TryGetValue("WD01_02", out var tg) && tg)
        {
            DropLod(tg);
            var ts = tg.AddComponent<DscTeaSet>(); ts.propId = "铜官窑"; ts.displayName = "茶具"; ts.requireWindow = false;
            ts.pot = Find(tg.transform, "tea_pot"); ts.potLid = null; ts.grip = Find(tg.transform, "pot_GRIP_R");
            ts.cups = Enumerable.Range(1, 4).Select(i => Find(tg.transform, "tea_cup_" + i)).Where(x => x).ToList();
            ts.teaMat = Lit("茶汤", new Color(0.42f, 0.22f, 0.06f, 0.93f), 0.8f, true);
            ts.pourClip = Sfx("tea_pour"); ts.confirmClip = muyu; ts.audioSource = Src(tg);
            ts.BakeSpout();
            Trigger(tg, Bnd(tg));
            B.tea = ts;
            log("BIND WD01_02 茶具：壶 " + (ts.pot ? "有" : "无") + " 杯 " + ts.cups.Count + " 壶嘴 " + ts.spoutLocal.ToString("F3") + " spoutSet=" + ts.spoutSet);
        }
        // ---- WD04 甲板两门炮
        foreach (var id in new[] { "WD04_20", "WD04_21" })
        {
            if (!placed.TryGetValue(id, out var cg) || !cg) { log("WARN 没摆出来 " + id); continue; }
            DropLod(cg);
            var gun = cg.AddComponent<DscCannon>(); gun.propId = "cannon_01"; gun.displayName = "前装舰炮"; gun.requireWindow = false;
            gun.carriage = cg.transform.GetChild(0); gun.Bake();
            var lg = new GameObject("炮口火光"); lg.transform.SetParent(cg.transform, false);
            var lt = lg.AddComponent<Light>(); lt.type = LightType.Point; lt.color = new Color(1f, 0.72f, 0.38f); lt.range = 7f; lt.intensity = 0f; lt.shadows = LightShadows.None; gun.flash = lt;
            var smokeM = PartMat("炮烟_烟团", "BA_WispySmoke_8x8.png", Color.white); var waterM = PartMat("落水_水花", "BA_WaterSplashes_4x4.png", Color.white);
            gun.smoke = FxPS(cg.transform, "炮烟", smokeM, 8, 8, false, 60, new Vector2(2.5f, 4f), new Vector2(1.5f, 3.5f), new Vector2(0.7f, 1.4f), -0.03f, 14f, 0.08f, 3.0f, new Color(0.80f, 0.78f, 0.74f, 0.8f));
            gun.splash = FxPS(cg.transform, "落水_水柱", waterM, 4, 4, true, 60, new Vector2(1.8f, 2.8f), new Vector2(4f, 24f), new Vector2(2.5f, 6.5f), 1f, 7f, 1.4f, 1.8f, new Color(0.95f, 0.97f, 1f, 0.95f));
            gun.spray = FxPS(cg.transform, "落水_水雾", waterM, 4, 4, true, 120, new Vector2(1.2f, 2.2f), new Vector2(7f, 15f), new Vector2(0.8f, 2.0f), 1f, 40f, 1.8f, 1.3f, new Color(0.92f, 0.95f, 1f, 0.85f));
            gun.foam = FxPS(cg.transform, "落水_白沫", waterM, 4, 4, true, 30, new Vector2(4f, 6f), new Vector2(0.8f, 3f), new Vector2(5f, 11f), 0f, 85f, 0.8f, 2.2f, new Color(0.92f, 0.96f, 1f, 0.75f), true);
            gun.rangeAt0 = 75f; gun.rangePerDeg = 12f;
            gun.trailMat = PartMat("炮弹_烟迹", "BA_WispySmoke_8x8.png", Color.white);
            var seaT = Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t.name == "海面"); if (seaT) gun.seaY = seaT.position.y;
            var sa = new GameObject("落水声"); sa.transform.SetParent(cg.transform, false); gun.splashAudio = Src(sa, 600f); gun.splashAudio.minDistance = 25f;
            gun.splashClip = Sfx("water_splash"); gun.whistleClip = Sfx("shell_whistle");
            gun.sparks = Particles(cg.transform, "火星", 30, new Color(1f, 0.65f, 0.25f, 1f), 0.15f, 9f, 0.12f, 0.6f);
            gun.fireClip = Sfx("cannon_fire"); gun.loadClip = Sfx("wood_tap"); gun.rollClip = Sfx("cart_roll"); gun.confirmClip = muyu;
            gun.audioSource = Src(cg, 60f);
            Trigger(cg, Bnd(cg));
            B.guns.Add(gun);
            log("BIND " + id + " 炮：炮管骨 " + (gun.barrel ? "有" : "无") + " 楔块 " + (gun.quoin ? "有" : "无") + " 轮 " + gun.wheels.Length + " 弹 " + gun.balls.Length +
                " 海面 " + gun.seaY.ToString("F2") + " 轮半径 " + gun.wheelRadius.ToString("F3") + " 炮口 " + gun.MuzzlePos.ToString("F2") + " 炮膛 " + gun.BoreDir.ToString("F2") + " elevSign " + gun.elevSign);
        }
        // ---- 炮术操练（12-17 意见 JK43/JK45）：两门炮对着海面（炮口朝东、舷墙开炮门），海上三座浮靶，提示框报落点
        if (B.guns.Count > 0)
        {
            var deck = Object.FindObjectsOfType<DscSeaDeck>(true).FirstOrDefault();
            var tRoot = new GameObject("海上浮靶").transform; tRoot.SetParent(deck ? deck.deckRoot.transform : rooms["WD04"].transform, false);
            var mid = Vector3.zero; var fwd = Vector3.zero; foreach (var gn in B.guns) { mid += gn.MuzzlePos; fwd += Vector3.ProjectOnPlane(gn.BoreDir, Vector3.up); }
            mid /= B.guns.Count; fwd = fwd.normalized; var side = Vector3.Cross(Vector3.up, fwd);
            float seaY = float.IsNaN(B.guns[0].seaY) ? mid.y - 3f : B.guns[0].seaY;
            var targets = new List<DscSeaTarget>();
            foreach (var (n, dist, lat) in new[] { (1, 100f, -9f), (2, 140f, 11f), (3, 180f, -3f) })
            {
                var p = mid + fwd * dist + side * lat; p.y = seaY;
                var t = MakeSeaTarget("浮靶_" + n, tRoot, p, -fwd, n); t.distance = Vector3.ProjectOnPlane(p - mid, Vector3.up).magnitude; t.phase = n * 1.7f;
                targets.Add(t);
            }
            var gy = new GameObject("WD04_炮术操练"); gy.transform.SetParent(rooms["WD04"].transform, false);
            var gun = gy.AddComponent<DscGunnery>(); gun.guns = B.guns.ToList(); gun.targets = targets; gun.hitRadius = 9f; gun.hitClip = Sfx("right_ding");
            for (int i = 0; i < B.guns.Count; i++)
            {
                var gn = B.guns[i]; gn.guestControl = true; gn.controlDist = 3.0f;
                // 提示框：炮后上方、偏向甲板中间（不挡看海）
                var toMid = Vector3.ProjectOnPlane(mid - gn.MuzzlePos, Vector3.up); var sideOff = Vector3.Dot(toMid, side) >= 0 ? side : -side;
                var h = MakeHint(gn.name + "_提示_炮术", rooms["WD04"].transform, Vector3.zero, gn.transform, Vector3.up * 1.95f + sideOff * 1.0f - fwd * 0.9f, 0.70f, 0.42f, 0.034f);
                h.showDist = 3.6f; gun.hints.Add(h); B.hints.Add(h);
            }
            gun.Hook(); B.gunnery = gun;
            log("BIND WD04 炮术操练：浮靶 " + string.Join("、", targets.Select(t => t.number + "号 " + t.distance.ToString("F0") + " m")) + "，挂在 " + tRoot.parent.name);
        }
        foreach (var tid in new[] { "WD01_02", "WD10_13", "WD10_52", "WD07_12" }) FitCloth(placed, tid);
        foreach (var hh in B.hints) if (hh) hh.Snap();   // 存进场景时提示框收着（运行时客人走近才显示）
        // ---- 客人的"指"
        if (!Object.FindObjectOfType<DscPointer>())
        {
            var pg = new GameObject("客人指向"); pg.AddComponent<DscPointer>();
            log("BIND 客人指向 DscPointer");
        }
        return B;
    }

    static Material PartMat(string name, string tex, Color tint)
    {
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var m = MatAsset(name, () => new Material(sh)); m.shader = sh;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(IR + "Textures/" + tex)); m.SetColor("_BaseColor", tint);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent"); EditorUtility.SetDirty(m); return m;
    }
    /// <summary>贴图序列帧粒子：randomFrame = 每颗随机取一格（水花），否则按寿命播完整张（烟团）。锥体沿本地 +Z。</summary>
    static ParticleSystem FxPS(Transform parent, string name, Material mat, int tx, int ty, bool randomFrame, int max, Vector2 life, Vector2 speed, Vector2 size,
                               float gravity, float cone, float radius, float grow, Color col, bool horizontal = false)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        var ps = g.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var mn = ps.main; mn.playOnAwake = false; mn.loop = false; mn.maxParticles = max;
        mn.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y); mn.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        mn.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y); mn.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mn.startColor = col; mn.simulationSpace = ParticleSystemSimulationSpace.World; mn.gravityModifier = gravity;
        var em = ps.emission; em.rateOverTime = 0f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = cone; sh.radius = radius;
        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, grow));
        var co = ps.colorOverLifetime; co.enabled = true;
        var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1f, 0), new GradientAlphaKey(0.7f, 0.55f), new GradientAlphaKey(0f, 1) }); co.color = gr;
        var ts = ps.textureSheetAnimation; ts.enabled = true; ts.numTilesX = tx; ts.numTilesY = ty; ts.cycleCount = 1;
        ts.frameOverTime = randomFrame ? new ParticleSystem.MinMaxCurve(0f, 0.999f) : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0, 1, 1));
        var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (horizontal) r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        return ps;
    }
    static ParticleSystem Particles(Transform parent, string name, int max, Color col, float life, float speed, float size, float grow)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        var ps = g.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var mn = ps.main; mn.playOnAwake = false; mn.loop = false; mn.maxParticles = max; mn.startLifetime = life; mn.startSpeed = speed; mn.startSize = size;
        mn.startColor = col; mn.simulationSpace = ParticleSystemSimulationSpace.World; mn.gravityModifier = -0.02f;
        var em = ps.emission; em.rateOverTime = 0f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 14f; sh.radius = 0.06f;
        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, grow));
        var co = ps.colorOverLifetime; co.enabled = true;
        var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) }); co.color = gr;
        var r = g.GetComponent<ParticleSystemRenderer>();
        var mat = AssetDatabase.LoadAssetAtPath<Material>(IR + "Materials/P29_粒子.mat"); if (mat) r.sharedMaterial = mat;
        return ps;
    }

    /// <summary>茶席按桌面收：四边和四角往下打不到桌面（小方几）就按比例缩，留 2 cm 边。</summary>
    static void FitCloth(Dictionary<string, GameObject> placed, string id)
    {
        if (!placed.TryGetValue(id, out var g) || !g) return;
        var cl = Find(g.transform, "tea_cloth"); if (!cl) return;
        Physics.SyncTransforms();
        var lb = cl.GetComponent<MeshFilter>().sharedMesh.bounds; float y = cl.TransformPoint(lb.center).y;
        bool On(float u, float v)
        {
            var w = cl.TransformPoint(new Vector3(lb.center.x + u, lb.center.y, lb.center.z + v));
            foreach (var h in Physics.RaycastAll(new Vector3(w.x, y + 0.05f, w.z), Vector3.down, 0.12f, 1 << 31, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(g.transform) && Mathf.Abs(h.point.y - y) < 0.03f) return true;
            return false;
        }
        float ex = lb.extents.x, ez = lb.extents.z, sx = 1f, sz = 1f;
        for (int k = 0; k < 14 && !(On(ex * sx + 0.02f, 0) && On(-ex * sx - 0.02f, 0)); k++) sx -= 0.04f;
        for (int k = 0; k < 14 && !(On(0, ez * sz + 0.02f) && On(0, -ez * sz - 0.02f)); k++) sz -= 0.04f;
        for (int k = 0; k < 10 && !(On(ex * sx + 0.02f, ez * sz + 0.02f) && On(-ex * sx - 0.02f, ez * sz + 0.02f) && On(ex * sx + 0.02f, -ez * sz - 0.02f) && On(-ex * sx - 0.02f, -ez * sz - 0.02f)); k++) { sx -= 0.03f; sz -= 0.03f; }
        if (sx < 0.6f || sz < 0.6f) { cl.gameObject.SetActive(false); log("BIND " + id + " 茶席：桌面太小（或打不到桌面），不铺"); return; }
        if (sx < 0.999f || sz < 0.999f) cl.localScale = new Vector3(sx, 1f, sz);
        // 桌面不一定平（石面圆桌中间略鼓）：茶席范围里打一圈，最高处高过茶席底就把整套茶具抬上去，免得布面陷进桌面
        float top = float.MinValue;
        for (int a = -2; a <= 2; a++) for (int c = -2; c <= 2; c++)
        {
            var w = cl.TransformPoint(new Vector3(lb.center.x + ex * a / 2f, lb.center.y, lb.center.z + ez * c / 2f));
            float low = float.MaxValue;   // 每一点取最低的命中 = 桌面（桌上别的小件不算）
            foreach (var h in Physics.RaycastAll(new Vector3(w.x, y + 0.06f, w.z), Vector3.down, 0.14f, 1 << 31, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(g.transform)) low = Mathf.Min(low, h.point.y);
            if (low < float.MaxValue) top = Mathf.Max(top, low);
        }
        float lift = Mathf.Min(top - (y - 0.0015f) + 0.0012f, 0.008f);
        if (lift > 0f) { g.transform.position += Vector3.up * lift; Physics.SyncTransforms(); }
        log("BIND " + id + " 茶席 " + (2 * ex * sx).ToString("F2") + "×" + (2 * ez * sz).ToString("F2") + (sx < 0.999f || sz < 0.999f ? "（按桌面收小）" : "") + (lift > 0f ? "，整套抬高 " + (lift * 1000f).ToString("F1") + " mm" : ""));
    }

    // ---------------------------------------------------------------- 系统提示框（12-17：取代实物木牌）
    static Material HintPanelMat()
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        var m = MatAsset("提示框_底", () => new Material(sh)); m.shader = sh;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(IR + "Textures/tex_系统提示框.png")); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3001; m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f); EditorUtility.SetDirty(m); return m;
    }
    static Material HintTextMat()
    {
        var sh = Shader.Find("Dsc/HintText"); if (!sh) throw new Exception("缺着色器 Dsc/HintText");
        var m = MatAsset("提示框_字", () => new Material(sh)); m.shader = sh; m.SetColor("_Color", Color.white); m.renderQueue = 3002;
        var font = AssetDatabase.LoadAssetAtPath<Font>(IR + "Fonts/LXGWWenKaiTC-Medium.ttf"); if (font && font.material) m.SetTexture("_MainTex", font.material.mainTexture);
        EditorUtility.SetDirty(m); return m;
    }
    static Material CardMat()
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        var m = MatAsset("算牌_图集", () => new Material(sh)); m.shader = sh;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(IR + "Textures/tex_算牌图集.png")); m.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.92f));
        m.SetFloat("_Cull", 2f); EditorUtility.SetDirty(m); return m;
    }
    /// <summary>浮在互动件上方的提示框：底图 + 金色标题 + 浅色正文（TextMesh，霞鹜文楷）；anchor 不空就跟着它（offset 是世界坐标偏移）。</summary>
    public static DscHint MakeHint(string name, Transform parent, Vector3 pos, Transform anchor, Vector3 offset, float w = 0.56f, float h = 0.34f, float gl = 0.024f)
    {
        var root = new GameObject(name); root.transform.SetParent(parent, true);
        root.transform.position = anchor ? anchor.position + offset : pos;
        var panel = new GameObject("面板"); panel.transform.SetParent(root.transform, false);
        var bg = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(bg.GetComponent<Collider>());
        bg.name = "底"; bg.transform.SetParent(panel.transform, false); bg.transform.localScale = new Vector3(w, h, 1f);
        var bgr = bg.GetComponent<MeshRenderer>(); bgr.sharedMaterial = HintPanelMat(); bgr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; bgr.receiveShadows = false;
        var bc = bg.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(1f, 1f, 0.05f);
        var font = AssetDatabase.LoadAssetAtPath<Font>(IR + "Fonts/LXGWWenKaiTC-Medium.ttf");
        TextMesh Txt(string n, Vector3 lp, TextAnchor an, TextAlignment al, float glyph, Color col)
        {
            var tg = new GameObject(n); tg.transform.SetParent(panel.transform, false); tg.transform.localPosition = lp;
            var tm = tg.AddComponent<TextMesh>(); tm.font = font; tm.anchor = an; tm.alignment = al; tm.fontSize = 64; tm.characterSize = glyph / 6.4f; tm.lineSpacing = 1.12f; tm.color = col; tm.richText = false;
            var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = HintTextMat(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return tm;
        }
        float wrap = Mathf.Floor((w - 0.09f) / gl);   // 正文每行字数：按框宽和字高算
        var title = Txt("标题", new Vector3(0f, h / 2f - 0.035f - gl * 0.6f, -0.002f), TextAnchor.MiddleCenter, TextAlignment.Center, gl * 1.3f, new Color(0.98f, 0.82f, 0.45f));
        var body = Txt("正文", new Vector3(-w / 2f + 0.045f, h / 2f - 0.06f - gl * 1.6f, -0.002f), TextAnchor.UpperLeft, TextAlignment.Left, gl, new Color(0.96f, 0.94f, 0.90f));
        var hint = root.AddComponent<DscHint>(); hint.anchor = anchor; hint.offset = offset; hint.panel = panel.transform; hint.title = title; hint.body = body;
        hint.renderers = root.GetComponentsInChildren<Renderer>(true); hint.wrap = wrap; hint.requireWindow = false; hint.displayName = "提示";
        hint.confirmClip = Sfx("confirm_muyu"); hint.hoverClip = null; hint.audioSource = Src(root);
        return hint;
    }

    // ---------------------------------------------------------------- 海上浮靶（12-17）
    static Texture2D TargetTex()
    {
        var path = IR + "Textures/浮靶_靶幕.png";
        if (!File.Exists(path))
        {
            int N = 512; var t = new Texture2D(N, N, TextureFormat.RGB24, false); var px = new Color32[N * N];
            var canvas = new Color32(232, 226, 205, 255); var black = new Color32(28, 26, 24, 255); var red = new Color32(176, 32, 26, 255);
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N - 0.5f, dy = (y + 0.5f) / N - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                Color32 c = canvas;
                if (r < 0.07f) c = red; else if (r < 0.15f) c = canvas; else if (r < 0.21f) c = black; else if (r < 0.29f) c = canvas; else if (r < 0.34f) c = black;
                if (Mathf.Abs(dx) > 0.47f || Mathf.Abs(dy) > 0.47f) c = new Color32(120, 84, 48, 255);   // 木框
                px[y * N + x] = c;
            }
            t.SetPixels32(px); t.Apply(); File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 lp, Vector3 ls, Material m, Quaternion? lr = null)
    {
        var g = GameObject.CreatePrimitive(type); Object.DestroyImmediate(g.GetComponent<Collider>()); g.name = name;
        g.transform.SetParent(parent, false); g.transform.localPosition = lp; g.transform.localScale = ls; if (lr.HasValue) g.transform.localRotation = lr.Value;
        g.GetComponent<Renderer>().sharedMaterial = m; return g;
    }
    /// <summary>浮靶：木排（几根原木并排）+ 两根桅杆撑一面帆布靶幕（同心圈）+ 顶上一面红旗，靶幕上写号数。faceDir = 靶幕正面朝向（朝炮）。</summary>
    static DscSeaTarget MakeSeaTarget(string name, Transform parent, Vector3 seaPos, Vector3 faceDir, int number)
    {
        var root = new GameObject(name); root.transform.SetParent(parent, true);
        root.transform.position = seaPos; root.transform.rotation = Quaternion.LookRotation(-Vector3.ProjectOnPlane(faceDir, Vector3.up).normalized, Vector3.up);   // 靶幕正面（-Z）朝炮
        var wood = Lit("浮靶_原木", new Color(0.36f, 0.25f, 0.15f), 0.15f);
        var pole = Lit("浮靶_桅杆", new Color(0.30f, 0.21f, 0.13f), 0.2f);
        var cloth = MatAsset("浮靶_靶幕", () => new Material(Shader.Find("Universal Render Pipeline/Lit"))); cloth.shader = Shader.Find("Universal Render Pipeline/Lit");
        cloth.SetTexture("_BaseMap", TargetTex()); cloth.SetColor("_BaseColor", Color.white); cloth.SetFloat("_Smoothness", 0.05f); cloth.SetFloat("_Cull", 0f); cloth.doubleSidedGI = true;
        cloth.SetFloat("_EnvironmentReflections", 0f); cloth.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); EditorUtility.SetDirty(cloth);
        var flagM = Lit("浮靶_红旗", new Color(0.72f, 0.08f, 0.06f), 0.1f); flagM.SetFloat("_Cull", 0f); EditorUtility.SetDirty(flagM);
        // 木排：七根原木横着并排（沿靶幕方向），半浮半沉
        for (int i = 0; i < 7; i++)
            Prim(PrimitiveType.Cylinder, "原木" + (i + 1), root.transform, new Vector3(0f, 0.12f, -1.5f + i * 0.5f), new Vector3(0.48f, 3.2f, 0.48f), wood, Quaternion.Euler(0, 0, 90));
        Prim(PrimitiveType.Cylinder, "横木前", root.transform, new Vector3(0f, 0.42f, -1.2f), new Vector3(0.22f, 3.3f, 0.22f), wood, Quaternion.Euler(0, 0, 90));
        Prim(PrimitiveType.Cylinder, "横木后", root.transform, new Vector3(0f, 0.42f, 1.2f), new Vector3(0.22f, 3.3f, 0.22f), wood, Quaternion.Euler(0, 0, 90));
        // 靶幕：铰在木排上沿，命中时整面往前倒
        var hinge = new GameObject("靶幕"); hinge.transform.SetParent(root.transform, false); hinge.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        Prim(PrimitiveType.Cylinder, "桅杆左", hinge.transform, new Vector3(-2.4f, 2.4f, 0.06f), new Vector3(0.16f, 2.4f, 0.16f), pole);
        Prim(PrimitiveType.Cylinder, "桅杆右", hinge.transform, new Vector3(2.4f, 2.4f, 0.06f), new Vector3(0.16f, 2.4f, 0.16f), pole);
        Prim(PrimitiveType.Quad, "帆布", hinge.transform, new Vector3(0f, 2.3f, 0f), new Vector3(4.4f, 4.0f, 1f), cloth);
        var num = new GameObject("号数"); num.transform.SetParent(hinge.transform, false); num.transform.localPosition = new Vector3(0f, 4.55f, -0.02f);
        var tm = num.AddComponent<TextMesh>(); tm.font = AssetDatabase.LoadAssetAtPath<Font>(IR + "Fonts/LXGWWenKaiTC-Medium.ttf"); tm.text = new[] { "", "一", "二", "三" }[Mathf.Clamp(number, 0, 3)] + "號";
        tm.fontSize = 64; tm.characterSize = 0.09f; tm.anchor = TextAnchor.MiddleCenter; tm.color = new Color(0.12f, 0.10f, 0.09f);
        var nr = num.GetComponent<MeshRenderer>(); nr.sharedMaterial = HintTextMat(); nr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // 红旗：右桅杆顶
        var flag = new GameObject("小旗"); flag.transform.SetParent(hinge.transform, false); flag.transform.localPosition = new Vector3(2.4f, 4.8f, 0.06f);
        Prim(PrimitiveType.Cylinder, "旗杆", flag.transform, new Vector3(0f, 0.55f, 0f), new Vector3(0.07f, 0.55f, 0.07f), pole);
        Prim(PrimitiveType.Quad, "旗面", flag.transform, new Vector3(0.5f, 0.85f, 0f), new Vector3(1.0f, 0.6f, 1f), flagM);
        var t = root.AddComponent<DscSeaTarget>(); t.number = number; t.screen = hinge.transform; t.flag = flag.transform; t.bobAmp = 0.22f; t.bobPeriod = 4.8f;
        return t;
    }

    // ---------------------------------------------------------------- 场景里逐项走一遍 + 截图
    static Camera cam; static string shots;
    static void Shot(string name, int w = 1600, int h = 1000)
    {
        if (last != null) foreach (var hh in last.hints) if (hh) { hh.viewer = cam; hh.Snap(); }   // 提示框按相机（客人）距离显示，朝向相机
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { antiAliasing = 4 }; rt.Create();
        var tmp = new List<GameObject>(); var hid = new List<SkinnedMeshRenderer>();
        foreach (var smr in Object.FindObjectsOfType<SkinnedMeshRenderer>())
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy || !smr.sharedMesh) continue;
            if ((smr.bounds.center - cam.transform.position).sqrMagnitude > 400f) continue;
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
        File.WriteAllBytes(Path.Combine(shots, name + ".jpg"), tex.EncodeToJPG(90));
        Object.DestroyImmediate(tex); RenderTexture.active = old; rt.Release();
        log("shot " + name);
    }
    static void Look(Vector3 target, Vector3 fromDir, float dist, float fov = 50f)
    {
        cam.fieldOfView = fov; cam.transform.position = target + fromDir.normalized * dist; cam.transform.LookAt(target); cam.nearClipPlane = 0.02f;
    }
    /// <summary>从 target 往 fromDir 方向退到 dist；中间被墙挡住就靠近到墙前。</summary>
    static void LookSafe(Vector3 target, Vector3 fromDir, float dist, float fov = 50f)
    {
        var d = fromDir.normalized; float use = dist;
        if (Physics.Raycast(target + d * 0.05f, d, out var h, dist, ~(1 << 31), QueryTriggerInteraction.Ignore)) use = Mathf.Max(0.35f, h.distance - 0.08f);
        Look(target, d, use, fov);
    }
    static void Step(float sec, DscPointer ptr, params MonoBehaviour[] ms)
    {
        const float dt = 1f / 60f;
        for (float t = 0; t < sec; t += dt)
        {
            if (ptr) ptr.Tick(dt);
            foreach (var m in ms)
            {
                if (m is DscProp p) p.Tick(dt);
                else if (m is DscAbacusGame g) g.Tick(dt);
                else if (m is DscAbacusCalc c) c.Tick(dt);
                else if (m is DscTeaStocktake st) st.Tick(dt);
                else if (m is DscAbacusLesson ls) ls.Tick(dt);
                else if (m is DscGunnery gy) gy.Tick(dt);
                if (m is DscCannon gc)   // 编辑器里粒子不会自己走：手动推进炮烟、火星、落水水花
                    foreach (var ps in gc.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(dt, false, false, false);
            }
        }
    }
    static Light fill;
    static void Fill(Vector3 at, float intensity = 1.2f, float range = 4f)
    {
        if (!fill) { var g = new GameObject("_截图补光"); fill = g.AddComponent<Light>(); fill.type = LightType.Point; fill.shadows = LightShadows.None; fill.color = new Color(1f, 0.93f, 0.82f); }
        fill.transform.position = at; fill.intensity = intensity; fill.range = range;
    }

    public static void TestAndShoot(string outDir, Action<string> logger)
    {
        if (logger != null) log = logger;
        var B = last; if (B == null) { log("WARN 没绑定结果，跳过互动测试"); return; }
        shots = Path.Combine(outDir, "互动"); Directory.CreateDirectory(shots); foreach (var f in Directory.GetFiles(shots)) File.Delete(f);
        T.Clear();
        var cg = new GameObject("_互动相机"); cam = cg.AddComponent<Camera>(); cam.fieldOfView = 50f; cam.farClipPlane = 600f;
        var ptrGo = new GameObject("_测试指向"); var ptr = ptrGo.AddComponent<DscPointer>(); ptr.simulate = true; ptr.MakeCurrent();
        var mode = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script;
        // 测试要用指向射线：给可指的件临时加的触发框已经在；场景里其它件没有碰撞体
        Physics.SyncTransforms();
        try
        {
            foreach (var hh in B.hints) if (hh) hh.viewer = cam;
            if (B.stock) TestStock(B.stock, ptr);
            foreach (var c in B.calcs) TestCalc(c, ptr);
            if (B.ink) TestInk(B.ink, ptr);
            if (B.tea) TestTea(B.tea, ptr);
            if (B.guns.Count > 0) TestGuns(B.guns, B.gunnery, ptr);
        }
        catch (Exception e) { log("ERROR 互动测试 " + e); Test("互动测试没有中途报错", false, e.Message); }
        finally
        {
            Physics.simulationMode = mode;
            foreach (var hh in B.hints) if (hh) hh.viewer = null;
            Object.DestroyImmediate(cg); Object.DestroyImmediate(ptrGo); if (fill) Object.DestroyImmediate(fill.gameObject);
            File.WriteAllLines(Path.Combine(outDir, "互动测试结果.tsv"), T, Encoding.UTF8);
        }
    }

    static Ray RayTo(Component c, Vector3 from)
    {
        var col = c.GetComponentInChildren<Collider>(); var tgt = col ? col.bounds.center : Bnd(c.gameObject).center;
        return new Ray(from, (tgt - from).normalized);
    }
    static Vector3 Front(DscAbacus ab) => Vector3.ProjectOnPlane(ab.transform.forward, Vector3.up).normalized;

    static void TestCalc(DscAbacusCalc c, DscPointer ptr)
    {
        var ab = c.abacus; var bd = c.board; c.Hook(); c.index = -1; c.Intro(); ab.SetNumber(0); Cam(Bnd(ab.gameObject).center + Front(ab) * 0.7f + Vector3.up * 0.5f); Step(0.6f, ptr, ab, bd, c);
        var ac = Bnd(ab.gameObject).center; var front = Front(ab); var eye = ac + front * 0.7f + Vector3.up * 0.5f;
        Fill(ac + Vector3.up * 0.9f + front * 0.6f);
        string id = c.name.Substring(0, 7);
        LookSafe(Vector3.Lerp(ac, Bnd(bd.gameObject).center, 0.5f), front + Vector3.up * 0.7f, 1.3f, 45f); Shot("JL" + (id == "WD12_10" ? "20" : "24") + "_" + id + "_开局");
        int ok = 0; var detail = new List<string>();
        for (int i = 0; i < c.problems.Count; i++)
        {
            Cam(eye); ptr.simRay = RayTo(bd, eye); Step(0.7f, ptr, ab, bd, c); ptr.simRay = new Ray(eye, Vector3.up);
            if (i == 0) { Step(1.2f, ptr, ab, bd, c); LookSafe(ac, front + Vector3.up * 0.9f, 0.75f, 40f); Shot("JL" + (id == "WD12_10" ? "21" : "25") + "_" + id + "_掌柜打题途中"); }
            float t = 0; while (t < 30f && (c.demoing || ab.Moving)) { Step(0.1f, ptr, ab, bd, c); t += 0.1f; }
            long want = DscAbacusCalc.Eval(c.problems[i]); long got = ab.ReadNumber();
            if (got == want) ok++; detail.Add($"{c.problems[i]}={got}" + (got == want ? "" : $"(应 {want})"));
            if (i == 0) { LookSafe(Vector3.Lerp(ac, Bnd(bd.gameObject).center, 0.5f), front + Vector3.up * 0.7f, 1.3f, 45f); Shot("JL" + (id == "WD12_10" ? "22" : "26") + "_" + id + "_打完报结果"); }
        }
        Test(id + " 逐档打题（进位/借位/乘法）全对", ok == c.problems.Count, string.Join("，", detail));
        // 客人自己拨：提示跟着显示
        var b5 = ab.beads.Find(x => x.col == ab.columns - 1 && x.upper && x.order == 1);
        long before = ab.TargetNumber();
        ptr.simRay = new Ray(eye, (b5.t.position - eye).normalized); ptr.simTrigger = true; Step(1f / 60f, ptr, ab, bd, c); ptr.simTrigger = false; Step(0.5f, ptr, ab, bd, c);
        long after = ab.TargetNumber();
        Test(id + " 客人拨十位上珠，提示框显示盘上数", Math.Abs(after - before) == 50 && bd.Get().Contains(after.ToString()), $"{before} → {after}，提示「{bd.Get().Replace("\n", " ")}」");
        LookSafe(Vector3.Lerp(ac, Bnd(bd.gameObject).center, 0.5f), front + Vector3.up * 0.7f, 1.3f, 45f); Shot("JL" + (id == "WD12_10" ? "23" : "27") + "_" + id + "_客人拨珠");
    }

    static string HitInfo(Ray r)
    {
        if (!Physics.Raycast(r, out var h, 15f, ~0, QueryTriggerInteraction.Collide)) return "射线没打到东西";
        var p = h.collider.GetComponentInParent<DscProp>();
        return "射线先打到 " + h.collider.name + "（" + h.distance.ToString("F2") + " m）" + (p ? " 属于 " + p.GetType().Name + "/" + p.name : "");
    }
    static Vector3 Eye(Vector3 c, float dist = 1.2f)
    {   // 站在账房里朝这件看：从屋子中间一侧过来
        var room = new Vector3(10.2f, c.y, -5.0f); var d = room - c; d.y = 0; if (d.sqrMagnitude < 0.01f) d = Vector3.back;
        return c + d.normalized * dist + Vector3.up * 0.45f;
    }
    static void Cam(Vector3 eye) { cam.transform.position = eye; }   // 指提示框前先把"客人"站过去（提示框按客人距离显示/收起）
    static void Point(DscPointer ptr, Component target, Vector3 eye, float sec, params MonoBehaviour[] ms)
    {
        Cam(eye); ptr.simRay = RayTo(target, eye); Step(sec, ptr, ms); ptr.simRay = new Ray(eye, Vector3.up);
    }
    static void Flick(DscPointer ptr, DscAbacus ab, DscAbacus.Bead b, Vector3 eye, params MonoBehaviour[] ms)
    {
        Cam(eye); ptr.simRay = new Ray(eye, (b.t.position - eye).normalized); ptr.simTrigger = true; Step(1f / 60f, ptr, ms); ptr.simTrigger = false;
        ptr.simRay = new Ray(eye, Vector3.up); Step(0.3f, ptr, ms);
    }
    /// <summary>客人站在算盘前看：算牌、算盘、提示框一起进画面。</summary>
    static void LookAbacus(DscAbacus ab, DscHint h, float dist = 0.95f, float fov = 46f)
    {
        var ac = Bnd(ab.gameObject).center; var front = Front(ab);
        var tgt = Vector3.Lerp(ac + front * 0.16f, h ? h.panel.position : ac, 0.42f);   // 算牌、算盘、提示框都进画面
        LookSafe(tgt, front + Vector3.up * 0.62f, dist + 0.2f, fov);
    }

    static void TestStock(DscTeaStocktake st, DscPointer ptr)
    {
        var ab = st.abacus; var hint = st.hint; var lesson = st.lesson;
        st.seed = 7; st.Hook(); st.NewRound();
        var all = new List<MonoBehaviour> { ab, hint, st }; all.AddRange(st.stacks); if (lesson) all.Add(lesson); var M = all.ToArray();
        var ac = Bnd(ab.gameObject).center; var front = Front(ab); var eye = ac + front * 0.75f + Vector3.up * 0.6f;
        var counter = Bnd(ab.gameObject); foreach (var s in st.stacks) counter.Encapsulate(s.GetComponent<Collider>().bounds);
        Fill(counter.center + Vector3.up * 1.1f + front * 0.8f, 1.1f, 4f);
        Cam(eye); Step(0.5f, ptr, M);
        LookSafe(counter.center + Vector3.up * 0.18f, front + Vector3.up * 0.55f, 1.75f, 50f); Shot("JL01_WD10_茶包盘点_开局");
        int total = st.stacks.Sum(s => s.Present);
        var mGs = st.misses.FirstOrDefault(m => m.who == "根叔"); var mMm = st.misses.FirstOrDefault(m => m.who == "妹妹");
        Test("WD10 开局：五摞、账上十五包，柜台上十三包：根叔攥着一包（长凳）、妹妹从边上那摞抱走一包（高脚凳）", st.stacks.Count == 5 && st.ledgerTotal == 15 && total == 13 && mGs != null && mMm != null && mGs.stack != mMm.stack
             && (mMm.stack == st.stacks[0] || mMm.stack == st.stacks[4]) && st.hideSpot && st.genshuSpot && mMm.pack.IsChildOf(st.hideSpot) && mGs.pack.IsChildOf(st.genshuSpot) && ab.TargetNumber() == 0 && hint.Get().Contains("十五包"),
             $"摞 {st.stacks.Count} 账 {st.ledgerTotal} 实有 {total} 根叔那摞 {mGs?.stack?.teaName}（{(mGs != null && mGs.pack.parent ? mGs.pack.parent.name : "无")}） 妹妹那摞 {mMm?.stack?.teaName}（{(mMm != null && mMm.pack.parent ? mMm.pack.parent.name : "无")}） 盘上 {ab.TargetNumber()}");
        if (mMm != null) { var hp = mMm.pack.position; Fill(hp + Vector3.up * 0.9f, 1.0f, 3f); LookSafe(hp, -front + Vector3.up * 1.1f, 0.9f, 45f); Shot("JL02_WD10_妹妹那包_高脚凳上"); }
        if (mGs != null) { var hp = mGs.pack.position; Fill(hp + Vector3.up * 0.9f, 1.0f, 3f); LookSafe(hp, Vector3.forward + Vector3.up * 1.1f, 1.0f, 45f); Shot("JL02b_WD10_根叔那包_门边长凳上"); }
        long sum = 0; int i = 0; bool okAll = true; var det = new List<string>();
        foreach (var s in st.stacks)
        {
            var c = s.GetComponent<Collider>().bounds.center; var e = c + front * 0.7f + Vector3.up * 0.55f;
            var info = HitInfo(new Ray(e, (c - e).normalized));
            Point(ptr, s, e, 0.75f, M);
            if (i == 0) { Step(0.4f, ptr, M); Cam(eye); LookSafe(c, front + Vector3.up * 0.8f, 0.85f, 45f); Shot("JL03_WD10_一包一包点_" + s.teaName); }
            float t = 0; bool abShot = false;
            while (t < 25f && (s.Counting || st.state == DscTeaStocktake.State.Tallying)) { Step(0.1f, ptr, M); t += 0.1f;
                if (i == 0 && !abShot && st.state == DscTeaStocktake.State.Tallying) { abShot = true; Step(0.25f, ptr, M); Cam(eye); LookAbacus(ab, hint, 0.9f); Shot("JL04_WD10_阿忠拨算盘记数_口诀"); } }
            sum += s.counted;
            bool ok = s.counted == s.Present && st.tally == sum && ab.TargetNumber() == sum && !ab.Busy;
            okAll &= ok; det.Add($"{s.teaName} 点得 {s.counted}/实有 {s.Present} 盘上 {ab.TargetNumber()}" + (ok ? "" : $"（应 {sum}；{info}）"));
            i++;
        }
        Test("WD10 逐摞点数、每摞点完算盘加上这摞的数", okAll, string.Join("；", det));
        Cam(eye); Step(0.3f, ptr, M); LookSafe(counter.center + Vector3.up * 0.18f, front + Vector3.up * 0.55f, 1.75f, 50f); Shot("JL05_WD10_五摞点完_少两包");
        Test("WD10 五摞点完：算盘上十三、提示报少了两包", st.state == DscTeaStocktake.State.Short && ab.TargetNumber() == 13 && hint.Get().Contains("少了两包"), "状态 " + st.state + " 盘上 " + ab.TargetNumber());
        var wrong = st.stacks.First(x => !st.misses.Any(m => m.stack == x));
        Point(ptr, wrong, wrong.GetComponent<Collider>().bounds.center + front * 0.7f + Vector3.up * 0.55f, 0.75f, M);
        Test("WD10 指错一摞：提示「这摞是齐的」，还在找", st.state == DscTeaStocktake.State.Short && hint.Get().Contains("是齐的"), hint.Get().Replace("\n", " "));
        int nShot = 0;
        foreach (var m in new[] { mGs, mMm })
        {
            if (m == null) continue;
            var back = m.stack; var bc = back.GetComponent<Collider>().bounds.center; var hp2 = m.pack.position;
            Point(ptr, back, bc + front * 0.7f + Vector3.up * 0.55f, 0.75f, M);
            bool said = hint.Get().Contains(m.who == "根叔" ? "根叔怀里" : "囡囡怀里");
            Step(0.6f, ptr, M); var midp = Vector3.Lerp(hp2, bc, 0.5f);
            Cam(eye); Fill(midp + Vector3.up * 1.0f, 1.3f, 4f); LookSafe(midp + Vector3.up * 0.15f, front + Vector3.up * 0.9f + Vector3.Cross(Vector3.up, front) * 0.3f, Mathf.Max(1.5f, Vector3.Distance(hp2, bc) * 0.9f), 55f);
            Shot(nShot++ == 0 ? "JL06_WD10_根叔那包放回摞顶" : "JL06b_WD10_妹妹那包接回");
            float t2 = 0; while (t2 < 20f && st.state != DscTeaStocktake.State.Short && st.state != DscTeaStocktake.State.Done) { Step(0.1f, ptr, M); t2 += 0.1f; }
            bool last = st.MissingLeft == 0;
            Test("WD10 指出" + m.who + "那摞（" + back.teaName + "）：提示说" + (m.who == "根叔" ? "根叔怀里" : "囡囡怀里") + "、那包飞回、算盘加一" + (last ? "、十五齐了" : "、还差一包"),
                 said && back.Present == back.ledger && ab.TargetNumber() == (last ? 15 : 14) && (last ? st.state == DscTeaStocktake.State.Done && hint.Get().Contains("一包不少") : st.state == DscTeaStocktake.State.Short && hint.Get().Contains("还差 1 包")),
                 $"用时 {t2:F1} s 摞上 {back.Present}/{back.ledger} 盘上 {ab.TargetNumber()} 状态 {st.state}");
        }
        Cam(eye); Fill(counter.center + Vector3.up * 1.1f + front * 0.8f, 1.1f, 4f); LookAbacus(ab, hint, 1.15f, 50f); Shot("JL07_WD10_一包不少_算盘十五");
        // 指算盘：进算盘小游戏
        Point(ptr, ab, eye, 0.8f, M);
        Test("WD10 盘点完指算盘：进算盘小游戏第一关、摆出一张算牌", st.state == DscTeaStocktake.State.Lesson && lesson && lesson.running && lesson.lv == 0 && lesson.CardCount == 1 && ab.TargetNumber() == 0,
             $"状态 {st.state} 关 {lesson?.lv} 牌 {lesson?.CardCount} 盘上 {ab.TargetNumber()}");
        if (lesson) TestLesson(st, lesson, ptr, eye, M);
        // 客人走开 → 回到盘点开局
        cam.transform.position = eye + front * 6f; Step(st.lessonIdleReset + 1.5f, ptr, M);
        Test("WD10 玩小游戏时客人走开（提示收起）超过 " + st.lessonIdleReset + " 秒：回到盘点开局", st.state == DscTeaStocktake.State.Idle && !lesson.running && st.MissingLeft == 2, "状态 " + st.state);
    }

    static void TestLesson(DscTeaStocktake st, DscAbacusLesson ls, DscPointer ptr, Vector3 eye, MonoBehaviour[] M)
    {
        var ab = st.abacus; var hint = st.hint; ls.seed = 11;
        var ac = Bnd(ab.gameObject).center; Fill(ac + Vector3.up * 0.9f + Front(ab) * 0.6f, 1.1f, 3f);
        Cam(eye); Step(0.3f, ptr, M); LookAbacus(ab, hint); Shot("JL08_WD10_算盘小游戏_第一关_翻牌");
        // 第一关第一题：客人自己拨珠（指珠 + 扳机）
        long n0 = ls.targets[0]; int col = ab.columns;
        if (n0 >= 5) Flick(ptr, ab, ab.beads.Find(x => x.col == col && x.upper && x.order == 1), eye, M);
        if (n0 % 5 > 0) Flick(ptr, ab, ab.beads.Find(x => x.col == col && !x.upper && x.order == n0 % 5), eye, M);
        Step(0.2f, ptr, M);
        Test("第一关：客人指珠扳机拨出牌上的数，提示说对了", ab.TargetNumber() == n0 && (ls.msg.Contains("对了") || ls.q == 1), $"牌 {n0} 盘上 {ab.TargetNumber()} 提示「{hint.Get().Replace("\n", " ")}」");
        Cam(eye); LookAbacus(ab, hint, 0.8f); Shot("JL09_WD10_客人拨珠_打对了");
        string[] names = { "JL10_第一关_五题打完", "JL11_第二关_加加看_五张牌", "JL12_第三关_和对手比快", "JL13_第四关_两位数加两位数", "JL14_第五关_五位加五位" };
        for (int lv = 0; lv < 5; lv++)
        {
            if (lv > 0)
            {
                Point(ptr, hint, eye, 0.8f, M);   // 一关打完，指提示进下一关
                if (ls.lv != lv) { Test("第" + (lv + 1) + "关：指提示进下一关", false, "还在第 " + (ls.lv + 1) + " 关"); return; }
                Cam(eye); Step(0.3f, ptr, M); LookAbacus(ab, hint); Shot(names[lv]);
            }
            int guard = 0; var det = new List<string>(); bool kjSeen = false;
            while (!ls.levelDone && guard++ < 12)
            {
                int q = ls.q;
                for (int s = ls.step; s < ls.targets.Count; s++)
                {
                    ab.SetNumber(ls.targets[s]); Step(0.15f, ptr, M);
                    if (!string.IsNullOrEmpty(ls.kj)) kjSeen = true;
                    if (lv == 3 && q == 0 && s == 1) { Cam(eye); Step(0.3f, ptr, M); LookAbacus(ab, hint, 0.85f); Shot("JL15_第四关_加完显示口诀"); }
                    if (lv == 4 && q == 4 && s == 2) { Cam(eye); Step(0.3f, ptr, M); LookAbacus(ab, hint, 0.95f); Shot("JL16_第五关_趣味打法_逢几加几"); }
                }
                det.Add(string.Join("→", ls.targets));
                float t = 0; while (t < 6f && ls.q == q && !ls.levelDone) { Step(0.1f, ptr, M); t += 0.1f; }
            }
            Test("第" + (lv + 1) + "关 " + DscAbacusLesson.Levels[lv].name + "：五题打完" + (lv >= 1 ? "、口诀跟着显示" : ""), ls.levelDone && (lv == 0 || kjSeen) && (lv != 4 || det.Last().EndsWith("987654321")),
                 $"题 {string.Join("；", det)} 输赢 {ls.win}:{ls.lose}");
            if (lv == 0) { Cam(eye); Step(0.2f, ptr, M); LookAbacus(ab, hint); Shot(names[0]); }
        }
        Cam(eye); Step(0.2f, ptr, M); LookAbacus(ab, hint); Shot("JL17_第五关打完_五关通关");
        // 第三关对手计时：不打，等对手先打出
        ls.Begin(2); Step(21f, ptr, M);
        Test("第三关：客人不打，对手先打出、三张牌归对手", ls.lose >= 3, $"对手赢 {ls.lose} 张");
        Test("口诀：4 加 3 念「三下五去二」、9 加 1 念「一去九进一」、9999 加 1 连进", DscKoujue.Seq(4, 3) == "三下五去二" && DscKoujue.Seq(9, 1) == "一去九进一" && DscKoujue.Seq(9999, 1).Split('，').Length >= 4,
             $"{DscKoujue.Seq(4, 3)} / {DscKoujue.Seq(9, 1)} / {DscKoujue.Seq(9999, 1)}");
        ls.Begin(0);
    }

    static void TestInk(DscInkstone k, DscPointer ptr)
    {
        var c = Bnd(k.gameObject).center; var sb = k.stoneGroup ? Bnd(k.stoneGroup.gameObject) : Bnd(k.gameObject);
        var front = Vector3.ProjectOnPlane(k.transform.forward, Vector3.up).normalized; if (front.sqrMagnitude < 0.5f) front = Vector3.forward;
        Fill(c + Vector3.up * 0.8f + front * 0.4f, 1.0f, 3f);
        var dir = (front + Vector3.up * 1.3f);
        LookSafe(c, dir, 0.55f, 40f); Shot("JL30_WD13_书桌砚台_原样");
        var eye = c + front * 0.6f + Vector3.up * 0.5f; var stickHome = k.inkstick ? k.inkstick.position : Vector3.zero;
        ptr.simRay = RayTo(k, eye); Step(0.7f, ptr, k); ptr.simRay = new Ray(eye, Vector3.up);
        Step(0.7f, ptr, k); LookSafe(c, dir, 0.55f, 40f); Shot("JL31_WD13_砚台_水滴加水");
        Step(1.2f, ptr, k);
        Test("WD13 指砚台第一下：水滴加水，砚堂出一汪清水", k.water > 0.8f && k.ink < 0.2f && k.step == 1, $"水 {k.water:F2} 墨 {k.ink:F2}");
        ptr.simRay = RayTo(k, eye); Step(0.7f, ptr, k); ptr.simRay = new Ray(eye, Vector3.up);
        Step(1.6f, ptr, k); LookSafe(c, dir, 0.5f, 40f); Shot("JL32_WD13_砚台_研墨");
        Step(2.5f, ptr, k);
        var tip = k.inkstick ? k.inkstick.GetComponent<Renderer>().bounds : new Bounds();
        var well = k.stoneGroup.TransformPoint(k.wellLocal);
        Test("WD13 第二下：墨锭立起在砚堂里磨、水变黑", k.ink > 0.5f && k.inkstick && Mathf.Abs(tip.min.y - well.y) < 0.012f, $"墨 {k.ink:F2}，墨锭底 y {tip.min.y:F3} 砚堂 y {well.y:F3}");
        Step(0.5f, ptr, k); LookSafe(c, dir, 0.55f, 40f); Shot("JL33_WD13_砚台_磨好一汪墨");
        ptr.simRay = RayTo(k, eye); Step(0.7f, ptr, k); ptr.simRay = new Ray(eye, Vector3.up); Step(1.5f, ptr, k);
        Test("WD13 第三下：墨锭放回原位", k.inkstick && Vector3.Distance(k.inkstick.position, stickHome) < 0.001f && !k.grinding, $"偏 {Vector3.Distance(k.inkstick.position, stickHome):F4} m");
        LookSafe(c, dir, 0.55f, 40f); Shot("JL34_WD13_砚台_墨锭放回");
    }

    static void TestTea(DscTeaSet ts, DscPointer ptr)
    {
        var c = Bnd(ts.gameObject).center; var side = Vector3.Cross(Vector3.up, (ts.SpoutWorld - ts.pot.position).normalized);
        Fill(c + Vector3.up * 0.8f + side * 0.5f, 1.0f, 3f);
        var dir = side + Vector3.up * 0.6f;
        LookSafe(c, dir, 0.75f, 40f); Shot("JL35_WD01_茶具_原样");
        var home = ts.pot.position; var eye = c + side * 0.9f + Vector3.up * 0.6f;
        ptr.simRay = RayTo(ts, eye); Step(0.7f, ptr, ts); ptr.simRay = new Ray(eye, Vector3.up);
        Test("WD01 指茶具：开始倒茶", ts.Pouring, "");
        Step(1.2f, ptr, ts); LookSafe(c, dir, 0.75f, 40f); Shot("JL36_WD01_倒第一杯");
        Step(1.0f, ptr, ts); LookSafe(ts.cups[0].position, dir, 0.4f, 40f); Shot("JL37_WD01_茶水入杯特写");
        float t = 0; while (t < 30f && ts.Pouring) { Step(0.1f, ptr, ts); t += 0.1f; }
        Step(1.2f, ptr, ts);
        bool full = ts.fill.All(f => f > 0.6f);
        Test("WD01 四杯都倒上、壶回原位", full && Vector3.Distance(ts.pot.position, home) < 0.003f, $"用时 {t:F1} s 杯 {string.Join("/", ts.fill.Select(f => f.ToString("F2")))} 壶偏 {Vector3.Distance(ts.pot.position, home):F3} m");
        LookSafe(c, dir, 0.75f, 40f); Shot("JL38_WD01_四杯倒满");
        // 邓世昌手持：直接摆壶的姿态
        ts.EmptyCups(); ts.SetHandHeld(true);
        var cup = ts.cups[1]; var cupTop = Bnd(cup.gameObject).max.y;
        var ax = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(ts.SpoutWorld - ts.pot.position, Vector3.up).normalized);
        var r0 = ts.pot.rotation; float best = 0; Quaternion rq = r0;
        foreach (var a in new[] { 45f, -45f }) { ts.pot.rotation = Quaternion.AngleAxis(a, ax) * r0; var dy = ts.SpoutWorld.y - (ts.grip ? ts.grip.position.y : ts.pot.position.y); if (dy < best) { best = dy; rq = ts.pot.rotation; } }
        ts.pot.rotation = rq; ts.pot.position += new Vector3(cup.position.x, cupTop + 0.05f, cup.position.z) - ts.SpoutWorld;
        Step(1.0f, ptr, ts);
        Test("WD01 手持倒（只看壶的姿态）：壶嘴压低就出水，落进下面那只杯", ts.fill[1] > 0.3f && ts.fill[0] < 0.01f, "杯 " + string.Join("/", ts.fill.Select(f => f.ToString("F2"))));
        LookSafe(c, dir, 0.75f, 40f); Shot("JL39_WD01_手持倒茶姿态");
        ts.SetHandHeld(false); ts.EmptyCups();
    }

    static void TestGuns(List<DscCannon> guns, DscGunnery gy, DscPointer ptr)
    {
        var deck = Object.FindObjectsOfType<DscSeaDeck>(true).FirstOrDefault(); if (deck) deck.SetDeck(true, cam);
        var g = guns[0]; var b = Bnd(g.gameObject); var h = gy && gy.hints.Count > 0 ? gy.hints[0] : null;
        var M = new List<MonoBehaviour> { g }; if (gy) { M.Add(gy); M.AddRange(gy.hints); } var MM = M.ToArray();
        var flat = Vector3.ProjectOnPlane(g.BoreDir, Vector3.up).normalized; var side = Vector3.Cross(Vector3.up, flat).normalized;
        var stand = b.center - flat * 2.2f + Vector3.up * 1.25f;    // 客人站在炮后
        Fill(b.center + Vector3.up * 1.5f - flat * 1.0f, 1.5f, 6f);
        // 炮口朝海：炮口前 0.5 m 没有舷墙（开了炮门）
        var probe = g.MuzzlePos + flat * 0.5f; bool blocked = false;
        if (deck) foreach (var r in deck.deckRoot.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("船舷") && r.bounds.Contains(new Vector3(probe.x, r.bounds.center.y, probe.z)) && probe.y < r.bounds.max.y) blocked = true;
        Test("WD04 炮口对着海面：炮膛朝外舷、炮口前开了炮门", Mathf.Abs(Vector3.Dot(flat, Vector3.right)) > 0.95f && !blocked, $"炮膛 {flat.ToString("F2")} 炮口 {g.MuzzlePos.ToString("F2")} 挡 {blocked}");
        Cam(stand); Step(0.6f, ptr, MM);
        cam.fieldOfView = 55f; cam.transform.position = stand + side * 0.6f; cam.transform.LookAt(g.MuzzlePos + flat * 40f + Vector3.down * 1.5f); Shot("JL40_WD04_炮口对着海面_浮靶");
        Test("WD04 炮术提示：客人走到炮后，提示框报三座浮靶", h && h.Shown && h.Get().Contains("浮靶") && gy.targets.Count == 3, h ? h.Get().Replace("\n", " ") : "无提示");
        cam.fieldOfView = 50f; cam.transform.position = stand + side * 0.3f; cam.transform.LookAt(h ? h.panel.position : b.center); Shot("JL41_WD04_炮术提示");
        var homePos = g.carriage.position; var mz0 = g.MuzzlePos;
        g.targetElev = 9f; Step(3.0f, ptr, MM);
        Test("WD04 俯仰：炮管骨转动、炮口抬起", g.MuzzlePos.y > mz0.y + 0.05f, $"炮口 y {mz0.y:F3} → {g.MuzzlePos.y:F3}（仰 {g.elev:F1}°）");
        g.targetElev = 2f; g.targetYaw = 20f; Step(1.0f, ptr, MM);
        Test("WD04 转向慢（≤8°/s）", g.yaw <= 8.2f && g.yaw > 5f, $"1 秒转 {g.yaw:F1}°");
        Step(2.5f, ptr, MM);
        Test("WD04 转向限 ±20°", Mathf.Abs(g.yaw - 20f) < 0.5f, $"{g.yaw:F1}°");
        // 瞄一号浮靶：方向对准，仰角按射程表（75 m + 12 m/度）
        var t1 = gy.targets[0]; var tp = t1.transform.position; float dist = Vector3.ProjectOnPlane(tp - g.MuzzlePos, Vector3.up).magnitude;
        g.AimAt(tp); g.targetElev = Mathf.Clamp((dist - g.rangeAt0) / g.rangePerDeg, g.elevLimit.x, g.elevLimit.y); Step(5f, ptr, MM);
        var eye = b.center + side * 2.2f + Vector3.up * 1.0f;
        Point(ptr, g, eye, 0.7f, MM); Step(1.7f, ptr, MM);
        Test("WD04 指炮装填：炮车边一颗实心弹进膛", g.loaded, $"loaded={g.loaded}");
        bool fired = false; g.onFired.AddListener((o, d) => fired = true);
        Cam(eye); ptr.simRay = RayTo(g, eye); float tf = 0f; while (!fired && tf < 1.5f) { Step(1f / 60f, ptr, MM); tf += 1f / 60f; } ptr.simRay = new Ray(eye, Vector3.up);
        Step(0.04f, ptr, MM); float fl = g.flash ? g.flash.intensity : 0f;
        cam.fieldOfView = 50f; cam.transform.position = b.center - flat * 2.6f + side * 2.4f + Vector3.up * 1.6f; cam.transform.LookAt(g.MuzzlePos + flat * 1.5f); Shot("JL42_WD04_开火_火光炮烟后坐");
        Step(0.1f, ptr, MM);
        float back = Vector3.Distance(g.carriage.position, homePos);
        Test("WD04 再指一下开火：火光亮且封顶、后坐", fired && back > 0.3f && fl > 0.5f && fl <= g.flashMax + 1e-3f, $"后坐 {back:F2} m 火光 {fl:F2}（上限 {g.flashMax:F1}）");
        Vector3 impact = Vector3.zero; bool splashed = false; g.onSplash.AddListener(p => { splashed = true; impact = p; });
        float tw = 0f; bool midShot = false;
        while (!splashed && tw < 6f)
        {
            Step(1f / 30f, ptr, MM); tw += 1f / 30f;
            if (!midShot && g.Shot && Vector3.Distance(g.Shot.position, g.MuzzlePos) > g.lastRange * 0.45f)
            { midShot = true; cam.fieldOfView = 40f; cam.transform.position = g.Shot.position - flat * 12f + Vector3.up * 3f + side * 4f; cam.transform.LookAt(tp + Vector3.up * 2f); Shot("JL43_WD04_炮弹飞向一号浮靶"); }
        }
        Step(0.7f, ptr, MM);
        Test("WD04 按射程表瞄准一号浮靶：打中，靶幕倒下、提示报命中", splashed && gy.lastHit == t1 && t1.down && h.Get().StartsWith("命中"),
             $"射程 {g.lastRange:F0} m 靶距 {dist:F0} m 落点离靶 {Vector3.ProjectOnPlane(impact - tp, Vector3.up).magnitude:F1} m；提示「{h.Get().Replace("\n", " ")}」");
        cam.fieldOfView = 45f; cam.transform.position = tp - flat * 26f + side * 10f + Vector3.up * 5f; cam.transform.LookAt(tp + Vector3.up * 3f); Shot("JL44_WD04_命中_水柱_靶幕倒下");
        Step(1.6f, ptr, MM); cam.transform.position = tp - flat * 26f + side * 10f + Vector3.up * 5f; cam.transform.LookAt(tp + Vector3.up * 1.5f); Shot("JL45_WD04_命中后靶幕倒伏");
        Cam(stand); Step(0.3f, ptr, MM); cam.fieldOfView = 50f; cam.transform.position = stand + side * 0.3f; cam.transform.LookAt(h.panel.position); Shot("JL46_WD04_提示_命中");
        Step(2.5f, ptr, MM);
        Test("WD04 2.5 秒后拉回原位", Vector3.Distance(g.carriage.position, homePos) < 0.01f, $"偏 {Vector3.Distance(g.carriage.position, homePos):F3} m");
        Test("WD04 没装弹点放不响", !g.Fire(), "");
        // 第二炮：故意压低 3 度 → 打近了，提示报"近了、抬高"
        g.targetElev = g.elev - 3f; Step(1.5f, ptr, MM);
        Point(ptr, g, eye, 0.7f, MM); Step(1.7f, ptr, MM);
        splashed = false; fired = false; Cam(eye); ptr.simRay = RayTo(g, eye); tf = 0f; while (!fired && tf < 1.5f) { Step(1f / 60f, ptr, MM); tf += 1f / 60f; } ptr.simRay = new Ray(eye, Vector3.up);
        tw = 0f; while (!splashed && tw < 7f) { Step(1f / 30f, ptr, MM); tw += 1f / 30f; }
        Test("WD04 压低 3 度再打：落近了，提示报「近了」「抬高」", splashed && gy.lastHit == null && h.Get().Contains("近了") && h.Get().Contains("抬高"), "提示「" + h.Get().Replace("\n", " ") + "」");
        Cam(stand); Step(0.3f, ptr, MM); cam.fieldOfView = 50f; cam.transform.position = stand + side * 0.3f; cam.transform.LookAt(h.panel.position); Shot("JL47_WD04_提示_没打中_近了");
        Step(3.0f, ptr, MM);
        int np = g.splash ? g.splash.particleCount : 0;
        cam.fieldOfView = 34f; cam.transform.position = stand; cam.transform.LookAt(impact + Vector3.up * 5f); Shot("JL48_WD04_甲板上看落海水柱");
        if (deck) deck.SetDeck(false, cam);
        if (guns.Count > 1) { var g2 = guns[1]; var m2 = g2.MuzzlePos; g2.targetElev = -4f; Step(2f, ptr, g2); Test("WD04 第二门炮俯仰", g2.MuzzlePos.y < m2.y - 0.02f, $"炮口 y {m2.y:F3} → {g2.MuzzlePos.y:F3}"); }
    }
}
