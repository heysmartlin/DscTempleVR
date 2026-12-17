// 第十六版 · 人物档案：Blender 端（rig16.py）实测写入 Resources/DscRig16Profiles.json，
// 按人物根节点名里含的 key（如 JK02_02）匹配；找不到就按骨长估算。
using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable] public class DscChain16 {
    public string kind;            // braid 辫子 / hem 衣摆 / pendant 坠饰
    public List<string> bones = new List<string>();
    public float mass = .1f;       // kg，整条
    public float stiff = .08f, stiffTip = .02f, damp = .12f, grav = 1f, radius = .02f;
    public float tipLen = .05f;    // 末端骨到链尖的长度（m）
}
[Serializable] public class DscRadius16 { public string seg; public float r; }
[Serializable] public class DscProfile16 {
    public string key, name, sex = "m";
    public float age = 30, height = 1.65f, mass = 60, clothMass = 1.2f;
    public string massSource = "估算";
    public List<DscRadius16> radii = new List<DscRadius16>();
    public List<DscChain16> chains = new List<DscChain16>();
    public float Radius(string seg, float def) { foreach (var r in radii) if (r.seg == seg) return r.r; return def; }
}
[Serializable] public class DscProfileBank16 { public List<DscProfile16> items = new List<DscProfile16>(); }

public static class DscProfiles16 {
    static DscProfileBank16 bank;
    public static DscProfile16 Find(string rootName) {
        if (bank == null) {
            var ta = Resources.Load<TextAsset>("DscRig16Profiles");
            bank = ta ? JsonUtility.FromJson<DscProfileBank16>(ta.text) : new DscProfileBank16();
        }
        DscProfile16 best = null;
        foreach (var p in bank.items) if (!string.IsNullOrEmpty(p.key) && rootName.Contains(p.key) && (best == null || p.key.Length > best.key.Length)) best = p;
        return best;
    }
}
