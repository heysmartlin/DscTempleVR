// 宗祠 VR（PICO 4）工程搭建 / 同机位截图 / 打包
// 场地坐标 (x 东, y 北, z 上) → Unity (x-2, z, y-4.5)；GLB 由 build.py web 导出，glTFast 导入后整体绕 Y 转 180°
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using Unity.XR.PXR;

public static class TempleBuild
{
    const string Root = "Assets/Temple";
    const string ScenePath = Root + "/Scenes/Temple.unity";
    const string LatestPath = Root + "/Scenes/unitylatest.unity";
    static string Output => Path.GetFullPath("Builds");

    public static Vector3 Site(float x, float y, float z) => new Vector3(x - 2f, z, y - 4.5f);

    // 渲染器：不走中间纹理（直接画进眼缓冲，PICO 注视点渲染才生效、也省一次整屏拷贝）；面先只写一遍深度（层 8）
    public const int FaceLayer = 8;
    static void ConfigurePerf(UniversalRendererData rd)
    {
        rd.intermediateTextureMode = IntermediateTextureMode.Auto;
        var pre = rd.rendererFeatures.OfType<UnityEngine.Experimental.Rendering.Universal.RenderObjects>().FirstOrDefault(f => f.name == "DepthPre");
        if (!pre)
        {
            pre = ScriptableObject.CreateInstance<UnityEngine.Experimental.Rendering.Universal.RenderObjects>(); pre.name = "DepthPre";
            AssetDatabase.AddObjectToAsset(pre, rd); rd.rendererFeatures.Add(pre);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(pre, out string _, out long lid);
            var so = new SerializedObject(rd); var map = so.FindProperty("m_RendererFeatureMap");
            map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = lid; so.ApplyModifiedPropertiesWithoutUndo();
        }
        var dm = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Pipeline/DepthPre.mat");
        if (!dm) { dm = new Material(Shader.Find("DSC/DepthPre")); AssetDatabase.CreateAsset(dm, Root + "/Pipeline/DepthPre.mat"); }
        var st = pre.settings;
        st.passTag = "DepthPre"; st.Event = RenderPassEvent.BeforeRenderingOpaques;
        st.filterSettings.RenderQueueType = UnityEngine.Experimental.Rendering.Universal.RenderQueueType.Opaque;
        st.filterSettings.LayerMask = 1 << FaceLayer; st.filterSettings.PassNames = new string[0];
        st.overrideMode = UnityEngine.Experimental.Rendering.Universal.RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Material; st.overrideMaterial = dm; st.overrideMaterialPassIndex = 0; st.overrideDepthState = false;
        pre.SetActive(true);
        EditorUtility.SetDirty(pre); EditorUtility.SetDirty(rd); AssetDatabase.SaveAssets();
    }
    public static void Perf()
    {
        AssetDatabase.Refresh();
        ConfigurePerf(AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Root + "/Pipeline/Forward.asset"));
        var scene = EditorSceneManager.OpenScene(ScenePath);
        int n = 0;
        foreach (var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>()) if (r.name.StartsWith("faces_")) { r.gameObject.layer = FaceLayer; n++; }
        EditorSceneManager.SaveScene(scene);
        Debug.Log("DSC_PERF faces->layer8 " + n + " intermediate=" + AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Root + "/Pipeline/Forward.asset").intermediateTextureMode);
    }

    public static void Setup()
    {
        AssetDatabase.Refresh();
        foreach (var d in new[] { "Scenes", "Pipeline", "Materials", "Generated" })
            if (!AssetDatabase.IsValidFolder(Root + "/" + d)) AssetDatabase.CreateFolder(Root, d);
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Root + "/Pipeline/Forward.asset");
        if (!rd) { rd = ScriptableObject.CreateInstance<UniversalRendererData>(); AssetDatabase.CreateAsset(rd, Root + "/Pipeline/Forward.asset"); }
        var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Root + "/Pipeline/PICO_Forward.asset");
        if (!pipe) { pipe = UniversalRenderPipelineAsset.Create(rd); AssetDatabase.CreateAsset(pipe, Root + "/Pipeline/PICO_Forward.asset"); }
        var so = new SerializedObject(pipe);
        var sh = so.FindProperty("m_MainLightShadowsSupported"); if (sh != null) sh.boolValue = true;
        var ss = so.FindProperty("m_MainLightShadowmapResolution"); if (ss != null) ss.intValue = 2048;
        so.ApplyModifiedPropertiesWithoutUndo();
        pipe.shadowDistance = 60; pipe.shadowCascadeCount = 2; pipe.supportsHDR = false; pipe.msaaSampleCount = 2; pipe.renderScale = 1;   // 11-15 用户定：抗锯齿 4×→2×（S1 省约 3 ms）
        pipe.supportsCameraDepthTexture = false; pipe.supportsCameraOpaqueTexture = false;
        ConfigurePerf(rd);
        GraphicsSettings.renderPipelineAsset = pipe; QualitySettings.renderPipeline = pipe;
        QualitySettings.shadows = UnityEngine.ShadowQuality.All; QualitySettings.antiAliasing = 2;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.companyName = "PulseCompass"; PlayerSettings.productName = "DSC Temple VR";
        PlayerSettings.bundleVersion = "0.1.0"; PlayerSettings.Android.bundleVersionCode = 1; PlayerSettings.runInBackground = true;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.pulsecompass.dsctemplevr");
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
        ConfigureXR();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.78f, .82f, .88f);
        RenderSettings.ambientEquatorColor = new Color(.70f, .69f, .66f);
        RenderSettings.ambientGroundColor = new Color(.45f, .43f, .40f);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1f; sun.color = Color.white;
        sun.shadows = LightShadows.Soft; sun.shadowStrength = 1f; sun.shadowBias = .05f; sun.shadowNormalBias = .4f;   // 阴影浓淡由着色器按网页 SHD .72 混
        RenderSettings.sun = sun;
        var style = new GameObject("Style").AddComponent<TempleStyle>(); style.sun = sun; style.Apply();
        var sky = SaveMat(new Material(Shader.Find("DSC/SkyGrad")), "SkyGrad"); RenderSettings.skybox = sky;

        var det = ImportLinear(Root + "/Textures/detail_atlas.png"); var pho = ImportLinear(Root + "/Textures/site_photo.png");
        noiseTex = MakeNoise();
        AssetDatabase.ImportAsset(Root + "/Model/temple.glb", ImportAssetOptions.ForceUpdate);
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/temple.glb");
        if (!glb) throw new Exception("temple.glb not imported");
        var temple = new GameObject("Temple");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(glb);
        inst.transform.rotation = Quaternion.Euler(0, 180, 0);
        int nTri = BuildStyled(inst, temple.transform, LoadRows(Root + "/Model/mats.txt"), det, pho);
        UnityEngine.Object.DestroyImmediate(inst);

        var rig = new GameObject("Viewer");
        var camGo = new GameObject("Main Camera"); camGo.transform.SetParent(rig.transform, false);
        var cam = camGo.AddComponent<Camera>(); cam.tag = "MainCamera"; cam.nearClipPlane = .05f; cam.farClipPlane = 400;
        cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = false; cam.allowMSAA = true;
        camGo.AddComponent<AudioListener>(); cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        rig.AddComponent<PXR_Manager>();   // 注视点渲染（FFR）由 TempleVR 运行时设，这里不设
        BuildStations(rig, cam, temple);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = File.Exists(LatestPath)   // 附加场景 unitylatest（鸡鸭/公鸡/家具/小道具）一起进包，不然主场景叠加载不到
            ? new[] { new EditorBuildSettingsScene(ScenePath, true), new EditorBuildSettingsScene(LatestPath, true) }
            : new[] { new EditorBuildSettingsScene(ScenePath, true) };
        EditorUtility.SetDirty(pipe); AssetDatabase.SaveAssets();
        var mfs = temple.GetComponentsInChildren<MeshFilter>();
        long tris = 0; int sub = 0;
        foreach (var mf in mfs) { var m = mf.sharedMesh; sub += m.subMeshCount; for (int i = 0; i < m.subMeshCount; i++) if (m.GetTopology(i) == MeshTopology.Triangles) tris += m.GetIndexCount(i) / 3; }
        var b = new Bounds(); bool first = true;
        foreach (var r in temple.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
        Debug.Log("DSC_SCENE_READY meshes=" + mfs.Length + " submeshes=" + sub + " tris=" + tris + " bounds=" + b.min + "~" + b.max
            + " faceTris=" + nTri + " shaders=" + string.Join(",", temple.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.shader.name).Distinct()));
    }

    // 网页 WALK.mrtour 的 5 个站位 + 每站人物排布（cast：前 fw、右 la，按站位朝向；只放人和狗的测试人偶，道具不放）
    static void BuildStations(GameObject rig, Camera cam, GameObject temple)
    {
        var cols = new List<MeshCollider>();
        foreach (var mf in temple.GetComponentsInChildren<MeshFilter>()) if (mf.name.StartsWith("faces_")) cols.Add(mf.gameObject.AddComponent<MeshCollider>());
        Physics.SyncTransforms();
        float Ground(float x, float y)
        {   // 中心 + 四周 15 cm 取最高的地面（站点常在台基边沿，单根射线会擦边落到下层）
            float best = float.NegativeInfinity; Physics.queriesHitBackfaces = true;   // 模型面是双面画的，朝下的地面三角也要算
            foreach (var d in new[] { Vector2.zero, new Vector2(.15f, 0), new Vector2(-.15f, 0), new Vector2(0, .15f), new Vector2(0, -.15f) })
                foreach (var h in Physics.RaycastAll(Site(x + d.x, y + d.y, 0) + Vector3.up * 30f, Vector3.down, 60f)) if (h.point.y < 1.2f && h.point.y > best) best = h.point.y;
            return float.IsNegativeInfinity(best) ? 0f : best;
        }
        var figMat = new Material(Shader.Find("DSC/ArchWC")); figMat.SetVector("_C", new Vector4(.76f, .23f, .13f, 1f)); figMat.SetTexture("_DSC_Noise", noiseTex);
        figMat = SaveMat(figMat, "figure");
        var size = new Dictionary<string, Vector2> { { "m", new Vector2(.42f, 1.70f) }, { "f", new Vector2(.40f, 1.58f) }, { "t", new Vector2(.38f, 1.45f) }, { "c", new Vector2(.30f, .90f) }, { "dog", new Vector2(.30f, .50f) } };
        var ids = new List<string>(); var pos = new List<Vector3>(); var face = new List<float>(); var figs = new List<GameObject>();
        var root = new GameObject("Figures"); GameObject grp = null; float sx = 0, sy = 0, f = 0;
        foreach (var line in File.ReadAllLines(Root + "/Model/stations.txt"))
        {
            var p = line.Split(' '); float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            if (p[0] == "S")
            {
                sx = F(2); sy = F(3); f = F(4) * Mathf.Deg2Rad;
                var g = Ground(sx, sy); ids.Add(p[1]); pos.Add(new Vector3(Site(sx, sy, 0).x, g, Site(sx, sy, 0).z)); face.Add(F(4));
                grp = new GameObject("fig_" + p[1]); grp.transform.SetParent(root.transform, false); grp.SetActive(ids.Count == 1); figs.Add(grp);
                Debug.Log("DSC_STATION_SET " + p[1] + " ground=" + g.ToString("0.00"));
            }
            else if (p[0] == "C" && size.TryGetValue(p[3], out var sz))
            {
                float fw = F(1), la = F(2);
                float x = sx + fw * Mathf.Sin(f) + la * Mathf.Cos(f), y = sy + fw * Mathf.Cos(f) - la * Mathf.Sin(f);
                var c = GameObject.CreatePrimitive(PrimitiveType.Capsule); UnityEngine.Object.DestroyImmediate(c.GetComponent<Collider>());
                c.name = p[3]; c.transform.SetParent(grp.transform, false);
                var gp = Site(x, y, 0); gp.y = Ground(x, y);
                c.transform.position = gp + Vector3.up * sz.y / 2f; c.transform.localScale = new Vector3(sz.x, sz.y / 2f, sz.x);
                c.GetComponent<MeshRenderer>().sharedMaterial = figMat;
            }
        }
        foreach (var mc in cols) UnityEngine.Object.DestroyImmediate(mc);
        var vr = rig.AddComponent<TempleVR>(); vr.view = cam; vr.ids = ids.ToArray(); vr.stationPos = pos.ToArray(); vr.stationFace = face.ToArray(); vr.figures = figs.ToArray();
        rig.transform.position = pos[0] + Vector3.up * 1.6f; rig.transform.rotation = Quaternion.Euler(0, face[0], 0);
    }

    class Row { public string kind; public float mid, tex, rax, tile; public Vector4 c, photo, box, rect; }

    static Dictionary<string, Row> LoadRows(string path)
    {
        var d = new Dictionary<string, Row>();
        foreach (var line in File.ReadAllLines(path))
        {
            var p = line.Split(' '); if (p.Length < 21) continue;
            float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            d[p[0]] = new Row { kind = p[1], mid = F(2), tex = F(3), rax = F(4), c = new Vector4(F(5), F(6), F(7), F(8)),
                photo = new Vector4(F(9), F(10), F(11), 0), box = new Vector4(F(12), F(13), F(14), F(15)), rect = new Vector4(F(16), F(17), F(18), F(19)), tile = F(20) };
        }
        return d;
    }

    static Texture2D noiseTex;
    // VR 噪声表：256² 格点存网页 hh(格点) 值（R8 线性、重复、双线性、无 mip）
    static Texture2D MakeNoise()
    {
        var path = Root + "/Textures/noise256.asset"; AssetDatabase.DeleteAsset(path);
        var t = new Texture2D(256, 256, TextureFormat.R8, false, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 0, name = "noise256" };
        var px = new Color32[256 * 256];
        for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
        {
            double v = System.Math.Sin(x * 127.1 + y * 311.7) * 43758.5453; v -= System.Math.Floor(v);
            px[y * 256 + x] = new Color32((byte)System.Math.Round(v * 255), 0, 0, 255);
        }
        t.SetPixels32(px); t.Apply(false, false); AssetDatabase.CreateAsset(t, path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Texture2D ImportLinear(string path)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path); if (ti == null) throw new Exception("missing " + path);
        ti.sRGBTexture = false; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.textureCompression = TextureImporterCompression.Uncompressed; ti.maxTextureSize = 4096; ti.npotScale = TextureImporterNPOTScale.None;
        ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material SaveMat(Material m, string name)
    {
        var path = Root + "/Materials/" + name + ".mat"; AssetDatabase.DeleteAsset(path); m.name = name; AssetDatabase.CreateAsset(m, path); return m;
    }

    // glTFast 导入的模型 → 世界坐标烘进新网格：面按材质表配 DSC/ArchWC，通道色带隐藏，三类墨线展开成屏幕带子网格
    const float CS = 8f;
    static Vector2Int Cell(Vector3 p) { return new Vector2Int(Mathf.FloorToInt(p.x / CS), Mathf.FloorToInt(p.z / CS)); }

    static int BuildStyled(GameObject inst, Transform parent, Dictionary<string, Row> rows, Texture2D det, Texture2D pho)
    {
        AssetDatabase.DeleteAsset(Root + "/Generated"); AssetDatabase.CreateFolder(Root, "Generated");   // 旧的整块网格清掉
        int nChunk = 0;
        var arch = Shader.Find("DSC/ArchWC"); var inkSh = Shader.Find("DSC/InkLine");
        if (!arch || !inkSh) throw new Exception("DSC shaders missing");
        var cache = new Dictionary<string, Material>(); var lines = new Dictionary<string, List<Vector3>>();
        int gi = 0, tris = 0;
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
        {
            var m = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials; var M = r.transform.localToWorldMatrix;
            var wv = m.vertices.Select(v => M.MultiplyPoint3x4(v)).ToArray();
            var nn = m.normals; var wn = nn.Length == wv.Length ? nn.Select(n => M.MultiplyVector(n).normalized).ToArray() : null;
            var subs = new List<int[]>(); var sm = new List<Material>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                string name = s < mats.Length && mats[s] ? mats[s].name : "";
                rows.TryGetValue(name, out var row);
                var topo = m.GetTopology(s);
                if (topo == MeshTopology.Lines)
                {
                    if (row != null && row.kind == "line") { if (!lines.TryGetValue(name, out var L)) lines[name] = L = new List<Vector3>(); foreach (var k in m.GetIndices(s)) L.Add(wv[k]); }
                    else Debug.LogWarning("DSC_LINE_SKIP " + name);
                    continue;
                }
                if (topo != MeshTopology.Triangles || row == null || row.kind != "face") { if (row == null) Debug.LogWarning("DSC_NOMAT " + name + " topo=" + topo); continue; }
                if (!cache.TryGetValue(name, out var mat))
                {
                    mat = new Material(arch);
                    mat.SetVector("_C", row.c); mat.SetFloat("_MID", row.mid); mat.SetFloat("_TEX", row.tex); mat.SetFloat("_RAX", row.rax);
                    mat.SetVector("_PhotoMap", row.photo); mat.SetVector("_PhotoBox", row.box); mat.SetVector("_PhotoRect", row.rect);
                    mat.SetTexture("_DSC_Detail", det); mat.SetTexture("_DSC_Photo", pho); mat.SetTexture("_DSC_Noise", noiseTex);
                    if (row.tex > .5f && row.tex < 1.5f) mat.EnableKeyword("_DSC_LEAF");
                    cache[name] = mat = SaveMat(mat, "m_" + name);
                }
                var idx = m.GetIndices(s); subs.Add(idx); sm.Add(mat); tris += idx.Length / 3;
            }
            if (subs.Count == 0) continue;
            if (wn == null) { var tmp = new Mesh { indexFormat = IndexFormat.UInt32, vertices = wv, subMeshCount = subs.Count }; for (int s = 0; s < subs.Count; s++) tmp.SetIndices(subs[s], MeshTopology.Triangles, s); tmp.RecalculateNormals(); wn = tmp.normals; UnityEngine.Object.DestroyImmediate(tmp); }
            // 按 CS 米见方的格子切块（三角形按重心归格）→ 视锥外、阴影范围外的块整块跳过
            var cells = new Dictionary<Vector2Int, List<int>[]>();
            for (int s = 0; s < subs.Count; s++)
            {
                var I = subs[s];
                for (int t = 0; t + 2 < I.Length; t += 3)
                {
                    var c = Cell((wv[I[t]] + wv[I[t + 1]] + wv[I[t + 2]]) / 3f);
                    if (!cells.TryGetValue(c, out var arr)) cells[c] = arr = new List<int>[subs.Count];
                    var L = arr[s] ?? (arr[s] = new List<int>()); L.Add(I[t]); L.Add(I[t + 1]); L.Add(I[t + 2]);
                }
            }
            foreach (var cell in cells)
            {
                var map = new Dictionary<int, int>(); var cv = new List<Vector3>(); var cn = new List<Vector3>(); var cs = new List<int[]>(); var cm = new List<Material>();
                for (int s = 0; s < subs.Count; s++)
                {
                    var L = cell.Value[s]; if (L == null) continue;
                    var o = new int[L.Count];
                    for (int k = 0; k < L.Count; k++) { if (!map.TryGetValue(L[k], out var j)) { j = cv.Count; map[L[k]] = j; cv.Add(wv[L[k]]); cn.Add(wn[L[k]]); } o[k] = j; }
                    cs.Add(o); cm.Add(sm[s]);
                }
                var mesh = new Mesh { name = "faces_" + gi + "_" + cell.Key.x + "_" + cell.Key.y, indexFormat = cv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(cv); mesh.SetNormals(cn);
                mesh.subMeshCount = cs.Count; for (int s = 0; s < cs.Count; s++) mesh.SetIndices(cs[s], MeshTopology.Triangles, s);
                mesh.RecalculateBounds();
                SaveMesh(mesh); var go = new GameObject(mesh.name); go.transform.SetParent(parent, false); go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = cm.ToArray(); mr.shadowCastingMode = ShadowCastingMode.TwoSided; mr.receiveShadows = true; go.layer = FaceLayer;
                nChunk++;
            }
            gi++;
        }
        // 墨线：网页 IC = ink[.30,.30,.33,.62]，pen 两遍 α×.8 / ×.5、SEED 0 / 5；瓦垄线 TA = .25
        var ink = new Vector4(.30f, .30f, .33f, .62f);
        float[] pa = { .8f, .5f }, ps = { 0f, 5f };
        var QV = new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(1, 1), new Vector2(-1, 1) };
        foreach (var kv in lines)
        {
            bool tile = rows[kv.Key].tile > .5f; var P = kv.Value; int ns = P.Count / 2;
            var lm = new Material[2];
            for (int k = 0; k < 2; k++)
            {
                var mt = new Material(inkSh); mt.SetVector("_IC", new Vector4(ink.x, ink.y, ink.z, ink.w * pa[k])); mt.SetFloat("_Seed", ps[k]); mt.SetFloat("_TA", tile ? .25f : -1f);
                mt.renderQueue = 2100 + k; lm[k] = SaveMat(mt, "ink_" + kv.Key + "_" + k);
            }
            var cells = new Dictionary<Vector2Int, List<int>>();
            for (int s = 0; s < ns; s++) { var c = Cell((P[2 * s] + P[2 * s + 1]) * .5f); if (!cells.TryGetValue(c, out var L)) cells[c] = L = new List<int>(); L.Add(s); }
            foreach (var cell in cells)
            {
                var S = cell.Value; int n = S.Count;
                var pos = new Vector3[n * 6]; var ub = new Vector3[n * 6]; var uq = new Vector3[n * 6]; var ix = new int[n * 6];
                for (int q = 0; q < n; q++)
                {
                    int s = S[q];   // 抖动种子仍按全局段号，和网页一致
                    float rr = (float)((uint)((ulong)s * 2654435761UL) / 4294967296.0);
                    for (int k = 0; k < 6; k++) { int o = q * 6 + k; pos[o] = P[2 * s]; ub[o] = P[2 * s + 1]; uq[o] = new Vector3(QV[k].x, QV[k].y, rr); ix[o] = o; }
                }
                var mesh = new Mesh { name = "lines_" + kv.Key + "_" + cell.Key.x + "_" + cell.Key.y, indexFormat = n * 6 > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = pos; mesh.SetUVs(0, ub); mesh.SetUVs(1, uq); mesh.SetIndices(ix, MeshTopology.Triangles, 0);
                mesh.RecalculateBounds(); var bb = mesh.bounds; bb.Expand(2f); mesh.bounds = bb;
                SaveMesh(mesh);
                var go = new GameObject(mesh.name); go.transform.SetParent(parent, false); go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = lm; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                nChunk++;
            }
            Debug.Log("DSC_LINES " + kv.Key + " segs=" + ns + " cells=" + cells.Count + " tile=" + tile);
        }
        Debug.Log("DSC_CHUNKS " + nChunk + " cell=" + CS + "m");
        return tris;
    }

    static void SaveMesh(Mesh m) { var path = Root + "/Generated/" + m.name + ".asset"; AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(m, path); }

    // 同网页机位截图：参数文件每行 名 tx ty tz az el dist fov（场地坐标、度），输出到 argv -out
    public static void Capture()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string cams = Arg("-cams"), outDir = Arg("-out"); int W = int.Parse(Arg("-w") ?? "1440"), H = int.Parse(Arg("-h") ?? "860");
        EditorSceneManager.OpenScene(ScenePath);
        foreach (var m in UnityEngine.Object.FindObjectsOfType<PXR_Manager>()) UnityEngine.Object.DestroyImmediate(m);
        var cam = Camera.main; cam.stereoTargetEye = StereoTargetEyeMask.None;
        var style = UnityEngine.Object.FindObjectOfType<TempleStyle>(); style.vr = false; style.dpr = W / 1440f; style.Apply();   // 网页截图 1440×860 CSS × DPR
        var figs = GameObject.Find("Figures"); if (figs) figs.SetActive(false);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
        Directory.CreateDirectory(outDir);
        foreach (var line in File.ReadAllLines(cams))
        {
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 8 || p[0].StartsWith("#")) continue;
            float tx = float.Parse(p[1]), ty = float.Parse(p[2]), tz = float.Parse(p[3]), az = float.Parse(p[4]) * Mathf.Deg2Rad, el = float.Parse(p[5]) * Mathf.Deg2Rad, d = float.Parse(p[6]);
            var fwd = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), -Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az));
            var t = Site(tx, ty, tz);
            cam.transform.parent.position = Vector3.zero;
            cam.transform.position = t - fwd * d; cam.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            cam.fieldOfView = float.Parse(p[7]);
            TempleStyle.SetView(cam.fieldOfView, H, d * .85f, d * 1.7f, Mathf.Clamp((d - 15f) / 30f, 0f, .85f));
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            RenderPipeline.SubmitRenderRequest(cam, req);
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, p[0] + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); RenderTexture.active = old;
            Debug.Log("DSC_SHOT " + p[0]);
        }
        rt.Release();
        Debug.Log("DSC_CAPTURE_DONE gpu=" + SystemInfo.graphicsDeviceName);
    }

    public static void Android() { Build(BuildTarget.Android, "TempleVR_PICO4.apk"); }

    static void ConfigureXR()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        var debugPath = "Assets/Resources/PXR_PicoDebuggerSO.asset";
        if (!AssetDatabase.LoadMainAssetAtPath(debugPath))
        {
            var debugType = typeof(PXR_Settings).Assembly.GetTypes().FirstOrDefault(t => t.Name == "PXR_PicoDebuggerSO");
            if (debugType != null) { var config = ScriptableObject.CreateInstance(debugType); var so = new SerializedObject(config); var open = so.FindProperty("isOpen"); if (open != null) open.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.CreateAsset(config, debugPath); }
        }
        if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
        XRGeneralSettingsPerBuildTarget per; EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out per);
        if (!per) { per = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>(); AssetDatabase.CreateAsset(per, "Assets/XR/PerTarget.asset"); EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, per, true); }
        var gs = per.SettingsForBuildTarget(BuildTargetGroup.Android);
        if (!gs) { gs = ScriptableObject.CreateInstance<XRGeneralSettings>(); AssetDatabase.AddObjectToAsset(gs, per); per.SetSettingsForBuildTarget(BuildTargetGroup.Android, gs); }
        if (!gs.Manager) { var manager = ScriptableObject.CreateInstance<XRManagerSettings>(); AssetDatabase.AddObjectToAsset(manager, per); gs.Manager = manager; }
        if (!XRPackageMetadataStore.AssignLoader(gs.Manager, "Unity.XR.PXR.PXR_Loader", BuildTargetGroup.Android)) throw new Exception("PICO loader assignment failed");
        PXR_Settings settings; EditorBuildSettings.TryGetConfigObject("Unity.XR.PXR.Settings", out settings);
        if (!settings) { settings = ScriptableObject.CreateInstance<PXR_Settings>(); AssetDatabase.CreateAsset(settings, "Assets/XR/PICO.asset"); EditorBuildSettings.AddConfigObject("Unity.XR.PXR.Settings", settings, true); }
        settings.stereoRenderingModeAndroid = PXR_Settings.StereoRenderingModeAndroid.Multiview;
        settings.systemDisplayFrequency = PXR_Settings.SystemDisplayFrequency.RefreshRate72;
        EditorUtility.SetDirty(settings); EditorUtility.SetDirty(per); EditorUtility.SetDirty(gs); EditorUtility.SetDirty(gs.Manager);
    }

    static void Build(BuildTarget target, string relative)
    {
        PlayerSettings.enableFrameTimingStats = true;   // 头显上读 CPU/GPU 每帧毫秒
        var outpath = Path.Combine(Output, relative); Directory.CreateDirectory(Path.GetDirectoryName(outpath));
        var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Select(s => s.path).ToArray(), outpath, target, BuildOptions.None);
        var msg = "DSC_BUILD " + target + " " + report.summary.result + " bytes=" + report.summary.totalSize + " errors=" + report.summary.totalErrors;
        Debug.Log(msg); File.WriteAllText(Path.Combine(Output, target + "_build.txt"), msg);
        if (report.summary.result != BuildResult.Succeeded) throw new Exception(msg);
    }
}
