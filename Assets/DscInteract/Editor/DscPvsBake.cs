// 头显预览（12-16）：按格预计算可见集（cell PVS，Teller & Séquin 1991 一类做法），只在预览副本里烘，原场景不动。
//   1) 收管辖件：活动、启用的 MeshRenderer；不收狗/鸡鸭/交互道具/提示框/时刻卡/甲板海景/相机/实地模式件、半透明和镂空材质件（这些一直照旧）。
//   2) 临时给每个管辖件建一个只在空层上的 MeshCollider 替身（不碰原物体），烘完删掉。
//   3) 分格：cell 米平面网格，有地面的列一个格；地面 = 建筑的朝上面（-3～2.5 m，楼板叠层 0.35 m 内算一层），眼高范围 = 最低地面 +0.3 ～ 最高地面 +2.6 m。
//   4) 每格 3×3 个点 × 各层地面 × 眼高 1.2/1.6/1.9 m（点在实体里面的跳过），每点按斐波那契球面打 rays 条射线；站位眼睛点加打 4 倍。
//      打中家具任一部件整件算可见（按 宗祠摆放_1213/房间/物件 这一级）；格子包围盒外扩 2 m 内的件全算可见；最后并上相邻 8 列的格。
//   5) 检查：17 站 × 4 方向，开 / 关可见集各渲一张做差；差的像素往回打射线，找出被藏掉的件补进那一格，再查一遍，写 pvs_check.txt。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Dsc.Interact;
using Object = UnityEngine.Object;

public static class DscPvsBake
{
    public const float Cell = 2.5f;
    const int Rays = 4000;
    static readonly float[] EyeH = { 1.2f, 1.6f, 1.9f };
    static readonly string[] SkipNames = { "正门鸡鸭群", "公鸡", "互动狗", "Field", "线稿祠堂道具" };
    public static string[] SkipTypes = { "BirdBrain", "BirdRig", "DogBrain", "FieldMode", "DscStoryMoments", "DscSeaDeck", "TempleVR" };
    public static string[] SkipNamespaces = { "Dsc.Interact", "Dsc.Birds", "Dsc.Dog", "Dsc.Tour" };
    const string Dir = @"C:\dsc_work\interact1216\pvs";
    static void Log(string s) { Debug.Log("HMDPACK PVS " + s); if (W != null) { W.WriteLine(s); W.Flush(); } }
    static StreamWriter W;
    static string PathOf(Transform t) { var n = t.name; for (var x = t.parent; x; x = x.parent) n = x.name + "/" + n; return n; }

    static long Tri(Renderer r)
    {
        var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return 0;
        long n = 0; var m = mf.sharedMesh; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3; return n;
    }

    static bool Skip(Renderer r, HashSet<Transform> skipRoots)
    {
        if (!(r is MeshRenderer) || !r.enabled || !r.gameObject.activeInHierarchy) return true;
        var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return true;
        // 墨线（线框网格）细到射线打不中：不归可见集管，一直照旧
        if (r.name.StartsWith(LinePrefix)) return false;   // 墨线切块：归可见集管（按射线落点所在的块判可见）
        if (r.name.StartsWith("lines_") || Enumerable.Range(0, mf.sharedMesh.subMeshCount).Any(i => mf.sharedMesh.GetTopology(i) != MeshTopology.Triangles)) return true;
        if (r.GetComponent<TextMesh>()) return true;
        if (r.sharedMaterials.Any(m => !m || m.renderQueue >= 2450)) return true;   // 半透明 / 镂空：射线会挡住后面其实看得见的东西
        for (var t = r.transform; t; t = t.parent)
        {
            if (skipRoots.Contains(t)) return true;
            var n = t.name; if (SkipNames.Any(k => n.StartsWith(k))) return true;
            foreach (var mb in t.GetComponents<MonoBehaviour>())
            {
                if (!mb) continue; var ty = mb.GetType();
                if (SkipTypes.Contains(ty.Name) || (ty.Namespace != null && SkipNamespaces.Contains(ty.Namespace))) return true;
            }
        }
        return false;
    }

    // 家具按摆放根物体整件算：宗祠摆放_1213/房间/物件
    static Transform GroupOf(Transform t)
    {
        var chain = new List<Transform>(); for (var x = t; x; x = x.parent) chain.Add(x);
        chain.Reverse();
        if (chain.Count >= 3 && chain[0].name.StartsWith("宗祠摆放")) return chain[2];
        return t;
    }

    static int FreeLayer()
    {
        var used = new HashSet<int>(Object.FindObjectsOfType<GameObject>(true).Select(g => g.layer));
        for (int l = 31; l >= 8; l--) if (string.IsNullOrEmpty(LayerMask.LayerToName(l)) && !used.Contains(l)) return l;
        throw new Exception("没有空层给可见集射线用");
    }

    static Vector3[] Fib(int n)
    {
        var d = new Vector3[n]; float g = Mathf.PI * (3f - Mathf.Sqrt(5f));
        for (int i = 0; i < n; i++) { float y = 1f - 2f * (i + 0.5f) / n, r = Mathf.Sqrt(1f - y * y), a = g * i; d[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
        return d;
    }

    public static DscPvs Bake(UnityEngine.SceneManagement.Scene sc, TempleVR vr, DscStoryMoments story, List<Vector3> stPos, List<float> stFace, List<int> moms, List<string> ids)
    {
        if (Directory.Exists(Dir)) Directory.Delete(Dir, true); Directory.CreateDirectory(Dir);
        W = new StreamWriter(Path.Combine(Dir, "pvs_check.txt"), false, new System.Text.UTF8Encoding(false));
        var t0 = DateTime.Now;
        var deck = Object.FindObjectOfType<DscSeaDeck>(true);
        var skipRoots = new HashSet<Transform>();
        if (vr) skipRoots.Add(vr.transform.root);
        if (deck && deck.deckRoot) skipRoots.Add(deck.deckRoot.transform);
        if (story) { skipRoots.Add(story.transform); if (story.dog) skipRoots.Add(story.dog.transform); if (story.labelPanel) skipRoots.Add(story.labelPanel); if (story.card) skipRoots.Add(story.card); if (story.fade) skipRoots.Add(story.fade); }

        SplitLines(sc);
        var all = sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false)).ToArray();
        var rends = all.Where(r => !Skip(r, skipRoots)).ToArray();
        var idx = new Dictionary<Renderer, int>(); for (int i = 0; i < rends.Length; i++) idx[rends[i]] = i;
        var tris = rends.Select(r => (int)Tri(r)).ToArray();
        var skipped = all.Where(r => r.enabled && !idx.ContainsKey(r)).ToArray();
        Log($"管辖 {rends.Length} 个 renderer（{tris.Sum(x => (long)x) / 1000}k 三角）；不管的 {skipped.Length} 个（{skipped.Sum(r => Tri(r)) / 1000}k 三角）");
        foreach (var g in skipped.GroupBy(r => r.transform.root.name).OrderByDescending(g => g.Count()).Take(15)) Log($"  不管：根 {g.Key} × {g.Count()}");

        // 分组：家具整件
        var grpOf = new int[rends.Length]; var grpMembers = new List<List<int>>(); var gmap = new Dictionary<Transform, int>();
        for (int i = 0; i < rends.Length; i++)
        {
            var g = GroupOf(rends[i].transform);
            if (!gmap.TryGetValue(g, out var gi)) { gi = grpMembers.Count; gmap[g] = gi; grpMembers.Add(new List<int>()); }
            grpOf[i] = gi; grpMembers[gi].Add(i);
        }
        bool[] isFurn = rends.Select(r => GroupOf(r.transform) != r.transform || PathOf(r.transform).StartsWith("宗祠摆放")).ToArray();
        bool[] isLine = rends.Select(r => r.name.StartsWith(LinePrefix)).ToArray();
        var lineByKey = new Dictionary<Vector3Int, List<int>>();
        for (int i = 0; i < rends.Length; i++) if (isLine[i]) { var k = LineKeyOf(rends[i].name); if (!lineByKey.TryGetValue(k, out var l)) lineByKey[k] = l = new List<int>(); l.Add(i); }
        Log($"墨线块 {isLine.Count(x => x)} 个（{lineByKey.Count} 个 {LineChunk} m 方块）");

        // 射线替身
        int layer = FreeLayer(); int mask = 1 << layer;
        var holder = new GameObject("_pvs_colliders"); holder.layer = layer;
        var colTo = new Dictionary<int, int>();
        for (int i = 0; i < rends.Length; i++)
        {
            if (isLine[i]) continue;   // 墨线不挡视线
            var mf = rends[i].GetComponent<MeshFilter>();
            var go = new GameObject("c" + i) { layer = layer }; go.transform.SetParent(holder.transform, false);
            var tr = rends[i].transform; go.transform.SetPositionAndRotation(tr.position, tr.rotation); go.transform.localScale = tr.lossyScale;
            try { var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; colTo[mc.GetInstanceID()] = i; }
            catch (Exception e) { Log("替身失败 " + PathOf(tr) + " " + e.Message); }
        }
        Physics.SyncTransforms();
        Log($"射线替身 {colTo.Count} 个，层 {layer}，用时 {(DateTime.Now - t0).TotalSeconds:F0} s");

        try
        {
            // 范围
            // 网格只盖宗祠摆放（宗祠、花园、门外街口）外扩 10 m；外面的街区远景、超大墨线不分格（相机到那里就全开）
            var b = rends.Where(r => PathOf(r.transform).StartsWith("宗祠摆放") && r.bounds.size.magnitude < 60f).Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            b.Expand(new Vector3(20f, 0f, 20f));
            var origin = new Vector3(Mathf.Floor(b.min.x / Cell) * Cell, 0, Mathf.Floor(b.min.z / Cell) * Cell);
            int nx = Mathf.CeilToInt((b.max.x - origin.x) / Cell), nz = Mathf.CeilToInt((b.max.z - origin.z) / Cell);
            Log($"网格 {nx}×{nz}，原点 {origin.ToString("F1")}，范围 {b.min.ToString("F1")}～{b.max.ToString("F1")}");

            // 找可走面
            var floors = new List<float>[nx * nz];
            var qpFront = new QueryParameters(mask, false, QueryTriggerInteraction.Ignore, false);
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    var fl = new List<float>();
                    foreach (var f in new[] { (0.5f, 0.5f), (0.17f, 0.17f), (0.5f, 0.17f), (0.83f, 0.17f), (0.17f, 0.5f), (0.83f, 0.5f), (0.17f, 0.83f), (0.5f, 0.83f), (0.83f, 0.83f) })
                    {
                        var top = new Vector3(origin.x + (ix + f.Item1) * Cell, 30f, origin.z + (iz + f.Item2) * Cell);
                        foreach (var h in Physics.RaycastAll(top, Vector3.down, 40f, mask, QueryTriggerInteraction.Ignore))
                        {
                            if (h.normal.y < 0.7f || h.point.y < -3f || h.point.y > 2.5f) continue;
                            if (!colTo.TryGetValue(h.collider.GetInstanceID(), out var ri) || isFurn[ri]) continue;
                            if (!fl.Any(y => Mathf.Abs(y - h.point.y) < 0.35f)) fl.Add(h.point.y);
                        }
                    }
                    floors[ix + iz * nx] = fl.OrderBy(y => y).ToList();
                }
            // 站位所在列：站位地面也算一层（台基、戏台这类采样点没打到的）
            foreach (var sp in stPos) { int ix0 = Mathf.FloorToInt((sp.x - origin.x) / Cell), iz0 = Mathf.FloorToInt((sp.z - origin.z) / Cell); if (ix0 >= 0 && iz0 >= 0 && ix0 < nx && iz0 < nz) { var fl = floors[ix0 + iz0 * nx]; if (!fl.Any(y => Mathf.Abs(y - sp.y) < 0.35f)) { fl.Add(sp.y); fl.Sort(); } } }
            foreach (var e in stPos.Select(p => p + Vector3.up * 1.6f)) { int ix0 = Mathf.FloorToInt((e.x - origin.x) / Cell), iz0 = Mathf.FloorToInt((e.z - origin.z) / Cell); if (ix0 >= 0 && iz0 >= 0 && ix0 < nx && iz0 < nz) Log($"  列 {ix0},{iz0} 地面 [{string.Join(",", floors[ix0 + iz0 * nx].Select(y => y.ToString("F2")))}] 眼睛 y {e.y:F2}"); }
            var colStart = new int[nx * nz]; var colCount = new int[nx * nz]; var cy0 = new List<float>(); var cy1 = new List<float>(); var cfloor = new List<float>(); var ccol = new List<int>();
            for (int c = 0; c < nx * nz; c++)
            {
                colStart[c] = cy0.Count; colCount[c] = floors[c].Count > 0 ? 1 : 0;
                if (floors[c].Count > 0) { cy0.Add(floors[c].Min() + 0.3f); cy1.Add(floors[c].Max() + 2.6f); cfloor.Add(floors[c].Min()); ccol.Add(c); }
            }
            int nc = cy0.Count, words = (rends.Length + 63) / 64;
            Log($"格 {nc} 个（有地面的列 {colCount.Count(x => x > 0)}）");
            var bits = new ulong[nc * words];
            void Mark(int k, int ri) { foreach (var m in grpMembers[grpOf[ri]]) bits[k * words + (m >> 6)] |= 1UL << (m & 63); }

            // 站位眼睛点归到格
            var pvs = new GameObject("PVS可见集").AddComponent<DscPvs>();
            pvs.vr = vr; pvs.deck = deck; pvs.rends = rends; pvs.tris = tris; pvs.origin = origin; pvs.cell = Cell; pvs.nx = nx; pvs.nz = nz;
            pvs.colStart = colStart; pvs.colCount = colCount; pvs.cy0 = cy0.ToArray(); pvs.cy1 = cy1.ToArray(); pvs.words = words; pvs.bits = bits;
            var extra = new Dictionary<int, List<Vector3>>();
            for (int i = 0; i < stPos.Count; i++)
            {
                var e = stPos[i] + Vector3.up * 1.6f; int k = pvs.CellAt(e);
                Log($"站 {i + 1} {ids[i]} 眼睛 {e.ToString("F2")} → 格 {k}");
                if (k < 0)
                    foreach (var h in Physics.RaycastAll(e + Vector3.up * 20f, Vector3.down, 40f, mask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                    {
                        bool known = colTo.TryGetValue(h.collider.GetInstanceID(), out var ri);
                        var ups = Physics.RaycastAll(h.point + Vector3.up * 0.05f, Vector3.up, 1.5f, mask, QueryTriggerInteraction.Ignore);
                        Log($"    往下：y {h.point.y:F2} 法线y {h.normal.y:F2} {(known ? (isFurn[ri] ? "家具 " : "建筑 ") + PathOf(rends[ri].transform) : "?")}；上方 1.5 m：" + string.Join("，", ups.Select(u => $"{u.point.y:F2} {u.collider.name}")));
                    }
                if (k >= 0) { if (!extra.TryGetValue(k, out var l)) extra[k] = l = new List<Vector3>(); l.Add(e); }
            }

            // 打射线
            var dirs = Fib(Rays); var dirs4 = Fib(Rays * 4);
            long nRay = 0; int skipPts = 0;
            for (int k = 0; k < nc; k++)
            {
                int c = ccol[k], ix = c % nx, iz = c / nx;
                var pts = new List<Vector3>();
                foreach (var f in floors[c].Take(4))
                foreach (var fx in new[] { 0.17f, 0.5f, 0.83f })
                    foreach (var fz in new[] { 0.17f, 0.5f, 0.83f })
                        foreach (var eh in EyeH)
                        {
                            var p = new Vector3(origin.x + (ix + fx) * Cell, f + eh, origin.z + (iz + fz) * Cell);
                            // 地面要在这一层（不是落在别的高度上）且点不在实体里（6 向射线有 ≥4 条先打到背面）
                            if (!Physics.Raycast(p, Vector3.down, out var dn, eh + 0.6f, mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(dn.point.y - f) > 0.45f) { skipPts++; continue; }
                            int inside = 0;
                            Physics.queriesHitBackfaces = true;
                            foreach (var ax in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                                if (Physics.Raycast(p, ax, out var hb, 60f, mask, QueryTriggerInteraction.Ignore) && Vector3.Dot(hb.normal, ax) > 0f) inside++;
                            Physics.queriesHitBackfaces = false;
                            if (inside >= 4) { skipPts++; continue; }
                            pts.Add(p);
                        }
                var heavy = extra.TryGetValue(k, out var ex) ? ex : new List<Vector3>();
                int total = pts.Count * dirs.Length + heavy.Count * dirs4.Length;
                if (total > 0)
                {
                    var cmds = new NativeArray<RaycastCommand>(total, Allocator.TempJob); var hits = new NativeArray<RaycastHit>(total, Allocator.TempJob);
                    int q = 0;
                    foreach (var p in pts) foreach (var d in dirs) cmds[q++] = new RaycastCommand(p, d, qpFront, 400f);
                    foreach (var p in heavy) foreach (var d in dirs4) cmds[q++] = new RaycastCommand(p, d, qpFront, 400f);
                    RaycastCommand.ScheduleBatch(cmds, hits, 256, 1).Complete();
                    var lineSeen = new HashSet<Vector3Int>();
                    for (int i = 0; i < total; i++)
                    {
                        var col = hits[i].collider; if (!col || !colTo.TryGetValue(col.GetInstanceID(), out var ri)) continue;
                        Mark(k, ri);
                        if (!isFurn[ri]) foreach (var lk in LineKeysNear(hits[i].point)) if (lineSeen.Add(lk) && lineByKey.TryGetValue(lk, out var lc)) foreach (var li in lc) Mark(k, li);
                    }
                    cmds.Dispose(); hits.Dispose(); nRay += total;
                }
                // 格子外扩 2 m 内一律可见
                var cb = new Bounds(new Vector3(origin.x + (ix + 0.5f) * Cell, (cy0[k] + cy1[k]) * 0.5f, origin.z + (iz + 0.5f) * Cell), new Vector3(Cell + 4f, cy1[k] - cy0[k] + 4f, Cell + 4f));
                for (int i = 0; i < rends.Length; i++) if (rends[i].bounds.Intersects(cb)) Mark(k, i);
            }
            Log($"射线 {nRay / 1000000.0:F1} M 条，跳过实体内/不在本层的采样点 {skipPts}，用时 {(DateTime.Now - t0).TotalSeconds:F0} s");

            // 并上相邻 8 列
            var merged = (ulong[])bits.Clone();
            for (int k = 0; k < nc; k++)
            {
                int c = ccol[k], ix = c % nx, iz = c / nx;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int jx = ix + dx, jz = iz + dz; if ((dx == 0 && dz == 0) || jx < 0 || jz < 0 || jx >= nx || jz >= nz) continue;
                        int cj = jx + jz * nx;
                        for (int kk = colStart[cj]; kk < colStart[cj] + colCount[cj]; kk++)
                            for (int w = 0; w < words; w++) merged[k * words + w] |= bits[kk * words + w];
                    }
            }
            pvs.bits = merged;
            Stats(pvs, nc, words, tris);

            // 检查 + 补漏（两轮）
            for (int round = 1; round <= 2; round++)
            {
                int fixedN = Check(pvs, story, deck, stPos, stFace, moms, ids, colTo, mask, round);
                if (fixedN == 0) break;
            }
            EditorUtility.SetDirty(pvs);
            Log($"可见集完成，总用时 {(DateTime.Now - t0).TotalMinutes:F1} 分");
            return pvs;
        }
        finally
        {
            Object.DestroyImmediate(holder);
            foreach (var r in rends) if (r) r.forceRenderingOff = false;
            W.Close(); W = null;
        }
    }

    // 远处树低模接进可见集：低模 renderer 追加到管辖表末尾，每格可见位抄它对应的原件；运行时 DscPvs 按距离二选一
    public static void AppendTreeLod(DscPvs pvs, List<Renderer> hi, List<Renderer> lo)
    {
        int n0 = pvs.rends.Length, w0 = pvs.words, nc = pvs.bits.Length / w0;
        var hiIdx = hi.Select(r => Array.IndexOf(pvs.rends, r)).ToArray();
        var rends = pvs.rends.Concat(lo).ToArray(); int words = (rends.Length + 63) / 64;
        var bits = new ulong[nc * words];
        for (int k = 0; k < nc; k++)
        {
            Array.Copy(pvs.bits, k * w0, bits, k * words, w0);
            for (int j = 0; j < lo.Count; j++)
            {
                int h = hiIdx[j]; bool v = h < 0 || (pvs.bits[k * w0 + (h >> 6)] & (1UL << (h & 63))) != 0;
                if (v) { int i = n0 + j; bits[k * words + (i >> 6)] |= 1UL << (i & 63); }
            }
        }
        pvs.rends = rends; pvs.words = words; pvs.bits = bits;
        pvs.tris = pvs.tris.Concat(lo.Select(r => (int)Tri(r))).ToArray();
        pvs.lodHi = hiIdx; pvs.lodLo = Enumerable.Range(n0, lo.Count).ToArray(); pvs.lodB = hi.Select(r => r.bounds).ToArray();
        foreach (var r in lo) { r.gameObject.SetActive(true); r.forceRenderingOff = true; }
        EditorUtility.SetDirty(pvs);
        Debug.Log($"HMDPACK PVS 远处树低模接进可见集：{lo.Count} 对（原件不在管辖表的 {hiIdx.Count(x => x < 0)} 个，按一直可见处理），近处界线 {pvs.lodNear} m");
    }

    // 派生件（合并副本）接进可见集：追加到管辖表末尾，每格可见位 = 组成它的原件可见位的并集
    public static void AppendDerived(DscPvs pvs, List<Renderer> add, List<int[]> src)
    {
        int n0 = pvs.rends.Length, w0 = pvs.words, nc = pvs.bits.Length / w0;
        var rends = pvs.rends.Concat(add).ToArray(); int words = (rends.Length + 63) / 64;
        var bits = new ulong[nc * words];
        for (int k = 0; k < nc; k++)
        {
            Array.Copy(pvs.bits, k * w0, bits, k * words, w0);
            for (int j = 0; j < add.Count; j++)
                if (src[j].Any(h => (pvs.bits[k * w0 + (h >> 6)] & (1UL << (h & 63))) != 0)) { int i = n0 + j; bits[k * words + (i >> 6)] |= 1UL << (i & 63); }
        }
        pvs.rends = rends; pvs.words = words; pvs.bits = bits;
        pvs.tris = pvs.tris.Concat(add.Select(r => (int)Tri(r))).ToArray();
        EditorUtility.SetDirty(pvs);
    }

    static void Stats(DscPvs pvs, int nc, int words, int[] tris)
    {
        long sumT = 0, maxT = 0; int sumN = 0;
        for (int k = 0; k < nc; k++)
        {
            long t = 0; int n = 0;
            for (int i = 0; i < pvs.rends.Length; i++) if ((pvs.bits[k * words + (i >> 6)] & (1UL << (i & 63))) != 0) { n++; t += tris[i]; }
            sumT += t; sumN += n; maxT = Math.Max(maxT, t);
        }
        Log($"每格平均可见 {sumN / Math.Max(1, nc)} 个 renderer / {sumT / Math.Max(1, nc) / 1000}k 三角，最多 {maxT / 1000}k（全部 {tris.Sum(x => (long)x) / 1000}k）");
    }

    // 17 站 × 4 方向，开 / 关可见集各渲一张，差的像素往回打射线找被藏掉的件，补进那一格（补的是整件，并给相邻格也补上）
    static int Check(DscPvs pvs, DscStoryMoments story, DscSeaDeck deck, List<Vector3> stPos, List<float> stFace, List<int> moms, List<string> ids, Dictionary<int, int> colTo, int mask, int round)
    {
        const int Wd = 640, Ht = 640;
        var go = new GameObject("_pvs_cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 100f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.clearFlags = CameraClearFlags.Skybox; cam.stereoTargetEye = StereoTargetEyeMask.None; cam.useOcclusionCulling = true;
        var rt = new RenderTexture(Wd, Ht, 24, RenderTextureFormat.ARGB32); rt.Create();
        Color32[] Shot()
        {
            RenderPipeline.SubmitRenderRequest(cam, new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(Wd, Ht, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, Wd, Ht), 0, 0); tex.Apply(); RenderTexture.active = old;
            var px = tex.GetPixels32(); Object.DestroyImmediate(tex); return px;
        }
        string[] dn = { "正前", "右", "后", "左" };
        var lineIdx = new Dictionary<Vector3Int, List<int>>();
        for (int i = 0; i < pvs.rends.Length; i++) if (pvs.rends[i] && pvs.rends[i].name.StartsWith(LinePrefix)) { var lk = LineKeyOf(pvs.rends[i].name); if (!lineIdx.TryGetValue(lk, out var l)) lineIdx[lk] = l = new List<int>(); l.Add(i); }
        var sun = RenderSettings.sun ? RenderSettings.sun : Object.FindObjectsOfType<Light>().FirstOrDefault(l => l.type == LightType.Directional && l.isActiveAndEnabled);
        int fixedN = 0, bad = 0; var done = new HashSet<string>();
        Log($"—— 第 {round} 轮检查 ——");
        for (int i = 0; i < stPos.Count; i++)
        {
            if (!done.Add(ids[i] + "|" + moms[i])) continue;
            if (story) story.ApplyMoment(moms[i]);
            var e = stPos[i] + Vector3.up * 1.6f;
            bool onDeck = deck && e.x > deck.min.x && e.x < deck.max.x && e.z > deck.min.y && e.z < deck.max.y && e.y > deck.yMin && e.y < deck.yMax;
            if (onDeck) { Log($"站 {i + 1} {ids[i]} 甲板：可见集旁路，不查"); continue; }
            int k = pvs.CellAt(e);
            if (k < 0) { Log($"站 {i + 1} {ids[i]} 不在任何格里：全开，不查"); continue; }
            for (int d = 0; d < 4; d++)
            {
                go.transform.position = e; go.transform.rotation = Quaternion.Euler(d == 0 ? 8f : 4f, stFace[i] + 90f * d, 0f);
                pvs.Apply(-1); var a = Shot();
                pvs.Apply(k); var p = Shot();
                int diff = 0; var missPx = new List<int>();
                for (int j = 0; j < a.Length; j++)
                {
                    int dv = Math.Max(Math.Abs(a[j].r - p[j].r), Math.Max(Math.Abs(a[j].g - p[j].g), Math.Abs(a[j].b - p[j].b)));
                    if (dv > 24) { diff++; if (missPx.Count < 4000) missPx.Add(j); }
                }
                var vis = 0; long vt = 0; for (int r = 0; r < pvs.rends.Length; r++) if ((pvs.bits[k * pvs.words + (r >> 6)] & (1UL << (r & 63))) != 0) { vis++; vt += pvs.tris[r]; }
                string line = $"站 {i + 1:00} {ids[i]} {dn[d]} 格 {k} 可见 {vis}/{pvs.rends.Length} {vt / 1000}k 三角，差异像素 {diff}（{100.0 * diff / a.Length:F2}%）";
                if (diff > 0)
                {
                    // 往回打射线：差的像素第一下打到的、而且在这格被藏掉的件
                    var miss = new Dictionary<int, int>(); var shadowN = new HashSet<int>();
                    foreach (var j in missPx.Where((x, n) => n % Math.Max(1, missPx.Count / 600) == 0))
                    {
                        var ray = cam.ViewportPointToRay(new Vector3((j % Wd + 0.5f) / Wd, (j / Wd + 0.5f) / Ht, 0));
                        if (!Physics.Raycast(ray, out var h, 300f, mask, QueryTriggerInteraction.Ignore) || !colTo.TryGetValue(h.collider.GetInstanceID(), out var ri)) continue;
                        if (!Vis(pvs, k, ri)) { miss[ri] = miss.TryGetValue(ri, out var c) ? c + 1 : 1; continue; }
                        // 打到的件看得见：差可能在它上面的墨线块
                        foreach (var lk in LineKeysNear(h.point)) if (lineIdx.TryGetValue(lk, out var lc)) foreach (var li in lc) if (!Vis(pvs, k, li)) miss[li] = miss.TryGetValue(li, out var c3) ? c3 + 1 : 1;
                        // 打到的件本来就看得见：差在影子上 → 往太阳方向找投影的、被藏掉的件
                        if (sun && Physics.Raycast(h.point + h.normal * 0.02f, -sun.transform.forward, out var hs, 200f, mask, QueryTriggerInteraction.Ignore)
                            && colTo.TryGetValue(hs.collider.GetInstanceID(), out var si) && !Vis(pvs, k, si)) { miss[si] = miss.TryGetValue(si, out var c2) ? c2 + 1 : 1; shadowN.Add(si); }
                    }
                    if (miss.Count > 0)
                    {
                        bad++;
                        line += "；漏了 " + string.Join("、", miss.OrderByDescending(m => m.Value).Select(m => PathOf(pvs.rends[m.Key].transform) + (shadowN.Contains(m.Key) ? "（影子）" : "") + "×" + m.Value));
                        foreach (var ri in miss.Keys) { AddWithGroup(pvs, k, ri); fixedN++; }
                    }
                    if (diff > 300) SaveDiff(a, p, Wd, Ht, $"r{round}_{i + 1:00}_{ids[i]}_{dn[d]}");
                }
                Log(line);
            }
        }
        pvs.Apply(-1);
        rt.Release(); Object.DestroyImmediate(go);
        Log($"第 {round} 轮：有漏件的画面 {bad} 个，补进 {fixedN} 件");
        return fixedN;
    }

    static bool Vis(DscPvs pvs, int k, int i) => (pvs.bits[k * pvs.words + (i >> 6)] & (1UL << (i & 63))) != 0;

    static void AddWithGroup(DscPvs pvs, int k, int ri)
    {
        var g = GroupOf(pvs.rends[ri].transform);
        int c = -1; for (int cc = 0; cc < pvs.colStart.Length; cc++) if (k >= pvs.colStart[cc] && k < pvs.colStart[cc] + pvs.colCount[cc]) { c = cc; break; }
        int ix = c % pvs.nx, iz = c / pvs.nx;
        for (int i = 0; i < pvs.rends.Length; i++)
        {
            if (GroupOf(pvs.rends[i].transform) != g) continue;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int jx = ix + dx, jz = iz + dz; if (jx < 0 || jz < 0 || jx >= pvs.nx || jz >= pvs.nz) continue;
                    int cj = jx + jz * pvs.nx;
                    for (int kk = pvs.colStart[cj]; kk < pvs.colStart[cj] + pvs.colCount[cj]; kk++) pvs.bits[kk * pvs.words + (i >> 6)] |= 1UL << (i & 63);
                }
        }
    }

    static void SaveDiff(Color32[] a, Color32[] p, int w, int h, string name)
    {
        var t = new Texture2D(w * 3, h, TextureFormat.RGB24, false);
        var o = new Color32[w * 3 * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int j = y * w + x; var A = a[j]; var P = p[j];
                int dv = Math.Max(Math.Abs(A.r - P.r), Math.Max(Math.Abs(A.g - P.g), Math.Abs(A.b - P.b)));
                o[y * w * 3 + x] = A; o[y * w * 3 + w + x] = P; o[y * w * 3 + 2 * w + x] = dv > 24 ? new Color32(255, 0, 0, 255) : new Color32((byte)(A.r / 3), (byte)(A.g / 3), (byte)(A.b / 3), 255);
            }
        t.SetPixels32(o); t.Apply();
        File.WriteAllBytes(Path.Combine(Dir, name + ".jpg"), t.EncodeToJPG(85)); Object.DestroyImmediate(t);
    }

    // ---------------- 墨线切块 ----------------
    // 墨线网格（lines_*，含 300 m 的超大墨线）按 LineChunk 米的世界方块切成小块网格（存预览目录），原墨线 renderer 关掉；
    // 每块名字 lnc_<ix>_<iy>_<iz>_<原名>，可见性 = 这一格的射线在这个方块（外扩 0.5 m）里打到过建筑面
    public const float LineChunk = 10f;
    public const string LinePrefix = "lnc_";
    const string LineDir = "Assets/Temple/HmdPreview/lines";

    static Vector3Int LineKeyOf(string name)
    {
        var p = name.Substring(LinePrefix.Length).Split('_');
        return new Vector3Int(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]));
    }

    static IEnumerable<Vector3Int> LineKeysNear(Vector3 p)
    {
        const float m = 0.5f;
        var f = p / LineChunk; var k = new Vector3Int(Mathf.FloorToInt(f.x), Mathf.FloorToInt(f.y), Mathf.FloorToInt(f.z));
        yield return k;
        int ox = (f.x - k.x) * LineChunk < m ? -1 : (f.x - k.x) * LineChunk > LineChunk - m ? 1 : 0;
        int oy = (f.y - k.y) * LineChunk < m ? -1 : (f.y - k.y) * LineChunk > LineChunk - m ? 1 : 0;
        int oz = (f.z - k.z) * LineChunk < m ? -1 : (f.z - k.z) * LineChunk > LineChunk - m ? 1 : 0;
        if (ox != 0) yield return k + new Vector3Int(ox, 0, 0);
        if (oy != 0) yield return k + new Vector3Int(0, oy, 0);
        if (oz != 0) yield return k + new Vector3Int(0, 0, oz);
        if (ox != 0 && oy != 0) yield return k + new Vector3Int(ox, oy, 0);
        if (ox != 0 && oz != 0) yield return k + new Vector3Int(ox, 0, oz);
        if (oy != 0 && oz != 0) yield return k + new Vector3Int(0, oy, oz);
        if (ox != 0 && oy != 0 && oz != 0) yield return k + new Vector3Int(ox, oy, oz);
    }

    static void SplitLines(UnityEngine.SceneManagement.Scene sc)
    {
        if (AssetDatabase.IsValidFolder(LineDir)) AssetDatabase.DeleteAsset(LineDir);   // 上一次切的块整个清掉重来
        AssetDatabase.CreateFolder("Assets/Temple/HmdPreview", "lines");
        var src = sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(false)).Where(r => r.enabled && r.name.StartsWith("lines_")).ToArray();
        int nChunk = 0, nSrc = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var r in src)
            {
                var mf = r.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null; if (!m) continue;
                var l2w = r.transform.localToWorldMatrix;
                var v = m.vertices; var nrm = m.normals; var col = m.colors32; var tan = m.tangents;
                var uvs = new List<Vector4>[4]; for (int c = 0; c < 4; c++) { uvs[c] = new List<Vector4>(); m.GetUVs(c, uvs[c]); }
                var buckets = new Dictionary<Vector3Int, List<int>[]>(); var topo = new MeshTopology[m.subMeshCount];
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    topo[s] = m.GetTopology(s); int step = topo[s] == MeshTopology.Lines ? 2 : topo[s] == MeshTopology.Triangles ? 3 : topo[s] == MeshTopology.Quads ? 4 : 1;
                    var ix = m.GetIndices(s);
                    for (int i = 0; i + step <= ix.Length; i += step)
                    {
                        var c = Vector3.zero; for (int j = 0; j < step; j++) c += v[ix[i + j]]; c /= step;
                        var w = l2w.MultiplyPoint3x4(c) / LineChunk; var key = new Vector3Int(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y), Mathf.FloorToInt(w.z));
                        if (!buckets.TryGetValue(key, out var arr)) buckets[key] = arr = new List<int>[m.subMeshCount];
                        (arr[s] ?? (arr[s] = new List<int>())).AddRange(new ArraySegment<int>(ix, i, step));
                    }
                }
                var mats = r.sharedMaterials;
                foreach (var kv in buckets)
                {
                    var remap = new Dictionary<int, int>(); var used = new List<int>();
                    var subs = Enumerable.Range(0, m.subMeshCount).Where(s => kv.Value[s] != null).ToArray();
                    var subIdx = subs.Select(s => kv.Value[s].Select(o => { if (!remap.TryGetValue(o, out var nI)) { nI = used.Count; remap[o] = nI; used.Add(o); } return nI; }).ToArray()).ToArray();
                    var cname = $"{LinePrefix}{kv.Key.x}_{kv.Key.y}_{kv.Key.z}_{r.name}";
                    var cm = new Mesh { name = cname };
                    if (used.Count > 65000) cm.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    cm.SetVertices(used.Select(o => v[o]).ToList());
                    if (nrm != null && nrm.Length == v.Length) cm.SetNormals(used.Select(o => nrm[o]).ToList());
                    if (tan != null && tan.Length == v.Length) cm.SetTangents(used.Select(o => tan[o]).ToList());
                    if (col != null && col.Length == v.Length) cm.SetColors(used.Select(o => col[o]).ToList());
                    for (int c = 0; c < 4; c++) if (uvs[c].Count == v.Length) cm.SetUVs(c, used.Select(o => uvs[c][o]).ToList());
                    cm.subMeshCount = subs.Length;
                    for (int j = 0; j < subs.Length; j++) cm.SetIndices(subIdx[j], topo[subs[j]], j);
                    cm.RecalculateBounds();
                    AssetDatabase.CreateAsset(cm, $"{LineDir}/{nChunk}.asset");
                    var go = new GameObject(cname) { layer = r.gameObject.layer };   // CreateAsset 会把网格改名成文件名，GO 名用事先拼好的
                    go.transform.SetParent(r.transform.parent, false);
                    go.transform.localPosition = r.transform.localPosition; go.transform.localRotation = r.transform.localRotation; go.transform.localScale = r.transform.localScale;
                    GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(r.gameObject));
                    go.AddComponent<MeshFilter>().sharedMesh = cm;
                    var nr = go.AddComponent<MeshRenderer>();
                    nr.sharedMaterials = subs.Select(s => s < mats.Length ? mats[s] : mats.LastOrDefault()).ToArray();
                    nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows; nr.lightProbeUsage = r.lightProbeUsage; nr.reflectionProbeUsage = r.reflectionProbeUsage;
                    nr.sortingLayerID = r.sortingLayerID; nr.sortingOrder = r.sortingOrder; nr.allowOcclusionWhenDynamic = r.allowOcclusionWhenDynamic;
                    nChunk++;
                }
                // 原墨线 renderer 删掉（预览副本）：只关 enabled 不行，TempleVR.Refresh 会把 lines_* 全部重新打开，跟切块叠着画
                Object.DestroyImmediate(r); nSrc++;
            }
        }
        finally { AssetDatabase.StopAssetEditing(); AssetDatabase.SaveAssets(); }
        Log($"墨线切块：{nSrc} 个墨线网格 → {nChunk} 块（{LineChunk} m 方块），原墨线 renderer 删掉");
    }
}
