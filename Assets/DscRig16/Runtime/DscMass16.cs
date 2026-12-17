// 第十六版 · 重心与质量：de Leva(1996) 分段质量/质心比例 + Blender 实测体积给出的总质量；
// 每帧算整体重心(COM)、支撑面、重心是否出支撑面，供 DscRig16 平衡修正和次级动力学使用。
using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable] public class DscSeg16 {
    public string name; public Transform a, b; public float frac, at; // 质量占比；质心在 a→b 的位置(0..1)
    [NonSerialized] public Vector3 com;
}

public static class DscMass16 {
    // de Leva 1996：{男占比, 女占比, 男质心%, 女质心%}（质心从近端算）
    public static readonly Dictionary<string, float[]> T = new Dictionary<string, float[]> {
        {"head",    new[]{ .0694f,.0668f,.50f,.52f}},   // 头顶→颈根，取颈根往上 50%
        {"uptrunk", new[]{ .1596f,.1545f,.5066f,.5050f}},
        {"midtrunk",new[]{ .1633f,.1465f,.4502f,.4512f}},
        {"lowtrunk",new[]{ .1117f,.1247f,.6115f,.4920f}},
        {"uarm",    new[]{ .0271f,.0255f,.5772f,.5754f}},
        {"farm",    new[]{ .0162f,.0138f,.4574f,.4559f}},
        {"hand",    new[]{ .0061f,.0056f,.7900f,.7474f}},
        {"thigh",   new[]{ .1416f,.1478f,.4095f,.3612f}},
        {"shank",   new[]{ .0433f,.0481f,.4459f,.4416f}},
        {"foot",    new[]{ .0137f,.0129f,.4415f,.4014f}},
    };
    // 儿童头部占比更大（Jensen 1986 粗略：4 岁 ~14%，8 岁 ~10%，12 岁 ~8%），多出的从躯干扣
    public static float HeadFrac(float adult, float age) {
        if (age <= 0 || age >= 16) return adult;
        float k = Mathf.InverseLerp(16f, 2f, Mathf.Clamp(age, 2f, 16f));
        return Mathf.Lerp(adult, .18f, k);
    }
    // 没有 Blender 实测时按身高估：成人 BMI 21.5，儿童按 WHO 中位数粗表
    public static float EstimateMass(float height, float age) {
        if (age > 0 && age < 16) {
            float[] ag = {2,4,6,8,10,12,14,16}; float[] kg = {12,16.3f,20.5f,25.5f,31.5f,40,49,57};
            for (int i = 1; i < ag.Length; i++) if (age <= ag[i]) return Mathf.Lerp(kg[i-1], kg[i], (age-ag[i-1])/(ag[i]-ag[i-1]));
        }
        return 21.5f * height * height;
    }
}
