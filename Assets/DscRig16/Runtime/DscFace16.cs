// 第十六版 · 表情混合与叠加
// 通道统一用 ARKit 52 名 + 口型 V_*；每个网格按名字自动映射（ARKit / 混元系 V_ Smile Frown tun_open Blink_L / Rocketbox AA_VI_* AK_*），缺的按规则替代。
// 叠加顺序（后面的层按规则覆盖/叠加前面的）：
//  ① 心情（常驻，慢变 0.6 s）  ② 表情脉冲（起/停/收，可多个叠加）  → 情绪层 E = 求和后夹到 [0,1]
//  ③ 说话（口型）：嘴部情绪键按说话强度压到 40%（微笑保留 60%），口型与情绪相加，jawOpen 取较大
//  ④ 视线：eyeLook* 由 DscRig16 的眼睛角度直接给（覆盖）；往下看 → 眼皮跟着下垂（eyeBlink+0.25），eyeWide 收掉
//  ⑤ 眨眼：自动（心情决定频率）+ 大幅扫视时眨；取 max，眨眼时 eyeWide 归零
//  ⑥ 冲突：微笑/撇嘴互相抵消、mouthClose≤jawOpen、嘟嘴+噘嘴≤1、嘴部总量上限 1.8
//  ⑦ 平滑：眼 30/s、嘴 18/s、眉 10/s、颊 8/s（眨眼不平滑）
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

public sealed class DscFace16
{
    public static readonly string[] CH = {
        "eyeBlinkLeft","eyeLookDownLeft","eyeLookInLeft","eyeLookOutLeft","eyeLookUpLeft","eyeSquintLeft","eyeWideLeft",
        "eyeBlinkRight","eyeLookDownRight","eyeLookInRight","eyeLookOutRight","eyeLookUpRight","eyeSquintRight","eyeWideRight",
        "jawForward","jawLeft","jawRight","jawOpen","mouthClose","mouthFunnel","mouthPucker","mouthLeft","mouthRight",
        "mouthSmileLeft","mouthSmileRight","mouthFrownLeft","mouthFrownRight","mouthDimpleLeft","mouthDimpleRight",
        "mouthStretchLeft","mouthStretchRight","mouthRollLower","mouthRollUpper","mouthShrugLower","mouthShrugUpper",
        "mouthPressLeft","mouthPressRight","mouthLowerDownLeft","mouthLowerDownRight","mouthUpperUpLeft","mouthUpperUpRight",
        "browDownLeft","browDownRight","browInnerUp","browOuterUpLeft","browOuterUpRight","cheekPuff","cheekSquintLeft","cheekSquintRight",
        "noseSneerLeft","noseSneerRight","tongueOut",
        "V_AA","V_E","V_I","V_O","V_U","V_MBP","V_FV" };
    static readonly Dictionary<string, int> IX = new Dictionary<string, int>();
    static DscFace16() { for (int i = 0; i < CH.Length; i++) IX[CH[i]] = i; }
    public static int I(string c) => IX.TryGetValue(c, out var i) ? i : -1;
    static readonly int N = CH.Length;

    // 表情预设（ARKit 通道）
    public static readonly Dictionary<string, Dictionary<string, float>> Presets = new Dictionary<string, Dictionary<string, float>> {
        {"微笑", P("mouthSmileLeft",.7f,"mouthSmileRight",.7f,"cheekSquintLeft",.35f,"cheekSquintRight",.35f,"eyeSquintLeft",.15f,"eyeSquintRight",.15f)},
        {"大笑", P("mouthSmileLeft",.95f,"mouthSmileRight",.95f,"jawOpen",.28f,"cheekSquintLeft",.6f,"cheekSquintRight",.6f,"eyeSquintLeft",.45f,"eyeSquintRight",.45f,"mouthUpperUpLeft",.2f,"mouthUpperUpRight",.2f)},
        {"悲伤", P("mouthFrownLeft",.55f,"mouthFrownRight",.55f,"browInnerUp",.75f,"mouthShrugLower",.25f,"eyeSquintLeft",.1f,"eyeSquintRight",.1f)},
        {"生气", P("browDownLeft",.85f,"browDownRight",.85f,"noseSneerLeft",.45f,"noseSneerRight",.45f,"mouthPressLeft",.45f,"mouthPressRight",.45f,"eyeSquintLeft",.3f,"eyeSquintRight",.3f,"jawForward",.1f)},
        {"惊讶", P("browInnerUp",.8f,"browOuterUpLeft",.75f,"browOuterUpRight",.75f,"eyeWideLeft",.65f,"eyeWideRight",.65f,"jawOpen",.3f)},
        {"担忧", P("browInnerUp",.6f,"mouthStretchLeft",.2f,"mouthStretchRight",.2f,"mouthPressLeft",.2f,"mouthPressRight",.2f)},
        {"肃穆", P("browDownLeft",.2f,"browDownRight",.2f,"mouthPressLeft",.3f,"mouthPressRight",.3f,"mouthRollLower",.1f)},
        {"思考", P("browDownLeft",.3f,"browOuterUpRight",.35f,"mouthPucker",.15f,"mouthRollLower",.12f,"eyeSquintLeft",.12f,"eyeSquintRight",.12f,"mouthLeft",.12f)},
        {"恐惧", P("eyeWideLeft",.75f,"eyeWideRight",.75f,"browInnerUp",.85f,"mouthStretchLeft",.5f,"mouthStretchRight",.5f,"jawOpen",.12f)},
        {"厌恶", P("noseSneerLeft",.7f,"noseSneerRight",.7f,"mouthUpperUpLeft",.45f,"mouthUpperUpRight",.45f,"browDownLeft",.3f,"browDownRight",.3f)},
        {"疲惫", P("eyeBlinkLeft",.35f,"eyeBlinkRight",.35f,"browInnerUp",.2f,"mouthShrugLower",.1f)},
    };
    static Dictionary<string, float> P(params object[] a) { var d = new Dictionary<string, float>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = (float)a[i + 1]; return d; }
    // 口型缺 V_* 键时用 ARKit 组合
    static readonly Dictionary<string, Dictionary<string, float>> VisemeArkit = new Dictionary<string, Dictionary<string, float>> {
        {"V_AA", P("jawOpen",.55f,"mouthLowerDownLeft",.2f,"mouthLowerDownRight",.2f)},
        {"V_E",  P("jawOpen",.25f,"mouthStretchLeft",.4f,"mouthStretchRight",.4f,"mouthSmileLeft",.15f,"mouthSmileRight",.15f)},
        {"V_I",  P("jawOpen",.15f,"mouthStretchLeft",.3f,"mouthStretchRight",.3f,"mouthSmileLeft",.25f,"mouthSmileRight",.25f)},
        {"V_O",  P("jawOpen",.3f,"mouthFunnel",.6f)},
        {"V_U",  P("jawOpen",.1f,"mouthPucker",.75f,"mouthFunnel",.25f)},
        {"V_MBP",P("mouthClose",.3f,"mouthPressLeft",.5f,"mouthPressRight",.5f)},
        {"V_FV", P("mouthRollLower",.55f,"mouthUpperUpLeft",.2f,"mouthUpperUpRight",.2f,"jawOpen",.05f)},
    };
    static readonly string[] Vis = { "V_AA", "V_E", "V_I", "V_O", "V_U", "V_MBP", "V_FV" };

    // ---------- 映射 ----------
    sealed class Bind { public SkinnedMeshRenderer r; public int k; public float s; }
    readonly List<Bind>[] map = new List<Bind>[N];
    readonly List<SkinnedMeshRenderer> meshes = new List<SkinnedMeshRenderer>();
    readonly List<int[]> touched = new List<int[]>();
    public bool hasEyes, hasBlink, hasVisemeKeys, hasArkitMouth;
    public int mappedChannels;
    public string report = "";

    static string Norm(string s)
    {
        s = s.Split('.')[s.Split('.').Length - 1];
        s = Regex.Replace(s, @"^(AK|AA_VI|ak|aa_vi)_?\d*_?", "");
        return Regex.Replace(s, "[^A-Za-z0-9]", "").ToLowerInvariant();
    }
    public void Build(Transform root)
    {
        for (int i = 0; i < N; i++) map[i] = new List<Bind>();
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var m = r.sharedMesh; if (!m || m.blendShapeCount == 0) continue;
            var names = new Dictionary<string, int>();
            for (int k = 0; k < m.blendShapeCount; k++) { var n = Norm(m.GetBlendShapeName(k)); if (!names.ContainsKey(n)) names[n] = k; }
            bool used = false;
            void Add(string ch, string key, float s) { if (names.TryGetValue(key, out var k)) { map[I(ch)].Add(new Bind { r = r, k = k, s = s }); used = true; } }
            bool Has(string key) => names.ContainsKey(key);
            foreach (var c in CH)
            {
                string n = Norm(c);
                if (Has(n)) { Add(c, n, 1f); continue; }
                // 替代规则
                switch (c)
                {
                    case "eyeBlinkLeft": if (Has("blinkl")) Add(c, "blinkl", 1); else if (Has("eyeblinkl")) Add(c, "eyeblinkl", 1); else if (Has("blink")) Add(c, "blink", .5f); else if (Has("eyesclosed")) Add(c, "eyesclosed", .5f); break;
                    case "eyeBlinkRight": if (Has("blinkr")) Add(c, "blinkr", 1); else if (Has("eyeblinkr")) Add(c, "eyeblinkr", 1); else if (Has("blink")) Add(c, "blink", .5f); else if (Has("eyesclosed")) Add(c, "eyesclosed", .5f); break;
                    case "mouthSmileLeft": case "mouthSmileRight": if (Has("smile")) Add(c, "smile", .5f); else if (Has("mouthsmile")) Add(c, "mouthsmile", .5f); break;
                    case "mouthFrownLeft": case "mouthFrownRight": if (Has("frown")) Add(c, "frown", .5f); else if (Has("mouthfrown")) Add(c, "mouthfrown", .5f); break;
                    case "jawOpen": if (Has("tunopen")) Add(c, "tunopen", 1f); else if (Has("mouthopen")) Add(c, "mouthopen", 1f); break;
                    case "V_AA": if (Has("vaa")) Add(c, "vaa", 1); else if (Has("aa")) Add(c, "aa", 1); break;
                    case "V_E": if (Has("ve")) Add(c, "ve", 1); else if (Has("e")) Add(c, "e", 1); break;
                    case "V_I": if (Has("vi")) Add(c, "vi", 1); else if (Has("ih")) Add(c, "ih", 1); break;
                    case "V_O": if (Has("vo")) Add(c, "vo", 1); else if (Has("oh")) Add(c, "oh", 1); break;
                    case "V_U": if (Has("vu")) Add(c, "vu", 1); else if (Has("ou")) Add(c, "ou", 1); break;
                    case "V_MBP": if (Has("vmbp")) Add(c, "vmbp", 1); else if (Has("pp")) Add(c, "pp", 1); break;
                    case "V_FV": if (Has("vfv")) Add(c, "vfv", 1); else if (Has("ff")) Add(c, "ff", 1); break;
                }
            }
            if (used) { meshes.Add(r); }
        }
        hasEyes = map[I("eyeLookOutLeft")].Count > 0 && map[I("eyeLookUpLeft")].Count > 0;
        hasBlink = map[I("eyeBlinkLeft")].Count > 0;
        hasVisemeKeys = map[I("V_AA")].Count > 0;
        hasArkitMouth = map[I("mouthFunnel")].Count > 0 && map[I("jawOpen")].Count > 0;
        mappedChannels = 0; foreach (var l in map) if (l.Count > 0) mappedChannels++;
        report = $"网格{meshes.Count} 通道{mappedChannels}/{N} 眼球{(hasEyes ? "有" : "无")} 眨眼{(hasBlink ? "有" : "无")} 口型{(hasVisemeKeys ? "V_键" : hasArkitMouth ? "ARKit组合" : "仅张嘴")}";
    }

    // ---------- 状态 ----------
    readonly float[] cur = new float[N], tgt = new float[N], E = new float[N], S = new float[N];
    readonly Dictionary<string, float> mood = new Dictionary<string, float>(), moodCur = new Dictionary<string, float>();
    sealed class PulseEv { public Dictionary<string, float> p; public float peak, t0, a, h, r; }
    readonly List<PulseEv> pulses = new List<PulseEv>();
    readonly float[] vis = new float[Vis.Length], visIn = new float[Vis.Length];
    public float visemeArkitGain = 1.5f;       // 口型叠加 ARKit 组合的强度
    public float speechLevel;                  // 外部或音频分析给的说话强度 0..1
    float speechCur, blink, blinkT = -1, nextBlink = 2f, vNoise;
    public AudioSource audio;
    readonly float[] buf = new float[256], spec = new float[256];

    public void SetMood(string preset, float w) { if (Presets.ContainsKey(preset)) mood[preset] = Mathf.Clamp01(w); }
    public void Pulse(string preset, float peak, float a, float h, float r) { if (Presets.TryGetValue(preset, out var p)) pulses.Add(new PulseEv { p = p, peak = peak, t0 = DscRig16.T, a = a, h = h, r = r }); }
    public void SetViseme(string v, float w) { int i = Array.IndexOf(Vis, v); if (i >= 0) visIn[i] = Mathf.Clamp01(w); }

    static bool Mouth(string c) => c.StartsWith("mouth") || c.StartsWith("jaw") || c.StartsWith("V_") || c == "cheekPuff" || c == "tongueOut";
    static float Rate(string c) => c.StartsWith("eye") ? 30f : Mouth(c) ? 18f : c.StartsWith("brow") ? 10f : 8f;

    public void Step(float dt, DscRig16 rig)
    {
        float t = DscRig16.T;
        Array.Clear(E, 0, N); Array.Clear(S, 0, N);
        // ① 心情
        foreach (var k in mood.Keys) { moodCur.TryGetValue(k, out var v); moodCur[k] = Mathf.MoveTowards(v, mood[k], dt / .6f); }
        foreach (var kv in moodCur) Acc(E, Presets[kv.Key], kv.Value);
        // ② 脉冲
        for (int i = pulses.Count - 1; i >= 0; i--)
        {
            var p = pulses[i]; float u = t - p.t0, env;
            if (u < p.a) env = Mathf.SmoothStep(0, 1, u / p.a); else if (u < p.a + p.h) env = 1; else if (u < p.a + p.h + p.r) env = Mathf.SmoothStep(1, 0, (u - p.a - p.h) / p.r); else { pulses.RemoveAt(i); continue; }
            Acc(E, p.p, env * p.peak);
        }
        for (int i = 0; i < N; i++) E[i] = Mathf.Clamp01(E[i]);
        // ③ 说话
        AudioDrive(dt);
        speechCur = Mathf.MoveTowards(speechCur, Mathf.Clamp01(speechLevel), dt * 8f);
        for (int i = 0; i < Vis.Length; i++) vis[i] = Mathf.Lerp(vis[i], visIn[i] * (speechCur > .01f ? 1 : 0), 1f - Mathf.Exp(-dt * 20f));
        if (speechCur > .01f && Sum(visIn) < .01f) Babble(dt); // 只有强度没有口型：随机音节
        for (int i = 0; i < Vis.Length; i++)
        {
            if (vis[i] < 1e-3f) continue;
            // 12-17：混元头的 V_ 键幅度只有 1–2 mm（Blender 里靠驱动器叠 jawOpen），所以总是叠上 ARKit 组合（jawOpen 12 mm 级）
            Acc(S, VisemeArkit[Vis[i]], vis[i] * visemeArkitGain);
            if (hasVisemeKeys) S[I(Vis[i])] += vis[i];
        }
        float s = speechCur;
        for (int i = 0; i < N; i++)
        {
            string c = CH[i];
            if (Mouth(c) && !c.StartsWith("V_")) E[i] *= c.StartsWith("mouthSmile") ? 1f - .4f * s : 1f - .6f * s;
            tgt[i] = c == "jawOpen" ? Mathf.Max(E[i], S[i]) : E[i] + S[i];
        }
        // ④ 视线
        if (rig)
        {
            rig.eyesAvailable = hasEyes;
            float yaw = rig.eyeYaw, pitch = rig.eyePitch;
            float rR = Mathf.Clamp01(yaw / 30f), rL = Mathf.Clamp01(-yaw / 30f), up = Mathf.Clamp01(pitch / 20f), dn = Mathf.Clamp01(-pitch / 25f);
            Set("eyeLookOutRight", rR); Set("eyeLookInLeft", rR); Set("eyeLookOutLeft", rL); Set("eyeLookInRight", rL);
            Set("eyeLookUpLeft", up); Set("eyeLookUpRight", up); Set("eyeLookDownLeft", dn); Set("eyeLookDownRight", dn);
            Add("eyeBlinkLeft", .25f * dn); Add("eyeBlinkRight", .25f * dn);
            Mul("eyeWideLeft", 1 - dn); Mul("eyeWideRight", 1 - dn); Add("eyeWideLeft", .12f * up); Add("eyeWideRight", .12f * up);
            if (rig.saccade > 25f && blinkT < 0 && UnityEngine.Random.value < .5f) blinkT = t;
        }
        // ⑤ 眨眼：平静 12 次/分，紧张（恐惧/惊讶/生气）20 次/分
        float tense = 0; foreach (var k in new[] { "恐惧", "惊讶", "生气", "担忧" }) if (moodCur.TryGetValue(k, out var v)) tense = Mathf.Max(tense, v);
        if (blinkT < 0 && t > nextBlink) { blinkT = t; nextBlink = t + UnityEngine.Random.Range(2.2f, 6.5f) / (1 + tense) + (UnityEngine.Random.value < .15f ? -1.5f : 0f); }
        if (blinkT >= 0)
        {
            float u = t - blinkT;
            blink = u < .06f ? Mathf.SmoothStep(0, 1, u / .06f) : u < .10f ? 1 : u < .22f ? Mathf.SmoothStep(1, 0, (u - .10f) / .12f) : 0;
            if (u >= .22f) { blinkT = -1; if (nextBlink < t) nextBlink = t + .25f; }
        }
        else blink = 0;
        int bl = I("eyeBlinkLeft"), br = I("eyeBlinkRight");
        // ⑥ 冲突
        Cancel("mouthSmileLeft", "mouthFrownLeft"); Cancel("mouthSmileRight", "mouthFrownRight");
        Cap2("mouthPucker", "mouthFunnel", 1f);
        tgt[I("mouthClose")] = Mathf.Min(tgt[I("mouthClose")], tgt[I("jawOpen")] + .05f);
        float ms = 0; for (int i = 0; i < N; i++) if (Mouth(CH[i]) && !CH[i].StartsWith("V_")) ms += tgt[i];
        if (ms > 1.8f) for (int i = 0; i < N; i++) if (Mouth(CH[i]) && !CH[i].StartsWith("V_")) tgt[i] *= 1.8f / ms;
        // 微动：眉/眼角 0–4% 噪声，避免木脸
        vNoise += dt * .35f;
        Add("browInnerUp", .04f * Mathf.PerlinNoise(vNoise, 1.3f)); Add("eyeSquintLeft", .03f * Mathf.PerlinNoise(vNoise, 7.1f)); Add("eyeSquintRight", .03f * Mathf.PerlinNoise(vNoise, 7.1f));
        for (int i = 0; i < N; i++) tgt[i] = Mathf.Clamp01(tgt[i]);
        // ⑦ 平滑 + 眨眼（不平滑）
        for (int i = 0; i < N; i++) cur[i] = Mathf.Lerp(cur[i], tgt[i], 1f - Mathf.Exp(-dt * Rate(CH[i])));
        cur[bl] = Mathf.Max(cur[bl], blink); cur[br] = Mathf.Max(cur[br], blink);
        if (blink > 0) { cur[I("eyeWideLeft")] *= 1 - blink; cur[I("eyeWideRight")] *= 1 - blink; }
        Write();
    }
    public float Value(string c) { int i = I(c); return i >= 0 ? cur[i] : 0; }

    void Set(string c, float v) => tgt[I(c)] = v;
    void Add(string c, float v) => tgt[I(c)] += v;
    void Mul(string c, float v) => tgt[I(c)] *= v;
    void Cancel(string a, string b) { int i = I(a), j = I(b); float m = Mathf.Min(tgt[i], tgt[j]); tgt[i] -= m; tgt[j] -= m; }
    void Cap2(string a, string b, float cap) { int i = I(a), j = I(b); float s = tgt[i] + tgt[j]; if (s > cap) { tgt[i] *= cap / s; tgt[j] *= cap / s; } }
    static void Acc(float[] arr, Dictionary<string, float> p, float w) { if (w <= 0) return; foreach (var kv in p) { int i = I(kv.Key); if (i >= 0) arr[i] += kv.Value * w; } }
    static float Sum(float[] a) { float s = 0; foreach (var x in a) s += x; return s; }

    // 只有说话强度时：每 0.09–0.2 s 换一个音节
    float nextSyl; int syl;
    void Babble(float dt)
    {
        if (DscRig16.T > nextSyl) { syl = UnityEngine.Random.value < .2f ? 5 : UnityEngine.Random.Range(0, 5); nextSyl = DscRig16.T + UnityEngine.Random.Range(.09f, .2f); }
        for (int i = 0; i < Vis.Length; i++) vis[i] = Mathf.Lerp(vis[i], i == syl ? .55f + .35f * speechCur : 0, 1f - Mathf.Exp(-dt * 22f));
    }
    // 有 AudioSource 在放：响度→强度，频谱重心→口型（低=O/U，中=AA，高=E/I，突起前的静默=MBP）
    float prevE;
    void AudioDrive(float dt)
    {
        if (!audio || !audio.isPlaying) return;
        audio.GetOutputData(buf, 0); float rms = 0; foreach (var x in buf) rms += x * x; rms = Mathf.Sqrt(rms / buf.Length);
        float e = Mathf.Clamp01((rms - .01f) * 10f);
        speechLevel = e > .02f ? Mathf.Max(e, .3f) : 0f;
        audio.GetSpectrumData(spec, 0, FFTWindow.BlackmanHarris);
        float hz = AudioSettings.outputSampleRate * .5f / spec.Length, lo = 0, mid = 0, hi = 0;
        for (int i = 1; i < spec.Length; i++) { float f = i * hz; if (f < 500) lo += spec[i]; else if (f < 2000) mid += spec[i]; else if (f < 6000) hi += spec[i]; }
        float tot = lo + mid + hi + 1e-6f; lo /= tot; mid /= tot; hi /= tot;
        Array.Clear(visIn, 0, visIn.Length);
        if (e < .03f && prevE < .03f) { visIn[5] = .35f; }
        else { visIn[0] = e * mid * 1.6f; visIn[3] = e * lo * 1.2f; visIn[4] = e * lo * .5f; visIn[1] = e * hi * 1.3f; visIn[2] = e * hi * .6f; }
        prevE = e;
    }
    void Write()
    {
        for (int i = 0; i < N; i++)
        {
            var l = map[i]; if (l.Count == 0) continue;
            foreach (var b in l) acc[(b.r, b.k)] = (acc.TryGetValue((b.r, b.k), out var v) ? v : 0f) + cur[i] * b.s;
        }
        foreach (var kv in acc) if (kv.Key.Item1) kv.Key.Item1.SetBlendShapeWeight(kv.Key.Item2, Mathf.Clamp01(kv.Value) * 100f);
        acc.Clear();
    }
    readonly Dictionary<(SkinnedMeshRenderer, int), float> acc = new Dictionary<(SkinnedMeshRenderer, int), float>();
}
