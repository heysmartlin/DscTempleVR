// 交互道具：导入模型 → 换 URP 材质（关环境反射，防斜看泛白）→ 挂组件、碰撞体、音源 → 存预制体
// → 测试场景里逐件跑交互（编辑器逐帧步进）并截图、写测试报告。批处理入口 DscInteractBuild.BatchBuild。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Dsc.Interact;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class DscInteractBuild
{
    const string R = "Assets/DscInteract/";
    const string W = @"C:\dsc_work\interact1214";
    const string LIB = @"C:\3DProjects\DengShichang\道具拆件_20261208";
    static readonly List<string> L = new List<string>();
    static readonly List<string> T = new List<string>();     // 测试结果
    static void Log(string s) { L.Add(s); Debug.Log("[IA] " + s); }
    static void Test(string name, bool ok, string detail) { T.Add((ok ? "PASS" : "FAIL") + "\t" + name + "\t" + detail); Log((ok ? "PASS " : "FAIL ") + name + " " + detail); }
    static string Shots => Path.Combine(W, "shots");

    [MenuItem("DSC/交互道具/重建预制体并测试")]
    public static void BatchBuild()
    {
        try
        {
            Import();
            var pf = BuildPrefabs();
            RunTests(pf);
            SaveDemoScene(pf);
        }
        catch (Exception e) { Log("ERROR " + e); }
        finally
        {
            File.WriteAllLines(Path.Combine(W, "unity_ia_log.txt"), L, Encoding.UTF8);
            File.WriteAllLines(Path.Combine(W, "test_report.tsv"), T, Encoding.UTF8);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }

    // ---------------------------------------------------------------- 导入
    static void Import()
    {
        var files = Directory.GetFiles(Path.Combine(W, "models"), "*.glb").ToList();
        foreach (var d in new[] { "Models", "Audio", "Materials", "Prefabs", "Scenes", "Fonts" }) Directory.CreateDirectory(R + d);
        // 12-15：宗祠场景里秤架 HB10 的拆件（同一件混元素材拆开）、木牌字体（霞鹜文楷 TC，OFL）
        files.Add(@"C:\dsc_work\interact1215\models\HB10_杆秤架_拆件.glb");
        // 12-16：克利夫兰美术馆 CC0 墨锭（减面、改墨黑）；BoatAttack 水花/烟团贴图（Unity Companion License）
        files.Add(@"C:\dsc_work\interact1216\models\cma_inkstick.glb");
        // 12-17：铜官窑茶壶（Sketchfab，HUNNU Intangible Cultural Heritage Research Center，CC-BY）；茶席蓝印花布、系统提示框、算牌图集（自绘）
        files.Add(@"C:\dsc_work\interact1216\models\tg_teapot.glb");
        Directory.CreateDirectory(R + "Textures");
        foreach (var (src, dst) in new[] { (@"C:\dsc_work\interact1216\dl\boat\WaterSplashes_rgba.png", "BA_WaterSplashes_4x4.png"), (@"C:\dsc_work\interact1216\dl\boat\WispySmoke03b_8x8.png", "BA_WispySmoke_8x8.png"), (@"C:\dsc_work\interact1216\dl\boat\LICENSE.md", "BoatAttack_LICENSE.md") })
            File.Copy(src, R + "Textures/" + dst, true);
        foreach (var t in new[] { "tex_茶席_蓝印花布.png", "tex_系统提示框.png", "tex_算牌图集.png" }) File.Copy(Path.Combine(@"C:\dsc_work\interact1216\models", t), R + "Textures/" + t, true);
        foreach (var f in new[] { "LXGWWenKaiTC-Medium.ttf", "LXGWWenKaiTC_OFL.txt" }) File.Copy(Path.Combine(@"C:\dsc_work\fonts", f), R + "Fonts/" + f, true);

        files.Add(Path.Combine(LIB, @"P03_算盘\P03-01_算盘_拆件.glb"));
        files.Add(Path.Combine(LIB, @"P19_红伞\P19-01_红伞.glb"));
        foreach (var f in files) { File.Copy(f, R + "Models/" + Path.GetFileName(f), true); Log("model " + Path.GetFileName(f)); }
        foreach (var f in Directory.GetFiles(Path.Combine(W, "audio"), "*.wav")) File.Copy(f, R + "Audio/" + Path.GetFileName(f), true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var t in new[] { "BA_WaterSplashes_4x4.png", "BA_WispySmoke_8x8.png" })
        {
            var ti = AssetImporter.GetAtPath(R + "Textures/" + t) as TextureImporter; if (!ti) continue;
            ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 1024; ti.mipmapEnabled = true; ti.sRGBTexture = true; ti.SaveAndReimport();
        }
        foreach (var (t, max, clamp) in new[] { ("tex_茶席_蓝印花布.png", 2048, false), ("tex_系统提示框.png", 1024, true), ("tex_算牌图集.png", 2048, true) })
        {
            var ti = AssetImporter.GetAtPath(R + "Textures/" + t) as TextureImporter; if (!ti) { Log("WARN 没导入贴图 " + t); continue; }
            ti.textureType = TextureImporterType.Default; ti.alphaIsTransparency = true; ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.maxTextureSize = max; ti.mipmapEnabled = true; ti.sRGBTexture = true; ti.anisoLevel = 8; ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
        }
    }
    static GameObject Model(string stem) { var g = AssetDatabase.LoadAssetAtPath<GameObject>(R + "Models/" + stem + ".glb"); if (!g) throw new Exception("缺模型 " + stem); return g; }
    static AudioClip Sfx(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>(R + "Audio/" + n + ".wav");
    static Transform F(Transform root, string name) { foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; throw new Exception("找不到节点 " + name + " in " + root.name); }
    static Transform Fo(Transform root, string name) { foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c; return null; }

    // 材质：glTF → URP/Lit；金属度压到 ≤0.35、光滑度 ≤0.5、关环境反射，双面
    static Material Conv(Material m, string prop)
    {
        var safe = Regex.Replace(prop + "_" + m.name, @"[^\w\-]", "_");
        var path = R + "Materials/" + safe + ".mat";
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var n = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!n) { n = new Material(lit); AssetDatabase.CreateAsset(n, path); }
        n.shader = lit;
        Texture tex = null; foreach (var k in new[] { "baseColorTexture", "_BaseMap", "_MainTex" }) if (m.HasProperty(k) && m.GetTexture(k)) { tex = m.GetTexture(k); break; }
        Color col = Color.white; foreach (var k in new[] { "baseColorFactor", "_BaseColor", "_Color" }) if (m.HasProperty(k)) { col = m.GetColor(k); break; }
        float met = 0f, rough = 0.6f;
        foreach (var k in new[] { "metallicFactor", "_Metallic" }) if (m.HasProperty(k)) { met = m.GetFloat(k); break; }
        if (m.HasProperty("roughnessFactor")) rough = m.GetFloat("roughnessFactor"); else if (m.HasProperty("_Smoothness")) rough = 1f - m.GetFloat("_Smoothness");
        n.SetTexture("_BaseMap", tex); n.SetColor("_BaseColor", col);
        n.SetFloat("_Metallic", Mathf.Min(met, 0.35f)); n.SetFloat("_Smoothness", Mathf.Clamp(1f - rough, 0.1f, 0.5f));
        n.SetFloat("_EnvironmentReflections", 0f); n.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        n.SetFloat("_Cull", 0f); n.doubleSidedGI = true;
        EditorUtility.SetDirty(n); return n;
    }
    static void FixMats(GameObject g, string prop)
    {
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            r.sharedMaterials = r.sharedMaterials.Select(m => m ? Conv(m, prop) : m).ToArray();
        }
    }
    static Bounds RB(GameObject g, bool activeOnly = true)
    {
        var rs = g.GetComponentsInChildren<Renderer>(!activeOnly).Where(r => !(r is ParticleSystemRenderer) && (!activeOnly || r.gameObject.activeInHierarchy)).ToArray();
        if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
    static void PointerBox(GameObject root)
    {
        var b = RB(root); var bc = root.AddComponent<BoxCollider>(); bc.isTrigger = true;
        bc.center = root.transform.InverseTransformPoint(b.center); bc.size = Vector3.Max(root.transform.InverseTransformVector(b.size).Abs(), Vector3.one * 0.05f);
    }
    static AudioSource Src(GameObject g)
    {
        var a = g.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = 1f; a.minDistance = 0.6f; a.maxDistance = 15f; a.rolloffMode = AudioRolloffMode.Logarithmic; return a;
    }
    static GameObject Root(string name, GameObject model, out Transform m)
    {
        var root = new GameObject(name);
        var inst = (GameObject)Object.Instantiate(model, root.transform); inst.name = "model";
        foreach (var a in inst.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(a);
        foreach (var a in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
        m = inst.transform; return root;
    }
    static GameObject Save(GameObject root, string file)
    {
        var p = R + "Prefabs/" + file + ".prefab";
        var pf = PrefabUtility.SaveAsPrefabAsset(root, p); Object.DestroyImmediate(root);
        Log("prefab " + p); return pf;
    }

    // ---------------------------------------------------------------- 预制体
    class PF { public GameObject abacus, ink, umb, scale, go, gun, shell, casing, hb10, inkHy, teaHy, packHy, teaTg; }
    static PF BuildPrefabs()
    {
        var pf = new PF();
        AudioClip muyu = Sfx("confirm_muyu");

        // 炮弹/弹壳（速射炮要引用）
        foreach (var (stem, file) in new[] { ("P29-02_炮弹", "炮弹_P29-02"), ("P29-03_弹壳", "弹壳_P29-03") })
        {
            var r = Root(file, Model(stem), out _); FixMats(r, "P29"); var p = Save(r, file);
            if (stem.Contains("炮弹")) pf.shell = p; else pf.casing = p;
        }

        // ---- 算盘 P03（拆件版，91 粒）
        {
            var root = Root("交互_算盘_P03", Model("P03-01_算盘_拆件"), out var m); FixMats(root, "P03");
            var c = root.AddComponent<DscAbacus>(); c.propId = "P03-01"; c.displayName = "算盘";
            var js = File.ReadAllText(Path.Combine(LIB, @"P03_算盘\P03-01_算盘_拆件_登记.json"), Encoding.UTF8);
            var rx = new Regex("\"(P03-01_bead_r(\\d\\d)_([lu])(\\d))\":\\s*\\{\\s*\"blender_y_offset_range\":\\s*\\[\\s*([-\\d.eE]+),\\s*([-\\d.eE]+)\\s*\\]");
            int nAct = 0;
            foreach (Match mm in rx.Matches(js))
            {
                var t = F(m, mm.Groups[1].Value);
                float a = float.Parse(mm.Groups[5].Value), b = float.Parse(mm.Groups[6].Value);
                float lo = -b, hi = -a; bool upper = mm.Groups[3].Value == "u";     // Blender Y → Unity -Z
                var dp = t.parent.InverseTransformDirection(root.transform.TransformDirection(Vector3.forward)).normalized;
                float mag = Mathf.Max(Mathf.Abs(lo), Mathf.Abs(hi)); bool canPlus = hi > 1e-4f;
                var bd = new DscAbacus.Bead { t = t, col = int.Parse(mm.Groups[2].Value), upper = upper, order = int.Parse(mm.Groups[4].Value) };
                var cur = t.localPosition;
                if (!upper) { if (canPlus) { bd.active = true; bd.activeLocal = cur; bd.restLocal = cur + dp * mag; } else { bd.restLocal = cur; bd.activeLocal = cur - dp * mag; } }
                else { if (canPlus) { bd.restLocal = cur; bd.activeLocal = cur + dp * mag; } else { bd.active = true; bd.activeLocal = cur; bd.restLocal = cur - dp * mag; } }
                if (bd.active) nAct++;
                c.beads.Add(bd);
            }
            Log($"abacus beads {c.beads.Count} active {nAct}");
            c.clickClip = Sfx("bead_click"); c.rattleClip = Sfx("abacus_rattle"); c.knockClip = Sfx("wood_tap"); c.confirmClip = muyu;
            c.audioSource = Src(root); PointerBox(root);
            pf.abacus = Save(root, "交互_算盘_P03");
        }

        // ---- 砚台 P05（盖、缺角、碎块）
        {
            var root = Root("交互_砚台_P05", Model("P05-01_砚台"), out var m); FixMats(root, "P05");
            var c = root.AddComponent<DscInkstone>(); c.propId = "P05-01"; c.displayName = "砚台";
            var body = F(m, "P05-01_body"); var chip = F(m, "P05-01_body_chipped"); var piece = F(m, "P05-01_chip_piece"); var lid = F(m, "P05-01_lid");
            var g = new GameObject("砚身组").transform; g.SetParent(body.parent, false); g.position = body.position; g.rotation = body.rotation;
            foreach (var t in new[] { body, chip, piece, lid }) t.SetParent(g, true);
            c.stoneGroup = g; c.body = body.gameObject; c.bodyChipped = chip.gameObject; c.chipPiece = piece.gameObject; c.lid = lid.gameObject;
            piece.gameObject.SetActive(false); chip.gameObject.SetActive(false);
            c.lidClosedLocal = lid.localPosition; c.lidClosedRot = lid.localRotation;
            var bw = RB(body.gameObject);
            var ow = new Vector3(root.transform.position.x + 0.33f, root.transform.position.y, lid.position.z);   // 开盖后平放在底座右侧桌面
            c.lidOpenLocal = g.InverseTransformPoint(ow); c.lidOpenRot = lid.localRotation * Quaternion.Euler(0, 8f, 0);
            var bc = g.gameObject.AddComponent<BoxCollider>(); bc.center = g.InverseTransformPoint(bw.center); bc.size = g.InverseTransformVector(bw.size).Abs();
            var pc = piece.gameObject.AddComponent<BoxCollider>();
            c.kaClip = Sfx("ink_ka"); c.tapClip = Sfx("wood_tap"); c.confirmClip = muyu; c.audioSource = Src(root);
            PointerBox(root);
            pf.ink = Save(root, "交互_砚台_P05");
        }

        // ---- 红伞 P19
        {
            var root = Root("交互_红伞_P19", Model("P19-01_红伞"), out var m); FixMats(root, "P19");
            var c = root.AddComponent<DscUmbrella>(); c.propId = "P19-01"; c.displayName = "红伞";
            c.smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (c.smr)
            {
                var mesh = c.smr.sharedMesh; var idx = new int[4];
                var keys = new[] { "025", "050", "075", "100" };
                for (int i = 0; i < 4; i++) { idx[i] = i; for (int k = 0; k < mesh.blendShapeCount; k++) if (mesh.GetBlendShapeName(k).Contains(keys[i])) idx[i] = k; }
                c.closeShapes = idx;
                Log("umbrella shapes " + string.Join(",", Enumerable.Range(0, mesh.blendShapeCount).Select(k => mesh.GetBlendShapeName(k))) + " → " + string.Join(",", idx));
            }
            else Log("WARN 红伞没有 SkinnedMeshRenderer");
            c.gripL = Fo(m, "GRIP_L"); if (c.gripL) c.gripLOpenLocal = c.gripL.localPosition;
            c.openClip = Sfx("umbrella"); c.confirmClip = muyu; c.audioSource = Src(root);
            PointerBox(root);
            pf.umb = Save(root, "交互_红伞_P19");
        }

        // ---- 杆秤 P07
        {
            var root = Root("交互_杆秤_P07", Model("P07-01_杆秤"), out var m); FixMats(root, "P07");
            var c = root.AddComponent<DscSteelyard>(); c.propId = "P07-01"; c.displayName = "杆秤";
            c.beam = F(m, "P07-01_beam"); c.pan = F(m, "P07-01_pan"); c.poise = F(m, "P07-01_poise"); c.stand = F(m, "P07-01_stand");
            c.mark0 = F(m, "MARK_0"); c.mark1kg = F(m, "MARK_1KG"); c.hook = F(m, "HOOK");
            var load = F(m, "pan_LOAD");
            var tea = GameObject.CreatePrimitive(PrimitiveType.Sphere); tea.name = "茶叶堆"; Object.DestroyImmediate(tea.GetComponent<Collider>());
            tea.transform.SetParent(c.pan, false); tea.transform.position = load.position + Vector3.up * 0.006f; tea.transform.localScale = new Vector3(0.16f, 0.03f, 0.16f);
            var tm = AssetDatabase.LoadAssetAtPath<Material>(R + "Materials/P07_茶叶.mat");
            if (!tm) { tm = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(tm, R + "Materials/P07_茶叶.mat"); }
            tm.SetColor("_BaseColor", new Color(0.20f, 0.17f, 0.09f)); tm.SetFloat("_Smoothness", 0.15f); tm.SetFloat("_EnvironmentReflections", 0f); tm.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            tea.GetComponent<Renderer>().sharedMaterial = tm; tea.SetActive(false); c.teaPile = tea.transform;
            c.tickClip = Sfx("wood_tap"); c.confirmClip = muyu; c.audioSource = Src(root);
            PointerBox(root);
            pf.scale = Save(root, "交互_杆秤_P07");
        }

        // ---- 秤架 HB10（宗祠茶庄账房里那件混元秤架拆开：立柱不动、秤杆绕立柱顶转、链砣沿杆挪、两只吊盘始终下垂）
        {
            var root = Root("交互_杆秤架_HB10", Model("HB10_杆秤架_拆件"), out var m); FixMats(root, "HB10");
            var c = root.AddComponent<DscSteelyard>(); c.propId = "HB10"; c.displayName = "秤架";
            c.beam = F(m, "HB10_beam"); c.pan = F(m, "HB10_pan"); c.poise = F(m, "HB10_poise"); c.stand = F(m, "HB10_stand");
            c.mark0 = F(m, "MARK_0"); c.mark1kg = F(m, "MARK_1KG"); c.hook = F(m, "HOOK");
            c.travel = Vector3.Distance(c.mark0.localPosition, c.mark1kg.localPosition) * 2.2f - 0.002f;
            c.teaKgFull = 1.8f; c.degPerKg = 40f; c.maxDeg = 12f; c.slideKgPerSec = 0.9f;
            var load = F(m, "pan_LOAD");
            var tea = GameObject.CreatePrimitive(PrimitiveType.Sphere); tea.name = "茶叶堆"; Object.DestroyImmediate(tea.GetComponent<Collider>());
            tea.transform.SetParent(c.pan, false); tea.transform.position = load.position + Vector3.up * 0.004f; tea.transform.localScale = new Vector3(0.13f, 0.035f, 0.13f);
            var tm = AssetDatabase.LoadAssetAtPath<Material>(R + "Materials/P07_茶叶.mat");
            tea.GetComponent<Renderer>().sharedMaterial = tm; tea.SetActive(false); c.teaPile = tea.transform;
            c.tickClip = Sfx("wood_tap"); c.confirmClip = muyu; c.audioSource = Src(root);
            PointerBox(root);
            pf.hb10 = Save(root, "交互_杆秤架_HB10");
        }

        // ---- 围棋 P30
        {
            var root = Root("交互_围棋_P30", Model("P30-01_围棋"), out var m); FixMats(root, "P30");
            var c = root.AddComponent<DscGoSet>(); c.propId = "P30-01"; c.displayName = "围棋";
            c.board = F(m, "P30-01_board"); c.grid00 = F(m, "GRID_00"); c.grid1818 = F(m, "GRID_1818");
            c.stoneBlack = F(m, "P30-01_stone_black"); c.stoneWhite = F(m, "P30-01_stone_white"); c.stoneHolder = c.board;
            c.lidBlack = F(m, "P30-01_lid_black"); c.lidWhite = F(m, "P30-01_lid_white");
            foreach (var (lid, black) in new[] { (c.lidBlack, true), (c.lidWhite, false) })
            {
                var bowl = lid.parent; float sg = Mathf.Sign(root.transform.InverseTransformPoint(bowl.position).x);   // 往盘外一侧放
                var closed = lid.localPosition; var open = new Vector3(closed.x + sg * 0.15f, 0.049f, closed.z);
                var openRot = lid.localRotation * Quaternion.Euler(180f, 0, 0);                                      // 盖子翻过来放，接提子
                if (black) { c.lidBlackClosed = closed; c.lidBlackOpen = open; c.lidBlackOpenRot = openRot; }
                else { c.lidWhiteClosed = closed; c.lidWhiteOpen = open; c.lidWhiteOpenRot = openRot; }
            }
            c.preset = new List<string> { "b,3,3", "w,15,3", "b,15,15", "w,3,15", "b,2,13", "w,5,15", "b,13,2", "w,16,5", "b,15,9", "w,9,3", "b,10,15",
                                          "w,4,9", "b,16,14", "w,14,16", "b,13,16", "w,3,6", "b,9,9", "w,6,3", "b,2,5", "w,16,11", "b,12,4", "w,4,12" };
            c.BakePreset();
            c.clickClip = Sfx("stone_click"); c.lidClip = Sfx("wood_tap"); c.confirmClip = muyu; c.audioSource = Src(root);
            PointerBox(root);
            pf.go = Save(root, "交互_围棋_P30");
        }

        // ---- 速射炮 P29
        {
            var root = Root("交互_速射炮_P29", Model("P29-01_速射炮"), out var m); FixMats(root, "P29");
            var c = root.AddComponent<DscDeckGun>(); c.propId = "P29-01"; c.displayName = "速射炮";
            c.yoke = F(m, "P29-01_yoke"); c.cradle = F(m, "P29-01_cradle"); c.barrel = F(m, "P29-01_barrel"); c.breech = F(m, "P29-01_breech");
            c.handwheel = F(m, "P29-01_handwheel"); c.muzzle = F(m, "MUZZLE"); c.chamber = F(m, "CHAMBER"); c.eject = F(m, "EJECT");
            c.shellPrefab = pf.shell; c.casePrefab = pf.casing;
            var lg = new GameObject("炮口火光"); lg.transform.SetParent(c.muzzle, false); lg.transform.localPosition = new Vector3(0, 0, 0.15f);
            var lt = lg.AddComponent<Light>(); lt.type = LightType.Point; lt.color = new Color(1f, 0.72f, 0.38f); lt.range = 6f; lt.intensity = 0f; lt.shadows = LightShadows.None; c.flash = lt;
            c.smoke = Particles(c.muzzle, "炮烟", 120, new Color(0.62f, 0.60f, 0.56f, 0.55f), 2.6f, 1.6f, 0.45f, 2.2f);
            c.sparks = Particles(c.muzzle, "火星", 30, new Color(1f, 0.65f, 0.25f, 1f), 0.12f, 9f, 0.12f, 0.6f);
            c.fireClip = Sfx("gun_fire"); c.breechClip = Sfx("breech"); c.caseClip = Sfx("case_clink"); c.confirmClip = muyu; c.audioSource = Src(root);
            c.audioSource.maxDistance = 60f;
            PointerBox(root);
            pf.gun = Save(root, "交互_速射炮_P29");
        }
        AssetDatabase.SaveAssets();
        BuildHyPrefabs(pf, muyu);
        return pf;
    }
    static ParticleSystem Particles(Transform parent, string name, int max, Color col, float life, float speed, float size, float grow)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        var ps = g.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var mn = ps.main; mn.playOnAwake = false; mn.loop = false; mn.maxParticles = max; mn.startLifetime = life; mn.startSpeed = speed; mn.startSize = size;
        mn.startColor = col; mn.simulationSpace = ParticleSystemSimulationSpace.World; mn.gravityModifier = -0.02f;
        var em = ps.emission; em.rateOverTime = 0f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.04f;
        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, grow));
        var co = ps.colorOverLifetime; co.enabled = true;
        var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) }); co.color = gr;
        var r = g.GetComponent<ParticleSystemRenderer>();
        var mp = R + "Materials/P29_粒子.mat"; var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!mat)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(mat, mp);
            mat.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000; mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite", 0f);
            EditorUtility.SetDirty(mat);
        }
        r.sharedMaterial = mat;
        return ps;
    }

    // ---------------------------------------------------------------- 测试
    static Camera cam;
    static void Shot(string name, int w = 1600, int h = 1000)
    {
        Directory.CreateDirectory(Shots);
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { antiAliasing = 4 }; rt.Create();
        // 批处理下蒙皮/形态键不会自动刷新：拍照前把每个蒙皮网格烘成静态网格临时顶替
        var tmp = new List<GameObject>(); var hid = new List<SkinnedMeshRenderer>();
        foreach (var smr in Object.FindObjectsOfType<SkinnedMeshRenderer>())
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy || !smr.sharedMesh) continue;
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
        File.WriteAllBytes(Path.Combine(Shots, name + ".jpg"), tex.EncodeToJPG(90));
        Object.DestroyImmediate(tex); RenderTexture.active = old; rt.Release();
        Log("shot " + name);
    }
    static void Frame(Bounds b, float az, float el, float pad = 1.15f)
    {
        float r = Mathf.Max(0.05f, b.extents.magnitude) * pad; float d = r / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        cam.transform.position = b.center + Quaternion.Euler(-el, az, 0) * Vector3.forward * d; cam.transform.LookAt(b.center);
        cam.nearClipPlane = Mathf.Max(0.005f, d * 0.02f);
    }
    static void FrameAt(Vector3 c, float size, float az, float el) => Frame(new Bounds(c, Vector3.one * size), az, el, 1f);
    static void Step(DscProp p, float sec, bool physics = false, DscPointer ptr = null)
    {
        const float dt = 1f / 60f;
        for (float t = 0; t < sec; t += dt)
        {
            if (ptr) ptr.Tick(dt);
            p.Tick(dt);
            if (physics) Physics.Simulate(dt);
        }
    }
    static GameObject Box(string n, Vector3 c, Vector3 s, Color col)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.transform.position = c; g.transform.localScale = s;
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", 0.2f);
        g.GetComponent<Renderer>().sharedMaterial = m; return g;
    }
    static void Stage()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.64f, 0.68f); RenderSettings.ambientEquatorColor = new Color(0.5f, 0.48f, 0.45f); RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.26f);
        var lg = new GameObject("日光"); var l = lg.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.25f; l.color = new Color(1f, 0.95f, 0.88f); l.shadows = LightShadows.Soft;
        lg.transform.rotation = Quaternion.Euler(48f, 150f, 0);
        var cg = new GameObject("测试相机"); cam = cg.AddComponent<Camera>(); cam.fieldOfView = 38f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.78f, 0.78f, 0.76f);
        cam.farClipPlane = 200f;
        Box("地面", new Vector3(0, -0.05f, 0), new Vector3(30, 0.1f, 30), new Color(0.55f, 0.52f, 0.48f));
    }
    // 测试用不连预制体的副本（编辑器里预制体实例的子物体不能改父级，砚台落地会被拦）；演示场景才连预制体
    static T Put<T>(GameObject prefab, Vector3 pos, float yaw = 0f, bool link = false) where T : DscProp
    {
        var g = link ? (GameObject)PrefabUtility.InstantiatePrefab(prefab) : Object.Instantiate(prefab); g.transform.position = pos; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var c = g.GetComponent<T>(); return c;
    }
    static string V(Vector3 v) => $"({v.x:F3},{v.y:F3},{v.z:F3})";

    // ================================================================ 12-16：从场景原有的混元件做交互预制体（共用合集贴图，不多占内存）
    const string HY = "Assets/DscFit1213/Models/hy3/";
    /// <summary>混元合集里的一件：网格烘成件自己的坐标（去掉它在合集里的摆位），按目标高度缩放，底面中心在原点。</summary>
    static Mesh HyMesh(string key, float height, out Material[] mats)
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(HY + key.Substring(0, 2) + ".glb"); if (!root) throw new Exception("缺混元合集 " + key);
        var node = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == key); if (!node) throw new Exception("合集里找不到 " + key);
        var mf = node.GetComponentInChildren<MeshFilter>(true); mats = mf.GetComponent<MeshRenderer>().sharedMaterials;
        var M = node.worldToLocalMatrix * mf.transform.localToWorldMatrix;
        var src = mf.sharedMesh; var m = Object.Instantiate(src); m.name = key;
        var vs = src.vertices; var ns = src.normals;
        for (int i = 0; i < vs.Length; i++) { vs[i] = M.MultiplyPoint3x4(vs[i]); if (ns.Length == vs.Length) ns[i] = M.MultiplyVector(ns[i]).normalized; }
        var b = new Bounds(vs[0], Vector3.zero); foreach (var v in vs) b.Encapsulate(v);
        float s = height / Mathf.Max(1e-5f, b.size.y);
        for (int i = 0; i < vs.Length; i++) vs[i] = new Vector3((vs[i].x - b.center.x) * s, (vs[i].y - b.min.y) * s, (vs[i].z - b.center.z) * s);
        m.vertices = vs; if (ns.Length == vs.Length) m.normals = ns; m.RecalculateBounds();
        if (src.tangents.Length == vs.Length) m.RecalculateTangents();
        return m;
    }
    /// <summary>按高度剖面找"腰"：在 [lo,hi]（占全高比例）里水平宽度最窄的那一高度。</summary>
    static float Waist(Mesh m, float lo, float hi, int bins = 60)
    {
        var vs = m.vertices; float h = m.bounds.size.y; var wmin = new float[bins]; var wmax = new float[bins]; var dmin = new float[bins]; var dmax = new float[bins];
        for (int i = 0; i < bins; i++) { wmin[i] = dmin[i] = float.MaxValue; wmax[i] = dmax[i] = float.MinValue; }
        foreach (var v in vs) { int k = Mathf.Clamp((int)(v.y / h * bins), 0, bins - 1); wmin[k] = Mathf.Min(wmin[k], v.x); wmax[k] = Mathf.Max(wmax[k], v.x); dmin[k] = Mathf.Min(dmin[k], v.z); dmax[k] = Mathf.Max(dmax[k], v.z); }
        int best = -1; float bw = float.MaxValue;
        for (int k = Mathf.CeilToInt(lo * bins); k <= Mathf.FloorToInt(hi * bins) && k < bins; k++)
        {
            if (wmax[k] < wmin[k]) continue; float w = (wmax[k] - wmin[k]) + (dmax[k] - dmin[k]); if (w < bw) { bw = w; best = k; }
        }
        return best < 0 ? (lo + hi) / 2f * h : (best + 0.5f) / bins * h;
    }
    /// <summary>按三角形重心高度切成几段（cuts 递增）；每段压成只含自己用到的顶点，底面中心为原点，返回 (网格, 原来的底高)。</summary>
    static List<(Mesh mesh, Vector3 offset)> SplitY(Mesh m, float[] cuts, string name)
    {
        var vs = m.vertices; var ns = m.normals; var uv = m.uv; var uv2 = m.uv2; var cs = m.colors; var tg = m.tangents;
        int n = cuts.Length + 1; var outp = new List<(Mesh, Vector3)>();
        for (int part = 0; part < n; part++)
        {
            float lo = part == 0 ? float.MinValue : cuts[part - 1], hi = part == n - 1 ? float.MaxValue : cuts[part];
            var map = new Dictionary<int, int>(); var subs = new List<List<int>>();
            for (int sm = 0; sm < m.subMeshCount; sm++)
            {
                var tri = m.GetTriangles(sm); var keep = new List<int>();
                for (int i = 0; i < tri.Length; i += 3)
                {
                    float cy = (vs[tri[i]].y + vs[tri[i + 1]].y + vs[tri[i + 2]].y) / 3f; if (cy < lo || cy >= hi) continue;
                    for (int j = 0; j < 3; j++) { if (!map.TryGetValue(tri[i + j], out int ni)) { ni = map.Count; map[tri[i + j]] = ni; } keep.Add(ni); }
                }
                subs.Add(keep);
            }
            var idx = new int[map.Count]; foreach (var kv in map) idx[kv.Value] = kv.Key;
            var pv = idx.Select(i => vs[i]).ToArray(); var b = new Bounds(pv.Length > 0 ? pv[0] : Vector3.zero, Vector3.zero); foreach (var v in pv) b.Encapsulate(v);
            var off = new Vector3(b.center.x, b.min.y, b.center.z);
            var pm = new Mesh { name = name + "_" + (part + 1) }; if (pv.Length > 65000) pm.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            pm.vertices = pv.Select(v => v - off).ToArray();
            if (ns.Length == vs.Length) pm.normals = idx.Select(i => ns[i]).ToArray();
            if (uv.Length == vs.Length) pm.uv = idx.Select(i => uv[i]).ToArray();
            if (uv2.Length == vs.Length) pm.uv2 = idx.Select(i => uv2[i]).ToArray();
            if (cs.Length == vs.Length) pm.colors = idx.Select(i => cs[i]).ToArray();
            if (tg.Length == vs.Length) pm.tangents = idx.Select(i => tg[i]).ToArray();
            pm.subMeshCount = subs.Count; for (int sm = 0; sm < subs.Count; sm++) pm.SetTriangles(subs[sm], sm);
            pm.RecalculateBounds(); outp.Add((pm, off));
        }
        return outp;
    }
    static Material MatAsset(string name, Shader sh)
    {
        var p = R + "Materials/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
        m.shader = sh; return m;
    }
    static Mesh SaveMesh(Mesh m, string file)
    {
        Directory.CreateDirectory(R + "Meshes"); var p = R + "Meshes/" + file + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(p); if (old) AssetDatabase.DeleteAsset(p);
        AssetDatabase.CreateAsset(m, p); return m;
    }
    static GameObject Part(string name, Transform parent, Mesh mesh, Material[] mats, Vector3 localPos)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = localPos;
        g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterials = mats; return g;
    }

    static void BuildHyPrefabs(PF pf, AudioClip muyu)
    {
        // ---- 书房砚台：混元「端砚」HC32 + 克利夫兰美术馆 CC0 嘉庆贡墨（墨锭）+ 混元青花小碗 HC04 当水丞
        {
            var root = new GameObject("交互_砚台_HC32");
            var grp = new GameObject("砚身组"); grp.transform.SetParent(root.transform, false);
            var stone = HyMesh("HC32", 0.06f, out var sm); stone.name = "HC32_端砚"; SaveMesh(stone, "HC32_端砚");
            var body = Part("ink_body", grp.transform, stone, sm, Vector3.zero);
            var bb = stone.bounds;
            // 墨锭：平放在砚台右边，长边前后向
            var ink = Root("tmp", Model("cma_inkstick"), out var im); FixMats(ink, "CMA墨锭");
            var imr = ink.GetComponentInChildren<MeshRenderer>(true); var imf = imr.GetComponent<MeshFilter>();
            var stick = Part("ink_stick", root.transform, imf.sharedMesh, imr.sharedMaterials, new Vector3(bb.max.x + 0.035f, 0f, 0f));
            stick.transform.localRotation = Quaternion.Euler(0, 90f, 0);
            var stickSize = imf.sharedMesh.bounds.size;
            Object.DestroyImmediate(ink);
            // 水丞：小青花碗，放砚台左后
            var bowl = HyMesh("HC04", 0.032f, out var bm); var bw = bowl.bounds.size.x; float k = 0.075f / Mathf.Max(1e-4f, bw);
            var bvs = bowl.vertices; for (int i = 0; i < bvs.Length; i++) bvs[i] = new Vector3(bvs[i].x * k, bvs[i].y, bvs[i].z * k); bowl.vertices = bvs; bowl.RecalculateBounds(); bowl.name = "HC04_水丞";
            SaveMesh(bowl, "HC04_水丞");
            Part("ink_dropper", root.transform, bowl, bm, new Vector3(bb.min.x - 0.05f, 0f, bb.max.z - 0.03f));
            var c = root.AddComponent<DscInkstone>(); c.propId = "HC32"; c.displayName = "端砚";
            c.stoneGroup = grp.transform; c.body = body; c.lid = null; c.lidOn = false; c.inkstick = stick.transform; c.dropper = root.transform.Find("ink_dropper");
            c.kaClip = Sfx("ink_ka"); c.tapClip = Sfx("stone_click"); c.grindClip = Sfx("ink_grind"); c.dripClip = Sfx("water_drip"); c.confirmClip = muyu; c.audioSource = Src(root);
            PointerBox(root);
            pf.inkHy = Save(root, "交互_砚台_HC32");
            Log($"HC32 砚 {V(bb.size)} 墨锭 {V(stickSize)} 水丞 {V(bowl.bounds.size)}");
        }
        // ---- 茶具：混元「紫砂壶（带座）」HC25 去掉木座 + 四只「青花茶杯带托」HC26（杯、托拆开，杯子单独倒茶）
        {
            var root = new GameObject("交互_茶具_HC25");
            var pot0 = HyMesh("HC25", 0.135f, out var pm);
            float cut = Waist(pot0, 0.06f, 0.42f);
            var pp = SplitY(pot0, new[] { cut }, "HC25");
            var pot = SaveMesh(pp[1].mesh, "HC25_紫砂壶");
            var potGo = Part("tea_pot", root.transform, pot, pm, new Vector3(0, 0, 0.06f));
            // 壶嘴、壶把：长轴两端，壶嘴尖更高
            var vs = pot.vertices; var pb = pot.bounds; bool longX = pb.size.x >= pb.size.z;
            Func<Vector3, float> ax = v => longX ? v.x : v.z;
            float amin = vs.Min(ax), amax = vs.Max(ax);
            var endMin = vs.Where(v => ax(v) < amin + 0.012f).ToArray(); var endMax = vs.Where(v => ax(v) > amax - 0.012f).ToArray();
            bool spoutMax = endMax.Average(v => v.y) > endMin.Average(v => v.y);
            var handle = spoutMax ? endMin : endMax; var hp = new Vector3(handle.Average(v => v.x), handle.Average(v => v.y), handle.Average(v => v.z));
            var grip = new GameObject("pot_GRIP_R"); grip.transform.SetParent(potGo.transform, false); grip.transform.localPosition = hp;
            // 杯：托在下、杯在上
            var cup0 = HyMesh("HC26", 0.068f, out var cm);
            // 杯托分界：托沿最外一圈的最高点（杯身在这之上；杯足落在托心里，算进托）
            var cvs = cup0.vertices; float maxR = cvs.Max(v => new Vector2(v.x, v.z).magnitude);
            float cc = cvs.Where(v => new Vector2(v.x, v.z).magnitude > maxR * 0.9f).Max(v => v.y) + 0.001f;
            var cp = SplitY(cup0, new[] { cc }, "HC26");
            var saucer = SaveMesh(cp[0].mesh, "HC26_托"); var cupM = SaveMesh(cp[1].mesh, "HC26_杯");
            var spots = new[] { new Vector3(-0.17f, 0, -0.07f), new Vector3(-0.06f, 0, -0.15f), new Vector3(0.06f, 0, -0.15f), new Vector3(0.17f, 0, -0.07f) };
            for (int i = 0; i < 4; i++)
            {
                Part("tea_saucer_" + (i + 1), root.transform, saucer, cm, spots[i] + cp[0].offset);
                Part("tea_cup_" + (i + 1), root.transform, cupM, cm, spots[i] + cp[1].offset);
            }
            PointerBox(root);
            pf.teaHy = Save(root, "交互_茶具_HC25");
            Log($"HC25 壶座腰 {cut:F3}（全高 {pot0.bounds.size.y:F3}）壶 {V(pb.size)} 壶嘴在 {(spoutMax ? "+" : "-")}{(longX ? "X" : "Z")} 杯托腰 {cc:F3} 杯 {V(cupM.bounds.size)} 托 {V(saucer.bounds.size)}");
        }
        // ---- 茶具（12-17 意见 JK30/JK34）：铜官窑茶壶（Sketchfab 实物扫描，CC-BY）+ 四只青花杯托 HC26，铺一张蓝印花布茶席（自绘）
        //      摆法和 HC25 那套一样（壶在后、四杯在前一弧），倒茶绑定沿用 tea_pot / pot_GRIP_R / tea_cup_N
        {
            var root = new GameObject("交互_茶具_铜官窑");
            const float lift = 0.003f;   // 茶席厚度：壶杯都垫高一点，不和布面打架
            // 茶席：一块平铺的布（贴图 1600×1000，四周回纹边）
            var clothM = MatAsset("茶席_蓝印花布", Shader.Find("Universal Render Pipeline/Lit"));
            clothM.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(R + "Textures/tex_茶席_蓝印花布.png")); clothM.SetColor("_BaseColor", Color.white);
            clothM.SetFloat("_Smoothness", 0.08f); clothM.SetFloat("_Metallic", 0f); clothM.SetFloat("_EnvironmentReflections", 0f); clothM.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            clothM.SetFloat("_SpecularHighlights", 0f); clothM.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); EditorUtility.SetDirty(clothM);
            var clothMesh = new Mesh { name = "茶席" };
            float cw = 0.60f, cd = 0.375f, cz = -0.03f;
            clothMesh.vertices = new[] { new Vector3(-cw / 2, 0.0015f, cz - cd / 2), new Vector3(cw / 2, 0.0015f, cz - cd / 2), new Vector3(cw / 2, 0.0015f, cz + cd / 2), new Vector3(-cw / 2, 0.0015f, cz + cd / 2) };
            clothMesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            clothMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 }; clothMesh.RecalculateNormals(); clothMesh.RecalculateTangents(); clothMesh.RecalculateBounds();
            if (Vector3.Dot(clothMesh.normals[0], Vector3.up) < 0) { clothMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; clothMesh.RecalculateNormals(); }
            SaveMesh(clothMesh, "茶席_蓝印花布");
            var cloth = Part("tea_cloth", root.transform, clothMesh, new[] { clothM }, Vector3.zero);
            cloth.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // 壶：Blender 里已经摆好（底心为原点、高 0.115、壶嘴朝 +X）；把节点变换烘进网格，免得导入器加的缩放/旋转跟着走
            var tmp = Root("tmp", Model("tg_teapot"), out var tm); FixMats(tmp, "铜官窑壶");
            var tmr = tmp.GetComponentsInChildren<MeshRenderer>(true).First(); var tmf = tmr.GetComponent<MeshFilter>();
            var toRoot = tmp.transform.worldToLocalMatrix * tmr.transform.localToWorldMatrix;
            var potMesh = Object.Instantiate(tmf.sharedMesh); potMesh.name = "铜官窑壶";
            potMesh.vertices = potMesh.vertices.Select(v => toRoot.MultiplyPoint3x4(v)).ToArray();
            potMesh.normals = potMesh.normals.Select(n => toRoot.MultiplyVector(n).normalized).ToArray();
            potMesh.RecalculateBounds(); potMesh.RecalculateTangents();
            var potMats = tmr.sharedMaterials; Object.DestroyImmediate(tmp);
            var pbb = potMesh.bounds;
            SaveMesh(potMesh, "铜官窑壶");
            var potGo = Part("tea_pot", root.transform, potMesh, potMats, new Vector3(0, lift - pbb.min.y, 0.06f));
            var pvs = potMesh.vertices; float pxMin = pvs.Min(v => v.x);
            var handle = pvs.Where(v => v.x < pxMin + 0.012f).ToArray();
            var grip = new GameObject("pot_GRIP_R"); grip.transform.SetParent(potGo.transform, false);
            grip.transform.localPosition = new Vector3(handle.Average(v => v.x), handle.Average(v => v.y), handle.Average(v => v.z));
            // 杯托：同 HC25 那套的 HC26
            var cup0 = HyMesh("HC26", 0.068f, out var cm);
            var cvs = cup0.vertices; float maxR = cvs.Max(v => new Vector2(v.x, v.z).magnitude);
            float cc = cvs.Where(v => new Vector2(v.x, v.z).magnitude > maxR * 0.9f).Max(v => v.y) + 0.001f;
            var cp = SplitY(cup0, new[] { cc }, "HC26");
            var saucer = SaveMesh(cp[0].mesh, "HC26_托_TG"); var cupM = SaveMesh(cp[1].mesh, "HC26_杯_TG");
            var spots = new[] { new Vector3(-0.17f, lift, -0.10f), new Vector3(-0.06f, lift, -0.16f), new Vector3(0.06f, lift, -0.16f), new Vector3(0.17f, lift, -0.10f) };
            for (int i = 0; i < 4; i++)
            {
                Part("tea_saucer_" + (i + 1), root.transform, saucer, cm, spots[i] + cp[0].offset);
                Part("tea_cup_" + (i + 1), root.transform, cupM, cm, spots[i] + cp[1].offset);
            }
            PointerBox(root);
            var gripLp = grip.transform.localPosition;
            pf.teaTg = Save(root, "交互_茶具_铜官窑");
            Log($"铜官窑壶 {V(pbb.size)} 面 {potMesh.triangles.Length / 3} 把手 {V(gripLp)} 茶席 {cw}×{cd}");
        }
        // ---- 纸包茶叶：混元「纸包茶叶一摞」HD22 压扁成三小包叠成一摞（由下往上 pack_1..3）
        {
            var root = new GameObject("交互_茶包_HD22");
            var m0 = HyMesh("HD22", 0.135f, out var mm);
            // 12-17：切开的包顶上是开口、封顶也像撕破的纸 → 改成整摞压扁成一小包（纸面、麻绳十字都完整），三小包叠成一摞
            var mb = m0.bounds; float ph = mb.size.y / 3f;
            var sq = Object.Instantiate(m0); sq.name = "HD22_小包";
            sq.vertices = m0.vertices.Select(v => new Vector3(v.x - mb.center.x, (v.y - mb.min.y) / 3f, v.z - mb.center.z)).ToArray();
            if (m0.normals.Length == m0.vertexCount) sq.normals = m0.normals.Select(n => new Vector3(n.x, n.y * 3f, n.z).normalized).ToArray();
            sq.RecalculateBounds(); sq.RecalculateTangents(); SaveMesh(sq, "HD22_小包");
            var parts = Enumerable.Range(0, 3).Select(i => (mesh: sq, offset: new Vector3(mb.center.x, mb.min.y + i * ph, mb.center.z))).ToList();
            float c1 = mb.min.y + ph, c2 = mb.min.y + 2 * ph;
            for (int i = 0; i < parts.Count; i++) Part("pack_" + (i + 1), root.transform, sq, mm, parts[i].offset);
            pf.packHy = Save(root, "交互_茶包_HD22");
            Log($"HD22 三小包 叠在 {c1:F3}/{c2:F3}（全高 {m0.bounds.size.y:F3}）面数 {string.Join("/", parts.Select(p => p.mesh.triangles.Length / 3))}");
        }
    }

    static void RunTests(PF pf)
    {
        Directory.CreateDirectory(Shots); foreach (var f in Directory.GetFiles(Shots)) File.Delete(f);
        var mode = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script;
        try
        {
            TestAbacus(pf); TestAbacusOps(pf); TestInk(pf); TestUmbrella(pf); TestScale(pf); TestHB10(pf); TestGo(pf); TestGun(pf); TestPointer(pf); TestHy(pf);
        }
        finally { Physics.simulationMode = mode; }
    }

    static void TestHy(PF pf)
    {
        var ink = pf.inkHy.GetComponent<DscInkstone>();
        Test("HC32 砚台组：砚身/墨锭/水丞都在", ink && ink.body && ink.inkstick && ink.dropper, "");
        var sb = ink.inkstick.GetComponent<MeshFilter>().sharedMesh.bounds.size;
        Test("HC32 墨锭约 9.5 cm 长", Mathf.Abs(Mathf.Max(sb.x, sb.z) - 0.095f) < 0.01f, V(sb));
        var tea = pf.teaHy.transform; int cups = Enumerable.Range(1, 4).Count(i => Fo(tea, "tea_cup_" + i));
        Test("HC25 茶具：一壶四杯四托", Fo(tea, "tea_pot") && cups == 4 && Fo(tea, "tea_saucer_4"), "杯 " + cups);
        var cb = Fo(tea, "tea_cup_1").GetComponent<MeshFilter>().sharedMesh.bounds.size; var tb = Fo(tea, "tea_saucer_1").GetComponent<MeshFilter>().sharedMesh.bounds.size;
        Test("HC26 杯托拆开：杯比托窄", cb.x < tb.x * 0.85f && cb.y > 0.025f, $"杯 {V(cb)} 托 {V(tb)}");
        var tg = pf.teaTg.transform; var tpot = Fo(tg, "tea_pot");
        var tps = tpot ? tpot.GetComponent<MeshFilter>().sharedMesh.bounds.size : Vector3.zero;
        Test("铜官窑茶具：一壶四杯四托一茶席、壶高约 11.5 cm、把手在壶嘴对面", tpot && Fo(tg, "tea_cloth") && Enumerable.Range(1, 4).All(i => Fo(tg, "tea_cup_" + i) && Fo(tg, "tea_saucer_" + i))
             && Mathf.Abs(tps.y - 0.115f) < 0.006f && Fo(tg, "pot_GRIP_R") && Fo(tg, "pot_GRIP_R").localPosition.x < -0.04f, $"壶 {V(tps)} 把手 {(Fo(tg, "pot_GRIP_R") ? V(Fo(tg, "pot_GRIP_R").localPosition) : "无")}");
        var packs = Enumerable.Range(1, 3).Select(i => Fo(pf.packHy.transform, "pack_" + i)).ToArray();
        Test("HD22 三小包、每包 2.5–7 cm 高", packs.All(p => p && p.GetComponent<MeshFilter>().sharedMesh.bounds.size.y > 0.025f && p.GetComponent<MeshFilter>().sharedMesh.bounds.size.y < 0.07f),
            string.Join(" / ", packs.Where(p => p).Select(p => p.GetComponent<MeshFilter>().sharedMesh.bounds.size.y.ToString("F3"))));
    }

    static void TestAbacus(PF pf)
    {
        Stage(); Box("桌", new Vector3(0, 0.375f, 0), new Vector3(1.0f, 0.75f, 0.7f), new Color(0.36f, 0.22f, 0.12f));
        var a = Put<DscAbacus>(pf.abacus, new Vector3(0, 0.75f, 0)); a.Init();
        long n0 = a.ReadNumber(); Log("abacus initial " + n0);
        var b = RB(a.gameObject); Frame(b, 0, 55, 0.75f); Shot("IA01_算盘_初始盘面");
        a.SetNumber(1863); Step(a, 1.2f);
        long n1 = a.ReadNumber(); Test("算盘拨数 1863（邓世昌入学那年）", n1 == 1863, "读回 " + n1);
        Shot("IA02_算盘_拨成1863");
        a.Rattle(1f); Step(a, 0.06f); Shot("IA03_算盘_哗啦一响瞬间");
        Step(a, 1f); Test("抖完回位", a.ReadNumber() == 1863, "读回 " + a.ReadNumber());
        // 每粒行程检查
        int bad = 0; foreach (var bd in a.beads) { float d = Vector3.Distance(bd.restLocal, bd.activeLocal); if (d < 0.015f || d > 0.055f) bad++; }
        Test("91 粒算珠行程", a.beads.Count == 91 && bad == 0, $"粒数 {a.beads.Count}，行程异常 {bad}");
        FrameAt(a.transform.TransformPoint(new Vector3(-0.15f, 0.03f, 0)), 0.16f, 20, 50); Shot("IA04_算盘_个位特写");
        Object.DestroyImmediate(a.gameObject);
    }

    // 12-15：珠算动画（加减进借位、乘法）与客人拨珠
    static void TestAbacusOps(PF pf)
    {
        Stage(); Box("桌", new Vector3(0, 0.375f, 0), new Vector3(1.0f, 0.75f, 0.7f), new Color(0.36f, 0.22f, 0.12f));
        var a = Put<DscAbacus>(pf.abacus, new Vector3(0, 0.75f, 0)); a.Init(); a.SetNumber(0); Step(a, 0.5f);
        var res = new List<string>(); bool ok = true;
        void Run(string name, Action act, long want) { act(); float t = 0; while (t < 30f && (a.Busy || a.Moving)) { Step(a, 0.1f); t += 0.1f; } long got = a.ReadNumber(); ok &= got == want; res.Add($"{name}={got}" + (got == want ? "" : $"(应 {want})")); }
        Run("拨 1863", () => a.AnimateSetNumber(1863), 1863);
        Run("+457（三档连进位）", () => a.AnimateAdd(457), 2320);
        Run("-365（借位）", () => a.AnimateSubtract(365), 1955);
        Run("清盘后 125×16", () => a.AnimateMultiply(125, 16), 2000);
        Run("再 +3×240", () => a.AnimateMultiplyAdd(3, 240), 2720);
        Run("9999+1", () => { a.SetNumber(9999); a.AnimateAdd(1); }, 10000);
        Test("珠算动画：加减（进位/借位）、乘法逐档打", ok, string.Join("，", res));
        // 客人拨珠：射线指十位第 3 颗下珠 → 它和它与梁之间的珠子一起上梁
        a.SetNumber(0); Step(a, 0.5f);
        var pg = new GameObject("指向"); var ptr = pg.AddComponent<DscPointer>(); ptr.simulate = true; ptr.MakeCurrent(); a.guestFlick = true;
        var bead = a.beads.Find(x => x.col == a.columns - 1 && !x.upper && x.order == 3);
        var eye = bead.t.position + new Vector3(0, 0.5f, 0.5f);
        ptr.simRay = new Ray(eye, (bead.t.position - eye).normalized); Step(a, 0.1f, false, ptr);
        ptr.simTrigger = true; Step(a, 1f / 60f, false, ptr); ptr.simTrigger = false; Step(a, 0.5f, false, ptr);
        long n1 = a.ReadNumber();
        eye = bead.t.position + new Vector3(0, 0.5f, 0.5f); ptr.simRay = new Ray(eye, (bead.t.position - eye).normalized); Step(a, 0.1f, false, ptr);   // 珠子上了梁，客人跟着指它现在的位置
        ptr.simTrigger = true; Step(a, 1f / 60f, false, ptr); ptr.simTrigger = false; Step(a, 0.5f, false, ptr);
        long n2 = a.ReadNumber();
        Test("客人拨珠：指十位第 3 颗下珠扳机拨上 = 30，再拨一下落回 20", n1 == 30 && n2 == 20, $"{n1} → {n2}");
        FrameAt(bead.t.position, 0.2f, 0, 45); Shot("IA05_算盘_客人拨珠高亮");
        Object.DestroyImmediate(pg); Object.DestroyImmediate(a.gameObject);
    }

    static void TestHB10(PF pf)
    {
        Stage();
        var s = Put<DscSteelyard>(pf.hb10, new Vector3(0, 0, 0)); s.Init();
        Step(s, 1f); var b = RB(s.gameObject); Frame(b, 0, 5, 0.8f); Shot("IA35_秤架HB10_空秤");
        Test("HB10 空秤：杆平", Mathf.Abs(s.angle) < 0.5f, "角度 " + s.angle.ToString("F2"));
        Test("HB10 能称到三斤（1.79 kg）", s.MaxKg >= 1.8f, "满行程 " + s.MaxKg.ToString("F2") + " kg");
        s.AddLoad(1.5f * 0.5968f); Step(s, 2f); Shot("IA36_秤架HB10_上茶一斤半_盘端下沉");
        Test("HB10 上茶后秤盘一端下沉", s.hook.position.y < s.beam.position.y - 0.02f, $"钩 y {s.hook.position.y:F3} 支点 y {s.beam.position.y:F3}");
        bool lv = false; s.onLevel.AddListener(() => lv = true); s.AutoBalance(); float t = 0;
        while (t < 25f && !lv) { Step(s, 0.1f); t += 0.1f; }
        Test("HB10 挪砣找平、读数≈茶重", lv && Mathf.Abs(s.Reading - 0.8952f) < 0.02f, $"用时 {t:F1} s 读数 {s.Reading:F3} kg");
        Shot("IA37_秤架HB10_挪砣找平");
        float pan = Vector3.Angle(s.pan.up, Vector3.up), po = Vector3.Angle(s.poise.up, Vector3.up);
        Test("HB10 吊盘、链砣竖直", pan < 2f && po < 2f, $"盘偏 {pan:F1}° 砣偏 {po:F1}°");
        Object.DestroyImmediate(s.gameObject);
    }

    static void TestInk(PF pf)
    {
        Stage();
        var table = Box("书桌", new Vector3(0, 0.375f, 0), new Vector3(1.0f, 0.75f, 0.6f), new Color(0.36f, 0.22f, 0.12f));
        var k = Put<DscInkstone>(pf.ink, new Vector3(0.05f, 0.75f, 0.2f)); k.Init();
        var b = RB(k.gameObject); Frame(b, 20, 35, 1.0f); Shot("IA10_砚台_合盖");
        k.SetLid(false, 0.8f); Step(k, 0.4f); Shot("IA11_砚台_开盖途中"); Step(k, 0.6f); Shot("IA12_砚台_开盖");
        var lidUp = k.lid.transform.position.y; Test("开盖后砚盖平放在桌面", Mathf.Abs(lidUp - 0.75f) < 0.03f, "盖底 y=" + lidUp.ToString("F3"));
        k.SetLid(true, 0.6f); Step(k, 0.8f);
        Test("合盖回原位", Vector3.Distance(k.lid.transform.localPosition, k.lidClosedLocal) < 0.002f, V(k.lid.transform.localPosition));
        // ①-4：脚尖带落
        k.SetLid(false, 0f); Step(k, 0.05f);
        var top = new Vector3(0.05f, 1.2f, 1.2f);
        k.Knock(new Vector3(0, 0.9f, 1.6f));
        Step(k, 0.18f, true); cam.transform.position = new Vector3(1.3f, 0.9f, 1.9f); cam.transform.LookAt(new Vector3(0.05f, 0.45f, 0.6f)); Shot("IA13_砚台_被带落");
        Step(k, 2.2f, true);
        var gpos = k.stoneGroup.position;
        Test("落地磕成缺角", k.chipped && k.bodyChipped.activeSelf && !k.body.activeSelf, "chipped=" + k.chipped);
        Test("碎块崩出并落地", k.chipPiece.activeSelf && k.chipPiece.transform.position.y < 0.1f && k.chipPiece.transform.parent == null, "碎块 " + V(k.chipPiece.transform.position));
        Test("砚身落在地上", gpos.y < 0.15f, "砚身 " + V(gpos));
        Frame(new Bounds((gpos + k.chipPiece.transform.position) / 2f, Vector3.one * (0.35f + Vector3.Distance(gpos, k.chipPiece.transform.position))), 30, 45, 0.9f); Shot("IA14_砚台_落地缺角与碎块");
        k.ResetHome(true); k.stoneGroup.localRotation = Quaternion.identity;
        FrameAt(k.bodyChipped.transform.position + new Vector3(-0.05f, 0.04f, 0.07f), 0.14f, 25, 35); Shot("IA15_砚台_缺口特写（复位后）");
        Object.DestroyImmediate(k.gameObject); Object.DestroyImmediate(table);
    }

    static void TestUmbrella(PF pf)
    {
        Stage();
        var u = Put<DscUmbrella>(pf.umb, new Vector3(0, 0, 0)); u.Init();
        var g0 = u.gripL ? u.gripL.localPosition : Vector3.zero;
        u.SetOpen(1f); Step(u, 0.05f); var b = RB(u.gameObject); Frame(b, 0, 12, 0.8f); Shot("IA20_红伞_撑开");
        u.Close(1.1f); Step(u, 0.55f); Frame(b, 0, 12, 0.8f); Shot("IA21_红伞_收到一半");
        Step(u, 0.7f); Frame(b, 0, 12, 0.8f); Shot("IA22_红伞_收拢");
        float off = u.gripL ? (u.gripL.localPosition - u.gripLOpenLocal).y : 0f;
        Test("收伞时滑套挂点 GRIP_L 下移 0.231 m", u.gripL && Mathf.Abs(off + 0.231f) < 0.003f, "下移 " + off.ToString("F3"));
        float w100 = u.ShapePercent(3); float w075 = u.ShapePercent(2);
        Test("收拢 = close_100 为 100、其余为 0", Mathf.Abs(w100 - 100) < 0.5f && w075 < 0.5f, $"close_100={w100:F1} close_075={w075:F1}");
        u.SetOpen(0.375f); var w = Enumerable.Range(0, 4).Select(i => u.ShapePercent(i)).ToArray();
        Test("中间态相邻两键此消彼长（收 62.5%）", Mathf.Abs(w[1] - 50) < 1 && Mathf.Abs(w[2] - 50) < 1 && w[0] < 1 && w[3] < 1, string.Join("/", w.Select(x => x.ToString("F0"))));
        Object.DestroyImmediate(u.gameObject);
    }

    static void TestScale(PF pf)
    {
        Stage(); Box("茶箱", new Vector3(0, 0.3f, 0), new Vector3(0.76f, 0.6f, 0.45f), new Color(0.45f, 0.32f, 0.18f));
        var s = Put<DscSteelyard>(pf.scale, new Vector3(-0.15f, 0.6f, 0)); s.Init();
        Step(s, 1f); var b = RB(s.gameObject); Frame(b, 0, 8, 0.85f); Shot("IA30_杆秤_空盘平衡");
        Test("空盘、秤砣在定盘星：杆平", Mathf.Abs(s.angle) < 0.5f, "角度 " + s.angle.ToString("F2"));
        s.AddLoad(0.6f); Step(s, 0.35f); Shot("IA31_杆秤_添茶后秤钩一端下沉");
        Step(s, 2f); Test("添 0.6 kg（一斤）后秤钩一端沉到止挡", s.angle > 10f, "角度 " + s.angle.ToString("F1"));
        Vector3 hk = s.hook.position, tail = s.beam.TransformPoint(s.mark1kg.localPosition * 3f);
        Test("下沉的是秤钩那端", hk.y < s.beam.position.y, $"秤钩 y={hk.y:F3} 提纽 y={s.beam.position.y:F3}");
        float pt0 = Vector3.Angle(s.pan.up, Vector3.up), po0 = Vector3.Angle(s.poise.up, Vector3.up);
        Test("秤杆斜着时秤盘、秤砣仍竖直", pt0 < 3f && po0 < 3f, $"杆 {s.angle:F1}° 时 秤盘偏 {pt0:F1}° 秤砣偏 {po0:F1}°");
        bool lv = false; s.onLevel.AddListener(() => lv = true);
        s.AutoBalance(); float t = 0; while (t < 20f && !lv) { Step(s, 0.1f); t += 0.1f; if (Mathf.Abs(t - 1.2f) < 0.05f) Shot("IA32_杆秤_挪秤砣途中"); }
        Test("挪秤砣找平：报平、读数≈0.6 kg", lv && Mathf.Abs(s.Reading - 0.6f) < 0.02f, $"用时 {t:F1} s，读数 {s.Reading:F3} kg，角度 {s.angle:F2}");
        Shot("IA33_杆秤_挪秤砣后平了");
        float panTilt = Vector3.Angle(s.pan.up, Vector3.up), poTilt = Vector3.Angle(s.poise.up, Vector3.up);
        Test("秤盘、秤砣竖直下垂", panTilt < 2f && poTilt < 2f, $"秤盘偏 {panTilt:F1}° 秤砣偏 {poTilt:F1}°");
        FrameAt(s.poise.position + Vector3.down * 0.03f, 0.22f, 10, 10); Shot("IA34_杆秤_秤砣与秤星特写");
        Object.DestroyImmediate(s.gameObject);
    }

    static void TestGo(PF pf)
    {
        Stage(); Box("炕桌", new Vector3(0, 0.2f, 0), new Vector3(0.95f, 0.4f, 0.6f), new Color(0.36f, 0.22f, 0.12f));
        var g = Put<DscGoSet>(pf.go, new Vector3(0, 0.4f, 0)); g.Init();
        int n0 = g.Count; Test("预摆棋形（烘进预制体）", n0 == 22, "子数 " + n0);
        var b = RB(g.gameObject); Frame(b, 0, 50, 0.8f); Shot("IA40_围棋_预摆中局");
        g.SetLid(true, true); g.SetLid(false, true); Step(g, 0.35f); Shot("IA41_围棋_开罐途中"); Step(g, 0.6f); Shot("IA42_围棋_两罐开盖");
        g.Place(true, 9, 15); Step(g, 0.09f); FrameAt(g.board.TransformPoint(g.GridLocal(9, 15)), 0.12f, 0, 25); Shot("IA43_围棋_落子途中");
        Step(g, 0.3f); Shot("IA44_围棋_落子");
        var p = g.board.TransformPoint(g.GridLocal(9, 15)); var st = g.board.Find("黑9_15");
        Test("落子落在交叉点上", st && Vector3.Distance(st.position, p) < 0.001f, st ? V(st.position - p) : "无");
        Test("重复位置不能再落", g.Place(false, 9, 15) == null, "");
        Object.DestroyImmediate(g.gameObject);
    }

    static void TestGun(PF pf)
    {
        Stage();
        var gun = Put<DscDeckGun>(pf.gun, new Vector3(0, 0, 0)); gun.Init();
        var b = RB(gun.gameObject); Frame(b, 140, 18, 0.9f); Shot("IA50_速射炮_初始");
        gun.targetYaw = 60f; Step(gun, 1f);
        Test("转台最大角速度 ≤22°/s（不甩炮）", gun.yaw <= 22.5f && gun.yaw > 10f, "1 秒转了 " + gun.yaw.ToString("F1") + "°");
        Step(gun, 4f); Test("转到 60°", Mathf.Abs(gun.yaw - 60f) < 1f, gun.yaw.ToString("F1"));
        Frame(RB(gun.gameObject), 200, 20, 0.9f); Shot("IA51_速射炮_转到60度");
        gun.targetYaw = 0f; Step(gun, 5f);
        gun.Load(1.4f); Step(gun, 0.7f);
        var br = gun.breech.position; FrameAt(gun.chamber.position + gun.transform.up * -0.05f, 0.75f, 205, 20); Shot("IA52_速射炮_开闩推弹");
        Step(gun, 1f); var inb = gun.chamber.Find("炮弹_在膛"); Test("装填完成：有弹在膛", gun.loaded && inb, "loaded=" + gun.loaded + " 膛内=" + (inb ? V(inb.localPosition) : "无"));
        float z0 = gun.barrel.localPosition.z;
        bool fired = false; Vector3 fo = Vector3.zero, fd = Vector3.zero; gun.onFired.AddListener((o, d) => { fired = true; fo = o; fd = d; });
        gun.Fire(); Step(gun, 0.05f); float rz = gun.barrel.localPosition.z;
        Frame(RB(gun.gameObject), 150, 12, 0.9f); Shot("IA53_速射炮_开火后坐瞬间");
        Test("后坐 0.18 m、火光亮度封顶", fired && Mathf.Abs((z0 - rz) - 0.18f) < 0.02f && gun.flash.intensity <= gun.flashMax + 1e-3f, $"后坐 {(z0 - rz):F3} m，火光 {gun.flash.intensity:F2}");
        Step(gun, 1.0f); Frame(RB(gun.gameObject), 210, 22, 1.0f); Shot("IA54_速射炮_复进开闩抛壳");
        Test("没装弹点放不响", !gun.Fire(), "");
        // 判靶
        var mz = new Vector3(0, 1.1f, 0); var dir = Vector3.forward;
        string r1 = DscDeckGun.Judge(mz, dir, new Vector3(1.5f, 0, 400), Vector3.zero, 3f, 2f);
        string r2 = DscDeckGun.Judge(mz, dir, new Vector3(6f, 0, 400), Vector3.zero, 3f, 2f);
        string r3 = DscDeckGun.Judge(mz, dir, new Vector3(-6f, 0, 400), Vector3.zero, 3f, 2f);
        string r4 = DscDeckGun.Judge(mz, dir, new Vector3(-8f, 0, 400), new Vector3(4f, 0, 0), 3f, 2f);
        Test("判靶：正中/靶在右=偏左/靶在左=偏右/活靶提前量", r1 == "中" && r2 == "偏左" && r3 == "偏右" && r4 == "中", $"{r1}/{r2}/{r3}/{r4}");
        FrameAt(gun.transform.position + new Vector3(0.25f, 0.95f, -0.55f), 0.6f, 160, 25); Shot("IA55_速射炮_炮尾肩托握把");
        Object.DestroyImmediate(gun.gameObject);
    }

    static void TestPointer(PF pf)
    {
        Stage(); Box("桌", new Vector3(0, 0.375f, 0), new Vector3(1.0f, 0.75f, 0.7f), new Color(0.36f, 0.22f, 0.12f));
        var a = Put<DscAbacus>(pf.abacus, new Vector3(0, 0.75f, 0)); a.Init();
        var pg = new GameObject("指向"); var ptr = pg.AddComponent<DscPointer>(); ptr.simulate = true;
        var eye = new Vector3(0, 1.5f, 3f); var aim = RB(a.gameObject).center; ptr.simRay = new Ray(eye, (aim - eye).normalized);
        Physics.SyncTransforms();
        DscProp picked = null; bool hov = false; a.onHover.AddListener(() => hov = true);
        Step(a, 0.3f, false, ptr); Test("没开窗口时不响应", !hov, "");
        a.OpenWindow(4f, p => picked = p);
        Step(a, 0.25f, false, ptr); bool h1 = hov;
        Step(a, 0.35f, false, ptr);
        Test("开窗后：停 0.2 秒悬停反应、停 0.5 秒确认选中", h1 && picked == a && !a.WindowOpen, $"悬停={h1} 选中={(picked ? picked.displayName : "无")}");
        Object.DestroyImmediate(pg); Object.DestroyImmediate(a.gameObject);
    }

    // ---------------------------------------------------------------- 演示场景
    static void SaveDemoScene(PF pf)
    {
        Stage();
        Box("桌_算盘砚台", new Vector3(0, 0.375f, 0), new Vector3(1.6f, 0.75f, 0.7f), new Color(0.36f, 0.22f, 0.12f));
        Put<DscAbacus>(pf.abacus, new Vector3(-0.45f, 0.75f, 0), 0f, true);
        Put<DscInkstone>(pf.ink, new Vector3(0.35f, 0.75f, 0.05f), 0f, true);
        Box("茶箱", new Vector3(2.0f, 0.3f, 0), new Vector3(0.76f, 0.6f, 0.45f), new Color(0.45f, 0.32f, 0.18f));
        Put<DscSteelyard>(pf.scale, new Vector3(1.85f, 0.6f, 0), 0f, true);
        Box("炕桌", new Vector3(-2.0f, 0.2f, 0), new Vector3(0.95f, 0.4f, 0.6f), new Color(0.36f, 0.22f, 0.12f));
        Put<DscGoSet>(pf.go, new Vector3(-2.0f, 0.4f, 0), 0f, true);
        Put<DscUmbrella>(pf.umb, new Vector3(-3.4f, 0, 0.3f), 0f, true);
        Put<DscDeckGun>(pf.gun, new Vector3(4.6f, 0, 0.5f), 180f, true);
        new GameObject("交互演示").AddComponent<DscInteractDemo>();
        var pg = new GameObject("客人指向"); pg.AddComponent<DscPointer>();
        cam.transform.position = new Vector3(0.6f, 1.7f, 4.2f); cam.transform.LookAt(new Vector3(0.6f, 0.6f, 0)); cam.tag = "MainCamera"; cam.fieldOfView = 60f;
        var p = R + "Scenes/交互道具测试_1214.unity";
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), p); Log("scene " + p);
    }
}

static class V3X { public static Vector3 Abs(this Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)); }
