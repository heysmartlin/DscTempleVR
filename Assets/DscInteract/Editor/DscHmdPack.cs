// 12-15 头显预览包：摆放场景另存一份「Temple_头显预览」，把 TempleVR 的站位换成各个互动点
//   右手 A = 下一处、B = 上一处（TempleVR 原有按键），左摇杆走、右摇杆转 30° 照旧。
//   去掉导览根物体（它会接管 A/B）；站位可见面裁剪（pvs）和测试人偶清空。
//   打包时临时关空间锚点（没空间地图会被房间扫描挡住），用主包名 com.pulsecompass.dsctemplevr（别的包名侧载 20 秒被强杀）。
// 用法：Unity -batchmode -executeMethod DscHmdPack.Batch → Builds/TempleVR_preview.apk，日志行前缀 HMDPACK
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Dsc.Interact;
using Object = UnityEngine.Object;

public static class DscHmdPack
{
    const string Fit = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    const string Out = "Assets/Temple/Scenes/Temple_头显预览.unity";
    const string Apk = "Builds/TempleVR_preview.apk";
    static void Log(string s) { Debug.Log("HMDPACK " + s); }

    public static void Batch()
    {
        try { Make(); Build(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("HMDPACK FAIL " + e); EditorApplication.Exit(1); }
    }

    public static void BatchMake()   // 只生成预览场景、不出 APK（先看编辑器截图/合并核对）
    {
        try { Make(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("HMDPACK FAIL " + e); EditorApplication.Exit(1); }
    }

    [MenuItem("DSC/头显/生成头显预览场景")]
    public static void Make()
    {
        var sc = EditorSceneManager.OpenScene(Fit, OpenSceneMode.Single);
        if (!EditorSceneManager.SaveScene(sc, Out, true)) throw new Exception("另存失败");
        sc = EditorSceneManager.OpenScene(Out, OpenSceneMode.Single);
        if (AssetDatabase.IsValidFolder(TexDir)) AssetDatabase.DeleteAsset(TexDir);
        linMap.Clear();
        AssetDatabase.CreateFolder("Assets/Temple", "HmdPreview");
        foreach (var go in sc.GetRootGameObjects()) if (go.name.StartsWith("导览")) { Log("删 " + go.name); Object.DestroyImmediate(go); }
        var vr = Object.FindObjectOfType<TempleVR>(); if (!vr) throw new Exception("场景里没有 TempleVR");

        var spot = new Dictionary<string, (Vector3 p, float f)>();
        void Add(string id, Vector3 stand, Vector3 look, float ground)
        {
            var d = look - stand; d.y = 0f;
            spot[id] = (new Vector3(stand.x, ground, stand.z), Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
        }
        var rs = Object.FindObjectsOfType<Renderer>().Where(r => r.enabled && r.bounds.size.sqrMagnitude > 1e-6f).ToArray();
        // 地面：盖住这一点的家具里最低的底面（桌腿 / 柜脚落在地上），限定在物件下方 1.4 m 内
        float Ground(Vector3 at)
        {
            float g = float.MaxValue;
            foreach (var r in rs)
            {
                var b = r.bounds; if (b.size.y > 4f) continue;
                if (at.x < b.min.x || at.x > b.max.x || at.z < b.min.z || at.z > b.max.z) continue;
                if (b.min.y < at.y - 1.4f || b.min.y > at.y + 0.01f) continue;
                g = Mathf.Min(g, b.min.y);
            }
            return g == float.MaxValue ? at.y - 0.8f : g;
        }
        Bounds Bnd(GameObject go)   // 只算真画出来的件（提示框存场景时关着、空物体在原点，算进来会把包围盒拉偏）
        {
            var rr = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy && r.bounds.size.sqrMagnitude > 1e-6f && !r.GetComponentInParent<DscHint>()).ToArray();
            if (rr.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rr[0].bounds; foreach (var r in rr) b.Encapsulate(r.bounds); return b;
        }
        Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 1e-4f ? Vector3.forward : v.normalized; }
        // 空地（院子、厅里）的地面：临时给所有网格加碰撞体往下打，取 2 m 以下最高的朝上面（屋檐、屋顶不算）
        var tmpCols = new List<MeshCollider>();
        foreach (var mf in Object.FindObjectsOfType<MeshFilter>()) { var mr = mf.GetComponent<MeshRenderer>(); if (mf.sharedMesh && mr && mr.enabled && !mf.GetComponent<Collider>()) tmpCols.Add(mf.gameObject.AddComponent<MeshCollider>()); }
        Physics.SyncTransforms(); Physics.queriesHitBackfaces = true;
        float Floor(float x, float z, float fallback)
        {
            float best = float.NegativeInfinity;
            string who = "-";
            foreach (var h in Physics.RaycastAll(new Vector3(x, 30f, z), Vector3.down, 60f))
            {
                var bs = h.collider.bounds.size;   // 只认大块地面（铺地/台地），桌面、树池、花盆不算
                if (!h.collider.name.Contains("范围") && h.point.y < 2f && h.normal.y > 0.6f && Mathf.Max(bs.x, bs.z) >= 3f && Mathf.Min(bs.x, bs.z) >= 1.5f && h.point.y > best) { best = h.point.y; who = h.collider.name; }
            }
            Log($"地面 ({x:F2},{z:F2}) = {(float.IsNegativeInfinity(best) ? fallback : best):F2} 取自 {who}");
            return float.IsNegativeInfinity(best) ? fallback : best;
        }
        void At(string id, float x, float z, float faceDeg) => spot[id] = (new Vector3(x, Floor(x, z, -0.42f), z), faceDeg);

        // 0 正门（原 MR 第一站，正门鸡鸭在这）
        // 正门在中轴 x≈-12.2、z≈-19（线稿笔记）：在门洞上方 3 m 高处南北各打一条水平射线，取门墙内外皮
        {
            const float gx = -12.2f; float inZ = -19f, outZ = -19f;
            float WallZ(float fromZ, Vector3 dir, float dflt)
            {
                float bestD = float.PositiveInfinity, z = dflt;
                foreach (var y in new[] { 2.8f, 3.2f, 3.6f })
                    foreach (var h in Physics.RaycastAll(new Vector3(gx, y, fromZ), dir, 15f))
                        if (Mathf.Abs(h.normal.z) > 0.8f && h.distance < bestD) { bestD = h.distance; z = h.point.z; }
                return z;
            }
            // 截图核对：z≈-10.9 是门厅里的屏门，不是正门。先从外面往北打到正门外立面，再从屏门南侧往南打到正门墙内皮
            outZ = WallZ(-23f, Vector3.forward, -16f); inZ = WallZ(-11.6f, Vector3.back, outZ + 0.5f);
            Log($"正门 外立面原始 z={outZ:F2} 内皮原始 z={inZ:F2}");
            if (outZ < -24f || outZ > -12f) { Log("外立面不在 -24～-12，改用 -16"); outZ = -16f; }
            if (inZ < outZ || inZ > outZ + 1.2f) inZ = outZ + 0.5f;
            Log($"正门墙 内皮 z={inZ:F2} 外皮 z={outZ:F2}");
            spot["正门外"] = (new Vector3(gx, Floor(gx, outZ - 3f, -0.32f), outZ - 3f), 0f);
            spot["正门外南"] = (new Vector3(gx, Floor(gx, outZ - 6f, -0.32f), outZ - 6f), 0f);   // 12-18 用户定：送嫁那天花轿挪到门洞正对的门外（轿尾到 z≈-25.1），游客往南再退 3 m 看整顶花轿
            spot["正门内"] = (new Vector3(gx, Floor(gx, inZ + 1.5f, -0.32f), inZ + 1.5f), 180f);
        }
        // 1 门厅茶铺 WD12 柜台算盘
        var calc = Object.FindObjectsOfType<DscAbacusCalc>().OrderBy(c => c.abacus && c.abacus.name.Contains("WD12_10") ? 0 : 1).FirstOrDefault();
        if (calc && calc.abacus)
        {
            var c = Bnd(calc.abacus.gameObject).center; var f = Flat(calc.abacus.transform.forward);
            Add("门厅", c + f * 0.75f, c, Ground(c));
        }
        // 2 账房 WD10 茶包盘点 + 算盘小游戏
        var st = Object.FindObjectOfType<DscTeaStocktake>();
        if (st && st.abacus)
        {
            var ac = Bnd(st.abacus.gameObject).center; var b = new Bounds(ac, Vector3.zero);
            foreach (var s in st.stacks) foreach (var pk in s.packs) if (pk) b.Encapsulate(pk.position);
            var f = Flat(st.abacus.transform.forward);
            Add("账房", b.center + f * 0.9f, b.center, Ground(ac));
        }
        // 3 书房 WD13 砚台
        var ink = Object.FindObjectOfType<DscInkstone>();
        if (ink)
        {
            var c = Bnd(ink.gameObject).center; var f = Flat(ink.transform.forward);
            Add("书房", c + f * 0.6f, c, Ground(c));
        }
        // 4 水榭 WD01 茶具
        foreach (var t in Object.FindObjectsOfType<DscTeaSet>()) Log("茶具 " + t.name + " 父 " + (t.transform.parent ? t.transform.parent.name : "-") + " 壶 " + (t.pot ? t.pot.position.ToString("F2") : "-"));
        var tea = Object.FindObjectsOfType<DscTeaSet>().OrderBy(t => t.transform.parent && t.transform.parent.name.Contains("WD01") || t.name.Contains("WD01") ? 0 : 1).FirstOrDefault();
        if (tea && tea.pot)
        {
            var c = tea.pot.position; var side = Vector3.Cross(Vector3.up, Flat(tea.SpoutWorld - tea.pot.position));
            Add("水榭", c + side * 0.75f, c, Ground(c));
        }
        // 5 甲板 WD04 炮（站在炮后，3 m 内炮才跟手柄转）
        var gun = Object.FindObjectsOfType<DscCannon>().OrderBy(g => g.name).FirstOrDefault();
        if (gun)
        {
            var fl = Flat(gun.BoreDir); var m = gun.MuzzlePos;
            Add("甲板", m - fl * 2.8f, m + fl * 10f, Ground(gun.transform.position + Vector3.up * 0.3f));
        }
        // 6 东花园 狗
        var dog = Object.FindObjectsOfType<MonoBehaviour>(true).FirstOrDefault(mb => mb.GetType().Name == "DogBrain");
        if (dog)
        {
            var p = dog.transform.position; var f = Flat(dog.transform.forward);
            Add("花园", p + f * 1.6f, p, p.y);
        }
        else Log("没找到互动狗（先跑 DscAnimalsInstall）");
        // ①-7 种树 / ②-1 重逢 用户定在东花园：找狗附近最高的树，站在「狗在中间、树在前方」的位置朝树；②-2 母子挽手绕树转 90° 拉开
        Vector3 treeC = Vector3.zero; bool hasTree = false; Vector3? trunkPick = null;
        if (dog)
        {
            var home = dog.transform.position; float bestH = 0f;
            // 截图里花园那棵白漆树干的大树：名字不一定带「树」，按「离狗 14 m 内、高 ≥4 m、占地 ≤12 m、不是建筑块」挑最高的；地形树也算
            foreach (var r in Object.FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
                var b = r.bounds; var d = new Vector2(b.center.x - home.x, b.center.z - home.z).magnitude;
                if (b.size.y < 4f || d > 14f || Mathf.Max(b.size.x, b.size.z) > 12f) continue;
                var pth = Path(r.transform); var lp = pth.ToLowerInvariant();
                if (lp.Contains("lines") || pth.Contains("墙") || pth.Contains("门")) continue;   // 线稿网格、墙门不算
                if ((lp.Contains("bt_") || lp.Contains("bv_")) && !lp.Contains("tree")) continue;   // 建筑块不算，bv_nb_tree_* 是树
                Log($"高物候选 {pth} 中心 {b.center.ToString("F2")} 高 {b.size.y:F1} 占地 {b.size.x:F1}×{b.size.z:F1} 离狗 {d:F1}");
                if (b.size.y > bestH) { bestH = b.size.y; treeC = b.center; hasTree = true; }
            }
            // 树是合并的大网格（bv_nb_tree_*，包围盒太大挑不出单棵）：从狗的位置在 1 m 高处 360° 水平打射线，打到名字带 tree 的最近一处就是树干
            if (!hasTree)
            {
                var trunk = new Dictionary<Collider, (float d, Vector3 p, float h)>();
                for (int a = 0; a < 360; a += 2)
                {
                    var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                    foreach (var h in Physics.RaycastAll(home + Vector3.up * 1.0f, dir, 14f).OrderBy(h => h.distance))
                    {
                        var hp = Path(h.collider.transform).ToLowerInvariant();
                        // 场景里的树都烘在 Temple/bv_*（植被块）里；记每块植被离狗最近的一处（=树干），最后挑最高的那块
                        if (hp.StartsWith("temple/bv_") || hp.Contains("tree") || hp.Contains("树"))
                        {
                            var key = h.collider; float hh = h.collider.bounds.size.y;
                            if (!trunk.TryGetValue(key, out var old) || h.distance < old.d) trunk[key] = (h.distance, h.point + dir * 0.15f, hh);
                        }
                    }
                }
                foreach (var kv in trunk.OrderByDescending(k => k.Value.h)) Log($"植被块 {Path(kv.Key.transform)} 高 {kv.Value.h:F1} 最近点 {kv.Value.p.ToString("F2")} 离狗 {kv.Value.d:F1}");
                var best = trunk.Where(k => k.Value.h >= 6f).OrderBy(k => k.Value.d).Select(k => (Vector3?)k.Value.p).FirstOrDefault();
                trunkPick = best;
            }
            if (!hasTree && trunkPick.HasValue) { treeC = trunkPick.Value; hasTree = true; }
            foreach (var ter in Object.FindObjectsOfType<Terrain>())
            {
                var td = ter.terrainData; if (!td) continue;
                foreach (var ti in td.treeInstances)
                {
                    var wp = Vector3.Scale(ti.position, td.size) + ter.transform.position; float h = ti.heightScale * 8f;
                    var d = new Vector2(wp.x - home.x, wp.z - home.z).magnitude; if (d > 14f) continue;
                    Log($"地形树 {wp.ToString("F2")} 高约 {h:F1} 离狗 {d:F1}");
                    if (h > bestH) { bestH = h; treeC = wp; hasTree = true; }
                }
            }
            if (hasTree)
            {
                treeC.y = home.y; var away = Flat(home - treeC); float r0 = Mathf.Max(new Vector2(home.x - treeC.x, home.z - treeC.z).magnitude + 2.2f, 3.2f);
                // 站的地方：0.12–1.6 m 高度之间没有东西（头顶树冠不算）
                bool Clear(Vector3 q, float gy) => !Physics.RaycastAll(new Vector3(q.x, gy + 1.6f, q.z), Vector3.down, 1.48f).Any() &&
                    !Physics.CheckSphere(new Vector3(q.x, gy + 0.9f, q.z), 0.35f);
                (Vector3, float)? Pick(Vector3 dir0)
                {
                    foreach (var rr in new[] { 5.0f, 4.5f, 5.5f, 4.0f, 6.0f, 3.5f, 3.0f })
                        foreach (var a in new[] { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f, 80f, -80f, 100f, -100f })
                        {
                            var dir = Quaternion.Euler(0, a, 0) * dir0; var q = treeC + dir * rr; float gy = Floor(q.x, q.z, home.y); q.y = gy;
                            if (Mathf.Abs(gy - home.y) > 0.3f || !Clear(q, gy)) continue;
                            var fdir = Flat(treeC - q); return (q, Mathf.Atan2(fdir.x, fdir.z) * Mathf.Rad2Deg);
                        }
                    return null;
                }
                var p56 = Pick(away);
                if (p56.HasValue) { spot["花园树下"] = p56.Value; Log($"花园树下 站 {p56.Value.Item1.ToString("F2")} 朝 {p56.Value.Item2:F0}° 树 {treeC.ToString("F2")}"); }
                else Log("花园树下 没找到空地");
                if (p56.HasValue && spot.TryGetValue("花园", out var s7) && Vector3.Distance(s7.p, p56.Value.Item1) < 2.5f)
                {
                    var p7 = Pick(Quaternion.Euler(0, 90f, 0) * away) ?? Pick(Quaternion.Euler(0, -90f, 0) * away);
                    if (p7.HasValue) { spot["花园"] = p7.Value; Log($"花园（母子挽手）离树下太近，改站 {p7.Value.Item1.ToString("F2")} 朝 {p7.Value.Item2:F0}°"); }
                }
            }
            else Log("狗附近没找到树");
        }

        At("中庭", -12.25f, 0f, 0f);
        At("正厅", -12.2f, 13f, 180f);
        At("正厅檐下", -12.3f, 8f, 180f);
        At("餐厅", 7.575f, 3.85f, 180f);   // 两张圆桌之间（男客席 z 1.6、女客席 z 6.1），面向男客席
        var doors = Object.FindObjectsOfType<Transform>(true).Where(t => t.name.StartsWith("WD06_D")).ToArray();
        foreach (var t in doors) Log($"门候选 {t.name} pos {t.position.ToString("F2")} 画出 {Bnd(t.gameObject).center.ToString("F2")} 大小 {Bnd(t.gameObject).size.ToString("F2")}");
        var door = doors.Where(t => t.name.StartsWith("WD06_D1") && Bnd(t.gameObject).size.sqrMagnitude > 0.01f).FirstOrDefault()
                ?? doors.Where(t => Bnd(t.gameObject).size.sqrMagnitude > 0.01f).FirstOrDefault();
        if (door) { var dc = Bnd(door.gameObject).center; var q = dc + Vector3.back * 1.5f; Log($"WD06_D1 门中心 {dc.ToString("F2")}"); spot["侧正门"] = (new Vector3(q.x, Floor(q.x, q.z, -0.15f), q.z), 0f); }
        else Log("没找到 WD06_D1 门");
        // 人那么高的胶囊体（测试人偶/占位）只在预览包里关掉，原场景不动
        string Path(Transform t) { var n = t.name; for (var x = t.parent; x; x = x.parent) n = x.name + "/" + n; return n; }
        foreach (var mf in Object.FindObjectsOfType<MeshFilter>())
        {
            if (!mf.sharedMesh || !mf.sharedMesh.name.StartsWith("Capsule")) continue;
            var mr = mf.GetComponent<MeshRenderer>(); if (!mr) continue;
            var b = mr.bounds; bool tall = b.size.y > 1.0f;
            Log($"胶囊体 {Path(mf.transform)} 中心 {b.center.ToString("F2")} 高 {b.size.y:F2} 材质 {(mr.sharedMaterial ? mr.sharedMaterial.name : "-")} {(tall ? "→ 预览包隐藏" : "→ 留着")}");
            if (tall) mf.gameObject.SetActive(false);
        }
        // 紫衣邓世昌人偶 dsc31（Assets/DscChar/Model/dsc31v2.fbx）用户说预览包去掉；原场景不动
        var offFig = new HashSet<GameObject>();
        foreach (var r in Object.FindObjectsOfType<Renderer>(true))
        {
            Mesh m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : (r.TryGetComponent<MeshFilter>(out var rmf) ? rmf.sharedMesh : null);
            var ap = m ? AssetDatabase.GetAssetPath(m) : "";
            var root = PrefabUtility.GetNearestPrefabInstanceRoot(r.gameObject);
            var rp = root ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) : "";
            if (!(ap.Contains("dsc31") || rp.Contains("dsc31"))) continue;
            var go = root ? root : r.gameObject;
            if (offFig.Add(go)) { go.SetActive(false); Log($"关掉 dsc31 人偶 {Path(go.transform)}（网格 {ap}）"); }
        }
        if (offFig.Count == 0) Log("没找到 dsc31 人偶");
        // 旧导览的站位人偶（Figures/fig_S*：胶囊占位 + dsc31）整组在预览包里关掉
        foreach (var fr in Object.FindObjectsOfType<Transform>(true).Where(t => t.parent == null && t.name == "Figures"))
        {
            foreach (Transform ch in fr) foreach (Transform g in ch) Log($"关掉旧站位人偶 {Path(g)} 中心 {Bnd(g.gameObject).center.ToString("F2")}");
            fr.gameObject.SetActive(false); Log("关掉 Figures 整组");
        }
        // 12-17 用户定：狗婚嫁之后才出现，放在水榭站旁，水榭到花园都能跑，只有一条（花园站位上面已按狗原位算好，这里再挪狗；临时碰撞体删之前做，重烘狗的能走格子）
        Vector3? dogNew = null;
        if (dog && spot.TryGetValue("水榭", out var sxs)) dogNew = DscDogRelocate.ToSite(dog, sxs.p, sxs.f, new[] { "花园", "花园树下" }.Where(spot.ContainsKey).Select(k2 => spot[k2].p));
        foreach (var c in tmpCols) Object.DestroyImmediate(c);

        // 12-15 剧本动线（v1215g）：换地点算一处，按剧情顺序，重复地点照样再出现；庭院 ①-7 / ②-1 拆两处演示换时刻（与「Unity眼镜端剧情场景切换」会话对齐）
        var seq = new (string key, int m, string label)[]
        {
            ("正门外", 1, "序 · 正门外 练拳、见礼"), ("门厅", 1, "①-1～3 进门 · 门厅茶铺"), ("账房", 1, "①-4 账房 · 一包也少不得"),
            ("书房", 1, "①-5/6 书房 · 砚台、论语"), ("花园树下", 1, "①-7 花园 · 种树"),
            ("正门外南", 2, "②-0 正门 · 婚礼当天"), ("花园树下", 2, "②-1 花园 · 树下重逢"), ("花园", 2, "②-2 花园 · 母子挽手"), ("正厅", 2, "②-3 客厅 · 人声鼎沸"),
            ("餐厅", 2, "②-4 餐厅 · 喜宴"), ("正厅檐下", 2, "②-5 天井 · 看海图"), ("餐厅", 2, "②-6 餐厅 · 赠砚"),
            ("侧正门", 2, "②-7 侧正门 · 迎亲"),
            ("甲板", 3, "③ 致远舰甲板"), ("水榭", 4, "④ 水榭 · 回乡三问"),
            ("中庭", 5, "⑤-4 庭院 · 扔球谈时局"), ("账房", 5, "⑤-6 账房"), ("正门内", 5, "⑤-7 大门送行"),
        };
        var ids = new List<string>(); var pos = new List<Vector3>(); var face = new List<float>(); var labels = new List<string>(); var moms = new List<int>();
        foreach (var (key, m, label) in seq)
        {
            if (!spot.TryGetValue(key, out var v)) { Log("缺站位 " + key + "，跳过 " + label); continue; }
            ids.Add(key); pos.Add(v.p); face.Add(v.f); moms.Add(m); labels.Add(label);
            Log($"站位 {ids.Count} 时刻{m} {label} 站 {v.p.ToString("F2")} 朝 {v.f:F0}°");
        }
        for (int i = 0; i < labels.Count; i++) labels[i] = (i + 1) + " / " + labels.Count + "   " + labels[i];
        // 只在时刻二显示的婚礼件：喜堂婚礼陈设、餐厅灯笼鞭炮，加上天井里名字带「婚礼」的布置（其余时刻喜堂当普通厅堂）
        var wedIds = new[] { 3, 4, 10, 11, 12, 13, 14, 15, 16, 59, 17, 18, 43, 44, 19, 20, 21, 24, 22, 25, 23, 26, 27, 29, 30, 31, 33, 34, 28, 32, 45, 46, 37, 42, 47, 48, 49, 50, 51, 53, 55, 56, 57, 58, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69 }
            .Select(n => $"WD06_{n:00}_").Concat(new[] { "WD07_29_", "WD07_30_", "WD07_95_", "WD07_96_" }).ToArray();
        var allT = Object.FindObjectsOfType<Transform>(true);
        var wed = allT.Where(t => wedIds.Any(w => t.name.StartsWith(w))).Select(t => t.gameObject).ToList();
        foreach (var t in allT.Where(t => t.name.Contains("婚礼") && !t.name.StartsWith("WD") && (!t.parent || !t.parent.name.Contains("婚礼"))))
        { wed.Add(t.gameObject); Log("天井婚礼布置 " + t.name + " 父 " + (t.parent ? t.parent.name : "-")); }
        Log($"时刻二专属婚礼件 {wed.Count} 个（喜堂/餐厅按编号找到 {wed.Count(g => g.name.StartsWith("WD"))} / {wedIds.Length}）");
        var story = MakeStory(vr, labels.ToArray(), moms.ToArray(), wed.ToArray());
        if (story)
        {
            story.deck = Object.FindObjectOfType<DscSeaDeck>(true);
            if (dog)
            {
                story.dog = dog; story.dogR = dog.GetComponentsInChildren<Renderer>(true);
                // 12-17：狗只在婚嫁之后（时刻三起）加载显示；进水榭站时离得远就挪回水榭站旁
                story.dogHere = ids.Select(k => false).ToArray();   // 12-17 狗能在水榭到花园自由跑，进站不再把它拽回站前
                story.dogSpot = ids.Select(k => dog.transform.position).ToArray();
                story.afterWedding = new[] { (dog.transform.parent ? dog.transform.parent : dog.transform).gameObject };
                if (dogNew.HasValue) story.afterWeddingAt = dogNew.Value; var dhf = dog.GetType().GetField("home");
                Log("狗 婚嫁后才出现：时刻三起显示，根 " + story.afterWedding[0].name + "，狗窝 " + story.afterWeddingAt.ToString("F2") + "，狗身上 home " + (dhf != null ? ((Vector3)dhf.GetValue(dog)).ToString("F2") : "-"));
            }
            EditorUtility.SetDirty(story);
        }
        ForceLod0();
        // 场景里的 PXR_Manager 启动时会按自己的 foveationLevel 再设一遍：预览副本里设 High
        foreach (var mb in Object.FindObjectsOfType<MonoBehaviour>(true))
        {
            if (mb == null || mb.GetType().Name != "PXR_Manager") continue;
            var f = mb.GetType().GetField("foveationLevel"); if (f == null) continue;
            f.SetValue(mb, Enum.Parse(f.FieldType, "High")); EditorUtility.SetDirty(mb); Log("PXR_Manager 注视点 → High");
        }

        vr.ids = ids.ToArray(); vr.stationPos = pos.ToArray(); vr.stationFace = face.ToArray();
        vr.pvs = new GameObject[0]; vr.figures = new GameObject[0];
        EditorUtility.SetDirty(vr);
        // 12-16 天井婚嫁布置（TJ）定稿并入：不再隐藏，留在时刻二婚礼件里；超重件（巨型牡丹/婚轿/HF 嫁妆/灯笼串）在预览副本里换减面版
        //   原件、摆放坐标不动；减面件在 Assets/DscFit1213/Models_hmd，过程文件 C:\dsc_work\hmd_dec_20261216\tj
        var tjRoot = sc.GetRootGameObjects().Select(g => g.transform.Find("TJ_天井婚礼布置")).FirstOrDefault(t => t != null);
        Log(tjRoot ? $"TJ 并入：{tjRoot.parent.name}/{tjRoot.name}（{tjRoot.GetComponentsInChildren<Renderer>(true).Length} 个渲染件），时刻二显示" : "没找到 TJ_天井婚礼布置");
        DscHmdSwap.Apply(sc);
        DscXqHmd.Apply(sc);   // 12-17 天井戏曲人物换减面版 + 三折切换（左手 X）+ 可见件诊断
        // 12-16 房间角落小件换八面体替身（3 m 外才切替身）；C:\dsc_work\hmd_dec_20261216\impostor\不做替身.txt 存在就跳过
        try { DscImpostorBake.Apply(sc, pos, story && story.weddingOnly != null ? new HashSet<GameObject>(story.weddingOnly.Where(g => g)) : null); } catch (Exception e) { Log("替身失败，跳过：" + e); }
        ShrinkTextures(sc);
        DscFlipFix.Apply(sc);   // 里外翻的家具网格（绕序/法线朝里）在真机 glTF 双面材质下发白：预览副本里换成翻正的网格
        NoFakeMetal(sc);
        if (story) story.ApplyMoment(2);   // 烘遮挡时婚礼件开着
        // 远处的树换低模（用户 12-16 同意，只在预览副本）：树叶拆成 近处原件 / 远处低模 两档，低模先关着；过程文件在 C:\dsc_work\hmd_dec_20261216
        var treeLod = DscTreeLod.Apply(sc);
        DscTreeLod.Compare(treeLod, pos, face, ids);
        BakeOcclusion(sc);
        // 按格可见集（只在预览副本里）：烘失败就不挂，退回现状
        try { var pv = DscPvsBake.Bake(sc, vr, story, pos, face, moms, ids); if (pv && treeLod.hi.Count > 0) DscPvsBake.AppendTreeLod(pv, treeLod.hi, treeLod.lo); if (pv) { try { DscMerge.Run(sc, pv, story, Object.FindObjectOfType<DscSeaDeck>(true), pos, face, moms, ids); } catch (Exception me) { Log("合并失败：" + me); } } }
        catch (Exception e) { Log("可见集烘焙失败，不挂：" + e); var bad = Object.FindObjectOfType<DscPvs>(); if (bad) Object.DestroyImmediate(bad.gameObject); foreach (var r in treeLod.lo) if (r) r.gameObject.SetActive(false); }
        // 12-16 试过给可见集管辖件标静态合批：头显实测三角面反而比不用可见集还多、fps 掉（合批后 forceRenderingOff 不再生效，远处树低模也跟原件叠着画），已撤掉
        if (story) story.ApplyMoment(2);
        ShotStations(pos, face, labels, moms, story, ids);
        if (story) story.ApplyMoment(2);   // 存场景时婚礼件全开着，运行时按第一站的时刻收
        if (!EditorSceneManager.SaveScene(sc)) throw new Exception("存头显预览场景失败");
        Log("场景 " + Out + " 站位 " + ids.Count);
    }

    // 每个站位（同一地点只拍一次）按 1.6 m 眼高拍四个方向（正前 / 右 / 后 / 左），贴图压缩、遮挡剔除烘好之后拍，跟头显里看到的一致；
    // 文件名 站号_地点_方向.jpg，出意见框页让用户标碎件、发白件；同时记编辑器渲染统计（draw call / 三角面，开了遮挡剔除）
    static void ShotStations(List<Vector3> pos, List<float> face, List<string> labels, List<int> moms, DscStoryMoments story, List<string> ids)
    {
        var dir = @"C:\dsc_work\interact1216\hmd_shots"; if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true); System.IO.Directory.CreateDirectory(dir);
        var go = new GameObject("_hmd_cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 90f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.clearFlags = CameraClearFlags.Skybox; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.useOcclusionCulling = true;
        var deck = Object.FindObjectOfType<DscSeaDeck>(true); if (deck) Log($"甲板范围 x {deck.min.x:F2}～{deck.max.x:F2} z {deck.min.y:F2}～{deck.max.y:F2}"); else Log("没找到 DscSeaDeck");
        const int W = 1280, H = 1280; var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
        string[] dn = { "正前", "右", "后", "左" }; var done = new HashSet<string>();
        for (int i = 0; i < pos.Count; i++)
        {
            if (!done.Add(ids[i] + "|" + moms[i])) continue;
            if (story) story.ApplyMoment(moms[i]);
            var e = pos[i] + Vector3.up * 1.6f; bool onDeck = deck && e.x > deck.min.x && e.x < deck.max.x && e.z > deck.min.y && e.z < deck.max.y && e.y > deck.yMin && e.y < deck.yMax;
            if (deck) Log($"站位 {i + 1} 眼睛 {e.ToString("F2")} {(onDeck ? "在甲板范围内，运行时会切海景" : "不在甲板范围")}");
            if (onDeck) { deck.SetDeck(true, cam); cam.useOcclusionCulling = false; }
            var name = labels[i].Split(new[] { "   " }, StringSplitOptions.None).Last().Replace(" · ", "_").Replace(" ", "").Replace("/", "-").Replace("（", "").Replace("）", "");
            for (int d = 0; d < 4; d++)
            {
                go.transform.position = e; go.transform.rotation = Quaternion.Euler(d == 0 ? 8f : 4f, face[i] + 90f * d, 0f);
                RenderPipeline.SubmitRenderRequest(cam, new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt });
                var old = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = old;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"{i + 1:00}_{name}_{dn[d]}.jpg"), tex.EncodeToJPG(88)); Object.DestroyImmediate(tex);
            }
            if (onDeck) { deck.SetDeck(false, cam); cam.useOcclusionCulling = true; }
        }
        rt.Release(); Object.DestroyImmediate(go);
        Log("站位截图 " + System.IO.Directory.GetFiles(dir).Length + " 张 → " + dir);
    }

    // 真机发白：混元件 glTF 材质 metallicFactor=1 × mr 贴图，头显上木器瓷器反出一层白亮天光（编辑器看不出）。
    // 预览副本里非金属件的材质 metallicFactor 改 0；材质若也被铜/铁/炮/钟/锚/镜/锡/金/银名字的件用着就不动
    static void NoFakeMetal(UnityEngine.SceneManagement.Scene sc)
    {
        string[] metal = { "铜", "铁", "炮", "钟", "锚", "镜", "锡", "金", "银", "绞盘", "缆桩", "马灯" };
        var users = new Dictionary<Material, List<string>>();
        var rends = sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
        foreach (var r in rends)
            foreach (var m in r.sharedMaterials) if (m) { if (!users.TryGetValue(m, out var l)) users[m] = l = new List<string>(); l.Add(TPath(r.transform)); }
        int n = 0, keep = 0, cp = 0, nsr = 0; var swap = new Dictionary<Material, Material>();
        bool SrgbTex(Material m, string pn) => m.HasProperty(pn) && m.GetTexture(pn) is Texture2D t && UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat);
        foreach (var kv in users)
        {
            var m = kv.Key; if (!m.shader || !m.shader.name.Contains("glTF")) continue;
            bool isMetal = kv.Value.Any(p => metal.Any(k => p.Contains(k)));
            bool fakeMetal = !isMetal && m.HasProperty("metallicFactor") && m.GetFloat("metallicFactor") > 0f;
            // 12-16：Poly Haven 件（账房柜台 chinese_commode、吊灯 chinese_chandelier）的 arm / 法线 / AO 贴图按普通彩色图（sRGB）导入了：
            // 粗糙度被 sRGB 解码压低 → 很亮的镜面反光，法线也是乱的 → 真机发白。预览目录里给这几张各做一份线性（sRGB=false）副本，
            // 法线那份按 NormalMap 导入；副本材质指向线性副本，木纹凹凸和粗糙度变化保留。原件导入设置不动
            bool badMaps = SrgbTex(m, "metallicRoughnessTexture") || SrgbTex(m, "normalTexture") || SrgbTex(m, "occlusionTexture");
            if (isMetal && !badMaps) { keep++; continue; }
            if (!fakeMetal && !badMaps) continue;
            var c = m;
            if (!AssetDatabase.GetAssetPath(m).StartsWith(TexDir))
            {   // 贴图本来就小、没被压缩副本接走的原版材质也要改：复制一份进预览目录再改，原版不动
                c = new Material(m) { name = m.name }; AssetDatabase.CreateAsset(c, $"{TexDir}/fm{cp++}.mat"); swap[m] = c;
            }
            if (fakeMetal) { c.SetFloat("metallicFactor", 0f); n++; }
            if (badMaps)
            {
                var fx = new List<string>();
                foreach (var pn in new[] { "metallicRoughnessTexture", "occlusionTexture", "normalTexture" })
                    if (SrgbTex(c, pn)) { var src = (Texture2D)c.GetTexture(pn); c.SetTexture(pn, LinearCopy(src, pn == "normalTexture")); fx.Add(pn + "←" + src.name); }
                nsr++; Log("sRGB 贴图换线性副本：" + m.name + " [" + string.Join("，", fx) + "] 用于 " + kv.Value.Count + " 个，如 " + kv.Value[0]);
            }
            EditorUtility.SetDirty(c);
        }
        if (swap.Count > 0)
            foreach (var r in rends)
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++) if (ms[i] && swap.TryGetValue(ms[i], out var c)) { ms[i] = c; ch = true; }
                if (ch) { r.sharedMaterials = ms; EditorUtility.SetDirty(r); }
            }
        AssetDatabase.SaveAssets();
        Log($"去假金属：{n} 个 glTF 材质 metallicFactor→0；错导入的粗糙度/AO/法线贴图换线性副本 {nsr} 个材质、{linMap.Count} 张贴图；其中 {cp} 个是原版材质复制进预览目录后改的；{keep} 个金属件材质保留");
    }

    // sRGB 误导入的数据贴图 → 线性副本：Blit 进 sRGB 渲染目标（采样解码、写回再编码 = 原始字节），读回存 PNG，按线性（法线按 NormalMap）导入，安卓 ASTC 6x6
    static readonly Dictionary<Texture2D, Texture2D> linMap = new Dictionary<Texture2D, Texture2D>();
    static Texture2D LinearCopy(Texture2D src, bool normal)
    {
        if (linMap.TryGetValue(src, out var d)) return d;
        float k = Mathf.Min(1f, 2048f / Mathf.Max(src.width, src.height));
        int w = Mathf.Max(4, Mathf.RoundToInt(src.width * k)), h = Mathf.Max(4, Mathf.RoundToInt(src.height * k));
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt); var old = RenderTexture.active; RenderTexture.active = rt;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
        var path = $"{TexDir}/{(normal ? "lin_n" : "lin_d")}{linMap.Count}.png";
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = false; ti.mipmapEnabled = true; ti.maxTextureSize = 2048;
        ti.wrapModeU = src.wrapModeU; ti.wrapModeV = src.wrapModeV; ti.filterMode = src.filterMode; ti.anisoLevel = src.anisoLevel;
        var ap = ti.GetPlatformTextureSettings("Android"); ap.overridden = true; ap.format = TextureImporterFormat.ASTC_6x6; ap.maxTextureSize = 2048; ti.SetPlatformTextureSettings(ap);
        ti.SaveAndReimport();
        var lt = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        Log($"线性副本 {path} ← {src.name}（{src.graphicsFormat}，{src.width}×{src.height}）{(normal ? "NormalMap" : "线性")}");
        return linMap[src] = lt;
    }

    // 远处碎件多半是 LODGroup 远档：预览包里一律只用最高档（原版），远档 renderer 关掉、LODGroup 停用；逐个记下
    static string TPath(Transform t) { var n = t.name; for (var x = t.parent; x; x = x.parent) n = x.name + "/" + n; return n; }

    static void ForceLod0()
    {
        int n = 0, off = 0;
        foreach (var lg in Object.FindObjectsOfType<LODGroup>(true))
        {
            var lods = lg.GetLODs(); if (lods.Length < 2) continue; n++;
            var keep = new HashSet<Renderer>(lods[0].renderers.Where(r => r));
            var desc = string.Join(" | ", lods.Select((l, k) => $"L{k}@{l.screenRelativeTransitionHeight:F3}:" + string.Join(",", l.renderers.Where(r => r).Select(r => (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh ? mf.sharedMesh.name + "/" + (mf.sharedMesh.GetIndexCount(0) / 3000) + "k" : r.name)))));
            Log($"LOD {TPath(lg.transform)} {desc}");
            for (int k = 1; k < lods.Length; k++) foreach (var r in lods[k].renderers) if (r && !keep.Contains(r) && r.enabled) { r.enabled = false; off++; }
            lg.enabled = false;
        }
        var other = Object.FindObjectsOfType<MonoBehaviour>(true).Where(m => m && m.GetType().Name.ToLowerInvariant().Contains("lod")).GroupBy(m => m.GetType().Name).Select(g => g.Key + "×" + g.Count());
        Log($"LODGroup {n} 个，全部停用、只留最高档，关掉远档 renderer {off} 个；其他带 LOD 字样的组件：{string.Join("、", other)}");
        var lodModels = Object.FindObjectsOfType<Renderer>(true).Where(r => r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh && AssetDatabase.GetAssetPath(mf.sharedMesh).ToLowerInvariant().Contains("lod")).ToArray();
        Log($"网格来自 *lod* 路径的 renderer {lodModels.Length} 个：" + string.Join("、", lodModels.Take(30).Select(r => TPath(r.transform) + "←" + AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>().sharedMesh))));
    }

    // 遮挡剔除：大块不透明的建筑壳（墙、屋顶、地面，≥3 m、不是家具 WD*/树/水/玻璃/透明材质）标 Occluder+Occludee+合批静态，其余保持动态（照样按遮挡剔除）
    static void BakeOcclusion(UnityEngine.SceneManagement.Scene sc)
    {
        string[] skip = { "tree", "树", "叶", "leaf", "水", "water", "sea", "海", "sky", "天", "glass", "玻璃", "窗纸", "line", "线", "提示", "转场", "_hmd" };
        int occ = 0;
        foreach (var r in sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            var nm = TPath(r.transform).ToLowerInvariant(); if (skip.Any(k => nm.Contains(k))) continue;
            if (r.GetComponentInParent<DscSeaDeck>() || r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("WD") && t.name.Length > 5 && char.IsDigit(t.name[2]) && t.name[4] == '_' && char.IsDigit(t.name[5]))) continue;   // WDxx_nn_ 家具
            if (Mathf.Max(r.bounds.size.x, r.bounds.size.y, r.bounds.size.z) < 3f) continue;
            if (r.sharedMaterials.Any(m => !m || m.renderQueue >= 2450 || m.IsKeywordEnabled("_ALPHATEST_ON") || m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))) continue;
            var f = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, f | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
            occ++;
        }
        StaticOcclusionCulling.smallestOccluder = 1.5f; StaticOcclusionCulling.smallestHole = 0.25f; StaticOcclusionCulling.backfaceThreshold = 100f;
        var t0 = DateTime.Now; bool ok = StaticOcclusionCulling.Compute();
        Log($"遮挡剔除：遮挡体 {occ} 个，烘焙 {(ok ? "成功" : "失败")}，用时 {(DateTime.Now - t0).TotalSeconds:F0} s，数据 {StaticOcclusionCulling.umbraDataSize / 1024} KB");
    }

    // 转场组件：眼前 3 秒小字（底板、字体照抄场景里已有的提示框）+ 全屏黑片 + 时刻卡（Dsc/Overlay，永远在最上层）
    static DscStoryMoments MakeStory(TempleVR vr, string[] labels, int[] moms, GameObject[] wed)
    {
        var h = Object.FindObjectsOfType<DscHint>(true).FirstOrDefault(x => x.title && x.panel);
        GameObject tmpHint = null;   // 12-17 用户删了场景里所有写字的提示框 → 临时造一个只取字体/底材质，用完删掉
        if (!h) { h = DscInteractBind.MakeHint("临时提示框_取材质", null, Vector3.zero, null, Vector3.zero); tmpHint = h.gameObject; }
        var root = new GameObject("剧情转场");
        Renderer Off(Renderer r) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false; return r; }
        TextMesh Txt(Transform parent, string n, Vector3 lp, float glyph, Color col, Material mat)
        {
            var tg = new GameObject(n); tg.transform.SetParent(parent, false); tg.transform.localPosition = lp;
            var tm = tg.AddComponent<TextMesh>(); tm.font = h.title.font; tm.fontSize = 64; tm.characterSize = glyph / 6.4f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = col; tm.richText = false;
            var r = tg.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; Off(r); return tm;
        }
        // 小字
        var lp = new GameObject("小字"); lp.transform.SetParent(root.transform, false);
        var srcBg = h.panel.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => !r.GetComponent<TextMesh>());
        var bg = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(bg.GetComponent<Collider>());
        bg.name = "底"; bg.transform.SetParent(lp.transform, false); bg.transform.localScale = new Vector3(0.95f, 0.13f, 1f);
        var br = Off(bg.GetComponent<MeshRenderer>()); br.sharedMaterial = srcBg ? srcBg.sharedMaterial : null;
        var lt = Txt(lp.transform, "字", new Vector3(0, 0, -0.002f), 0.045f, h.title.color, h.title.GetComponent<MeshRenderer>().sharedMaterial);
        // 黑片 + 时刻卡
        AssetDatabase.ImportAsset("Assets/DscInteract/Runtime/DscOverlay.shader");
        var sh = Shader.Find("Dsc/Overlay"); if (!sh) throw new Exception("Dsc/Overlay 着色器没导入");
        var fm = new Material(sh) { name = "转场黑片" }; fm.SetColor("_Color", Color.black); fm.renderQueue = 4000; AssetDatabase.CreateAsset(fm, TexDir + "/转场黑片.mat");
        var tmM = new Material(sh) { name = "时刻卡字" }; tmM.SetTexture("_MainTex", h.title.font.material.mainTexture); tmM.renderQueue = 4001; AssetDatabase.CreateAsset(tmM, TexDir + "/时刻卡字.mat");
        var fq = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(fq.GetComponent<Collider>());
        fq.name = "黑片"; fq.transform.SetParent(root.transform, false); fq.transform.localScale = new Vector3(1.2f, 1.2f, 1f);
        var fr = Off(fq.GetComponent<MeshRenderer>()); fr.sharedMaterial = fm;
        var cd = new GameObject("时刻卡"); cd.transform.SetParent(root.transform, false);
        var c1 = Txt(cd.transform, "第一行", new Vector3(0, 0.05f, 0), 0.075f, new Color(0.98f, 0.82f, 0.45f), tmM);
        var c2 = Txt(cd.transform, "第二行", new Vector3(0, -0.06f, 0), 0.045f, new Color(0.92f, 0.90f, 0.86f), tmM);
        var st = root.AddComponent<DscStoryMoments>();
        st.vr = vr; st.labels = labels; st.moment = moms; st.weddingOnly = wed;
        st.cardTitle = new[] { "时刻一 · 少年收住拳脚", "时刻二 · 喜宴与送嫁", "时刻三 · 海上与十六发", "时刻四 · 回乡三问", "时刻五 · 苹婆树前再道别" };
        st.cardSub = new[] { "1863 年 · 邓世昌 14 岁", "约 1880 年 · 邓世昌 31 岁", "1888 年 · 邓世昌 39 岁", "1888 年 · 邓世昌 39 岁", "1892 年 · 邓世昌 43 岁" };
        st.labelPanel = lp.transform; st.labelText = lt; st.labelR = new Renderer[] { br, lt.GetComponent<MeshRenderer>() };
        st.fade = fq.transform; st.fadeR = fr; st.card = cd.transform; st.card1 = c1; st.card2 = c2; st.cardR = new Renderer[] { c1.GetComponent<MeshRenderer>(), c2.GetComponent<MeshRenderer>() };
        if (tmpHint) Object.DestroyImmediate(tmpHint);
        return st;
    }

    // glb 内嵌贴图是不压缩的 RGBA（glTFast 导入，没有贴图导入设置可改）→ 只在预览场景里换成 ASTC 6x6、最长边 2048 的副本，原件不动
    const string TexDir = "Assets/Temple/HmdPreview";
    static void ShrinkTextures(UnityEngine.SceneManagement.Scene sc)
    {
        var texMap = new Dictionary<Texture2D, Texture2D>(); var matMap = new Dictionary<Material, Material>();
        long before = 0, after = 0; int nt = 0;
        Texture2D Small(Texture2D src)
        {
            if (texMap.TryGetValue(src, out var d)) return d;
            var sp = AssetDatabase.GetAssetPath(src).ToLowerInvariant();
            if (sp.EndsWith(".ttf") || sp.EndsWith(".otf") || sp.EndsWith(".fontsettings") || src.name.Contains("Font Texture")) return texMap[src] = src;   // 动态字体贴图不能拍成静态副本
            bool compressed = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(src.graphicsFormat);
            if (compressed && Mathf.Max(src.width, src.height) <= 2048) return texMap[src] = src;
            if (Mathf.Max(src.width, src.height) <= 256) return texMap[src] = src;   // 小贴图（SketchUp 材质色块）不拍副本：账房方几 140×56 的 ASTC 副本真机上发白，原图本来就小
            float k = Mathf.Min(1f, 2048f / Mathf.Max(src.width, src.height));
            int w = Mathf.Max(4, Mathf.RoundToInt(src.width * k / 4f) * 4), h = Mathf.Max(4, Mathf.RoundToInt(src.height * k / 4f) * 4);
            bool lin = !UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(src.graphicsFormat);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, lin ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt); var old = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, lin) { name = src.name, wrapModeU = src.wrapModeU, wrapModeV = src.wrapModeV, filterMode = src.filterMode, anisoLevel = src.anisoLevel };
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(true); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            EditorUtility.CompressTexture(t, TextureFormat.ASTC_6x6, TextureCompressionQuality.Normal);
            AssetDatabase.CreateAsset(t, $"{TexDir}/t{nt++}.asset");
            before += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(src); after += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
            return texMap[src] = t;
        }
        Material Mat(Material m)
        {
            if (!m) return m; if (matMap.TryGetValue(m, out var d)) return d;
            Material copy = null;
            foreach (var pn in m.GetTexturePropertyNames())
            {
                if (!(m.GetTexture(pn) is Texture2D tx)) continue;
                var sm = Small(tx); if (sm == tx) continue;
                if (!copy) copy = new Material(m) { name = m.name };
                copy.SetTexture(pn, sm);
            }
            if (copy) AssetDatabase.CreateAsset(copy, $"{TexDir}/m{matMap.Count}.mat");
            return matMap[m] = copy ? copy : m;
        }
        foreach (var r in sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
        {
            var ms = r.sharedMaterials; bool ch = false;
            for (int i = 0; i < ms.Length; i++) { var n = Mat(ms[i]); if (n != ms[i]) { ms[i] = n; ch = true; } }
            if (ch) r.sharedMaterials = ms;
        }
        AssetDatabase.SaveAssets();
        Log($"贴图压缩 {nt} 张：{before / 1048576.0:F0} MB → {after / 1048576.0:F0} MB，换材质 {matMap.Values.Count(v => v.name != null && AssetDatabase.GetAssetPath(v).StartsWith(TexDir))} 个");
    }

    public static void Build()
    {
        var setPath = "Assets/Resources/PXR_ProjectSetting.asset";
        var set = AssetDatabase.LoadMainAssetAtPath(setPath);
        SerializedObject so = set ? new SerializedObject(set) : null; var anchor = so?.FindProperty("spatialAnchor");
        bool oldAnchor = anchor != null && anchor.boolValue;
        // 附加光（40 盏灯笼/补光）逐像素太重：只在打这个预览包时改逐顶点，打完还原（PICO_Forward 是共用的）
        var rp = GraphicsSettings.currentRenderPipeline; SerializedObject rso = rp ? new SerializedObject(rp) : null; var alm = rso?.FindProperty("m_AdditionalLightsRenderingMode");
        int oldAlm = alm != null ? alm.intValue : -1;
        // 固定注视点渲染（PICO 4）：画面边缘降分辨率、中心不变；只在打这个预览包时开 High，打完还原
        var fov = so?.FindProperty("foveationLevel"); int oldFov = fov != null ? fov.enumValueIndex : -1;
        try
        {
            if (anchor != null) { anchor.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); }
            if (alm != null) { alm.intValue = 2; rso.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); Log($"附加光 {rp.name}：{oldAlm} → 2（逐顶点，仅本包）"); }
            if (fov != null) { int hi = Array.IndexOf(fov.enumNames, "High"); if (hi >= 0) { fov.enumValueIndex = hi; so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); Log($"注视点渲染 {fov.enumNames[oldFov]} → High（仅本包）"); } }
            PlayerSettings.enableFrameTimingStats = true;
            System.IO.Directory.CreateDirectory("Builds");
            var rep = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Out }, locationPathName = Apk, target = BuildTarget.Android, options = BuildOptions.None });
            var s = rep.summary;
            Log($"打包 {s.result} 大小 {s.totalSize / 1048576.0:F1} MB 用时 {s.totalTime.TotalMinutes:F1} 分 错误 {s.totalErrors}");
            var all = rep.packedAssets.SelectMany(p => p.contents).ToArray();
            foreach (var g in all.GroupBy(c => c.type != null ? c.type.Name : "?").OrderByDescending(g => g.Sum(c => (long)c.packedSize)).Take(8)) Log($"类别 {g.Key} {g.Sum(c => (long)c.packedSize) / 1048576.0:F1} MB");
            var big = all.GroupBy(c => c.sourceAssetPath).Select(g => (g.Key, g.Sum(c => (long)c.packedSize))).OrderByDescending(x => x.Item2).Take(20);
            foreach (var (path, size) in big) Log($"大件 {size / 1048576.0:F1} MB {path}");
            if (s.result != BuildResult.Succeeded) throw new Exception("打包失败 " + s.result);
        }
        finally
        {
            if (anchor != null) { anchor.boolValue = oldAnchor; so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); }
            if (alm != null) { alm.intValue = oldAlm; rso.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); }
            if (fov != null && oldFov >= 0) { fov.enumValueIndex = oldFov; so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); }
        }
    }
}
