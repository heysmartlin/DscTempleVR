// 第十六版 · 后段：次级动力学 + 表情。排在 Codex 的 DscContact15(31000) 之后，所有姿态改动都完成了再算。
// 另：皮肤材质运行时改为双面、不透明（FBX/GLB 进来的皮肤若带透明或背面剔除，裂缝/翻面处会露空）。
using System.Text.RegularExpressions;
using UnityEngine;

[DefaultExecutionOrder(32000)]
public sealed class DscRig16Late : MonoBehaviour
{
    public DscRig16 rig;
    public bool secondary = true, expressions = true, skinFix = true;
    public DscSprings16 springs;
    public DscFace16 face;
    [TextArea] public string status;
    public int skinMats;
    static readonly Regex Skin = new Regex(@"HY_head|NeckWrap|VH_head|RB_head|^Body$|^Body\.0\d\d$|_头$|颈|[Ss]kin|^轿夫\d$");
    static readonly Regex NotSkin = new Regex(@"eyebrow|eyelash|braid|[Hh]air|teeth|tongue|Bun|帽|Hat");
    public void Init()
    {
        springs = new DscSprings16(); springs.Build(rig);
        face = new DscFace16(); face.Build(rig.transform);
        face.audio = rig.GetComponentInChildren<AudioSource>(true);
        rig.eyesAvailable = face.hasEyes;
        if (skinFix) FixSkin();
        status = $"质量 {rig.massTotal:F1} kg（{(rig.profile != null ? rig.profile.massSource : "按身高估")}） 身高 {rig.height:F2} m\n{springs.report}\n表情：{face.report}\n皮肤材质改双面/不透明：{skinMats}";
    }
    void FixSkin()
    {
        foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
        {
            if (!Skin.IsMatch(r.name) || NotSkin.IsMatch(r.name)) continue;
            var ms = Application.isPlaying ? r.materials : r.sharedMaterials;
            foreach (var m in ms)
            {
                if (!m) continue;
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > .5f)
                {
                    m.SetFloat("_Surface", 0f); m.SetFloat("_Blend", 0f);
                    if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", 1f);
                    if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", 0f);
                    if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1f);
                    m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON"); m.DisableKeyword("_ALPHAMODULATE_ON");
                    m.SetOverrideTag("RenderType", "Opaque"); m.renderQueue = -1;
                }
                if (m.HasProperty("_AlphaClip")) { m.SetFloat("_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON"); }
                if (m.HasProperty("_BaseColor")) { var c = m.GetColor("_BaseColor"); if (c.a < 1f) { c.a = 1f; m.SetColor("_BaseColor", c); } }
                m.doubleSidedGI = true; skinMats++;
            }
        }
    }
    void Update() { if (!DscRig16.manualClock) PreAnim(); }
    public void PreAnim() { if (secondary && springs != null) springs.ResetPose(); }
    void LateUpdate() { if (!DscRig16.manualClock) Tick(Mathf.Clamp(Time.deltaTime, 1e-4f, .05f)); }
    [System.NonSerialized] public double lastMs;
    public void Tick(float dt)
    {
        if (!rig || !rig.ok) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (secondary && springs != null) springs.Step(dt);
        if (expressions && face != null) face.Step(dt, rig);
        lastMs = sw.Elapsed.TotalMilliseconds;
    }
}
