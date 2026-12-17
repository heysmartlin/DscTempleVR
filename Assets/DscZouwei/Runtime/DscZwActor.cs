// 邓世昌走位+动作 12-13（程序驱动版）：读 plan\ZWnn.bytes 逐帧通道 → 摆根、混两段上半身动作片段，
// 再按通道改髋（高度/前倾/去掉片段自带的转身）、脊柱（弯腰/拧身）、两腿 IK（脚踩在规划好的落脚点上）、
// 甩手、看向、低头、两手 IK（拿/放/递/扶/指，坐着搭腿、喝东西到嘴边）、道具跟手。
// 数据由 Editor/DscActorBuild.cs 写进来；只挂在 EditorOnly 物体上，不进包。选中物体勾 playing 在编辑器里播。
// 动作片段用 AnimationClip.SampleAnimation 直接采样、自己按权重混（不走 Animator：Animator 的写入是延迟的，会把程序改的骨骼盖掉）。
using System;
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
public class DscZwActor : MonoBehaviour
{
    [Serializable] public class PropEv { public float t; public string m; public float x, y, z, yaw; }
    [Serializable]
    public class PropTrack
    {
        public string name; public Transform tr; public bool clone, longX;
        public float halfH;                   // 程序生成件：中心到底面（摆在桌面/地上时事件点是底面中心）
        public Vector3 topOff, centerOff;     // 克隆件：原点 → 包围盒顶面中心 / 中心（物体自身坐标）
        public Quaternion origRot; public float origYaw;
        public Renderer[] rends;
        public List<PropEv> ev = new List<PropEv>();
    }

    public string sceneNo;
    public float duration;
    public TextAsset planBytes;
    public List<AnimationClip> clips = new List<AnimationClip>();
    public Transform model;
    public float yawOffset;
    public bool playing;
    public float time;
    public List<PropTrack> props = new List<PropTrack>();

    // 绑定姿势（搭场景时在原点、朝 +Z 记下）
    public List<Transform> bones = new List<Transform>();
    public List<Quaternion> restLR = new List<Quaternion>();
    public List<Vector3> restLP = new List<Vector3>();
    public Quaternion restPelvis, restFootL, restFootR;
    public Vector3 hingeL, hingeR, hingeCL, hingeCR, headFwdLocal, headUpLocal;
    public Transform pelvis, spine1, spine2, spine3, neck, head, thighL, thighR, calfL, calfR, footL, footR,
        clavL, clavR, upperL, upperR, lowerL, lowerR, handL, handR;
    // 自检（出图时写日志）：脚/手离目标点多远、当前显不显示
    [NonSerialized] public float footErrL, footErrR, handErrR, handErrL;
    [NonSerialized] public bool visible = true;
    [NonSerialized] public float dbgP0, dbgP1, dbgR0, dbgR1;   // 头放平前后的仰角/侧歪（出图日志用）
    public bool bindRestOk;   // 标定前是否已按 bindposes 摆回绑定姿势

    const int C_LF = 4, C_RF = 9, C_PX = 14, C_LEAN = 19, C_TWIST = 20, C_KNEE = 21, C_LOOK = 22, C_HP = 26,
        C_HR = 27, C_HL = 33, C_SWING = 39, C_CA = 40, C_VIS = 45, C_FB = 46;   // C_FB：整身跟片段（12-14，练拳：腿、髋全按片段）

    [NonSerialized] float[] data; [NonSerialized] int frames, nch; [NonSerialized] float fps = 30f;
    [NonSerialized] Quaternion[] bufR; [NonSerialized] Vector3[] bufP;
    [NonSerialized] Renderer[] rends; [NonSerialized] float lastEval = -1f;
    int f0, f1; float fu;

    void OnDisable() { Teardown(); }
    void OnDestroy() { Teardown(); }
    void Teardown() { rends = null; lastEval = -1f; }

    static Transform FindDeep(Transform t, string n)
    {
        if (t.name == n) return t;
        foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; }
        return null;
    }

    /// 搭场景时调用：物体在原点、朝 +Z，模型已转好 yawOffset，骨骼是绑定姿势
    public void CaptureRest()
    {
        // 默认姿势（导出那一刻的待机帧）存成每帧复位用的姿势：片段不管的骨骼（辫子、头饰等）保持原样
        bones.Clear(); restLR.Clear(); restLP.Clear();
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            if (t == model) continue;
            bones.Add(t); restLR.Add(t.localRotation); restLP.Add(t.localPosition);
        }
        // 12-14：标定（正前方/头朝向/膝盖铰链）要用真正的绑定姿势：按蒙皮 bindposes 临时摆回去，标定完再还原
        //（以前直接用默认姿势标定，那是一帧待机，头低/歪多少就带进看向、放平里，头会被拧歪）
        SkinnedMeshRenderer best = null;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.bones != null && (best == null || r.bones.Length > best.bones.Length)) best = r;
        bindRestOk = false;
        if (best && best.sharedMesh && best.sharedMesh.bindposes.Length == best.bones.Length)
        {
            var bp = best.sharedMesh.bindposes; var idx = new Dictionary<Transform, int>();
            for (int i = 0; i < best.bones.Length; i++) if (best.bones[i] && !idx.ContainsKey(best.bones[i])) idx[best.bones[i]] = i;
            var M = best.transform.localToWorldMatrix;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (!idx.TryGetValue(t, out int i)) continue;
                var w = M * bp[i].inverse;
                t.SetPositionAndRotation(w.GetColumn(3), w.rotation);
            }
            bindRestOk = true;
        }
        Transform Fd(string n) => FindDeep(model, n);
        pelvis = Fd("pelvis"); spine1 = Fd("spine_01"); spine2 = Fd("spine_02"); spine3 = Fd("spine_03");
        neck = Fd("neck_01"); head = Fd("head");
        thighL = Fd("thigh_l"); thighR = Fd("thigh_r"); calfL = Fd("calf_l"); calfR = Fd("calf_r"); footL = Fd("foot_l"); footR = Fd("foot_r");
        clavL = Fd("clavicle_l"); clavR = Fd("clavicle_r"); upperL = Fd("upperarm_l"); upperR = Fd("upperarm_r");
        lowerL = Fd("lowerarm_l"); lowerR = Fd("lowerarm_r"); handL = Fd("hand_l"); handR = Fd("hand_r");
        var ar = transform.rotation;
        var Rw = ar * Vector3.right; var Fw = ar * Vector3.forward;
        restPelvis = Quaternion.Inverse(ar) * pelvis.rotation;
        hingeL = thighL.InverseTransformDirection(Rw); hingeR = thighR.InverseTransformDirection(Rw);
        hingeCL = calfL.InverseTransformDirection(Rw); hingeCR = calfR.InverseTransformDirection(Rw);
        restFootL = Quaternion.Inverse(ar) * footL.rotation; restFootR = Quaternion.Inverse(ar) * footR.rotation;
        headFwdLocal = head.InverseTransformDirection(Fw); headUpLocal = head.InverseTransformDirection(ar * Vector3.up);
        ResetRest();
    }

    bool Load()
    {
        if (data != null) return true;
        if (!planBytes) return false;
        var b = planBytes.bytes;
        if (b.Length < 16 || b[0] != 'D' || b[1] != 'S' || b[2] != 'C' || b[3] != 'P') return false;
        frames = BitConverter.ToInt32(b, 4); nch = BitConverter.ToInt32(b, 8); fps = BitConverter.ToSingle(b, 12);
        data = new float[frames * nch];
        Buffer.BlockCopy(b, 16, data, 0, frames * nch * 4);
        return true;
    }

    bool Ensure()
    {
        if (!Load()) return false;
        if (rends != null) return true;
        if (!model) return false;
        var an = model.GetComponent<Animator>(); if (an) an.enabled = false;
        rends = model.GetComponentsInChildren<Renderer>(true);
        bufR = new Quaternion[bones.Count]; bufP = new Vector3[bones.Count];
        return true;
    }

    void ResetRest()
    {
        for (int i = 0; i < bones.Count; i++) if (bones[i]) { bones[i].localRotation = restLR[i]; bones[i].localPosition = restLP[i]; }
    }

    bool ClipOk(int ci) => ci >= 0 && ci < clips.Count && clips[ci];

    void Sample(int ci, float tc)
    {
        if (!ClipOk(ci)) return;
        clips[ci].SampleAnimation(model.gameObject, Mathf.Clamp(tc, 0f, clips[ci].length));
    }

    float V(int c) => Mathf.Lerp(data[f0 * nch + c], data[f1 * nch + c], fu);
    float VA(int c) => Mathf.LerpAngle(data[f0 * nch + c], data[f1 * nch + c], fu);   // 角度通道（过 ±180 不打转）
    float N(int c) => data[(fu < 0.5f ? f0 : f1) * nch + c];
    bool Same(int c) => data[f0 * nch + c] == data[f1 * nch + c];

    public void Evaluate(float t)
    {
        time = t;
        if (!Ensure()) return;
        float ft = Mathf.Clamp(t * fps, 0f, frames - 1);
        f0 = Mathf.FloorToInt(ft); f1 = Mathf.Min(f0 + 1, frames - 1); fu = ft - f0;
        bool vis = N(C_VIS) > 0.5f; visible = vis;
        var rp = new Vector3(V(0), V(1), V(2)); float ryaw = VA(3);
        var rot = Quaternion.Euler(0f, ryaw, 0f);
        transform.SetPositionAndRotation(rp, rot);
        model.localPosition = Vector3.zero; model.localRotation = Quaternion.Euler(0f, yawOffset, 0f);
        var R = rot * Vector3.right; var F = rot * Vector3.forward;

        // 1) 复位成绑定姿势，再采样两段动作片段按权重混
        int fn = fu < 0.5f ? f0 : f1;
        int ca = (int)data[fn * nch + C_CA], cb = (int)data[fn * nch + C_CA + 2];
        // 片段时间：同一片段且相邻帧时间连续才插值（走路循环回卷 1.07→0 时取最近帧，不倒播）
        float ta = Same(C_CA) && Mathf.Abs(data[f1 * nch + C_CA + 1] - data[f0 * nch + C_CA + 1]) < 0.3f ? V(C_CA + 1) : data[fn * nch + C_CA + 1];
        float tb = Same(C_CA + 2) && Mathf.Abs(data[f1 * nch + C_CA + 3] - data[f0 * nch + C_CA + 3]) < 0.3f ? V(C_CA + 3) : data[fn * nch + C_CA + 3];
        float wb = Mathf.Clamp01(V(C_CA + 4));
        if (ca == cb) { ta = tb; wb = 1f; }
        if (!ClipOk(cb)) wb = 0f;
        if (!ClipOk(ca)) wb = ClipOk(cb) ? 1f : 0f;
        ResetRest();
        if (wb >= 0.999f) Sample(cb, tb);
        else if (wb <= 0.001f) Sample(ca, ta);
        else
        {
            Sample(ca, ta);
            for (int i = 0; i < bones.Count; i++) if (bones[i]) { bufR[i] = bones[i].localRotation; bufP[i] = bones[i].localPosition; }
            ResetRest();
            Sample(cb, tb);
            for (int i = 0; i < bones.Count; i++) if (bones[i])
                {
                    bones[i].localRotation = Quaternion.Slerp(bufR[i], bones[i].localRotation, wb);
                    bones[i].localPosition = Vector3.Lerp(bufP[i], bones[i].localPosition, wb);
                }
        }
        model.localPosition = Vector3.zero; model.localRotation = Quaternion.Euler(0f, yawOffset, 0f);
        float fb = nch > C_FB ? Mathf.Clamp01(V(C_FB)) : 0f;
        Vector3 cPos = pelvis ? pelvis.position : Vector3.zero; Quaternion cRot = pelvis ? pelvis.rotation : Quaternion.identity;
        var legs = new[] { thighL, calfL, footL, thighR, calfR, footR }; var legClip = new Quaternion[6];
        if (fb > 0f) for (int k = 0; k < 6; k++) if (legs[k]) legClip[k] = legs[k].localRotation;

        // 2) 髋：位置（水平跟根走、高度按权重覆盖）+ 去掉片段里的转身 + 额外前倾
        if (pelvis)
        {
            float pw = Mathf.Clamp01(V(C_PX + 3)), pp = V(C_PX + 4);
            var off = rot * new Vector3(V(C_PX), 0f, V(C_PX + 2));
            float clipY = pelvis.position.y;
            pelvis.position = new Vector3(rp.x + off.x, Mathf.Lerp(clipY, rp.y + V(C_PX + 1), pw), rp.z + off.z);
            var rel = Quaternion.Inverse(rot) * pelvis.rotation;
            var q = rel * Quaternion.Inverse(restPelvis);
            var fq = q * Vector3.forward; float yd = Mathf.Atan2(fq.x, fq.z) * Mathf.Rad2Deg;
            rel = Quaternion.AngleAxis(pp, Vector3.right) * Quaternion.AngleAxis(-yd, Vector3.up) * q * restPelvis;
            pelvis.rotation = rot * rel;
            if (fb > 0f) { pelvis.position = Vector3.Lerp(pelvis.position, cPos, fb); pelvis.rotation = Quaternion.Slerp(pelvis.rotation, cRot, fb); }
        }
        // 3) 脊柱：弯腰（绕身体右轴）、拧身（绕竖轴），三节分摊
        float lean = V(C_LEAN), tw = V(C_TWIST);
        var sp = new[] { spine1, spine2, spine3 }; var sh = new[] { 0.3f, 0.35f, 0.35f };
        for (int k = 0; k < 3; k++) if (sp[k]) sp[k].rotation = Quaternion.AngleAxis(tw * sh[k], Vector3.up) * Quaternion.AngleAxis(lean * sh[k], R) * sp[k].rotation;
        // 4) 两腿 IK：脚踝到规划的落脚点，膝盖朝脚尖方向（蹲/坐时往外分）
        float ko = V(C_KNEE);
        var tLf = new Vector3(V(C_LF), V(C_LF + 1), V(C_LF + 2)); var tRf = new Vector3(V(C_RF), V(C_RF + 1), V(C_RF + 2));
        // 腿够不着落脚点（跨大步、上下台阶时）→ 髋往下沉一点，最多 25 cm
        if (pelvis)
        {
            float drop = Mathf.Max(NeedDrop(thighL, calfL, footL, tLf), NeedDrop(thighR, calfR, footR, tRf));
            if (drop > 0f) pelvis.position -= Vector3.up * Mathf.Min(drop, 0.25f) * (1f - fb);
        }
        LegIK(thighL, calfL, footL, hingeL, hingeCL, restFootL, tLf, VA(C_LF + 3), V(C_LF + 4), -1f, ko, R);
        LegIK(thighR, calfR, footR, hingeR, hingeCR, restFootR, tRf, VA(C_RF + 3), V(C_RF + 4), 1f, ko, R);
        if (fb > 0f) for (int k = 0; k < 6; k++) if (legs[k]) legs[k].localRotation = Quaternion.Slerp(legs[k].localRotation, legClip[k], fb);
        footErrL = footL ? Vector3.Distance(footL.position, tLf) * (1f - fb) : 0f; footErrR = footR ? Vector3.Distance(footR.position, tRf) * (1f - fb) : 0f;
        // 5) 走路甩手
        float sw = V(C_SWING);
        if (Mathf.Abs(sw) > 0.01f)
        {
            if (upperR) upperR.rotation = Quaternion.AngleAxis(-sw, R) * upperR.rotation;
            if (upperL) upperL.rotation = Quaternion.AngleAxis(sw, R) * upperL.rotation;
        }
        // 5b) 练拳（整身跟片段）时头放平：仰头/低头只留 30%（-8°~+6°），侧歪只留 30%（±4°），颈 40%、头补足（12-14）
        if (fb > 0f && head && headUpLocal.sqrMagnitude > 0.5f) HeadLevel(fb, F);
        // 6) 看向 + 低头
        LookAt(new Vector3(V(C_LOOK), V(C_LOOK + 1), V(C_LOOK + 2)), V(C_LOOK + 3), ryaw, F);
        float hp = V(C_HP);
        if (head && Mathf.Abs(hp) > 0.01f)
        {
            var hf = head.TransformDirection(headFwdLocal); var hz = new Vector3(hf.x, 0f, hf.z);
            if (hz.sqrMagnitude < 1e-6f) hz = F;
            head.rotation = Quaternion.AngleAxis(hp, Vector3.Cross(Vector3.up, hz.normalized)) * head.rotation;
        }
        // 7) 两手 IK
        handErrR = ArmIK(upperR, lowerR, handR, thighR, calfR, C_HR, 1f, rp, R, F);
        handErrL = ArmIK(upperL, lowerL, handL, thighL, calfL, C_HL, -1f, rp, R, F);
        // 8) 显隐 + 道具
        if (rends != null) foreach (var r in rends) if (r && !r.name.Contains("碰撞")) r.enabled = vis;
        Props(t, vis, ryaw, R, F);
        lastEval = t;
    }

    static float NeedDrop(Transform th, Transform ca, Transform ft, Vector3 T)
    {
        if (!th || !ca || !ft) return 0f;
        float Lmax = (Vector3.Distance(th.position, ca.position) + Vector3.Distance(ca.position, ft.position)) * 0.985f;
        var v = T - th.position; if (v.magnitude <= Lmax) return 0f;
        float h = new Vector2(v.x, v.z).magnitude, vy = -v.y;          // vy：脚在髋下面多少
        if (h >= Lmax) return Mathf.Max(0f, vy);
        return Mathf.Max(0f, vy - Mathf.Sqrt(Lmax * Lmax - h * h));
    }

    void LegIK(Transform th, Transform ca, Transform ft, Vector3 hingeLocal, Vector3 hingeCalf, Quaternion footRest, Vector3 T, float fyaw, float fpitch, float side, float kneeOut, Vector3 R)
    {
        if (!th || !ca || !ft) return;
        var hip = th.position;
        float L1 = Vector3.Distance(th.position, ca.position), L2 = Vector3.Distance(ca.position, ft.position);
        var dv = T - hip; float d = dv.magnitude; if (d < 1e-4f) return;
        var uu = dv / d; d = Mathf.Clamp(d, Mathf.Abs(L1 - L2) + 1e-3f, L1 + L2 - 1e-4f);
        var fdir = Quaternion.Euler(0f, fyaw, 0f) * Vector3.forward;
        var pole = fdir + R * side * kneeOut * 0.9f;
        var v = pole - Vector3.Dot(pole, uu) * uu; if (v.sqrMagnitude < 1e-6f) v = Vector3.Cross(R, uu); v.Normalize();
        float a = (L1 * L1 - L2 * L2 + d * d) / (2f * d); float h = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
        var knee = hip + uu * a + v * h;
        var u1 = (ca.position - hip).normalized; var n1 = th.TransformDirection(hingeLocal);
        n1 = (n1 - Vector3.Dot(n1, u1) * u1).normalized;
        var u2 = (knee - hip).normalized; var n2 = Vector3.Cross(v, uu);
        n2 = (n2 - Vector3.Dot(n2, u2) * u2).normalized;
        if (n1.sqrMagnitude > 0.5f && n2.sqrMagnitude > 0.5f)
            th.rotation = Quaternion.LookRotation(u2, n2) * Quaternion.Inverse(Quaternion.LookRotation(u1, n1)) * th.rotation;
        var tgt = hip + uu * d;
        // 小腿也按膝盖转轴对齐（只用 FromTo 会让小腿绕自身扭一下，裤子在膝盖处会破洞）
        var u1c = (ft.position - ca.position).normalized; var n1c = ca.TransformDirection(hingeCalf);
        n1c = (n1c - Vector3.Dot(n1c, u1c) * u1c).normalized;
        var u2c = (tgt - ca.position).normalized; var n2c = (n2 - Vector3.Dot(n2, u2c) * u2c).normalized;
        if (n1c.sqrMagnitude > 0.5f && n2c.sqrMagnitude > 0.5f)
            ca.rotation = Quaternion.LookRotation(u2c, n2c) * Quaternion.Inverse(Quaternion.LookRotation(u1c, n1c)) * ca.rotation;
        else ca.rotation = Quaternion.FromToRotation(ft.position - ca.position, tgt - ca.position) * ca.rotation;
        ft.rotation = Quaternion.Euler(0f, fyaw, 0f) * Quaternion.AngleAxis(fpitch, Vector3.right) * footRest;
    }

    void HeadLevel(float w, Vector3 F)
    {
        var chain = new[] { neck, head }; var share = new[] { 0.4f, 1f };
        for (int k = 0; k < 2; k++)
        {
            if (!chain[k]) continue;
            var hf = head.TransformDirection(headFwdLocal);
            var hz = new Vector3(hf.x, 0f, hf.z); if (hz.sqrMagnitude < 1e-6f) hz = F;
            var rax = Vector3.Cross(Vector3.up, hz.normalized);
            float pc = Mathf.Asin(Mathf.Clamp(hf.y, -1f, 1f)) * Mathf.Rad2Deg;
            float pt = Mathf.Clamp(pc * 0.3f, -8f, 6f);
            chain[k].rotation = Quaternion.AngleAxis(-(pt - pc) * share[k] * w, rax) * chain[k].rotation;
            hf = head.TransformDirection(headFwdLocal);
            var hu = Vector3.ProjectOnPlane(head.TransformDirection(headUpLocal), hf);
            var wu = Vector3.ProjectOnPlane(Vector3.up, hf);
            if (hu.sqrMagnitude < 1e-6f || wu.sqrMagnitude < 1e-6f) continue;
            float roll = Vector3.SignedAngle(wu, hu, hf);
            float keep = Mathf.Clamp(roll * 0.3f, -4f, 4f);
            chain[k].rotation = Quaternion.AngleAxis((keep - roll) * share[k] * w, hf) * chain[k].rotation;
            if (k == 0) { dbgP0 = pc; dbgR0 = roll; }
        }
        var hf2 = head.TransformDirection(headFwdLocal);
        dbgP1 = Mathf.Asin(Mathf.Clamp(hf2.y, -1f, 1f)) * Mathf.Rad2Deg;
        dbgR1 = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, hf2), Vector3.ProjectOnPlane(head.TransformDirection(headUpLocal), hf2), hf2);
    }

    void LookAt(Vector3 lt, float lw, float ryaw, Vector3 F)
    {
        if (lw < 0.001f || !head) return;
        var d0 = lt - head.position; if (d0.sqrMagnitude < 1e-4f) return;
        float ay = Mathf.Atan2(d0.x, d0.z) * Mathf.Rad2Deg;
        float rel = Mathf.DeltaAngle(ryaw, ay);
        float w = lw * Mathf.Clamp01((150f - Mathf.Abs(rel)) / 40f);     // 在身后的不硬扭头
        if (w < 0.001f) return;
        rel = Mathf.Clamp(rel, -75f, 75f);
        var chain = new[] { spine3, neck, head }; var share = new[] { 0.2f, 0.375f, 1f };
        for (int k = 0; k < 3; k++)
        {
            if (!chain[k]) continue;
            var hf = head.TransformDirection(headFwdLocal);
            var want = (lt - head.position).normalized;
            float yc = Mathf.Atan2(hf.x, hf.z) * Mathf.Rad2Deg;
            float dy = Mathf.DeltaAngle(yc, ryaw + rel);
            float pc = Mathf.Asin(Mathf.Clamp(hf.y, -1f, 1f)) * Mathf.Rad2Deg;
            float pt = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(want.y, -1f, 1f)) * Mathf.Rad2Deg, -45f, 40f);
            var hz = new Vector3(hf.x, 0f, hf.z); if (hz.sqrMagnitude < 1e-6f) hz = F;
            var rax = Vector3.Cross(Vector3.up, hz.normalized);
            float f = share[k] * w;
            chain[k].rotation = Quaternion.AngleAxis(dy * f, Vector3.up) * Quaternion.AngleAxis(-(pt - pc) * f, rax) * chain[k].rotation;
        }
    }

    float ArmIK(Transform up, Transform lo, Transform hd, Transform th, Transform ca, int c0, float side, Vector3 rp, Vector3 R, Vector3 F)
    {
        float w = Mathf.Clamp01(V(c0 + 3));
        if (w < 0.001f || !up || !lo || !hd) return 0f;
        var T = rp + R * V(c0) + Vector3.up * V(c0 + 1) + F * V(c0 + 2);
        // 规划给的是手心要到的点；手骨在手心后面约 7 cm（和 Palm() 对应），往回收一点免得手插进桌面
        var pd = T - up.position; if (pd.sqrMagnitude > 1e-6f) T -= pd.normalized * 0.07f; T += Vector3.up * 0.02f;
        float s = Mathf.Clamp01(V(c0 + 4)); int mode = Mathf.RoundToInt(N(c0 + 5));
        if (s > 0.001f)
        {
            var S = T;
            if (mode == 2 && th && ca) S = Vector3.Lerp(th.position, ca.position, 0.62f) + Vector3.up * 0.07f + R * side * 0.02f;
            else if (mode == 3 && head) S = head.position + head.TransformDirection(headFwdLocal) * 0.11f + Vector3.up * 0.03f + R * side * 0.03f;
            T = Vector3.Lerp(T, S, s);
        }
        var oU = up.localRotation; var oL = lo.localRotation;
        var sh = up.position;
        float L1 = Vector3.Distance(up.position, lo.position), L2 = Vector3.Distance(lo.position, hd.position);
        var dv = T - sh; float d = dv.magnitude; if (d < 1e-4f) return 0f;
        var uu = dv / d; d = Mathf.Clamp(d, Mathf.Abs(L1 - L2) + 1e-3f, L1 + L2 - 1e-4f);
        var pole = -Vector3.up - F * 0.4f + R * side * 0.6f;
        var v = pole - Vector3.Dot(pole, uu) * uu; if (v.sqrMagnitude < 1e-6f) v = R * side; v.Normalize();
        float a = (L1 * L1 - L2 * L2 + d * d) / (2f * d); float h = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
        var elbow = sh + uu * a + v * h;
        up.rotation = Quaternion.FromToRotation(lo.position - sh, elbow - sh) * up.rotation;
        var tgt = sh + uu * d;
        lo.rotation = Quaternion.FromToRotation(hd.position - lo.position, tgt - lo.position) * lo.rotation;
        float err = Vector3.Distance(hd.position, T);
        if (w < 0.999f)
        {
            var iU = up.localRotation; var iL = lo.localRotation;
            up.localRotation = Quaternion.Slerp(oU, iU, w); lo.localRotation = Quaternion.Slerp(oL, iL, w);
        }
        return w > 0.95f ? err : 0f;
    }

    Vector3 Palm(Transform hd, Transform lo)
    {
        if (!hd) return transform.position;
        var dir = lo ? (hd.position - lo.position).normalized : Vector3.down;
        return hd.position + dir * 0.07f - Vector3.up * 0.02f;
    }

    void Props(float t, bool vis, float ay, Vector3 R, Vector3 F)
    {
        foreach (var p in props)
        {
            if (p == null || !p.tr) continue;
            PropEv e = null;
            foreach (var x in p.ev) { if (x.t <= t + 1e-4f) e = x; else break; }
            string m = e != null ? e.m : "H";
            bool attached = m == "R" || m == "L" || m == "B" || m == "U" || m == "S";
            bool show = m != "H" && (!attached || vis);
            if (p.rends != null) foreach (var r in p.rends) if (r) r.enabled = show;
            if (!show) continue;
            if (m == "W")
            {
                var pos = new Vector3(e.x, e.y, e.z);
                if (p.clone) { p.tr.rotation = p.origRot; p.tr.position = pos - p.origRot * p.topOff; }
                else { p.tr.rotation = Quaternion.Euler(0f, e.yaw, 0f); p.tr.position = pos + Vector3.up * p.halfH; }
                continue;
            }
            Vector3 at; float yaw = ay;
            if (m == "R") at = Palm(handR, lowerR);
            else if (m == "L") at = Palm(handL, lowerL);
            else if (m == "B") at = (Palm(handR, lowerR) + Palm(handL, lowerL)) * 0.5f;
            else if (m == "U") { at = (upperL && lowerL ? Vector3.Lerp(upperL.position, lowerL.position, 0.9f) : transform.position + Vector3.up) + R * 0.06f - Vector3.up * 0.02f; yaw += p.longX ? 90f : 0f; }
            else at = (clavL ? clavL.position : transform.position + Vector3.up * 1.4f) + Vector3.up * 0.06f - F * 0.17f;
            if (p.clone)
            {
                var q = Quaternion.Euler(0f, yaw - p.origYaw, 0f) * p.origRot;
                p.tr.rotation = q; p.tr.position = at - q * p.centerOff;
            }
            else { p.tr.rotation = Quaternion.Euler(0f, yaw, 0f); p.tr.position = at; }
        }
    }

    // 批处理出图用：蒙皮网格在批处理里只在第一次渲染时算一次，之后骨骼再动也不重算（画面会冻在第 0 秒的姿势、整体平移）。
    // 所以每帧把当前姿势 BakeMesh 成普通网格来渲染，原蒙皮网格出图期间关掉。
    [NonSerialized] List<SkinnedMeshRenderer> bSmr; [NonSerialized] List<MeshRenderer> bMr; [NonSerialized] List<Mesh> bMesh;

    public void BeginBakedRender()
    {
        EndBakedRender();
        bSmr = new List<SkinnedMeshRenderer>(); bMr = new List<MeshRenderer>(); bMesh = new List<Mesh>();
        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!smr.sharedMesh || smr.name.Contains("碰撞")) continue;
            var go = new GameObject("bake_" + smr.name) { hideFlags = HideFlags.DontSave, layer = smr.gameObject.layer };
            go.transform.SetParent(transform.parent, false);
            var mesh = new Mesh { name = "bake_" + smr.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = smr.sharedMaterials; mr.shadowCastingMode = smr.shadowCastingMode; mr.receiveShadows = smr.receiveShadows;
            mr.enabled = false;
            bSmr.Add(smr); bMr.Add(mr); bMesh.Add(mesh);
        }
    }

    public void BakeNow()
    {
        if (bSmr == null) return;
        for (int i = 0; i < bSmr.Count; i++)
        {
            var smr = bSmr[i]; bool on = visible && smr.gameObject.activeInHierarchy;
            if (on)
            {
                smr.BakeMesh(bMesh[i], false); bMesh[i].RecalculateBounds();
                bMr[i].transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            }
            bMr[i].enabled = on; smr.enabled = false;
        }
    }

    public void EndBakedRender()
    {
        if (bSmr == null) return;
        for (int i = 0; i < bSmr.Count; i++)
        {
            if (bSmr[i]) bSmr[i].enabled = visible;
            if (bMr[i]) DestroyImmediate(bMr[i].gameObject);
            if (bMesh[i]) DestroyImmediate(bMesh[i]);
        }
        bSmr = null; bMr = null; bMesh = null;
    }

    public void Tick(float dt)
    {
        if (playing) { time += dt; if (time > duration) time = 0f; }
        if (!Mathf.Approximately(time, lastEval)) Evaluate(time);
    }

    void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }
    void OnValidate() { lastEval = -1f; }
}
