// 导览带路动物：公鸡 / 白鹭（走 BirdBrain 的剧情脚本接口，不改鸟的代码）/ 狗（Quaternius 柴犬，Legacy 动画）。
// 沿编辑器预先算好的路点走；客人掉队就停下回头等；狗不扑人、不从客人脚边过（离客人 < keep 就停步）。
using System.Collections;
using Dsc.Birds;
using UnityEngine;

namespace Dsc.Tour
{
    public class TourGuide : MonoBehaviour
    {
        public enum Kind { Rooster, Egret, Dog }
        public Kind kind;
        [Tooltip("实地（客人真走）带路速度 m/s")] public float walkSpeed = 0.6f;
        [Tooltip("头显瞬移模式带路速度 m/s")] public float vrSpeed = 1.0f;
        [Tooltip("离客人小于这个距离就停步（狗用；鸟由 BirdBrain 自己守 minGuestDist）")] public float keep = 1.2f;
        [Tooltip("模型离地偏移（狗）")] public float yOffset = 0f;

        BirdBrain brain; Animation anim;
        Vector3[] path; float[] cum; float total, s, lastProgS, lastProgT;
        Vector3 lastIssued; float lastY = -99f;
        Transform guest; float waitDist, speed;
        bool leading, waiting;
        public bool Leading => leading;
        public float S => s;
        public float Total => total;
        public Vector3 PathAt(float d) => At(d);
        [System.NonSerialized] public float gate = -1f;
        [System.NonSerialized] public Transform gateLook;   // 在门前等时朝谁看（头显模式下没有 guest）   // 封闭门：走到 gate 前 0.6 m 停下回头等，由总控过门后放行
        [System.NonSerialized] public float[] skipFrom, skipTo;   // 路上不通的一段（隔墙），走到就直接跳到另一头
        public bool AtGate => leading && gate >= 0f && s >= gate - 0.75f;

        // 接管 / 还原：场景里现成的公鸡也能拿来带路（导览开始时 Take，退出或进实地模式时 Release 原样还回去）
        BoxCollider oArea; BoxCollider[] oNoGo; bool oLeash, oAuto, oActive, taken; float oRadius; Vector3 oHome; Quaternion oRot;
        public bool Taken => taken;

        public void Take()
        {
            if (taken) return;
            taken = true;
            brain = GetComponent<BirdBrain>();
            anim = GetComponentInChildren<Animation>();
            oActive = gameObject.activeSelf;
            if (brain)
            {
                oArea = brain.area; oNoGo = brain.noGo; oLeash = brain.leashHome; oRadius = brain.homeRadius; oHome = brain.Home; oAuto = brain.Autonomous; oRot = transform.rotation;
                brain.area = null; brain.noGo = null; brain.leashHome = false; brain.homeRadius = 80f;
            }
        }

        public void Release()
        {
            if (!taken) return;
            taken = false; leading = false;
            gameObject.SetActive(oActive);
            if (brain)
            {
                brain.area = oArea; brain.noGo = oNoGo; brain.leashHome = oLeash; brain.homeRadius = oRadius;
                if (oActive) { transform.rotation = oRot; brain.Rehome(oHome, true); brain.SetAutonomous(oAuto); }
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // ———————— 摆放 / 待命 ————————
        public void Place(Vector3 p, float yaw)
        {
            Take();
            gameObject.SetActive(true);
            leading = false;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (brain) { brain.SetAutonomous(false); brain.Rehome(p, true); lastY = p.y; }
            else { transform.position = p + Vector3.up * yOffset; Play("Idle"); }
        }

        public void Hide() { Take(); leading = false; gameObject.SetActive(false); }

        // ———————— 带路 ————————
        public void Lead(Vector3[] pts, float spd, Transform guestHead, float wait)
        {
            if (pts == null || pts.Length < 2) { leading = false; return; }
            Take();
            gameObject.SetActive(true);
            path = pts; cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Flat(pts[i] - pts[i - 1]).magnitude;
            total = cum[cum.Length - 1];
            guest = guestHead; waitDist = wait; speed = spd;
            s = Project(transform.position, 0f, total);
            lastProgS = s; lastProgT = Time.time; lastIssued = Vector3.one * 9999f;
            leading = true; waiting = false;
            if (brain) brain.SetAutonomous(false);
        }

        // 过门：直接挪到路上 d 处接着走
        public void JumpTo(float d)
        {
            if (path == null) return;
            s = Mathf.Clamp(d, 0f, total); var p = At(s);
            if (brain) { brain.Rehome(p, true); lastY = p.y; lastIssued = Vector3.one * 9999f; }
            else transform.position = p + Vector3.up * yOffset;
            var ah = At(Mathf.Min(total, s + 0.5f)) - p; ah.y = 0; if (ah.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(ah);
            lastProgS = s; lastProgT = Time.time; waiting = false;
        }

        public void StopLead() { if (!taken) return; leading = false; if (brain) brain.SetAutonomous(false); else Play("Idle"); }

        Vector3 At(float d)
        {
            if (path == null || path.Length == 0) return transform.position;
            if (d <= 0f) return path[0];
            for (int i = 1; i < path.Length; i++)
                if (d <= cum[i]) { float t = (d - cum[i - 1]) / Mathf.Max(1e-4f, cum[i] - cum[i - 1]); return Vector3.Lerp(path[i - 1], path[i], t); }
            return path[path.Length - 1];
        }

        float Project(Vector3 p, float from, float to)
        {
            float best = from, bd = float.MaxValue;
            for (float d = from; d <= to + 1e-3f; d += 0.1f) { float e = Flat(At(d) - p).sqrMagnitude; if (e < bd) { bd = e; best = d; } }
            return best;
        }

        void Update()
        {
            if (!leading || path == null) return;
            float dt = Time.deltaTime;
            if (skipFrom != null && skipTo != null)
                for (int i = 0; i < Mathf.Min(skipFrom.Length, skipTo.Length); i++)
                    if (s >= skipFrom[i] - 0.4f && s < skipTo[i]) { JumpTo(skipTo[i] + 0.3f); Debug.Log("DSC_TOUR guide skip " + name + " " + skipFrom[i].ToString("0.0") + "~" + skipTo[i].ToString("0.0")); break; }
            bool wait = false;
            if (guest)
            {
                float gd = Flat(guest.position - transform.position).magnitude;
                // 客人在身后掉队太远 → 停下等；客人凑太近（狗） → 停步不动
                if (waitDist > 0f && gd > waitDist) wait = true;
                if (!brain && gd < keep) wait = true;
            }
            if (gate >= 0f && s >= gate - 0.6f) wait = true;
            if (brain)
            {
                s = Mathf.Max(s, Project(transform.position, s, Mathf.Min(total, s + 2f)));
                if (s >= total - 0.12f) { Finish(); return; }
                var here = At(s);
                if (Mathf.Abs(here.y - lastY) > 0.02f) { brain.Rehome(new Vector3(transform.position.x, here.y, transform.position.z), false); lastY = here.y; }
                if (wait)
                {
                    if (!waiting) { var lk = guest ? guest : gateLook; if (lk) brain.ScriptFace(lk, 999f); else brain.ScriptWalkTo(transform.position, speed); lastIssued = Vector3.one * 9999f; waiting = true; }
                    lastProgT = Time.time;
                    return;
                }
                waiting = false;
                var tgt = At(Mathf.Min(total, s + 1.2f));
                if (Flat(tgt - lastIssued).sqrMagnitude > 0.16f || !brain.ScriptBusy) { brain.ScriptWalkTo(tgt, speed); lastIssued = tgt; }
                if (s > lastProgS + 0.1f) { lastProgS = s; lastProgT = Time.time; }
                else if (Time.time - lastProgT > 4f)   // 卡住（墙角 / 被客人挡死）：沿路往前挪 1 m
                {
                    s = Mathf.Min(total, s + 1f); var p = At(s); brain.Rehome(p, true); lastY = p.y; lastProgS = s; lastProgT = Time.time;
                    Debug.Log("DSC_TOUR guide stuck " + name + " s=" + s.ToString("0.0") + "/" + total.ToString("0.0"));
                }
            }
            else
            {
                if (wait)
                {
                    Play("Idle");
                    if (guest) TurnTo(guest.position, dt * 0.5f);
                    return;
                }
                s = Mathf.Min(total, s + speed * dt);
                var p = At(s); var ahead = At(Mathf.Min(total, s + 0.4f));
                transform.position = p + Vector3.up * yOffset;
                TurnTo(ahead, dt);
                Play(speed > 1.6f ? "Gallop" : "Walk");
                if (s >= total - 0.01f) Finish();
            }
        }

        void Finish()
        {
            leading = false;
            if (brain) brain.SetAutonomous(false); else Play("Idle");
        }

        void TurnTo(Vector3 p, float dt)
        {
            var d = Flat(p - transform.position);
            if (d.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 240f * dt);
        }

        public void Teleport(Vector3 p, float yaw)
        {
            Take();
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (brain) { brain.Rehome(p, true); lastY = p.y; } else transform.position = p + Vector3.up * yOffset;
        }

        // ———————— 到站动作 ————————
        // crow：公鸡打鸣 / 白鹭扑两下翅仰头；perform：白鹭低头啄（像在水边觅食）；look：看客人；circle：狗绕 center 一圈再抬头看客人；sit：狗低头趴着
        public IEnumerator Act(string act, Vector3 center, Transform guestHead)
        {
            if (string.IsNullOrEmpty(act)) act = "look";
            if (brain)
            {
                brain.ScriptFace(guestHead, 999f);
                yield return new WaitForSeconds(0.8f);
                if (act == "crow") { float d = brain.Crow(); yield return new WaitForSeconds(d); brain.ScriptFace(guestHead, 999f); }
                else if (act == "perform") { float d = brain.Perform(); yield return new WaitForSeconds(d); brain.ScriptFace(guestHead, 999f); }
                yield break;
            }
            if (act == "circle")
            {
                float r = Mathf.Max(0.7f, Flat(transform.position - center).magnitude);
                float a0 = Mathf.Atan2(transform.position.x - center.x, transform.position.z - center.z);
                float y = center.y + yOffset, stall = 0f;
                for (float a = 0f; a < Mathf.PI * 2f; a += Time.deltaTime * 0.9f / r)
                {
                    var p = center + new Vector3(Mathf.Sin(a0 + a), 0f, Mathf.Cos(a0 + a)) * r; p.y = y;
                    if (guestHead && Flat(guestHead.position - p).magnitude < keep)
                    {
                        stall += Time.deltaTime; if (stall > 1.5f) break;   // 客人挡在圈上：等一会儿就不绕了
                        Play("Idle"); yield return null; a -= Time.deltaTime * 0.9f / r; continue;
                    }
                    TurnTo(p, 1f); transform.position = p; Play("Walk");
                    yield return null;
                }
            }
            Play(act == "sit" ? "Idle_2_HeadLow" : "Idle");
            float t0 = Time.time;
            while (guestHead && Time.time - t0 < 1.2f) { TurnTo(guestHead.position, Time.deltaTime); yield return null; }
        }

        void Play(string clip)
        {
            if (!anim) return;
            AnimationState pick = null;
            foreach (AnimationState st in anim) { if (st.name == clip || st.name.EndsWith("|" + clip)) { pick = st; break; } }
            if (pick == null) return;
            if (anim.IsPlaying(pick.name)) return;
            pick.wrapMode = WrapMode.Loop;
            anim.CrossFade(pick.name, 0.25f);
        }
    }
}
