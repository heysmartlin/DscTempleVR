// 12-17 R8 序（运行时）：游客站哪，爹就走到游客面前作揖；世昌练拳/收脚/收势；根叔避开游客。
// 规则来自「时刻一_动作空间衔接」K01（用户 12-17 21:08 意见），坐标为 Unity 世界坐标（x 东、z 北）。
//   爹的落点 = 游客位置朝正门方向 1.0 m；该点不能站（离练拳圈心 < 1.2 m / 在台阶边 / 碰东西 / 出了门前空地）
//            就绕游客转 30° 一档（+30、−30、+60、−60 …）找下一个点。
//   爹的路线：从门口出来走到落点，路线离圈心不到 0.75 m 时从圈外绕。
//   世昌：游客离圈心 < 1.6 m → 旋身那一脚收着打；< 1.0 m → 收势站定。
//   根叔：默认台阶顶西侧；游客在那附近（1.2 m 内）就改东侧。
//   最后爹侧身一引，迎客进门。
// 现在头显里还没有人物：本组件只算站位（Plan），挂在场景里每帧按相机位置更新，给以后的人物驱动用；Gizmos 可在编辑器里看。
using System.Collections.Generic;
using UnityEngine;

public class DscPrologueBlocking : MonoBehaviour
{
    public static readonly Vector2 Circle = new Vector2(-12.6f, -21.2f);   // 练拳圈心（世昌固定，背着门口）
    public static readonly Vector2 Door = new Vector2(-12.13f, -15.05f);   // 正门门洞中点（门槛）
    public static readonly Vector2 DadStart = new Vector2(-12.13f, -15.6f); // 爹出门后的起点（门槛外）
    public static readonly Vector2 GenWest = new Vector2(-13.35f, -18.95f), GenEast = new Vector2(-10.9f, -18.95f);
    public const float StepZ1 = -20.05f, StepZ2 = -19.45f, StepX0 = -15.6f, StepX1 = -9.4f;  // 两级台阶前沿
    public static readonly Rect Yard = Rect.MinMaxRect(-16.2f, -25.6f, -8.0f, -15.45f);     // 门前空地＋台阶顶平台

    public enum SonMode { 照常打拳, 收着打, 收势站定 }
    public struct Result
    {
        public Vector2 visitor, dad, sonStand, genshu;
        public float dadFace;            // 爹作揖时朝向（度，0=北，顺时针）
        public List<Vector2> dadPath;    // 门口 → 落点
        public float dadWalk; public int stepsDown; public int turnTries; public SonMode son; public bool ok;
        public string note;
    }

    [Tooltip("门前空地里的障碍（自动从场景 Renderer 收集，XZ 矩形）")]
    public List<Rect> obstacles = new List<Rect>();
    public Transform visitorOverride;   // 不设就用主相机
    public Result last;

    void Start() { if (obstacles.Count == 0) obstacles = CollectObstacles(); }
    void Update()
    {
        var cam = visitorOverride ? visitorOverride : (Camera.main ? Camera.main.transform : null);
        if (!cam) return;
        last = Plan(new Vector2(cam.position.x, cam.position.z), obstacles);
    }

    // 收门前空地里的家具/道具（排除合并的建筑块、地面、太大太矮的东西）
    public static List<Rect> CollectObstacles()
    {
        var list = new List<Rect>();
        foreach (var r in Object.FindObjectsOfType<Renderer>())
        {
            var b = r.bounds;
            if (b.max.y < 0.15f || b.size.y < 0.12f) continue;            // 贴地的（红毡、地砖）
            if (b.size.x > 4f || b.size.z > 4f) continue;                  // 建筑块、地面
            if (b.min.y > 1.6f) continue;                                   // 头顶上的（灯笼、檐彩）
            var q = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
            if (!q.Overlaps(Yard)) continue;
            if (r.GetComponentInParent<SkinnedMeshRenderer>() || r is SkinnedMeshRenderer) continue;  // 人物
            list.Add(q);
        }
        return list;
    }

    static bool NearStepEdge(Vector2 p) =>
        p.x > StepX0 - 0.1f && p.x < StepX1 + 0.1f && (Mathf.Abs(p.y - StepZ1) < 0.22f || Mathf.Abs(p.y - StepZ2) < 0.22f);
    static bool Hits(Vector2 p, List<Rect> obs, float pad)
    {
        foreach (var o in obs) if (p.x > o.xMin - pad && p.x < o.xMax + pad && p.y > o.yMin - pad && p.y < o.yMax + pad) return true;
        return false;
    }
    public static string Why(Vector2 p, List<Rect> obs, float clear = 1.2f)
    {
        if (!Yard.Contains(p)) return "出了门前空地";
        if ((p - Circle).magnitude < clear) return $"离练拳圈心不到 {clear} m";
        if (NearStepEdge(p)) return "在台阶边";
        if (Hits(p, obs, 0.3f)) return "碰东西";
        return null;
    }

    public static Result Plan(Vector2 v, List<Rect> obs)
    {
        var R = new Result { visitor = v, dadPath = new List<Vector2>() };
        var toDoor = (Door - v); var dir = toDoor.sqrMagnitude > 1e-4f ? toDoor.normalized : Vector2.up;
        Vector2 best = v + dir; int tries = 0; bool ok = false; float clearUsed = 1.2f;
        // 30° 一档，左右交替；游客站进练拳圈（世昌已收势站定）时一圈都不行，就把离圈心的要求放到 0.9 m 再找一圈
        foreach (var clear in new[] { 1.2f, 0.9f })
        {
            for (int k = 0; k <= 12 && !ok; k++)
            {
                int deg = k == 0 ? 0 : ((k + 1) / 2) * 30 * (k % 2 == 1 ? 1 : -1);
                if (Mathf.Abs(deg) > 180) break;
                var d = Rot(dir, deg); var p = v + d; tries = k;
                if (Why(p, obs, clear) == null) { best = p; ok = true; clearUsed = clear; }
            }
            if (ok || (v - Circle).magnitude >= 1.0f) break;
        }
        R.dad = best; R.ok = ok; R.turnTries = tries;
        R.note = ok ? (tries == 0 ? "" : $"正前方站不了，绕游客转 {Deg(tries)}°") + (clearUsed < 1.2f ? "（游客在练拳圈里，世昌已收势，离圈心放宽到 0.9 m）" : "") : "一圈都站不了，爹停在台阶顶等";
        if (!ok) R.dad = DadStart + new Vector2(0, -1.2f);
        var face = v - R.dad; R.dadFace = Mathf.Atan2(face.x, face.y) * Mathf.Rad2Deg;
        // 路线：门口 → 落点，经过圈心 0.75 m 内就从圈外绕
        R.dadPath.Add(DadStart);
        var a = DadStart; var b = R.dad;
        float t = Mathf.Clamp01(Vector2.Dot(Circle - a, b - a) / Mathf.Max(1e-4f, (b - a).sqrMagnitude));
        var close = a + (b - a) * t;
        if ((close - Circle).magnitude < 0.75f && t > 0.02f && t < 0.98f)
        {
            var side = close - Circle; if (side.sqrMagnitude < 1e-4f) side = Perp((b - a).normalized);
            R.dadPath.Add(Circle + side.normalized * 1.0f);
        }
        R.dadPath.Add(b);
        for (int i = 1; i < R.dadPath.Count; i++) R.dadWalk += (R.dadPath[i] - R.dadPath[i - 1]).magnitude;
        R.stepsDown = b.y < StepZ1 ? 2 : b.y < StepZ2 ? 1 : 0;
        // 世昌
        float dv = (v - Circle).magnitude;
        R.son = dv < 1.0f ? SonMode.收势站定 : dv < 1.6f ? SonMode.收着打 : SonMode.照常打拳;
        // 世昌收势后站到爹身边（爹的一侧，离游客远的那边，0.7 m）
        var fwd = (v - R.dad).normalized; var s1 = R.dad + Perp(fwd) * 0.7f; var s2 = R.dad - Perp(fwd) * 0.7f;
        R.sonStand = (Why(s1, obs) == null && (s1 - v).magnitude >= (s2 - v).magnitude) || Why(s2, obs) != null ? s1 : s2;
        // 根叔
        R.genshu = (v - GenWest).magnitude < 1.2f || (R.dad - GenWest).magnitude < 0.8f ? GenEast : GenWest;
        return R;
    }
    static int Deg(int k) => ((k + 1) / 2) * 30 * (k % 2 == 1 ? 1 : -1);
    static Vector2 Rot(Vector2 d, float deg) { float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); return new Vector2(d.x * c - d.y * s, d.x * s + d.y * c); }
    static Vector2 Perp(Vector2 d) => new Vector2(-d.y, d.x);

    void OnDrawGizmos()
    {
        var y = 0.05f; Gizmos.color = new Color(1, .5f, 0); DrawCircle(Circle, 1.2f, y); Gizmos.color = Color.red; DrawCircle(Circle, 0.75f, y);
        if (last.dadPath == null) return;
        Gizmos.color = Color.blue; for (int i = 1; i < last.dadPath.Count; i++) Gizmos.DrawLine(V3(last.dadPath[i - 1], y), V3(last.dadPath[i], y));
        Gizmos.DrawSphere(V3(last.dad, 0.9f), 0.15f); Gizmos.color = Color.green; Gizmos.DrawSphere(V3(last.sonStand, 0.8f), 0.12f);
        Gizmos.color = Color.magenta; Gizmos.DrawSphere(V3(last.genshu, 0.9f), 0.12f);
    }
    static Vector3 V3(Vector2 p, float y) => new Vector3(p.x, y, p.y);
    static void DrawCircle(Vector2 c, float r, float y) { for (int i = 0; i < 36; i++) { float a = i * 10 * Mathf.Deg2Rad, b = (i + 1) * 10 * Mathf.Deg2Rad; Gizmos.DrawLine(V3(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, y), V3(c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r, y)); } }
}
