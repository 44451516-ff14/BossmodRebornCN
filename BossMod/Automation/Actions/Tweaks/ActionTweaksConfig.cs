using Dalamud.Interface;

namespace BossMod;

[ConfigDisplay(Name = "技能调整", Order = 4)]
public sealed class ActionTweaksConfig : ConfigNode
{
    [SectionStart("技能", icon: FontAwesomeIcon.Bolt)]
    // TODO: consider exposing max-delay to config; 0 would mean 'remove all delay', max-value would mean 'disable'
    [PropertyDisplay("移除网络延迟给瞬发技能带来的额外动画锁（请阅读提示！）", tooltip: "请勿与 XivAlexander 或 NoClippy 同时使用。检测到这些插件后本功能应会自动关闭，但请先自行确认！")]
    public bool RemoveAnimationLockDelay = false;

    [PropertyDisplay("动画锁最大模拟延迟（请阅读提示！）", tooltip: "设置移除动画锁延迟时的最大模拟延迟（毫秒），不可设为零。20 毫秒允许在一次 GCD 内插入三个能力技，26 毫秒及以上可避免这种情况。FFLogs 接受最低 20 毫秒的设置，一般不会影响日志。", depends: nameof(RemoveAnimationLockDelay))]
    [PropertySlider(20, 50, Speed = 0.1f)]
    public int AnimationLockDelayMax = 20;

    [PropertyDisplay("移除帧率导致的额外冷却延迟", tooltip: "动态调整冷却和动画锁，使队列中的技能不受帧率影响，能及时施放。")]
    public bool RemoveCooldownDelay = false;

    [PropertyDisplay("手动使用的技能加入自定义队列", tooltip: "将手动按下的技能加入 BossMod 的技能队列，避免与冷却计划和自动移动使用的技能冲突，防止插入三个能力技或导致 GCD 延后。\n智能选取技能目标、手动突进保护、根据镜头方向突进和各职业的开怪保护都需要启用此项。\nRotation Solver Reborn 使用的技能不经过此队列。")]
    public bool UseManualQueue2 = false;

    public enum ModifierKey
    {
        [PropertyDisplay("无")]
        None,
        [PropertyDisplay("Ctrl")]
        Ctrl,
        [PropertyDisplay("Alt")]
        Alt,
        [PropertyDisplay("Shift")]
        Shift,
        [PropertyDisplay("鼠标左键+右键")]
        M12
    }

    [PropertyDisplay("自动管理普通攻击", tooltip: "避免在倒计时期间提前开始普通攻击。开怪、切换目标或使用不会明确取消普通攻击的技能时，自动开始普通攻击。")]
    public bool AutoAutos = false;

    [PropertyDisplay("自动下坐骑以执行技能")]
    public bool AutoDismount = true;

    [PropertyDisplay("目标死亡时自动取消施法")]
    public bool CancelCastOnDeadTarget = false;

    [SectionStart("移动", icon: FontAwesomeIcon.Running)]
    [PropertyDisplay("施法时禁止移动", tooltip: "Rotation Solver Reborn 的自动循环运行时忽略此设置。", tags: ["slidecast"])]
    public bool PreventMovingWhileCasting = false;

    [PropertyDisplay("按住此键允许施法时移动", tooltip: "即使已禁止施法时移动，按住此键仍可移动。", tags: ["slidecast"], depends: nameof(PreventMovingWhileCasting))]
    public ModifierKey MoveEscapeHatch = ModifierKey.None;

    [PropertyDisplay("热病保护阈值", tooltip: "热病类机制即将生效时，阻止移动及 BossMod 使用技能（包括自定义队列、冷却计划和自动移动）。设为 0 可禁用；网络延迟较高时可适当调大。", format: "%.2f s")]
    [PropertySlider(0, 10, Speed = 0.01f)]
    public float PyreticThreshold = 1.0f;

    public bool SmartTargeting = false;

    [PropertyDisplay("方向错乱保护阈值", tooltip: "方向错乱时，如果实际移动方向与正常方向的夹角大于该阈值，就阻止移动。设为 180 可禁用。", format: "%.0f°")]
    [PropertySlider(0, 180)]
    public float MisdirectionThreshold = 180f;

    [PropertyDisplay("使用技能后恢复角色朝向")]
    public bool RestoreRotation = false;

    [PropertyDisplay("尝试防止突进到 AOE 区域", tooltip: "当冷却计划或自动移动使用的指定目标突进技能（如战士的猛攻）会让你进入危险区域时，阻止 BossMod 使用该技能。在没有对应模块的副本中可能无法正常工作。\n\n启用“手动使用的技能加入自定义队列”后，此选项也适用于手动突进。")]
    public bool DashSafety = true;

    [PropertyDisplay("应用于所有位移技能，而非仅限突进技能", tooltip: "包括后退（如武士的必杀剑·夜天）、传送（如忍者的缩地）和固定距离位移（如龙骑士的回避跳跃）。", depends: nameof(DashSafety))]
    public bool DashSafetyExtra = true;

    [SectionStart("目标选择", icon: FontAwesomeIcon.Crosshairs)]
    [PropertyDisplay("对鼠标悬停目标使用技能")]
    public bool PreferMouseover = false;

    [PropertyDisplay("允许模块禁止攻击目标", tooltip: "部分模块需要禁止攻击特定目标，例如避免提前触发狂暴。阻止 BossMod 对这些目标使用技能（包括自定义队列），并停止普通攻击、取消施法。即使关闭此项，自动移动运行时仍会停止普通攻击并取消施法。")]
    public bool PreventForbiddenTargets2 = false;

    public enum GroundTargetingMode
    {
        [PropertyDisplay("通过额外点击手动选择位置（正常游戏行为）")]
        Manual,

        [PropertyDisplay("在鼠标当前位置施放")]
        AtCursor,

        [PropertyDisplay("在所选目标位置施放")]
        AtTarget
    }
    [PropertyDisplay("地面目标技能的自动目标选择")]
    public GroundTargetingMode GTMode = GroundTargetingMode.Manual;

    public bool ActivateAnticheat = true;

    private static bool _rsrEnabled;
    private static long _rsrNextCheck;

    internal static bool IsRSREnabled()
    {
        var now = Environment.TickCount64;
        if (now < _rsrNextCheck)
        {
            return _rsrEnabled;
        }

        _rsrNextCheck = now + 1000;
        _rsrEnabled = false;
        try
        {
            const string rsrName = "Rotation Solver Reborn";
            foreach (var p in Service.PluginInterface.InstalledPlugins)
            {
                if ((p.Name.Equals(rsrName, StringComparison.OrdinalIgnoreCase) || p.InternalName.Equals(rsrName, StringComparison.OrdinalIgnoreCase)) && p.IsLoaded)
                {
                    _rsrEnabled = true;
                    break;
                }
            }
        }
        catch
        {

        }
        return _rsrEnabled;
    }
}
