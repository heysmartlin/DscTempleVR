// 不戴头显的自动测试：只有带 intent extra dsctest=... 启动时才挂上（正式启动不受影响）。
//   am start -n <包名>/com.unity3d.player.UnityPlayerActivity --es dsctest gate,tour   （nogate = 不加载正门附加场景做基线）
//   gate  = 线稿模式 fixedView 站 S2，脚本访客走长路线两趟，记鸟群状态
//   tour  = S1–S5 每站 4 个朝向各测 8 秒帧率
//   noprops = 先关掉 Temple 里的 S2 婚礼摆件（量摆件自己的帧率开销）
//   dog   = （加 dogfield 再测实地模式）站 S5 对着互动狗：自然迎客 + 握手/趴/打滚/转圈/坐/睡/嗅 各一段，记帧率和狗的状态，最后关掉狗测基线
//   dogab = 虚拟版对照：狗坐脚边、镜头不动，轮换毛 12/8/6 层和关狗
//   field = 实地模式：模拟点校准验证 + 锚点/透视探测 + 佩戴者（脚本驱动头）走路线 + 帧率
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dsc.Birds;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DscHmdTest : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var t = DscLaunch.Test;
        if (string.IsNullOrEmpty(t) || FindObjectOfType<DscHmdTest>()) return;
        var g = new GameObject("DscHmdTest"); DontDestroyOnLoad(g); g.AddComponent<DscHmdTest>().spec = t;
    }

    // 访客长路线（Unity 世界 x,z）：街面东侧 → 门前 → 门槛外 → 门洞 → 门内 → 屏门前 → 天井
    public static Vector2[] Path = { new Vector2(-8.5f, -20.5f), new Vector2(-12.25f, -18.3f), new Vector2(-12.25f, -16.0f), new Vector2(-12.25f, -15.05f), new Vector2(-12.25f, -14.2f), new Vector2(-14.35f, -14.0f), new Vector2(-14.35f, -12.0f), new Vector2(-14.35f, -11.5f) };
    public static string[] PathName = { "street", "front", "sill_out", "door", "door_in", "screen_w", "screen_n", "court" };
    public static Vector2 Far = new Vector2(-6.5f, -27f);

    public string spec;
    TempleVR tv; BirdSpawnPoint sp; BoxCollider[] noGo = new BoxCollider[0];
    int errs, frames; float fpsWin, fps1s;
    readonly Dictionary<BirdBrain, Vector3> home = new Dictionary<BirdBrain, Vector3>();
    readonly Dictionary<BirdBrain, float> react = new Dictionary<BirdBrain, float>(), maxMove = new Dictionary<BirdBrain, float>();

    bool Has(string k) => spec.Split(',').Contains(k);
    void OnEnable() { Application.logMessageReceived += OnLog; }
    void OnDisable() { Application.logMessageReceived -= OnLog; }
    void OnLog(string c, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception) errs++; }
    void Update() { frames++; fpsWin += Time.unscaledDeltaTime; if (fpsWin >= 1f) { fps1s = frames / fpsWin; frames = 0; fpsWin = 0f; } }

    IEnumerator Start()
    {
        Debug.Log("DSC_TEST start spec=" + spec);
        if (Has("noprops"))
        {
            int n = 0;
            foreach (var r in SceneManager.GetSceneByName("Temple").GetRootGameObjects()) if (r.name.StartsWith("S2_婚礼摆件")) { r.SetActive(false); n++; }
            Debug.Log("DSC_TEST noprops off=" + n);
        }
        yield return new WaitForSeconds(5f);
        tv = FindObjectOfType<TempleVR>(); sp = FindObjectOfType<BirdSpawnPoint>();
        Debug.Log("DSC_TEST scenes=" + SceneManager.sceneCount + " birds=" + BirdBrain.All.Count + " field=" + (FieldMode.I != null));
        if (Has("gate")) yield return Gate();
        if (Has("dog")) yield return Dog();
        if (Has("dogab")) yield return DogAB();
        if (Has("tour")) yield return Tour();
        if (Has("field")) yield return Field();
        Debug.Log("DSC_TEST DONE errs=" + errs);
    }

    void Init(string tag)
    {
        home.Clear(); foreach (var b in BirdBrain.All) if (b) home[b] = b.transform.position;
        noGo = sp ? sp.AllNoGo() : new BoxCollider[0];
        int voice = home.Keys.Count(b => b.voice), clips = home.Keys.Sum(b => b.calls != null ? b.calls.Length : 0), leash = home.Keys.Count(b => b.leashHome);
        Debug.Log("DSC_GATE INIT " + tag + " birds=" + home.Count + " voice=" + voice + " clips=" + clips + " leash=" + leash + " noGo=" + noGo.Length + " area=" + (sp && sp.area ? 1 : 0) + " listeners=" + FindObjectsOfType<AudioListener>().Length + " errorsSoFar=" + errs);
    }

    static bool InBox(BoxCollider b, Vector3 p, bool flat)
    {
        var l = b.transform.InverseTransformPoint(p) - b.center; var h = b.size * .5f;
        return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.z) <= h.z && (flat || Mathf.Abs(l.y) <= h.y + .3f);
    }

    void Stats(string ph, Vector3 g)
    {
        var c = new Dictionary<string, int>(); int viol = 0, outA = 0, near = 0, hin = 0, play = 0, chN = 0; float hen = -1, duck = -1, roo = -1, chSum = 0; string rooSt = "-";
        foreach (var kv in home)
        {
            var b = kv.Key; if (!b) continue; var p = b.transform.position; var s = b.Now.ToString();
            c[s] = c.TryGetValue(s, out var n) ? n + 1 : 1;
            foreach (var nb in noGo) if (nb && InBox(nb, p, false)) { viol++; break; }
            if (sp && sp.area && !InBox(sp.area, p, true)) outA++;
            if (BirdGuests.Flat(p, g) < 1.2f) near++;
            float d = BirdGuests.Flat(p, kv.Value); if (d < 0.8f) hin++;
            if (b.kind == BirdKind.Hen) hen = d; else if (b.kind == BirdKind.Duck) duck = d; else if (b.kind == BirdKind.Rooster) { roo = d; rooSt = s; } else { chSum += d; chN++; }
            maxMove[b] = Mathf.Max(maxMove.TryGetValue(b, out var mm) ? mm : 0f, d);
            if (b.voice && b.voice.isPlaying) play++;
        }
        var st = string.Join(" ", c.OrderByDescending(k => k.Value).Select(k => k.Key + ":" + k.Value));
        Debug.Log("DSC_GATE T t=" + Time.time.ToString("0") + " ph=" + ph + " v=(" + g.x.ToString("0.0") + "," + g.z.ToString("0.0") + ") fps=" + fps1s.ToString("0") + " st=[" + st + "] viol=" + viol + " out=" + outA + " near=" + near + " playing=" + play + " err=" + errs + " home_in=" + hin + "/" + home.Count + " hen_home=" + hen.ToString("0.00") + " duck_home=" + duck.ToString("0.00") + " chick_home_avg=" + (chN > 0 ? chSum / chN : 0).ToString("0.00") + " roo=" + rooSt + " roo_home=" + roo.ToString("0.00"));
    }

    static Vector3 W(Vector2 v, float y = 1.55f) => new Vector3(v.x, y, v.y);

    // 一趟路线：在起点等 → 匀速走 → 终点停 → 离开（far）等归队。move(pos, yaw) 负责把"人"放到位置
    IEnumerator Walk(int cyc, bool reverse, System.Action<Vector3, float> move, System.Action<bool> present, float waitFar)
    {
        var pts = Path.Select(p => W(p)).ToList(); var names = PathName.ToList();
        if (reverse) { pts.Reverse(); names.Reverse(); }
        float tick = 0f;
        move(W(Far), 0f); present(false);
        Debug.Log("DSC_GATE PH cyc=" + cyc + " start");
        for (float t = 0; t < 6f; t += Time.deltaTime) { if ((tick += Time.deltaTime) >= 1f) { tick = 0; Stats("start", W(Far)); } yield return null; }
        present(true); move(pts[0], 0f); react.Clear(); maxMove.Clear();
        for (int i = 1; i < pts.Count; i++)
        {
            Debug.Log("DSC_GATE PH cyc=" + cyc + " " + names[i]);
            var a = pts[i - 1]; var b = pts[i]; float len = Vector3.Distance(a, b), yaw = Quaternion.LookRotation(b - a).eulerAngles.y;
            for (float t = 0; t < len / 0.9f; t += Time.deltaTime)
            {
                var p = Vector3.Lerp(a, b, t * 0.9f / len); move(p, yaw);
                foreach (var bb in home.Keys)
                    if (bb && !react.ContainsKey(bb) && (bb.Now == BirdBrain.State.Alert || bb.Now == BirdBrain.State.Flee || bb.Now == BirdBrain.State.Guard))
                        react[bb] = BirdGuests.Flat(bb.transform.position, p);
                if ((tick += Time.deltaTime) >= 1f) { tick = 0; Stats(names[i], p); }
                yield return null;
            }
        }
        for (float t = 0; t < 4f; t += Time.deltaTime) { if ((tick += Time.deltaTime) >= 1f) { tick = 0; Stats("dwell", pts[pts.Count - 1]); } yield return null; }
        move(W(Far), 0f); present(false);
        Debug.Log("DSC_GATE PH cyc=" + cyc + " far");
        foreach (var kg in home.Keys.Where(x => x).GroupBy(x => x.kind))
        {
            var rs = kg.Where(x => react.ContainsKey(x)).Select(x => react[x]).ToList();
            var ms = kg.Select(x => maxMove.TryGetValue(x, out var v) ? v : 0f).ToList();
            Debug.Log("DSC_GATE REACT cyc=" + cyc + " kind=" + kg.Key + " n=" + kg.Count() + " reacted=" + rs.Count + " react_dist_avg=" + (rs.Count > 0 ? rs.Average() : -1f).ToString("0.00") + " react_dist_min=" + (rs.Count > 0 ? rs.Min() : -1f).ToString("0.00") + " max_move_avg=" + ms.Average().ToString("0.00") + " max_move_max=" + ms.Max().ToString("0.00"));
        }
        for (float t = 0; t < waitFar; t += Time.deltaTime) { if ((tick += Time.deltaTime) >= 1f) { tick = 0; Stats("far", W(Far)); } yield return null; }
    }

    IEnumerator Gate()
    {
        tv.fixedView = true; int s2 = System.Array.IndexOf(tv.ids, "S2"); tv.Go(s2 < 0 ? 1 : s2);
        yield return new WaitForSeconds(2f);
        Init("lineart");
        var vis = new GameObject("TestVisitor"); vis.SetActive(false); vis.AddComponent<BirdVisitor>();
        System.Action<Vector3, float> move = (p, y) => { vis.transform.position = p; vis.transform.rotation = Quaternion.Euler(0, y, 0); };
        System.Action<bool> present = on => vis.SetActive(on);
        yield return Walk(1, false, move, present, 45f);
        yield return Walk(2, true, move, present, 45f);
        Destroy(vis);
    }

    IEnumerator Seg(string tag, float sec)
    {
        yield return new WaitForSeconds(2f);
        int f = 0; float t = 0f, mn = 999f;
        while (t < sec) { yield return null; f++; t += Time.unscaledDeltaTime; if (fpsWin < Time.unscaledDeltaTime && fps1s > 0) mn = Mathf.Min(mn, fps1s); }
        Debug.Log("DSC_TEST SEG " + tag + " fps=" + (f / t).ToString("0.0") + " min1s=" + mn.ToString("0.0"));
    }

    IEnumerator Tour()
    {
        tv.fixedView = true;
        for (int k = 0; k < tv.ids.Length; k++)
        {
            tv.Go(k);
            for (int q = 0; q < 4; q++)
            {
                if (q > 0) tv.transform.RotateAround(tv.view.transform.position, Vector3.up, 90f);
                yield return Seg(tv.ids[k] + " yaw+" + (q * 90), 8f);
            }
        }
        tv.Go(0);
    }

    void FaceTo(Vector3 target)
    {
        var vp = tv.view.transform.position; var f = tv.view.transform.forward; f.y = 0f; var d = target - vp; d.y = 0f;
        if (f.sqrMagnitude < 1e-4f || d.sqrMagnitude < 1e-4f) return;
        tv.transform.RotateAround(vp, Vector3.up, Vector3.SignedAngle(f, d, Vector3.up));
    }

    IEnumerator DogSeg(Dsc.Dog.DogBrain B, string tag, float sec, System.Action<Vector3> face = null)
    {
        int f = 0; float t = 0f, mn = 999f, tick = 0f; var states = new List<string>();
        while (t < sec)
        {
            B.simHead = tv.view.transform.position;   // 不依赖 Camera.main 标签：游客头 = 固定视角相机
            yield return null; f++; t += Time.unscaledDeltaTime; tick += Time.unscaledDeltaTime;
            if (fpsWin < Time.unscaledDeltaTime && fps1s > 0 && t > 1f) mn = Mathf.Min(mn, fps1s);
            if (tick >= 1f)
            {
                tick = 0f; if (face != null) face(B.transform.position); else FaceTo(B.transform.position);
                var st = B.AnimState; if (!states.Contains(st)) states.Add(st);
                Debug.Log("DSC_DOG T " + tag + " t=" + t.ToString("0") + " fps=" + fps1s.ToString("0") + " routine=" + B.Routine + " anim=" + st + " posture=" + B.posture + " smile=" + (B.look ? B.look.smile : -1f).ToString("0") + " fur=" + (B.GetComponent<Dsc.Dog.DogFurLod>() ? B.GetComponent<Dsc.Dog.DogFurLod>().Current : -1) + " dist=" + BirdGuests.Flat(B.transform.position, tv.view.transform.position).ToString("0.00") + " err=" + errs);
            }
        }
        Debug.Log("DSC_TEST SEG DOG " + tag + " fps=" + (f / t).ToString("0.0") + " min1s=" + mn.ToString("0.0") + " anims=" + string.Join("/", states));
    }

    IEnumerator Dog()
    {
        var B = FindObjectOfType<Dsc.Dog.DogBrain>();
        if (!B) { Debug.Log("DSC_DOG none"); yield break; }
        tv.fixedView = true; int s5 = System.Array.IndexOf(tv.ids, "S5"); tv.Go(s5 < 0 ? tv.ids.Length - 1 : s5);
        yield return null; FaceTo(B.transform.position);
        var smr = B.GetComponentInChildren<SkinnedMeshRenderer>();
        Debug.Log("DSC_DOG INIT dog=" + B.transform.position.ToString("F2") + " view=" + tv.view.transform.position.ToString("F2") + " tris=" + (smr && smr.sharedMesh ? Enumerable.Range(0, smr.sharedMesh.subMeshCount).Sum(i => (long)smr.sharedMesh.GetIndexCount(i)) / 3 : -1) + " shapes=" + (smr && smr.sharedMesh ? smr.sharedMesh.blendShapeCount : -1) + " errs=" + errs);
        yield return DogSeg(B, "greet", 14f);
        foreach (var c in new[] { "shake", "lie", "roll", "spin", "sit", "sleep", "sniff" }) { B.Command(c); yield return DogSeg(B, c, 9f); }
        var root = B.transform.root.gameObject; root.SetActive(false);
        yield return Seg("DOG off(S5 same view)", 8f);
        root.SetActive(true); B.simHead = null;
        if (Has("dogfield")) yield return DogField(B, tv.view.transform.position);
    }

    // 实地版：进实地模式（透视、不画线稿），头固定在 S5 同一位置朝着狗
    IEnumerator DogField(Dsc.Dog.DogBrain B, Vector3 vp)
    {
        var fm = FieldMode.I;
        if (!fm) { Debug.Log("DSC_DOG field none"); yield break; }
        fm.Enter(); fm.testHead = true; fm.testHeadPos = vp;
        System.Action<Vector3> face = p => { var d = p - vp; d.y = 0f; if (d.sqrMagnitude > 1e-4f) fm.testHeadYaw = Quaternion.LookRotation(d).eulerAngles.y; };
        face(B.transform.position);
        yield return new WaitForSeconds(3f);
        Debug.Log("DSC_DOG FIELD state=" + fm.state + " dogVisible=" + B.GetComponentInChildren<SkinnedMeshRenderer>().enabled + " errs=" + errs);
        B.Command("greet"); yield return DogSeg(B, "F_greet", 12f, face);
        foreach (var c in new[] { "shake", "spin", "sit" }) { B.Command(c); yield return DogSeg(B, "F_" + c, 9f, face); }
        var root = B.transform.root.gameObject; root.SetActive(false);
        yield return Seg("DOG F_off(field same view)", 8f);
        root.SetActive(true); B.simHead = null;
        fm.testHead = false; fm.Exit();
    }

    // 虚拟版对照：狗坐在脚边、镜头不动，只换毛层数（12/8/6）和关掉狗，各 6 秒，两轮
    IEnumerator DogAB()
    {
        var B = FindObjectOfType<Dsc.Dog.DogBrain>();
        if (!B) { Debug.Log("DSC_DOG none"); yield break; }
        tv.fixedView = true; int s5 = System.Array.IndexOf(tv.ids, "S5"); tv.Go(s5 < 0 ? tv.ids.Length - 1 : s5);
        yield return null; FaceTo(B.transform.position);
        for (float t = 0; t < 10f; t += Time.deltaTime) { B.simHead = tv.view.transform.position; if (t > 4f && B.Routine != "sit") { B.Command("sit"); } if ((int)(t * 2) != (int)((t - Time.deltaTime) * 2)) FaceTo(B.transform.position); yield return null; }
        Debug.Log("DSC_DOG AB ready routine=" + B.Routine + " anim=" + B.AnimState + " dist=" + BirdGuests.Flat(B.transform.position, tv.view.transform.position).ToString("0.00"));
        var root = B.transform.root.gameObject;
        for (int round = 1; round <= 2; round++)
        {
            foreach (var n in new[] { 12, 8, 6, 0 })
            {
                if (n == 0) root.SetActive(false); else Dsc.Dog.DogFurLod.Force = n;
                Debug.Log("DSC_DOG AB begin r" + round + " fur=" + (n == 0 ? "off" : n.ToString()));
                for (float t = 0; t < 6f; t += Time.unscaledDeltaTime) { if (root.activeSelf) B.simHead = tv.view.transform.position; yield return null; }
                Debug.Log("DSC_DOG AB end r" + round + " fur=" + (n == 0 ? "off" : n.ToString()) + " anim=" + B.AnimState);
                if (n == 0) root.SetActive(true);
            }
        }
        Dsc.Dog.DogFurLod.Force = 0; B.simHead = null;
    }

    IEnumerator Field()
    {
        var fm = FieldMode.I;
        if (!fm) { Debug.Log("DSC_TEST no FieldMode"); yield break; }
        var chk = new List<Vector3>(); foreach (var b in BirdBrain.All) if (b) chk.Add(b.transform.position);
        var pr = GameObject.Find("线稿祠堂道具"); if (pr) foreach (Transform c in pr.transform) chk.Add(c.position);
        if (sp && sp.area) { var bc = sp.area; var h = bc.size * .5f; foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 }) chk.Add(bc.transform.TransformPoint(bc.center + new Vector3(sx * h.x, -h.y, sz * h.z))); }
        FieldMode.SelfTestFit(chk);

        fm.Enter(); yield return new WaitForSeconds(4f);
        yield return fm.ProbeRoutine();
        // 状态机走一遍：假定真实跟踪空间与虚拟世界差 (yaw 63°, 平移 2.3,0.02,-4.1)，注入手柄点（1cm 噪声）
        var R0 = Quaternion.Euler(0, 63f, 0); var P0 = new Vector3(2.3f, 0.02f, -4.1f); var rnd = new System.Random(3);
        fm.StartCalib(); yield return new WaitForSeconds(1f);
        for (int i = 0; i < FieldMode.PtWorld.Length; i++)
        {
            var n = new Vector3((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f) * 0.02f;
            fm.Capture(Quaternion.Inverse(R0) * (FieldMode.PtWorld[i] - P0) + n); yield return new WaitForSeconds(0.7f);
        }
        yield return new WaitForSeconds(1f);
        Debug.Log("DSC_FIELD CALTEST true pos=" + P0.ToString("F3") + " yaw=63.00 got pos=" + fm.Rig.position.ToString("F3") + " yaw=" + fm.Rig.eulerAngles.y.ToString("0.00") + " state=" + fm.state);
        fm.Confirm(); yield return new WaitForSeconds(10f);
        Debug.Log("DSC_FIELD CALTEST afterConfirm anchor=" + fm.HasAnchor + " state=" + fm.state);

        // 佩戴者走同一路线（头由脚本驱动）
        Init("field");
        fm.testHead = true;
        System.Action<Vector3, float> move = (p, y) => { fm.testHeadPos = p; fm.testHeadYaw = y; };
        yield return Walk(1, false, move, on => { }, 45f);

        // 实地模式帧率：门外看门、门槛上、门内回看、S2 站位
        var spots = new (string n, Vector2 p, float yaw)[] { ("门外看门", new Vector2(-12.25f, -18.3f), 0f), ("门槛", new Vector2(-12.25f, -14.8f), 0f), ("门内回看", new Vector2(-12.25f, -12.5f), 180f), ("S2", new Vector2(-12.25f, -23.1f), 0f) };
        foreach (var s in spots) { fm.testHeadPos = W(s.p); fm.testHeadYaw = s.yaw; yield return Seg("FIELD " + s.n, 8f); }
        fm.testHead = false;

        // 重进实地模式：应自动按锚点对齐
        var before = fm.Rig.position; var beforeYaw = fm.Rig.eulerAngles.y;
        fm.Exit(); yield return new WaitForSeconds(3f);
        fm.Enter(); yield return new WaitForSeconds(15f);
        Debug.Log("DSC_FIELD RELOAD state=" + fm.state + " anchor=" + fm.HasAnchor + " rig=" + fm.Rig.position.ToString("F3") + " yaw=" + fm.Rig.eulerAngles.y.ToString("0.00") + " before=" + before.ToString("F3") + " yaw=" + beforeYaw.ToString("0.00"));
        fm.Exit();
    }
}
