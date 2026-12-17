// 鸡鸭的"脑子"：感知客人 → 选状态 → 写姿势目标 + 移动。挂在鸟的根物体上（GLB 模型做它的子物体）。
// 优先级：受惊逃跑 5 > 护崽 / 插播 4 > 警戒 3 > 吃食 / 好奇 / 嘎嘎 2 > 跟妈妈 1 > 闲时动作 0。
// 硬规则：永远不比 minGuestDist 更靠近客人、不碰手（handClear）；护崽只挡不冲（离客人 ≥ minGuestDist+0.3）。
using System.Collections.Generic;
using UnityEngine;

namespace Dsc.Birds
{
    [RequireComponent(typeof(BirdRig))]
    public class BirdBrain : MonoBehaviour
    {
        public enum State { Idle, Wander, Peck, Scratch, Dabble, Preen, Shake, WingStretch, Follow, Feed, Curious, Quack, Alert, Flee, Guard, Show, Return, Crow, WingFlap, Script, Parade, Tag }
        enum ScriptMode { Hold, Walk, Face, Standoff }

        [Header("种类")]
        public BirdKind kind = BirdKind.Hen;
        [Tooltip("开着 = 每次运行用预设覆盖下面的参数；想自己调就关掉")] public bool usePreset = true;
        public BirdProfile profile = new BirdProfile();
        [Tooltip("按 profile.height 自动缩放（GLB 是 1 米高归一化的）")] public bool autoScale = true;

        [Header("场地")]
        [Tooltip("活动范围（BoxCollider，可勾 isTrigger）。空 = 出生点周围 homeRadius")] public BoxCollider area;
        public float homeRadius = 1.5f;
        [Tooltip("有 area 时闲逛也拴在出生点 homeRadius 附近（正门鸡鸭群用，散开后会慢慢聚回原位）")] public bool leashHome;
        [Tooltip("禁入区：鼎座、树池、井台等")] public BoxCollider[] noGo;

        [Header("鸡群")]
        [Tooltip("小鸡填母鸡（空则自动找 3 米内的母鸡）；12-16 白鸭填灰鸭 = 跟着灰鸭走（不再自己跟人）")] public BirdBrain mother;
        [Tooltip("非小鸡跟同伴时（白鸭跟灰鸭）：离同伴超过这个距离就跟上去（米）")] public float mateFollowDist = 1.0f;

        [Header("声音（可空）")]
        public AudioSource voice;
        [Tooltip("平时叫 / 鸭子嘎嘎 / 母鸡咯咯唤崽")] public AudioClip[] calls;
        [Tooltip("受惊、警戒")] public AudioClip[] alarms;
        [Tooltip("吃到东西")] public AudioClip[] happy;
        [Tooltip("公鸡打鸣（实录）")] public AudioClip[] crows;

        [Header("调试")] public bool log;

        public State Now => state;
        /// <summary>归队原位（Awake 时的位置；实地布置挪窝后由 Rehome 改）</summary>
        public Vector3 Home => home;

        /// <summary>实地布置用：换归队原位（teleport = 直接挪过去），回到闲着状态。不改任何行为参数。</summary>
        public void Rehome(Vector3 p, bool teleport = true)
        {
            home = p; groundY = p.y; goal = p;
            if (teleport) transform.position = p;
            scared = false;
            if (autonomous) Enter(State.Idle);
        }
        public bool CanPerform => Pri(state) < 3;
        public readonly List<BirdBrain> chicks = new List<BirdBrain>();
        public static List<BirdBrain> All => all;
        public BirdProfile P => prof;

        static readonly List<BirdBrain> all = new List<BirdBrain>();

        BirdRig rig;
        BirdProfile prof;
        State state, showAs;
        float t0, dur, groundY, calmT, habit, nextVoice, nextSacc, curiousCd, quackCd, gazeT, flapNow, sub0;
        float saccYaw, saccPitch, saccRoll, eyeSide = 20f, side = 1f, wantSpeed, backSpeed, speedNow, bestD, lastProgT, lastFoodT;
        int count, said, pecks, feedN;
        bool lookGuest, flapStretch, guestCalm, feeding;
        Vector3 home, goal, wantDir, followOff, feedOff;
        BirdGuests.Guest threat, gazer;
        float threatD = float.MaxValue;
        float crowCd;
        Vector3 fleeDest; bool fleeSet, sidestep;   // 公鸡：一次受惊只挪到进 Flee 时定下的那一点
        // 剧情脚本控制（ScriptWalkTo / ScriptFace / Crow / WingStandoff / SetAutonomous）
        bool autonomous = true;
        ScriptMode scriptMode;
        Vector3 scriptGoal, scriptLook; Transform scriptLookT; bool scriptHasLook;
        float scriptSpeed, scriptT0, scriptSecs;
        BirdDirector.Food food;
        BirdPose pose, fx;
        Vector3[] paradePts; int paradeIdx; bool paradePause; float paradePauseEnd;
        Vector2 followLocal;   // 跟妈妈巡游时：在妈妈身后的位置（x 侧向，y 向后）
        // 12-15 鸭子跟人 + 叫的时候张嘴
        bool tagging; float tagQuackT, stillT, lostT;
        AudioClip mouthClip; float mouthT0, mouthPitch;
        static readonly Dictionary<AudioClip, float[]> envs = new Dictionary<AudioClip, float[]>();

        // ———————————————————— 生命周期 ————————————————————
        void Awake()
        {
            rig = GetComponent<BirdRig>();
            if (usePreset) profile = BirdProfile.Preset(kind);
            SyncProfile();
            home = transform.position; groundY = home.y; goal = home;
            BirdGuests.Ensure();
        }

        // AddComponent<BirdBrain>() 会立刻跑 Awake，这时外部脚本（DscBirdsMenu.Make）还没来得及把 kind 从默认值
        // （母鸡）改成真正的种类，这里算出来的预设是错的。外部设好 kind 后要调这个方法补一次，把 prof / rig.P /
        // autoScale 身高缩放全部按正确的 kind 重算一遍（只改 profile 字段没用，prof 是在 Awake 时就缓存死的）。
        public void ApplyProfile(BirdProfile p)
        {
            profile = p;
            SyncProfile();
        }

        void SyncProfile()
        {
            prof = profile;
            if (mother && kind != BirdKind.Chick) { prof = profile.Clone(); prof.tagAlong = false; prof.followDist = mateFollowDist; }   // 白鸭：跟灰鸭，不自己跟人
            if (!rig) rig = GetComponent<BirdRig>();   // 编辑态 AddComponent 不跑 Awake（菜单生成时），这里补取
            if (!rig) return;
            rig.P = prof;
            rig.Init();
            if (autoScale)
            {
                transform.localScale = Vector3.one;
                float h = rig.MeasureHeight();
                if (h > 1e-4f) transform.localScale = Vector3.one * (prof.height / h);
            }
        }

        void OnEnable() { if (!all.Contains(this)) all.Add(this); if (mother && !mother.chicks.Contains(this)) mother.chicks.Add(this); }
        void OnDisable() { all.Remove(this); if (mother) mother.chicks.Remove(this); }

        void Start()
        {
            if (kind == BirdKind.Chick && !mother)
            {
                float best = 3f;
                foreach (var b in all)
                    if (b && b.kind == BirdKind.Hen) { float d = Flat(b.transform.position - transform.position).magnitude; if (d < best) { best = d; mother = b; } }
                if (mother && !mother.chicks.Contains(this)) mother.chicks.Add(this);
            }
            Enter(State.Idle);
            if (prof.jawDeg > 0f && calls != null) foreach (var c in calls) if (c) Envelope(c);   // 先算好声音包络，叫的时候不卡
            nextSacc = Time.time + Random.Range(0f, 1f);
            crowCd = Time.time + Random.Range(8f, Mathf.Max(10f, prof.crowGap));
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            pose = default; fx = default; flapNow = 0f;
            wantDir = Vector3.zero; wantSpeed = 0f; backSpeed = 0f;
            Sense(dt);
            Decide();
            Act(dt);
            Move(dt);
            rig.target = pose; rig.add = fx; rig.flap = flapNow; rig.speed = speedNow; rig.beak = MouthNow();
        }

        // ———————————————————— 感知 ————————————————————
        float EffAlert => Mathf.Lerp(prof.alertDist, prof.fleeDist, habit);
        float EffFlee => Mathf.Lerp(prof.fleeDist, prof.minGuestDist + 0.15f, habit);

        void Sense(float dt)
        {
            threat = BirdGuests.Nearest(transform.position, out threatD);
            guestCalm = false;
            if (threat != null)
            {
                bool slow = threat.speed < 0.25f && threat.handSpeed < 0.5f;
                bool low = threat.head.y - groundY < prof.crouchHeight || HandLow(threat);
                guestCalm = slow && low;
                if (FeedGame.Holding && threat.speed < 0.35f && BirdGuests.Flat(threat.head, FeedGame.HolderPos) < 0.8f) guestCalm = true;   // 拿着米箩喂鸡的客人：站着不动也算温和
                if (threat.speed > prof.fastGuest || threat.handSpeed > prof.fastHand) habit = 0f;
                else if (threatD < prof.alertDist * 1.3f) habit = Mathf.Min(1f, habit + dt / Mathf.Max(0.5f, prof.habituateSec));
            }
            if (kind == BirdKind.Duck)
            {
                gazer = null;
                Vector3 hp = rig.HeadPos;
                foreach (var g in BirdGuests.All)
                {
                    Vector3 to = hp - g.head;
                    if (to.magnitude < 6f && Vector3.Angle(g.fwd, to) < 8f) { gazer = g; break; }
                }
                gazeT = gazer != null ? gazeT + dt : Mathf.Max(0f, gazeT - dt * 2f);
            }
        }

        bool HandLow(BirdGuests.Guest g) =>
            (g.handLOk && g.handL.y - groundY < prof.lureHandHeight + 0.15f) || (g.handROk && g.handR.y - groundY < prof.lureHandHeight + 0.15f);

        bool ChickThreat(BirdGuests.Guest g)
        {
            foreach (var c in chicks) if (c && BirdGuests.Flat(c.transform.position, g.head) < prof.guardDist) return true;
            return false;
        }

        bool FindFood()
        {
            if (BirdDirector.NearestFood(transform.position, prof.lureDist, kind == BirdKind.Chick, out food)) return true;
            foreach (var g in BirdGuests.All)   // 客人把手放低、停住 = 喂
            {
                if (g.handROk && g.handStillR > 0.8f && g.handR.y - groundY < prof.lureHandHeight && BirdGuests.Flat(g.handR, transform.position) < prof.lureDist)
                { food = new BirdDirector.Food { pos = g.handR, radius = 0.1f, until = Time.time + 0.3f }; return true; }
                if (g.handLOk && g.handStillL > 0.8f && g.handL.y - groundY < prof.lureHandHeight && BirdGuests.Flat(g.handL, transform.position) < prof.lureDist)
                { food = new BirdDirector.Food { pos = g.handL, radius = 0.1f, until = Time.time + 0.3f }; return true; }
            }
            return false;
        }

        // ———————————————————— 决策 ————————————————————
        static int Pri(State s)
        {
            switch (s)
            {
                case State.Flee: return 5;
                case State.Guard: case State.Show: case State.Script: return 4;
                case State.Alert: return 3;
                case State.Feed: case State.Curious: case State.Quack: return 2;
                case State.Follow: case State.Parade: case State.Tag: return 1;
                default: return 0;
            }
        }

        void Decide()
        {
            if (!autonomous) return;   // 剧情接管中：不自己做决定（客人最小距离仍由 Constrain 保证）
            State want = State.Idle;
            if (threat != null)
            {
                bool fast = threat.speed > prof.fastGuest || threat.handSpeed > prof.fastHand;
                float fastAt = kind == BirdKind.Rooster ? prof.fleeDist + 0.1f : prof.alertDist;   // 公鸡：客人走得快也要进到 0.8 m 才挪
                float fleeAt = guestCalm ? prof.minGuestDist + 0.1f : EffFlee;
                if (kind == BirdKind.Hen && chicks.Count > 0 && !(FeedGame.Holding && guestCalm) && ChickThreat(threat) && threatD > prof.fleeDist * 0.6f) want = State.Guard;   // 拿米箩站着喂的客人不护崽
                else if (threatD < fleeAt || (fast && threatD < fastAt)) want = State.Flee;
                else if (!guestCalm && threatD < EffAlert) want = State.Alert;
            }
            if (want == State.Idle)
            {
                if (FindFood()) want = State.Feed;
                else if (prof.curious && threat != null && guestCalm && threatD < prof.curiousDist && Time.time > curiousCd) want = State.Curious;
                else if (kind == BirdKind.Duck && gazeT > 1.5f && Time.time > quackCd) want = State.Quack;
                else if (prof.tagAlong && threat != null && threatD > prof.tagFar && threatD < prof.tagRange) want = State.Tag;   // 鸭子跟人：客人走开了就追
                else if (mother && Flat(mother.transform.position - transform.position).magnitude > prof.followDist) want = State.Follow;
            }
            // 妈妈受惊 / 护崽 → 小鸡往妈妈身后跑
            if (mother && (mother.state == State.Flee || mother.state == State.Guard)) want = State.Flee;
            if (want != State.Idle && want != state && Pri(want) > Pri(state))
            {
                // 逃跑/警觉/护崽是安全相关，谁都不拦；其余（跟随/吃食/好奇）小鸡要排这个动作的队，
                // 满了就先留在原状态，等下一帧名额空出来再抢——不会卡死，只是晚一点轮到。
                bool safetyCritical = want == State.Flee || want == State.Alert || want == State.Guard;
                bool paradeFollow = want == State.Follow && mother && mother.state == State.Parade;
                if (safetyCritical || paradeFollow || kind != BirdKind.Chick || BirdDirector.HasRoom(want)) Enter(want);
            }
        }

        State PickAmbient()
        {
            var P = prof;
            float[] w = { P.wIdle, P.wWander, P.wPeck, P.wScratch, P.wDabble, P.wPreen, P.wShake, P.wStretch, P.wFlap, Time.time > crowCd ? P.wCrow : 0f };
            State[] s = { State.Idle, State.Wander, State.Peck, State.Scratch, State.Dabble, State.Preen, State.Shake, State.WingStretch, State.WingFlap, State.Crow };
            // 小鸡要错开闲时动作：同一个动作同时最多 BirdDirector.MaxSameAmbient 只在做，满了这次就不选它
            // （权重清零再按剩下的重新归一，不是简单重随，不会出现"抽到满的就原地卡住"）。
            // Idle 也要封顶——不然别的动作一满，大家全挤去发呆，照样"撞车"。
            // HasRoom 查名额时把自己摘出去（见 BirdDirector.HasRoom）：自己正占着当前这个状态、马上要让位重选，
            // 不摘自己的话连自己原来的状态都会被当成"满了"选不上。
            bool cap = kind == BirdKind.Chick;
            float sum = 0f;
            float[] eff = new float[w.Length];
            for (int i = 0; i < w.Length; i++)
            {
                eff[i] = Mathf.Max(0f, w[i]);
                if (cap && !BirdDirector.HasRoom(s[i], this)) eff[i] = 0f;
                sum += eff[i];
            }
            if (sum <= 0f) return state;   // 极端兜底：排除自己后理论上不会发生；真发生就留在原状态多待一会，不强行挤进 Idle
            float r = Random.value * sum;
            for (int i = 0; i < w.Length; i++) { r -= eff[i]; if (r <= 0f) return s[i]; }
            return state;
        }

        bool scared;   // 受惊逃过：等客人走远、警戒解除后先 Return 回原位
        void Next()
        {
            if (!autonomous) { Enter(State.Script); scriptMode = ScriptMode.Hold; return; }   // 剧情接管中：动作做完原地待命
            if (prof.tagAlong)
            {
                bool near = threat != null && threatD < prof.tagRange;
                if (near) scared = false;                                       // 跟人的鸭子被冲得闪开一下，回头接着跟，不回窝
                else if (tagging) { tagging = false; Enter(State.Return); return; }   // 跟着的客人走远了：回原位
            }
            if (scared && !(mother)) { Enter(State.Return); return; }
            Enter(PickAmbient());
        }

        void Enter(State s, State inner = State.Idle)
        {
            if (log) Debug.Log("[DscBirds] " + name + ": " + state + " → " + s + (s == State.Show ? "(" + inner + ")" : ""));
            if (s == State.Flee || s == State.Guard) scared = true; else if (s == State.Return) scared = false;
            state = s; showAs = inner; t0 = Time.time; calmT = 0f; said = 0; pecks = 0; feeding = false;
            bestD = float.MaxValue; lastProgT = Time.time; lastFoodT = Time.time;
            fleeSet = false; sidestep = kind == BirdKind.Rooster && Random.value < 0.5f;
            Setup(s == State.Show ? inner : s);
        }

        void Setup(State s)
        {
            side = Random.value < 0.5f ? -1f : 1f; dur = 1f;
            switch (s)
            {
                case State.Idle: dur = Random.Range(1f, 3f); break;
                case State.Wander: goal = RandomGoal(); dur = 6f; break;
                case State.Peck: count = Random.Range(1, 5); dur = count * 0.34f + 0.15f; break;
                case State.Scratch: count = Random.Range(2, 4); dur = count * 0.5f + 1.1f; break;
                case State.Dabble: dur = Random.Range(2f, 4f); break;
                case State.Preen: dur = Random.Range(1.5f, 3f); break;
                case State.Shake: dur = 0.7f; break;
                case State.WingStretch: flapStretch = kind == BirdKind.Duck && Random.value < 0.5f; dur = flapStretch ? 1.6f : 1.4f; break;
                case State.Follow: { var c = Random.insideUnitCircle * ChickSpread * Mathf.Max(1f, Mathf.Sqrt((mother ? mother.chicks.Count : 4) / 4f)); followOff = new Vector3(c.x, 0f, c.y);
                        followLocal = new Vector2(Random.Range(-1.0f, 1.0f), Random.Range(0.4f, 2.0f)); dur = 8f; break; }   // 小鸡越多散得越开；巡游时散在妈妈身后 0.4–2 米、左右各 1 米（12-14 用户要更散，原 ±0.6 / 0.35–1.3）
                case State.Feed: dur = 999f; NewFeedOff(); break;
                case State.Curious: dur = Random.Range(3f, 6f); break;
                case State.Quack: count = Random.Range(2, 4); dur = 0.3f + count * 0.45f + 0.3f; break;
                case State.Alert: case State.Flee: case State.Guard: dur = 999f; Say(alarms, 0f); break;
                case State.Crow: dur = 0.7f + CrowLen() + 0.4f; break;
                case State.WingFlap: dur = Random.Range(1.0f, 1.6f); break;
                case State.Script: dur = 999f; break;
                case State.Parade: dur = 999f; paradePause = false; break;
                case State.Tag: dur = 999f; stillT = 0f; lostT = 0f; if (tagQuackT < Time.time + 1f) tagQuackT = Time.time + Random.Range(0.8f, 2f); break;
            }
        }

        // ———————————————————— 对外 ————————————————————
        /// <summary>插播表演，返回秒数（BirdDirector.Interlude 调）</summary>
        public float Perform()
        {
            switch (kind)
            {
                case BirdKind.Hen:
                    Enter(State.Show, State.Scratch);
                    BirdDirector.Scatter(transform.position + rig.Forward * 0.12f, 0.25f, dur + 3f, true);   // 刨出来的"虫"只给小鸡
                    Say(calls, 0f, true);
                    break;
                case BirdKind.Duck: Enter(State.Show, State.Quack); break;
                case BirdKind.Rooster: Enter(State.Show, State.Crow); break;
                default: Enter(State.Show, State.Peck); Say(calls, 0f, true); break;
            }
            return dur;
        }

        /// <summary>母鸡带小鸡巡游：依次走过 pts（最后一个点一般是归队原位），每到一个中间点停下啄几口、咯咯唤小鸡。只在闲着时接（返回是否接了）。</summary>
        public bool StartParade(Vector3[] pts)
        {
            if (!autonomous || pts == null || pts.Length == 0 || Pri(state) > 0) return false;
            paradePts = pts; paradeIdx = 0; Enter(State.Parade); Say(calls, 0f, true); return true;
        }
        public bool Parading => state == State.Parade;
        /// <summary>小鸡散开程度：跟随偏移半径基数（米，15 只时乘约 2）、闲逛离妈妈最远 = 4 倍</summary>
        public static float ChickSpread = 0.8f;   // 12-14 用户：小鸡都散开一些（原 0.5）

        /// <summary>结束受惊（例如剧情需要安静）</summary>
        public void Calm()
        {
            habit = 1f;
            if (state == State.Flee || state == State.Alert || state == State.Guard) Enter(State.Idle);
        }

        // ———————————————————— 剧情脚本接口（第一场景公鸡互动用；剧情本身不在这里写） ————————————————————
        /// <summary>暂停 / 恢复自主行为。暂停后不再自己躲人、闲逛，只执行下面几个脚本动作，做完原地待命（仍不会碰到客人）。</summary>
        public void SetAutonomous(bool on)
        {
            if (on == autonomous) return;
            autonomous = on;
            if (!on) { Enter(State.Script); scriptMode = ScriptMode.Hold; return; }
            scriptLookT = null; scriptHasLook = false;
            if (state == State.Script || state == State.Crow || state == State.WingFlap)
            {
                if (leashHome && !mother && Flat(transform.position - home).magnitude > homeRadius) Enter(State.Return); else Next();
            }
        }
        public bool Autonomous => autonomous;
        /// <summary>脚本动作是否还在做（走路 / 对峙 / 打鸣 / 扑翅）</summary>
        public bool ScriptBusy => (state == State.Script && scriptMode != ScriptMode.Hold) || state == State.Crow || state == State.WingFlap;

        /// <summary>走到某点（speed≤0 用走路速度）。自主模式下走到后恢复自主行为。</summary>
        public void ScriptWalkTo(Vector3 p, float speed = -1f)
        {
            Enter(State.Script); scriptMode = ScriptMode.Walk; scriptT0 = Time.time;
            scriptGoal = p; scriptSpeed = speed > 0f ? speed : prof.walkSpeed;
        }

        /// <summary>面向某人 / 某点并盯着看。暂停自主时一直盯；自主模式下盯 secs 秒后恢复。</summary>
        public void ScriptFace(Transform target, float secs = 3f) { scriptLookT = target; scriptHasLook = false; StartFace(secs); }
        public void ScriptFace(Vector3 point, float secs = 3f) { scriptLookT = null; scriptLook = point; scriptHasLook = true; StartFace(secs); }
        void StartFace(float secs) { Enter(State.Script); scriptMode = ScriptMode.Face; scriptT0 = Time.time; scriptSecs = secs; }

        /// <summary>打鸣（先扑两下翅、再仰头叫），返回秒数。不受打鸣冷却限制。</summary>
        public float Crow() { Enter(State.Crow); return dur; }

        /// <summary>扑翅对峙：转向目标、半张翅、压低头颈、一阵一阵地扑翅；只在原地，不冲过去。</summary>
        public void WingStandoff(Transform target, float secs = 4f) { scriptLookT = target; scriptHasLook = false; StartStandoff(secs); }
        public void WingStandoff(Vector3 point, float secs = 4f) { scriptLookT = null; scriptLook = point; scriptHasLook = true; StartStandoff(secs); }
        void StartStandoff(float secs) { Enter(State.Script); scriptMode = ScriptMode.Standoff; scriptT0 = Time.time; scriptSecs = secs; }

        float CrowLen()
        {
            float m = 0f;
            if (crows != null) foreach (var c in crows) if (c) m = Mathf.Max(m, c.length);
            return m > 0f ? m : 2.5f;
        }

        // ———————————————————— 行为 ————————————————————
        void Act(float dt)
        {
            float t = Time.time - t0;
            State s = state == State.Show ? showAs : state;
            var P = prof;
            switch (s)
            {
                case State.Idle:
                    Saccades(1f);
                    if (t > dur) Next();
                    break;

                case State.Wander:
                {
                    Saccades(0.5f);
                    float spd = P.walkSpeed;
                    if (kind == BirdKind.Chick) spd *= Mathf.PerlinNoise(t * 2f, (GetInstanceID() & 1023) * 0.01f) > 0.5f ? 1.6f : 0.6f;  // 小鸡一阵一阵地跑
                    if (GoTo(goal, spd) || t > dur) Next();
                    break;
                }

                case State.Peck:
                {
                    const float per = 0.34f;
                    int k = (int)(t / per);
                    if (k < count)
                    {
                        PeckFx(PeckCurve(t - k * per));
                        // 小鸡啄一下叫一声（跟 Quack 用一样的 said 计次法，一次啄食动作只响一次）
                        if (kind == BirdKind.Chick && k >= said)
                        {
                            said = k + 1;
                            Say(calls, 0f, true);
                            if (log) Debug.Log("[DscBirds] " + name + ": Peck 叫了一声 (k=" + k + ")");
                        }
                    }
                    if (t > dur) Next();
                    break;
                }

                case State.Scratch:   // 母鸡刨地：左右脚轮流往后刨 → 退半步 → 低头啄两下
                {
                    const float per = 0.5f;
                    pose.bodyPitch = 12f; pose.neckPitch = 25f; pose.headPitch = 10f;
                    if (state == State.Show) Say(calls, 0.7f);
                    int k = (int)(t / per);
                    if (k < count)
                    {
                        float u = (t - k * per) / per, leg, lift;
                        if (u < 0.3f) { float a = u / 0.3f; leg = 18f * a; lift = Mathf.Sin(a * Mathf.PI) * 0.8f; }
                        else if (u < 0.75f) { leg = Mathf.Lerp(18f, -38f, Smooth((u - 0.3f) / 0.45f)); lift = 0f; }
                        else { float a = (u - 0.75f) / 0.25f; leg = Mathf.Lerp(-38f, 0f, a); lift = Mathf.Sin(a * Mathf.PI) * 0.6f; }
                        if ((k & 1) == 0) { fx.legL = leg; fx.liftL = lift; } else { fx.legR = leg; fx.liftR = lift; }
                    }
                    else
                    {
                        float tp = t - count * per;
                        if (tp < 0.3f) backSpeed = -0.12f;
                        else { float tt = tp - 0.3f; int kk = (int)(tt / 0.34f); if (kk < 2) PeckFx(PeckCurve(tt - kk * 0.34f)); }
                    }
                    if (t > dur) Next();
                    break;
                }

                case State.Dabble:   // 鸭子低头"捞"：身体前倾、脖子探到地面、尾巴翘、头左右扫
                {
                    float a = Ramp(t, dur, 0.35f);
                    pose.bodyPitch = 15f * a; pose.neckPitch = 90f * a; pose.headPitch = 10f * a; pose.tailLift = 25f * a;
                    fx.headYaw = Mathf.Sin(t * 5f) * 18f * a;
                    if (a > 0.9f) { wantDir = Flat(rig.Forward).normalized; wantSpeed = 0.04f; }
                    // 鸭子捞食捞到一半嘎嘎一声：跟小鸡啄食叫一声同一套路，一次 Dabble 只响一次
                    if (kind == BirdKind.Duck && said == 0 && t > dur * 0.4f)
                    {
                        said = 1;
                        Say(calls, 0f, true);
                        if (log) Debug.Log("[DscBirds] " + name + ": Dabble 叫了一声");
                    }
                    if (t > dur) Next();
                    break;
                }

                case State.Preen:   // 梳毛：头转到一侧翅膀，嘴啄啄
                {
                    float a = Ramp(t, dur, 0.3f);
                    pose.neckYaw = side * 60f * a; pose.headYaw = side * 85f * a; pose.neckPitch = 20f * a; pose.headPitch = 35f * a;
                    fx.headPitch = Mathf.Sin(t * 28f) * 6f * a;
                    pose.bodyRoll = -side * 6f * a;
                    if (side < 0f) pose.wingL = 0.15f * a; else pose.wingR = 0.15f * a;
                    if (t > dur) Next();
                    break;
                }

                case State.Shake:   // 抖毛
                {
                    float a = 1f - Mathf.Clamp01(t / dur), w = t * Mathf.PI * 2f * 11f;
                    fx.bodyRoll = Mathf.Sin(w) * 14f * a; fx.headYaw = Mathf.Sin(w + 1.2f) * 35f * a; fx.headRoll = Mathf.Sin(w + 0.6f) * 20f * a;
                    fx.wingL = fx.wingR = 0.25f * a; fx.bodyRise = 0.03f * a; fx.tailYaw = Mathf.Sin(w) * 15f * a;
                    if (t > dur) Next();
                    break;
                }

                case State.WingStretch:   // 伸懒腰：单侧翅膀+同侧腿往后伸；鸭子有一半概率是"立起来扑扇"
                {
                    float a = Ramp(t, dur, 0.35f);
                    if (flapStretch) { pose.bodyRise = 0.06f * a; pose.bodyPitch = -25f * a; pose.neckPitch = -15f * a; pose.wingL = pose.wingR = a; flapNow = a > 0.8f ? 1f : 0f; }
                    else
                    {
                        pose.bodyPitch = 8f * a; pose.tailYaw = side * 15f * a;
                        if (side < 0f) { pose.wingL = 0.9f * a; pose.legL = -35f * a; pose.liftL = 0.3f * a; }
                        else { pose.wingR = 0.9f * a; pose.legR = -35f * a; pose.liftR = 0.3f * a; }
                    }
                    if (t > dur) Next();
                    break;
                }

                case State.Follow:   // 小鸡离妈妈远了就追过去，边跑边叽叽
                {
                    if (!mother) { Next(); break; }
                    Vector3 m = mother.transform.position + followOff;
                    if (kind != BirdKind.Chick)   // 白鸭跟灰鸭：跟在灰鸭身后、稍偏一侧
                    {
                        Vector3 bf = Flat(mother.rig.Forward).normalized, br = Vector3.Cross(Vector3.up, bf);
                        m = mother.transform.position - bf * (mother.P.radius + P.radius + 0.25f) + br * followOff.x * 0.4f;
                    }
                    if (mother.state == State.Parade)
                    {
                        Vector3 mf = Flat(mother.rig.Forward).normalized, mr = Vector3.Cross(Vector3.up, mf);
                        m = mother.transform.position - mf * followLocal.y + mr * followLocal.x;
                    }
                    float d = Flat(m - transform.position).magnitude;
                    GoTo(m, d > 1.2f ? P.runSpeed : P.walkSpeed * 1.4f);
                    Say(calls, kind == BirdKind.Chick ? P.callGap * 0.6f : P.callGap * 1.5f);   // 白鸭跟灰鸭时少叫些（实测 70 秒张嘴 57 次太吵）
                    if (d < P.followDist * 0.4f || t > dur) Next();
                    break;
                }

                case State.Feed:   // 撒米 / 客人手放低不动：跑过去、啄 3–5 下、挪个位置再啄
                {
                    if (FindFood()) lastFoodT = Time.time;
                    else if (Time.time - lastFoodT > 0.8f) { Next(); break; }
                    Vector3 spot = food.pos + feedOff; spot.y = groundY;
                    if (!feeding)
                    {
                        float d = Flat(spot - transform.position).magnitude;
                        if (GoTo(spot, d > 0.6f ? P.runSpeed * 0.7f : P.walkSpeed)) { feeding = true; sub0 = Time.time; pecks = 0; feedN = Random.Range(3, 6); }
                    }
                    else
                    {
                        float u = Time.time - sub0; int k = (int)(u / 0.42f);
                        PeckFx(PeckCurve(u - k * 0.42f));
                        if (k > pecks) { pecks = k; Say(happy, 3f); }
                        if (k >= feedN) { NewFeedOff(); feeding = false; bestD = float.MaxValue; lastProgT = Time.time; }
                    }
                    break;
                }

                case State.Curious:   // 小鸡：客人蹲着不动 → 走近到 0.6 米，仰头歪头看
                {
                    var g = threat;
                    if (g == null || !guestCalm) { curiousCd = Time.time + 8f; Next(); break; }
                    Vector3 gh = g.head; gh.y = groundY;
                    Vector3 o = Flat(transform.position - gh);
                    Vector3 stop = gh + (o.sqrMagnitude > 1e-6f ? o.normalized : -rig.Forward) * Mathf.Max(P.curiousStop, P.minGuestDist);
                    if (Flat(stop - transform.position).magnitude > 0.06f) GoTo(stop, P.walkSpeed);
                    LookAt(g.head, eyeSide);
                    pose.headRoll = Mathf.Sin(t * 1.3f) > 0f ? 18f : -18f;
                    Say(calls, 2f);
                    if (t > dur) { curiousCd = Time.time + 8f; Next(); }
                    break;
                }

                case State.Quack:   // 鸭子被盯着看 1.5 秒 → 抬头嘎嘎几声
                {
                    var cam = Camera.main;
                    Vector3 tp = gazer != null ? gazer.head : cam ? cam.transform.position : rig.HeadPos + rig.Forward;
                    pose.neckPitch = -20f;
                    LookAt(tp, 0f);
                    int k = (int)((t - 0.3f) / 0.45f);
                    if (t > 0.3f && k < count)
                    {
                        if (k >= said && Say(calls, 0f, true)) said = k + 1;
                        float v = Bump(t - 0.3f - k * 0.45f, 0.18f);
                        fx.neckPitch = 14f * v; fx.headPitch = -18f * v; fx.wingL = fx.wingR = 0.2f * v;
                        fx.tailYaw = Mathf.Sin(t * 30f) * 8f * v;
                    }
                    if (t > dur) { quackCd = Time.time + 8f; gazeT = 0f; Next(); }
                    break;
                }

                case State.Alert:   // 警戒：挺胸、伸脖子、单眼盯人；太近就慢慢走开
                {
                    var g = threat;
                    if (g == null || threatD > EffAlert + 0.3f || guestCalm) calmT += dt; else calmT = 0f;
                    if (calmT > 1f) { Next(); break; }
                    pose.bodyPitch = -10f; pose.bodyRise = 0.04f; pose.neckPitch = -20f; pose.tailLift = 10f;
                    if (g != null)
                    {
                        LookAt(g.head, eyeSide);
                        pose.headRoll = Mathf.Sin(t * 0.9f) > 0f ? 12f : -12f;
                        if (kind == BirdKind.Rooster) { pose.bodyRise = 0.06f; pose.tailLift = 15f; }   // 公鸡：挺胸对视，不往后退（太近了由 Flee 侧身挪一步）
                        else if (threatD < EffAlert * 0.8f)
                        {
                            Vector3 away = Flat(transform.position - g.head);
                            if (away.sqrMagnitude > 1e-6f) GoTo(Constrain(transform.position + away.normalized * 0.6f), P.walkSpeed);
                        }
                    }
                    Say(alarms, 3f);
                    break;
                }

                case State.Flee:   // 受惊：张翅扑腾着跑开；小鸡跑到妈妈背后
                {
                    var g = threat;
                    Vector3 dest = transform.position;
                    if (mother)
                    {
                        Vector3 mp = mother.transform.position;
                        Vector3 away = g != null ? Flat(mp - g.head) : -mother.rig.Forward;
                        dest = mp + (away.sqrMagnitude > 1e-6f ? away.normalized : -mother.rig.Forward) * (mother.P.radius + 0.08f);
                    }
                    else if (kind == BirdKind.Rooster) { if (!fleeSet && g != null) { fleeDest = FleePoint(g); fleeSet = true; } if (fleeSet) dest = fleeDest; }
                    else if (g != null) dest = FleePoint(g);
                    GoTo(dest, Flat(dest - transform.position).magnitude > 0.12f ? P.runSpeed : 0f);
                    pose.wingL = pose.wingR = kind == BirdKind.Chick ? 0.4f : (kind == BirdKind.Rooster ? 0.3f : 0.5f);
                    flapNow = speedNow > P.walkSpeed ? (kind == BirdKind.Rooster ? 0.5f : 0.8f) : 0.2f;
                    pose.neckPitch = 15f;
                    Say(alarms, 1.2f);
                    bool momOk = !(mother && (mother.state == State.Flee || mother.state == State.Guard));
                    if ((g == null || threatD > EffAlert + 0.3f) && momOk) calmT += dt; else calmT = 0f;
                    if (kind == BirdKind.Rooster && t > 0.6f && (Flat(dest - transform.position).magnitude < 0.1f || t > 1.5f))
                    {   // 公鸡挪完一两步就停：客人还在附近就挺胸对视（Alert），走远了就回原位
                        if (g != null && threatD < P.lookDist) Enter(State.Alert); else Enter(State.Return);
                        break;
                    }
                    if (t > 1.2f && calmT > 0.8f)
                    {
                        if (g != null && threatD < P.lookDist) Enter(State.Alert);
                        else if (mother) Enter(State.Idle);   // 小鸡靠 Follow 自己追妈妈归队，不用额外归巢
                        else Enter(State.Return);   // 母鸡 / 鸭：客人走远了，先走回原来的聚集点再恢复闲时动作
                    }
                    break;
                }

                case State.Parade:   // 母鸡领着小鸡从一头走到另一头：慢走、边走边咯咯，到点停下啄两口，最后回原位
                {
                    if (paradePts == null || paradeIdx >= paradePts.Length) { Next(); break; }
                    if (paradePause)
                    {
                        PeckFx(PeckCurve(Mathf.Repeat(Time.time - sub0, 0.6f) * 0.34f / 0.6f));
                        if (Time.time > paradePauseEnd) { paradePause = false; paradeIdx++; bestD = float.MaxValue; lastProgT = Time.time; }
                        break;
                    }
                    Saccades(0.4f);
                    Say(calls, P.callGap * 0.7f);
                    // 等等落在后面的小鸡：最远的小鸡离她超过 2.2 米就放慢
                    float lag = 0f; foreach (var c in chicks) if (c) lag = Mathf.Max(lag, Flat(c.transform.position - transform.position).magnitude);
                    float spd = P.walkSpeed * (lag > 2.2f ? 0.35f : 0.8f);
                    Vector3 wp = paradePts[paradeIdx]; wp.y = groundY;
                    if (GoTo(wp, spd))
                    {
                        if (paradeIdx < paradePts.Length - 1) { paradePause = true; sub0 = Time.time; paradePauseEnd = Time.time + Random.Range(2.0f, 3.5f); Say(calls, 0f, true); }
                        else { paradePts = null; Next(); }
                    }
                    break;
                }

                case State.Tag:   // 鸭子跟人：客人走开就摇摇摆摆追上去，停在 tagNear；跟着时隔几秒抬头张嘴嘎一声、摇尾巴
                {
                    var g = threat;
                    if (g == null || threatD > P.tagRange + 0.5f) { lostT += dt; if (lostT > 2f) Next(); Saccades(0.4f); break; }
                    lostT = 0f; tagging = true;
                    Vector3 gh = g.head; gh.y = groundY;
                    Vector3 gf = Flat(g.fwd); gf = gf.sqrMagnitude > 1e-4f ? gf.normalized : Flat(gh - transform.position).normalized;
                    Vector3 from = Flat(transform.position - gh); from = from.sqrMagnitude > 1e-4f ? from.normalized : -gf;
                    // 客人在走：跟在他身后偏一侧；站着：从自己这边走近
                    Vector3 dirStop = g.speed > 0.25f ? (-gf * 0.85f + Vector3.Cross(Vector3.up, gf) * side * 0.5f).normalized : from;
                    Vector3 stop = gh + dirStop * P.tagNear;
                    float spd = threatD > 2.5f ? P.runSpeed : (threatD > P.tagFar ? P.walkSpeed * 1.4f : P.walkSpeed);
                    if (g.speed > 0.2f) { bestD = float.MaxValue; lastProgT = Time.time; }   // 客人在走、目标一直在挪：不按"1.2 秒没靠近=被挡住"停下
                    bool there = GoTo(stop, spd);
                    if (threatD < 2.5f) LookAt(g.head, 0f); else Saccades(0.3f);
                    pose.neckPitch += -8f;
                    if (speedNow > P.walkSpeed * 1.2f) pose.wingL = pose.wingR = 0.12f;   // 小跑时翅膀微微撑开
                    fx.tailYaw += Mathf.Sin(t * 14f) * 10f;
                    if (Time.time > tagQuackT && Say(calls, 0f, true))   // 没轮到叫声名额就下一帧再试
                        tagQuackT = Time.time + P.tagQuackGap * Random.Range(0.7f, 1.4f);
                    if ((there || threatD < P.tagNear + 0.15f) && g.speed < 0.2f) { stillT += dt; if (stillT > 1.5f) Next(); }   // 跟上了、客人也站住了：在旁边做自己的事
                    else stillT = 0f;
                    break;
                }

                case State.Return:   // 受惊散开后，客人已经走远：先慢慢走回原位，到了再恢复正常闲时动作循环
                {
                    pose.neckPitch = 5f;
                    if (GoTo(home, kind == BirdKind.Rooster ? P.walkSpeed * 1.3f : P.walkSpeed) || t > 10f) Next();
                    break;
                }

                case State.Guard:   // 母鸡护崽：站到小鸡和客人之间、张翅膀咯咯叫；只挡不冲
                {
                    var g = threat;
                    if (g == null || !ChickThreat(g)) calmT += dt; else calmT = 0f;
                    if (calmT > 1.5f) { Next(); break; }
                    if (g != null)
                    {
                        if (threatD < P.fleeDist * 0.6f) { Enter(State.Flee); break; }
                        Vector3 c = ChickCenter(), gh = g.head; gh.y = groundY;
                        Vector3 dir = Flat(gh - c); float L = dir.magnitude;
                        dir = L > 1e-3f ? dir / L : rig.Forward;
                        Vector3 dest = c + dir * Mathf.Min(0.35f, L * 0.5f);
                        float keep = P.minGuestDist + 0.3f;
                        if (Flat(dest - gh).magnitude < keep) dest = gh - dir * keep;
                        if (Flat(dest - transform.position).magnitude > 0.08f) GoTo(dest, P.walkSpeed * 1.6f);
                        else Face(gh);
                        LookAt(g.head, 0f);
                    }
                    pose.wingL = pose.wingR = 0.75f; pose.bodyRise = 0.05f; pose.bodyPitch = -6f; pose.neckPitch += -10f; pose.tailLift = 15f;
                    Say(alarms, 0.9f);
                    break;
                }

                case State.Crow:   // 公鸡打鸣：先扑两下翅 → 挺胸、伸脖、仰头叫 → 收
                {
                    float a = Ramp(t, dur, 0.4f);
                    if (t < 0.7f) { pose.wingL = pose.wingR = 0.8f; flapNow = 1f; pose.bodyRise = 0.04f; pose.bodyPitch = -12f; }
                    else
                    {
                        pose.bodyRise = 0.07f * a; pose.bodyPitch = -22f * a; pose.neckPitch = -35f * a; pose.headPitch = -25f * a; pose.tailLift = 12f * a;
                        if (said == 0)
                        {
                            said = 1; crowCd = Time.time + prof.crowGap;
                            if (voice && crows != null && crows.Length > 0)   // 打鸣不排声音名额（一场最多一两声）
                            {
                                var c = crows[Random.Range(0, crows.Length)];
                                if (c) { voice.pitch = Random.Range(0.97f, 1.03f); voice.PlayOneShot(c); nextVoice = Time.time + c.length + 1f; }
                            }
                        }
                    }
                    if (t > dur) Next();
                    break;
                }

                case State.WingFlap:   // 公鸡原地扑翅：挺身、两翅张开扑几下
                {
                    float a = Ramp(t, dur, 0.25f);
                    pose.bodyRise = 0.05f * a; pose.bodyPitch = -18f * a; pose.neckPitch = -10f * a; pose.tailLift = 8f * a;
                    pose.wingL = pose.wingR = a; flapNow = a > 0.6f ? 1f : 0f;
                    if (t > dur) Next();
                    break;
                }

                case State.Script:
                {
                    bool hasLook = scriptLookT || scriptHasLook;
                    Vector3 look = scriptLookT ? scriptLookT.position : scriptLook;
                    float st = Time.time - scriptT0;
                    switch (scriptMode)
                    {
                        case ScriptMode.Walk:
                            Saccades(0.3f);
                            if (GoTo(scriptGoal, scriptSpeed)) { if (autonomous) Next(); else scriptMode = ScriptMode.Hold; }
                            break;
                        case ScriptMode.Standoff:
                            if (hasLook)
                            {
                                Vector3 lp = look; lp.y = groundY;
                                if (Mathf.Abs(Vector3.SignedAngle(Flat(rig.Forward), Flat(lp - transform.position), Vector3.up)) > 10f) Face(lp);
                                LookAt(look, 0f);
                            }
                            pose.wingL = pose.wingR = 0.6f; pose.bodyRise = 0.05f; pose.bodyPitch += 4f; pose.neckPitch += 12f; pose.headPitch += -14f; pose.tailLift = 15f;
                            fx.bodyPitch += 4f * Mathf.Sin(st * 7f);
                            flapNow = Mathf.Repeat(st, 1.6f) < 0.5f ? 1f : 0f;
                            Say(alarms, 1.5f);
                            if (st > scriptSecs) { if (autonomous) Next(); else scriptMode = ScriptMode.Hold; }
                            break;
                        default:   // Face / Hold
                            if (hasLook)
                            {
                                Vector3 lp = look; lp.y = groundY;
                                if (Mathf.Abs(Vector3.SignedAngle(Flat(rig.Forward), Flat(lp - transform.position), Vector3.up)) > 25f) Face(lp);
                                LookAt(look, eyeSide);
                            }
                            else Saccades(0.6f);
                            if (autonomous && (scriptMode == ScriptMode.Hold || st > scriptSecs)) Next();
                            break;
                    }
                    break;
                }

                default: Next(); break;
            }
        }

        // ———————————————————— 小工具 ————————————————————
        void Saccades(float amount)   // 鸟看东西是"一跳一跳"的：定住 → 快速转头 → 定住；常用单眼侧看
        {
            if (Time.time > nextSacc)
            {
                nextSacc = Time.time + Random.Range(0.35f, 1.4f);
                lookGuest = threat != null && threatD < prof.lookDist && Random.value < 0.55f;
                eyeSide = (Random.value < 0.5f ? -1f : 1f) * Random.Range(15f, 35f);
                saccYaw = Random.Range(-70f, 70f) * amount; saccPitch = Random.Range(-15f, 20f) * amount;
                saccRoll = Random.value < 0.25f ? Random.Range(-20f, 20f) : 0f;
            }
            if (lookGuest && threat != null) { LookAt(threat.head, eyeSide); pose.headRoll = saccRoll; }
            else
            {
                pose.neckYaw = saccYaw * 0.4f; pose.headYaw = saccYaw * 0.6f;
                pose.neckPitch += saccPitch * 0.4f; pose.headPitch += saccPitch * 0.6f; pose.headRoll = saccRoll;
            }
        }

        float LookAt(Vector3 p, float eye)
        {
            Vector3 d = p - rig.HeadPos, f = Flat(rig.Forward).normalized, u = Vector3.up, r = Vector3.Cross(u, f);
            float x = Vector3.Dot(d, r), y = Vector3.Dot(d, u), z = Vector3.Dot(d, f);
            float yaw = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(y, new Vector2(x, z).magnitude) * Mathf.Rad2Deg;
            float ya = Mathf.Clamp(yaw + eye, -110f, 110f), pa = Mathf.Clamp(pitch, -50f, 50f);
            pose.neckYaw = ya * 0.45f; pose.headYaw = ya * 0.55f;
            pose.neckPitch += pa * 0.35f; pose.headPitch += pa * 0.65f;
            if (Mathf.Abs(yaw) > 95f && wantDir.sqrMagnitude < 1e-6f) Face(p);   // 在背后就转身
            return yaw;
        }

        void PeckFx(float v)
        {
            fx.bodyPitch += prof.peckBody * v; fx.neckPitch += prof.peckNeck * v; fx.headPitch += prof.peckHead * v;
        }

        static float PeckCurve(float u)   // 下 0.12 秒 / 停 0.05 / 起 0.15
        {
            if (u < 0f) return 0f;
            if (u < 0.12f) return Smooth(u / 0.12f);
            if (u < 0.17f) return 1f;
            if (u < 0.32f) return 1f - Smooth((u - 0.17f) / 0.15f);
            return 0f;
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float Ramp(float t, float dur, float edge) => Mathf.Clamp01(Mathf.Min(t, dur - t) / edge);
        static float Bump(float u, float w) => u < 0f || u > w ? 0f : Mathf.Sin(u / w * Mathf.PI);
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void NewFeedOff()
        {
            var c = Random.insideUnitCircle * Mathf.Max(0.02f, food.radius);
            feedOff = new Vector3(c.x, 0f, c.y);
        }

        Vector3 ChickCenter()
        {
            Vector3 s = Vector3.zero; int n = 0;
            foreach (var c in chicks) if (c) { s += c.transform.position; n++; }
            return n > 0 ? s / n : transform.position;
        }

        Vector3 FleePoint(BirdGuests.Guest g)
        {
            Vector3 away = Flat(transform.position - g.head);
            away = away.sqrMagnitude > 1e-6f ? away.normalized : -Flat(rig.Forward).normalized;
            float[] angs = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };
            if (sidestep) angs = new[] { 75f * side, -75f * side, 0f, 35f, -35f, 110f, -110f };   // 公鸡一半时候侧身让开
            float step = prof.fleeStep;
            Vector3 best = transform.position; float far = -1f;
            foreach (var a in angs)
            {
                Vector3 c = Constrain(transform.position + Quaternion.AngleAxis(a, Vector3.up) * away * step);
                float d = BirdGuests.Flat(c, g.head);
                if (d > threatD + Mathf.Min(0.4f, step * 0.6f)) return c;     // 被墙挡住就换个方向（贴墙绕开）
                if (d > far) { far = d; best = c; }
            }
            return best;
        }

        Vector3 RandomGoal()
        {
            Vector3 c = mother ? mother.transform.position : transform.position;
            float rmin = kind == BirdKind.Chick ? 0.25f : 0.4f, rmax = kind == BirdKind.Chick ? ChickSpread * 4f : 1.5f;
            if (tagging && threat != null && threatD < prof.tagRange) { rmin = 0.15f; rmax = 0.5f; }   // 跟着客人时：就在客人旁边转悠，不拴回原位
            else if (leashHome && !(mother))   // 拴在原位附近：中心往出生点收，步子不超过 homeRadius
            {
                Vector3 o = Flat(c - home); float m = homeRadius * 0.5f;
                if (o.magnitude > m) c = home + o.normalized * m;
                rmax = Mathf.Min(rmax, homeRadius); rmin = Mathf.Min(rmin, rmax * 0.5f);
            }
            Vector3 last = c;
            for (int i = 0; i < 8; i++)
            {
                var r = Random.insideUnitCircle.normalized * Random.Range(rmin, rmax);
                Vector3 p = c + new Vector3(r.x, 0f, r.y);
                last = Constrain(p);
                if (BirdGuests.Flat(last, p) < 0.05f) return last;
            }
            return last;
        }

        bool GoTo(Vector3 p, float spd)
        {
            Vector3 d = Flat(p - transform.position); float L = d.magnitude;
            if (L < Mathf.Max(0.03f, prof.radius * 0.4f) || spd <= 0f) return true;
            if (L < bestD - 0.02f) { bestD = L; lastProgT = Time.time; }
            if (Time.time - lastProgT > 1.2f) return true;   // 被挡住（客人 / 墙）就当到了
            wantDir = d / L; wantSpeed = Mathf.Min(spd, L * 3f + 0.05f);
            return false;
        }

        void Face(Vector3 p)
        {
            Vector3 d = Flat(p - transform.position);
            if (d.sqrMagnitude > 1e-6f) { wantDir = d.normalized; wantSpeed = 0f; }
        }

        bool Say(AudioClip[] clips, float gap, bool force = false)
        {
            if (!voice || clips == null || clips.Length == 0) return false;
            if (!force && Time.time < nextVoice) return false;
            if (!BirdDirector.VoiceToken()) return false;   // 全场每秒叫声有上限（24 只小鸡叽叽时常满），没轮到返回 false
            voice.pitch = prof.voicePitch * Random.Range(0.92f, 1.08f);
            var clip = clips[Random.Range(0, clips.Length)];
            if (!clip) return false;
            voice.PlayOneShot(clip);
            if (prof.jawDeg > 0f) { mouthClip = clip; mouthT0 = Time.time; mouthPitch = voice.pitch; }   // 张嘴跟着这一声走
            nextVoice = Time.time + Mathf.Max(0.3f, gap) * Random.Range(0.8f, 1.2f);
            return true;
        }

        // 叫声包络（每 10 ms 一个 0..1）：嘴随声音响度开合；读不到波形就按长度"嘎、嘎"两下
        static float[] Envelope(AudioClip c)
        {
            if (envs.TryGetValue(c, out var e)) return e;
            e = null;
            try
            {
                if (c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData();
                int ch = Mathf.Max(1, c.channels); var buf = new float[c.samples * ch];
                if (c.samples > 0 && c.GetData(buf, 0))
                {
                    int hop = Mathf.Max(1, c.frequency / 100), frames = c.samples / hop + 1;
                    e = new float[frames]; float mx = 1e-6f;
                    for (int f = 0; f < frames; f++)
                    {
                        double s = 0; int cnt = 0, end = Mathf.Min(c.samples, (f + 1) * hop);
                        for (int i = f * hop; i < end; i++) for (int k = 0; k < ch; k++) { float x = buf[i * ch + k]; s += x * x; cnt++; }
                        e[f] = cnt > 0 ? Mathf.Sqrt((float)(s / cnt)) : 0f; mx = Mathf.Max(mx, e[f]);
                    }
                    for (int f = 0; f < frames; f++) e[f] = Mathf.Clamp01((e[f] / mx - 0.12f) / 0.5f);
                }
            }
            catch (System.Exception) { e = null; }
            if (e == null)
            {
                int frames = Mathf.Max(1, Mathf.CeilToInt(c.length * 100f)); e = new float[frames];
                for (int f = 0; f < frames; f++) { float u = Mathf.Repeat(f / 100f, 0.22f) / 0.22f; e[f] = u < 0.6f ? Mathf.Sin(u / 0.6f * Mathf.PI) : 0f; }
            }
            envs[c] = e; return e;
        }

        float MouthNow()
        {
            if (!mouthClip) return 0f;
            var e = Envelope(mouthClip);
            int i = (int)((Time.time - mouthT0) * mouthPitch * 100f);
            if (i >= e.Length) { mouthClip = null; return 0f; }
            return e[Mathf.Max(0, i)];
        }

        // ———————————————————— 移动与约束 ————————————————————
        void Move(float dt)
        {
            Vector3 up = Vector3.up;
            float target = 0f;
            if (backSpeed < 0f) target = backSpeed;
            else if (wantDir.sqrMagnitude > 1e-6f)
            {
                float ang = Vector3.SignedAngle(Flat(rig.Forward), wantDir, up);
                float turn = Mathf.Clamp(ang, -prof.turnSpeed * dt, prof.turnSpeed * dt);
                transform.Rotate(up, turn, Space.World);
                target = wantSpeed * Mathf.Clamp01(1f - (Mathf.Abs(ang) - 30f) / 90f);   // 角度大先原地转身
            }
            speedNow = Mathf.MoveTowards(speedNow, target, prof.accel * dt);
            Vector3 p0 = transform.position;
            Vector3 np = Constrain(p0 + Flat(rig.Forward).normalized * speedNow * dt);
            np.y = groundY;
            transform.position = np;
            if (Mathf.Abs(speedNow) > 0.01f)   // 被挡住时腿也别空跑
                speedNow = Mathf.Sign(speedNow) * Mathf.Min(Mathf.Abs(speedNow), Flat(np - p0).magnitude / dt + 0.02f);
        }

        Vector3 Constrain(Vector3 p)
        {
            if (area) p = ClampBox(area, p);
            else { Vector3 o = Flat(p - home); if (o.magnitude > homeRadius) p = home + o.normalized * homeRadius; }
            if (noGo != null) foreach (var b in noGo) if (b) p = PushOutBox(b, p, prof.radius);
            foreach (var b in all)   // 鸟和鸟互相让开
            {
                if (!b || b == this || b.prof == null) continue;
                Vector3 o = Flat(p - b.transform.position); float r = prof.radius + b.prof.radius, L = o.magnitude;
                if (L < r && L > 1e-4f) p += o / L * (r - L) * 0.5f;
            }
            foreach (var g in BirdGuests.All)   // 最后做客人：永远不靠近、不碰
            {
                p = Keep(p, g.head, prof.minGuestDist);
                if (g.handLOk && g.handL.y - groundY < 0.6f) p = Keep(p, g.handL, prof.handClear);
                if (g.handROk && g.handR.y - groundY < 0.6f) p = Keep(p, g.handR, prof.handClear);
            }
            // 墙 / 门槛 / 家具比"让开客人"更硬：再夹一次；而且不许一步跨过禁入区（被客人挤到墙根就停在墙根）
            Vector3 from = transform.position;
            if (area) p = ClampBox(area, p);
            if (noGo != null)
                foreach (var b in noGo)
                {
                    if (!b) continue;
                    p = PushOutBox(b, p, prof.radius);
                    if (Crosses(b, from, p, prof.radius)) p = from;
                }
            p.y = groundY;
            return p;
        }

        // from 在禁入区（含 margin）外、from→p 这段却穿过了它 → true（在局部坐标里做 XZ 平面的 slab 测试）
        static bool Crosses(BoxCollider b, Vector3 from, Vector3 p, float margin)
        {
            var t = b.transform;
            Vector3 s = t.lossyScale, h = b.size * 0.5f;
            h.x += margin / Mathf.Max(1e-4f, Mathf.Abs(s.x)); h.z += margin / Mathf.Max(1e-4f, Mathf.Abs(s.z));
            Vector3 a = t.InverseTransformPoint(from) - b.center, c = t.InverseTransformPoint(p) - b.center;
            const float eps = 1e-4f;
            if (Mathf.Abs(a.x) < h.x - eps && Mathf.Abs(a.z) < h.z - eps) return false;   // 本来就在里面：交给 PushOutBox 推出去
            float t0 = 0f, t1 = 1f;
            for (int k = 0; k < 2; k++)
            {
                float a0 = k == 0 ? a.x : a.z, d = (k == 0 ? c.x : c.z) - a0, hh = (k == 0 ? h.x : h.z) - eps;
                if (Mathf.Abs(d) < 1e-6f) { if (Mathf.Abs(a0) >= hh) return false; continue; }
                float u0 = (-hh - a0) / d, u1 = (hh - a0) / d;
                if (u0 > u1) { float tmp = u0; u0 = u1; u1 = tmp; }
                t0 = Mathf.Max(t0, u0); t1 = Mathf.Min(t1, u1);
                if (t0 > t1) return false;
            }
            return true;
        }

        Vector3 Keep(Vector3 p, Vector3 c, float r)
        {
            Vector3 o = Flat(p - c); float L = o.magnitude;
            if (L >= r) return p;
            Vector3 dir = L > 1e-4f ? o / L : -Flat(rig.Forward).normalized;
            return new Vector3(c.x, p.y, c.z) + dir * r;
        }

        static Vector3 ClampBox(BoxCollider b, Vector3 p)
        {
            var t = b.transform;
            Vector3 l = t.InverseTransformPoint(p) - b.center, h = b.size * 0.5f;
            l.x = Mathf.Clamp(l.x, -h.x, h.x); l.z = Mathf.Clamp(l.z, -h.z, h.z);
            Vector3 w = t.TransformPoint(l + b.center); w.y = p.y;
            return w;
        }

        static Vector3 PushOutBox(BoxCollider b, Vector3 p, float margin)
        {
            var t = b.transform;
            Vector3 l = t.InverseTransformPoint(p) - b.center, h = b.size * 0.5f;
            Vector3 s = t.lossyScale;
            float mx = margin / Mathf.Max(1e-4f, Mathf.Abs(s.x)), mz = margin / Mathf.Max(1e-4f, Mathf.Abs(s.z));
            float ex = h.x + mx - Mathf.Abs(l.x), ez = h.z + mz - Mathf.Abs(l.z);
            if (ex <= 0f || ez <= 0f) return p;
            if (ex < ez) l.x = (l.x < 0f ? -1f : 1f) * (h.x + mx); else l.z = (l.z < 0f ? -1f : 1f) * (h.z + mz);
            Vector3 w = t.TransformPoint(l + b.center); w.y = p.y;
            return w;
        }

        void OnDrawGizmosSelected()
        {
            var P = Application.isPlaying && prof != null ? prof : (usePreset ? BirdProfile.Preset(kind) : profile);
            Vector3 c = transform.position;
            Gizmos.color = Color.red; Circle(c, P.minGuestDist);
            Gizmos.color = new Color(1f, 0.5f, 0f); Circle(c, P.fleeDist);
            Gizmos.color = Color.yellow; Circle(c, P.alertDist);
            Gizmos.color = Color.gray; Circle(c, P.lookDist);
            if (Application.isPlaying) { Gizmos.color = Color.cyan; Gizmos.DrawLine(c, goal); }
        }

        static void Circle(Vector3 c, float r)
        {
            Vector3 a = c + new Vector3(r, 0f, 0f);
            for (int i = 1; i <= 32; i++)
            {
                float an = i / 32f * Mathf.PI * 2f;
                Vector3 b = c + new Vector3(Mathf.Cos(an) * r, 0f, Mathf.Sin(an) * r);
                Gizmos.DrawLine(a, b); a = b;
            }
        }
    }
}
