// 宗祠六间屋子：开窗（切建筑网格）+ 摆家具 + 截图。输入 C:/dsc_work/fit1213/fit_layout.json
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static partial class DscFit
{
    const string Root = "Assets/DscFit1213/";
    [Serializable] public class JItem { public string room, id, name, src, on, recolor, recolorMat, tweak; public float x, z, yaw, h, scale = 1f, palH, dy = -1f, nw, nd; }
    [Serializable] public class JWin { public string room, id, wall, panel; public float along, width, sill, head, face; }
    [Serializable] public class JRoom { public string no, name; public float x0, z0, x1, z1, yRef; public float[] eyes; }   // eyes: 眼x,眼z,看x,看z 四个一组
    [Serializable] public class JDoor { public string room, id, wall, style, leafColor, frameColor, mode; public float along, width, height, threshold, open, face; public int leaves; public bool hood, tanglong; }
    [Serializable] public class JLight { public string room, id, at, color; public float x, z, y, intensity, range; }
    [Serializable] public class JLay { public JRoom[] rooms; public JItem[] items; public JWin[] windows; public JDoor[] doors; public JLight[] lights; }

    static readonly List<Collider> tempCols = new List<Collider>();
    const int FurLayer = 31;

    public static void BatchBuild()
    {
        string o = Arg("-dscfitout=") ?? "C:/dsc_work/fit1213/out_Build"; int code = 0;
        Directory.CreateDirectory(o);
        try { code = BuildAll(o, Arg("-dscfitlayout=") ?? "C:/dsc_work/fit1213/fit_layout.json"); }
        catch (Exception e) { Log("ERR " + e); code = 1; }
        Finish(o, "build_log.txt", code);
    }

    static int BuildAll(string o, string layoutPath)
    {
        var lay = JsonUtility.FromJson<JLay>(File.ReadAllText(layoutPath, Encoding.UTF8));
        lay.doors = lay.doors ?? new JDoor[0]; lay.lights = lay.lights ?? new JLight[0];
        Log("layout rooms=" + lay.rooms.Length + " items=" + lay.items.Length + " windows=" + lay.windows.Length);
        // 0) 旧产物清掉，从空场景另存
        if (AssetDatabase.IsValidFolder(Root + "Meshes")) AssetDatabase.DeleteAsset(Root + "Meshes");
        AssetDatabase.CreateFolder("Assets/DscFit1213", "Meshes");
        if (!AssetDatabase.IsValidFolder(Root + "Materials")) AssetDatabase.CreateFolder("Assets/DscFit1213", "Materials");
        var empty = EditorSceneManager.OpenScene(EmptyScene, OpenSceneMode.Single);
        if (!EditorSceneManager.SaveScene(empty, FitScene, true)) throw new Exception("另存摆放场景失败");
        AssetDatabase.Refresh();
        var sc = EditorSceneManager.OpenScene(FitScene, OpenSceneMode.Single);
        tempCols.Clear();
        var troot = GameObject.Find("Temple");
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var n = mf.name; if (!(n.StartsWith("bt_") || n.StartsWith("bv_"))) continue;
            var m = mf.sharedMesh; if (!m || !mf.gameObject.activeInHierarchy || mf.GetComponent<Collider>()) continue;
            bool tri = true; for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) tri = false;
            if (tri) { var c = mf.gameObject.AddComponent<MeshCollider>(); c.sharedMesh = m; tempCols.Add(c); }
        }
        Physics.SyncTransforms();
        Log("temp colliders " + tempCols.Count + "  lightmaps=" + LightmapSettings.lightmaps.Length);

        var rooms = lay.rooms.ToDictionary(r => r.no);
        var root = new GameObject("宗祠摆放_1213");
        var rg = new Dictionary<string, GameObject>();
        foreach (var r in lay.rooms) { var g = new GameObject(r.no + "_" + r.name); g.transform.SetParent(root.transform, false); rg[r.no] = g; }

        // 1) 开窗
        int wins = 0;
        var boxes = new List<(Bounds b, JWin w)>();
        foreach (var w in lay.windows)
        {
            var r = rooms[w.room];
            var bx = WindowBox(w, r, out var n, out float thick, out float floorY);
            if (bx.size == Vector3.zero) continue;
            boxes.Add((bx, w));
            Log("WIN " + w.id + " wall=" + w.wall + " box c=" + V3(bx.center) + " size=" + V3(bx.size) + " thick=" + F(thick) + " floor=" + F(floorY));
        }
        // 门：同一套测墙，洞口从地面上 2 cm 到门高（地面不切）
        var dboxes = new List<(Bounds b, JDoor d, Vector3 n, float floorY)>();
        var cutBoxes = new List<Bounds>();
        foreach (var d in lay.doors)
        {
            var r = rooms[d.room];
            string mode = string.IsNullOrEmpty(d.mode) ? "cut" : d.mode;
            Bounds bx; Vector3 n; float thick, floorY;
            if (mode == "surface")
            {
                // 不开洞：门贴在墙内皮上（深 0.12）
                n = WallN(d.wall); bool ew0 = d.wall == "E" || d.wall == "W";
                floorY = FloorAt((ew0 ? d.face : d.along) - n.x * 1.6f, (ew0 ? d.along : d.face) - n.z * 1.6f, r.yRef);
                var cc = new Vector3(ew0 ? d.face : d.along, floorY + d.height / 2f, ew0 ? d.along : d.face) - n * 0.06f;
                bx = new Bounds(cc, ew0 ? new Vector3(0.12f, d.height, d.width) : new Vector3(d.width, d.height, 0.12f)); thick = 0.12f;
            }
            else if (mode == "existing")
            {
                // 已有门洞：在洞口旁边的实墙上量墙厚，再实测洞口宽高
                n = WallN(d.wall); bool ew0 = d.wall == "E" || d.wall == "W"; var alv = ew0 ? Vector3.forward : Vector3.right;
                bx = new Bounds(); thick = 0; floorY = r.yRef;
                foreach (float off in new[] { d.width / 2f + 0.35f, -(d.width / 2f + 0.35f), d.width / 2f + 0.7f, -(d.width / 2f + 0.7f) })
                {
                    var pw0 = new JWin { room = d.room, id = d.id, wall = d.wall, along = d.along + off, width = 0.2f, sill = 0.02f, head = 2.0f, face = d.face };
                    var b0 = WindowBox(pw0, r, out n, out thick, out floorY);
                    if (b0.size == Vector3.zero) continue;
                    var c0 = b0.center - alv * off;
                    // 实测：洞口中线墙厚中点往两侧、往上打
                    Physics.queriesHitBackfaces = true;
                    var mid = new Vector3(c0.x, floorY + 1.0f, c0.z);
                    float wl = Physics.Raycast(mid, -alv, out var hl, 3f, ~(1 << FurLayer)) ? hl.distance : d.width / 2f;
                    float wr = Physics.Raycast(mid, alv, out var hr, 3f, ~(1 << FurLayer)) ? hr.distance : d.width / 2f;
                    float hh = Physics.Raycast(mid, Vector3.up, out var hu, 6f, ~(1 << FurLayer)) ? hu.point.y - floorY : d.height;
                    Physics.queriesHitBackfaces = false;
                    float mw = Mathf.Clamp(wl + wr, 0.5f, d.width + 1.0f), mh = Mathf.Clamp(hh, 1.6f, 4.5f);
                    c0 += alv * ((wr - wl) / 2f);
                    Log($"  EXIST {d.id} 实测洞口 宽 {mw:F2}（给定 {d.width:F2}）高 {mh:F2}（给定 {d.height:F2}）墙厚 {thick:F2}");
                    d.width = mw; d.height = mh;
                    var depth = (ew0 ? b0.size.x : b0.size.z);
                    bx = new Bounds(new Vector3(c0.x, floorY + mh / 2f, c0.z), ew0 ? new Vector3(depth, mh, mw) : new Vector3(mw, mh, depth));
                    break;
                }
                if (bx.size == Vector3.zero) { Log("WARN 门 " + d.id + " 旁边量不到墙"); continue; }
            }
            else
            {
                var pw = new JWin { room = d.room, id = d.id, wall = d.wall, along = d.along, width = d.width, sill = 0.02f, head = d.height, face = d.face };
                bx = WindowBox(pw, r, out n, out thick, out floorY);
                if (bx.size == Vector3.zero) continue;
                cutBoxes.Add(bx);
            }
            dboxes.Add((bx, d, n, floorY));
            Log("DOORBOX " + d.id + " wall=" + d.wall + " box c=" + V3(bx.center) + " size=" + V3(bx.size) + " thick=" + F(thick) + " floor=" + F(floorY));
        }
        CutMeshes(troot, boxes.Select(b => b.b).Concat(cutBoxes).ToList());
        Physics.SyncTransforms();
        var frameMat = Mat("窗框木", new Color(0.30f, 0.12f, 0.07f), 0.35f);
        foreach (var (b, w) in boxes) { MakeWindow(b, w, rg[w.room], frameMat); wins++; }
        int ndoor = 0;
        foreach (var (b, d, n, fy) in dboxes) { MakeDoor(b, d, rooms[d.room], rg[d.room], fy, n); ndoor++; }

        // 2) 家具
        var placed = new Dictionary<string, GameObject>();
        foreach (var it in lay.items)
        {
            var go = Place(it, rooms[it.room], rg[it.room], placed);
            if (go) placed[it.id] = go;
        }

        // 2b) 灯（实时点光源，不投影）
        int nl = 0;
        foreach (var L in lay.lights)
        {
            var r = rooms[L.room];
            Vector3 pos;
            if (!string.IsNullOrEmpty(L.at) && placed.TryGetValue(L.at, out var host)) { var hb = Bnd(host); pos = hb.center; }
            else pos = new Vector3(L.x, FloorAt(L.x, L.z, r.yRef) + L.y, L.z);
            var lg = new GameObject("灯_" + L.id); lg.transform.SetParent(rg[L.room].transform, false); lg.transform.position = pos;
            var lt = lg.AddComponent<Light>(); lt.type = LightType.Point; lt.shadows = LightShadows.None;
            lt.color = ColorUtility.TryParseHtmlString(L.color, out var lc) ? lc : new Color(1f, 0.85f, 0.66f);
            lt.intensity = L.intensity > 0 ? L.intensity : 1f; lt.range = L.range > 0 ? L.range : 5f;
            Log("LIGHT " + L.room + " " + L.id + " p=" + V3(pos) + " I=" + F(lt.intensity) + " R=" + F(lt.range) + (string.IsNullOrEmpty(L.at) ? "" : " at=" + L.at));
            nl++;
        }

        // 2c) 致远舰甲板（WD04）：登船后只看得见海景
        if (Arg("-dscfitsea=") != "0" && rooms.ContainsKey("WD04")) SeaDeck(rooms["WD04"], root, placed, lay.doors.Where(d => d.room == "WD04").ToArray());

        // 2c2) 12-15 大天井婚嫁（TJ）：程序红绸/贴片/纸屑/浮动，见 DscFitTJ.cs（读 C:/dsc_work/tj1215/tj_fx.json）
        if (rooms.ContainsKey("TJ")) { try { TJApply(placed, rg); } catch (Exception e) { Log("ERROR 天井婚礼 " + e); } }
        // 2d) 12-15：把互动机制绑到场景原有的件上（要在清临时碰撞体之前：木牌找空位要用）
        if (Arg("-dscfitbind=") != "0") { try { DscInteractBind.Apply(placed, rg, Log); } catch (Exception e) { Log("ERROR 互动绑定 " + e); } }

        // 3) 清理临时碰撞体（只清网格碰撞体；互动件自己的盒子/触发框留着），存场景
        foreach (var c in tempCols) if (c) Object.DestroyImmediate(c);
        foreach (var g in placed.Values) foreach (var c in g.GetComponentsInChildren<MeshCollider>(true)) Object.DestroyImmediate(c);
        foreach (var g in placed.Values) foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
        EditorSceneManager.MarkSceneDirty(sc);
        if (!EditorSceneManager.SaveScene(sc)) throw new Exception("存摆放场景失败");
        Log("SAVED " + FitScene + " windows=" + wins + " doors=" + ndoor + " lights=" + nl + " items=" + placed.Count + "/" + lay.items.Length);

        // 4) 截图（重新加临时碰撞体不需要）
        if (Arg("-dscfitshots=") != "0")
            foreach (var r in lay.rooms.Where(x => Arg("-dscfitonly=") == null || Arg("-dscfitonly=") == x.no)) FitShots(r, o, lay.windows.Where(w => w.room == r.no).ToArray(), lay.lights.Any(l => l.room == r.no), lay.doors.Where(dd => dd.room == r.no).ToArray());
        // 5) 互动逐项走一遍并截图（场景已存，测试改动不再存）
        if (Arg("-dscfitbind=") != "0") { try { DscInteractBind.TestAndShoot(o, Log); } catch (Exception e) { Log("ERROR 互动测试 " + e); } }
        return 0;
    }

    static string V3(Vector3 v) => "(" + F(v.x) + "," + F(v.y) + "," + F(v.z) + ")";

    // 12-16 用户意见：按实例改子件（不改预制体/原模型）。tweak = "hide:子件名; scale:子件名=倍数; mat:子件名=贴图名; thick:子件名=厚度米"
    //   hide  关掉子件的渲染器和碰撞体（水榭圆桌删蓝色茶席）
    //   scale 子件放大，底面中心不动（餐厅紫砂壶）
    //   mat   换成 Textures/fb1216/<贴图名>.png + <贴图名>_n.png 的哑光布料材质（餐厅茶席换布纹）
    //   thick 平铺的布片加厚（上表面不动，往下长）
    static void Tweak(GameObject go, JItem it)
    {
        foreach (var part in it.tweak.Split(';'))
        {
            var p = part.Trim(); if (p.Length == 0) continue;
            int c = p.IndexOf(':'); if (c < 0) continue;
            string op = p.Substring(0, c).Trim(), arg = p.Substring(c + 1).Trim(), val = "";
            int e = arg.IndexOf('='); if (e >= 0) { val = arg.Substring(e + 1).Trim(); arg = arg.Substring(0, e).Trim(); }
            var ts = go.GetComponentsInChildren<Transform>(true).Where(t => t.name == arg).ToList();
            if (ts.Count == 0) { Log("WARN TWEAK " + it.id + " 找不到子件 " + arg); continue; }
            foreach (var t in ts)
            {
                if (op == "hide")
                {
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                    foreach (var cl in t.GetComponentsInChildren<Collider>(true)) cl.enabled = false;
                }
                else if (op == "scale")
                {
                    float f = float.Parse(val, CultureInfo.InvariantCulture);
                    var b0 = Bnd(t.gameObject); t.localScale *= f; var b1 = Bnd(t.gameObject);
                    t.position += new Vector3(b0.center.x - b1.center.x, b0.min.y - b1.min.y, b0.center.z - b1.center.z);
                }
                else if (op == "mat")
                {
                    var mp = Root + "Materials/fb1216_" + val + ".mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    if (!m)
                    {
                        var tp = Root + "Textures/fb1216/" + val + ".png"; var np = Root + "Textures/fb1216/" + val + "_n.png";
                        AssetDatabase.ImportAsset(tp); AssetDatabase.ImportAsset(np);
                        var ni = AssetImporter.GetAtPath(np) as TextureImporter;
                        if (ni && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
                        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp)); m.SetColor("_BaseColor", Color.white);
                        var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(np);
                        if (nt) { m.SetTexture("_BumpMap", nt); m.SetFloat("_BumpScale", 0.8f); m.EnableKeyword("_NORMALMAP"); }
                        m.SetFloat("_Smoothness", 0.02f); m.SetFloat("_Metallic", 0f); m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        AssetDatabase.CreateAsset(m, mp);
                    }
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = m; r.sharedMaterials = ms; }
                }
                else if (op == "thick")
                {
                    float th = float.Parse(val, CultureInfo.InvariantCulture);
                    foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!mf.sharedMesh) continue;
                        var mp = Root + "Meshes/fb1216_" + it.id + "_" + mf.name + "_厚.asset";
                        if (!AssetDatabase.IsValidFolder(Root + "Meshes")) AssetDatabase.CreateFolder("Assets/DscFit1213", "Meshes");
                        var sy = Mathf.Max(1e-4f, Mathf.Abs(mf.transform.lossyScale.y));
                        var nm = Solidify(mf.sharedMesh, th / sy);
                        AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(nm, mp);
                        mf.sharedMesh = nm;
                        var mc = mf.GetComponent<MeshCollider>(); if (mc) mc.sharedMesh = nm;
                    }
                }
                else Log("WARN TWEAK " + it.id + " 不认识 " + op);
            }
            Log("TWEAK " + it.id + " " + op + " " + arg + (val.Length > 0 ? "=" + val : "") + " n=" + ts.Count);
        }
    }

    // 平铺布片加厚：底面 = 顶面沿 -法线挪 th，开放边补一圈侧面
    static Mesh Solidify(Mesh src, float th)
    {
        var v = src.vertices; var n = src.normals; var uv = src.uv; var tri = src.triangles; int N = v.Length;
        if (n == null || n.Length != N) { src.RecalculateNormals(); n = src.normals; }
        var V = new List<Vector3>(v); var U = new List<Vector2>(uv.Length == N ? uv : new Vector2[N]); var T = new List<int>(tri);
        for (int i = 0; i < N; i++) { V.Add(v[i] - n[i] * th); U.Add(uv.Length == N ? uv[i] : Vector2.zero); }
        for (int i = 0; i < tri.Length; i += 3) { T.Add(tri[i] + N); T.Add(tri[i + 2] + N); T.Add(tri[i + 1] + N); }
        var cnt = new Dictionary<long, int>(); var dir = new Dictionary<long, (int, int)>();
        for (int i = 0; i < tri.Length; i += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = tri[i + k], b = tri[i + (k + 1) % 3]; long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                cnt[key] = cnt.TryGetValue(key, out var q) ? q + 1 : 1; dir[key] = (a, b);
            }
        foreach (var kv in cnt)
        {
            if (kv.Value != 1) continue; var (a, b) = dir[kv.Key];
            T.Add(a); T.Add(b + N); T.Add(b); T.Add(a); T.Add(a + N); T.Add(b + N);
        }
        var m = new Mesh { name = src.name + "_厚" }; if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(V); m.SetUVs(0, U); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
        return m;
    }

    // 换色：把名字含 recolorMat 的材质复制一份，底色乘上 recolor（贴图保留，丝绸稍亮）
    static void Recolor(GameObject go, JItem it)
    {
        ColorUtility.TryParseHtmlString(it.recolor, out var col); int n = 0;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                if (!ms[i] || (!string.IsNullOrEmpty(it.recolorMat) && !ms[i].name.Contains(it.recolorMat))) continue;
                var path = Root + "Materials/换色_" + ms[i].name + "_" + it.recolor.TrimStart('#') + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { m = new Material(ms[i]); AssetDatabase.CreateAsset(m, path); }
                m.CopyPropertiesFromMaterial(ms[i]);
                foreach (var pc in new[] { "_BaseColor", "baseColorFactor", "_Color" }) if (m.HasProperty(pc)) m.SetColor(pc, col);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.55f);
                if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", 0.45f);
                Log("  recolor shader=" + m.shader.name);
                EditorUtility.SetDirty(m); ms[i] = m; n++;
            }
            r.sharedMaterials = ms;
        }
        Log("RECOLOR " + it.id + " " + it.recolorMat + " -> " + it.recolor + " n=" + n);
    }

    static Material Mat(string n, Color c, float smooth)
    {
        var path = Root + "Materials/" + n + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Prim(PrimitiveType t, Transform p, string n, Vector3 pos, Vector3 sc, Material m)
    {
        var g = GameObject.CreatePrimitive(t); Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = n; g.transform.SetParent(p, false); g.transform.localPosition = pos; g.transform.localScale = sc;
        g.GetComponent<MeshRenderer>().sharedMaterial = m; return g;
    }

    static Material TexMat(string n, Texture2D tex, bool cutout)
    {
        var path = Root + "Materials/" + n + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.1f);
        if (cutout)
        {
            if (tex) { var ip = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) as TextureImporter;
                if (ip && !ip.alphaIsTransparency) { ip.alphaIsTransparency = true; ip.SaveAndReimport(); } }
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450;
        }
        EditorUtility.SetDirty(m); return m;
    }

    static Vector3 WallN(string wall) => wall == "E" ? Vector3.right : wall == "W" ? Vector3.left : wall == "N" ? Vector3.forward : Vector3.back;

    static float FloorAt(float x, float z, float yRef)
    {
        Physics.queriesHitBackfaces = false;
        if (Physics.Raycast(new Vector3(x, yRef + 1.2f, z), Vector3.down, out var h, 3f, ~(1 << FurLayer))) return h.point.y;
        return yRef;
    }

    // 窗洞盒子：墙内皮往外量墙厚
    static Bounds WindowBox(JWin w, JRoom r, out Vector3 n, out float thick, out float floorY)
    {
        n = WallN(w.wall);
        bool ew = w.wall == "E" || w.wall == "W";
        float px = ew ? w.face : w.along, pz = ew ? w.along : w.face;
        floorY = FloorAt(px - n.x * 0.6f, pz - n.z * 0.6f, r.yRef);
        float ymid = floorY + (w.sill + w.head) / 2f;
        Physics.queriesHitBackfaces = true;
        var o = new Vector3(px, ymid, pz) - n * 0.5f;
        // 第一个面（不论朝向）= 墙内皮；之后相邻 < 0.7 m 的面连成一道墙，总厚 ≤ 0.9 m
        float enter = -1, exit = -1, t = 0; int g = 0;
        while (t < 2.5f && g++ < 30)
        {
            if (!Physics.Raycast(o + n * t, n, out var h, 2.5f - t, ~(1 << FurLayer))) break;
            float th = t + h.distance;
            if (enter < 0) { enter = th; exit = th; }
            else if (th - exit < 0.7f && th - enter <= 0.9f) exit = th;
            else break;
            t = th + 0.002f;
        }
        Physics.queriesHitBackfaces = false;
        if (enter < 0 || enter > 1.2f) { Log("WARN 窗 " + w.id + " 没打到墙"); thick = 0; return new Bounds(); }
        if (exit - enter < 0.06f) { Log("  窗 " + w.id + " 单层墙面，按 0.12 m 厚开洞"); float m0 = (enter + exit) / 2f; enter = m0 - 0.06f; exit = m0 + 0.06f; }
        thick = exit - enter;
        float a0 = enter - 0.5f - 0.03f, a1 = exit - 0.5f + 0.03f;   // 相对墙内皮（face）沿法线的距离
        var c0 = new Vector3(px, 0, pz) + n * ((a0 + a1) / 2f);
        var size = ew ? new Vector3(a1 - a0, w.head - w.sill, w.width) : new Vector3(w.width, w.head - w.sill, a1 - a0);
        // 记下墙内皮实测位置（日志核对用）
        Log("  wall " + w.id + " inner@" + F(enter - 0.5f) + " outer@" + F(exit - 0.5f) + " (相对给定墙内皮)");
        return new Bounds(new Vector3(c0.x, floorY + (w.sill + w.head) / 2f, c0.z), size);
    }

    // ---------- 网格减去盒子 ----------
    struct Vx { public Vector3 p, w, n; public Vector4 t; public Vector4[] uv; public Color c; }
    static Vx Lerp(Vx a, Vx b, float t)
    {
        var r = new Vx { p = Vector3.Lerp(a.p, b.p, t), w = Vector3.Lerp(a.w, b.w, t), n = Vector3.Lerp(a.n, b.n, t).normalized, t = Vector4.Lerp(a.t, b.t, t), c = Color.Lerp(a.c, b.c, t) };
        if (a.uv != null) { r.uv = new Vector4[a.uv.Length]; for (int i = 0; i < a.uv.Length; i++) r.uv[i] = Vector4.Lerp(a.uv[i], b.uv[i], t); }
        return r;
    }
    // 凸多边形按 s*(w[ax]-v)>=0 分成里外两块
    static void Split(List<Vx> poly, int ax, float v, float s, List<Vx> inside, List<Vx> outside)
    {
        int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % n];
            float da = s * (a.w[ax] - v), db = s * (b.w[ax] - v);
            if (da >= 0) inside.Add(a); else outside.Add(a);
            if ((da >= 0) != (db >= 0)) { var m = Lerp(a, b, da / (da - db)); inside.Add(m); outside.Add(m); }
        }
    }
    static List<List<Vx>> Subtract(List<Vx> poly, Bounds b)
    {
        var keep = new List<List<Vx>>(); var cur = poly;
        var planes = new (int ax, float v, float s)[] { (0, b.min.x, 1), (0, b.max.x, -1), (1, b.min.y, 1), (1, b.max.y, -1), (2, b.min.z, 1), (2, b.max.z, -1) };
        foreach (var (ax, v, s) in planes)
        {
            var ins = new List<Vx>(); var outs = new List<Vx>();
            Split(cur, ax, v, s, ins, outs);
            if (outs.Count >= 3) keep.Add(outs);
            cur = ins; if (cur.Count < 3) return keep;
        }
        return keep;   // cur 在盒子里，丢掉
    }

    static void CutMeshes(GameObject troot, List<Bounds> boxes)
    {
        if (boxes.Count == 0) return;
        int nm = 0, ntri = 0;
        foreach (var mf in troot.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>(); var m = mf.sharedMesh; if (!mr || !m) continue;
            var hit = boxes.Where(b => b.Intersects(mr.bounds)).ToList(); if (hit.Count == 0) continue;
            var tr = mf.transform;
            var P = new List<Vector3>(); m.GetVertices(P);
            var N = new List<Vector3>(); m.GetNormals(N); bool hasN = N.Count == P.Count;
            var T = new List<Vector4>(); m.GetTangents(T); bool hasT = T.Count == P.Count;
            var C = new List<Color>(); m.GetColors(C); bool hasC = C.Count == P.Count;
            var uvCh = new List<int>(); for (int ch = 0; ch < 8; ch++) if (m.HasVertexAttribute((VertexAttribute)((int)VertexAttribute.TexCoord0 + ch))) uvCh.Add(ch);
            var UV = uvCh.Select(ch => { var l = new List<Vector4>(); m.GetUVs(ch, l); return l; }).ToList();
            var W = P.Select(p => tr.TransformPoint(p)).ToList();
            Vx Get(int i) { var v = new Vx { p = P[i], w = W[i], n = hasN ? N[i] : Vector3.up, t = hasT ? T[i] : Vector4.zero, c = hasC ? C[i] : Color.white, uv = new Vector4[UV.Count] }; for (int k = 0; k < UV.Count; k++) v.uv[k] = UV[k][i]; return v; }
            var outV = new List<Vx>(); for (int i = 0; i < P.Count; i++) outV.Add(Get(i));
            var subs = new List<(MeshTopology top, List<int> idx)>(); bool changed = false; int cutHere = 0;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var top = m.GetTopology(s); var idx = new List<int>(); m.GetIndices(idx, s); var res = new List<int>();
                if (top == MeshTopology.Triangles)
                {
                    for (int i = 0; i + 2 < idx.Count; i += 3)
                    {
                        int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                        var tb = new Bounds(W[a], Vector3.zero); tb.Encapsulate(W[b]); tb.Encapsulate(W[c]);
                        var hb = hit.Where(x => x.Intersects(tb)).ToList();
                        if (hb.Count == 0) { res.Add(a); res.Add(b); res.Add(c); continue; }
                        var polys = new List<List<Vx>> { new List<Vx> { outV[a], outV[b], outV[c] } };
                        foreach (var bx in hb) { var np = new List<List<Vx>>(); foreach (var p in polys) np.AddRange(Subtract(p, bx)); polys = np; }
                        if (polys.Count == 1 && polys[0].Count == 3 && Same(polys[0], outV[a], outV[b], outV[c])) { res.Add(a); res.Add(b); res.Add(c); continue; }
                        changed = true; cutHere++;
                        foreach (var p in polys)
                        {
                            int b0 = outV.Count; outV.AddRange(p);
                            for (int k = 1; k + 1 < p.Count; k++) { res.Add(b0); res.Add(b0 + k); res.Add(b0 + k + 1); }
                        }
                    }
                }
                else if (top == MeshTopology.Lines)
                {
                    for (int i = 0; i + 1 < idx.Count; i += 2)
                    {
                        int a = idx[i], b = idx[i + 1];
                        var segs = new List<(Vx, Vx)> { (outV[a], outV[b]) };
                        foreach (var bx in hit)
                        {
                            var ns = new List<(Vx, Vx)>();
                            foreach (var (sa, sb) in segs)
                            {
                                var d = sb.w - sa.w; float t0 = 0, t1 = 1; bool hitB = true;
                                for (int ax = 0; ax < 3 && hitB; ax++)
                                {
                                    if (Mathf.Abs(d[ax]) < 1e-7f) { if (sa.w[ax] < bx.min[ax] || sa.w[ax] > bx.max[ax]) hitB = false; continue; }
                                    float u0 = (bx.min[ax] - sa.w[ax]) / d[ax], u1 = (bx.max[ax] - sa.w[ax]) / d[ax]; if (u0 > u1) { var tt = u0; u0 = u1; u1 = tt; }
                                    t0 = Mathf.Max(t0, u0); t1 = Mathf.Min(t1, u1); if (t0 > t1) hitB = false;
                                }
                                if (!hitB) { ns.Add((sa, sb)); continue; }
                                changed = true; cutHere++;
                                if (t0 > 1e-4f) ns.Add((sa, Lerp(sa, sb, t0)));
                                if (t1 < 1 - 1e-4f) ns.Add((Lerp(sa, sb, t1), sb));
                            }
                            segs = ns;
                        }
                        foreach (var (sa, sb) in segs) { int b0 = outV.Count; outV.Add(sa); outV.Add(sb); res.Add(b0); res.Add(b0 + 1); }
                    }
                }
                else res.AddRange(idx);
                subs.Add((top, res));
            }
            if (!changed) continue;
            var nmsh = new Mesh { name = m.name + "_开窗" };
            nmsh.indexFormat = outV.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            nmsh.SetVertices(outV.Select(v => v.p).ToList());
            if (hasN) nmsh.SetNormals(outV.Select(v => v.n).ToList());
            if (hasT) nmsh.SetTangents(outV.Select(v => v.t).ToList());
            if (hasC) nmsh.SetColors(outV.Select(v => v.c).ToList());
            for (int k = 0; k < uvCh.Count; k++) nmsh.SetUVs(uvCh[k], outV.Select(v => v.uv[k]).ToList());
            nmsh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) nmsh.SetIndices(subs[s].idx, subs[s].top, s, false);
            nmsh.RecalculateBounds();
            AssetDatabase.CreateAsset(nmsh, Root + "Meshes/" + mf.name + "_" + Math.Abs(mf.GetInstanceID()) + ".asset");
            mf.sharedMesh = nmsh;
            foreach (var mc in mf.GetComponents<MeshCollider>()) mc.sharedMesh = nmsh;
            nm++; ntri += cutHere;
            Log("  CUT " + mf.name + " cut=" + cutHere + " verts " + P.Count + "→" + outV.Count);
        }
        AssetDatabase.SaveAssets();
        Log("CUT meshes=" + nm + " pieces=" + ntri);
    }
    static bool Same(List<Vx> p, Vx a, Vx b, Vx c) => (p[0].w - a.w).sqrMagnitude < 1e-12f && (p[1].w - b.w).sqrMagnitude < 1e-12f && (p[2].w - c.w).sqrMagnitude < 1e-12f;

    // ---------- 窗框 + 窗芯 ----------
    static void MakeWindow(Bounds b, JWin w, GameObject parent, Material frameMat)
    {
        var g = new GameObject(w.id + "_窗"); g.transform.SetParent(parent.transform, false);
        bool ew = w.wall == "E" || w.wall == "W";
        float W = ew ? b.size.z : b.size.x, H = b.size.y, D = (ew ? b.size.x : b.size.z) - 0.04f, fw = 0.08f;
        Vector3 along = ew ? Vector3.forward : Vector3.right;
        Vector3 thru = ew ? Vector3.right : Vector3.forward;
        void Bar(string n, Vector3 c, float a, float h)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = n; q.transform.SetParent(g.transform, false); q.transform.position = c;
            q.transform.localScale = along * a + Vector3.up * h + thru * D;
            q.GetComponent<MeshRenderer>().sharedMaterial = frameMat;
        }
        var c0 = b.center;
        Bar("框上", c0 + Vector3.up * (H / 2 - fw / 2), W, fw);
        Bar("框下", c0 - Vector3.up * (H / 2 - fw / 2), W, fw);
        Bar("框左", c0 - along * (W / 2 - fw / 2), fw, H - 2 * fw);
        Bar("框右", c0 + along * (W / 2 - fw / 2), fw, H - 2 * fw);
        // 窗芯
        var model = LoadModel(w.panel, out string path);
        if (!model) { Log("WARN 窗芯没有模型 " + w.panel + " " + path); return; }
        var holder = new GameObject("窗芯_" + w.panel); holder.transform.SetParent(g.transform, false);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, holder.transform);
        var bb = Bnd(holder);
        if (bb.size.x < bb.size.z) { inst.transform.rotation = Quaternion.Euler(0, 90, 0) * inst.transform.rotation; bb = Bnd(holder); }
        // 现在宽沿 x、薄沿 z：按洞口内尺寸拉伸，薄向不变
        float iw = W - 2 * fw, ih = H - 2 * fw;
        var sc = new Vector3(iw / Mathf.Max(1e-3f, bb.size.x), ih / Mathf.Max(1e-3f, bb.size.y), 1f);
        holder.transform.localScale = sc;
        holder.transform.rotation = Quaternion.Euler(0, ew ? 90 : 0, 0);
        bb = Bnd(holder);
        holder.transform.position += c0 - bb.center;
        Log("  PANEL " + w.id + " " + w.panel + " scale=" + V3(sc) + " size=" + V3(Bnd(holder).size));
    }

    // ---------- 家具 ----------
    static GameObject LoadModel(string src, out string path)
    {
        path = null;
        if (src.StartsWith("fur:")) path = Root + "Models/fur/" + src.Substring(4) + ".glb";
        else if (src.StartsWith("hy2:")) path = Root + "Models/hy2/" + src.Substring(4) + ".glb";
        else if (src.StartsWith("skp:")) path = Root + "Models/skp/" + src.Substring(4) + ".glb";
        else if (src.StartsWith("g:")) path = Root + "Models/g/" + src.Substring(2) + ".glb";   // 第十轮：程序做的陈设件
        else if (src.StartsWith("hy3:"))
        {   // 混元合集拆件：一个合集一个 GLB，件 = 同名子物体（共用一张贴图）
            var key = src.Substring(4); path = Root + "Models/hy3/" + key.Substring(0, 2) + ".glb";
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path); if (!root) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == key) return t.gameObject;
            return null;
        }
        else if (src.StartsWith("ph:")) { var n = src.Substring(3); path = Root + "Models/ph_dec/" + n + "/" + n + ".gltf"; if (!File.Exists(path)) path = "Assets/DscTour/Models/ph/" + n + "/" + n + ".gltf"; if (!File.Exists(path)) path = Root + "Models/ph/" + n + "/" + n + ".gltf"; }
        else if (src.StartsWith("p:")) path = Root + "Models/p/" + src.Substring(2) + ".glb";
        else if (src.StartsWith("ia:")) path = "Assets/DscInteract/Prefabs/" + src.Substring(3) + ".prefab";   // 12-15：带互动机制的场景件（同一份素材拆件）
        else if (src.StartsWith("q:")) { var n = src.Substring(2); path = Root + "Models/q/" + n + ".gltf"; }
        else if (src.StartsWith("F") || src.StartsWith("W")) return LoadModel((src.StartsWith("F") ? "fur:" : "skp:") + src, out path);
        return path == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    static Bounds Bnd(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled).ToArray(); if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    // 12-16 悬空/穿模检查：定尺寸、定位置只算高模。原来 Bnd(go) 把 _LOD1 低模也算进去，
    // 低模底面比高模低时高模就悬空（开格木柜 11 cm、推车 10 cm、茶篓 7.5 cm…），低模宽时还会横向偏位（太师椅甲 63 cm）
    static Bounds BndHi(GameObject g, GameObject lod)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled && (!lod || !x.transform.IsChildOf(lod.transform))).ToArray();
        if (rs.Length == 0) return Bnd(g);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    // 12-16 多点落地：原来只从件中心打一条射线定高，地面/台面不平、件压在台边时会悬空或陷进去。
    // 底面取最多 16 个点各打一条（从点上方 15 cm 往下），按最高的支撑点落下；只上下动，不改水平位置，改动超过 16 cm 不动只记日志。
    static void Settle(GameObject go, GameObject lod, JItem it, Dictionary<string, GameObject> placed)
    {
        var pts = new List<Vector3>(); float mn = float.PositiveInfinity, mx = float.NegativeInfinity;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || (lod && mf.transform.IsChildOf(lod.transform))) continue;
            var rr = mf.GetComponent<Renderer>(); if (!rr || !rr.enabled) continue;
            Vector3[] vs; try { vs = mf.sharedMesh.vertices; } catch (Exception) { continue; }
            var M = mf.transform.localToWorldMatrix;
            foreach (var v in vs) { var w = M.MultiplyPoint3x4(v); pts.Add(w); if (w.y < mn) mn = w.y; if (w.y > mx) mx = w.y; }
        }
        if (pts.Count == 0) return;
        float band = Mathf.Clamp(0.05f * (mx - mn), 0.005f, 0.02f);
        var bot = pts.Where(p => p.y <= mn + band).ToList();
        var S = new List<Vector3> { bot.OrderBy(p => p.x + p.z).First() };
        var dd = bot.Select(p => float.PositiveInfinity).ToArray();
        for (int k = 1; k < 16 && k < bot.Count; k++)
        {
            int bi = 0; float bd = -1;
            for (int i = 0; i < bot.Count; i++)
            {
                float dx = bot[i].x - S[k - 1].x, dz = bot[i].z - S[k - 1].z; dd[i] = Mathf.Min(dd[i], dx * dx + dz * dz);
                if (dd[i] > bd) { bd = dd[i]; bi = i; }
            }
            if (bd <= 1e-8f) break; S.Add(bot[bi]);
        }
        Collider[] hostCols = null;
        if (!string.IsNullOrEmpty(it.on) && placed.TryGetValue(it.on, out var host) && host) hostCols = host.GetComponentsInChildren<Collider>(true);
        float need = float.NegativeInfinity; int hits = 0;
        foreach (var p in S)
        {
            var ray = new Ray(new Vector3(p.x, p.y + 0.15f, p.z), Vector3.down);
            float best = float.NegativeInfinity;
            if (hostCols != null) { foreach (var c in hostCols) if (c.Raycast(ray, out var h, 1.15f)) best = Mathf.Max(best, h.point.y); }
            else if (Physics.Raycast(ray, out var h2, 1.15f, ~(1 << FurLayer))) best = h2.point.y;
            if (float.IsNegativeInfinity(best)) continue;
            hits++; need = Mathf.Max(need, best - (p.y - mn));
        }
        if (hits == 0) { Log("SETTLE " + it.id + " 底面没打到支撑面，不动"); return; }
        float dy = need - mn;
        if (Mathf.Abs(dy) < 0.002f) return;
        if (Mathf.Abs(dy) > 0.16f) { Log("SETTLE " + it.id + " 要动 " + F(dy) + " m 超过 16 cm，不动"); return; }
        go.transform.position += new Vector3(0, dy, 0);
        Log("SETTLE " + it.id + " dy=" + F(dy) + " hits=" + hits + "/" + S.Count);
    }

    // 远处低模：Models_lod 下同名同结构（第六轮按 1/4 面数减的）
    static GameObject LoadLod(string src)
    {
        string path = null;
        if (src.StartsWith("F")) src = "fur:" + src; else if (src.StartsWith("W")) src = "skp:" + src;
        if (src.StartsWith("fur:") || src.StartsWith("hy2:") || src.StartsWith("skp:")) path = Root + "Models_lod/" + src.Substring(0, 3) + "/" + src.Substring(4) + ".glb";
        else if (src.StartsWith("ph:")) { var n = src.Substring(3); path = Root + "Models_lod/ph/" + n + "/" + n + ".gltf"; }
        else if (src.StartsWith("hy3:"))
        {
            var key = src.Substring(4); var root = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Models_lod/hy3/" + key.Substring(0, 2) + ".glb"); if (!root) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == key) return t.gameObject;
            return null;
        }
        return path != null && File.Exists(path) ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
    }

    static long TrisOf(GameObject g)
    {
        long n = 0; if (!g) return 0;
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh) for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++) n += (long)mf.sharedMesh.GetIndexCount(sm) / 3;
        foreach (var sr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (sr.sharedMesh) for (int sm = 0; sm < sr.sharedMesh.subMeshCount; sm++) n += (long)sr.sharedMesh.GetIndexCount(sm) / 3;
        return n;
    }

    static GameObject Place(JItem it, JRoom r, GameObject parent, Dictionary<string, GameObject> placed)
    {
        GameObject go; GameObject inst = null, lodInst = null;
        if (it.src.StartsWith("TXT:"))
        {
            // 题字薄板：板身 + 正面贴字（贴图由 fitconv 生成在 Assets/DscFit1213/Text/<id>.png）
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            float bw = Mathf.Max(0.02f, it.nw), bh = Mathf.Max(0.02f, it.h), bd = Mathf.Max(0.015f, it.nd);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(body.GetComponent<Collider>());
            body.name = "板"; body.transform.SetParent(go.transform, false); body.transform.localScale = new Vector3(bw, bh, bd);
            body.GetComponent<MeshRenderer>().sharedMaterial = Mat("题字板边", new Color(0.22f, 0.14f, 0.09f), 0.3f);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Text/" + it.id + ".png");
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(face.GetComponent<Collider>());
            face.name = "字面"; face.transform.SetParent(go.transform, false);
            face.transform.localScale = new Vector3(bw, bh, 1f); face.transform.localPosition = new Vector3(0, 0, bd / 2f + 0.002f);
            face.transform.localRotation = Quaternion.Euler(0, 180, 0);   // Quad 正面朝 -z，转过来朝 +z
            var mpath = Root + "Materials/字_" + it.id + ".mat";
            var tm = AssetDatabase.LoadAssetAtPath<Material>(mpath);
            if (!tm) { tm = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(tm, mpath); }
            tm.SetTexture("_BaseMap", tex); tm.SetColor("_BaseColor", Color.white); tm.SetFloat("_Smoothness", 0.35f); EditorUtility.SetDirty(tm);
            face.GetComponent<MeshRenderer>().sharedMaterial = tm;
            if (!tex) Log("WARN 题字贴图没找到 " + it.id);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("GEN:dragonflag"))
        {
            // 第八轮 CS589：黄龙旗 = 旗座 + 木旗杆 + 铜顶 + 旗面（前后两片，贴图 Text/<id>.png）
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            float H = it.h > 0 ? it.h : 3.5f, fw = Mathf.Max(0.6f, (it.nw > 0 ? it.nw : 1.2f) - 0.1f);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Text/" + it.id + ".png");
            float fh = tex ? fw * tex.height / (float)tex.width : fw * 0.66f;
            Prim(PrimitiveType.Cube, go.transform, "旗座", new Vector3(0, 0.08f, 0), new Vector3(0.32f, 0.16f, 0.32f), Mat("旗座石", new Color(0.45f, 0.44f, 0.42f), 0.1f));
            Prim(PrimitiveType.Cylinder, go.transform, "旗杆", new Vector3(0, H / 2f, 0), new Vector3(0.06f, H / 2f, 0.06f), Mat("旗杆木", new Color(0.26f, 0.17f, 0.10f), 0.3f));
            Prim(PrimitiveType.Sphere, go.transform, "杆顶", new Vector3(0, H + 0.04f, 0), Vector3.one * 0.1f, Mat("杆顶铜", new Color(0.75f, 0.58f, 0.22f), 0.6f));
            var fm = TexMat("旗_" + it.id, tex, false);
            var f1 = Prim(PrimitiveType.Quad, go.transform, "旗面", new Vector3(0.035f + fw / 2f, H - 0.08f - fh / 2f, 0), new Vector3(fw, fh, 1f), fm);
            f1.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var f2 = Prim(PrimitiveType.Quad, go.transform, "旗背", new Vector3(0.035f + fw / 2f, H - 0.08f - fh / 2f, 0), new Vector3(fw, fh, 1f), fm);
            if (!tex) Log("WARN 旗面贴图没找到 " + it.id);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("GEN:sigflags"))
        {
            // 第八轮 CS589：信号旗串 = 一张带透明的贴图片（绳+国际信号旗色块），前后两片
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Text/" + it.id + ".png");
            float bw = Mathf.Max(0.2f, it.nw), bh = Mathf.Max(0.1f, it.h);
            var fm = TexMat("旗_" + it.id, tex, true);
            var f1 = Prim(PrimitiveType.Quad, go.transform, "旗串", new Vector3(0, bh / 2f, 0), new Vector3(bw, bh, 1f), fm);
            f1.transform.localRotation = Quaternion.Euler(0, 180, 0);
            Prim(PrimitiveType.Quad, go.transform, "旗串背", new Vector3(0, bh / 2f, 0), new Vector3(bw, bh, 1f), fm);
            if (!tex) Log("WARN 旗串贴图没找到 " + it.id);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("GEN:fu"))
        {
            // 12-15 CS904：斗方"福"字（红纸洒金菱形，贴图由 fitconv 生成，四角透明）；nw = 边长
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Text/" + it.id + ".png");
            float sz = Mathf.Max(0.2f, it.nw > 0 ? it.nw : 0.5f);
            var q = Prim(PrimitiveType.Quad, go.transform, "福", new Vector3(0, sz / 2f, 0.003f), new Vector3(sz, sz, 1f), TexMat("福_" + it.id, tex, true));
            q.transform.localRotation = Quaternion.Euler(0, 180, 0);
            if (!tex) Log("WARN 福字贴图没找到 " + it.id);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("GEN:xiangqi"))
        {
            // 12-15 CS900：桌面刻象棋盘 = 平贴在台面上的一片透明贴图（只有刻线和河界字）；nw = 短边宽
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Text/" + it.id + ".png");
            float bw = Mathf.Max(0.1f, it.nw > 0 ? it.nw : 0.4f), bh = tex ? bw * tex.height / (float)tex.width : bw * 1.1f;
            if (tex) { var ip = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) as TextureImporter;   // 细线贴图缩小时保住透明覆盖率，不然远看线全被裁掉
                if (ip && (!ip.mipMapsPreserveCoverage || ip.npotScale != TextureImporterNPOTScale.None)) { ip.npotScale = TextureImporterNPOTScale.None; ip.mipMapsPreserveCoverage = true; ip.alphaTestReferenceValue = 0.5f; ip.alphaIsTransparency = true; ip.SaveAndReimport(); } }
            var q = Prim(PrimitiveType.Quad, go.transform, "刻线", new Vector3(0, 0.002f, 0), new Vector3(bw, bh, 1f), TexMat("象棋盘_" + it.id, tex, true));
            q.transform.localRotation = Quaternion.Euler(90, 0, 0);
            if (!tex) Log("WARN 象棋盘贴图没找到 " + it.id);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("GEN:firecracker"))
        {
            // 12-15 CS904：一挂鞭炮（红绳 + 两两斜插的红纸炮仗 + 顶上红纸花 + 底下金穗），合成一个网格省批次；h = 全长
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            MakeFirecracker(go.transform, it.h > 0 ? it.h : 1.1f, it.id);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("GEN:screen"))
        {
            // 程序生成的折叠屏风：nw = 展开总宽，h = 高（不再缩放）
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            MakeScreen(go.transform, Mathf.Max(0.6f, it.nw), it.h > 0 ? it.h : 2.0f);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else if (it.src.StartsWith("NEW:"))
        {
            // 待生成：同尺寸灰色占位块（正面朝 +z 的一面贴一条深色，看得出朝向）
            go = new GameObject(it.id + "_" + it.name + "_待生成"); go.transform.SetParent(parent.transform, false);
            var q = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(go.transform, false); q.transform.localScale = new Vector3(Mathf.Max(0.02f, it.nw), Mathf.Max(0.02f, it.h), Mathf.Max(0.02f, it.nd));
            q.GetComponent<MeshRenderer>().sharedMaterial = Mat("占位灰", new Color(0.62f, 0.62f, 0.60f), 0.1f);
            var fr = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(fr.GetComponent<Collider>());
            fr.transform.SetParent(go.transform, false); fr.transform.localScale = new Vector3(Mathf.Max(0.02f, it.nw) * 0.9f, Mathf.Max(0.02f, it.h) * 0.12f, 0.01f);
            fr.transform.localPosition = new Vector3(0, 0, Mathf.Max(0.02f, it.nd) / 2f + 0.006f);
            fr.GetComponent<MeshRenderer>().sharedMaterial = Mat("占位正面", new Color(0.25f, 0.25f, 0.3f), 0.1f);
            it.palH = 0; it.h = 0; it.scale = 1f;
        }
        else
        {
            var model = LoadModel(it.src, out string path);
            if (!model) { Log("WARN 没有模型 " + it.id + " " + it.src + " " + path); return null; }
            go = new GameObject(it.id + "_" + it.name); go.transform.SetParent(parent.transform, false);
            inst = it.src.StartsWith("hy3:") ? Object.Instantiate(model, go.transform) : (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
            inst.transform.localPosition = Vector3.zero;
            var lm = Arg("-dscfitlod=") == "0" ? null : LoadLod(it.src);
            if (lm)
            {
                lodInst = it.src.StartsWith("hy3:") ? Object.Instantiate(lm, go.transform) : (GameObject)PrefabUtility.InstantiatePrefab(lm, go.transform);
                lodInst.transform.localPosition = Vector3.zero; lodInst.name = inst.name + "_LOD1";
                if (TrisOf(lodInst) > TrisOf(inst) * 0.8f) { Object.DestroyImmediate(lodInst); lodInst = null; }
                else
                {   // 低模用高模的材质（低模文件不带贴图，省内存）
                    var r0 = inst.GetComponentsInChildren<Renderer>(true); var byName = new Dictionary<string, Renderer>();
                    foreach (var x in r0) byName[x.name] = x;
                    foreach (var x in lodInst.GetComponentsInChildren<Renderer>(true))
                    {
                        Renderer src0 = byName.TryGetValue(x.name, out var y) ? y : (r0.Length == 1 ? r0[0] : null);
                        if (src0 && src0.sharedMaterials.Length == x.sharedMaterials.Length) x.sharedMaterials = src0.sharedMaterials;
                        else if (src0) { var ms = x.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = src0.sharedMaterials[Mathf.Min(i, src0.sharedMaterials.Length - 1)]; x.sharedMaterials = ms; }
                    }
                }
            }
        }
        if (!string.IsNullOrEmpty(it.tweak)) Tweak(go, it);
        if (!string.IsNullOrEmpty(it.recolor)) Recolor(go, it);
        foreach (var c in go.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(c);
        var b0 = BndHi(go, lodInst);   // 12-16：只算高模
        float target = it.h > 0 ? it.h : it.palH;
        float s = target > 0 ? target / Mathf.Max(1e-3f, b0.size.y) : 1f;
        s *= it.scale > 0 ? it.scale : 1f;
        go.transform.localScale = Vector3.one * s;
        if (it.nw > 0 && it.nd > 0 && it.h > 0 && !it.src.StartsWith("NEW:") && !it.src.StartsWith("TXT:") && !it.src.StartsWith("GEN:"))
        {   // 第七轮：箱体类件按清单宽×深×高装框（混元出的比例和清单不一样时，轻度非等比缩放）
            float k = it.scale > 0 ? it.scale : 1f;
            go.transform.localScale = new Vector3(it.nw / Mathf.Max(1e-3f, b0.size.x), it.h / Mathf.Max(1e-3f, b0.size.y), it.nd / Mathf.Max(1e-3f, b0.size.z)) * k;
        }
        go.transform.rotation = Quaternion.Euler(0, it.yaw, 0);
        if (lodInst)
        {   // 12-16：低模和高模包围盒差 3 cm 以上（低模减面走样/装错件）就不挂低模，远处也显示高模，免得换档时跳、远处家具碎
            var bh = BndHi(go, lodInst); var bl = Bnd(lodInst);
            float dmax = Mathf.Max((bh.min - bl.min).magnitude, (bh.max - bl.max).magnitude);
            if (dmax > 0.03f) { Log("LOD1MISMATCH " + it.id + " 差 " + F(dmax) + " m，不挂低模"); Object.DestroyImmediate(lodInst); lodInst = null; }
        }
        var b = BndHi(go, lodInst);
        float baseY;
        if (!string.IsNullOrEmpty(it.on))
        {
            baseY = float.NaN;
            if (placed.TryGetValue(it.on, out var host) && host)
            {
                // 从上往下打宿主自己的碰撞体，取台面高
                var ray = new Ray(new Vector3(it.x, Bnd(host).max.y + 0.5f, it.z), Vector3.down);
                float best = float.NegativeInfinity;
                foreach (var c in host.GetComponentsInChildren<Collider>(true)) if (c.Raycast(ray, out var hh, 5f)) best = Mathf.Max(best, hh.point.y);
                baseY = float.IsNegativeInfinity(best) ? Bnd(host).max.y : best;
            }
            if (float.IsNaN(baseY)) { Log("WARN " + it.id + " 宿主 " + it.on + " 没摆出来，放地上"); baseY = FloorAt(it.x, it.z, r.yRef); }
        }
        else baseY = FloorAt(it.x, it.z, r.yRef);
        if (it.dy >= 0f) baseY = FloorAt(it.x, it.z, r.yRef) + it.dy;
        go.transform.position += new Vector3(it.x - b.center.x, baseY - b.min.y, it.z - b.center.z);
        if (it.dy < 0f && Arg("-dscfitsettle=") != "0") { Physics.SyncTransforms(); Settle(go, lodInst, it, placed); }
        // 给它挂临时碰撞体（后面的小件要放上去）
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh) { try { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; } catch (Exception) { } }
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = FurLayer;
        Physics.SyncTransforms();
        b = Bnd(go);
        long tris = inst ? TrisOf(inst) : TrisOf(go), tl = 0;
        if (lodInst)
        {   // 约 6 m 外换低模（按头显竖向视场约 90° 算）
            var lg = go.AddComponent<LODGroup>();
            float ws = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            float t0 = Mathf.Clamp(ws / (2f * 6f), 0.02f, 0.6f);
            lg.SetLODs(new[] { new LOD(t0, inst.GetComponentsInChildren<Renderer>(true)), new LOD(0.0005f, lodInst.GetComponentsInChildren<Renderer>(true)) });
            lg.RecalculateBounds(); tl = TrisOf(lodInst);
        }
        Log("ITEM " + it.room + " " + it.id + " " + it.name + " ← " + it.src + " c=" + V3(b.center) + " size=" + V3(b.size) + " yaw=" + F(it.yaw) + " s=" + F(s) + " tris=" + tris + (lodInst ? " lod1=" + tl : ""));
        return go;
    }

    static void MakeFirecracker(Transform p, float L, string id)
    {
        var red = new List<CombineInstance>(); var gold = new List<CombineInstance>(); var cord = new List<CombineInstance>();
        Mesh cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"), sph = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
        void Add(List<CombineInstance> l, Mesh m, Vector3 pos, Quaternion rot, Vector3 sc) => l.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, rot, sc) });
        float top = L, bot = 0.16f;
        Add(cord, cyl, new Vector3(0, (top + bot) / 2f + 0.03f, 0), Quaternion.identity, new Vector3(0.006f, (top - bot) / 2f + 0.03f, 0.006f));
        Add(red, sph, new Vector3(0, top - 0.02f, 0), Quaternion.identity, new Vector3(0.07f, 0.05f, 0.07f));          // 顶上红纸花
        Add(gold, sph, new Vector3(0, top - 0.06f, 0), Quaternion.identity, new Vector3(0.03f, 0.03f, 0.03f));
        int k = 0;
        for (float y = top - 0.10f; y > bot + 0.02f; y -= 0.026f, k++)
            for (int s = 0; s < 2; s++)
            {
                float a = (k * 47f + s * 180f) * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(a), -0.55f, Mathf.Sin(a)).normalized;
                var rot = Quaternion.FromToRotation(Vector3.up, d);
                Add(red, cyl, new Vector3(0, y, 0) + d * 0.036f, rot, new Vector3(0.012f, 0.03f, 0.012f));
                Add(gold, cyl, new Vector3(0, y, 0) + d * 0.067f, rot, new Vector3(0.0125f, 0.0018f, 0.0125f));   // 炮仗口一圈金纸
            }
        Add(gold, cyl, new Vector3(0, bot - 0.02f, 0), Quaternion.identity, new Vector3(0.03f, 0.06f, 0.03f));            // 底下金穗
        Mesh Comb(List<CombineInstance> l) { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(l.ToArray(), true, true); return m; }
        var parts = new[] { Comb(red), Comb(gold), Comb(cord) };
        var all = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = "鞭炮_" + id };
        all.CombineMeshes(parts.Select(m => new CombineInstance { mesh = m, transform = Matrix4x4.identity }).ToArray(), false, false);
        all.RecalculateBounds();
        AssetDatabase.CreateAsset(all, Root + "Meshes/鞭炮_" + id + ".asset");
        var g = new GameObject("鞭炮"); g.transform.SetParent(p, false);
        g.AddComponent<MeshFilter>().sharedMesh = all;
        g.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mat("鞭炮红纸", new Color(0.78f, 0.08f, 0.07f), 0.25f), Mat("鞭炮金纸", new Color(0.85f, 0.66f, 0.25f), 0.5f), Mat("鞭炮红绳", new Color(0.45f, 0.06f, 0.05f), 0.2f) };
        foreach (var m in parts) Object.DestroyImmediate(m);
        Log("  FIRECRACKER " + id + " 炮仗 " + (2 * k) + " 个 面数 " + all.triangles.Length / 3);
    }

    // ---------- 截图 ----------
    static void FitShots(JRoom r, string o, JWin[] wins, bool hasLights, JDoor[] doors)
    {
        var camGo = new GameObject("fit_cam"); var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 75f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 200f; cam.clearFlags = CameraClearFlags.Skybox;
        float yRef = r.yRef;
        bool fill = Arg("-dscfitfill=") != "0" && !hasLights;
        GameObject lgo = null;
        if (fill)
        {
            lgo = new GameObject("fit_fill"); var lt = lgo.AddComponent<Light>(); lt.type = LightType.Point; lt.range = 10f; lt.intensity = 0.9f; lt.shadows = LightShadows.None;
            lgo.transform.position = new Vector3((r.x0 + r.x1) / 2f, yRef + 2.6f, (r.z0 + r.z1) / 2f);
        }
        DscSeaDeck deck = null;
        foreach (var dk in Object.FindObjectsOfType<DscSeaDeck>(true)) if (dk.name.StartsWith(r.no + "_")) deck = dk;
        if (deck) deck.SetDeck(true, cam);
        var e = r.eyes ?? new float[0];
        for (int k = 0; k + 3 < e.Length; k += 4)
        {
            var eye = new Vector3(e[k], FloorAt(e[k], e[k + 1], yRef) + 1.6f, e[k + 1]);
            var look = new Vector3(e[k + 2], FloorAt(e[k + 2], e[k + 3], yRef) + 0.9f, e[k + 3]);
            camGo.transform.position = eye; camGo.transform.rotation = Quaternion.LookRotation(look - eye);
            Shot(cam, Path.Combine(o, r.no + "_v" + (k / 4 + 1) + ".jpg"), 1920, 1200);
        }
        if (deck) deck.SetDeck(false, cam);
        // 窗：从外面看。窗外 5 m 内有墙（冷巷/夹道）就退到墙前、沿墙侧移斜着拍
        if (wins.Length > 0) AddColliders();
        foreach (var w in wins)
        {
            var n = WallN(w.wall); bool ew = w.wall == "E" || w.wall == "W";
            var c = new Vector3(ew ? w.face : w.along, 0, ew ? w.along : w.face);
            float fy = FloorAt(c.x - n.x * 0.6f, c.z - n.z * 0.6f, yRef);
            var look = c; look.y = fy + (w.sill + w.head) / 2f;
            float dist = 4.5f; var side = Vector3.zero;
            Physics.queriesHitBackfaces = true;
            var hs = Physics.RaycastAll(look + n * 0.02f, n, 6f).Where(h => h.distance > 0.7f).OrderBy(h => h.distance).ToArray();
            if (hs.Length > 0 && hs[0].distance < 5f)
            {
                dist = Mathf.Max(0.9f, hs[0].distance - 0.45f);
                var t = Vector3.Cross(Vector3.up, n).normalized;
                foreach (var sg in new[] { 1f, -1f })
                    if (!Physics.Raycast(look + n * dist, t * sg, 3.2f)) { side = t * sg * 2.8f; break; }
                Log($"  OUTCAM {w.id} 窗外 {hs[0].distance:F2} m 有墙 {hs[0].collider.name}，机位退到 {dist:F2} m、侧移 {side.magnitude:F1} m");
            }
            Physics.queriesHitBackfaces = false;
            var eye = look + n * dist + side; float fo = FloorAt(eye.x, eye.z, yRef); eye.y = fo + 1.7f;
            Log($"  OUTFLOOR {w.id} 室内地面 {fy:F2} 窗外地面 {fo:F2} 窗台(世界) {fy + w.sill:F2}");
            camGo.transform.position = eye; camGo.transform.rotation = Quaternion.LookRotation(look - eye);
            Shot(cam, Path.Combine(o, r.no + "_" + w.id + "_out.jpg"), 1600, 1000);
        }
        // 门：屋里看一张、屋外看一张（屋外有墙挡就退到墙前）
        if (doors.Length > 0 && wins.Length == 0) AddColliders();
        foreach (var d in doors)
        {
            var n = WallN(d.wall); bool ew = d.wall == "E" || d.wall == "W";
            var c = new Vector3(ew ? d.face : d.along, 0, ew ? d.along : d.face);
            var t = Vector3.Cross(Vector3.up, n).normalized;
            float fy = FloorAt(c.x - n.x * 1.6f, c.z - n.z * 1.6f, yRef);
            var look = c; look.y = fy + Mathf.Min(1.3f, d.height * 0.5f);
            var eyeIn = c - n * 2.6f + t * 0.5f; eyeIn.y = fy + 1.6f;
            camGo.transform.position = eyeIn; camGo.transform.rotation = Quaternion.LookRotation(look - eyeIn);
            if (deck) deck.SetDeck(true, cam);
            Shot(cam, Path.Combine(o, r.no + "_" + d.id + "_in.jpg"), 1600, 1000);
            if (deck) deck.SetDeck(false, cam);
            if (d.mode == "surface") continue;
            Physics.queriesHitBackfaces = true;
            var hs = Physics.RaycastAll(look + n * 0.02f, n, 6f).Where(h => h.distance > 0.8f).OrderBy(h => h.distance).ToArray();
            Physics.queriesHitBackfaces = false;
            float dist = 3.6f; var side = Vector3.zero;
            if (hs.Length > 0 && hs[0].distance < 4.1f)
            {
                dist = Mathf.Max(0.9f, hs[0].distance - 0.45f);
                foreach (var sg in new[] { 1f, -1f }) if (!Physics.Raycast(look + n * dist, t * sg, 3.2f)) { side = t * sg * 2.4f; break; }
            }
            var eyeOut = look + n * dist + side; eyeOut.y = FloorAt(eyeOut.x, eyeOut.z, yRef) + 1.6f;
            camGo.transform.position = eyeOut; camGo.transform.rotation = Quaternion.LookRotation(look - eyeOut);
            Shot(cam, Path.Combine(o, r.no + "_" + d.id + "_out.jpg"), 1600, 1000);
        }
        // 俯视（切掉离地 2.7 m 以上）
        cam.orthographic = true; cam.nearClipPlane = 0.01f; cam.farClipPlane = 6f;
        float pad = 0.6f, w0 = r.x1 - r.x0 + 2 * pad, h0 = r.z1 - r.z0 + 2 * pad; int PW = 1600, PH = Mathf.RoundToInt(1600 * h0 / w0);
        cam.orthographicSize = h0 / 2f;
        camGo.transform.position = new Vector3((r.x0 + r.x1) / 2f, yRef + 2.7f, (r.z0 + r.z1) / 2f);
        camGo.transform.rotation = Quaternion.Euler(90f, 0, 0);
        Shot(cam, Path.Combine(o, r.no + "_top.jpg"), PW, PH);
        File.WriteAllText(Path.Combine(o, r.no + "_top.txt"), string.Join(",", new[] { (r.x0 - pad), (r.z0 - pad), (r.x1 + pad), (r.z1 + pad) }.Select(v => v.ToString(CultureInfo.InvariantCulture))) + "," + PW + "," + PH);
        Object.DestroyImmediate(camGo); if (lgo) Object.DestroyImmediate(lgo);
        Log("SHOTS " + r.no);
    }
}
