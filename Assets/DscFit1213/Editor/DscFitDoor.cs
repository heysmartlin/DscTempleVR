using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// 门：洞口已切好（b = 洞口盒子，含门框的总宽）。按 style 搭门框、门槛、门扇，必要时加台阶。
//   stone  麻石门框（门楣石+石门槛）+ 板门
//   wood   木门框 + 板门
//   geshan 木框 + 隔扇门（上格心、下裙板），中间两扇向内开
//   opening 只有麻石门框和门槛，没有门扇
public static partial class DscFit
{
    static GameObject DBox(Transform parent, string name, Vector3 c, Vector3 size, Quaternion rot, Material m)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(q.GetComponent<Collider>());
        q.name = name; q.transform.SetParent(parent, false);
        q.transform.position = c; q.transform.rotation = rot; q.transform.localScale = size;
        q.GetComponent<MeshRenderer>().sharedMaterial = m;
        return q;
    }

    static Color Hex(string s, Color dflt) => !string.IsNullOrEmpty(s) && ColorUtility.TryParseHtmlString(s, out var c) ? c : dflt;

    static void MakeDoor(Bounds b, JDoor d, JRoom r, GameObject parent, float floorY, Vector3 n)
    {
        var g = new GameObject(d.id + "_门"); g.transform.SetParent(parent.transform, false);
        bool ew = d.wall == "E" || d.wall == "W";
        Vector3 al = ew ? Vector3.forward : Vector3.right;            // 沿墙
        float W = ew ? b.size.z : b.size.x;
        float D = ew ? b.size.x : b.size.z;                            // 洞口盒子厚（墙厚 + 6 cm）
        var rot = Quaternion.LookRotation(n);                          // 本地 z = 墙外法线，本地 x = 沿墙（右手）
        var lx = rot * Vector3.right;                                  // 本地 x 的世界方向
        string st = string.IsNullOrEmpty(d.style) ? "stone" : d.style;
        bool stone = st == "stone" || st == "opening";
        var mStone = Mat("麻石", new Color(0.66f, 0.64f, 0.60f), 0.12f);
        var mWood = Mat("门框木", Hex(d.frameColor, new Color(0.26f, 0.13f, 0.08f)), 0.3f);
        var mLeaf = Mat("门扇_" + (string.IsNullOrEmpty(d.leafColor) ? "默认" : d.leafColor.TrimStart('#')), Hex(d.leafColor, new Color(0.14f, 0.14f, 0.16f)), 0.35f);
        var mRing = Mat("铜门环", new Color(0.55f, 0.42f, 0.20f), 0.6f);
        // 第十轮 CS777：黑漆门扇在斜看时反射天空成白色 → 关掉环境反射和高光
        mLeaf.SetFloat("_EnvironmentReflections", 0f); mLeaf.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        mLeaf.SetFloat("_SpecularHighlights", 0f); mLeaf.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        mLeaf.SetFloat("_Smoothness", 0.15f); mLeaf.SetFloat("_Metallic", 0f); UnityEditor.EditorUtility.SetDirty(mLeaf);
        var frameM = stone ? mStone : mWood;
        float fw = stone ? 0.22f : st == "geshan" ? 0.10f : 0.12f;    // 门框宽
        float lin = stone ? 0.28f : 0.14f;                             // 门楣高
        float thr = Mathf.Clamp(d.threshold, 0f, 0.5f);                // 门槛高
        float H = d.height;
        float y0 = floorY;
        var c = new Vector3(b.center.x, 0, b.center.z);
        Vector3 P(float x, float y, float z) => c + lx * x + Vector3.up * (y0 + y) + n * z;   // 本地(沿墙, 离地, 法向)
        float fd = D + 0.04f;                                          // 门框比墙面各凸 2 cm
        // 门框
        DBox(g.transform, "框左", P(-W / 2 + fw / 2, H / 2, 0), new Vector3(fw, H, fd), rot, frameM);
        DBox(g.transform, "框右", P(W / 2 - fw / 2, H / 2, 0), new Vector3(fw, H, fd), rot, frameM);
        DBox(g.transform, "门楣", P(0, H - lin / 2, 0), new Vector3(W, lin, fd), rot, frameM);
        float cw = W - 2 * fw;                                         // 净宽
        if (thr > 0.01f) DBox(g.transform, "门槛", P(0, thr / 2, 0), new Vector3(cw, thr, D - 0.02f), rot, stone ? mStone : mWood);
        float lh = H - lin - thr;                                      // 门扇高
        float zIn = -D / 2 + 0.06f;                                    // 门扇关着时贴近墙内皮
        int nLeaf = st == "opening" ? 0 : Mathf.Max(1, d.leaves);
        if (st == "geshan" && d.leaves < 2) nLeaf = 4;
        float lw = nLeaf > 0 ? cw / nLeaf : 0;
        for (int i = 0; i < nLeaf; i++)
        {
            bool left = (i + 0.5f) * lw < cw / 2;
            // 板门：两扇都开；隔扇：只开中间两扇
            bool opens = st != "geshan" || i == nLeaf / 2 - 1 || i == nLeaf / 2;
            float hingeX = left ? -cw / 2 + i * lw : -cw / 2 + (i + 1) * lw;
            if (st == "geshan" && !opens) hingeX = -cw / 2 + i * lw;  // 关着的扇就按左边定位
            var piv = new GameObject("扇" + (i + 1)); piv.transform.SetParent(g.transform, false);
            piv.transform.position = P(hingeX, thr, zIn); piv.transform.rotation = rot;
            float sx = (left || (st == "geshan" && !opens)) ? 1f : -1f;   // 扇面从铰链往哪边伸
            float t = st == "geshan" ? 0.045f : 0.06f;
            Vector3 L(float x, float y, float z) => piv.transform.position + piv.transform.rotation * new Vector3(x, y, z);
            var lr = piv.transform.rotation;
            if (st == "geshan")
            {
                float bw = 0.05f, gx = sx * lw / 2;
                DBox(piv.transform, "边左", L(sx * bw / 2, lh / 2, 0), new Vector3(bw, lh, t), lr, mLeaf);
                DBox(piv.transform, "边右", L(sx * (lw - bw / 2), lh / 2, 0), new Vector3(bw, lh, t), lr, mLeaf);
                DBox(piv.transform, "抹头下", L(gx, bw / 2, 0), new Vector3(lw, bw, t), lr, mLeaf);
                DBox(piv.transform, "抹头上", L(gx, lh - bw / 2, 0), new Vector3(lw, bw, t), lr, mLeaf);
                float yQ = lh * 0.36f;                                  // 裙板高
                DBox(piv.transform, "裙板", L(gx, yQ / 2, 0), new Vector3(lw - 2 * bw, yQ, t * 0.6f), lr, mLeaf);
                DBox(piv.transform, "中抹头", L(gx, yQ, 0), new Vector3(lw, bw, t), lr, mLeaf);
                // 格心：细木条方格
                float y1 = yQ + bw / 2, y2 = lh - bw, iw = lw - 2 * bw, sp = 0.11f, bar = 0.018f;
                int nv = Mathf.Max(2, Mathf.RoundToInt(iw / sp)), nh = Mathf.Max(3, Mathf.RoundToInt((y2 - y1) / sp));
                for (int k = 1; k < nv; k++) DBox(piv.transform, "棂竖", L(sx * (bw + k * iw / nv), (y1 + y2) / 2, 0), new Vector3(bar, y2 - y1, t * 0.5f), lr, mLeaf);
                for (int k = 1; k < nh; k++) DBox(piv.transform, "棂横", L(gx, y1 + k * (y2 - y1) / nh, 0), new Vector3(iw, bar, t * 0.5f), lr, mLeaf);
            }
            else
            {
                DBox(piv.transform, "门板", L(sx * lw / 2, lh / 2, 0), new Vector3(lw - 0.004f, lh, t), lr, mLeaf);
                // 内侧三道穿带
                foreach (float yy in new[] { 0.18f, 0.5f, 0.82f })
                    DBox(piv.transform, "穿带", L(sx * lw / 2, lh * yy, -t / 2 - 0.015f), new Vector3(lw - 0.08f, 0.09f, 0.03f), lr, mLeaf);
                // 外侧铜门环（铺首）：靠门缝一侧、离地约 1.0 m
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(ring.GetComponent<Collider>());
                ring.name = "门环"; ring.transform.SetParent(piv.transform, false);
                ring.transform.position = L(sx * (lw - 0.14f), Mathf.Min(1.0f, lh * 0.55f), t / 2 + 0.008f);
                ring.transform.rotation = lr * Quaternion.Euler(90, 0, 0); ring.transform.localScale = new Vector3(0.13f, 0.008f, 0.13f);
                ring.GetComponent<MeshRenderer>().sharedMaterial = mRing;
            }
            if (opens && d.open > 0.5f)
            {
                // 往屋里开：扇的自由端转向 -n
                Vector3 freeDir = lr * new Vector3(sx, 0, 0);
                var qa = Quaternion.AngleAxis(d.open, Vector3.up);
                if (Vector3.Dot(qa * freeDir, -n) < 0) qa = Quaternion.AngleAxis(-d.open, Vector3.up);
                piv.transform.rotation = qa * piv.transform.rotation;   // 子物体跟着绕铰链转
            }
        }
        // 趟栊：门扇外侧一排横向圆木杆，拉开约一半（另一半藏进墙里）
        if (d.tanglong && nLeaf > 0)
        {
            var tg = new GameObject("趟栊"); tg.transform.SetParent(g.transform, false);
            var mT = Mat("趟栊黑", new Color(0.12f, 0.12f, 0.13f), 0.4f);
            // 往 +x 一侧拉开 55%，拉开的部分藏进墙里的栊槽，只画门洞里还露着的一段
            float zt = D / 2f - 0.07f, vis = cw * 0.45f, x0 = cw / 2f - vis / 2f;
            float ty0 = thr + 0.06f, ty1 = H - lin - 0.04f;
            DBox(tg.transform, "栊框上", P(x0, ty1, zt), new Vector3(vis, 0.06f, 0.06f), rot, mT);
            DBox(tg.transform, "栊框下", P(x0, ty0, zt), new Vector3(vis, 0.08f, 0.06f), rot, mT);
            DBox(tg.transform, "栊框左", P(x0 - vis / 2f + 0.03f, (ty0 + ty1) / 2f, zt), new Vector3(0.06f, ty1 - ty0, 0.06f), rot, mT);
            int nb = Mathf.Max(7, Mathf.RoundToInt((ty1 - ty0) / 0.16f));
            for (int k = 1; k < nb; k++)
            {
                var cy = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(cy.GetComponent<Collider>());
                cy.name = "栊杆"; cy.transform.SetParent(tg.transform, false);
                cy.transform.position = P(x0, ty0 + k * (ty1 - ty0) / nb, zt);
                cy.transform.rotation = rot * Quaternion.Euler(0, 0, 90);
                cy.transform.localScale = new Vector3(0.05f, vis / 2f, 0.05f);
                cy.GetComponent<MeshRenderer>().sharedMaterial = mT;
            }
        }
        // 门罩 / 小瓦檐：门楣上方向外挑出
        if (d.hood)
        {
            var mTile = Mat("瓦檐灰", new Color(0.28f, 0.28f, 0.30f), 0.2f);
            float hw = W + 0.5f, proj = 0.55f;
            var hr = rot * Quaternion.Euler(-14f, 0, 0);                // 外沿往下斜
            DBox(g.transform, "门罩瓦", P(0, H + 0.18f, D / 2f + proj / 2f), new Vector3(hw, 0.07f, proj), hr, mTile);
            DBox(g.transform, "门罩檐板", P(0, H + 0.08f, D / 2f + 0.04f), new Vector3(hw - 0.1f, 0.14f, 0.08f), rot, mWood);
            foreach (float sx2 in new[] { -1f, 1f })
                DBox(g.transform, "门罩托", P(sx2 * (W / 2f + 0.1f), H - 0.05f, D / 2f + 0.15f), new Vector3(0.08f, 0.28f, 0.3f), rot, mWood);
        }
        // 台阶：门内外地面高差超过 0.25 m 时，在低的一侧做石阶
        float fo = FloorAt(b.center.x + n.x * (D / 2 + 0.9f), b.center.z + n.z * (D / 2 + 0.9f), r.yRef);
        float diff = fo - floorY;
        string stepInfo = "";
        if (Mathf.Abs(diff) > 0.25f && d.mode != "surface")
        {
            int ns = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(diff) / 0.16f));
            float rise = Mathf.Abs(diff) / ns, tread = 0.3f;
            bool outLower = diff < 0;
            float side = outLower ? 1f : -1f;                          // 台阶伸向低的一侧
            float low = Mathf.Min(fo, floorY), face = outLower ? D / 2 : -D / 2;
            for (int k = 1; k < ns; k++)
            {
                float topY = low + rise * (ns - k) - y0;               // 相对 y0
                float len = tread * (ns - k);
                DBox(g.transform, "台阶" + k, P(0, (low - y0 + topY) / 2, side * (Mathf.Abs(face) + len / 2)), new Vector3(cw + 0.2f, topY - (low - y0), len), rot, mStone);
            }
            stepInfo = " steps=" + (ns - 1) + (outLower ? " 外低" : " 外高(台阶在屋内)");
            if (!outLower) Log("WARN 门 " + d.id + " 门外比屋内高 " + F(diff) + " m，台阶放在屋内");
        }
        Log("DOOR " + d.room + " " + d.id + " " + st + " wall=" + d.wall + " c=" + V3(new Vector3(b.center.x, floorY, b.center.z)) + " w=" + F(W) + " h=" + F(H) + " clear=" + F(cw) + " 门外地面=" + F(fo) + " 屋内=" + F(floorY) + stepInfo);
    }

    // 折叠屏风（围屏）：n 扇左右交替折 ±14°，每扇 = 边框 + 上部方格格心（通透）+ 绦环板 + 裙板 + 矮足
    // 局部坐标：x 沿展开方向居中，y 从地面起，正面朝 +z
    static void LBox(Transform p, string name, Vector3 lc, Vector3 size, Material m)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(q.GetComponent<Collider>());
        q.name = name; q.transform.SetParent(p, false); q.transform.localPosition = lc; q.transform.localScale = size;
        q.GetComponent<MeshRenderer>().sharedMaterial = m;
    }
    static void MakeScreen(Transform root, float W, float H)
    {
        var mW = Mat("屏风酸枝", new Color(0.26f, 0.11f, 0.06f), 0.4f);
        var mP = Mat("屏风裙板", new Color(0.33f, 0.15f, 0.08f), 0.35f);
        var mG = Mat("屏风描金", new Color(0.62f, 0.46f, 0.20f), 0.55f);
        int n = Mathf.Max(2, Mathf.RoundToInt(W / 0.5f));
        float a = 14f * Mathf.Deg2Rad, lw = W / (n * Mathf.Cos(a));
        float x = -W / 2f, z = 0f;
        for (int i = 0; i < n; i++)
        {
            float ai = (i % 2 == 0 ? 1f : -1f) * a;
            float x2 = x + lw * Mathf.Cos(ai), z2 = z + lw * Mathf.Sin(ai);
            var leaf = new GameObject("扇" + (i + 1)); leaf.transform.SetParent(root, false);
            leaf.transform.localPosition = new Vector3((x + x2) / 2f, 0, (z + z2) / 2f - lw * Mathf.Sin(a) / 4f);
            leaf.transform.localRotation = Quaternion.Euler(0, -ai * Mathf.Rad2Deg, 0);
            var t = leaf.transform; float w = lw - 0.012f, bw = 0.045f, th = 0.035f, ft = 0.07f;
            LBox(t, "足左", new Vector3(-w / 2f + 0.06f, ft / 2f, 0), new Vector3(0.09f, ft, 0.16f), mW);
            LBox(t, "足右", new Vector3(w / 2f - 0.06f, ft / 2f, 0), new Vector3(0.09f, ft, 0.16f), mW);
            float hh = H - ft, y0 = ft;
            LBox(t, "边左", new Vector3(-w / 2f + bw / 2f, y0 + hh / 2f, 0), new Vector3(bw, hh, th), mW);
            LBox(t, "边右", new Vector3(w / 2f - bw / 2f, y0 + hh / 2f, 0), new Vector3(bw, hh, th), mW);
            float iw = w - 2 * bw;
            float yQ0 = y0 + bw, yQ1 = y0 + hh * 0.30f, yT1 = y0 + hh * 0.38f, yG1 = y0 + hh - bw;
            foreach (float yy in new[] { y0 + bw / 2f, yQ1, yT1, y0 + hh - bw / 2f })
                LBox(t, "抹头", new Vector3(0, yy, 0), new Vector3(iw, bw, th), mW);
            LBox(t, "裙板", new Vector3(0, (yQ0 + yQ1) / 2f, 0), new Vector3(iw, yQ1 - yQ0, th * 0.5f), mP);
            LBox(t, "绦环板", new Vector3(0, (yQ1 + yT1) / 2f, 0), new Vector3(iw, yT1 - yQ1 - bw, th * 0.5f), mP);
            LBox(t, "描金线", new Vector3(0, (yQ1 + yT1) / 2f, th * 0.26f), new Vector3(iw * 0.7f, 0.012f, 0.004f), mG);
            LBox(t, "裙板描金", new Vector3(0, (yQ0 + yQ1) / 2f, th * 0.26f), new Vector3(iw * 0.6f, (yQ1 - yQ0) * 0.6f, 0.003f), mG);
            float gy0 = yT1 + bw / 2f, gy1 = yG1, sp = 0.10f, bar = 0.016f;
            int nv = Mathf.Max(2, Mathf.RoundToInt(iw / sp)), nh = Mathf.Max(3, Mathf.RoundToInt((gy1 - gy0) / sp));
            for (int k = 1; k < nv; k++) LBox(t, "棂竖", new Vector3(-iw / 2f + k * iw / nv, (gy0 + gy1) / 2f, 0), new Vector3(bar, gy1 - gy0, th * 0.45f), mW);
            for (int k = 1; k < nh; k++) LBox(t, "棂横", new Vector3(0, gy0 + k * (gy1 - gy0) / nh, 0), new Vector3(iw, bar, th * 0.45f), mW);
            x = x2; z = z2;
        }
        Log("SCREEN " + root.name + " w=" + F(W) + " h=" + F(H) + " 扇=" + n);
    }
}
