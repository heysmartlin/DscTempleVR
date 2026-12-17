// 12-17 头显预览：狗从水榭跑到花园要上下台阶（两处地面差约 0.45 m），DogBrain 的贴地射线只认 floorY+0.35 以下，
//   这里每帧把 floorY 设成狗脚下的地面高度（DscDogRelocate 打包时烘的 0.2 m 高度格）。DogBrain 原代码不动。
using System.Reflection;
using UnityEngine;

[DefaultExecutionOrder(-50)]
public class DscDogFloor : MonoBehaviour
{
    public MonoBehaviour brain; public Vector3 origin; public float cell = 0.2f; public int w, h; public float[] hgt;
    FieldInfo fy;
    void Awake() { if (brain) fy = brain.GetType().GetField("floorY"); }
    void Update()
    {
        if (fy == null || hgt == null || hgt.Length != w * h) return;
        var p = transform.position;
        float fx = (p.x - origin.x) / cell, fz = (p.z - origin.z) / cell;
        int i = Mathf.Clamp(Mathf.FloorToInt(fx), 0, w - 2), j = Mathf.Clamp(Mathf.FloorToInt(fz), 0, h - 2);
        float tx = Mathf.Clamp01(fx - i), tz = Mathf.Clamp01(fz - j);
        float y = Mathf.Lerp(Mathf.Lerp(hgt[j * w + i], hgt[j * w + i + 1], tx), Mathf.Lerp(hgt[(j + 1) * w + i], hgt[(j + 1) * w + i + 1], tx), tz);
        fy.SetValue(brain, y);
    }
}
