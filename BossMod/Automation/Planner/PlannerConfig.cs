using Dalamud.Interface;

namespace BossMod.Autorotation;

[ConfigDisplay(Name = "冷却规划器", Order = 5)]
public sealed class PlannerConfig : ConfigNode
{
    [SectionStart("界面", icon: FontAwesomeIcon.Desktop)]
    [PropertyDisplay("显示冷却计划窗口")]
    public bool ShowUI = false;

    public enum DtrStatus
    {
        [PropertyDisplay("禁用")]
        None,
        [PropertyDisplay("仅文字")]
        TextOnly,
        [PropertyDisplay("带图标")]
        Icon
    }

    [PropertyDisplay("在服务器信息栏显示预设和计划状态")]
    [PropertyRadio]
    public DtrStatus ShowDTR = DtrStatus.None;

    [PropertyDisplay("在场景中显示身位提示", tooltip: "使用有身位要求的技能时，提示应移动到目标侧面还是背面。")]
    public bool ShowPositionals = false;

    [SectionStart("自动暂停", icon: FontAwesomeIcon.PauseCircle)]
    [PropertyDisplay("死亡时暂停冷却计划")]
    public bool SuspendPlanOnDeath = true;

    [PropertyDisplay("触发诱导陷阱时暂停冷却计划", tooltip: "仅适用于深层迷宫")]
    public bool SuspendPlanOnLuring = false;

    [PropertyDisplay("脱战时恢复已暂停的冷却计划")]
    public bool ResumePlanOnCombatEnd = true;

    [SectionStart("开怪保护", icon: FontAwesomeIcon.ShieldAlt)]
    [PropertyDisplay("提前开怪阈值", tooltip: "如果倒计时剩余时间大于此值时就有人与首领交战，视为抢开，暂停冷却计划。", format: "%.1f s")]
    [PropertySlider(0, 30, Speed = 1)]
    public float EarlyPullThreshold = 1.5f;

    [PropertyDisplay("未倒计时就开怪时暂停冷却计划", tooltip: "仅在已启用冷却计划时生效。")]
    public bool PlannedPullSafety = true;
}
