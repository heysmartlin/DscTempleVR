// 世昌 31 岁人物进工程：导入设置 → 材质/预制体 → 放到 S1、S2 站位正前方 → 同站位视角检查截图（→ 打包）
// 批处理：-executeMethod DscChar.All -out <截图目录>   或   DscChar.AllAndBuild -out <截图目录>
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.XR.PXR;

public static class DscChar
{
    const string Dir = "Assets/DscChar";
    // 默认 = 从白模重做版（dsc31v2.fbx：布料着色器现算，不贴原画）；加 -char v1 = 原画贴图版（dsc31.fbx，留作对照）
    static bool V2 => Arg("-char") != "v1";
    static string Fbx => Dir + (V2 ? "/Model/dsc31v2.fbx" : "/Model/dsc31.fbx");
    static string PrefabPath => Dir + (V2 ? "/DSC31v2.prefab" : "/DSC31.prefab");
    const string ScenePath = "Assets/Temple/Scenes/Temple.unity";
    const float Dist = 1.8f;                        // 站位正前方多远
    static readonly int[] Stations = { 0, 1 };      // S1 练武、S2 婚礼

    static string Arg(string k) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    public static void All() { Import(); Place(); Shots(Arg("-out") ?? Path.GetFullPath("DscShots")); }
    public static void AllAndBuild() { All(); TempleBuild.Android(); }

    static Material Mat(string name, string shader, string tex, string closed = null)
    {
        var path = Dir + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { Directory.CreateDirectory(Dir + "/Materials"); m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find(shader);
        if (tex != null) { m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/" + tex)); m.SetFloat("_UseTex", 1); }
        else { m.SetFloat("_UseTex", 0); m.SetColor("_Color", new Color(220 / 255f, 170 / 255f, 140 / 255f)); }
        if (closed != null) m.SetTexture("_Closed", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/" + closed));
        m.SetColor("_InkColor", new Color(38 / 255f, 30 / 255f, 34 / 255f)); m.SetFloat("_OutlineW", .0025f);
        if (m.HasProperty("_Lit")) { m.SetFloat("_Lit", 1); m.SetColor("_Scalp", new Color(.80f, .67f, .57f, name.StartsWith("face") ? 1 : 0)); }   // 头部也受光，和衣服同一套光
        EditorUtility.SetDirty(m); return m;
    }

    static Material Fabric()
    {
        var path = Dir + "/Materials/fabric_v2.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { Directory.CreateDirectory(Dir + "/Materials"); m = new Material(Shader.Find("DSC/CharFabric")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("DSC/CharFabric");
        m.SetTexture("_Damask", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/damask_robe.png"));   // 长袍暗花平铺图（现在是程序画的占位，等 MJ 图换）
        EditorUtility.SetDirty(m); return m;
    }

    public static void Import()
    {
        AssetDatabase.Refresh();
        foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { Dir + "/Textures" }))
        {
            var tp = AssetDatabase.GUIDToAssetPath(g); bool tile = Path.GetFileName(tp).StartsWith("damask");   // 暗花：平铺、当遮罩用（不做 sRGB 换算）
            var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
            ti.sRGBTexture = !tile; ti.mipmapEnabled = true; ti.maxTextureSize = 4096; ti.anisoLevel = 4; ti.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.ASTC_4x4 });
            ti.SaveAndReimport();
        }
        var mi = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        mi.animationType = ModelImporterAnimationType.Legacy; mi.importAnimation = true;
        mi.importBlendShapes = true; mi.importBlendShapeNormals = ModelImporterNormals.None; mi.importNormals = ModelImporterNormals.Import;
        mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.meshCompression = ModelImporterMeshCompression.Off; mi.isReadable = false;
        mi.resampleCurves = false; mi.animationCompression = ModelImporterAnimationCompression.Off;
        mi.SaveAndReimport();
        var clips = mi.defaultClipAnimations;
        foreach (var c in clips) { c.name = c.takeName.Split('|').Last(); c.wrapMode = c.name == "Idle" ? WrapMode.Loop : WrapMode.ClampForever; }
        mi.clipAnimations = clips; mi.SaveAndReimport();
        Debug.Log("DSC_CHAR clips " + string.Join(",", clips.Select(c => c.name + ":" + c.firstFrame + "-" + c.lastFrame)));

        var face = V2 ? Mat("face_v2", "DSC/CharUnlitNoInk", "tex_Codex_v2.png", "tex_Codex_closed_v2.png")
                      : Mat("face", "DSC/CharUnlitNoInk", "tex_Codex.png", "tex_Codex_closed.png");   // 脸不描边、受光（黑描边 + 不受光 = 像贴上去的）
        var mouth = Mat("mouth", "DSC/CharUnlitNoInk", null);
        var body = V2 ? Fabric() : Mat("body", "DSC/CharUnlitNoInk", "tex_body_orig.png");   // 衣服：头显第一版原画贴图（step3e 从原模型烘到新身体），和脸同一套光
        var eyes = Mat("eyes", "DSC/CharUnlitNoInk", "tex_MPFB.png");
        AssetDatabase.SaveAssets();

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx));
        go.name = "DSC31";
        SkinnedMeshRenderer head = null;
        foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            r.quality = SkinQuality.Bone4; r.updateWhenOffscreen = false; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.skinnedMotionVectors = false;
            if (r.name.StartsWith("Codex") || r.name == "DSC_head") { r.sharedMaterials = new[] { face, mouth }; head = r; }
            else if (r.name.StartsWith("Hunyuan") || r.name == "DSC_body")
            {
                r.sharedMaterials = new[] { body };
                var me = r.sharedMesh; var u1 = new System.Collections.Generic.List<Vector2>(); var u2 = new System.Collections.Generic.List<Vector2>(); var u3 = new System.Collections.Generic.List<Vector2>();
                me.GetUVs(1, u1); me.GetUVs(2, u2); me.GetUVs(3, u3);
                if (u1.Count > 0 && u2.Count > 0 && u3.Count > 0)
                    Debug.Log("DSC_CHAR body uv1 id " + u1.Min(v => v.x).ToString("0.0") + ".." + u1.Max(v => v.x).ToString("0.0") + " uv2 x " + u2.Min(v => v.x).ToString("0.000") + ".." + u2.Max(v => v.x).ToString("0.000") + " z " + u2.Min(v => v.y).ToString("0.000") + ".." + u2.Max(v => v.y).ToString("0.000")
                        + " uv3 y " + u3.Min(v => v.x).ToString("0.000") + ".." + u3.Max(v => v.x).ToString("0.000") + " tris " + me.triangles.Length / 3 + " colors " + me.colors.Length);
                else Debug.Log("DSC_CHAR body uv sets 1/2/3 = " + u1.Count + "/" + u2.Count + "/" + u3.Count);
            }
            else r.sharedMaterials = new[] { eyes };
            Debug.Log("DSC_CHAR mesh " + r.name + " v=" + r.sharedMesh.vertexCount + " sub=" + r.sharedMesh.subMeshCount + " bs=" + r.sharedMesh.blendShapeCount + " bones=" + r.bones.Length);
        }
        var an = go.GetComponent<Animation>(); an.playAutomatically = false; an.cullingType = AnimationCullingType.BasedOnRenderers;
        var ca = go.AddComponent<DscCharAnim>(); ca.head = head;
        // 朝向：眼球在身体的哪一侧 = 正面（应为 +Z）
        var eyeR = go.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name.StartsWith("MPFB") || r.name == "DSC_eyes");
        var bodyR = go.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name.StartsWith("Hunyuan") || r.name == "DSC_body");
        Debug.Log("DSC_CHAR front eyesZ-bodyZ=" + (eyeR.bounds.center.z - bodyR.bounds.center.z).ToString("0.000") + " eyesY=" + eyeR.bounds.center.y.ToString("0.000") + " bodyMinY=" + bodyR.bounds.min.y.ToString("0.000") + " maxY=" + bodyR.bounds.max.y.ToString("0.000"));
        PrefabUtility.SaveAsPrefabAsset(go, PrefabPath); UnityEngine.Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
    }

    public static void Place()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var vr = UnityEngine.Object.FindObjectOfType<TempleVR>();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var cols = UnityEngine.Object.FindObjectsOfType<MeshFilter>(true).Where(f => f.sharedMesh && (f.name.StartsWith("bt_") || f.name.StartsWith("bv_")))
            .Select(f => f.gameObject.AddComponent<MeshCollider>()).ToList();
        Physics.SyncTransforms(); Physics.queriesHitBackfaces = true;
        foreach (int k in Stations)
        {
            var grp = vr.figures[k];
            foreach (Transform c in grp.transform.Cast<Transform>().ToList()) if (c.name == "DSC31") UnityEngine.Object.DestroyImmediate(c.gameObject);
            var rot = Quaternion.Euler(0, vr.stationFace[k], 0); var p = vr.stationPos[k] + rot * Vector3.forward * Dist;
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 6f)) if (h.point.y < vr.stationPos[k].y + .8f && h.point.y > best) best = h.point.y;
            if (!float.IsNegativeInfinity(best)) p.y = best;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, grp.transform);
            inst.name = "DSC31"; inst.transform.position = p; inst.transform.rotation = Quaternion.Euler(0, vr.stationFace[k] + 180f, 0);
            Debug.Log("DSC_CHAR placed " + vr.ids[k] + " at " + p.ToString("0.00") + " stationY=" + vr.stationPos[k].y.ToString("0.00"));
        }
        foreach (var c in cols) UnityEngine.Object.DestroyImmediate(c);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
    }

    // 站位眼高 1.6 m 看人物：全身（待机/拱手/转头）+ 近景（静止/眨眼/微笑/说话）+ 3/4 侧
    public static void Shots(string outDir)
    {
        EditorSceneManager.OpenScene(ScenePath);
        foreach (var m in UnityEngine.Object.FindObjectsOfType<PXR_Manager>()) UnityEngine.Object.DestroyImmediate(m);
        var vr = UnityEngine.Object.FindObjectOfType<TempleVR>();
        var cam = Camera.main; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.transform.parent.position = Vector3.zero; cam.transform.parent.rotation = Quaternion.identity;
        var style = UnityEngine.Object.FindObjectOfType<TempleStyle>(); const int W = 1800, H = 2000; style.dpr = 1.8f; style.Apply();
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; rt.Create();
        Directory.CreateDirectory(outDir);
        foreach (int k in Stations)
        {
            for (int i = 0; i < vr.figures.Length; i++) vr.figures[i].SetActive(i == k);
            foreach (Transform c in vr.figures[k].transform) if (c.name != "DSC31") c.gameObject.SetActive(false);
            var ch = vr.figures[k].transform.Find("DSC31").gameObject; var an = ch.GetComponent<Animation>();
            var head = ch.GetComponent<DscCharAnim>().head; var mesh = head.sharedMesh;
            var eyeH = vr.stationPos[k] + Vector3.up * 1.6f; var cp = ch.transform.position; var fwd = ch.transform.forward;   // 人物正面朝观众
            // 批处理里蒙皮不会随 SampleAnimation 刷新 → 每个姿势把三个网格烘成静态网格来画
            var smrs = ch.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var proxies = smrs.Select(r => { var g = new GameObject(r.name + "_bake"); g.AddComponent<MeshFilter>().sharedMesh = new Mesh();
                var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterials = r.sharedMaterials; r.enabled = false; return mr; }).ToArray();
            void Pose(string clip, float frame, float jaw, float smile, float blink)
            {
                an.GetClip(clip).SampleAnimation(ch, (frame - 1f) / 30f);
                for (int b = 0; b < mesh.blendShapeCount; b++) head.SetBlendShapeWeight(b, 0);
                void Wt(string n, float v) { int b = mesh.GetBlendShapeIndex(n); if (b >= 0) head.SetBlendShapeWeight(b, v * 100f); }
                Wt("jawOpen", jaw); Wt("mouthFunnel", jaw * .5f); Wt("mouthSmileLeft", smile); Wt("mouthSmileRight", smile); Wt("cheekSquintLeft", smile * .43f); Wt("cheekSquintRight", smile * .43f);
                var pb = new MaterialPropertyBlock(); pb.SetFloat("_Blink", blink);
                float f = Mathf.Clamp01(jaw / .12f); f = f * f * (3 - 2 * f);
                var pm = new MaterialPropertyBlock(); pm.SetColor("_Color", Color.Lerp(new Color(220 / 255f, 170 / 255f, 140 / 255f), new Color(70 / 255f, 34 / 255f, 36 / 255f), f));
                for (int i = 0; i < smrs.Length; i++)
                {
                    var mf = proxies[i].GetComponent<MeshFilter>(); smrs[i].BakeMesh(mf.sharedMesh, true);
                    proxies[i].transform.SetPositionAndRotation(smrs[i].transform.position, smrs[i].transform.rotation);
                    if (smrs[i] == head) { proxies[i].SetPropertyBlock(pb, 0); proxies[i].SetPropertyBlock(pm, 1); }
                }
            }
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.position = from; cam.transform.rotation = Quaternion.LookRotation(at - from, Vector3.up); cam.fieldOfView = fov;
                RenderPipeline.SubmitRenderRequest(cam, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
                var old = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, vr.ids[k] + "_" + name + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex); RenderTexture.active = old;
            }
            var side = Quaternion.Euler(0, 35, 0) * fwd;
            var headAt = cp + Vector3.up * 1.66f;
            Pose("Idle", 1, 0, 0, 0); Shot("full_idle", eyeH, cp + Vector3.up * .95f, 62);
            Shot("full_34", cp + side * Dist + Vector3.up * 1.6f, cp + Vector3.up * .95f, 62);
            Pose("Gongshou", 44, 0, .7f, 0); Shot("full_gong44", eyeH, cp + Vector3.up * .95f, 62);
            Shot("gong44_34", cp + side * 1.2f + Vector3.up * 1.55f, cp + Vector3.up * 1.25f, 50);
            Pose("TurnHead", 30, 0, 0, 0); Shot("full_turn30", eyeH, cp + Vector3.up * .95f, 62);
            foreach (var (n, j, s, b) in new[] { ("rest", 0f, 0f, 0f), ("blink", 0f, 0f, 1f), ("smile", 0f, .7f, 0f), ("talk", .3f, 0f, 0f) })
            {
                Pose("Idle", 1, j, s, b); Shot("head_" + n, headAt + fwd * .55f, headAt, 40);
            }
            Pose("Idle", 1, 0, 0, 0); Shot("head_34", headAt + side * .55f, headAt, 40);
            // 衣服近看：上身、背面、下摆鞋袜、拱手时的手
            Shot("upper", cp + fwd * .95f + Vector3.up * 1.42f, cp + Vector3.up * 1.30f, 45);
            Shot("full_back", cp - fwd * Dist + Vector3.up * 1.6f, cp + Vector3.up * .95f, 62);
            Shot("back_upper", cp - fwd * .95f + Vector3.up * 1.50f, cp + Vector3.up * 1.38f, 45);
            Shot("hem_shoes", cp + side * 1.0f + Vector3.up * .55f, cp + Vector3.up * .22f, 40);
            Pose("Gongshou", 44, 0, .7f, 0); Shot("gong44_hands", cp + fwd * .75f + Vector3.up * 1.38f, cp + fwd * .22f + Vector3.up * 1.30f, 40);
            foreach (var pr in proxies) UnityEngine.Object.DestroyImmediate(pr.gameObject);
            Debug.Log("DSC_CHAR shots " + vr.ids[k]);
        }
        rt.Release();
        Debug.Log("DSC_CHAR_SHOTS_DONE " + outDir);
    }
}
