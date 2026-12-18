// 12-18 给「免注册绑骨动作资源」会话导时刻一状态的几何：旧棍在、米箩不在、书房北门开着。
// 先把 Temple_摆放_1213 按时刻一开关后另存一份副本（原场景不动），再用 DscPlaceCheck.Export 导副本。
using UnityEditor; using UnityEditor.SceneManagement; using Dsc.Interact;
public static class DscR7Export
{
    public static void Batch()
    {
        var sc = EditorSceneManager.OpenScene("Assets/Temple/Scenes/Temple_摆放_1213.unity");
        DscMomentOnly.Reset(); DscMomentOnly.Apply(1);
        EditorSceneManager.SaveScene(sc, "Assets/DscR7_1217/Temple_摆放_1213_时刻一导出用.unity", true);
        DscPlaceCheck.Export();
    }
}
