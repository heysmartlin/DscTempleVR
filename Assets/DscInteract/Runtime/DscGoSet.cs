// P30 围棋：19 路落子/提子（棋子从 3 cm 高轻落、"嗒"一声）、两只棋罐开盖合盖、预摆一盘中局。
// 坐标：GRID_00 与 GRID_1818 两个挂点之间均分 18 格；i 横向、j 纵向，均为 0..18。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Interact
{
    public class DscGoSet : DscProp
    {
        public Transform board, grid00, grid1818, stoneBlack, stoneWhite, stoneHolder;
        public Transform lidBlack, lidWhite;
        public Vector3 lidBlackClosed, lidWhiteClosed, lidBlackOpen, lidWhiteOpen;
        public Quaternion lidBlackOpenRot = Quaternion.identity, lidWhiteOpenRot = Quaternion.identity;
        [Tooltip("预摆棋形：每项 'b,3,3' 或 'w,15,15'")]
        public List<string> preset = new List<string>();
        public AudioClip clickClip, lidClip;

        class Placed { public Transform t; public int i, j; public bool black; public float drop; }
        readonly List<Placed> placed = new List<Placed>();
        float lidBT = 1f, lidWT = 1f; bool lidBOpen, lidWOpen; float hover;
        Quaternion lidBClosedRot, lidWClosedRot; bool inited;

        void Awake() { Init(); }
        public void Init()
        {
            if (inited) return; inited = true;
            if (lidBlack) lidBClosedRot = lidBlack.localRotation;
            if (lidWhite) lidWClosedRot = lidWhite.localRotation;
            if (stoneBlack) stoneBlack.gameObject.SetActive(false);
            if (stoneWhite) stoneWhite.gameObject.SetActive(false);
            // 已经烘进预制体的棋子（名字 黑i_j / 白i_j）直接认领，没有才按 preset 摆
            var holder = stoneHolder ? stoneHolder : board;
            if (holder)
                foreach (Transform c in holder)
                {
                    if (c.name.Length < 2 || (c.name[0] != '黑' && c.name[0] != '白')) continue;
                    var ij = c.name.Substring(1).Split('_'); if (ij.Length != 2 || !int.TryParse(ij[0], out int i) || !int.TryParse(ij[1], out int j)) continue;
                    placed.Add(new Placed { t = c, i = i, j = j, black = c.name[0] == '黑', drop = 1f });
                }
            if (placed.Count == 0) LoadPreset();
        }
        /// <summary>编辑器里把预摆棋形直接生成成子物体（存进预制体，场景里不运行也看得见）。</summary>
        public void BakePreset() { inited = false; placed.Clear(); Init(); }
        public int Count => placed.Count;
        public Vector3 GridLocal(int i, int j)
        {
            var a = grid00.localPosition; var b = grid1818.localPosition;
            return new Vector3(Mathf.Lerp(a.x, b.x, i / 18f), a.y, Mathf.Lerp(a.z, b.z, j / 18f));
        }
        public bool Has(int i, int j) => placed.Exists(p => p.i == i && p.j == j);

        public Transform Place(bool black, int i, int j, bool animate = true)
        {
            Init();
            if (i < 0 || i > 18 || j < 0 || j > 18 || Has(i, j)) return null;
            var tpl = black ? stoneBlack : stoneWhite; if (!tpl) return null;
            var s = Instantiate(tpl.gameObject, stoneHolder ? stoneHolder : board).transform; s.gameObject.SetActive(true);
            s.name = (black ? "黑" : "白") + i + "_" + j;
            var p = new Placed { t = s, i = i, j = j, black = black, drop = animate ? 0f : 1f };
            placed.Add(p); PosStone(p);
            return s;
        }
        public void Remove(int i, int j)
        {
            var p = placed.Find(q => q.i == i && q.j == j); if (p == null) return;
            placed.Remove(p); if (p.t) { if (Application.isPlaying) Destroy(p.t.gameObject); else DestroyImmediate(p.t.gameObject); }
        }
        public void Clear() { foreach (var p in placed.ToArray()) Remove(p.i, p.j); }
        public void LoadPreset()
        {
            foreach (var e in preset)
            {
                var f = e.Split(','); if (f.Length < 3) continue;
                Place(f[0].Trim() == "b", int.Parse(f[1]), int.Parse(f[2]), false);
            }
        }
        void PosStone(Placed p)
        {
            var parent = p.t.parent; var gl = GridLocal(p.i, p.j);
            var w = board.TransformPoint(gl); var lp = parent.InverseTransformPoint(w);
            float h = (1f - Smooth01(p.drop)) * 0.03f;
            p.t.localPosition = lp + parent.InverseTransformVector(board.up * h);
            p.t.localRotation = Quaternion.Euler(0, (p.i * 37 + p.j * 61) % 360, 0);
        }

        public void SetLid(bool black, bool open)
        {
            if (black) { if (lidBOpen == open) return; lidBOpen = open; lidBT = 0f; }
            else { if (lidWOpen == open) return; lidWOpen = open; lidWT = 0f; }
            Play(lidClip, 0.5f);
        }
        void LidPose(Transform lid, float t, bool open, Vector3 closed, Vector3 opened, Quaternion closedRot, Quaternion openRot)
        {
            if (!lid) return; float s = Smooth01(t);
            Vector3 a = open ? closed : opened, b = open ? opened : closed; Quaternion ra = open ? closedRot : openRot, rb = open ? openRot : closedRot;
            var p = Vector3.Lerp(a, b, s); p.y += Mathf.Sin(s * Mathf.PI) * 0.05f + hover;
            lid.localPosition = p; lid.localRotation = Quaternion.Slerp(ra, rb, s);
        }

        protected override void HoverReact() { hover = 0.006f; Play(lidClip, 0.25f); }

        public override void Tick(float dt)
        {
            base.Tick(dt); Init();
            foreach (var p in placed)
                if (p.drop < 1f) { p.drop = Mathf.Min(1f, p.drop + dt / 0.18f); PosStone(p); if (p.drop >= 1f) Play(clickClip, 0.6f); }
            if (hover > 0f) hover = Mathf.Max(0f, hover - dt * 0.03f);
            lidBT = Mathf.Min(1f, lidBT + dt / 0.7f); lidWT = Mathf.Min(1f, lidWT + dt / 0.7f);
            LidPose(lidBlack, lidBT, lidBOpen, lidBlackClosed, lidBlackOpen, lidBClosedRot, lidBlackOpenRot);
            LidPose(lidWhite, lidWT, lidWOpen, lidWhiteClosed, lidWhiteOpen, lidWClosedRot, lidWhiteOpenRot);
        }
    }
}
