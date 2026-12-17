// 打包时给主 Activity 加一个「实地」入口（activity-alias …FieldEntry），同一个包名，不会被新包名授权检查强杀。
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;
using UnityEngine;

public class FieldEntryManifest : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 10000;
    const string NS = "http://schemas.android.com/apk/res/android";

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        var f = Path.Combine(path, "src/main/AndroidManifest.xml");
        if (!File.Exists(f)) { Debug.LogWarning("FieldEntry: no manifest " + f); return; }
        var doc = new XmlDocument(); doc.Load(f);
        var app = doc.SelectSingleNode("/manifest/application") as XmlElement;
        if (app == null) { Debug.LogWarning("FieldEntry: no application"); return; }
        XmlElement main = null;
        foreach (XmlNode n in app.ChildNodes) if (n is XmlElement a && a.Name == "activity" && a.InnerXml.Contains("android.intent.category.LAUNCHER")) { main = a; break; }
        if (main == null) { Debug.LogWarning("FieldEntry: no launcher activity in " + f); return; }
        foreach (XmlNode n in app.ChildNodes) if (n is XmlElement e && e.Name == "activity-alias" && e.GetAttribute("name", NS).EndsWith("FieldEntry")) return;
        XmlElement El(string name, params string[] kv)
        {
            var e = doc.CreateElement(name);
            for (int i = 0; i + 1 < kv.Length; i += 2) { var at = doc.CreateAttribute("android", kv[i], NS); at.Value = kv[i + 1]; e.Attributes.Append(at); }
            return e;
        }
        var target = main.GetAttribute("name", NS);
        var al = El("activity-alias", "name", PlayerSettings.applicationIdentifier + ".FieldEntry", "targetActivity", target, "label", "邓世昌祠·实地", "exported", "true");
        var filt = El("intent-filter");
        filt.AppendChild(El("action", "name", "android.intent.action.MAIN"));
        filt.AppendChild(El("category", "name", "android.intent.category.LAUNCHER"));
        al.AppendChild(filt);
        app.InsertAfter(al, main);
        doc.Save(f);
        Debug.Log("FieldEntry: alias added → " + target);
    }
}
