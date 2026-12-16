using Dalamud.Interface;
using System.Text.Json;

namespace BossMod.AI;

public enum AIMovementMode
{
    [PropertyDisplay("完整移动")]
    Full,
    [PropertyDisplay("仅调整身位")]
    PositionalOnly
}

readonly record struct TargetDistanceRange(float Minimum, float Maximum)
{
    public const float Limit = 30f;
    public static readonly TargetDistanceRange MeleeDefault = new(0f, 2.6f);
    public static readonly TargetDistanceRange RangedDefault = new(0f, 15f);

    public static TargetDistanceRange DefaultFor(Role role) => role is Role.Healer or Role.Ranged ? RangedDefault : MeleeDefault;

    public TargetDistanceRange Normalize(TargetDistanceRange fallback)
    {
        var maximum = float.IsFinite(Maximum) ? Math.Clamp(Maximum, 0f, Limit) : fallback.Maximum;
        var minimum = float.IsFinite(Minimum) ? Math.Clamp(Minimum, 0f, maximum) : Math.Min(fallback.Minimum, maximum);
        return new(minimum, maximum);
    }
}

readonly record struct RoleDistanceThresholds(TargetDistanceRange Tank, TargetDistanceRange Healer, TargetDistanceRange Melee, TargetDistanceRange Ranged);

[ConfigDisplay(Name = "自动移动", Order = 7)]
sealed class AIConfig : ConfigNode
{
    [SectionStart("界面", icon: FontAwesomeIcon.Desktop)]
    [PropertyDisplay("显示自动移动窗口", tooltip: "通过小窗口开关自动移动并调整常用设置。也可以使用 /bmrai ui。")]
    public bool DrawUI = false;

    [PropertyDisplay("在服务器信息栏显示状态", tooltip: "显示自动移动是否开启。点击可切换开关。")]
    public bool ShowDTR = false;

    [PropertyDisplay("在聊天栏显示 /bmrai 命令的执行结果")]
    public bool EchoToChat = true;

    [SectionStart("自动移动", icon: FontAwesomeIcon.Robot)]
    [PropertyDisplay("跟随对象", tooltip: "开启自动移动后，AI 会跟随并协助所选队员。通常选择自己。", renderer: typeof(AIFollowSlotRenderer))]
    public int FollowSlot = 0;

    [PropertyDisplay("移动模式", tooltip: "完整移动：躲避机制、跟随所选队员或当前目标，并调整身位。\n仅调整身位：只在近战范围内绕到目标侧面或背面，不躲避机制、不跟随队员，也不会主动靠近目标。站在危险区域内时不会自动移动。")]
    [PropertyRadio]
    public AIMovementMode MovementMode = AIMovementMode.Full;

    [PropertyDisplay("暂停移动", tooltip: "暂停所有自动移动，目标选择和预设仍然生效。其他插件可以临时开启此项。")]
    public bool ForbidMovement = false;

    [PropertyDisplay("骑乘时保持静止", tooltip: "骑乘时，AI 不会移动或选择目标。")]
    public bool ForbidAIMovementMounted = false;

    [SectionStart("跟随", icon: FontAwesomeIcon.Users)]
    [PropertyDisplay("战斗中跟随", tooltip: "跟随的队员进入战斗后继续跟随。跟随当前目标也需要此项。")]
    public bool FollowDuringCombat = true;

    [PropertyDisplay("首领战中跟随", tooltip: "首领模块运行时继续跟随。关闭后，仅由首领模块决定站位。", depends: nameof(FollowDuringCombat))]
    public bool FollowDuringActiveBossModule = true;

    [PropertyDisplay("战斗外跟随")]
    public bool FollowOutOfCombat = false;

    [PropertyDisplay("跟随距离", tooltip: "与跟随队员保持的距离。", format: "%.1f y", step: 0.1f)]
    [PropertySlider(0f, 30f, Speed = 0.1f)]
    public float MaxDistanceToSlot = 1f;

    [PropertyDisplay("将跟随的队员设为焦点目标")]
    public bool FocusTargetMaster = false;

    [PropertyDisplay("跟随当前目标", tooltip: "有目标时，优先靠近当前目标而非跟随队员。何时跟随仍由上方的开关决定。")]
    public bool FollowTarget = true;

    [PropertyDisplay("距离阈值", tooltip: "按职能设置与目标判定圈边缘的最小和最大距离。最小距离设为 0 时不限制。", depends: nameof(FollowTarget), tags: ["防护", "治疗", "近战输出", "远程输出"], renderer: typeof(AIDistanceThresholdsRenderer))]
    public RoleDistanceThresholds DistanceThresholds = new(TargetDistanceRange.MeleeDefault, TargetDistanceRange.RangedDefault, TargetDistanceRange.MeleeDefault, TargetDistanceRange.RangedDefault);

    [SectionStart("身位", icon: FontAwesomeIcon.Crosshairs)]
    [PropertyDisplay("期望身位", tooltip: "指定相对目标的站位。适用于“仅调整身位”模式，以及“完整移动”模式下跟随当前目标且预设未指定身位或距离的情况。目标正在攻击你时会忽略侧面和背面要求，除非目标正在读条。")]
    [PropertyCombo(["任意", "侧面", "背面", "正面"])]
    [PropertyRadio]
    public Positional DesiredPositional = Positional.Any;

    [PropertyDisplay("使用 Rotation Solver Reborn 请求的身位", tooltip: "当 Rotation Solver Reborn 提出身位要求时，优先使用它指定的身位。")]
    public bool FollowRSRDesiredPositional = true;

    [SectionStart("高级", icon: FontAwesomeIcon.Cogs)]
    [PropertyDisplay("反应延迟", tooltip: "找到新的安全位置后等待多久才开始移动。延迟过高可能来不及到达安全位置，机制较快的战斗建议调低。", format: "%.2f s", step: 0.05f)]
    [PropertySlider(0f, 2f, Speed = 0.01f)]
    public double MoveDelay = default;

    [PropertyDisplay("与危险区域的额外距离", tooltip: "优先选择与危险区域至少相距此距离的位置。上限为 3 星码，以免寻路找不到落脚点。", format: "%.1f y", step: 0.1f)]
    [PropertySlider(0f, 3f, Speed = 0.1f)]
    public float PreferredDistance = 0f;

    [PropertyDisplay("使用障碍物地图", tooltip: "寻路时借助障碍物地图识别墙壁和悬崖。仅在移动卡住时关闭，例如部分深层迷宫。")]
    public bool UseObstacleMaps = true;

    [PropertyDisplay("向其他游戏窗口同步按键", tooltip: "仅多开时有用。部分电脑可能出现卡顿，如无需要请保持关闭。")]
    public bool BroadcastToSlaves = false;

    [SectionStart("预设", icon: FontAwesomeIcon.Bolt)]
    [PropertyDisplay("使用技能", tooltip: "允许自动移动选择目标并使用疾跑等技能。关闭后仍会自动移动，但由你自行选目标和使用技能。")]
    public bool AllowActions = false;

    [PropertyDisplay("手动选目标", tooltip: "自动移动保持你选择的目标，不自行选目标。")]
    public bool ManualTarget2 = true;

    [PropertyDisplay("脱战后待机", tooltip: "跟随的队员脱战并静止一段时间后，AI 会停止选目标。再次移动时恢复。")]
    public bool AutoAFK = false;

    [PropertyDisplay("进入待机前的等待时间", tooltip: "脱战后持续静止多少秒才进入待机。", depends: nameof(AutoAFK), format: "%.0f s", step: 1f)]
    [PropertySlider(0f, 300f)]
    public float AFKModeTimer = 10f;

    public string? PresetName;

    public TargetDistanceRange TargetDistanceFor(Role role) => (role switch
    {
        Role.Tank => DistanceThresholds.Tank,
        Role.Healer => DistanceThresholds.Healer,
        Role.Ranged => DistanceThresholds.Ranged,
        _ => DistanceThresholds.Melee
    }).Normalize(TargetDistanceRange.DefaultFor(role));

    public void SetTargetDistance(Role role, TargetDistanceRange range) => DistanceThresholds = role switch
    {
        Role.Tank => DistanceThresholds with { Tank = range },
        Role.Healer => DistanceThresholds with { Healer = range },
        Role.Ranged => DistanceThresholds with { Ranged = range },
        _ => DistanceThresholds with { Melee = range }
    };

    public override void Deserialize(JsonElement j, JsonSerializerOptions ser)
    {
        if (!j.TryGetProperty(nameof(DistanceThresholds), out _))
        {
            var legacy = TargetDistanceRange.MeleeDefault;
            var minimum = j.TryGetProperty("MinDistance", out var min) && min.ValueKind == JsonValueKind.Number && min.TryGetSingle(out var low) ? low : legacy.Minimum;
            var maximum = j.TryGetProperty("MaxDistanceToTarget", out var max) && max.ValueKind == JsonValueKind.Number && max.TryGetSingle(out var high) ? high : legacy.Maximum;
            var range = new TargetDistanceRange(minimum, maximum).Normalize(legacy);
            if (range != legacy)
            {
                DistanceThresholds = new(range, range, range, range);
            }
        }

        base.Deserialize(j, ser);
    }

    public override bool IsFieldEnabled(string fieldName) => fieldName switch
    {
        nameof(FollowDuringCombat) or nameof(FollowOutOfCombat) or nameof(MaxDistanceToSlot) or nameof(FollowTarget) => MovementMode == AIMovementMode.Full,
        nameof(DesiredPositional) or nameof(FollowRSRDesiredPositional) => MovementMode == AIMovementMode.PositionalOnly || FollowTarget,
        _ => true
    };
}
