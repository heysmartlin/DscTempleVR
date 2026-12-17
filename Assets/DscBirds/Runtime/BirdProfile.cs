// 禽类参数：小鸡 / 母鸡 / 鸭 / 公鸡。数值是按真鸡真鸭的体型、步频估的起点，进头显后按观感微调。
// 距离一律是水平距离（米），从客人头部正下方算。
using UnityEngine;

namespace Dsc.Birds
{
    public enum BirdKind { Chick, Hen, Duck, Rooster, Egret }   // Egret 只往后加（导览 12-11 带路白鹭）

    [System.Serializable]
    public class BirdProfile
    {
        [Header("体型")]
        [Tooltip("站立头顶高度 m（autoScale 按它缩放模型）")] public float height = 0.42f;
        [Tooltip("占地半径 m（鸟与鸟互相让开）")] public float radius = 0.13f;

        [Header("走 / 跑")]
        public float walkSpeed = 0.35f, runSpeed = 1.5f, accel = 3f, turnSpeed = 300f;
        [Tooltip("走路每秒整步周期数")] public float stepHz = 2.5f;
        [Tooltip("大腿前后摆角 / 抬脚折角（度）")] public float strideDeg = 28f, liftDeg = 40f;
        [Tooltip("走路身体起伏（占身高比例）")] public float bobFrac = 0.02f;
        [Tooltip("跑起来身体前倾 / 左右摇摆 / 尾巴摆（度）")] public float runLean = 12f, waddleDeg = 2f, tailWagDeg = 0f;
        [Tooltip("鸡走路点头（头先定住再往前一顶）")] public bool headBob = true;
        public float thrustDeg = 10f;

        [Header("翅膀")]
        public float flapHz = 9f, flapDeg = 40f;
        [Tooltip("部分模型静止骨架翅膀没收拢，这里给一个额外的常驻折叠修正角度（度，张开时渐隐）。默认 0 = 不改")] public float wingRestFixDeg = 0f;
        [Tooltip("常驻收翅：再把翅膀往后贴到身体两侧（度，绕竖轴，张开时渐隐）。默认 0 = 不改")] public float wingRestBackDeg = 0f;
        [Tooltip("常驻收翅：翅尖段再往后折（度，绕竖轴）。默认 0 = 不改")] public float wingRestTipDeg = 0f;
        [Tooltip("收翅按目标方向（翅根→翅尖转到身体后下方，左右各自算，模型不对称也收得齐）；开了就不用上面的下压/后收角度")] public bool wingFoldToDir = false;
        [Tooltip("目标方向：往后、再往下压多少度 / 翅膀面绕自身转多少度")] public float wingFoldDrop = 25f, wingFoldTwist = 0f;
        [Tooltip("右翅单独的下压 / 后收角度（模型左右不对称时用；-999 = 跟左翅一样）")] public float wingRestFixDegR = -999f, wingRestBackDegR = -999f;
        [Tooltip("翅膀始终收着、不张开扑腾（模型张翅时翅根带不动的用）")] public bool wingNoOpen = false;
        [Tooltip("12-14 模型静止就是合拢翅膀（翅膀片单独复制、铰在上沿）：张开 = 绕身体前后轴从贴身往外上掀，不用上面的收翅角度")] public bool wingFoldedRest = false;
        [Tooltip("合拢静止模式：张满时翅膀高出水平多少度")] public float wingOpenElevDeg = 15f;

        [Header("嘴（12-15 鸭：模型带下喙骨 jaw，叫的时候按声音响度张嘴）")]
        [Tooltip("叫声最响时下喙张开多少度（0 = 不张嘴 / 模型没有 jaw 骨）")] public float jawDeg = 0f;

        [Header("跟人（12-15 鸭）")]
        [Tooltip("喜欢跟着客人走")] public bool tagAlong = false;
        [Tooltip("客人在这个距离内就跟过去（米）")] public float tagRange = 6f;
        [Tooltip("跟到离客人多远停下 / 客人走开多远才再追（米）")] public float tagNear = 0.8f, tagFar = 1.5f;
        [Tooltip("跟着走的时候大约隔多少秒嘎一声")] public float tagQuackGap = 5f;

        [Header("啄食（度）")]
        public float peckNeck = 50f, peckHead = 30f, peckBody = 22f;

        [Header("和客人的距离（m）")]
        [Tooltip("硬约束：永远不比这更近（不碰客人）")] public float minGuestDist = 0.5f;
        [Tooltip("离客人手的最小距离")] public float handClear = 0.2f;
        public float fleeDist = 0.9f, alertDist = 1.6f, lookDist = 3f;
        [Tooltip("受惊一次跑多远（m）。公鸡只挪一两步")] public float fleeStep = 1.2f;
        [Tooltip("母鸡：客人离小鸡这么近就护崽")] public float guardDist = 1.3f;
        [Tooltip("客人走动 / 挥手超过这个速度（m/s）算吓人")] public float fastGuest = 0.6f, fastHand = 1.2f;
        [Tooltip("客人慢慢待着多少秒后鸡鸭就习惯了（警戒圈缩小）")] public float habituateSec = 6f;

        [Header("引诱 / 好奇")]
        [Tooltip("多远能看见撒的米 / 低放的手")] public float lureDist = 4f;
        [Tooltip("手离地低于这个高度且停住 = 在喂")] public float lureHandHeight = 0.35f;
        [Tooltip("头离地低于这个高度 = 蹲下")] public float crouchHeight = 1.1f;
        public bool curious = false;
        public float curiousDist = 2.5f, curiousStop = 0.6f;

        [Header("小鸡跟母鸡")]
        public float followDist = 0.9f;

        [Header("闲时动作权重")]
        public float wIdle = 3, wWander = 3, wPeck = 4, wScratch = 0, wDabble = 0, wPreen = 1, wShake = 0.5f, wStretch = 0.5f;
        [Tooltip("公鸡：原地扑翅 / 仰头打鸣的权重（其他鸟 0）")] public float wFlap = 0f, wCrow = 0f;
        [Tooltip("两次打鸣至少隔多少秒")] public float crowGap = 40f;

        [Header("声音")]
        public float voicePitch = 1f, callGap = 4f;

        public BirdProfile Clone() => (BirdProfile)MemberwiseClone();

        public static BirdProfile Preset(BirdKind k)
        {
            var p = new BirdProfile();
            switch (k)
            {
                case BirdKind.Chick:
                    p.height = 0.12f; p.radius = 0.05f;
                    p.walkSpeed = 0.25f; p.runSpeed = 0.8f; p.accel = 5f; p.turnSpeed = 450f;
                    p.stepHz = 5f; p.strideDeg = 25f; p.liftDeg = 35f; p.bobFrac = 0.025f;
                    p.runLean = 10f; p.waddleDeg = 3f; p.thrustDeg = 8f;
                    p.flapHz = 14f; p.flapDeg = 35f;
                    p.peckNeck = 30f; p.peckHead = 30f; p.peckBody = 15f;
                    p.minGuestDist = 0.45f; p.handClear = 0.15f; p.fleeDist = 0.7f; p.alertDist = 1.2f; p.lookDist = 2.5f;
                    p.curious = true; p.curiousDist = 2.5f; p.curiousStop = 0.6f; p.followDist = 2.2f;   // 散开些：离妈妈 2.2 米内各玩各的（12-14 用户要更散，原 1.5）
                    p.wIdle = 2; p.wWander = 4; p.wPeck = 4; p.wPreen = 0.5f; p.wShake = 0.5f; p.wStretch = 0;
                    p.callGap = 2.5f;
                    p.wingRestFixDeg = 85f; p.wingRestBackDeg = 60f;   // 12-13 模型是张翅 T 姿态，收拢到身体两侧（扫角截图：85/60 最贴身不穿身）
                    break;
                case BirdKind.Hen:
                    p.wScratch = 3; // 其余用上面的默认值（就是按母鸡定的）
                    // 12-14 用户：母鸡走路的脚参考公鸡——步频/步幅/抬脚/起伏/前倾都用公鸡那套，跑也别太快（原 1.5 m/s 时腿甩得太开）
                    p.walkSpeed = 0.33f; p.runSpeed = 1.1f; p.stepHz = 2.1f; p.strideDeg = 30f; p.liftDeg = 42f; p.bobFrac = 0.018f;
                    p.runLean = 10f; p.waddleDeg = 2f; p.thrustDeg = 12f;
                    // 12-14：换成用户给的合拢翅膀原模型（bl_fold_rig.py：翅膀片复制+铰在上沿），张开=往外上掀
                    p.wingFoldedRest = true;
                    break;
                case BirdKind.Duck:
                    p.height = 0.45f; p.radius = 0.15f;
                    p.walkSpeed = 0.3f; p.runSpeed = 0.8f; p.accel = 2.5f; p.turnSpeed = 220f;
                    p.stepHz = 2.2f; p.strideDeg = 24f; p.liftDeg = 30f; p.bobFrac = 0.015f;
                    p.runLean = 8f; p.waddleDeg = 8f; p.tailWagDeg = 12f; p.headBob = false;
                    p.flapHz = 7f; p.flapDeg = 45f;
                    p.wingFoldedRest = true;   // 12-15 换成用户给的合拢翅膀原模型（bl_fold_rig.py，同母鸡/公鸡），张开=往外上掀
                    p.jawDeg = 28f;            // 12-15 嘎嘎叫时张嘴（下喙骨 jaw，按叫声响度开合）
                    p.peckNeck = 60f; p.peckHead = 30f; p.peckBody = 10f;
                    // 12-15 用户：鸭子要喜欢跟人——不怕人，客人 6 米内就摇摇摆摆跟过去，停在 0.8 米；只有被冲到 0.5 米内才闪开一小步
                    p.tagAlong = true; p.tagRange = 6f; p.tagNear = 0.8f; p.tagFar = 1.5f; p.tagQuackGap = 5f;
                    p.minGuestDist = 0.45f; p.fleeDist = 0.5f; p.alertDist = 0.6f; p.lookDist = 4f;
                    p.fleeStep = 0.6f; p.fastGuest = 1.1f; p.fastHand = 2.0f; p.habituateSec = 2f;
                    p.wIdle = 3; p.wWander = 3; p.wPeck = 1; p.wDabble = 4; p.wPreen = 2; p.wShake = 0.7f; p.wStretch = 1;
                    p.callGap = 6f;
                    break;
                case BirdKind.Rooster:   // 不太怕人：0.6–0.8 m 内才挪、只挪一两步或侧身让开、很快回原位；不跟鸡群
                    p.height = 0.55f; p.radius = 0.17f;
                    p.walkSpeed = 0.33f; p.runSpeed = 1.0f; p.accel = 3f; p.turnSpeed = 260f;
                    p.stepHz = 2.1f; p.strideDeg = 30f; p.liftDeg = 42f; p.bobFrac = 0.018f;
                    p.runLean = 10f; p.waddleDeg = 2f; p.thrustDeg = 12f;
                    p.flapHz = 8f; p.flapDeg = 50f; p.wingFoldedRest = true;   // 12-14 下午：换成用户给的合拢翅膀原模型（bl_fold_rig.py），张开=往外上掀
                    p.peckNeck = 55f; p.peckHead = 30f; p.peckBody = 24f;
                    p.minGuestDist = 0.45f; p.handClear = 0.2f; p.fleeDist = 0.7f; p.alertDist = 1.0f; p.lookDist = 3f;
                    p.fleeStep = 0.4f; p.fastGuest = 0.9f; p.fastHand = 1.8f; p.habituateSec = 3f;
                    p.wIdle = 2; p.wWander = 4; p.wPeck = 3; p.wScratch = 1.5f; p.wPreen = 0.5f; p.wShake = 0.3f; p.wStretch = 0;
                    p.wFlap = 0.6f; p.wCrow = 0.25f; p.crowGap = 40f;
                    p.voicePitch = 0.85f; p.callGap = 8f;
                    break;
                case BirdKind.Egret:     // 导览带路白鹭：腿长步大、走得慢稳，不打鸣、不刨地
                    p.height = 0.6f; p.radius = 0.15f;
                    p.walkSpeed = 0.4f; p.runSpeed = 1.1f; p.accel = 2.5f; p.turnSpeed = 200f;
                    p.stepHz = 1.4f; p.strideDeg = 30f; p.liftDeg = 55f; p.bobFrac = 0.01f;
                    p.runLean = 8f; p.waddleDeg = 1f; p.headBob = true; p.thrustDeg = 8f;
                    p.flapHz = 3f; p.flapDeg = 60f;
                    p.peckNeck = 70f; p.peckHead = 30f; p.peckBody = 20f;
                    p.minGuestDist = 0.8f; p.fleeDist = 1.2f; p.alertDist = 2.0f; p.lookDist = 4f;
                    p.wIdle = 4; p.wWander = 2; p.wPeck = 2; p.wScratch = 0; p.wPreen = 1.5f; p.wShake = 0.3f; p.wStretch = 0.8f;
                    p.wFlap = 0.3f; p.wCrow = 0f;
                    p.callGap = 12f;
                    break;
            }
            return p;
        }
    }
}
