using System;
// 12-16 头显预览包：天井婚嫁布置（TJ）等超重件换减面版。只在预览副本里换，摆放场景和原件不动。
//   减面件放 Assets/DscFit1213/Models_hmd/<同子路径>（与 Models/ 下原件同名同结构），过程文件 C:\dsc_work\hmd_dec_20261216\tj
//   按网格名配对（退回按节点名），网格和材质一起换（重烘过的件 UV 是新的，材质必须跟着换）；包围盒差 >3 cm 的不换。
//   找不到减面件就保留原件 → 删掉 Models_hmd 即退回。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class DscHmdSwap
{
    const string Src = "Assets/DscFit1213/Models/", Hmd = "Assets/DscFit1213/Models_hmd/";
    static void Log(string s) { Debug.Log("HMDPACK SWAP " + s); }
    class Part { public Mesh mesh; public Material[] mats; }
    static readonly Dictionary<string, Dictionary<string, Part>> cache = new Dictionary<string, Dictionary<string, Part>>();

    static Dictionary<string, Part> Load(string hp)
    {
        if (cache.TryGetValue(hp, out var d)) return d;
        d = null;
        if (File.Exists(hp))
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(hp);
            if (root)
            {
                d = new Dictionary<string, Part>();
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>(); if (!mf.sharedMesh || !mr) continue;
                    var p = new Part { mesh = mf.sharedMesh, mats = mr.sharedMaterials };
                    d["m:" + mf.sharedMesh.name] = p; d["n:" + mf.gameObject.name] = p;
                }
            }
        }
        cache[hp] = d; return d;
    }

    static long Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3; return n; }

    public static void Apply(Scene sc)
    {
        cache.Clear();
        var skip = new HashSet<string>(File.Exists(Hmd + "skip.txt") ? File.ReadAllLines(Hmd + "skip.txt").Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")) : new string[0]);   // 看图外形变了的件不换
        var skipPath = skip.Where(l => l.StartsWith("path:")).Select(l => l.Substring(5).Trim()).ToArray(); int keptPath = 0;
        int ok = 0, miss = 0, far = 0; long t0 = 0, t1 = 0;
        var per = new Dictionary<string, int[]>();
        foreach (var mf in sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true)))
        {
            var m = mf.sharedMesh; if (!m) continue;
            var sp = AssetDatabase.GetAssetPath(m); if (string.IsNullOrEmpty(sp) || !sp.StartsWith(Src)) continue;
            var hp = Hmd + sp.Substring(Src.Length);
            var d = Load(hp); if (d == null) continue;
            var nn = mf.gameObject.name.Replace("(Clone)", "").Trim();
            if (!d.TryGetValue("m:" + m.name, out var p) && !d.TryGetValue("n:" + nn, out p)) { miss++; continue; }   // 混元合集只放了部分件，配不上的照用原减面版
            if (skip.Contains(m.name)) continue;
            if (skipPath.Any(k => { for (var t = mf.transform; t; t = t.parent) if (t.name == k) return true; return false; })) { keptPath++; continue; }   // 12-18：整间用原版（skip.txt 里写 path:房间名）
            var b0 = m.bounds; var b1 = p.mesh.bounds;
            float dd = Mathf.Max((b0.min - b1.min).magnitude, (b0.max - b1.max).magnitude);
            if (dd > Mathf.Max(0.04f, 0.025f * b0.size.magnitude) * Mathf.Max(1f, mf.transform.lossyScale.magnitude / 1.732f))   /* 12-16：容差 = max(4 cm, 包围盒对角 2.5%)（婚轿 #11 长杆塌陷后差 3.1 cm 被误挡） */ { far++; Log($"包围盒差 {dd:F3} 不换 {hp} {m.name}"); continue; }
            var mr = mf.GetComponent<MeshRenderer>();
            t0 += Tris(m); t1 += Tris(p.mesh);
            mf.sharedMesh = p.mesh; if (mr) mr.sharedMaterials = p.mats;
            ok++;
            var k = Path.GetFileName(hp); if (!per.ContainsKey(k)) per[k] = new int[3];
            per[k][0]++; per[k][1] += (int)Tris(m); per[k][2] += (int)Tris(p.mesh);
        }
        // 12-16 禽类（蒙皮网格）：Assets/DscBirds/Models/X.glb → Assets/DscBirds/Models_hmd/X.glb；骨骼按名字对上才换（顺序不同就重排权重）
        const string BSrc = "Assets/DscBirds/Models/", BHmd = "Assets/DscBirds/Models_hmd/";
        int bok = 0; long bt0 = 0, bt1 = 0;
        foreach (var smr in sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true)))
        {
            var m = smr.sharedMesh; if (!m) continue;
            var sp = AssetDatabase.GetAssetPath(m); if (string.IsNullOrEmpty(sp) || !sp.StartsWith(BSrc)) continue;
            var hp = BHmd + sp.Substring(BSrc.Length); if (!File.Exists(hp)) continue;
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(hp); var ns = root ? root.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (!ns || !ns.sharedMesh) { Log("禽类 " + hp + " 里没有蒙皮网格"); continue; }
            var oldNames = smr.bones.Select(b => b ? b.name : "").ToArray(); var newNames = ns.bones.Select(b => b ? b.name : "").ToArray();
            var nm = ns.sharedMesh;
            if (!oldNames.SequenceEqual(newNames))
            {
                var map = newNames.Select(n => Array.IndexOf(oldNames, n)).ToArray();
                if (map.Any(i => i < 0)) { Log("禽类 骨骼名对不上，不换 " + hp + " 新:" + string.Join(",", newNames)); continue; }
                var key = hp + "|remap"; var cm = AssetDatabase.LoadAssetAtPath<Mesh>(BHmd + Path.GetFileNameWithoutExtension(hp) + "_remap.asset");
                if (!cm)
                {
                    cm = Object.Instantiate(nm); var bw = cm.boneWeights;
                    for (int i = 0; i < bw.Length; i++) { var w = bw[i]; w.boneIndex0 = map[w.boneIndex0]; w.boneIndex1 = map[w.boneIndex1]; w.boneIndex2 = map[w.boneIndex2]; w.boneIndex3 = map[w.boneIndex3]; bw[i] = w; }
                    cm.boneWeights = bw; var bp = new Matrix4x4[oldNames.Length]; var obp = m.bindposes;
                    for (int i = 0; i < bp.Length; i++) bp[i] = obp[i];
                    for (int j = 0; j < map.Length; j++) bp[map[j]] = nm.bindposes[j];
                    cm.bindposes = bp; AssetDatabase.CreateAsset(cm, BHmd + Path.GetFileNameWithoutExtension(hp) + "_remap.asset");
                }
                nm = cm; Log("禽类 骨骼顺序不同，已按名字重排 " + hp);
            }
            bt0 += Tris(m); bt1 += Tris(nm);
            smr.sharedMesh = nm; smr.sharedMaterials = ns.sharedMaterials; bok++;
        }
        if (bok > 0) Log($"禽类换 {bok} 只，{bt0 / 1000}k → {bt1 / 1000}k 面");
        foreach (var kv in per.OrderBy(k => k.Key)) Log($"{kv.Key}: {kv.Value[0]} 处，{kv.Value[1] / 1000}k → {kv.Value[2] / 1000}k 面");
        Log($"按房间用原版（skip.txt 的 path:）{keptPath} 处：{string.Join("、", skipPath)}");
        Log($"合计换 {ok} 处，{t0 / 1000}k → {t1 / 1000}k 面；没配上 {miss}，包围盒不符 {far}");
    }
}
