// 鸡狗鸭放进 Temple_摆放_1213（12-15 用户：鸡狗鸭整理好放进摆放场景，unitylatest 里那份也留着）。
// 可反复跑：先删掉上次放的，再重新放。摆放场景被重新生成（DscFitBuild）后会被冲掉 → 再跑一次：
//   菜单 DSC/动物/鸡狗鸭放进 Temple_摆放_1213     或   -executeMethod DscAnimalsInstall.Batch
// 放进去的根物体：互动狗_1212（狗+球+看不见的地面，在东花园）、实地模式（FieldMode）、正门鸡鸭群（预制体，母鸡/24 小鸡/鸭/巡游/喂鸡）、公鸡（预制体）、鸡鸭禁入_摆放家具。
// 摆放家具没有碰撞体：烘狗走路格子时临时给它们和建筑加 MeshCollider，烘完删掉再存盘（场景里不留）。
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using Dsc.Birds;

public static class DscAnimalsInstall
{
    const string FitScene = "Assets/Temple/Scenes/Temple_摆放_1213.unity";
    const string LatestScene = "Assets/Temple/Scenes/unitylatest.unity";
    const string FlockPF = "Assets/DscBirds/Prefabs/正门鸡鸭群.prefab";
    const string RoosterPF = "Assets/DscBirds/Prefabs/公鸡.prefab";
    const string FurnRoot = "宗祠摆放_1213";
    const string ObstRoot = "鸡鸭禁入_摆放家具";
    // 12-15 用户：狗放到花园里 → 东花园（地面比院子高 0.8 m，X 11–23、Z -8–34），放在大草坪南半边，格子 20×20 m 盖住草坪和石桌那片
    static readonly Vector3 GardenSite = new Vector3(17.0f, 0.8f, 14.0f);
    const string FieldRoot = "实地模式";
    static readonly string[] Roots = { DscDogSetup.RootName, "正门鸡鸭群", "公鸡", ObstRoot, FieldRoot };

    static void Log(string s) { Debug.Log("ANIMALS " + s); try { File.AppendAllText(DscDogSetup.OutDir + "/animals_log.txt", DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); } catch { } }

    [MenuItem("DSC/动物/鸡狗鸭放进 Temple_摆放_1213")]
    public static void Menu() { DscDogSetup.OutDir = Path.GetFullPath("Temp/dscanimals"); Run(); }

    public static void Batch()
    {
        foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("-animout=")) DscDogSetup.OutDir = a.Substring(9);
        try { Run(); Log("DONE"); EditorApplication.Exit(0); }
        catch (Exception e) { Log("ERR " + e); EditorApplication.Exit(1); }
    }

    static void Run()
    {
        var fit = EditorSceneManager.OpenScene(FitScene, OpenSceneMode.Single);
        foreach (var g in fit.GetRootGameObjects()) if (Roots.Contains(g.name)) { string nm = g.name; UnityEngine.Object.DestroyImmediate(g); Log("删旧 " + nm); }

        // ① 从 unitylatest 抄：鸡鸭群实例（位置 + 覆盖）、公鸡（存成预制体）
        var ul = EditorSceneManager.OpenScene(LatestScene, OpenSceneMode.Additive);
        var flockAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FlockPF);
        GameObject srcFlock = null, srcRooster = null;
        foreach (var g in ul.GetRootGameObjects())
        {
            if (PrefabUtility.GetCorrespondingObjectFromSource(g) == flockAsset) srcFlock = g;
            if (g.name == "公鸡" && !PrefabUtility.IsPartOfPrefabInstance(g)) srcRooster = g;
        }
        if (!srcFlock) throw new Exception("unitylatest 里没找到 正门鸡鸭群 实例");
        if (!srcRooster) throw new Exception("unitylatest 里没找到 公鸡");
        var mods = PrefabUtility.GetPropertyModifications(srcFlock) ?? new PropertyModification[0];
        Log("鸡鸭群 " + srcFlock.transform.position.ToString("F3") + " rot " + srcFlock.transform.eulerAngles.ToString("F1") + " 覆盖 " + mods.Length
            + " 加物体 " + PrefabUtility.GetAddedGameObjects(srcFlock).Count + " 加组件 " + PrefabUtility.GetAddedComponents(srcFlock).Count + " 删组件 " + PrefabUtility.GetRemovedComponents(srcFlock).Count);
        foreach (var m in mods) if (m.objectReference && !EditorUtility.IsPersistent(m.objectReference)) Log("  WARN 覆盖引用场景物体 " + m.propertyPath + " → " + m.objectReference.name);

        var rb = srcRooster.GetComponentInChildren<BirdBrain>(true);
        string rArea = rb && rb.area ? rb.area.name + (rb.area.transform.IsChildOf(srcRooster.transform) ? "(自带)" : "(外部)") : "无";
        Log("公鸡 " + srcRooster.transform.position.ToString("F3") + " area " + rArea + " noGo " + (rb && rb.noGo != null ? rb.noGo.Length : 0)
            + " 组件 " + string.Join(",", srcRooster.GetComponents<Component>().Select(c => c.GetType().Name)));
        Directory.CreateDirectory(Path.GetDirectoryName(RoosterPF));
        PrefabUtility.SaveAsPrefabAsset(srcRooster, RoosterPF, out bool okR);   // 不连接：unitylatest 里的公鸡原样不动
        if (!okR) throw new Exception("存公鸡预制体失败");
        Vector3 rPos = srcRooster.transform.position; Quaternion rRot = srcRooster.transform.rotation; Vector3 rScl = srcRooster.transform.localScale;
        // 互动机制：实地模式（FieldMode：现场透视/校准/布置；两手握把按住 2 秒进出）。手柄自由行走、扳机撒米/扔球在 TempleVR / FeedGame / DogBall 里，已随场景和预制体带着
        var srcField = ul.GetRootGameObjects().FirstOrDefault(g => g.name == FieldRoot && g.GetComponent<FieldMode>());
        if (!srcField) throw new Exception("unitylatest 里没找到 实地模式");
        var field = UnityEngine.Object.Instantiate(srcField); field.name = FieldRoot; SceneManager.MoveGameObjectToScene(field, fit);
        Log("实地模式 抄过来 组件 " + string.Join(",", field.GetComponents<Component>().Select(c => c.GetType().Name)) + " active " + field.activeSelf);
        EditorSceneManager.CloseScene(ul, true);                                 // 不存盘
        SceneManager.SetActiveScene(fit);

        // ② 鸡鸭群 + 公鸡
        var flock = (GameObject)PrefabUtility.InstantiatePrefab(flockAsset, fit);
        PrefabUtility.SetPropertyModifications(flock, mods.Where(m => !m.objectReference || EditorUtility.IsPersistent(m.objectReference)).ToArray());
        flock.name = "正门鸡鸭群";
        var sp = flock.GetComponent<BirdSpawnPoint>();
        var rooster = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RoosterPF), fit);
        rooster.transform.SetPositionAndRotation(rPos, rRot); rooster.transform.localScale = rScl;
        var rbr = rooster.GetComponentInChildren<BirdBrain>(true);
        if (rbr && sp)
        {
            if (!rbr.area) rbr.area = sp.area;
            if (rbr.noGo == null || rbr.noGo.Length == 0 || rbr.noGo.Any(b => !b)) rbr.noGo = sp.noGo;   // 和落位点共用 → 运行时 Rebuild 会把家具禁入区并进来
            EditorUtility.SetDirty(rbr);
        }
        DscWhiteDuck.Add(flock);   // 12-16：灰鸭旁加白鸭（跟着灰鸭走）
        Log("鸡鸭群放好 " + flock.transform.position.ToString("F3") + " 鸟 " + flock.GetComponentsInChildren<BirdBrain>(true).Length + "；公鸡 area " + (rbr && rbr.area ? rbr.area.name : "无"));

        // ③ 临时碰撞体：建筑（bt_/bv_）+ 摆放家具
        var temp = new List<Component>();
        var furn = fit.GetRootGameObjects().FirstOrDefault(g => g.name == FurnRoot);
        foreach (var mf in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
        {
            var mn = mf.name; bool bld = mn.StartsWith("bt_") || mn.StartsWith("bv_"); bool fur = furn && mf.transform.IsChildOf(furn.transform);
            if (!bld && !fur) continue;
            var m = mf.sharedMesh; if (!m || mf.GetComponent<Collider>()) continue;
            var mr = mf.GetComponent<MeshRenderer>(); if (fur && (!mr || !mr.enabled || !mf.gameObject.activeInHierarchy)) continue;
            bool tri = true; for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) != MeshTopology.Triangles) tri = false;
            if (!tri) continue;
            temp.Add(mf.gameObject.AddComponent<MeshCollider>()); ((MeshCollider)temp[temp.Count - 1]).sharedMesh = m;
        }
        Physics.SyncTransforms();
        Log("临时碰撞体 " + temp.Count + "（存盘前删）");

        // ④ 狗（S5 井院，摆放家具算障碍）
        var tv = UnityEngine.Object.FindObjectOfType<TempleVR>();
        if (!tv) throw new Exception("摆放场景里没有 TempleVR");
        var dogRoot = DscDogSetup.BuildDog(fit, AssetDatabase.LoadAssetAtPath<GameObject>(DscDogSetup.PrefabPath), tv,
            site: GardenSite, siteFace: 0f, R: 10f, court: GardenSite, courtR: 9f, floorTol: 0.1f);

        // ⑤ 鸡鸭禁入：活动范围里的摆放家具各加一个禁入盒（BirdObstacle，触发器，不挡射线）
        var obst = new GameObject(ObstRoot); SceneManager.MoveGameObjectToScene(obst, fit); obst.layer = 2;
        int no = 0;
        if (furn && sp && sp.area)
        {
            var a = sp.area; var ab = WorldBox(a); ab.Expand(0.4f);
            float floor = a.transform.TransformPoint(a.center - a.size * 0.5f).y;
            foreach (var r in furn.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (!b.Intersects(ab)) continue;
                if (b.size.y < 0.04f || b.min.y > floor + 0.5f || b.size.x > 5f || b.size.z > 5f) continue;   // 地毯 / 吊着的 / 整片的不算
                var o = new GameObject("禁入_" + r.name); o.transform.SetParent(obst.transform, false); o.layer = 2;
                o.transform.position = b.center;
                var bc = o.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = b.size + new Vector3(0.06f, 0f, 0.06f);
                o.AddComponent<BirdObstacle>(); no++;
                Log("  禁入 " + r.name + " " + b.min.ToString("F2") + "~" + b.max.ToString("F2"));
            }
            var boxes = obst.GetComponentsInChildren<BoxCollider>();
            foreach (var t in new[] { sp.brood, sp.duck }) if (t && boxes.Any(x => x.bounds.Contains(t.position + Vector3.up * 0.05f))) Log("WARN 站位被家具占了: " + t.name);
        }
        Log("鸡鸭禁入盒 " + no);

        // ⑥ 删临时碰撞体，存盘
        foreach (var c in temp) if (c) UnityEngine.Object.DestroyImmediate(c);
        int left = UnityEngine.Object.FindObjectsOfType<MeshCollider>().Count(c => c.name.StartsWith("bt_") || c.name.StartsWith("bv_") || (furn && c.transform.IsChildOf(furn.transform)));
        Log("临时碰撞体已删，剩余建筑/家具 MeshCollider " + left + "（应与原场景相同）");
        EditorSceneManager.MarkSceneDirty(fit);
        if (!EditorSceneManager.SaveScene(fit)) throw new Exception("存 Temple_摆放_1213 失败");
        AssetDatabase.SaveAssets();
        Log("saved " + FitScene + " 根物体: " + string.Join(",", fit.GetRootGameObjects().Select(g => g.name)));
    }

    static Bounds WorldBox(BoxCollider a)
    {
        var b = new Bounds(a.transform.TransformPoint(a.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(a.transform.TransformPoint(a.center + Vector3.Scale(a.size * 0.5f, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1))));
        return b;
    }
}
