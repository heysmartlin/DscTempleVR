// 12-17 头显预览：天井三折戏切换。婚礼那天（时刻二）左手 X 键依次切 婚仪空场 → 槐荫为媒 → 七姐织锦 → 天姬送子（右手 A/B 已用来换站、扳机显隐人物）。
//   persistentDataPath/opera.txt 写 0–3 时，每次天井戏台出现都先切到那一折（自动巡站测帧率用，正常使用不放这个文件）。
using UnityEngine;
using UnityEngine.XR;
public class DscOperaSwitch : MonoBehaviour
{
    public Dsc.Stage.WeddingOpera17 op;
    bool prevX;
    static int Forced()
    {
        var p = System.IO.Path.Combine(Application.persistentDataPath, "opera.txt");
        if (System.IO.File.Exists(p) && int.TryParse(System.IO.File.ReadAllText(p).Trim(), out var n)) return Mathf.Clamp(n, 0, 3);
        return -1;
    }
    void OnEnable()
    {
        if (!op) op = GetComponent<Dsc.Stage.WeddingOpera17>();
        int f = Forced(); if (op && f >= 0) { op.Select(f); Debug.Log("DSC_OPERA 按 opera.txt 切到 " + f + " " + op.scenes[f].name); }
    }
    void Update()
    {
        if (!op) return;
        var ld = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool x = false; if (ld.isValid) ld.TryGetFeatureValue(CommonUsages.primaryButton, out x);
        if ((x && !prevX) || Input.GetKeyDown(KeyCode.O)) { op.Select((op.Current + 1) % 4); Debug.Log("DSC_OPERA 切到 " + op.Current + " " + op.scenes[op.Current].name); }
        prevX = x;
    }
}
