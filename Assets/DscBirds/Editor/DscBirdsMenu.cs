// 菜单：DSC/禽类/…  一键把鸡鸭放进场景。场景里有 BirdSpawnPoint（例如线稿祠堂正门门洞）就放到它那里并接好活动范围 / 禁入区，
// 没有就放在 Scene 视图中心的地面上。
// 模型放在 Assets/DscBirds/Models/ 下：chick_rigged.glb、hen_rigged.glb、duck_rigged.glb、rooster_rigged.glb（12-15 金箔版已删）。
using UnityEditor;
using UnityEngine;

namespace Dsc.Birds.EditorTools
{
    public static class DscBirdsMenu
    {
        const string Dir = "Assets/DscBirds/Models/";
        const int Chicks = 15;   // 一窝小鸡数

        [MenuItem("DSC/禽类/放一窝鸡（母鸡+15只小鸡）")]
        static void Brood() => PlaceBrood("hen_rigged.glb", "chick_rigged.glb", "");

        [MenuItem("DSC/禽类/放一只鸭")]
        static void Duck()
        {
            var sp = Object.FindObjectOfType<BirdSpawnPoint>();
            Vector3 c = sp && sp.duck ? sp.duck.position : Spot();
            var d = Make("duck_rigged.glb", BirdKind.Duck, "鸭", c, null);
            if (d) Selection.activeGameObject = d.gameObject;
        }

        [MenuItem("DSC/禽类/在落位点放鸡鸭群（母鸡+15只小鸡+鸭）")]
        static void Flock()
        {
            var sp = Object.FindObjectOfType<BirdSpawnPoint>();
            if (!sp) { EditorUtility.DisplayDialog("在落位点放鸡鸭群", "场景里没有 BirdSpawnPoint（落位点）。线稿祠堂请先打开 Temple，再叠加打开 unitylatest 场景。", "好"); return; }
            PlaceBrood("hen_rigged.glb", "chick_rigged.glb", "");
            Duck();
        }

        [MenuItem("DSC/禽类/放一个访客标记（没头显也能让鸡鸭有反应）")]
        static void Visitor()
        {
            var go = new GameObject("访客标记");
            Undo.RegisterCreatedObjectUndo(go, "放访客标记");
            go.transform.position = Spot();
            go.AddComponent<BirdVisitor>();
            Selection.activeGameObject = go;
        }

        [MenuItem("DSC/禽类/放导演（插播 / 撒米 / 限声）")]
        static void Director()
        {
            if (Object.FindObjectOfType<BirdDirector>()) { Debug.Log("[DscBirds] 场景里已经有 BirdDirector"); return; }
            var go = new GameObject("BirdDirector");
            go.AddComponent<BirdDirector>();
            Undo.RegisterCreatedObjectUndo(go, "放 BirdDirector");
            Selection.activeGameObject = go;
        }

        [MenuItem("DSC/禽类/给选中的鸡鸭建活动区域")]
        static void Area()
        {
            var sel = Selection.GetFiltered<BirdBrain>(SelectionMode.Editable | SelectionMode.TopLevel);
            if (sel.Length == 0) { EditorUtility.DisplayDialog("建活动区域", "先在层级里选中要圈起来的鸡鸭（根物体）。", "好"); return; }
            Bounds b = new Bounds(sel[0].transform.position, Vector3.zero);
            foreach (var x in sel) b.Encapsulate(x.transform.position);
            var go = new GameObject("禽类活动区域");
            Undo.RegisterCreatedObjectUndo(go, "建活动区域");
            go.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.25f, 0f);
            box.size = new Vector3(b.size.x + 3f, 0.5f, b.size.z + 3f);
            foreach (var x in sel) { Undo.RecordObject(x, "设活动区域"); x.area = box; EditorUtility.SetDirty(x); }
            Selection.activeGameObject = go;
        }

        // ———————————————————————————————————————
        static void PlaceBrood(string henFile, string chickFile, string tag)
        {
            var sp = Object.FindObjectOfType<BirdSpawnPoint>();
            Vector3 c = sp && sp.brood ? sp.brood.position : Spot();
            var root = new GameObject("鸡群" + tag);
            Undo.RegisterCreatedObjectUndo(root, "放鸡群");
            root.transform.position = c;
            var hen = Make(henFile, BirdKind.Hen, "母鸡" + tag, c, root.transform);
            if (!hen) { Undo.DestroyObjectImmediate(root); return; }
            for (int i = 0; i < Chicks; i++)   // 内圈 6 只、外圈 9 只
            {
                bool inner = i < 6;
                float a = (inner ? i * 60f + 30f : (i - 6) * 40f) * Mathf.Deg2Rad;
                Vector3 p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (inner ? 0.32f : 0.55f);
                var ck = Make(chickFile, BirdKind.Chick, "小鸡" + tag + (i + 1), p, root.transform);
                if (ck) ck.mother = hen;
            }
            Selection.activeGameObject = root;
        }

        static BirdBrain Make(string file, BirdKind kind, string label, Vector3 pos, Transform parent)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + file);
            if (!model)
            {
                EditorUtility.DisplayDialog("找不到模型", "没找到 " + Dir + file + "\n\n模型应在 Assets/DscBirds/Models 里（需已装 glTFast），等 Unity 导入完再点菜单。", "好");
                return null;
            }
            var go = new GameObject(label);
            Undo.RegisterCreatedObjectUndo(go, "放" + label);
            if (parent) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            go.AddComponent<BirdRig>();
            var brain = go.AddComponent<BirdBrain>();
            brain.kind = kind;
            brain.ApplyProfile(BirdProfile.Preset(kind));   // AddComponent 时 Awake 已经用默认 kind 算错一次，这里补算正确的
            var sp = Object.FindObjectOfType<BirdSpawnPoint>();
            if (sp) sp.Apply(brain);   // 有落位点：活动范围 + 墙 / 门槛 / 家具禁入区一起接上
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 0.5f; src.maxDistance = kind == BirdKind.Duck ? 12f : 8f; src.dopplerLevel = 0f;
            brain.voice = src;

            string audioDir = "Assets/DscBirds/Audio/";
            string prefix = kind == BirdKind.Chick ? "chick" : (kind == BirdKind.Hen ? "hen" : "duck");
            var callClips = new System.Collections.Generic.List<AudioClip>();
            var clipA = AssetDatabase.LoadAssetAtPath<AudioClip>(audioDir + prefix + "_a.wav");
            var clipB = AssetDatabase.LoadAssetAtPath<AudioClip>(audioDir + prefix + "_b.wav");
            if (clipA) callClips.Add(clipA);
            if (clipB) callClips.Add(clipB);
            if (callClips.Count > 0) brain.calls = callClips.ToArray();

            return brain;
        }

        static Vector3 Spot()   // Scene 视图中心往下打到地面；打不到就用 y=0
        {
            var sv = SceneView.lastActiveSceneView;
            if (!sv) return Vector3.zero;
            var cam = sv.camera.transform;
            if (Physics.Raycast(cam.position, cam.forward, out var hit, 200f)) return hit.point;
            var plane = new Plane(Vector3.up, Vector3.zero);
            var ray = new Ray(cam.position, cam.forward);
            return plane.Raycast(ray, out float d) ? ray.GetPoint(d) : sv.pivot;
        }
    }
}
