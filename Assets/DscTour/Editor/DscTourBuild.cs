// 导览 12-11 一键搭建：读 Assets/DscTour/tour_layout.json → 在 unitylatest 里建「导览_1211」（站位 / 带路路线 / 按时刻的道具 / 白鹭 / 狗 / 过渡效果）。
// 存 unitylatest；Temple 只改一处：S2_婚礼摆件_1210 默认关（婚嫁布置只在②时刻出现）。菜单：DSC/导览/…   批处理：-executeMethod DscTourBuild.Batch [-dsctourout=<目录>]；BatchDecor 搭建后按机位截图
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Dsc.Birds;
using Dsc.Tour;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class DscTourBuild
{
    const string Dir = "Assets/DscTour/";
    const string Layout = Dir + "tour_layout.json";
    const string MainScene = "Assets/Temple/Scenes/Temple.unity";
    const string AddScene = "Assets/Temple/Scenes/unitylatest.unity";
    public const string RootName = "导览_1211";
    public const string DefaultOut = "C:/dsc_work/tour1211/build";
    static readonly Vector3 Gate = new Vector3(-8f, 0f, -23.6f);

    // ———————— json ————————
    [Serializable] class J { public TourMoment[] moments; public JS[] stations; public JR[] rooms; public JL[] legs; public JP[] props; public JG egret, dog; public string[] hideNames; }
    [Serializable] class JS { public string id, beat, act; public int moment; public float[] pos, faceTo, guide, actCenter; public float face = float.NaN, y0 = 3.2f, guideY0 = 3.2f; }
    [Serializable] class JR { public string name; public float[] box, door; public float y0 = 3.2f; }   // door：模型里没门洞时的名义门位（墙上一点）
    [Serializable] class JD { public string room; public bool exit, mist; }
    [Serializable] class JL { public int guide; public JD[] doors; public float[] via, viaEnd; }   // via：先经过的路点（x,z 成对），在门之前；viaEnd：过完门后、到站前经过的路点
    [Serializable] class JP { public string name, src, on, note, door; public int moment; public float[] at; public float yaw, len, h, dy, scale = 1f, y0 = 3.2f, doorOut = 0.5f, rx, rz, bob, spin, rate = 40f; public bool snap, pass, cord; public string blend; public JSilk silk; }   // rx/rz 俯仰/侧倾；bob 上下浮动幅度(m)、spin 自转(度/秒)；pass=不当障碍；blend="形态键=值;…"（烘成静态网格）；fx:petals 飘落纸屑 len=东西宽 h=南北深 dy=离地高 rate=每秒片数   // snap：贴纸贴到身后的墙（yaw=看的人那一侧）
    [Serializable] class JG { public string model; public float h; }

    class Opening { public string room; public Vector3 mid, n; public float width; public bool connected, closed; public string side; }

    static StringBuilder L;
    static string outDir;
    static int warns;
    static void Log(string s) { L.AppendLine(s); Debug.Log("DSC_TOURBUILD " + s); }
    static void Warn(string s) { warns++; Log("WARN " + s); }
    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string V(Vector3 v) => "(" + F(v.x) + "," + F(v.y) + "," + F(v.z) + ")";
    static string Arg(string k) { foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith(k)) return a.Substring(k.Length); return null; }

    [MenuItem("DSC/导览/按 tour_layout.json 重新搭建")]
    static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("先退出 Play"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        int bad = Build(DefaultOut);
        EditorUtility.DisplayDialog("导览搭建", bad == 0 ? "完成（警告 " + warns + " 条），记录在 " + DefaultOut : "失败，看 Console", "好");
    }

    [MenuItem("DSC/导览/模拟走一遍（截图）")]
    static void MenuSim() { if (!EditorApplication.isPlaying) StartSim(DefaultOut); }

    public static void Batch()
    {
        var o = Arg("-dsctourout=") ?? DefaultOut;
        int bad = Build(o);
        if (bad > 0) { EditorApplication.Exit(2); return; }
        // 安卓编译检查另起一次编辑器跑（BatchCompile）：同一进程刚导完资源就编会撞上 Unity 内部 InvalidCastException
        StartSim(o);
    }

    public static void BatchCompile()
    {
        var o = Arg("-dsctourout=") ?? DefaultOut;
        bool ok = FieldSimMenu.CompileAndroid();
        File.AppendAllText(o + "/build_log.txt", ok ? "ANDROID COMPILE OK\n" : "ANDROID COMPILE FAIL\n");
        EditorApplication.Exit(ok ? 0 : 4);
    }

    static void StartSim(string o)
    {
        Directory.CreateDirectory(o);
        SessionState.SetString(TourSimDriver.Key, o);
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    // ———————————————————————— 搭建 ————————————————————————
    static int Build(string o)
    {
        outDir = o; L = new StringBuilder(); warns = 0;
        Directory.CreateDirectory(outDir);
        int bad = 0;
        try { bad = BuildInner(); }
        catch (Exception e) { Log("ERR " + e); bad = 1; }
        NavMesh.RemoveAllNavMeshData();
        Log(bad == 0 ? "BUILD OK warns=" + warns : "BUILD FAIL");
        File.WriteAllText(Path.Combine(outDir, "build_log.txt"), L.ToString());
        return bad;
    }

    static J lay;
    static Vector3 gateNav;

    static int BuildInner()
    {
        var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(Layout);
        if (!ta) { Log("ERR 没有 " + Layout); return 1; }
        lay = JsonUtility.FromJson<J>(ta.text);
        Log("layout stations=" + lay.stations.Length + " legs=" + lay.legs.Length + " props=" + lay.props.Length + " rooms=" + lay.rooms.Length);
        if (lay.legs.Length != lay.stations.Length - 1) { Log("ERR legs 数应为 stations-1"); return 1; }

        // 1) Temple + 建筑碰撞体（只在内存里，不存）
        var temple = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        // 婚礼摆件平时不出现：Temple 里的 S2 根物体默认关掉（导览到②婚嫁时按时刻放出自己的复制品）。先存 Temple，再加只在内存里的碰撞体
        foreach (var g in temple.GetRootGameObjects())
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
                if (t.name == "S2_婚礼摆件_1210" && t.gameObject.activeSelf) { t.gameObject.SetActive(false); EditorSceneManager.MarkSceneDirty(temple); Log("Temple: 关掉 " + t.name); }
        if (temple.isDirty && !EditorSceneManager.SaveScene(temple)) { Log("ERR 存 Temple 失败"); return 1; }
        DscSilk.ResetCache();
        int nc = 0;
        var troot = GameObject.Find("Temple");
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; if (!(n.StartsWith("bt_") || n.StartsWith("bv_"))) continue;
            var m = mf.sharedMesh; if (!m || !mf.gameObject.activeInHierarchy) continue;
            bool tri = true; for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) tri = false;
            if (tri && !mf.GetComponent<Collider>()) { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m; nc++; }
        }
        Physics.SyncTransforms();
        Log("temple colliders +" + nc);

        // 2) 地面高（只用 Temple 的碰撞体，unitylatest 还没打开）
        var S = new TourStation[lay.stations.Length];
        for (int i = 0; i < S.Length; i++)
        {
            var js = lay.stations[i];
            var st = new TourStation { id = js.id, beat = js.beat, moment = js.moment, act = string.IsNullOrEmpty(js.act) ? "look" : js.act };
            st.pos = Ground(js.pos[0], js.pos[1], js.y0);
            if (js.faceTo != null && js.faceTo.Length >= 2) st.face = Yaw(new Vector3(js.faceTo[0], 0, js.faceTo[1]) - st.pos);
            else st.face = float.IsNaN(js.face) ? 0f : js.face;
            S[i] = st;
        }
        var propFloor = new float[lay.props.Length];
        for (int i = 0; i < lay.props.Length; i++) { var p = lay.props[i]; if (p.at != null && p.at.Length >= 2) propFloor[i] = Ground(p.at[0], p.at[1], p.y0).y; }

        // 3) 门洞
        var openings = new Dictionary<string, List<Opening>>();
        BuildNav(null);
        NavMesh.SamplePosition(Gate, out var gh, 2f, NavMesh.AllAreas); gateNav = gh.position;
        foreach (var r in lay.rooms) openings[r.name] = FindOpenings(r);

        // 4) unitylatest：删旧的、建根
        var ul = EditorSceneManager.OpenScene(AddScene, OpenSceneMode.Additive);
        foreach (var sc in new[] { temple, ul })
            foreach (var g in sc.GetRootGameObjects()) if (g.name == RootName) { Object.DestroyImmediate(g); Log("删旧 " + RootName + " @" + sc.name); }
        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, ul);
        root.transform.position = Vector3.zero;
        var propsRoot = Child(root, "道具（按时刻）");

        // 5) 道具
        var placed = new Dictionary<string, GameObject>();
        var obsByM = new Dictionary<int, List<Bounds>>();
        var propInfo = new List<string>();
        for (int i = 0; i < lay.props.Length; i++)
        {
            var p = lay.props[i];
            try { var go = MakeProp(p, propFloor[i], propsRoot, placed, openings, ul); if (go) { foreach (var rr in go.GetComponentsInChildren<Renderer>(true)) rr.allowOcclusionWhenDynamic = false; placed[p.moment + "/" + p.name] = go; var b = Bnd(go);
                    var tpx = go.GetComponent<TourProp>(); if (tpx) { tpx.bounds = b; tpx.hasBounds = true; }
                    if (!p.pass && p.src != "silk" && (p.at == null || p.at.Length < 2 || b.min.y - propFloor[i] < 1.6f)) { if (!obsByM.TryGetValue(p.moment, out var ol)) obsByM[p.moment] = ol = new List<Bounds>(); ol.Add(b); } propInfo.Add(p.name + "|" + p.moment + "|" + F(b.center.x) + "|" + F(b.center.z) + "|" + F(b.size.x) + "|" + F(b.size.z) + "|" + F(b.min.y) + "|" + F(b.max.y)); } }
            catch (Exception e) { Warn("道具 " + p.name + " 出错 " + e.Message); }
        }

        SilkClash(placed);

        // 6) 带路点 / 路线（道具当障碍重建 NavMesh）
        // 每个时刻只拿本时刻的道具当障碍（喜宴桌子不该挡别的时刻的路）
        int navM = int.MinValue;
        void NavFor(int m) { if (m == navM) return; navM = m; BuildNav(obsByM.TryGetValue(m, out var l) ? l : new List<Bounds>()); }
        foreach (var m in S.Select(x => x.moment).Distinct().OrderBy(x => x))
        { NavFor(m); for (int i = 0; i < S.Length; i++) if (S[i].moment == m) GuideSpot(S[i], lay.stations[i]); }
        var legs = new TourLeg[lay.legs.Length];
        var legInfo = new StringBuilder();
        for (int k = 0; k < legs.Length; k++)
        {
            var jl = lay.legs[k]; var a = S[k]; var b = S[k + 1];
            NavFor(b.moment);
            var leg = new TourLeg { guide = jl.guide };
            leg.pts = Route(a.pos, b.pos, jl, openings, out var mist, out var note, out var crs);
            leg.gpts = Route(a.guideSpot, b.guideSpot, jl, openings, out _, out var gnote, out var gcrs);
            if (mist.HasValue) leg.mistAt = TourDirector.ProjectOn(leg.pts, mist.Value);
            PairCrossings(leg, crs, gcrs, ref note);
            legs[k] = leg;
            Log("LEG " + a.id + ">" + b.id + " guide=" + jl.guide + " len=" + F(TourDirector.PathLen(leg.pts)) + " glen=" + F(TourDirector.PathLen(leg.gpts)) + " mistAt=" + F(leg.mistAt) + " | " + note + " | g: " + gnote);
        }

        // 7) 带路动物
        var guides = new TourGuide[3];
        guides[1] = MakeEgret(root, S);
        guides[2] = MakeDog(root, S);
        var rooster = Object.FindObjectsOfType<BirdBrain>(true).FirstOrDefault(x => x.name == "公鸡");
        if (!rooster) Warn("场景里没有名叫「公鸡」的 BirdBrain（第 1–14 段带路要借它）");
        else Log("rooster " + V(rooster.transform.position) + " scene=" + rooster.gameObject.scene.name);

        // 8) 过渡效果
        var fxGo = Child(root, "导览效果");
        var fx = fxGo.AddComponent<TourFx>();
        Directory.CreateDirectory(Dir + "Materials");
        fx.dimMat = Mat("换站压暗", 4, 8, 0, Color.black, 3990);
        fx.mistMat = Mat("水汽", 4, 8, 0, new Color(0.92f, 0.95f, 0.97f, 0f), 3991);
        fx.dotMat = Mat("指路光点", 1, 4, 1, new Color(1f, 0.78f, 0.42f, 0.95f), 3001);
        fx.ringMat = Mat("到站光圈", 2, 4, 0, new Color(1f, 0.8f, 0.45f, 0.9f), 3002);
        fx.cardEdgeMat = Mat("过渡页_边", 4, 8, 0, new Color(0.47f, 0.16f, 0.12f, 0.96f), 4000);
        fx.cardBgMat = Mat("过渡页_纸", 4, 8, 0, new Color(0.94f, 0.90f, 0.81f, 0.97f), 4001);
        fx.textMat = Mat("过渡页_字", 3, 8, 0, Color.white, 4002);

        // 9) 总控
        var dir = root.AddComponent<TourDirector>();
        dir.fx = fx; dir.guides = guides; dir.moments = lay.moments; dir.stations = S; dir.legs = legs;
        if (lay.hideNames != null && lay.hideNames.Length > 0) dir.hideNames = lay.hideNames;
        foreach (var hn in dir.hideNames)
        {
            int cnt = 0; foreach (var sc in new[] { temple, ul }) foreach (var g in sc.GetRootGameObjects()) cnt += g.GetComponentsInChildren<Transform>(true).Count(t => t.name == hn);
            Log("hide " + hn + " found=" + cnt); if (cnt == 0) Warn("要藏的旧内容「" + hn + "」没找到");
        }

        // 只留开场时刻（0）和常驻（-1）开着：编辑器里打开场景时不会所有时刻的布置叠在一起，②婚嫁的东西到时刻才出现
        int off = 0;
        foreach (var tp in propsRoot.GetComponentsInChildren<TourProp>(true)) { bool on = tp.moment < 0 || tp.moment == 0; if (!on) off++; tp.gameObject.SetActive(on); }
        Log("props 默认关（非开场时刻）=" + off);
        EditorSceneManager.MarkSceneDirty(ul);
        if (!EditorSceneManager.SaveScene(ul)) { Log("ERR 存 unitylatest 失败"); return 1; }
        Log("saved unitylatest");

        // 10) 路线数据（给验收页画图）
        var js2 = new StringBuilder("{\"stations\":[");
        for (int i = 0; i < S.Length; i++)
        {
            var s = S[i];
            js2.Append((i > 0 ? "," : "") + "{\"id\":\"" + s.id + "\",\"beat\":\"" + s.beat.Replace("\"", "'") + "\",\"m\":" + s.moment + ",\"x\":" + F(s.pos.x) + ",\"y\":" + F(s.pos.y) + ",\"z\":" + F(s.pos.z) + ",\"face\":" + F(s.face) + ",\"gx\":" + F(s.guideSpot.x) + ",\"gz\":" + F(s.guideSpot.z) + ",\"act\":\"" + s.act + "\"}");
        }
        js2.Append("],\"legs\":[");
        for (int k = 0; k < legs.Length; k++)
            js2.Append((k > 0 ? "," : "") + "{\"guide\":" + legs[k].guide + ",\"mistAt\":" + F(legs[k].mistAt) + ",\"cross\":[" + (legs[k].cross == null ? "" : string.Join(",", legs[k].cross.Select(F))) + "],\"crossEnd\":[" + (legs[k].crossEnd == null ? "" : string.Join(",", legs[k].crossEnd.Select(F))) + "],\"pts\":[" + string.Join(",", legs[k].pts.Select(p => "[" + F(p.x) + "," + F(p.z) + "]")) + "],\"gpts\":[" + string.Join(",", legs[k].gpts.Select(p => "[" + F(p.x) + "," + F(p.z) + "]")) + "]}");
        js2.Append("],\"openings\":[");
        js2.Append(string.Join(",", openings.SelectMany(kv => kv.Value).Select(op => "{\"room\":\"" + op.room + "\",\"x\":" + F(op.mid.x) + ",\"z\":" + F(op.mid.z) + ",\"nx\":" + F(op.n.x) + ",\"nz\":" + F(op.n.z) + ",\"w\":" + F(op.width) + ",\"conn\":" + (op.connected ? "true" : "false") + ",\"sealed\":" + (op.closed ? "true" : "false") + "}")));
        js2.Append("],\"props\":[");
        js2.Append(string.Join(",", propInfo.Select(s => { var f = s.Split('|'); return "{\"name\":\"" + f[0] + "\",\"m\":" + f[1] + ",\"x\":" + f[2] + ",\"z\":" + f[3] + ",\"sx\":" + f[4] + ",\"sz\":" + f[5] + ",\"y0\":" + f[6] + ",\"y1\":" + f[7] + "}"; })));
        js2.Append("]}");
        File.WriteAllText(Path.Combine(outDir, "route.json"), js2.ToString(), new UTF8Encoding(false));
        return 0;
    }

    // ———————————————————————— 地面 / NavMesh ————————————————————————
    static Vector3 Ground(float x, float z, float y0)
    {
        if (Physics.Raycast(new Vector3(x, y0, z), Vector3.down, out var h, 10f)) return h.point;
        if (NavMesh.SamplePosition(new Vector3(x, 0f, z), out var nh, 2f, NavMesh.AllAreas)) return nh.position;
        Warn("地面没打到 " + F(x) + "," + F(z)); return new Vector3(x, 0f, z);
    }

    static float Yaw(Vector3 d) { d.y = 0; return d.sqrMagnitude < 1e-6f ? 0f : Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f); }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

    static void BuildNav(List<Bounds> obstacles)
    {
        NavMesh.RemoveAllNavMeshData();
        var st = NavMesh.CreateSettings(); st.agentRadius = 0.2f; st.agentHeight = 1.6f; st.agentClimb = 0.25f; st.agentSlope = 40f; st.overrideVoxelSize = true; st.voxelSize = 0.08f;
        var b = new Bounds(new Vector3(-2.5f, 2f, 3.5f), new Vector3(78f, 16f, 98f));
        var src = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(b, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), src);
        // 只要 Temple 建筑（unitylatest 里旧家具不算——导览时它们是藏起来的）
        src.RemoveAll(s => s.component && s.component.gameObject.scene.name != "Temple");
        if (obstacles != null)
            foreach (var ob in obstacles)
            {
                if (ob.size.y < 0.05f || ob.max.y < ob.min.y) continue;
                src.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(ob.center, Quaternion.identity, Vector3.one), size = ob.size + new Vector3(0.1f, 0.4f, 0.1f), area = 1 });
            }
        var data = NavMeshBuilder.BuildNavMeshData(st, src, b, Vector3.zero, Quaternion.identity);
        NavMesh.AddNavMeshData(data);
        Log("navmesh sources=" + src.Count + (obstacles != null ? " +props " + obstacles.Count : ""));
    }

    static bool Connected(Vector3 p)
    {
        if (!NavMesh.SamplePosition(p, out var h, 0.5f, NavMesh.AllAreas)) return false;
        var path = new NavMeshPath();
        return NavMesh.CalculatePath(gateNav, h.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
    }

    // 房间四面墙上找门洞：沿墙每 5 cm 在 1.0 m / 1.7 m 高横穿墙打射线（里外各 0.7 m），都没挡 = 开口；连续 ≥0.7 m 算一个门洞
    static List<Opening> FindOpenings(JR r)
    {
        var res = new List<Opening>();
        float x0 = r.box[0], z0 = r.box[1], x1 = r.box[2], z1 = r.box[3];
        var sides = new[]
        {
            ("南", new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(0, 0, -1)),
            ("北", new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), new Vector3(0, 0, 1)),
            ("西", new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), new Vector3(-1, 0, 0)),
            ("东", new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(1, 0, 0)),
        };
        foreach (var (name, a, b, n) in sides)
        {
            float len = (b - a).magnitude; Vector3 dir = (b - a) / len;
            float runStart = -1f;
            for (float t = 0.2f; t <= len - 0.2f + 1e-3f; t += 0.05f)
            {
                var p = a + dir * t;
                var fin = Ground(p.x - n.x * 0.7f, p.z - n.z * 0.7f, r.y0);
                bool free = true;
                foreach (float hh in new[] { 1.0f, 1.7f })
                {
                    var o = new Vector3(p.x, fin.y + hh, p.z) - n * 0.7f;
                    if (Physics.Raycast(o, n, 1.4f)) { free = false; break; }
                    if (Physics.Raycast(o + n * 1.4f, -n, 1.4f)) { free = false; break; }
                }
                if (free && runStart < 0f) runStart = t;
                bool last = t + 0.05f > len - 0.2f + 1e-3f;
                if ((!free || last) && runStart >= 0f)
                {
                    float tEnd = free ? t : t - 0.05f, w = tEnd - runStart + 0.05f;
                    if (w >= 0.7f)
                    {
                        var mid = a + dir * ((runStart + tEnd) / 2f);
                        var gin = Ground(mid.x - n.x * 0.8f, mid.z - n.z * 0.8f, r.y0); var gout = Ground(mid.x + n.x * 0.9f, mid.z + n.z * 0.9f, r.y0);
                        var op = new Opening { room = r.name, side = name, mid = new Vector3(mid.x, (gin.y + gout.y) / 2f, mid.z), n = n, width = w, connected = Connected(gout) };
                        res.Add(op);
                        Log("OPEN " + r.name + " " + name + " mid=" + V(op.mid) + " w=" + F(w) + " outside_conn=" + op.connected + " in_y=" + F(gin.y) + " out_y=" + F(gout.y));
                    }
                    runStart = -1f;
                }
            }
        }
        if (res.Count == 0 && r.door != null && r.door.Length >= 2)
        {
            // 封闭屋子：在名义门位放一道"假门"，过门时渐黑/水汽把人挪进去
            var dp = new Vector3(r.door[0], 0, r.door[1]);
            var cand = new[] { ("南", Mathf.Abs(dp.z - z0), new Vector3(0, 0, -1)), ("北", Mathf.Abs(dp.z - z1), new Vector3(0, 0, 1)), ("西", Mathf.Abs(dp.x - x0), new Vector3(-1, 0, 0)), ("东", Mathf.Abs(dp.x - x1), new Vector3(1, 0, 0)) }.OrderBy(c => c.Item2).First();
            var n = cand.Item3;
            if (n.z != 0) dp.z = n.z < 0 ? z0 : z1; else dp.x = n.x < 0 ? x0 : x1;
            var gin = Ground(dp.x - n.x * 0.9f, dp.z - n.z * 0.9f, r.y0); var gout = Ground(dp.x + n.x * 0.9f, dp.z + n.z * 0.9f, r.y0);
            var op = new Opening { room = r.name, side = cand.Item1, mid = new Vector3(dp.x, (gin.y + gout.y) / 2f, dp.z), n = n, width = 0f, connected = Connected(gout), closed = true };
            res.Add(op);
            Log("SEALED " + r.name + " 名义门 " + cand.Item1 + " mid=" + V(op.mid) + " outside_conn=" + op.connected + " in_y=" + F(gin.y) + " out_y=" + F(gout.y));
            if (!op.connected) Warn("房间「" + r.name + "」名义门外侧不连通");
        }
        else if (res.Count == 0) Warn("房间「" + r.name + "」四面墙都没找到门洞，也没给名义门位");
        return res;
    }

    // 一段路：导航网格；不通就补直线（并记下来）。
    // 补直线 ≥ CrossMin 米（隔着墙 / 导航网格不连通）→ 记一次"过渡"（渐黑把人和动物一起挪过去）；短的（门槛、窄门）直接走。
    // 导航能通但绕远（> 3 倍直线 + 4 m）而两点很近（< 3 m，门两侧）→ 直接穿门走直线。
    const float CrossMin = 3f;
    static List<Vector3> Seg(Vector3 p, Vector3 q, StringBuilder note, List<(Vector3 a, Vector3 b, bool mist)> crosses)
    {
        var outp = new List<Vector3>();
        float straight = Flat(q - p).magnitude;
        bool okP = NavMesh.SamplePosition(p, out var hp, 0.8f, NavMesh.AllAreas), okQ = NavMesh.SamplePosition(q, out var hq, 0.8f, NavMesh.AllAreas);
        var path = new NavMeshPath();
        if (okP && okQ && NavMesh.CalculatePath(hp.position, hq.position, NavMesh.AllAreas, path) && path.corners.Length > 0)
        {
            float plen = 0f; for (int i = 1; i < path.corners.Length; i++) plen += Flat(path.corners[i] - path.corners[i - 1]).magnitude;
            if (straight < 3f && (path.status != NavMeshPathStatus.PathComplete || plen > straight * 3f + 4f))
            { outp.Add(p); outp.Add(q); note.Append("[穿门直走 " + F(straight) + "m]"); return outp; }
            outp.Add(p); outp.AddRange(path.corners);
            if (path.status != NavMeshPathStatus.PathComplete)
            {
                var last = path.corners[path.corners.Length - 1]; float fill = Flat(last - q).magnitude;
                if (fill >= CrossMin && crosses != null) { crosses.Add((last, q, false)); note.Append("[过渡 " + F(fill) + "m " + F(last.x) + "," + F(last.z) + "→" + F(q.x) + "," + F(q.z) + "]"); }
                else note.Append("[补直线 " + F(fill) + "m]");
            }
            outp.Add(q);
        }
        else
        {
            outp.Add(p); outp.Add(q);
            if (straight >= CrossMin && crosses != null) { crosses.Add((p, q, false)); note.Append("[过渡(整段) " + F(straight) + "m]"); }
            else note.Append("[整段直线 " + F(straight) + "m]");
        }
        return outp;
    }

    // 客人路线和动物路线各自算出的过渡，按位置配对（起点相距 < 5 m）；客人有、动物没有的 → 投到动物路线上；动物独有的 → 动物自己悄悄跳过
    static void PairCrossings(TourLeg leg, List<(Vector3 a, Vector3 b, bool mist)> crs, List<(Vector3 a, Vector3 b, bool mist)> gcrs, ref string note)
    {
        var used = new bool[gcrs.Count];
        var rows = new List<(float c, float ce, float g, float ge, bool m)>();
        foreach (var c in crs)
        {
            int bi = -1; float bd = 5f;
            for (int j = 0; j < gcrs.Count; j++) { if (used[j]) continue; float d = Flat(gcrs[j].a - c.a).magnitude; if (d < bd) { bd = d; bi = j; } }
            float ca = TourDirector.ProjectOn(leg.pts, c.a), cb = Mathf.Max(ca, TourDirector.ProjectOn(leg.pts, c.b));
            float ga, gb;
            if (bi >= 0) { used[bi] = true; ga = TourDirector.ProjectOn(leg.gpts, gcrs[bi].a); gb = TourDirector.ProjectOn(leg.gpts, gcrs[bi].b); }
            else { ga = TourDirector.ProjectOn(leg.gpts, c.a); gb = TourDirector.ProjectOn(leg.gpts, c.b); }
            rows.Add((ca, cb, ga, Mathf.Max(ga, gb), c.mist));
        }
        rows.Sort((x, y) => x.c.CompareTo(y.c));
        for (int i = 1; i < rows.Count; i++) if (rows[i].g < rows[i - 1].ge) { var r = rows[i]; r.g = rows[i - 1].ge + 0.5f; r.ge = Mathf.Max(r.ge, r.g); rows[i] = r; Warn("过渡顺序在动物路线上倒了，已顺延"); }
        // 两次过渡挨得太近（<1.5 m）就并成一次黑场，免得连闪两下
        for (int i = rows.Count - 1; i >= 1; i--)
        {
            var p = rows[i - 1]; var r = rows[i];
            if (p.ce > p.c + 0.01f && r.ce > r.c + 0.01f && p.m == r.m && r.c - p.ce < 1.5f)
            { p.ce = r.ce; p.ge = Mathf.Max(p.ge, r.ge); rows[i - 1] = p; rows.RemoveAt(i); note += " [过渡合并]"; }
        }
        if (rows.Count > 0)
        {
            leg.cross = rows.Select(r => r.c).ToArray(); leg.crossEnd = rows.Select(r => r.ce).ToArray();
            leg.gcross = rows.Select(r => r.g).ToArray(); leg.gcrossEnd = rows.Select(r => r.ge).ToArray();
            leg.crossMist = rows.Select(r => r.m).ToArray();
            note += " cross=" + string.Join("/", rows.Select(r => F(r.c) + "~" + F(r.ce))) + " gcross=" + string.Join("/", rows.Select(r => F(r.g) + "~" + F(r.ge)));
        }
        var sk = new List<(float a, float b)>();
        for (int j = 0; j < gcrs.Count; j++) if (!used[j]) { float a = TourDirector.ProjectOn(leg.gpts, gcrs[j].a), b = TourDirector.ProjectOn(leg.gpts, gcrs[j].b); if (b > a + 0.5f) sk.Add((a, b)); }
        if (sk.Count > 0) { leg.gskipFrom = sk.Select(x => x.a).ToArray(); leg.gskipTo = sk.Select(x => x.b).ToArray(); note += " gskip=" + string.Join("/", sk.Select(x => F(x.a) + "~" + F(x.b))); }
    }

    static Vector3[] Route(Vector3 from, Vector3 to, JL jl, Dictionary<string, List<Opening>> openings, out Vector3? mist, out string noteS, out List<(Vector3 a, Vector3 b, bool mist)> crosses)
    {
        mist = null; var note = new StringBuilder(); crosses = new List<(Vector3, Vector3, bool)>();
        var pts = new List<Vector3>();
        var cur = from;
        var doors = jl.doors;
        if (jl.via != null) for (int i = 0; i + 1 < jl.via.Length; i += 2) { var v = Ground(jl.via[i], jl.via[i + 1], 3.2f); pts.AddRange(Seg(cur, v, note, crosses)); cur = v; note.Append("[经 " + F(v.x) + "," + F(v.z) + "]"); }
        if (doors != null)
            foreach (var d in doors)
            {
                if (!openings.TryGetValue(d.room, out var ops) || ops.Count == 0) { note.Append("[" + d.room + " 无门洞]"); continue; }
                // 先挑外侧连通的；再挑 (当前点→门→终点) 最短的
                var best = ops.OrderBy(o => o.connected ? 0 : 1).ThenBy(o => Flat(o.mid - cur).magnitude + Flat(to - o.mid).magnitude).First();
                var outside = Ground(best.mid.x + best.n.x * 0.9f, best.mid.z + best.n.z * 0.9f, 3.2f);
                var inside = Ground(best.mid.x - best.n.x * 0.9f, best.mid.z - best.n.z * 0.9f, 3.2f);
                var first = d.exit ? inside : outside; var second = d.exit ? outside : inside;
                pts.AddRange(Seg(cur, first, note, crosses)); pts.Add(best.mid); pts.Add(second);
                note.Append("[" + (d.exit ? "出" : "进") + d.room + best.side + (best.closed ? "名义门（过门渐变）" : "门") + " " + F(best.mid.x) + "," + F(best.mid.z) + "]");
                if (best.closed) crosses.Add((best.mid, best.mid, d.mist));
                else if (d.mist) mist = best.mid;
                cur = second;
            }
        if (jl.viaEnd != null) for (int i = 0; i + 1 < jl.viaEnd.Length; i += 2) { var v = Ground(jl.viaEnd[i], jl.viaEnd[i + 1], 3.2f); pts.AddRange(Seg(cur, v, note, crosses)); cur = v; note.Append("[经 " + F(v.x) + "," + F(v.z) + "]"); }
        pts.AddRange(Seg(cur, to, note, crosses));
        noteS = note.ToString();
        return Resample(pts, 0.5f);
    }

    static Vector3[] Resample(List<Vector3> pts, float step)
    {
        var clean = new List<Vector3>();
        foreach (var p in pts) if (clean.Count == 0 || Flat(p - clean[clean.Count - 1]).magnitude > 0.02f) clean.Add(p);
        if (clean.Count < 2) clean.Add(clean[0]);
        var o = new List<Vector3> { clean[0] };
        float carry = 0f;
        for (int i = 1; i < clean.Count; i++)
        {
            var a = clean[i - 1]; var b = clean[i]; float Ls = Flat(b - a).magnitude;
            float t = step - carry;
            while (t < Ls) { o.Add(Vector3.Lerp(a, b, t / Ls)); t += step; }
            carry = Ls - (t - step);
        }
        if (Flat(o[o.Count - 1] - clean[clean.Count - 1]).magnitude > 0.05f) o.Add(clean[clean.Count - 1]); else o[o.Count - 1] = clean[clean.Count - 1];
        // 每个点贴地（从点上方 1.2 m 往下打，避开屋顶）
        for (int i = 0; i < o.Count; i++)
            if (Physics.Raycast(o[i] + Vector3.up * 1.2f, Vector3.down, out var h, 2.5f)) o[i] = h.point;
        return o.ToArray();
    }

    // 带路动物在站上待的位置：给了就用；没给就在客人前方 ±25–55°、1.3–1.8 m 的可走处
    static void GuideSpot(TourStation st, JS js)
    {
        if (js.guide != null && js.guide.Length >= 2) st.guideSpot = Ground(js.guide[0], js.guide[1], js.guideY0);
        else
        {
            bool ok = false;
            foreach (float ang in new[] { 35f, -35f, 25f, -25f, 45f, -45f, 55f, -55f, 15f, -15f })
            {
                foreach (float r in new[] { 1.5f, 1.3f, 1.8f })
                {
                    var c = st.pos + Quaternion.Euler(0, st.face + ang, 0) * Vector3.forward * r;
                    if (!NavMesh.SamplePosition(c, out var h, 0.2f, NavMesh.AllAreas)) continue;
                    if (NavMesh.Raycast(st.pos, h.position, out _, NavMesh.AllAreas)) continue;
                    st.guideSpot = h.position; ok = true; break;
                }
                if (ok) break;
            }
            if (!ok) { st.guideSpot = Ground(st.pos.x + 1f, st.pos.z + 1f, js.y0); Warn(st.id + " 带路动物待命点没找到合适处"); }
        }
        st.guideYaw = Yaw(st.pos - st.guideSpot);
        st.actCenter = js.actCenter != null && js.actCenter.Length >= 2 ? Ground(js.actCenter[0], js.actCenter[1], js.guideY0) : st.guideSpot;
        Log("STATION " + st.id + " pos=" + V(st.pos) + " face=" + F(st.face) + " guide=" + V(st.guideSpot) + " act=" + st.act);
    }

    // ———————————————————————— 道具 ————————————————————————
    static GameObject Child(GameObject parent, string n) { var g = new GameObject(n); g.transform.SetParent(parent.transform, false); return g; }

    static Bounds Bnd(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    static GameObject FindByName(string n)
    {
        GameObject best = null;
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            var sc = SceneManager.GetSceneAt(s); if (!sc.isLoaded) continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                if (root.name == RootName) continue;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == n) { if (t.gameObject.activeInHierarchy) return t.gameObject; if (!best) best = t.gameObject; }
            }
        }
        return best;
    }

    static void Strip(GameObject g)
    {
        foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(c);
        foreach (var c in g.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var c in g.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(c);
        foreach (var c in g.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(c);
    }

    static GameObject MakeProp(JP p, float floorY, GameObject parent, Dictionary<string, GameObject> placed, Dictionary<string, List<Opening>> openings, Scene ul)
    {
        GameObject go = null;
        if (p.src.StartsWith("clone:"))
        {
            var srcName = p.src.Substring(6);
            var src = FindByName(srcName);
            if (!src) { Warn("道具 " + p.name + "：场景里没有「" + srcName + "」"); return null; }
            go = Object.Instantiate(src);
            go.SetActive(true);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
            Strip(go);
            go.transform.SetParent(parent.transform, true);
            var e = src.transform.eulerAngles;
            go.transform.rotation = Quaternion.Euler(0, p.yaw, 0) * Quaternion.Euler(p.rx, 0, p.rz) * Quaternion.Euler(e.x, 0, e.z);
            // 原物体开着的渲染器若被关（旧内容藏起来那种），复制品要开
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        }
        else if (p.src.StartsWith("quad:"))
        {
            // 贴纸（囍字、对联等）：竖直方片，双面，透明部分裁掉；h=高，len=宽（不填则方的）
            var tn = p.src.Substring(5);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "Textures/" + tn + ".png");
            if (!tex) { Warn("道具 " + p.name + "：没有贴图 " + tn); return null; }
            go = new GameObject("tmp");
            go.transform.SetParent(parent.transform, false);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(go.transform, false);
            float hh = p.h > 0f ? p.h : 0.5f, ww = p.len > 0f ? p.len : hh * tex.width / Mathf.Max(1f, tex.height);
            q.transform.localScale = new Vector3(ww, hh, 1f);
            q.GetComponent<MeshRenderer>().sharedMaterial = QuadMat(tn, tex);
            q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.rotation = Quaternion.Euler(0, p.yaw, 0) * Quaternion.Euler(p.rx, 0, p.rz);
        }
        else if (p.src.StartsWith("hy:") || p.src.StartsWith("asset:"))
        {
            var path = p.src.StartsWith("hy:") ? Dir + "Models/hy/" + p.src.Substring(3) + ".glb" : Dir + "Models/" + p.src.Substring(6);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) { Warn("道具 " + p.name + "：没有模型 " + path); return null; }
            go = new GameObject("tmp");
            go.transform.SetParent(parent.transform, false);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
            foreach (var c in go.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(c);
            if (!string.IsNullOrEmpty(p.blend)) BakeBlend(go, p);
            var b0 = Bnd(go);
            float s = 1f;
            if (p.len > 0f) s = p.len / Mathf.Max(1e-3f, Mathf.Max(b0.size.x, b0.size.z));
            else if (p.h > 0f) s = p.h / Mathf.Max(1e-3f, b0.size.y);
            go.transform.localScale = Vector3.one * s;
            go.transform.rotation = Quaternion.Euler(0, p.yaw, 0) * Quaternion.Euler(p.rx, 0, p.rz);
        }
        else if (p.src == "silk")
        {
            go = DscSilk.Make(p.silk, p.name, p.moment, parent.transform, Dir + "Materials/", null, Log, Warn);
            if (!go) return null;
            var tps = go.AddComponent<TourProp>(); tps.moment = p.moment; tps.note = p.note;
            return go;
        }
        else if (p.src == "fx:petals")
        {
            go = MakePetals(p, parent);
            go.name = p.name;
            go.transform.position = new Vector3(p.at[0], floorY + p.dy, p.at[1]);
            var tpf = go.AddComponent<TourProp>(); tpf.moment = p.moment; tpf.note = p.note;
            Log("PROP m" + p.moment + " " + p.name + " ← fx:petals at " + V(go.transform.position));
            return go;
        }
        else { Warn("道具 " + p.name + " src 不认识：" + p.src); return null; }

        go.name = p.name;
        if (p.scale > 0f && Mathf.Abs(p.scale - 1f) > 1e-3f) go.transform.localScale *= p.scale;

        Vector3 at; float baseY;
        if (!string.IsNullOrEmpty(p.door))
        {
            if (!openings.TryGetValue(p.door, out var ops) || ops.Count == 0) { Warn("道具 " + p.name + "：房间 " + p.door + " 没门洞"); Object.DestroyImmediate(go); return null; }
            var o = ops.OrderBy(x => x.connected ? 0 : 1).ThenByDescending(x => x.width).First();
            at = o.mid + o.n * p.doorOut; baseY = o.mid.y;
            go.transform.rotation = Quaternion.Euler(0, Yaw(o.n) + p.yaw, 0);
        }
        else
        {
            at = new Vector3(p.at[0], 0, p.at[1]); baseY = floorY;
            if (!string.IsNullOrEmpty(p.on))
            {
                if (placed.TryGetValue(p.moment + "/" + p.on, out var host) && host) baseY = Bnd(host).max.y;
                else Warn("道具 " + p.name + "：要放在「" + p.on + "」上，但它没摆出来");
            }
        }
        var b = Bnd(go);
        go.transform.position += new Vector3(at.x - b.center.x, baseY + p.dy - b.min.y, at.z - b.center.z);
        if (p.snap)
        {
            var dir = Quaternion.Euler(0, p.yaw, 0) * Vector3.forward;
            var c0 = Bnd(go).center;
            if (Physics.Raycast(c0 + dir * 0.8f, -dir, out var wh, 1.6f)) { float d = Vector3.Dot(wh.point - c0, dir) + 0.015f; go.transform.position += dir * d; Log("  snap " + p.name + " d=" + F(d) + " hit=" + wh.collider.name); }
            else Warn("道具 " + p.name + "：贴墙没找到墙");
        }
        if (p.cord) { if (p.bob > 0f || Mathf.Abs(p.spin) > 0f) Warn("道具 " + p.name + "：会浮动的不挂吊绳"); else DscSilk.Cord(go, Dir + "Materials/", Log, Warn); }
        var tp = go.AddComponent<TourProp>(); tp.moment = p.moment; tp.note = p.note;
        if (p.bob > 0f || Mathf.Abs(p.spin) > 0f) { var fl = go.AddComponent<TourFloat>(); fl.amp = p.bob; fl.spin = p.spin; fl.phase = (p.name.GetHashCode() & 1023) / 1023f * 6.283f; }
        b = Bnd(go);
        Log("PROP m" + p.moment + " " + p.name + " ← " + p.src + " c=" + V(b.center) + " size=" + V(b.size));
        return go;
    }

    // 红绸采样点落进同一时刻别的道具（灯笼、囍字…）包围盒里的，记 WARN
    static void SilkClash(Dictionary<string, GameObject> placed)
    {
        foreach (var (name, m, pts) in DscSilk.Samples)
        {
            foreach (var kv in placed)
            {
                var go = kv.Value; if (!go || go.name == name) continue;
                var tp = go.GetComponent<TourProp>(); if (!tp || tp.moment != m) continue;
                if (go.GetComponent<MeshFilter>() && go.name.Contains("红绸")) continue;
                if (go.GetComponentInChildren<ParticleSystem>(true) || DscSilk.Samples.Any(x => x.name == go.name)) continue;   // 纸屑、红绸之间（转角本来就搭在一起）不算
                var b = tp.hasBounds ? tp.bounds : Bnd(go); var fl = go.GetComponent<TourFloat>(); b.Expand(0.1f + (fl ? fl.amp * 2f : 0f));
                int c = 0; Vector3 q0 = Vector3.zero; foreach (var q in pts) if (b.Contains(q)) { if (c == 0) q0 = q; c++; }
                if (c > 0) Warn("红绸 " + name + " 碰到 " + go.name + " 点数=" + c + "/" + pts.Count + " 包围盒 c=" + b.center.ToString("F2") + " size=" + b.size.ToString("F2") + " 首点=" + q0.ToString("F2"));
            }
        }
    }

    static void Preview(int m)
    {
        var root = SceneManager.GetSceneByPath(AddScene).IsValid() ? SceneManager.GetSceneByPath(AddScene).GetRootGameObjects().FirstOrDefault(g => g.name == RootName) : null;
        if (!root) { EditorUtility.DisplayDialog("导览", "先打开 unitylatest（导览_1211 在里面）", "好"); return; }
        foreach (var tp in root.GetComponentsInChildren<TourProp>(true)) tp.gameObject.SetActive(tp.moment < 0 || tp.moment == m);
        EditorSceneManager.MarkSceneDirty(root.scene);
    }
    [MenuItem("DSC/导览/预览时刻/开场（默认，存场景前切回这个）")] static void P0() => Preview(0);
    [MenuItem("DSC/导览/预览时刻/②婚嫁")] static void P1() => Preview(1);
    [MenuItem("DSC/导览/预览时刻/时刻 2")] static void P2() => Preview(2);
    [MenuItem("DSC/导览/预览时刻/时刻 3")] static void P3() => Preview(3);
    [MenuItem("DSC/导览/预览时刻/时刻 4")] static void P4() => Preview(4);

    // 批处理：搭建 → 按 -dscshots= 文件里的机位截②婚嫁布置（截图时临时打开时刻 1，不再存场景）
    // 机位文件每行：名字|x|y|z|yaw|pitch|fov|时刻(可省，默认1)
    public static void BatchDecor()
    {
        var o = Arg("-dsctourout=") ?? DefaultOut;
        int bad = Build(o);
        var sl = new StringBuilder();
        try
        {
            var shots = Arg("-dscshots=");
            var ul = SceneManager.GetSceneByPath(AddScene);
            var root = ul.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
            if (bad == 0 && root && shots != null && File.Exists(shots))
            {
                var dir = root.GetComponent<TourDirector>();
                var want = new HashSet<string>(dir.hideNames);
                for (int s = 0; s < SceneManager.sceneCount; s++)
                    foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                        foreach (var t in g.GetComponentsInChildren<Transform>(true))
                            if (want.Contains(t.name) && !t.IsChildOf(root.transform)) foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.StartsWith("DscTour/")) r.enabled = false;
                // 平时（非导览）还开着的婚嫁类物体
                for (int s = 0; s < SceneManager.sceneCount; s++)
                    foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    {
                        if (g.name == RootName) continue;
                        foreach (var r in g.GetComponentsInChildren<Renderer>(false))
                        {
                            var path = r.transform.name; for (var pp = r.transform.parent; pp; pp = pp.parent) path = pp.name + "/" + path;
                            if (r.enabled && (path.Contains("红灯笼") || path.Contains("囍") || path.Contains("红绸") || path.Contains("婚") || path.Contains("喜") || path.Contains("S2_")))
                                sl.AppendLine("ALWAYS-ON " + SceneManager.GetSceneAt(s).name + " " + path + (want.Any(w => path.Contains(w)) ? "  (导览时藏)" : ""));
                        }
                    }
                // 探针：-dscprobe=<文件>，up|名|x|z|y0 向上射线列命中；box|名|x0|z0|x1|z1|y0|y1 列包围盒中心在框内的渲染器
                var pf = Arg("-dscprobe=");
                if (pf != null && File.Exists(pf))
                {
                    Physics.SyncTransforms();
                    foreach (var line in File.ReadAllLines(pf))
                    {
                        var f = line.Split('|'); if (f.Length < 4 || line.StartsWith("#")) continue;
                        float Q(int i) => float.Parse(f[i], CultureInfo.InvariantCulture);
                        if (f[0] == "up")
                        {
                            var o0 = new Vector3(Q(2), Q(4), Q(3));
                            var hs = Physics.RaycastAll(o0, Vector3.up, 20f).OrderBy(h => h.distance).Take(4);
                            sl.AppendLine("PROBE up " + f[1] + " " + string.Join("  ", hs.Select(h => (o0.y + h.distance).ToString("0.00") + ":" + h.collider.name)));
                        }
                        else if (f[0] == "hz")
                        {
                            var o1 = new Vector3(Q(2), Q(3), Q(4)); var d1 = new Vector3(Q(5), 0, Q(6)).normalized;
                            sl.AppendLine("PROBE hz " + f[1] + " " + (Physics.Raycast(o1, d1, out var hh, 15f) ? hh.point.ToString("F2") + ":" + hh.collider.name : "没打到"));
                        }
                        else if (f[0] == "box")
                        {
                            for (int s = 0; s < SceneManager.sceneCount; s++)
                                foreach (var g in SceneManager.GetSceneAt(s).GetRootGameObjects())
                                    foreach (var r in g.GetComponentsInChildren<Renderer>(false))
                                    {
                                        if (!r.enabled) continue; var c = r.bounds.center;
                                        if (c.x < Q(2) || c.x > Q(4) || c.z < Q(3) || c.z > Q(5) || c.y < Q(6) || c.y > Q(7)) continue;
                                        var path = r.transform.name; for (var pp = r.transform.parent; pp; pp = pp.parent) path = pp.name + "/" + path;
                                        sl.AppendLine("PROBE box " + f[1] + " " + SceneManager.GetSceneAt(s).name + " " + path + " " + r.GetType().Name + " c=" + c.ToString("F2") + " size=" + r.bounds.size.ToString("F2"));
                                    }
                        }
                    }
                }
                var camGo = new GameObject("decor_cam"); var cam = camGo.AddComponent<Camera>();
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.stereoTargetEye = StereoTargetEyeMask.None;
                int W = 1600, H = 900;
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
                var od = Path.Combine(o, "decor"); Directory.CreateDirectory(od);
                int curM = int.MinValue;
                foreach (var line in File.ReadAllLines(shots))
                {
                    var f = line.Split('|'); if (f.Length < 7 || line.StartsWith("#")) continue;
                    float P(int i) => float.Parse(f[i], CultureInfo.InvariantCulture);
                    int m = f.Length > 7 ? int.Parse(f[7]) : 1;
                    if (m != curM)
                    {
                        curM = m;
                        foreach (var tp in root.GetComponentsInChildren<TourProp>(true)) tp.gameObject.SetActive(tp.moment < 0 || tp.moment == m);
                        foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(false)) ps.Simulate(8f, true, true);
                    }
                    cam.fieldOfView = P(6);
                    cam.transform.position = new Vector3(P(1), P(2), P(3)); cam.transform.rotation = Quaternion.Euler(P(5), P(4), 0);
                    try
                    {
                        var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                        var old = RenderTexture.active; RenderTexture.active = rt;
                        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                        File.WriteAllBytes(Path.Combine(od, f[0] + ".png"), tex.EncodeToPNG());
                        Object.DestroyImmediate(tex); RenderTexture.active = old;
                        sl.AppendLine("shot " + f[0]);
                    }
                    catch (Exception e) { sl.AppendLine("WARN shot " + f[0] + " " + e.Message); }
                }
                rt.Release();
            }
            else sl.AppendLine("no shots bad=" + bad + " root=" + (root != null) + " shots=" + shots);
        }
        catch (Exception e) { sl.AppendLine("ERR " + e); }
        File.WriteAllText(Path.Combine(o, "decor_log.txt"), sl.ToString(), new UTF8Encoding(false));
        EditorApplication.Exit(bad > 0 ? 2 : 0);
    }

    // ———————————————————————— 带路动物 ————————————————————————
    static int FirstStationOf(int guide) { for (int k = 0; k < lay.legs.Length; k++) if (lay.legs[k].guide == guide) return k; return 0; }

    static TourGuide MakeEgret(GameObject root, TourStation[] S)
    {
        var path = Dir + "Models/" + lay.egret.model + ".glb";
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!model) { Warn("没有白鹭模型 " + path); return null; }
        var go = Child(root, "带路_白鹭");
        var st = S[FirstStationOf(1)];
        go.transform.position = st.guideSpot; go.transform.rotation = Quaternion.Euler(0, st.guideYaw, 0);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
        inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
        go.AddComponent<BirdRig>();
        var brain = go.AddComponent<BirdBrain>();
        brain.kind = BirdKind.Egret;
        brain.ApplyProfile(BirdProfile.Preset(BirdKind.Egret));
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 0.5f; src.maxDistance = 8f; src.dopplerLevel = 0f;
        brain.voice = src;
        var g = go.AddComponent<TourGuide>(); g.kind = TourGuide.Kind.Egret; g.vrSpeed = 1.0f; g.walkSpeed = 0.5f;
        Log("egret ok " + V(go.transform.position));
        return g;
    }

    static TourGuide MakeDog(GameObject root, TourStation[] S)
    {
        // 柴犬用 Blender 转的 fbx（glTFast 6.10 导多子网格蒙皮 gltf 会抛 job 安全错误），Legacy 动画
        var path = Dir + "Models/" + lay.dog.model + ".fbx";
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi && (mi.animationType != ModelImporterAnimationType.Legacy || !mi.importAnimation))
        { mi.animationType = ModelImporterAnimationType.Legacy; mi.importAnimation = true; mi.SaveAndReimport(); Log("dog importer → Legacy"); }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!model) { Warn("没有狗模型 " + path); return null; }
        var go = Child(root, "带路_狗");
        var st = S[FirstStationOf(2)];
        go.transform.position = st.guideSpot; go.transform.rotation = Quaternion.Euler(0, st.guideYaw, 0);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
        inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
        // 贴图：fbx 内嵌的不一定导得进来，显式配 URP Lit + 底色图（Models/<model>_base.png）
        var dtex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "Models/" + lay.dog.model + "_base.png");
        if (dtex)
        {
            var mp = Dir + "Materials/狗_" + lay.dog.model + ".mat"; var lit = Shader.Find("Universal Render Pipeline/Lit");
            var dm = AssetDatabase.LoadAssetAtPath<Material>(mp); if (!dm) { dm = new Material(lit); AssetDatabase.CreateAsset(dm, mp); }
            dm.shader = lit; dm.SetTexture("_BaseMap", dtex); dm.SetColor("_BaseColor", Color.white); dm.SetFloat("_Metallic", 0f); dm.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(dm);
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = dm; r.sharedMaterials = ms; }
            Log("dog mat " + mp);
        }
        else Warn("狗没有底色图 " + lay.dog.model + "_base.png，用 fbx 自带材质");
        // 朝向：头骨应在 +Z（TourGuide 按 transform.forward 走）
        var headT = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0 && t.name.IndexOf("Low", StringComparison.OrdinalIgnoreCase) < 0);
        if (headT)
        {
            var lp = go.transform.InverseTransformPoint(headT.position);
            float yaw = Mathf.Abs(lp.z) >= Mathf.Abs(lp.x) ? (lp.z >= 0 ? 0f : 180f) : (lp.x > 0 ? -90f : 90f);
            inst.transform.localRotation = Quaternion.Euler(0, yaw, 0) * inst.transform.localRotation;
            Log("dog head " + headT.name + " local=" + V(lp) + " yawfix=" + F(yaw));
        }
        else Warn("狗找不到 Head 骨，朝向没校正");
        var b = Bnd(go);
        float s = lay.dog.h / Mathf.Max(1e-3f, b.size.y);
        inst.transform.localScale = Vector3.one * s;
        b = Bnd(go);
        var g = go.AddComponent<TourGuide>(); g.kind = TourGuide.Kind.Dog; g.vrSpeed = 1.1f; g.walkSpeed = 0.6f; g.keep = 1.2f;
        g.yOffset = go.transform.position.y - b.min.y;   // 模型脚底对齐地面
        var anim = go.GetComponentInChildren<Animation>();
        if (!anim) Warn("狗没有 Legacy Animation 组件（glTFast 导入设置要选 Legacy）");
        else
        {
            var names = new List<string>(); foreach (AnimationState a in anim) names.Add(a.name);
            Log("dog clips: " + string.Join(", ", names));
            anim.playAutomatically = true;
        }
        Log("dog ok scale=" + F(s) + " size=" + V(b.size));
        return g;
    }

    // ———————————————————————— 材质 ————————————————————————
    // 形态键（如红伞 close_100=100）定好后烘成静态网格（存成资产，场景里才留得住）
    static void BakeBlend(GameObject go, JP p)
    {
        Directory.CreateDirectory(Dir + "Baked");
        int k = 0;
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var m = smr.sharedMesh; if (!m) continue;
            foreach (var kv in p.blend.Split(';'))
            {
                var f = kv.Split('='); if (f.Length != 2) continue;
                int idx = m.GetBlendShapeIndex(f[0].Trim());
                if (idx < 0) { Warn("道具 " + p.name + "：没有形态键 " + f[0]); continue; }
                smr.SetBlendShapeWeight(idx, float.Parse(f[1], CultureInfo.InvariantCulture) / 100f * m.GetBlendShapeFrameWeight(idx, m.GetBlendShapeFrameCount(idx) - 1));   // 值按 0–100；glTFast 的帧权重是 1
            }
            var baked = new Mesh(); smr.BakeMesh(baked); baked.RecalculateBounds();
            var path = Dir + "Baked/" + p.name.Replace("·", "_") + "_" + (k++) + ".asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(baked, path);
            var g = new GameObject(smr.name + "_baked");
            g.transform.SetParent(smr.transform.parent, false);
            g.transform.position = smr.transform.position; g.transform.rotation = smr.transform.rotation;
            g.transform.localScale = smr.transform.localScale;
            g.AddComponent<MeshFilter>().sharedMesh = baked;
            g.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
            Object.DestroyImmediate(smr);
            Log("  blend " + p.name + " smr 烘焙 size=" + V(baked.bounds.size));
        }
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || m.blendShapeCount == 0) continue;
            var v = m.vertices; var dv = new Vector3[v.Length]; var dn = new Vector3[v.Length]; var dt = new Vector3[v.Length];
            foreach (var kv in p.blend.Split(';'))
            {
                var f = kv.Split('='); if (f.Length != 2) continue;
                int idx = m.GetBlendShapeIndex(f[0].Trim());
                if (idx < 0) { Warn("道具 " + p.name + "：没有形态键 " + f[0]); continue; }
                int fr = m.GetBlendShapeFrameCount(idx) - 1; float w = float.Parse(f[1], CultureInfo.InvariantCulture) / 100f;
                m.GetBlendShapeFrameVertices(idx, fr, dv, dn, dt);
                for (int i = 0; i < v.Length; i++) v[i] += dv[i] * w;
            }
            var baked = Object.Instantiate(m); baked.ClearBlendShapes(); baked.vertices = v; baked.RecalculateNormals(); baked.RecalculateBounds();
            var path = Dir + "Baked/" + p.name.Replace("·", "_") + "_" + (k++) + ".asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(baked, path);
            mf.sharedMesh = baked;
            Log("  blend " + p.name + " mf 烘焙 size=" + V(baked.bounds.size));
        }
    }

    static GameObject MakePetals(JP p, GameObject parent)
    {
        var go = new GameObject("tmp");
        go.transform.SetParent(parent.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.prewarm = true; main.playOnAwake = true;
        main.duration = 10f; main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 12f);
        main.startSpeed = 0f; main.gravityModifier = 0.025f; main.maxParticles = 900;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.15f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.05f, 0.06f), new Color(1f, 0.72f, 0.2f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = p.rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(Mathf.Max(1f, p.len), 0.1f, Mathf.Max(1f, p.h));
        var no = ps.noise; no.enabled = true; no.strength = 0.35f; no.frequency = 0.25f; no.scrollSpeed = 0.2f;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        col.color = gr;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        r.maxParticleSize = 0.2f;
        var path = Dir + "Materials/纸屑.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shd = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!m) { m = new Material(shd); AssetDatabase.CreateAsset(m, path); }
        m.shader = shd;
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "Textures/纸屑.png");
        if (tex) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_Cull", 0f); m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        r.sharedMaterial = m;
        ps.Play();
        return go;
    }

    static Material QuadMat(string n, Texture2D tex)
    {
        var path = Dir + "Materials/贴纸_" + n + ".mat";
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", 0f);
        m.renderQueue = 2450;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Mat(string n, int shape, int ztest, int pulse, Color c, int queue)
    {
        var path = Dir + "Materials/" + n + ".mat";
        var sh = Shader.Find("DscTour/Overlay");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetFloat("_Shape", shape); m.SetFloat("_ZTest", ztest); m.SetFloat("_Pulse", pulse); m.SetFloat("_Fade", 1f); m.color = c;
        m.renderQueue = queue;
        EditorUtility.SetDirty(m);
        return m;
    }
}
