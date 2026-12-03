namespace BossMod.AI;

public enum AIMovementMode
{
    [PropertyDisplay("完整移动")]
    Full,
    [PropertyDisplay("仅调整身位")]
    PositionalOnly
}

[ConfigDisplay(Name = "自动移动", Order = 7)]
sealed class AIConfig : ConfigNode
{
    [PropertyDisplay("跟随队员", tooltip: "启用自动移动后跟随并协助该队员，通常选择自己。", renderer: typeof(AIFollowSlotRenderer))]
    public int FollowSlot = 0;

    [PropertyDisplay("移动模式", tooltip: "完整移动：躲避机制、跟随队员或目标，并调整身位。\n仅调整身位：只在近战范围内移动到当前目标的侧面或背面，不会躲避机制、跟随或接近目标。站在危险区域时不会移动。")]
    [PropertyRadio]
    public AIMovementMode MovementMode = AIMovementMode.Full;

    [PropertyDisplay("暂停移动", tooltip: "暂停所有自动移动，不影响选目标和 AI 自动循环。其他插件也可以暂时启用此选项。")]
    public bool ForbidMovement = false;

    [PropertyDisplay("骑乘时保持静止", tooltip: "骑乘时 AI 不会移动或选择目标。")]
    public bool ForbidAIMovementMounted = false;

    [PropertyDisplay("战斗中跟随", tooltip: "跟随的队员进入战斗后继续跟随。跟随当前目标也需要启用此项。")]
    public bool FollowDuringCombat = false;

    [PropertyDisplay("首领战中跟随", tooltip: "首领模块运行时继续跟随。关闭后，由首领模块决定站位。")]
    public bool FollowDuringActiveBossModule = false;

    [PropertyDisplay("战斗外跟随")]
    public bool FollowOutOfCombat = false;

    [PropertyDisplay("跟随距离", tooltip: "与被跟随队员保持的距离。")]
    [PropertySlider(0f, 30f, Speed = 0.1f)]
    public float MaxDistanceToSlot = 1f;

    [PropertyDisplay("将被跟随队员设为焦点目标")]
    public bool FocusTargetMaster = false;

    [PropertyDisplay("跟随当前目标", tooltip: "有目标时改为跟随目标，而非队员。是否跟随仍由上方的跟随设置决定。")]
    public bool FollowTarget = false;

    [PropertyDisplay("与目标的距离", tooltip: "与目标判定圈边缘保持的距离。")]
    [PropertySlider(0f, 30f, Speed = 0.1f)]
    public float MaxDistanceToTarget = 2.6f;

    [PropertyDisplay("与目标的最小距离", tooltip: "与目标判定圈边缘的距离不得小于此值。设为 0 则关闭此限制。")]
    [PropertySlider(0f, 25f, Speed = 0.1f)]
    public float MinDistance = 0f;

    [PropertyDisplay("攻击身位", tooltip: "仅调整身位模式下使用；完整移动模式下，仅在跟随目标且未使用 AI 自动循环预设时使用。目标正在攻击你且未读条时，不会调整至侧面或背面。")]
    [PropertyCombo(["任意", "侧面", "背面", "正面"])]
    [PropertyRadio]
    public Positional DesiredPositional = Positional.Any;

    [PropertyDisplay("使用 Rotation Solver Reborn 请求的身位", tooltip: "Rotation Solver Reborn 请求身位时，优先使用其请求。")]
    public bool FollowRSRDesiredPositional = true;

    [PropertyDisplay("禁止使用技能", tooltip: "AI 自动循环预设不会选择目标或使用技能，不影响移动。")]
    public bool ForbidActions = false;

    [PropertyDisplay("手动选择目标", tooltip: "AI 自动循环预设使用你手动选择的目标。")]
    public bool ManualTarget = false;

    [PropertyDisplay("脱战后自动待机", tooltip: "被跟随队员脱战并静止一段时间后，AI 停止选择目标和执行自动循环；移动后恢复。")]
    public bool AutoAFK = false;

    [PropertyDisplay("待机前等待时间", tooltip: "脱战后保持静止多少秒才进入待机。")]
    [PropertySlider(0f, 300f)]
    public float AFKModeTimer = 10f;

    [PropertyDisplay("显示自动移动窗口", tooltip: "显示用于启停自动移动和调整常用设置的小窗口，也可用 /bmrai ui 切换。")]
    public bool DrawUI = true;

    [PropertyDisplay("在服务器信息栏显示状态", tooltip: "显示自动移动状态，点击可切换开关。")]
    public bool ShowDTR = false;

    [PropertyDisplay("在聊天栏回显 /bmrai 命令")]
    public bool EchoToChat = true;

    [PropertyDisplay("反应延迟", tooltip: "找到新的安全点后等待多久才移动。设得过高可能来不及躲避机制。")]
    [PropertySlider(0f, 2f, Speed = 0.01f)]
    public double MoveDelay = default;

    [PropertyDisplay("与危险区域的额外距离", tooltip: "优先选择至少离危险区域这么远的位置。为避免寻路失败，最大按 3 星码计算。")]
    [PropertySlider(0f, 3f, Speed = 0.1f)]
    public float PreferredDistance = 0f;

    [PropertyDisplay("不加载障碍物地图", tooltip: "寻路依靠障碍物地图识别墙壁和边缘。建议只在部分深层迷宫等场景移动卡住时启用。")]
    public bool DisableObstacleMaps = false;

    [PropertyDisplay("向其他游戏窗口广播按键", tooltip: "仅用于多开。可能导致卡顿，仅在需要时启用。")]
    public bool BroadcastToSlaves = false;

    public string? AIAutorotPresetName;
}
