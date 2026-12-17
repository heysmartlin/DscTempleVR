// 12-17 头显预览：用户定「狗婚嫁之后才出现，放水榭；水榭到花园狗都能自由跑；狗只有一条」。只在预览副本里做：
//   同一条「互动狗_1212」（狗 + 球）挪到水榭站旁；能走的格子覆盖水榭到东花园整片（10 cm 一格，各格按自己的地面高度，
//   相邻格高差 ≤ 0.5 m 算连通（狗能蹦上水榭台基），只留和水榭站连通的部分），原来那块平的隐形地面换成按实际地面起伏的隐形地面（Ignore Raycast 层）；
//   狗的 floorY 由 DscDogFloor 每帧按脚下地面高度更新（DogBrain 原代码不动）。原摆放场景不动。
//   必须在打包时临时碰撞体还在的时候调用（DscHmdPack 删 tmpCols 之前）。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static class DscDogRelocate
{
    static void Log(string s) { Debug.Log("HMDPACK DOGMOVE " + s); }
    static object F(object o, string n) => o.GetType().GetField(n)?.GetValue(o);
    static void S(object o, string n, object v) { var f = o.GetType().GetField(n); if (f != null) { f.SetValue(o, v); if (o is UnityEngine.Object uo) { UnityEditor.EditorUtility.SetDirty(uo); UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(uo); } } else Log("没有字段 " + n); }   // 12-17 预制体实例要登记改动，否则存场景后 home/格子退回旧值

    // 水面不算地（池水、海面平面也加了临时碰撞体）
    static bool IsWater(Collider c) { var n = c.name.ToLowerInvariant(); var p = c.transform.parent ? c.transform.parent.name.ToLowerInvariant() : ""; return n.Contains("water") || n.Contains("pond") || n.Contains("sea") || n.Contains("水面") || n.Contains("池水") || n.Contains("海") || p.Contains("water") || p.Contains("水面"); }

    public static Vector3? ToSite(MonoBehaviour brain, Vector3 st, float face, IEnumerable<Vector3> alsoReach)
    {
        var root = brain.transform.parent ? brain.transform.parent : brain.transform;
        var mine = new HashSet<Collider>(root.GetComponentsInChildren<Collider>(true));
        // 12-17：线稿描边网格（bt_1_* 等，子网格是 Lines 拓扑）打包时也被挂了临时碰撞体，碰撞框会把每条描边都当成一道矮墙 → 一律不算
        int nLine = 0;
        foreach (var mc in Object.FindObjectsOfType<MeshCollider>())
        {
            var m = mc.sharedMesh; if (!m) continue;
            bool line = false; for (int sm = 0; sm < m.subMeshCount; sm++) if (m.GetTopology(sm) != MeshTopology.Triangles) line = true;
            if (line && mine.Add(mc)) nLine++;
        }
        Log("不算的线稿碰撞体 " + nLine + " 个");
        var pts = new List<Vector3> { st, brain.transform.position }; pts.AddRange(alsoReach);
        float x0 = pts.Min(p => p.x) - 22f,   // 12-17：往西放宽，看水榭西北那条草地能不能绕到花园
               x1 = pts.Max(p => p.x) + 8f, z0 = pts.Min(p => p.z) - 6f, z1 = pts.Max(p => p.z) + 6f;
        float yLo = pts.Min(p => p.y) - 0.6f, yHi = pts.Max(p => p.y) + 0.6f;
        const float cell = 0.1f; int W = Mathf.CeilToInt((x1 - x0) / cell), H = Mathf.CeilToInt((z1 - z0) / cell);
        var go = new Vector3(x0, yLo, z0);
        var fh = new float[W * H]; var ok = new bool[W * H]; int nFloor = 0; var topH = new float[W * H]; var dbg = new System.Text.StringBuilder();
        for (int j = 0; j < H; j++) for (int i = 0; i < W; i++)
        {
            int k = j * W + i; float cx = x0 + (i + 0.5f) * cell, cz = z0 + (j + 0.5f) * cell;
            // 地面：从站位最高处上方 1.5 m 往下打，取 [yLo, yHi] 里最高的朝上面（屋顶太高不进来；桌凳面靠下面的连通和高差筛掉）
            float best = float.NaN;
            var hits = Physics.RaycastAll(new Vector3(cx, yHi + 1.5f, cz), Vector3.down, yHi + 1.5f - yLo + 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (mine.Contains(h.collider) || h.normal.y < 0.7f || h.point.y < yLo || h.point.y > yHi || IsWater(h.collider)) continue;
                if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
            }
            fh[k] = best;
            if (float.IsNaN(best)) continue;
            nFloor++;
            // 12-17 改：障碍框只查地面 +0.52～+0.80 m（原来 +0.1～+1.2 m：台阶边一圈被当成墙，水榭檐下挂落/梁也被当成墙，狗才 0.5 m 高钻得过）。
            //   0.5 m 以下带平顶的东西（台基、矮凳）本身就是地面格，靠连通时的高差 ≤ 0.5 m 判断能不能蹦上去；
            //   0.5 m 以下的斜面（石头、罐子圆肩）在本格正上方 → 照样算障碍。
            bool slope = hits.Any(h => !mine.Contains(h.collider) && h.point.y > best + 0.05f && h.point.y < best + 0.52f && h.normal.y < 0.7f);
            bool blk = slope || Physics.OverlapBox(new Vector3(cx, best + 0.66f, cz), new Vector3(cell * 0.45f, 0.14f, cell * 0.45f), Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore).Any(x => !mine.Contains(x));
            ok[k] = !blk;
            if (blk)
            {   // 12-17：障碍多高——从地面 +0.1 m 起每 10 cm 一层薄框往上查，最高一层有东西的高度（竖直薄片墙从上往下打射线打不到，只能这样量）
                float top = 0f;
                for (float y = 0.1f; y < 2.0f; y += 0.1f)
                    if (Physics.OverlapBox(new Vector3(cx, best + y + 0.05f, cz), new Vector3(cell * 0.45f, 0.05f, cell * 0.45f), Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore).Any(x => !mine.Contains(x))) top = y + 0.1f;
                foreach (var h in hits) if (!mine.Contains(h.collider) && h.point.y > best && h.point.y - best < 2.0f) top = Mathf.Max(top, h.point.y - best);
                topH[k] = top;
            }
            // 12-17 诊断：水榭北边、东边、东长廊北沿三条线逐格记下判定原因
            if ((Mathf.Abs(cz - 42.5f) < 0.05f && cx > 15.8f && cx < 17.6f) || (Mathf.Abs(cz - 43.0f) < 0.05f && cx > 15.8f && cx < 17.6f) || (Mathf.Abs(cx - 16.95f) < 0.05f && cz > 41.0f && cz < 45.0f) || (Mathf.Abs(cx - 18.05f) < 0.05f && cz > 40.2f && cz < 41.2f))
                dbg.Append($"{cx:F2}\t{cz:F2}\tfloor={best:F3}\tslope={slope}\tblk={blk}\thits=" + string.Join(";", hits.Where(h => !mine.Contains(h.collider) && h.point.y < best + 1.3f).OrderByDescending(h => h.point.y).Select(h => $"{h.point.y:F2}/{h.normal.y:F2}/{h.collider.name}"))
                    + "\tlayers=" + string.Concat(Enumerable.Range(1, 19).Select(n => Physics.OverlapBox(new Vector3(cx, best + n * 0.1f + 0.05f, cz), new Vector3(cell * 0.45f, 0.05f, cell * 0.45f), Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore).Any(x => !mine.Contains(x)) ? "1" : "0"))
                    + "\tbox=" + string.Join(";", Physics.OverlapBox(new Vector3(cx, best + 0.66f, cz), new Vector3(cell * 0.45f, 0.14f, cell * 0.45f), Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore).Where(x => !mine.Contains(x)).Select(x => x.name)) + "\n");
        }
        File.WriteAllText(@"C:\dsc_work\hmd_dec_20261216\dogcost\cell_debug.tsv", dbg.ToString(), new System.Text.UTF8Encoding(false));
        int Cl(Vector3 p) { int i = Mathf.Clamp(Mathf.FloorToInt((p.x - x0) / cell), 0, W - 1), j = Mathf.Clamp(Mathf.FloorToInt((p.z - z0) / cell), 0, H - 1); return j * W + i; }
        int Seed(Vector3 p) { int c = Cl(p), ci = c % W, cj = c / W, s = -1; float bd = 1e9f; for (int dj = -15; dj <= 15; dj++) for (int di = -15; di <= 15; di++) { int a = ci + di, b = cj + dj; if (a < 0 || b < 0 || a >= W || b >= H) continue; int kk = b * W + a; if (!ok[kk]) continue; float d = di * di + dj * dj; if (d < bd) { bd = d; s = kk; } } return s; }
        // 12-17 用户定「不进池子，绕路走」：水榭南面的干池（沙色池底+石头，四周 0.8 m 矮墙）不让狗进。
        //   从池底中间 (12.0, 36.5) 起，沿平地（相邻高差 ≤ 0.1 m、地面 < 1.0 m）灌满整个池底，这些格子当成没有地面（狗不走、也不从上面跳过）。
        {
            // 池底中间有石头，单点起灌会落在石头顶上 → 几个起点各灌一次，取最大的一片
            bool[] best = null; int bestN = 0;
            foreach (var sp in new[] { new Vector3(13.5f, 0, 35.0f), new Vector3(10.5f, 0, 36.0f), new Vector3(9.0f, 0, 38.0f), new Vector3(14.5f, 0, 37.5f), new Vector3(12.0f, 0, 34.0f) })
            {
                int ps = -1; float bd = 1e9f; int pc0 = Cl(sp), pi0 = pc0 % W, pj0 = pc0 / W;
                for (int dj = -5; dj <= 5; dj++) for (int di = -5; di <= 5; di++) { int a = pi0 + di, b = pj0 + dj; if (a < 0 || b < 0 || a >= W || b >= H) continue; int kk = b * W + a; if (!ok[kk] || fh[kk] > 1.0f) continue; float d = di * di + dj * dj; if (d < bd) { bd = d; ps = kk; } }
                if (ps < 0) continue;
                var pond = new bool[W * H]; var pq = new Queue<int>(); pq.Enqueue(ps); pond[ps] = true; int cnt = 1;
                while (pq.Count > 0)
                {
                    int k = pq.Dequeue(), i = k % W, j = k / W;
                    foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int a = i + d.Item1, b = j + d.Item2; if (a < 0 || b < 0 || a >= W || b >= H) continue;
                        int kk = b * W + a; if (pond[kk] || !ok[kk] || fh[kk] > 1.0f || Mathf.Abs(fh[kk] - fh[k]) > 0.1f) continue;
                        pond[kk] = true; pq.Enqueue(kk); cnt++;
                    }
                }
                if (cnt > bestN) { bestN = cnt; best = pond; }
            }
            int nPond = 0;
            if (best != null) for (int k = 0; k < W * H; k++) if (best[k]) { ok[k] = false; fh[k] = float.NaN; nPond++; }
            Log($"干池池底不让进：{nPond} 格（{nPond * cell * cell:F0} m²）");
        }
        int seed = Seed(st);
        if (seed < 0) { Log("水榭站附近没有能走的地面，狗不挪"); return null; }
        // 连通：相邻格高差 ≤ 0.5 m 能走；另外 ≤ 0.6 m 高（狗 jumpMaxH）、≤ 0.6 m 宽的矮障碍（薄片矮墙、路沿）两边能落脚就算「跳得过」——DogBrain 按 obstH 自己会跳
        int nHop = 0;
        bool[] Flood(int sd)
        {
            var cn = new bool[W * H]; var qq = new Queue<int>(); qq.Enqueue(sd); cn[sd] = true;
            while (qq.Count > 0)
            {
                int k = qq.Dequeue(), i = k % W, j = k / W;
                foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int a = i + d.Item1, b = j + d.Item2; if (a < 0 || b < 0 || a >= W || b >= H) continue;
                    int kk = b * W + a;
                    if (ok[kk]) { if (!cn[kk] && Mathf.Abs(fh[kk] - fh[k]) <= 0.5f) { cn[kk] = true; qq.Enqueue(kk); } continue; }
                    for (int n = 1; n <= 6; n++)
                    {
                        int a2 = i + d.Item1 * n, b2 = j + d.Item2 * n; if (a2 < 0 || b2 < 0 || a2 >= W || b2 >= H) break;
                        int k2 = b2 * W + a2;
                        if (float.IsNaN(fh[k2])) break;
                        if (!ok[k2]) { if (fh[k2] + topH[k2] > fh[k] + 0.6f) break; continue; }
                        if (!cn[k2] && Mathf.Abs(fh[k2] - fh[k]) <= 0.5f) { cn[k2] = true; qq.Enqueue(k2); nHop++; }
                        break;
                    }
                }
            }
            return cn;
        }
        var con = Flood(seed);
        int gseed = Seed(brain.transform.position);
        bool reachGarden = gseed >= 0 && con[gseed];
        var conS = (bool[])con.Clone();
        bool outside = false;   // 台上和花园还是连不起来 → 从花园那头算连通，狗窝放在水榭外最近的地面上
        if (!reachGarden && gseed >= 0) { con = Flood(gseed); outside = true; }
        Log($"跳得过的矮障碍连接 {nHop} 处");
        // 12-17 诊断：原始格子数据存盘（W H x0 z0 cell，然后每格 float 地面高、byte ok、byte 台上连通、byte 花园连通），离线查哪里断开
        using (var bw = new BinaryWriter(File.Create(@"C:\dsc_work\hmd_dec_20261216\dogcost\grid_raw.bin")))
        {
            bw.Write(W); bw.Write(H); bw.Write(x0); bw.Write(z0); bw.Write(cell);
            for (int k = 0; k < W * H; k++) { bw.Write(fh[k]); bw.Write((byte)(ok[k] ? 1 : 0)); bw.Write((byte)(conS[k] ? 1 : 0)); bw.Write((byte)(outside && con[k] ? 1 : 0)); bw.Write(topH[k]); }
        }
        var dist = new int[W * H]; for (int k = 0; k < W * H; k++) dist[k] = con[k] ? int.MaxValue : 0;
        var q2 = new Queue<int>(); for (int k = 0; k < W * H; k++) if (dist[k] == 0) q2.Enqueue(k);
        while (q2.Count > 0) { int k = q2.Dequeue(), i = k % W, j = k / W; foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) }) { int a = i + d.Item1, b = j + d.Item2; if (a < 0 || b < 0 || a >= W || b >= H) continue; int kk = b * W + a; if (dist[kk] > dist[k] + 1) { dist[kk] = dist[k] + 1; q2.Enqueue(kk); } } }
        var walk = new byte[W * H]; int nWalk = 0, bestK = -1; float bestS = -1f;
        var fwd = Quaternion.Euler(0f, face, 0f) * Vector3.forward;
        float far = 0f;
        for (int k = 0; k < W * H; k++)
        {
            if (dist[k] == int.MaxValue) dist[k] = 255;
            if (con[k] && dist[k] > 2) { walk[k] = 1; nWalk++; }
            var c = new Vector3(x0 + (k % W + 0.5f) * cell, st.y, z0 + (k / W + 0.5f) * cell);
            float ds = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(st.x, st.z));
            if (walk[k] == 1) far = Mathf.Max(far, ds);
            float front = Vector3.Dot((c - st).normalized, fwd);   // 狗窝放在水榭站前方（游客一进站就看得到）
            float sc = Mathf.Min(dist[k], 15) - (ds > 1.2f ? (ds - 1.2f) * 3f : 0f) + front * 4f;
            if (walk[k] == 1 && ds > 0.7f && ds < (outside ? 5f : 4f) && sc > bestS) { bestS = sc; bestK = k; }
        }
        if (bestK < 0) { Log("水榭站附近没有可放狗的格子，狗不挪"); return null; }
        var home = new Vector3(x0 + (bestK % W + 0.5f) * cell, fh[bestK], z0 + (bestK / W + 0.5f) * cell);
        var obst = new byte[W * H];
        for (int k = 0; k < W * H; k++)
        {
            if (ok[k]) continue;
            float cx = x0 + (k % W + 0.5f) * cell, cz = z0 + (k / W + 0.5f) * cell;
            // 障碍高度按旁边最近的地面算
            float baseY = home.y;
            if (!float.IsNaN(fh[k])) baseY = fh[k];
            float top = baseY;
            foreach (var h in Physics.RaycastAll(new Vector3(cx, baseY + 1.5f, cz), Vector3.down, 2.0f, ~(1 << 2), QueryTriggerInteraction.Ignore)) if (!mine.Contains(h.collider) && h.point.y > top) top = h.point.y;
            if (!float.IsNaN(fh[k])) top = Mathf.Max(top, fh[k] + topH[k]);   // 12-17：竖直薄片障碍射线打不到，用分层框量出来的高度
            obst[k] = (byte)Mathf.Clamp(Mathf.RoundToInt((top - baseY) / 0.02f), 0, 254);
        }
        var clr = new byte[W * H]; for (int k = 0; k < W * H; k++) clr[k] = (byte)Mathf.Clamp(dist[k], 0, 255);

        // 隐形地面：0.2 m 一格的起伏网格（能走区域及周边），替掉原来那块平板
        const int s2 = 2; int W2 = W / s2 + 1, H2 = H / s2 + 1; var hv = new float[W2 * H2];
        for (int j = 0; j < H2; j++) for (int i = 0; i < W2; i++)
        {
            float y = float.NaN; int bi = Mathf.Min(i * s2, W - 1), bj = Mathf.Min(j * s2, H - 1);
            for (int r = 0; r <= 4 && float.IsNaN(y); r++) for (int dj = -r; dj <= r && float.IsNaN(y); dj++) for (int di = -r; di <= r; di++) { int a = bi + di, b = bj + dj; if (a < 0 || b < 0 || a >= W || b >= H) continue; int kk = b * W + a; if (con[kk]) { y = fh[kk]; break; } }
            hv[j * W2 + i] = float.IsNaN(y) ? home.y - 0.3f : y;
        }
        var oldFl = root.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("狗活动区地面"));
        if (oldFl) Object.DestroyImmediate(oldFl.gameObject);
        var mesh = new Mesh { name = "狗活动区地面_水榭到花园", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        var vs = new Vector3[W2 * H2]; for (int k = 0; k < vs.Length; k++) vs[k] = new Vector3(x0 + (k % W2) * s2 * cell, hv[k] - 0.01f, z0 + (k / W2) * s2 * cell);
        var tri = new List<int>();
        for (int j = 0; j < H2 - 1; j++) for (int i = 0; i < W2 - 1; i++) { int a = j * W2 + i; tri.AddRange(new[] { a, a + W2, a + 1, a + 1, a + W2, a + W2 + 1 }); }
        mesh.vertices = vs; mesh.triangles = tri.ToArray(); mesh.RecalculateBounds();
        UnityEditor.AssetDatabase.CreateAsset(mesh, "Assets/Temple/HmdPreview/dog_floor_1217.asset");

        // 整根平移（球跟着走）
        var old = brain.transform.position; var delta = home - old;
        root.position += delta;
        var fl = new GameObject("狗活动区地面（不可见，水榭到花园）"); fl.layer = 2; fl.transform.SetParent(root, true);
        fl.transform.position = Vector3.zero; fl.transform.rotation = Quaternion.identity;
        var ls = root.lossyScale; fl.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
        fl.transform.position = Vector3.zero;
        fl.AddComponent<MeshCollider>().sharedMesh = mesh;
        var toSt = st - home; toSt.y = 0f; if (toSt.sqrMagnitude > 0.01f) brain.transform.rotation = Quaternion.LookRotation(toSt);
        float rad = far + 1f;
        S(brain, "home", home); S(brain, "areaRadius", rad); S(brain, "floorY", home.y);
        S(brain, "gridOrigin", new Vector3(x0, home.y, z0)); S(brain, "gridCell", cell); S(brain, "gridW", W); S(brain, "gridH", H);
        S(brain, "walk", walk); S(brain, "clear", clr); S(brain, "obstH", obst);
        var df = brain.gameObject.GetComponent<DscDogFloor>(); if (!df) df = brain.gameObject.AddComponent<DscDogFloor>();
        df.brain = brain; df.origin = new Vector3(x0, 0f, z0); df.cell = s2 * cell; df.w = W2; df.h = H2; df.hgt = hv;
        var ball = F(brain, "ball") as MonoBehaviour;
        if (ball)
        {
            var right = Quaternion.Euler(0f, face, 0f) * Vector3.right;
            ball.transform.position = new Vector3(st.x, st.y + 0.95f, st.z) + right * 0.45f + fwd * 0.35f;
            S(ball, "areaCenter", new Vector3(home.x, home.y, home.z)); S(ball, "areaRadius", rad); S(ball, "courtRadius", 6f);
        }
        // 看图：白 = 能走，灰 = 地面但不连通/贴边，黑 = 障碍/没地面，红 = 水榭站，蓝 = 花园原狗位，绿 = 新狗窝
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        for (int k = 0; k < W * H; k++) tex.SetPixel(k % W, k / W, walk[k] == 1 ? Color.white : con[k] ? new Color(.7f, .7f, .7f) : ok[k] ? new Color(.45f, .45f, .5f) : new Color(.15f, .1f, .1f));
        void Dot(int k, Color c) { for (int dj = -3; dj <= 3; dj++) for (int di = -3; di <= 3; di++) tex.SetPixel(k % W + di, k / W + dj, c); }
        Dot(Cl(st), Color.red); if (gseed >= 0) Dot(gseed, Color.blue); Dot(bestK, Color.green);
        tex.Apply(); Directory.CreateDirectory(@"C:\dsc_work\hmd_dec_20261216\dogcost");
        var th = new Texture2D(W, H, TextureFormat.RGB24, false);   // 地面高度图：黑 = yLo，白 = yHi，红 = 没地面
        for (int k = 0; k < W * H; k++) th.SetPixel(k % W, k / W, float.IsNaN(fh[k]) ? Color.red : Color.Lerp(Color.black, Color.white, (fh[k] - yLo) / (yHi - yLo)));
        th.Apply(); File.WriteAllBytes(@"C:\dsc_work\hmd_dec_20261216\dogcost\floor_height_水榭到花园.png", th.EncodeToPNG());
        File.WriteAllBytes(@"C:\dsc_work\hmd_dec_20261216\dogcost\walk_grid_水榭到花园.png", tex.EncodeToPNG());
        Log($"狗（同一条）从 {old.ToString("F2")} 挪到水榭站旁 {home.ToString("F2")}；格子 {W}x{H}（x {x0:F1}–{x1:F1} z {z0:F1}–{z1:F1}）地面 {nFloor} 能走 {nWalk}（{nWalk * cell * cell:F0} m²），活动半径 {rad:F1} m；水榭到花园{(reachGarden ? "连通（狗窝在水榭台上）" : outside ? "台上不连通，狗窝放在水榭栏杆外地面，栏杆外到花园连通" : "**不连通**")}");
        return home;
    }
}
