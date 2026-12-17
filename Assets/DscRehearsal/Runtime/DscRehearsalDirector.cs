// 全剧排练 · 导演：Play 时按顺序一场一场开（只开当前这一组，演完关掉开下一组），导览道具按幕切换。
// 键盘：N 下一场、B 上一场、R 重来本场（编辑器里调试用；头显上可在 Inspector 里改 startIndex）。
using System.Collections.Generic;
using UnityEngine;

public class DscRehearsalDirector : MonoBehaviour
{
    public List<DscRehearsalPlayer> scenes = new List<DscRehearsalPlayer>();
    public List<int> moments = new List<int>();     // 每场属于哪一幕（0=序/①，1=②…4=⑤），给导览道具用
    public int startIndex;
    public bool autoAdvance = true;
    public float gap = 1.5f;
    public int current = -1;
    float wait;

    void Start() { if (scenes.Count > 0) Go(Mathf.Clamp(startIndex, 0, scenes.Count - 1)); }

    public void Go(int i)
    {
        for (int k = 0; k < scenes.Count; k++) if (scenes[k]) scenes[k].gameObject.SetActive(k == i);
        current = i; wait = 0;
        if (i < 0 || i >= scenes.Count || !scenes[i]) return;
        SetMoment(i < moments.Count ? moments[i] : 0);
        scenes[i].Restart();
    }

    void SetMoment(int mo)
    {
        foreach (var mb in FindObjectsOfType<MonoBehaviour>(true))
        {
            if (!mb || mb.GetType().Name != "TourProp") continue;
            var fi = mb.GetType().GetField("moment"); if (fi == null) continue;
            int m = System.Convert.ToInt32(fi.GetValue(mb)); mb.gameObject.SetActive(m < 0 || m == mo);
        }
    }

    void Update()
    {
        if (current < 0 || current >= scenes.Count) return;
        var p = scenes[current];
        if (KeyDown(KeyCode.N)) { Go(Mathf.Min(current + 1, scenes.Count - 1)); return; }
        if (KeyDown(KeyCode.B)) { Go(Mathf.Max(current - 1, 0)); return; }
        if (KeyDown(KeyCode.R)) { Go(current); return; }
        if (autoAdvance && p && p.finished) { wait += Time.deltaTime; if (wait > gap && current + 1 < scenes.Count) Go(current + 1); }
    }
    static bool KeyDown(KeyCode k) { try { return Input.GetKeyDown(k); } catch { return false; } }
}
