// 世昌 31 岁：动作按 待机×2 → 拱手 → 待机（说话）→ 转头 循环；随机眨眼（换闭眼贴图）、拱手时微笑、说话时下巴抖动，口腔颜色跟着 jawOpen 变
using System.Collections;
using UnityEngine;

public class DscCharAnim : MonoBehaviour
{
    public SkinnedMeshRenderer head;   // Codex_head：材质 0 = 脸，1 = 口腔
    public float speed = 1f;

    static readonly Color MouthRest = new Color(220 / 255f, 170 / 255f, 140 / 255f), MouthOpen = new Color(70 / 255f, 34 / 255f, 36 / 255f);
    Animation anim; MaterialPropertyBlock faceB, mouthB;
    int kJaw, kFun, kSmL, kSmR, kChL, kChR;
    float blinkUntil, nextBlink, smile, smileTarget, talkUntil, jaw, jawTarget, nextSyl;

    void Awake()
    {
        anim = GetComponent<Animation>(); faceB = new MaterialPropertyBlock(); mouthB = new MaterialPropertyBlock();
        var m = head.sharedMesh;
        kJaw = m.GetBlendShapeIndex("jawOpen"); kFun = m.GetBlendShapeIndex("mouthFunnel");
        kSmL = m.GetBlendShapeIndex("mouthSmileLeft"); kSmR = m.GetBlendShapeIndex("mouthSmileRight");
        kChL = m.GetBlendShapeIndex("cheekSquintLeft"); kChR = m.GetBlendShapeIndex("cheekSquintRight");
        nextBlink = Time.time + Random.Range(1.5f, 3f); blinkUntil = -9f;
    }

    void OnEnable() { StartCoroutine(Loop()); }

    string Clip(string key) { foreach (AnimationState s in anim) if (s.name.EndsWith(key)) return s.name; return null; }

    IEnumerator Play(string key, float fade = .3f)
    {
        var n = Clip(key); if (n == null) yield break;
        anim[n].speed = speed; anim.CrossFade(n, fade);
        yield return new WaitForSeconds(anim[n].length / speed - (key == "Idle" ? 0 : fade));
    }

    IEnumerator Loop()
    {
        foreach (AnimationState s in anim) s.wrapMode = s.name.EndsWith("Idle") ? WrapMode.Loop : WrapMode.ClampForever;
        while (true)
        {
            yield return Play("Idle"); yield return Play("Idle");
            StartCoroutine(SmileDuring(.75f, 2.1f)); yield return Play("Gongshou");
            talkUntil = Time.time + 3f; yield return Play("Idle");
            yield return Play("TurnHead");
        }
    }

    IEnumerator SmileDuring(float t0, float t1)
    {
        yield return new WaitForSeconds(t0 / speed); smileTarget = .7f;
        yield return new WaitForSeconds((t1 - t0) / speed); smileTarget = 0f;
    }

    void LateUpdate()   // 动画里带着全部形态键的 0 值曲线，表情要在动画之后写
    {
        float t = Time.time, dt = Time.deltaTime;
        // 眨眼：0.12 秒换闭眼贴图，偶尔连眨两下
        // 眨眼：0.05 s 合上、停 0.04 s、0.08 s 睁开（平滑，不是硬切），blinkUntil 记的是这次眨眼的起点
        if (t > nextBlink) { blinkUntil = t; nextBlink = t + (Random.value < .2f ? .35f : Random.Range(2.2f, 5f)); }
        float bt = t - blinkUntil, blink = bt < .05f ? Mathf.SmoothStep(0f, 1f, bt / .05f) : bt < .09f ? 1f : bt < .17f ? Mathf.SmoothStep(1f, 0f, (bt - .09f) / .08f) : 0f;
        smile = Mathf.MoveTowards(smile, smileTarget, dt * 1.6f);
        // 说话：每 0.12–0.22 秒一个音节，jawOpen 在 0.05–0.32 间跳
        if (t < talkUntil) { if (t > nextSyl) { jawTarget = Random.value < .25f ? .04f : Random.Range(.12f, .32f); nextSyl = t + Random.Range(.12f, .22f); } }
        else jawTarget = 0f;
        jaw = Mathf.Lerp(jaw, jawTarget, 1f - Mathf.Exp(-dt * 18f));

        void W(int k, float v) { if (k >= 0) head.SetBlendShapeWeight(k, v * 100f); }
        W(kJaw, jaw); W(kFun, jaw * .5f); W(kSmL, smile); W(kSmR, smile); W(kChL, smile * .43f); W(kChR, smile * .43f);

        head.GetPropertyBlock(faceB, 0); faceB.SetFloat("_Blink", blink); head.SetPropertyBlock(faceB, 0);
        float f = Mathf.Clamp01(jaw / .12f); f = f * f * (3 - 2 * f);
        head.GetPropertyBlock(mouthB, 1); mouthB.SetColor("_Color", Color.Lerp(MouthRest, MouthOpen, f)); head.SetPropertyBlock(mouthB, 1);
    }
}
