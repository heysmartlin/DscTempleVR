// 致远舰甲板（WD04）：人一走进屋内范围就切成"露天甲板"——屋顶、砖墙和宗祠其他东西全部隐藏，
// 只留甲板上的陈设 + 船舷 + 海面天空；走出门恢复原样。编辑器截图也调用 SetDeck。
using System.Collections.Generic;
using UnityEngine;

public class DscSeaDeck : MonoBehaviour
{
    public Vector2 min, max;              // 甲板范围（墙内皮，x/z）
    public float yMin = -3f, yMax = 5f;
    public float margin = 0.15f;          // 出范围多走一点才切回，免得在门口来回闪
    public GameObject deckRoot;           // 海、船舷、甲板面（平时关着）
    public Transform[] keep;              // 甲板模式下照常显示的（这间屋的陈设、灯）
    public Material skybox;
    public Color fogColor = new Color(0.72f, 0.80f, 0.86f);
    public float fogDensity = 0.0022f;
    public Renderer sea;
    public Vector2 waveSpeed = new Vector2(0.010f, 0.006f);

    bool on;
    readonly List<Renderer> hidden = new List<Renderer>();
    readonly List<Terrain> hiddenT = new List<Terrain>();
    Material oSky; bool oFog; Color oFogC; FogMode oFogM; float oFogD; float oFar = -1f; Camera farCam;
    Material seaMat;

    public bool IsOn => on;

    void Start()
    {
        if (deckRoot) deckRoot.SetActive(false);
        if (sea) seaMat = sea.material;
    }

    void Update()
    {
        var cam = Camera.main; if (!cam) return;
        var p = cam.transform.position;
        bool inside = p.x > min.x && p.x < max.x && p.z > min.y && p.z < max.y && p.y > yMin && p.y < yMax;
        bool outside = p.x < min.x - margin || p.x > max.x + margin || p.z < min.y - margin || p.z > max.y + margin || p.y < yMin || p.y > yMax;
        if (!on && inside) SetDeck(true, cam);
        else if (on && outside) SetDeck(false, cam);
        if (on && seaMat) seaMat.mainTextureOffset = waveSpeed * Time.time;
    }

    static bool Under(Transform t, Transform root)
    {
        if (!root) return false;
        for (var x = t; x; x = x.parent) if (x == root) return true;
        return false;
    }

    public void SetDeck(bool v, Camera cam)
    {
        if (v == on) return;
        on = v;
        if (v)
        {
            hidden.Clear(); hiddenT.Clear();
            var camRoot = cam ? cam.transform.root : null;
            foreach (var r in FindObjectsOfType<Renderer>())
            {
                if (!r.enabled) continue;
                var t = r.transform;
                if (Under(t, camRoot) || Under(t, deckRoot ? deckRoot.transform : null)) continue;
                bool k = false;
                if (keep != null) foreach (var kt in keep) if (Under(t, kt)) { k = true; break; }
                if (k) continue;
                r.enabled = false; hidden.Add(r);
            }
            foreach (var t in FindObjectsOfType<Terrain>()) if (t.enabled) { t.enabled = false; hiddenT.Add(t); }
            if (deckRoot) deckRoot.SetActive(true);
            oSky = RenderSettings.skybox; oFog = RenderSettings.fog; oFogC = RenderSettings.fogColor; oFogM = RenderSettings.fogMode; oFogD = RenderSettings.fogDensity;
            if (skybox) RenderSettings.skybox = skybox;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = fogDensity;
            if (cam) { farCam = cam; oFar = cam.farClipPlane; cam.farClipPlane = Mathf.Max(oFar, 1500f); }
            DynamicGI.UpdateEnvironment();
        }
        else
        {
            foreach (var r in hidden) if (r) r.enabled = true;
            foreach (var t in hiddenT) if (t) t.enabled = true;
            hidden.Clear(); hiddenT.Clear();
            if (deckRoot) deckRoot.SetActive(false);
            RenderSettings.skybox = oSky; RenderSettings.fog = oFog; RenderSettings.fogColor = oFogC; RenderSettings.fogMode = oFogM; RenderSettings.fogDensity = oFogD;
            if (farCam && oFar > 0) farCam.farClipPlane = oFar;
            DynamicGI.UpdateEnvironment();
        }
    }
}
