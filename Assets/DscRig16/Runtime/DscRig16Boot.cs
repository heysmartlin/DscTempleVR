// 第十六版 · 自动挂载：进场/加载新场景后每 0.5 秒扫一次，给带 pelvis/hips 骨、四肢齐全的蒙皮人物挂 DscRig16。
// 不改资源；要排除某个人物，在它根节点挂 DscRig16Off。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class DscRig16Off : MonoBehaviour { }

public sealed class DscRig16Boot : MonoBehaviour
{
    static DscRig16Boot live;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (live) return;
        var go = new GameObject("DSC16 · 人物动力学与表情"); DontDestroyOnLoad(go); live = go.AddComponent<DscRig16Boot>();
    }
    float next;
    readonly HashSet<Transform> seen = new HashSet<Transform>();
    void Awake() { SceneManager.sceneLoaded += (s, m) => next = 0; }
    void Update() { if (Time.unscaledTime >= next) { Scan(); next = Time.unscaledTime + .5f; } }
    public static int Scan()
    {
        int added = 0;
        foreach (var s in Object.FindObjectsOfType<SkinnedMeshRenderer>(false))
        {
            if (!s.sharedMesh || !s.gameObject.scene.IsValid()) continue;
            Transform hip = null;
            foreach (var t in s.bones) if (t && DscRig16.IsHip(t.name)) { hip = t; break; }
            if (!hip) for (var t = s.rootBone; t; t = t.parent) if (DscRig16.IsHip(t.name)) { hip = t; break; }
            if (!hip) continue;
            // 根 = 同时包含蒙皮网格和骨架的最近祖先
            var root = hip; while (root.parent && !s.transform.IsChildOf(root)) root = root.parent;
            if (!s.transform.IsChildOf(root)) continue;
            if (root.GetComponentInParent<DscRig16>() || root.GetComponentInParent<DscRig16Off>()) continue;
            if (root.name == "Temple" || root.GetComponentInChildren<Camera>(true)) continue;
            var r = root.gameObject.AddComponent<DscRig16>();
            if (!r.ok && !r.Bind()) { Object.DestroyImmediate(r); root.gameObject.AddComponent<DscRig16Off>(); continue; }
            added++;
        }
        return added;
    }
}
