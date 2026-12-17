// 正门鸡鸭群：小鸡散开 + 母鸡巡游点 + 喂鸡游戏（米箩、提示牌、材质）一次装进预制体。可反复跑（已有的就更新）。
// 菜单 DSC/禽类/正门鸡鸭群：散开+巡游+喂鸡游戏；批处理 -executeMethod DscFeedSetup.Batch
using System.IO;
using Dsc.Birds;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DscFeedSetup
{
    const string PF = "Assets/DscBirds/Prefabs/正门鸡鸭群.prefab";
    const string FD = "Assets/DscBirds/FeedGame/";
    const string SCENE = "Assets/Temple/Scenes/unitylatest.unity";

    // 12-14 用户：小鸡再多几只、都散开一些 → 24 只，开场位置程序生成：离母鸡 0.6–2.2 米、彼此至少 0.4 米、
    // 不进活动范围外 / 禁入盒（含门外西侧席桌）0.12 米内。固定随机种子，每次跑结果一样。
    public const int N_CHICK = 24;
    const float R0 = 0.6f, R1 = 2.2f, GAP = 0.4f, MARGIN = 0.12f;
    static bool InBox(Transform t, Vector3 c, Vector3 size, Vector3 w, float m)
    {
        Vector3 l = t.InverseTransformPoint(w) - c; Vector3 s = t.lossyScale;
        return Mathf.Abs(l.x) < size.x / 2f + m / Mathf.Abs(s.x) && Mathf.Abs(l.z) < size.z / 2f + m / Mathf.Abs(s.z);
    }
    static Vector3[] ChickSpots(Transform flock, BirdSpawnPoint sp, Transform root)
    {
        var rnd = new System.Random(1214); var pts = new System.Collections.Generic.List<Vector3>();
        // 席桌在另一个预制体里（预制体坐标 x -2.49..-1.51 z -1.93..-0.97），这里手动避开
        Vector3 tc = root.TransformPoint(new Vector3(-2.0f, 0f, -1.45f)); Vector3 tsz = new Vector3(0.98f + 2 * MARGIN, 1f, 0.96f + 2 * MARGIN);
        for (int tries = 0; tries < 20000 && pts.Count < N_CHICK; tries++)
        {
            float a = (float)(rnd.NextDouble() * Mathf.PI * 2.0), r = Mathf.Sqrt(Mathf.Lerp(R0 * R0, R1 * R1, (float)rnd.NextDouble()));
            Vector3 lp = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (lp.z > 0.15f) continue;   // 只放母鸡前方和两侧（门外这一侧），不进门槛里面
            Vector3 w = flock.TransformPoint(lp);
            if (sp.area && !InBox(sp.area.transform, sp.area.center, sp.area.size, w, -0.25f)) continue;
            bool bad = false;
            if (sp.noGo != null) foreach (var b in sp.noGo) if (b && b.enabled && InBox(b.transform, b.center, b.size, w, MARGIN)) { bad = true; break; }
            if (bad) continue;
            Vector3 tl = w - tc; if (Mathf.Abs(tl.x) < tsz.x / 2f && Mathf.Abs(tl.z) < tsz.z / 2f) continue;
            foreach (var q in pts) if ((q - lp).sqrMagnitude < GAP * GAP) { bad = true; break; }
            if (!bad) pts.Add(lp);
        }
        return pts.ToArray();
    }

    [MenuItem("DSC/禽类/正门鸡鸭群：散开+巡游+喂鸡游戏")]
    public static void Menu() { Apply(); }

    public static void Batch()
    {
        try { Apply(); EditorApplication.Exit(0); }
        catch (System.Exception e) { Debug.LogError("DSC_FEEDSETUP ERR " + e); EditorApplication.Exit(1); }
    }

    static Material Mat(string path, Shader sh)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh; return m;
    }

    static void Matte(Material m, Color c)   // 不反光：无高光、无环境反射
    {
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0f); m.SetFloat("_Metallic", 0f); m.SetFloat("_Cull", 0f);
        m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(m);
    }

    static Texture2D Tex(string p)
    {
        var ti = AssetImporter.GetAtPath(p) as TextureImporter;
        if (!ti) throw new System.Exception("缺贴图 " + p);
        ti.textureType = TextureImporterType.Default; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.alphaIsTransparency = false;
        ti.maxTextureSize = 1024; ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    static Transform Child(Transform p, string n, Vector3 lp)
    {
        var t = p.Find(n);
        if (!t) { t = new GameObject(n).transform; t.SetParent(p, false); }
        t.localPosition = lp; return t;
    }

    static GameObject Sign(Transform p, string n, Material m)
    {
        var t = p.Find(n);
        if (t) Object.DestroyImmediate(t.gameObject);
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = n;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(p, false); go.transform.localPosition = new Vector3(0f, 0.6f, 0f);   // 12-13 跟着米箩降下来 go.transform.localScale = new Vector3(0.64f, 0.2f, 1f);
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return go;
    }

    static void Apply()
    {
        AssetDatabase.Refresh();
        var lit = Shader.Find("Universal Render Pipeline/Lit"); var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var mBowl = Mat(FD + "米箩.mat", lit); Matte(mBowl, new Color(0.64f, 0.47f, 0.25f));
        var mRice = Mat(FD + "米粒.mat", unlit); mRice.SetColor("_BaseColor", new Color(0.97f, 0.95f, 0.86f)); EditorUtility.SetDirty(mRice);
        var mS1 = Mat(FD + "喂鸡提示_拿起.mat", unlit); mS1.SetTexture("_BaseMap", Tex(FD + "喂鸡提示_拿起.png")); mS1.SetColor("_BaseColor", Color.white); EditorUtility.SetDirty(mS1);
        var mS2 = Mat(FD + "喂鸡提示_撒米.mat", unlit); mS2.SetTexture("_BaseMap", Tex(FD + "喂鸡提示_撒米.png")); mS2.SetColor("_BaseColor", Color.white); EditorUtility.SetDirty(mS2);
        var meshPath = FD + "米箩.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        var nm = FeedGame.BuildBowlMesh();
        if (!mesh) { AssetDatabase.CreateAsset(nm, meshPath); mesh = nm; } else { EditorUtility.CopySerialized(nm, mesh); EditorUtility.SetDirty(mesh); }
        AssetDatabase.SaveAssets();

        var root = PrefabUtility.LoadPrefabContents(PF);
        try
        {
            var sp = root.GetComponent<BirdSpawnPoint>();
            var flock = root.transform.Find("鸡群");
            int n = 0, made = 0;
            var tpl = flock.Find("小鸡1");
            for (int i = 2; i <= N_CHICK; i++)   // 不够的从小鸡1复制（母鸡引用在同一预制体里，复制后仍指向这只母鸡）
                if (!flock.Find("小鸡" + i)) { var c = Object.Instantiate(tpl.gameObject, flock); c.name = "小鸡" + i; made++; }
            var spots = ChickSpots(flock, sp, root.transform);
            for (int i = 1; i <= N_CHICK; i++)
            {
                var c = flock.Find("小鸡" + i); if (!c || i > spots.Length) continue;
                c.localPosition = spots[i - 1]; c.localRotation = Quaternion.Euler(0f, (i * 137.5f) % 360f, 0f); n++;
            }
            Debug.Log("DSC_FEEDSETUP chicks made " + made + " placed " + n + "/" + N_CHICK + " spots " + spots.Length);
            // 门外西侧有席桌（S2_席桌_八仙桌，x -2.49..-1.51 z -1.93..-0.97），先往西南绕到桌子南边，再到左端、右端
        var old = root.transform.Find("巡游点1_西（门外左）"); if (old) Object.DestroyImmediate(old.gameObject);
        old = root.transform.Find("巡游点2_东（门外右）"); if (old) Object.DestroyImmediate(old.gameObject);
        sp.paradePts = new[] { Child(root.transform, "巡游点1_绕过席桌", new Vector3(-1.2f, 0f, -2.3f)), Child(root.transform, "巡游点2_左端", new Vector3(-2.15f, 0f, -2.35f)), Child(root.transform, "巡游点3_右端", new Vector3(3.4f, 0f, -1.55f)) };

            var g = Child(root.transform, "喂鸡游戏", new Vector3(-1.7f, 0f, -3.2f));
            var fg = g.GetComponent<FeedGame>(); if (!fg) fg = g.gameObject.AddComponent<FeedGame>();
            var bowl = Child(g, "米箩", new Vector3(0f, 0.005f, 0f));   // 12-13 用户：半空悬着像多余的东西 → 放到地上（此处地面 y=0）
            var mf = bowl.GetComponent<MeshFilter>(); if (!mf) mf = bowl.gameObject.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
            var mr = bowl.GetComponent<MeshRenderer>(); if (!mr) mr = bowl.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { mBowl, mRice };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fg.bowl = bowl; fg.riceMat = mRice; fg.area = sp.area;
            fg.signIdle = Sign(g, "提示牌_拿起", mS1); fg.signHold = Sign(g, "提示牌_撒米", mS2);
            PrefabUtility.SaveAsPrefabAsset(root, PF);
            Debug.Log("DSC_FEEDSETUP prefab saved");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        // 场景里的实例：小鸡位置如有覆盖，撤掉覆盖（跟预制体走）
        var sc = EditorSceneManager.OpenScene(SCENE, OpenSceneMode.Single);
        bool dirty = false;
        foreach (var inst in Object.FindObjectsOfType<BirdSpawnPoint>(true))
        {
            if (PrefabUtility.GetCorrespondingObjectFromSource(inst.gameObject) == null) continue;
            var flock = inst.transform.Find("鸡群");
            for (int i = 1; i <= N_CHICK; i++)
            {
                var c = flock ? flock.Find("小鸡" + i) : null; if (!c) continue;
                if (PrefabUtility.GetPropertyModifications(c.gameObject) == null) continue;
                var so = new SerializedObject(c);
                foreach (var pn in new[] { "m_LocalPosition", "m_LocalRotation" }) { var prop = so.FindProperty(pn); if (prop != null && prop.prefabOverride) { PrefabUtility.RevertPropertyOverride(prop, InteractionMode.AutomatedAction); dirty = true; Debug.Log("DSC_FEEDSETUP revert " + pn + " override " + c.name); } }
            }
            Debug.Log("DSC_FEEDSETUP scene instance " + inst.name + " at " + inst.transform.position + " parade=" + (inst.paradePts == null ? -1 : inst.paradePts.Length) + " feed=" + (inst.GetComponentInChildren<FeedGame>(true) != null));
        }
        if (dirty) EditorSceneManager.SaveScene(sc);
        Debug.Log("DSC_FEEDSETUP done dirty=" + dirty);
    }
}
