// 建筑水彩的全局参数（网页 PAL.archwc + 默认开关），运行时和截图共用
using UnityEngine;

[ExecuteAlways]
public class TempleStyle : MonoBehaviour
{
    public int month = 10; public float hour = 10.5f;      // 网页对比图用的日照：10 月 21 日 10:30
    public float dpr = 1f;                                 // 线宽倍率（网页 devicePixelRatio）
    public bool vr = true;                                 // VR：第一人称雾距 [20,80]、无边缘晕白、天色按高度角
    public Light sun;

    // 天色/纸色：11-18 用户定按 Kimi K3 推荐改「外销界画·清晨」（同网页 PAL.waixiao：天=暖米纸色、高处一层极淡花青）
    //   原建筑水彩 SKY (.86,.91,.96)、BG (.985,.978,.962)。烘焙参数（SUNC/SKYC/GND/WC、hour 10.5）没动：贴图仍是旧烘焙，
    //   新画风靠 DSC/Baked 运行时校色（_DSC_WX），所以不要在 wx=true 时再按新参数重烘（会叠两次）
    static readonly Vector3 SW = new Vector3(.97f, .96f, .93f), SKY = new Vector3(.80f, .86f, .90f), BG = new Vector3(.94f, .91f, .85f);
    static readonly Vector3 SUNC = new Vector3(1.05f, 1.01f, .94f), SKYC = new Vector3(.50f, .53f, .58f), GND = new Vector3(.44f, .42f, .39f);

    public bool wx = true;                                 // 外销界画·清晨运行时校色
    public const float FogN = 40f, FogF = 110f, FogK = .80f;   // 第一人称雾（网页 waixiao fdfp [40,110]、fog .80；原 20/80/.08）
    static readonly Vector3[] WXO = {   // 材质底色 旧（mats.txt = 网页 archwc）→ 新（网页 PAL.waixiao.mat）
        new Vector3(.77f, .75f, .70f), new Vector3(.79f, .78f, .74f), new Vector3(.80f, .79f, .75f), new Vector3(.70f, .72f, .71f),
        new Vector3(.70f, .66f, .56f), new Vector3(.42f, .24f, .18f), new Vector3(.33f, .31f, .30f), new Vector3(.43f, .40f, .36f),
        new Vector3(.41f, .39f, .36f), new Vector3(.47f, .49f, .32f), new Vector3(.50f, .18f, .15f), new Vector3(.22f, .22f, .22f),
        new Vector3(.21f, .20f, .19f), new Vector3(.50f, .41f, .33f), new Vector3(.33f, .43f, .34f), new Vector3(.80f, .58f, .48f) };
    static readonly Vector3[] WXN = {   // ground walk floor/pave wall/brick stone plaque timber roof ridge grass door iron trunk tile glaze coping
        new Vector3(.77f, .73f, .65f), new Vector3(.77f, .73f, .66f), new Vector3(.79f, .75f, .67f), new Vector3(.69f, .70f, .68f),
        new Vector3(.78f, .74f, .66f), new Vector3(.45f, .25f, .19f), new Vector3(.44f, .33f, .27f), new Vector3(.46f, .44f, .42f),
        new Vector3(.44f, .42f, .40f), new Vector3(.50f, .56f, .42f), new Vector3(.54f, .23f, .19f), new Vector3(.30f, .26f, .23f),
        new Vector3(.20f, .18f, .16f), new Vector3(.53f, .45f, .38f), new Vector3(.42f, .52f, .44f), new Vector3(.78f, .58f, .48f) };

    void OnEnable() { Apply(); }
    void Update() { if (vr) { var c = Camera.main; if (c) SetView(c.fieldOfView, c.pixelHeight, FogN, FogF, 0f, FogK); } }

    public void Apply()
    {
        var s = SunDirUnity(month, hour, out float el);
        if (sun) sun.transform.rotation = Quaternion.LookRotation(-s);
        float sk = Mathf.Clamp((el + 2f) / 10f, .15f, 1f);
        G("_DSC_LD", new Vector3(s.x, s.y, -s.z));                 // 着色器里按网页 GL 坐标算
        G("_DSC_SUNC", SUNC * sk); G("_DSC_SKYC", SKYC); G("_DSC_GNDC", GND);
        G("_DSC_SKYT", SKY); G("_DSC_SKYB", BG); G("_DSC_PAP", BG);
        Shader.SetGlobalVector("_DSC_SHD", new Vector4(.72f, 0f, .08f, dpr));
        Shader.SetGlobalVector("_DSC_WC", new Vector4(4f, .45f, .10f, .26f));
        Shader.SetGlobalFloat("_DSC_FLAT", .12f); Shader.SetGlobalFloat("_DSC_PTX", .35f);
        Shader.SetGlobalFloat("_DSC_SOLID", 1f); Shader.SetGlobalFloat("_DSC_SURF", 1f); Shader.SetGlobalFloat("_DSC_DETAILGAIN", 1f);
        Shader.SetGlobalFloat("_DSC_SKYMODE", vr ? 1f : 0f);
        Shader.SetGlobalFloat("_DSC_NOISETEX", vr ? 1f : 0f);       // VR 查表噪声；截图对比仍走网页原式
        // 线：STK.pen + waixiao.pk（界画：粗细匀、不抖不出头）→ W 1.8、MINW .5、REF 24、抖动 0、出头 0；lwk .45、毛笔 .12、断笔 0
        //   （原 archwc：抖动 .35、出头 5、lwk .50、毛笔 .35、断笔 .06）；墨色在 InkLine 里按 _DSC_WX 换暖褐淡墨
        Shader.SetGlobalFloat("_DSC_LW", 1.8f * dpr * .45f); Shader.SetGlobalFloat("_DSC_MINW", .5f); Shader.SetGlobalFloat("_DSC_REF", 24f * dpr);
        Shader.SetGlobalFloat("_DSC_JIT", 0f); Shader.SetGlobalFloat("_DSC_OVR", 0f);
        Shader.SetGlobalFloat("_DSC_BR", .12f); Shader.SetGlobalFloat("_DSC_BRK", 0f);
        // 外销界画·清晨：假平行光取 10 月 21 日 8:30（东南低光）；底色换算表
        Shader.SetGlobalFloat("_DSC_WX", wx ? 1f : 0f);
        Shader.SetGlobalVector("_DSC_WXL", SunDirUnity(10, 8.5f, out _));
        var o = new Vector4[16]; var n = new Vector4[16];
        for (int i = 0; i < 16; i++) { o[i] = WXO[i]; n[i] = WXN[i]; }
        Shader.SetGlobalVectorArray("_WX_O", o); Shader.SetGlobalVectorArray("_WX_N", n);
    }

    // fov 竖直（度）、画面高（像素）、雾起止（米）、边缘晕白
    public static void SetView(float fov, float h, float fogN, float fogF, float edge, float fogK = .08f)
    {
        Shader.SetGlobalFloat("_DSC_PXA", 2f * Mathf.Tan(fov * Mathf.Deg2Rad / 2f) / Mathf.Max(1f, h));
        Shader.SetGlobalVector("_DSC_FD", new Vector3(fogN, fogF, fogK));
        Shader.SetGlobalFloat("_DSC_EDGEFADE", edge);
    }

    static void G(string n, Vector3 v) { Shader.SetGlobalVector(n, v); }

    // 网页 sunDir（NOAA 简式，广州 23.10N 113.27E，每月 21 日）→ Unity 系指向太阳的单位向量（x 东、y 上、z 北）
    public static Vector3 SunDirUnity(int m, float h, out float elDeg)
    {
        int[] d0 = { 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334 };
        double doy = d0[m - 1] + 21, g = 2 * System.Math.PI / 365 * (doy - 1 + (h - 12) / 24);
        double eqt = 229.18 * (0.000075 + 0.001868 * System.Math.Cos(g) - 0.032077 * System.Math.Sin(g) - 0.014615 * System.Math.Cos(2 * g) - 0.040849 * System.Math.Sin(2 * g));
        double dec = 0.006918 - 0.399912 * System.Math.Cos(g) + 0.070257 * System.Math.Sin(g) - 0.006758 * System.Math.Cos(2 * g) + 0.000907 * System.Math.Sin(2 * g) - 0.002697 * System.Math.Cos(3 * g) + 0.00148 * System.Math.Sin(3 * g);
        double H = ((h * 60 + eqt + 4 * 113.27 - 480) / 4 - 180) * System.Math.PI / 180, la = 23.10 * System.Math.PI / 180;
        double up = System.Math.Sin(la) * System.Math.Sin(dec) + System.Math.Cos(la) * System.Math.Cos(dec) * System.Math.Cos(H);
        double ea = -System.Math.Cos(dec) * System.Math.Sin(H);
        double no = System.Math.Cos(la) * System.Math.Sin(dec) - System.Math.Sin(la) * System.Math.Cos(dec) * System.Math.Cos(H);
        double l = System.Math.Sqrt(up * up + ea * ea + no * no);
        double el = System.Math.Asin(System.Math.Max(-1, System.Math.Min(1, up / l))) * 180 / System.Math.PI;
        double az = (System.Math.Atan2(ea, no) * 180 / System.Math.PI + 360) % 360;
        elDeg = (float)el;
        float e = Mathf.Max((float)el, 3f) * Mathf.Deg2Rad, a = (float)az * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
    }
}
