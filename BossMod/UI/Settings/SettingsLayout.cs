using BossMod.AI;
using BossMod.Autorotation;
using BossMod.ClassShared;
using BossMod.Pathfinding;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.RebornUI;

internal static class SettingsLayout
{
    public static readonly Action<ConfigNode, UITree, WorldState> NoCustom = static (_, _, _) => { };

    public sealed record class Node
    {
        public string? Name { get; init; }
        public FontAwesomeIcon Icon { get; init; }
        public string? Description { get; init; }
        public string[] Tags { get; init; } = [];
        public (M3Severity Severity, FontAwesomeIcon Icon, string Text)? Notice { get; init; }
        public Dictionary<string, Field> Fields { get; init; } = [];
        public Action<ConfigNode, UITree, WorldState>? Custom { get; init; }
        public Action<ConfigNode, string, UITree, WorldState>? SectionLead { get; init; }
        public Action<ConfigNode, string, UITree, WorldState>? SectionExtras { get; init; }
    }

    public sealed record class Field(M3ColorChoice[]? Choices = null);

    internal static readonly M3ColorChoice[] AccentChoices = M3Appearance.AccentPresets("青绿", M3ColorMath.FromRgb(0x5BA7B7));

    private const string AIMovementSection = "自动移动";
    private const string AIFollowingSection = "跟随";
    private const string AIPresetSection = "预设";

    public static Node? For(Type type) => _nodes.GetValueOrDefault(type);

    private static readonly Dictionary<Type, Node> _nodes = new()
    {
        [typeof(InterfaceConfig)] = new()
        {
            Name = "外观",
            Icon = FontAwesomeIcon.Palette,
            Description = "强调色、尺寸、间距、动画和布局",
            Tags = ["interface", "theme", "accent", "scale", "size", "material", "animation", "motion", "window", "opacity", "blur"],
            Fields = new() { [nameof(InterfaceConfig.AccentColor)] = new(Choices: AccentChoices) },
        },

        [typeof(BossModuleConfig)] = new()
        {
            Name = "战斗雷达与提示",
            Icon = FontAwesomeIcon.Bullseye,
            Description = "配置战斗雷达窗口、显示的提示以及战斗模块可执行的操作",
            Tags = ["boss modules and radar", "radar", "hints", "arena", "3d"],

            Custom = NoCustom,
            SectionExtras = static (node, section, _, _) =>
            {
                if (section == "雷达窗口" && M3Widgets.RowButton("雷达窗口位置###recenter", "移回屏幕中央",
                    "将雷达窗口移回屏幕中央。也可使用命令 /bmr radar reset。", icon: FontAwesomeIcon.Crosshairs))
                {
                    Service.BossModWindow?.RecenterWindow();
                }
                else if (section == "提示")
                {
                    var config = (BossModuleConfig)node;
                    ImGui.TextUnformatted("提示预览");
                    using (ImRaii.PushColor(ImGuiCol.Text, Colors.TextColor11))
                    {
                        UIText.DrawHint("即将受到全屏攻击", config);
                    }

                    using (ImRaii.PushColor(ImGuiCol.Text, Colors.Danger))
                    {
                        UIText.DrawHint("离开范围攻击区域！", config);
                    }

                    using (ImRaii.PushColor(ImGuiCol.Text, Colors.Safe))
                    {
                        UIText.DrawHint("位于安全区域", config);
                    }
                }
            },
        },

        [typeof(ModuleConfig)] = new()
        {
            Name = "战斗设置",
            Icon = FontAwesomeIcon.SlidersH,
            Description = "配置各场战斗的策略、职责分配和提示",
            Tags = ["encounter-specific settings", "strategy"],
            Notice = (M3Severity.Info, FontAwesomeIcon.InfoCircle, "配置各场战斗的策略和提示。也可在“支持的战斗”列表中点击战斗旁的齿轮按钮打开相同设置。"),
        },

        [typeof(PartyRolesConfig)] = new()
        {
            Name = "队伍职责",
            Icon = FontAwesomeIcon.Users,
            Description = "为需要职责分配的战斗策略指定各队员的职责",
            Tags = ["party roles assignment", "mt", "ot", "h1", "h2"],
            Custom = static (node, _, ws) => PartyRolesPanel.Draw((PartyRolesConfig)node, ws),
        },

        [typeof(ColorConfig)] = new()
        {
            Name = "颜色",
            Icon = FontAwesomeIcon.Palette,
            Description = "设置雷达、技能冷却规划和调试视图中使用的颜色；每种颜色均可恢复默认值",
            Tags = ["color scheme", "colour"],
        },

        [typeof(ActionTweaksConfig)] = new()
        {
            Icon = FontAwesomeIcon.Wrench,
            Description = "调整技能的排队、目标选择和执行方式，对手动使用及 BossMod 自动使用的技能（冷却计划、自动移动）均生效",

            Custom = NoCustom,
            SectionExtras = static (node, section, _, _) =>
            {
                if (section == "目标选择")
                {
                    SmartTargetingRow((ActionTweaksConfig)node);
                }
            },
        },

        [typeof(SmartRotationConfig)] = new() { Icon = FontAwesomeIcon.Compass },
        [typeof(OutOfCombatActionsConfig)] = new()
        {
            Icon = FontAwesomeIcon.Walking,
        },
        [typeof(SharedActionsConfig)] = new() { Icon = FontAwesomeIcon.ExchangeAlt },

        [typeof(AIConfig)] = new()
        {
            Icon = FontAwesomeIcon.Robot,
            Description = "自动跟随队友、前往战斗模块找到的安全位置，或仅调整身位",
            Tags = ["ai", "follow", "positional", "movement"],
            SectionLead = static (_, section, _, _) =>
            {
                if (AIManager.Instance is not { } ai)
                {
                    return;
                }

                if (section == AIMovementSection)
                {
                    AIControls.EnabledRow(ai, true);
                }
                else if (section == AIFollowingSection && Service.Config.Get<AIConfig>().MovementMode != AIMovementMode.Full)
                {
                    M3Widgets.Banner("##ai_following_off", "仅调整身位模式不会跟随目标或队员。", M3Severity.Info, FontAwesomeIcon.InfoCircle);
                    ImGui.Dummy(new(0f, M3.Space1));
                }
                else if (section == AIPresetSection)
                {
                    AIControls.PresetRow(ai, "选中预设后，其移动和目标选择模块将覆盖本页设置。选择“无”可使用本页设置。");
                }
            },
        },

        [typeof(PlannerConfig)] = new()
        {
            Name = "技能冷却规划",
            Icon = FontAwesomeIcon.CalendarAlt,
            Description = "设置冷却计划的执行、暂停与恢复时机",
            Tags = ["plan", "planner", "cooldown"],
        },

        [typeof(ZoneModuleConfig)] = new()
        {
            Name = "任务自动战斗",
            Icon = FontAwesomeIcon.Route,
            Description = "通过区域模块自动完成任务战斗和单人任务",
            Tags = ["full duty automation", "zone", "quest"],
        },

        [typeof(ReplayManagementConfig)] = new()
        {
            Icon = FontAwesomeIcon.Film,
            Description = "录制战斗，用于提交错误报告、开发战斗模块和制定技能冷却计划",
            Tags = ["record", "log"],
        },

        [typeof(DeveloperConfig)] = new()
        {
            Name = "开发者",
            Icon = FontAwesomeIcon.Code,
            Description = "BossMod Reborn 开发者使用的设置",
            Tags = ["developer settings", "obstacle"],
        },
    };

    private static void SmartTargetingRow(ActionTweaksConfig config)
    {
        var rsrEnabled = ActionTweaksConfig.IsRSREnabled();
        const string supporting = "如果常用目标（鼠标指向目标或当前主目标）不符合技能目标要求，则自动选择下一个合适目标（例如使用“退避”时选择另一名坦克）。";
        var row = M3SettingRow.Begin("智能技能目标", rsrEnabled ? $"{supporting}\n已加载 Rotation Solver Reborn，此设置当前无效。" : $"{supporting}\n仅在启用手动技能自定义队列时生效，加载 Rotation Solver Reborn 后无效。",
            M3Widgets.SwitchSize(), rsrEnabled ? M3.Scheme.Error : null);
        ImGui.SetCursorScreenPos(row.ControlPosition);
        if (M3Widgets.Switch("##SmartTargeting", ref config.SmartTargeting))
        {
            config.Modified.Fire();
        }
        M3SettingRow.End(row);
    }
}
