// 头显运行：5 个 MR 站位切换（右手 A 下一站 / B 上一站 / 扳机 显隐测试人偶（拿着米箩 / 球时扳机归撒米 / 扔球）/ 摇杆按下 重新对正），每 2 秒把帧率写进 logcat（DSC_FPS）
// 手柄自由行走（12-13）：左摇杆按视线方向平移，右摇杆左右扳一下转 30°；实地模式、导览接管、测量固定视角时不生效
// 每站有一套只含"站立范围内看得见的面"的网格（pvs，TempleVis 生成）：头在范围内用它，出了范围自动换回整套
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.PXR;

public class TempleVR : MonoBehaviour
{
    public Camera view;
    public string[] ids;
    public Vector3[] stationPos;       // Unity 世界，y = 地面
    public float[] stationFace;        // 北 = 0 顺时针（度）
    public GameObject[] figures;       // 每站一组测试人偶

    public GameObject[] pvs;           // 每站的可见面网格组（默认不激活）
    public float pvsR = .62f, pvsY0 = 1f, pvsY1 = 1.85f;   // 站立范围：离站点水平距离、眼高（离站位地面）
    [Header("手柄自由行走")] public bool freeMove = true;
    public float moveSpeed = 1.2f, snapDeg = 30f;

    [System.NonSerialized] public bool fixedView;          // 测量用：视角固定在站位上（CharBench 设）
    [System.NonSerialized] public bool worn;               // 头显是否戴着（userPresence）
    public int Cur => cur;
    [System.NonSerialized] public System.Func<int, bool> onStep;    // 导览（DscTour）接管 A / B / N：返回 true = 它处理了，这里就不 Go
    void Step(int k) { if (onStep == null || !onStep(k)) Go(k); }

    int cur; bool showFig = true, prevA, prevB, prevT, prevS, floorSet, pvsOn, snapLatch;
    float fpsT; int frames;
    readonly List<Renderer> texR = new List<Renderer>(), vtxR = new List<Renderer>(), lineR = new List<Renderer>();

    bool HasPvs(int k) { return pvs != null && k >= 0 && k < pvs.Length && pvs[k]; }

    void Refresh()
    {
        bool on = pvsOn && HasPvs(cur);
        foreach (var r in texR) r.enabled = !on;
        foreach (var r in vtxR) r.enabled = !on;
        foreach (var r in lineR) r.enabled = !on;
        if (pvs != null) for (int i = 0; i < pvs.Length; i++) if (pvs[i]) pvs[i].SetActive(on && i == cur);
    }

    // 头是否在本站的站立范围内；已经在用可见面时放宽一点，免得在边界上来回切
    bool InRange(bool loose)
    {
        if (!HasPvs(cur)) return false;
        var d = view.transform.position - stationPos[cur]; float h = new Vector2(d.x, d.z).magnitude, m = loose ? 0f : .1f;
        return h < pvsR - m && d.y > pvsY0 + m * .5f && d.y < pvsY1 - m * .5f;
    }

    void Start()
    {
        QualitySettings.vSyncCount = 0; Screen.sleepTimeout = SleepTimeout.NeverSleep; Application.targetFrameRate = 72;
        if (!Application.isEditor) { try { PXR_System.SetSystemDisplayFrequency(72f); } catch (System.Exception e) { Debug.Log("DSC_HZ err " + e.Message); } }
        foreach (var r in FindObjectsOfType<MeshRenderer>()) { if (r.name.StartsWith("bt_")) texR.Add(r); else if (r.name.StartsWith("bv_")) vtxR.Add(r); else if (r.name.StartsWith("lines_")) lineR.Add(r); }
        view.transform.localPosition = new Vector3(0, 1.6f, 0); view.transform.localRotation = Quaternion.identity;
        Go(0);
        Debug.Log("DSC_START " + SystemInfo.deviceModel + " | " + SystemInfo.graphicsDeviceName + " | eye " + XRSettings.eyeTextureWidth + "x" + XRSettings.eyeTextureHeight);
    }

    void Update()
    {
        var hd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (hd.isValid)
        {
            if (hd.TryGetFeatureValue(CommonUsages.userPresence, out var up)) worn = up;
            if (!floorSet)
            {
                var subs = new List<XRInputSubsystem>(); SubsystemManager.GetInstances(subs);
                foreach (var s in subs) floorSet |= s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            }
            if (!fixedView)
            {
                if (hd.TryGetFeatureValue(CommonUsages.devicePosition, out var hp)) view.transform.localPosition = hp;
                if (hd.TryGetFeatureValue(CommonUsages.deviceRotation, out var hr)) view.transform.localRotation = hr;
            }
        }
        if (fixedView) { view.transform.localPosition = new Vector3(0, 1.6f, 0); view.transform.localRotation = Quaternion.identity; }
        var rd = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (rd.isValid)
        {
            rd.TryGetFeatureValue(CommonUsages.primaryButton, out var a); rd.TryGetFeatureValue(CommonUsages.secondaryButton, out var b);
            rd.TryGetFeatureValue(CommonUsages.triggerButton, out var t); rd.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out var s);
            if (a && !prevA) Step((cur + 1) % ids.Length);
            if (b && !prevB) Step((cur + ids.Length - 1) % ids.Length);
            if (t && !prevT && !Dsc.Birds.FeedGame.Holding && !Dsc.Dog.DogBall.HeldAny) { showFig = !showFig; ShowFigures(); }   // 12-13 右手拿着米箩 / 球时扳机 = 撒米 / 扔球
            if (s && !prevS) Go(cur);
            prevA = a; prevB = b; prevT = t; prevS = s;
            if (freeMove && !fixedView && onStep == null && !FieldMode.Active) Snap(rd);
        }
        if (freeMove && !fixedView && onStep == null && !FieldMode.Active) Move(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand));
        if (Input.GetKeyDown(KeyCode.N)) Step((cur + 1) % ids.Length);
        if (Input.GetKeyDown(KeyCode.R)) transform.RotateAround(view.transform.position, Vector3.up, 90f);   // 测量用：不戴时 adb 发 R 键，原地右转 90°（看背后、两侧的帧率）

        // 头出了站立范围 → 整套；回到范围内 → 本站可见面
        bool want = InRange(pvsOn);
        if (want != pvsOn) { pvsOn = want; Refresh(); Debug.Log("DSC_PVS " + ids[cur] + " " + (pvsOn ? "on" : "off")); }

        frames++; fpsT += Time.unscaledDeltaTime;
        if (fpsT >= 2f) { Debug.Log("DSC_FPS worn=" + worn + " " + ids[cur] + " " + (frames / fpsT).ToString("0.0") + " pvs=" + (pvsOn ? cur : -1) + " yaw=" + view.transform.eulerAngles.y.ToString("0")); frames = 0; fpsT = 0; }
    }

    // 站到第 k 站：rig 转到让当前头的朝向对准站位朝向，头的水平位置落在站点上
    public void Go(int k)
    {
        cur = k;
        var head = view.transform.localPosition; float headYaw = view.transform.localEulerAngles.y;
        var rot = Quaternion.Euler(0, stationFace[k] - headYaw, 0);
        transform.rotation = rot;
        var off = rot * new Vector3(head.x, 0, head.z);
        transform.position = stationPos[k] - off + (head.y < .5f ? Vector3.up * 1.6f : Vector3.zero);   // 没进地面模式（或没戴）时按 1.6 m 眼高
        ShowFigures();
        pvsOn = InRange(false); Refresh();
        Debug.Log("DSC_STATION " + ids[k] + " at " + stationPos[k]);
    }

    // 左摇杆：按头的水平朝向平移（高度不变，线稿建筑没有碰撞，穿墙不拦）
    void Move(InputDevice ld)
    {
        if (!ld.isValid || !ld.TryGetFeatureValue(CommonUsages.primary2DAxis, out var v) || v.magnitude < .2f) return;
        Vector3 f = view.transform.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) return; f.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, f);
        float k = Mathf.Clamp01((v.magnitude - .2f) / .8f) / v.magnitude;
        transform.position += (f * v.y + r * v.x) * k * moveSpeed * Time.deltaTime;
    }
    // 右摇杆左右扳一下：以头为轴转 snapDeg；回中后才能再转
    void Snap(InputDevice rd)
    {
        if (!rd.TryGetFeatureValue(CommonUsages.primary2DAxis, out var v)) return;
        if (snapLatch) { if (Mathf.Abs(v.x) < .3f) snapLatch = false; return; }
        if (Mathf.Abs(v.x) > .7f) { transform.RotateAround(view.transform.position, Vector3.up, Mathf.Sign(v.x) * snapDeg); snapLatch = true; }
    }

    void ShowFigures() { for (int i = 0; i < figures.Length; i++) if (figures[i]) figures[i].SetActive(showFig && i == cur); }
}
