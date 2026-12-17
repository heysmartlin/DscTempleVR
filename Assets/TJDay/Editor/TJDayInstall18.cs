// 12-17 正式工程用：把《天妃送子》如意三折 V18（Yun18：人物按 2 倍、布景 1.6 倍）装进 Temple_摆放_1213 的「TJ_天井婚礼布置」下，替代旧婚礼布置（用户定）。
//   旧件名单同 V17 安装器（TJ_M0/TJ_M1/TJ_F0/TJ_P_/TJ_P1_/TJ15_ 开头）：只停用、不删，原件和坐标都留着，要退回把它们重新勾上、删掉 V18 即可。
//   可重复运行（先删上次装的 V18 再装）。Yun18 放世界原点、零旋转、单位缩放，挂在 TJ 组下面跟着时刻二显隐。
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System;
using System.Linq;

public static class TJDayInstall18
{
    const string scenePath = "Assets/Temple/Scenes/Temple_摆放_1213.unity", prefab = "Assets/TJDay/Yun18.prefab";
    static readonly string[] oldPrefix = { "TJ_M0", "TJ_M1", "TJ_F0", "TJ_P_", "TJ_P1_", "TJ15_" };

    [MenuItem("Tools/TJ/装入如意三折18（替代天井婚礼布置）")]
    public static void Install()
    {
        var p = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
        if (!p) throw new Exception("请先导入 Opera18.unitypackage，找不到 " + prefab);
        foreach (var f in p.GetComponentsInChildren<MeshFilter>(true)) if (!f.sharedMesh) throw new Exception("缺少网格 " + f.name);
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var tj = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).Single(t => t.parent && t.parent.name.StartsWith("宗祠摆放") && t.name.StartsWith("TJ_") && t.name.Contains("婚礼"));
        int off = 0;
        foreach (Transform c in tj) if (oldPrefix.Any(x => c.name.StartsWith(x)) && c.gameObject.activeSelf) { c.gameObject.SetActive(false); off++; Debug.Log("TJINSTALL18 停用旧件 " + c.name); }
        foreach (var c in tj.Cast<Transform>().Where(c => (c.name.StartsWith("天妃送子 · 如意三折") || c.name == "Yun18")).ToArray()) { Debug.Log("TJINSTALL18 删上次装的 " + c.name); UnityEngine.Object.DestroyImmediate(c.gameObject); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(p, tj);
        go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
        var ls = tj.lossyScale; go.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("存场景失败");
        Debug.Log($"TJINSTALL18 OK 停用旧件 {off} 个，装入 {go.name} 到 {tj.parent.name}/{tj.name}");
    }

    public static void Batch()
    {
        try { Install(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
