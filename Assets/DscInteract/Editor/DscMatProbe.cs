// 12-18 只读：餐厅桌椅材质参数（头显预览场景），查真机发灰发亮、像金属的原因
using System; using System.IO; using System.Linq; using System.Text;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using Object = UnityEngine.Object;
public static class DscMatProbe
{
    public static void Batch()
    {
        var sb = new StringBuilder();
        try
        {
            foreach (var path in new[] { "Assets/Temple/Scenes/Temple_摆放_1213.unity", "Assets/Temple/Scenes/Temple_头显预览.unity" })
            {
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                sb.AppendLine("==== " + path);
                var room = Object.FindObjectsOfType<Transform>(true).First(t => t.name == "WD07_餐厅");
                var mats = room.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToList();
                // 头显场景里家具 renderer 关着，实际画的是合并网格：顺带找用到这些材质的合并件
                foreach (var m in mats.Take(25))
                {
                    var props = string.Join(" ", m.GetTexturePropertyNames().Where(n => m.GetTexture(n)).Select(n => n + "=" + m.GetTexture(n).name + "[" + m.GetTexture(n).graphicsFormat + "]"));
                    string F(string n) => m.HasProperty(n) ? n + "=" + m.GetFloat(n).ToString("F2") : "";
                    sb.AppendLine($"{m.name} | {m.shader.name} | {F("metallicFactor")} {F("roughnessFactor")} {F("_Metallic")} {F("_Smoothness")} | kw: {string.Join(",", m.shaderKeywords)} | {props}");
                }
            }
            var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            sb.AppendLine("strip: " + new SerializedObject(gs).FindProperty("m_ShaderStrippingSettings")?.ToString());
        }
        catch (Exception e) { sb.AppendLine("ERROR " + e); }
        File.WriteAllText(@"C:\dsc_work\dining1218\mat_probe.txt", sb.ToString());
        EditorApplication.Exit(0);
    }
}
