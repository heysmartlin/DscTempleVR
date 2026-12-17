// 12-17 天井低雾：卡片正对相机。yawOnly=只绕竖轴转（贴地雾用，卡片保持竖直）；
//   近处淡出：离相机 fadeNear 以内全透明，到 fadeFar 恢复（游客站在雾里时不会糊一脸）。
using UnityEngine;
public class DscBillboard : MonoBehaviour
{
    public bool yawOnly = true; public float fadeNear = 1.2f, fadeFar = 3.5f, alpha = 0.85f;
    static Camera cam; Renderer r; MaterialPropertyBlock mpb; static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    void LateUpdate()
    {
        if (!cam || !cam.isActiveAndEnabled) { cam = Camera.main; if (!cam) cam = FindObjectOfType<Camera>(); if (!cam) return; }
        Face(cam.transform);
    }
    public void Face(Transform c)
    {
        if (yawOnly) { var d = transform.position - c.position; d.y = 0; if (d.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up); }
        else transform.rotation = c.rotation;
        if (!r) r = GetComponent<Renderer>(); if (!r) return; if (mpb == null) mpb = new MaterialPropertyBlock();
        var dist = Vector3.Distance(c.position, transform.position);
        var a = alpha * Mathf.Clamp01((dist - fadeNear) / Mathf.Max(0.01f, fadeFar - fadeNear));
        r.enabled = a > 0.02f;   // 全透明就不画（省填充率）
        mpb.SetColor(BaseColor, new Color(1f, 1f, 1f, a)); r.SetPropertyBlock(mpb);
    }
    public static void FaceAll(Camera c) { foreach (var b in FindObjectsOfType<DscBillboard>()) b.Face(c.transform); }
}
