// 实地模式里的「现场布置」：校准对齐后按 A 进入。
//   记点页：右手柄小球依次点真实特征点（门槛四角、抱鼓石四角、柱脚、矮栏两端、街沿两端），自动推出门槛宽/墙/抱鼓石/柱子/矮栏/活动范围的真实位置。
//   调物页：选中、抓着挪/转、摇杆改宽深、点两个对角重新定盒、停用（现场没有）、新加禁入盒；鸡窝/鸭/公鸡原位直接抓着挪。
//   A 保存  B 撤销（最多 50 步）  X 换页  Y 短按退出并保存  Y 按住 2 秒全部恢复线稿默认（可撤销）。
// 存档 field_layout.json（与 field_calib.json 同目录，存绝对值：重复套用结果不变），下次进实地模式自动套用；回线稿模式时场景恢复原样。
// 编辑器菜单「DSC/实地/导入现场布置」把它写回 unitylatest 并出偏差表。
using System;
using System.Collections.Generic;
using System.IO;
using Dsc.Birds;
using UnityEngine;

public class FieldLayout
{
    public const int Version = 1;
    public const string FileName = "field_layout.json";
    public const string AddedRoot = "现场新增禁入";
    public enum Kind { Box, Area, Brood, Duck, Rooster, Prop }
    public enum Page { Points, Items }

    public class Item
    {
        public string id, name, scene, path; public Kind kind; public bool added, alive = true;
        public Transform t; public BoxCollider bc; public BirdBrain bird;
        public readonly List<BirdBrain> birds = new List<BirdBrain>();
        public readonly List<Feat> feats = new List<Feat>();
        public Item pin; public Feat pinFeat;            // 墙：跟着门槛端点走
        public Vector3 c0; public Vector2 s0; public float yaw0; public bool en0 = true;
        public Vector3 c; public Vector2 s; public float yaw; public bool en = true;
        public string src = "线稿";
        public bool IsBox => kind == Kind.Box || kind == Kind.Area;
        public bool HasSize => IsBox;
        public float H => bc ? bc.size.y * Mathf.Abs(bc.transform.lossyScale.y) : 0.5f;
    }

    public class Feat
    {
        public string id, name, itemName; public Vector2 quad; public int calib = -1;
        public Item item; public Vector2 local;           // 在物件本地的角/面中点（±1 / 0）
        public Vector3 model, meas; public bool has; public string time = "";
    }

    // 特征点清单（quad = 世界方向象限：x 东 +，z 北/门内 +；站在门外面朝门左手是西）
    static readonly (string id, string name, string item, float qx, float qz, int calib)[] FeatDefs =
    {
        ("gate_w", "门槛西端 外沿与地面交角", "门槛", -1, -1, 0),
        ("gate_e", "门槛东端 外沿与地面交角", "门槛", 1, -1, 1),
        ("gate_wi", "门槛西端 内沿（门内侧）与地面交角", "门槛", -1, 1, -1),
        ("gate_ei", "门槛东端 内沿（门内侧）与地面交角", "门槛", 1, 1, -1),
        ("drumw_1", "西抱鼓石 街面侧·西角（地面）", "抱鼓石_西", -1, -1, -1),
        ("drumw_2", "西抱鼓石 街面侧·东角（地面）", "抱鼓石_西", 1, -1, -1),
        ("drumw_3", "西抱鼓石 贴墙侧·东角（地面）", "抱鼓石_西", 1, 1, -1),
        ("drumw_4", "西抱鼓石 贴墙侧·西角（地面）", "抱鼓石_西", -1, 1, -1),
        ("drume_1", "东抱鼓石 街面侧·西角（地面）", "抱鼓石_东", -1, -1, -1),
        ("drume_2", "东抱鼓石 街面侧·东角（地面）", "抱鼓石_东", 1, -1, -1),
        ("drume_3", "东抱鼓石 贴墙侧·东角（地面）", "抱鼓石_东", 1, 1, -1),
        ("drume_4", "东抱鼓石 贴墙侧·西角（地面）", "抱鼓石_东", -1, 1, -1),
        ("col_w", "西檐柱 柱脚北侧（朝门）中点", "檐柱_西", 0, 1, 2),
        ("col_e", "东檐柱 柱脚北侧（朝门）中点", "檐柱_东", 0, 1, 3),
        ("pil_w", "西堂柱（门内）柱脚南侧（朝门）中点", "堂柱_西前", 0, -1, -1),
        ("pil_e", "东堂柱（门内）柱脚南侧（朝门）中点", "堂柱_东前", 0, -1, -1),
        ("rail_w", "红色矮栏 西端 朝门面与地面交角", "红色矮栏", -1, -1, -1),
        ("rail_e", "红色矮栏 东端 朝门面与地面交角", "红色矮栏", 1, -1, -1),
        ("step_w", "活动范围靠街边界（台阶边/街沿）西端", "活动范围", -1, -1, -1),
        ("step_e", "活动范围靠街边界（台阶边/街沿）东端", "活动范围", 1, -1, -1),
    };

    readonly FieldMode fm;
    BirdSpawnPoint sp;
    bool scanned;
    public readonly List<Item> items = new List<Item>();
    public readonly List<Feat> feats = new List<Feat>();
    readonly List<ItemJ> orphans = new List<ItemJ>();
    public Page page = Page.Points;
    public int cur;
    public Item sel;
    public bool hasPending; public Vector3 pending;
    public string lastSaved = "";
    public int undoCount => undo.Count;
    public static Action<string> Log;            // 模拟器挂日志

    public FieldLayout(FieldMode m) { fm = m; }
    public static string FilePath => Path.Combine(FieldMode.Dir, FileName);
    Transform Rig => fm.Rig;

    // ================= 扫描场景 =================
    static string PathOf(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }
    static Vector3 Flat(Vector3 a) { a.y = 0f; return a; }
    static float YawOf(Transform t) => t.eulerAngles.y;
    public static Quaternion Ry(float y) => Quaternion.Euler(0f, y, 0f);

    public void Scan()
    {
        if (scanned) return;
        scanned = true;
        sp = UnityEngine.Object.FindObjectOfType<BirdSpawnPoint>();
        if (!sp || !sp.area) { Debug.Log("DSC_LAYOUT no spawn point / area"); return; }
        var ab = sp.area.bounds; ab.Expand(new Vector3(4f, 20f, 4f));     // 正门区域 = 活动范围外扩 2 m
        var ids = new HashSet<string>();
        Item Add(Item it)
        {
            var id = it.scene + ":" + it.path; var k = id; int n = 1; while (ids.Contains(k)) k = id + "~" + (++n);
            ids.Add(k); it.id = k; items.Add(it); Read(it); it.c0 = it.c; it.s0 = it.s; it.yaw0 = it.yaw; it.en0 = it.en; return it;
        }
        Item Box(BoxCollider bc, Kind k, string name = null) => Add(new Item { kind = k, t = bc.transform, bc = bc, name = name ?? bc.name, scene = bc.gameObject.scene.name, path = PathOf(bc.transform) });

        var boxes = new List<BoxCollider>();
        if (sp.noGo != null) foreach (var b in sp.noGo) if (b && !boxes.Contains(b)) boxes.Add(b);
        foreach (var o in UnityEngine.Object.FindObjectsOfType<BirdObstacle>(true)) { var b = o.GetComponent<BoxCollider>(); if (b && !boxes.Contains(b)) boxes.Add(b); }
        var seenT = new HashSet<Transform>();
        foreach (var b in boxes)
        {
            var c = b.transform.TransformPoint(b.center); if (!ab.Contains(new Vector3(c.x, ab.center.y, c.z))) continue;
            if (!seenT.Add(b.transform)) Debug.Log("DSC_LAYOUT warn shared transform " + PathOf(b.transform));
            Box(b, Kind.Box);
        }
        Box(sp.area, Kind.Area, "活动范围");
        if (sp.brood) { var it = Add(new Item { kind = Kind.Brood, t = sp.brood, name = "鸡窝（母鸡+小鸡）", scene = sp.gameObject.scene.name, path = PathOf(sp.brood) }); }
        if (sp.duck) { var it = Add(new Item { kind = Kind.Duck, t = sp.duck, name = "鸭原位", scene = sp.gameObject.scene.name, path = PathOf(sp.duck) }); }
        foreach (var b in UnityEngine.Object.FindObjectsOfType<BirdBrain>())
        {
            if (b.kind == BirdKind.Rooster && ab.Contains(new Vector3(b.Home.x, ab.center.y, b.Home.z)))
                Add(new Item { kind = Kind.Rooster, t = b.transform, bird = b, name = "公鸡原位", scene = b.gameObject.scene.name, path = PathOf(b.transform) });
            if (b.transform.IsChildOf(sp.transform) || (sp.area && b.area == sp.area))
            {
                var k = b.kind == BirdKind.Duck ? Kind.Duck : (b.kind == BirdKind.Hen || b.kind == BirdKind.Chick) ? Kind.Brood : (Kind)(-1);
                var host = items.Find(i => i.kind == k); if (host != null && !host.birds.Contains(b)) host.birds.Add(b);
            }
        }
        var props = GameObject.Find("线稿祠堂道具");
        if (props)
            foreach (Transform g in props.transform)
                foreach (Transform p in (g.childCount > 0 ? (System.Collections.IEnumerable)g : new[] { g }))
                {
                    if (seenT.Contains(p) || !ab.Contains(new Vector3(p.position.x, ab.center.y, p.position.z))) continue;
                    Add(new Item { kind = Kind.Prop, t = p, name = p.name, scene = p.gameObject.scene.name, path = PathOf(p) });
                }

        // 特征点 → 物件
        foreach (var d in FeatDefs)
        {
            var it = items.Find(i => i.name == d.item && i.IsBox);
            if (it == null) { Debug.Log("DSC_LAYOUT feature item missing " + d.item); continue; }
            var v = Quaternion.Inverse(Ry(it.yaw0)) * new Vector3(d.qx, 0f, d.qz);
            var f = new Feat { id = d.id, name = d.name, itemName = d.item, quad = new Vector2(d.qx, d.qz), calib = d.calib, item = it, local = new Vector2(Mathf.Round(v.x), Mathf.Round(v.z)) };
            f.model = ModelPt(it, f.local); feats.Add(f); it.feats.Add(f);
            if (f.calib >= 0 && f.calib < FieldMode.PtWorld.Length) Debug.Log("DSC_LAYOUT calibpt " + f.id + " model=" + f.model.ToString("F3") + " ptworld=" + FieldMode.PtWorld[f.calib].ToString("F3") + " d=" + Vector3.Distance(Flat(f.model), Flat(FieldMode.PtWorld[f.calib])).ToString("0.000"));
        }
        // 墙跟门槛端点：西墙钉 P1（门槛西端外沿），东墙钉 P2
        var gw = feats.Find(f => f.id == "gate_w"); var ge = feats.Find(f => f.id == "gate_e");
        var ww = items.Find(i => i.name == "头门前墙_西"); var we = items.Find(i => i.name == "头门前墙_东");
        if (ww != null && gw != null) { ww.pin = gw.item; ww.pinFeat = gw; }
        if (we != null && ge != null) { we.pin = ge.item; we.pinFeat = ge; }
        Debug.Log("DSC_LAYOUT scan items=" + items.Count + " feats=" + feats.Count + " brood=" + Count(Kind.Brood) + " duck=" + Count(Kind.Duck) + " boxes=" + items.FindAll(i => i.kind == Kind.Box).Count + " props=" + items.FindAll(i => i.kind == Kind.Prop).Count);
    }
    int Count(Kind k) { var it = items.Find(i => i.kind == k); return it == null ? 0 : it.birds.Count; }

    static Vector3 ModelPt(Item it, Vector2 l) { var p = it.c0 + Ry(it.yaw0) * new Vector3(l.x * it.s0.x * .5f, 0f, l.y * it.s0.y * .5f); p.y = FieldMode.Origin.y; return p; }

    // ================= 读 / 写场景 =================
    void Read(Item it)
    {
        switch (it.kind)
        {
            case Kind.Box: case Kind.Area:
                var t = it.t; var ls = t.lossyScale;
                it.c = t.TransformPoint(it.bc.center); it.s = new Vector2(it.bc.size.x * Mathf.Abs(ls.x), it.bc.size.z * Mathf.Abs(ls.z)); it.yaw = YawOf(t); it.en = it.bc.enabled; break;
            case Kind.Rooster: it.c = it.bird.Home; it.yaw = YawOf(it.t); break;
            default: it.c = it.t.position; it.yaw = YawOf(it.t); break;
        }
    }

    void Write(Item it, Vector3 c, Vector2 s, float yaw, bool en, bool alive)
    {
        if (!it.t) return;
        switch (it.kind)
        {
            case Kind.Box: case Kind.Area:
            {
                var t = it.t;
                if (it.added && t.gameObject.activeSelf != alive) t.gameObject.SetActive(alive);
                float dy = Mathf.DeltaAngle(YawOf(t), yaw); if (Mathf.Abs(dy) > 1e-4f) t.rotation = Ry(dy) * t.rotation;
                var ls = t.lossyScale; var sz = it.bc.size;
                sz.x = Mathf.Max(0.02f, s.x) / Mathf.Max(1e-4f, Mathf.Abs(ls.x)); sz.z = Mathf.Max(0.02f, s.y) / Mathf.Max(1e-4f, Mathf.Abs(ls.z)); it.bc.size = sz;
                t.position += c - t.TransformPoint(it.bc.center);
                it.bc.enabled = (it.kind == Kind.Area || en) && alive;
                break;
            }
            case Kind.Brood: case Kind.Duck:
            {
                var d = Flat(c - it.t.position); if (d.sqrMagnitude < 1e-8f) break;
                it.t.position += d;
                foreach (var b in it.birds) if (b) b.Rehome(b.Home + d);
                break;
            }
            case Kind.Rooster:
            {
                var d = Flat(c - it.bird.Home); if (d.sqrMagnitude < 1e-8f) break;
                it.bird.Rehome(it.bird.Home + d);
                break;
            }
            case Kind.Prop:
            {
                float dy = Mathf.DeltaAngle(YawOf(it.t), yaw); if (Mathf.Abs(dy) > 1e-4f) it.t.rotation = Ry(dy) * it.t.rotation;
                it.t.position = new Vector3(c.x, it.t.position.y, c.z);
                break;
            }
        }
    }
    void Write(Item it) => Write(it, it.c, it.s, it.yaw, it.en, it.alive);

    void Commit(bool birdsToo = true)
    {
        foreach (var it in items) if (birdsToo || it.IsBox || it.kind == Kind.Prop) Write(it);
        if (sp) sp.Rebuild();
        fm.RebuildGuides();
        Draw();
    }

    // 回线稿模式：场景恢复原样（布置值留在内存/存档里）
    public void RestoreScene()
    {
        foreach (var it in items) Write(it, it.c0, it.s0, it.yaw0, it.en0, !it.added);
        if (sp) sp.Rebuild();
        if (lines) UnityEngine.Object.Destroy(lines);
    }

    void ResetState()
    {
        foreach (var it in items) { it.c = it.c0; it.s = it.s0; it.yaw = it.yaw0; it.en = it.en0; it.src = "线稿"; if (it.added) it.alive = false; }
        foreach (var f in feats) { f.has = false; f.time = ""; }
        orphans.Clear();
    }

    // ================= 特征点 → 物件 =================
    public bool CalibMeasured(int i, out Vector3 p)
    {
        var f = feats.Find(x => x.calib == i && x.has); p = f != null ? f.meas : default; return f != null;
    }

    public void RecordCalib(IList<Vector3> world)
    {
        if (!scanned) Scan();
        Push();
        var touched = new HashSet<Item>();
        for (int i = 0; i < world.Count; i++)
        {
            var f = feats.Find(x => x.calib == i); if (f == null) continue;
            f.meas = world[i]; f.has = true; f.time = Now(); touched.Add(f.item);
        }
        foreach (var it in touched) Derive(it);
        Commit();
        Save();
    }

    static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    // 由该物件的已测点（相对线稿默认）推出位置/朝向/尺寸；墙跟着门槛端点刚体走
    void Derive(Item it)
    {
        var ms = it.feats.FindAll(f => f.has);
        if (it.kind == Kind.Area) DeriveArea(it, ms);
        else if (ms.Count == 0) { it.c = it.c0; it.s = it.s0; it.yaw = it.yaw0; it.src = "线稿"; }
        else if (ms.Count == 1) { it.c = it.c0 + Flat(ms[0].meas - ms[0].model); it.s = it.s0; it.yaw = it.yaw0; it.src = "记点"; }
        else
        {
            var p = new List<Vector3>(); var v = new List<Vector3>();
            foreach (var f in ms) { p.Add(Flat(f.model)); v.Add(Flat(f.meas)); }
            FieldMode.Fit(p, v, out var pos, out var dyaw, null);
            var R = Ry(dyaw);
            var c = R * Flat(it.c0) + pos; c.y = it.c0.y;
            float yaw = it.yaw0 + dyaw; var Ri = Quaternion.Inverse(Ry(yaw));
            var s = it.s0;
            // 某轴两侧都有点 → 该轴尺寸和中心按实测
            for (int ax = 0; ax < 2; ax++)
            {
                float sp = 0, sn = 0; int np = 0, nn = 0;
                foreach (var f in ms)
                {
                    float sg = ax == 0 ? f.local.x : f.local.y; if (Mathf.Abs(sg) < .5f) continue;
                    var l = Ri * Flat(f.meas - c); float val = ax == 0 ? l.x : l.z;
                    if (sg > 0) { sp += val; np++; } else { sn += val; nn++; }
                }
                if (np > 0 && nn > 0)
                {
                    float hi = sp / np, lo = sn / nn; float size = Mathf.Max(0.05f, hi - lo), mid = (hi + lo) * .5f;
                    if (ax == 0) s.x = size; else s.y = size;
                    c += Ry(yaw) * (ax == 0 ? new Vector3(mid, 0, 0) : new Vector3(0, 0, mid));
                }
            }
            it.c = c; it.s = s; it.yaw = yaw; it.src = "记点";
        }
        // 钉在这个物件特征点上的墙
        foreach (var w in items)
        {
            if (w.pin != it) continue;
            var pf = w.pinFeat;
            if (!pf.has) { w.c = w.c0; w.yaw = w.yaw0; w.s = w.s0; w.src = "线稿"; continue; }
            float dy = Mathf.DeltaAngle(it.yaw0, it.yaw);
            var c = Flat(pf.meas) + Ry(dy) * Flat(w.c0 - pf.model); c.y = w.c0.y;
            w.c = c; w.yaw = w.yaw0 + dy; w.s = w.s0; w.src = "记点";
        }
    }

    // 活动范围：只挪靠街那条边（台阶/街沿），其余三边不动
    void DeriveArea(Item it, List<Feat> ms)
    {
        it.c = it.c0; it.s = it.s0; it.yaw = it.yaw0; it.src = "线稿";
        if (ms.Count == 0) return;
        var R = Ry(it.yaw0); var Ri = Quaternion.Inverse(R);
        float z = 0; foreach (var f in ms) z += (Ri * Flat(f.meas - it.c0)).z; z /= ms.Count;
        float sgn = ms[0].local.y < 0 ? -1f : 1f;
        float far = -sgn * it.s0.y * .5f, near = z;
        float size = Mathf.Max(0.3f, Mathf.Abs(far - near)), mid = (far + near) * .5f;
        it.s = new Vector2(it.s0.x, size); it.c = it.c0 + R * new Vector3(0, 0, mid); it.src = "记点";
    }

    // ================= 撤销 =================
    struct ISnap { public Vector3 c; public Vector2 s; public float yaw; public bool en, alive; public string src; }
    struct FSnap { public Vector3 meas; public bool has; public string time; }
    class Snap { public ISnap[] it; public FSnap[] f; }
    readonly List<Snap> undo = new List<Snap>();

    Snap Take()
    {
        var s = new Snap { it = new ISnap[items.Count], f = new FSnap[feats.Count] };
        for (int i = 0; i < items.Count; i++) { var x = items[i]; s.it[i] = new ISnap { c = x.c, s = x.s, yaw = x.yaw, en = x.en, alive = x.alive, src = x.src }; }
        for (int i = 0; i < feats.Count; i++) { var f = feats[i]; s.f[i] = new FSnap { meas = f.meas, has = f.has, time = f.time }; }
        return s;
    }
    void Push() { undo.Add(Take()); if (undo.Count > 50) undo.RemoveAt(0); }
    public bool Undo()
    {
        if (undo.Count == 0) return false;
        var s = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
        for (int i = 0; i < items.Count; i++)
        {
            var x = items[i];
            if (i < s.it.Length) { var q = s.it[i]; x.c = q.c; x.s = q.s; x.yaw = q.yaw; x.en = q.en; x.alive = q.alive; x.src = q.src; }
            else x.alive = false;
        }
        for (int i = 0; i < feats.Count && i < s.f.Length; i++) { feats[i].meas = s.f[i].meas; feats[i].has = s.f[i].has; feats[i].time = s.f[i].time; }
        if (sel != null && !sel.alive) sel = null;
        Commit();
        return true;
    }

    // 长按 Y：物件全部回线稿默认、新增的去掉、现场点只留校准那几个（可撤销）
    public void RestoreDefaults()
    {
        Push();
        foreach (var it in items) { it.c = it.c0; it.s = it.s0; it.yaw = it.yaw0; it.en = it.en0; it.src = "线稿"; if (it.added) it.alive = false; }
        foreach (var f in feats) if (f.calib < 0) { f.has = false; f.time = ""; }
        sel = null; hasPending = false;
        Commit();
    }

    // ================= 存 / 读 =================
    [Serializable] public class FeatJ { public string id, name; public Vector3 model, measured; public bool has; public string time; }
    [Serializable] public class ItemJ { public string id, name, kind, scene, path, src; public bool added, enabled; public Vector3 center0, center; public Vector2 size0, size; public float yaw0, yaw; }
    [Serializable] public class LayoutJ { public int version; public string time, calibTime, device, app; public Vector3 rigPos; public float rigYaw; public List<FeatJ> features = new List<FeatJ>(); public List<ItemJ> items = new List<ItemJ>(); }

    public LayoutJ ToJ()
    {
        var j = new LayoutJ { version = Version, time = Now(), calibTime = fm.calibTime, device = SystemInfo.deviceModel, app = Application.version, rigPos = Rig ? Rig.position : default, rigYaw = Rig ? Rig.eulerAngles.y : 0f };
        foreach (var f in feats) j.features.Add(new FeatJ { id = f.id, name = f.name, model = f.model, measured = f.meas, has = f.has, time = f.time });
        foreach (var it in items)
        {
            if (!it.alive) continue;
            j.items.Add(new ItemJ { id = it.id, name = it.name, kind = it.kind.ToString(), scene = it.scene, path = it.path, src = it.src, added = it.added, enabled = it.en, center0 = it.c0, center = it.c, size0 = it.s0, size = it.s, yaw0 = it.yaw0, yaw = it.yaw });
        }
        j.items.AddRange(orphans);
        return j;
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(FieldMode.Dir);
            File.WriteAllText(FilePath, JsonUtility.ToJson(ToJ(), true));
            lastSaved = Now();
            Debug.Log("DSC_LAYOUT saved " + FilePath);
            return true;
        }
        catch (Exception e) { Debug.Log("DSC_LAYOUT save err " + e.Message); return false; }
    }

    public static LayoutJ ReadFile(string path)
    {
        try { if (File.Exists(path)) return JsonUtility.FromJson<LayoutJ>(File.ReadAllText(path)); } catch (Exception e) { Debug.Log("DSC_LAYOUT read err " + e.Message); }
        return null;
    }

    // 进实地模式时调：先回线稿默认值，再套存档
    public void LoadAndApply()
    {
        if (!scanned) Scan();
        ResetState(); undo.Clear(); sel = null; hasPending = false;
        var j = ReadFile(FilePath);
        int n = 0, miss = 0;
        if (j != null)
        {
            foreach (var fj in j.features) { var f = feats.Find(x => x.id == fj.id); if (f == null) continue; f.meas = fj.measured; f.has = fj.has; f.time = fj.time; }
            foreach (var ij in j.items)
            {
                var it = items.Find(x => x.id == ij.id);
                if (it == null && ij.added) it = NewBox(ij.center, ij.name, ij.id);
                if (it == null) { orphans.Add(ij); miss++; continue; }
                it.alive = true; it.c = ij.center; it.s = ij.size; it.yaw = ij.yaw; it.en = ij.enabled; it.src = ij.src; n++;
            }
        }
        Commit();
        Debug.Log("DSC_LAYOUT load " + (j == null ? "none" : "time=" + j.time + " items=" + n + " missing=" + miss));
    }

    Item NewBox(Vector3 at, string name = null, string id = null)
    {
        var root = sp.transform.Find(AddedRoot);
        if (!root) { root = new GameObject(AddedRoot).transform; root.SetParent(sp.transform, false); }
        int k = 1; while (items.Exists(i => i.added && i.name == "现场新增_" + k.ToString("00"))) k++;
        var go = new GameObject(name ?? "现场新增_" + k.ToString("00"));
        go.transform.SetParent(root, false);
        var bc = go.AddComponent<BoxCollider>(); go.AddComponent<BirdObstacle>();
        bc.isTrigger = true; bc.size = new Vector3(0.5f, 1f, 0.5f); bc.center = new Vector3(0f, 0.5f, 0f);
        float gy = items.Find(i => i.name == "门槛")?.yaw ?? 0f;
        go.transform.rotation = Ry(gy);
        go.transform.position = new Vector3(at.x, FieldMode.Origin.y, at.z);
        var it = new Item { kind = Kind.Box, t = go.transform, bc = bc, name = go.name, scene = go.scene.name, path = PathOf(go.transform), added = true, src = "新增" };
        it.id = id ?? "added:" + go.name;
        items.Add(it); Read(it); it.c0 = it.c; it.s0 = it.s; it.yaw0 = it.yaw; it.en0 = true;
        return it;
    }

    // ================= 操作 =================
    public void Begin()
    {
        page = Page.Points; cur = NextOpen(-1); sel = null; hasPending = false;
        Draw(); Status();
    }

    public void End(bool save)
    {
        if (save) Save();
        grabbing = false; hasPending = false; sel = null;
        if (lines) UnityEngine.Object.Destroy(lines);
        fm.EndLayout();
    }

    int NextOpen(int from)
    {
        for (int k = 1; k <= feats.Count; k++) { int i = (from + k + feats.Count) % feats.Count; if (!feats[i].has) return i; }
        return Mathf.Clamp(from + 1, 0, feats.Count - 1) % Mathf.Max(1, feats.Count);
    }

    public void Measure(int i, Vector3 world)
    {
        if (i < 0 || i >= feats.Count) return;
        Push();
        var f = feats[i]; f.meas = world; f.has = true; f.time = Now();
        Derive(f.item); Commit(false);
        Log?.Invoke("MEASURE " + f.id + " " + world.ToString("F3"));
    }

    public void ClearPt(int i)
    {
        if (i < 0 || i >= feats.Count || !feats[i].has) return;
        Push(); feats[i].has = false; feats[i].time = ""; Derive(feats[i].item); Commit(false);
    }

    // 选物件：离小球最近（盒子 = 到盒子地面投影的距离；活动范围 = 到边线的距离；点 = 到中心）；同一位置再按 = 换下一个
    Vector3 lastPick; int pickK;
    public float Dist(Item it, Vector3 w)
    {
        var d = Flat(w - it.c);
        if (!it.IsBox) return d.magnitude;
        var l = Quaternion.Inverse(Ry(it.yaw)) * d; float hx = it.s.x * .5f, hz = it.s.y * .5f;
        float ox = Mathf.Max(0, Mathf.Abs(l.x) - hx), oz = Mathf.Max(0, Mathf.Abs(l.z) - hz);
        float outside = Mathf.Sqrt(ox * ox + oz * oz);
        if (it.kind == Kind.Area) return outside > 0 ? outside : Mathf.Min(hx - Mathf.Abs(l.x), hz - Mathf.Abs(l.z));
        return outside + 0.05f * d.magnitude;
    }

    public Item Pick(Vector3 w)
    {
        var c = items.FindAll(i => i.alive && Dist(i, w) < 1.5f);
        c.Sort((a, b) => Dist(a, w).CompareTo(Dist(b, w)));
        if (c.Count == 0) { sel = null; return null; }
        if (Flat(w - lastPick).magnitude < 0.06f && sel != null) pickK = (pickK + 1) % Mathf.Min(c.Count, 6); else pickK = 0;
        lastPick = w; sel = c[pickK]; hasPending = false;
        Log?.Invoke("PICK " + sel.name);
        return sel;
    }

    public void ToggleEnable()
    {
        if (sel == null || sel.kind != Kind.Box) return;
        Push(); sel.en = !sel.en; sel.src = "手调"; Commit(false);
    }

    public Item AddBox(Vector3 w)
    {
        Push();
        var it = NewBox(w); sel = it; hasPending = false; Commit(false);
        Log?.Invoke("ADD " + it.name);
        return it;
    }

    public void Corner(Vector3 w)
    {
        if (sel == null || !sel.IsBox) return;
        if (!hasPending) { hasPending = true; pending = w; Draw(); return; }
        Push();
        var R = Ry(sel.yaw); var Ri = Quaternion.Inverse(R);
        var a = Ri * Flat(pending); var b = Ri * Flat(w);
        var mid = R * ((a + b) * .5f); mid.y = sel.c.y;
        sel.c = mid; sel.s = new Vector2(Mathf.Max(0.05f, Mathf.Abs(b.x - a.x)), Mathf.Max(0.05f, Mathf.Abs(b.z - a.z))); sel.src = "手调";
        hasPending = false; Commit(false);
    }

    bool grabbing; Vector3 g0, gc0; float gy0, ghy0;
    public bool Grabbing => grabbing;
    float yT; bool yFired; float stT;

    public void Tick()
    {
        var p = fm.pad; var q = fm.prev; float dt = Time.deltaTime;
        bool D(bool a, bool b) => a && !b;
        var w = p.tipOk ? Rig.TransformPoint(p.tip) : Vector3.zero;
        float handYaw = (Rig.rotation * p.rot).eulerAngles.y;

        // Y：短按退出（自动保存），按住 2 秒恢复线稿默认
        if (p.y)
        {
            if (!q.y) { yT = Time.time; yFired = false; }
            else if (!yFired && Time.time - yT > 2f) { yFired = true; RestoreDefaults(); Status("已全部恢复线稿默认（B 可撤销）"); }
        }
        else if (q.y)
        {
            if (!yFired) { End(true); return; }
            yFired = false;
        }
        if (D(p.x, q.x)) { page = page == Page.Points ? Page.Items : Page.Points; grabbing = false; hasPending = false; Draw(); Status(); }
        if (D(p.a, q.a)) { Status(Save() ? "已保存 " + lastSaved : "保存失败"); }
        if (D(p.b, q.b)) { grabbing = false; Status(Undo() ? "已撤销（还可撤 " + undo.Count + " 步）" : "没有可撤销的"); }

        if (page == Page.Points)
        {
            if (D(p.trig, q.trig) && p.tipOk) { Measure(cur, w); cur = NextOpen(cur); Status(); }
            if (Mathf.Abs(p.ls.x) > .6f && Mathf.Abs(q.ls.x) <= .6f) { cur = (cur + (p.ls.x > 0 ? 1 : -1) + feats.Count) % feats.Count; Draw(); Status(); }
            if (D(p.lTrig, q.lTrig)) { ClearPt(cur); Status(); }
            return;
        }

        // 调物页
        if (D(p.trig, q.trig) && p.tipOk) { Pick(w); Draw(); Status(); }
        if (D(p.grip, q.grip) && p.tipOk)
        {
            if (sel == null || Dist(sel, w) > 1.5f) Pick(w);
            if (sel != null) { Push(); grabbing = true; g0 = w; gc0 = sel.c; gy0 = sel.yaw; ghy0 = handYaw; }
            Status();
        }
        if (grabbing && sel != null)
        {
            if (p.grip && p.tipOk)
            {
                var c = gc0 + Flat(w - g0); sel.c = c;
                if (sel.kind == Kind.Box || sel.kind == Kind.Prop) sel.yaw = gy0 + Mathf.DeltaAngle(ghy0, handYaw);
                sel.src = "手调";
                if (sel.IsBox || sel.kind == Kind.Prop) Write(sel);
                Draw();
                if (Time.time > stT) { stT = Time.time + .25f; Status(); }
            }
            else
            {
                grabbing = false; Commit(); Status();
                Log?.Invoke("GRAB_END " + sel.name + " c=" + sel.c.ToString("F3") + " yaw=" + sel.yaw.ToString("0.0"));
            }
        }
        if (sel != null && sel.IsBox && p.rs != Vector2.zero && !grabbing)
        {
            if (q.rs == Vector2.zero) Push();
            sel.s = new Vector2(Mathf.Max(0.05f, sel.s.x + p.rs.x * 0.25f * dt), Mathf.Max(0.05f, sel.s.y + p.rs.y * 0.25f * dt)); sel.src = "手调";
            Write(sel); Draw();
            if (Time.time > stT) { stT = Time.time + .25f; Status(); }
        }
        else if (sel != null && sel.IsBox && p.rs == Vector2.zero && q.rs != Vector2.zero) { Commit(false); Status(); }
        if (D(p.lTrig, q.lTrig) && p.tipOk) { Corner(w); Status(hasPending ? "已记第一个角，再点对角" : null); }
        if (D(p.lClick, q.lClick)) { ToggleEnable(); Status(); }
        if (D(p.rClick, q.rClick) && p.tipOk) { AddBox(w); Status(); }
    }

    static string Cm(float m) => (m * 100f).ToString("0");
    public void Status(string extra = null)
    {
        string s;
        int done = feats.FindAll(f => f.has).Count;
        if (page == Page.Points)
        {
            var f = feats.Count > 0 ? feats[cur] : null;
            s = "现场布置·记点（" + (cur + 1) + "/" + feats.Count + "，已记 " + done + "）\n" + (f != null ? "【" + f.name + "】" + (f.has ? " 已记" : "") : "") +
                "\n扳机 记下并跳下一个   左摇杆左右 换点   左扳机 清掉此点\nX 调物页   A 保存   B 撤销   Y 退出（按住2秒全部恢复线稿）";
        }
        else
        {
            var it = sel;
            var info = it == null ? "未选中（扳机点物件附近）" : "【" + it.name + "】" + KindName(it.kind) + (it.kind == Kind.Box ? (it.en ? " 启用" : " 已停用") : "") +
                (it.HasSize ? " 宽" + Cm(it.s.x) + " 深" + Cm(it.s.y) + "cm" : "") + " 偏离线稿 " + Cm(Flat(it.c - it.c0).magnitude) + "cm";
            s = "现场布置·调物\n" + info + "\n扳机 选最近（再按换下一个）  握把 抓住挪/转  右摇杆 改宽/深\n左扳机 点两个对角定盒  左摇杆按下 停用/启用  右摇杆按下 新加禁入盒\nX 记点页   A 保存   B 撤销   Y 退出";
        }
        if (!string.IsNullOrEmpty(extra)) s = extra + "\n" + s;
        fm.Say(s);
    }
    static string KindName(Kind k) => k == Kind.Box ? "禁入盒" : k == Kind.Area ? "活动范围" : k == Kind.Brood ? "窝" : k == Kind.Duck ? "鸭原位" : k == Kind.Rooster ? "公鸡原位" : "道具";

    // ================= 线框 =================
    GameObject lines; Mesh mesh; Material[] mats;
    static readonly Color[] Cols = { new Color(0.2f, 0.9f, 1f), new Color(1f, 0.9f, 0.1f), new Color(0.45f, 0.45f, 0.45f), new Color(0.2f, 1f, 0.3f), new Color(1f, 0.2f, 0.9f), Color.white, new Color(1f, 0.5f, 0.1f) };
    readonly List<Vector3> lv = new List<Vector3>();
    readonly List<int>[] li = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };

    void Seg(int k, Vector3 a, Vector3 b) { li[k].Add(lv.Count); lv.Add(a); li[k].Add(lv.Count); lv.Add(b); }
    void Cross(int k, Vector3 p, float r) { p.y = FieldMode.Origin.y + 0.01f; Seg(k, p - Vector3.right * r, p + Vector3.right * r); Seg(k, p - Vector3.forward * r, p + Vector3.forward * r); Seg(k, p, p + Vector3.up * r * 2f); }
    void Circle(int k, Vector3 p, float r) { p.y = FieldMode.Origin.y + 0.01f; for (int i = 0; i < 24; i++) { float a0 = i * Mathf.PI / 12f, a1 = (i + 1) * Mathf.PI / 12f; Seg(k, p + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r, p + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r); } }
    void BoxL(int k, Vector3 c, Vector2 s, float yaw, float h)
    {
        var R = Ry(yaw); var cs = new Vector3[8];
        for (int i = 0; i < 8; i++) cs[i] = c + R * new Vector3((i & 1) == 0 ? -s.x * .5f : s.x * .5f, (i & 2) == 0 ? -h * .5f : h * .5f, (i & 4) == 0 ? -s.y * .5f : s.y * .5f);
        int[,] e = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
        for (int i = 0; i < 12; i++) Seg(k, cs[e[i, 0]], cs[e[i, 1]]);
    }

    public void Draw()
    {
        if (fm.state != FieldMode.St.Layout) return;
        if (!lines)
        {
            lines = new GameObject("FieldLayoutLines");
            mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.MarkDynamic();
            lines.AddComponent<MeshFilter>().sharedMesh = mesh;
            mats = new Material[Cols.Length];
            for (int i = 0; i < Cols.Length; i++) { var m = new Material(fm.lineMat); m.color = Cols[i]; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Cols[i]); mats[i] = m; }
            lines.AddComponent<MeshRenderer>().sharedMaterials = mats;
        }
        lv.Clear(); foreach (var l in li) l.Clear();
        float hr = sp ? sp.homeRadius : 0.8f;
        foreach (var it in items)
        {
            if (!it.alive) continue;
            int k = it == sel ? 1 : (it.kind == Kind.Box && !it.en) ? 2 : 0;
            if (page == Page.Points && it.kind == Kind.Prop) continue;
            switch (it.kind)
            {
                case Kind.Box: case Kind.Area: BoxL(k, it.c, it.s, it.yaw, it.kind == Kind.Area ? 0.05f : it.H); break;
                case Kind.Brood: case Kind.Duck: case Kind.Rooster: Circle(k, it.c, it.kind == Kind.Brood ? hr : hr * .5f); Cross(k, it.c, .1f); break;
                default: Circle(k, it.c, .12f); break;
            }
        }
        for (int i = 0; i < feats.Count; i++)
        {
            var f = feats[i];
            if (page == Page.Points && i == cur) { Circle(5, f.model, .15f); Seg(5, f.model, f.model + Vector3.up * .8f); }
            Cross(4, f.model, .06f);
            if (f.has) Cross(3, f.meas, .08f);
        }
        if (hasPending) Cross(6, pending, .12f);
        mesh.Clear(); mesh.subMeshCount = Cols.Length; mesh.SetVertices(lv);
        for (int i = 0; i < Cols.Length; i++) mesh.SetIndices(li[i], MeshTopology.Lines, i);
        mesh.RecalculateBounds();
    }
}
