using Dalamud.Interface;

namespace BossMod;

[ConfigDisplay(Name = "副本全自动", Order = 6)]
public sealed class ZoneModuleConfig : ConfigNode
{
    [SectionStart("常规", icon: FontAwesomeIcon.None)]
    [PropertyCombo(["占位（仅供开发）", "开发中", "已贡献", "已验证", "支持 AI"])]
    [PropertyDisplay("加载区域模块所需的最低完成度")]
    public BossModuleInfo.Maturity MinMaturity = BossModuleInfo.Maturity.Contributed;

    [PropertyDisplay("启用自动执行任务战斗/单人任务")]
    public bool EnableQuestBattles = false;

    [PropertyDisplay("导航时使用位移技能（如速涂、回避跳跃等）")]
    public bool UseDash = false;

    [SectionStart("显示", icon: FontAwesomeIcon.WindowMaximize)]
    [PropertyDisplay("显示 xan 调试界面")]
    public bool ShowXanDebugger = false;

    [PropertyDisplay("在游戏世界中绘制路径点")]
    public bool ShowWaypoints = false;

    [PropertyDisplay("锁定区域模块窗口移动及鼠标交互")]
    public bool Lock = false;

    [PropertyDisplay("使区域模块窗口透明", tooltip: "移除区域模块窗口的黑色背景。透明效果仅在游戏所在显示器上有效。")]
    public bool TransparentMode = false;
}
