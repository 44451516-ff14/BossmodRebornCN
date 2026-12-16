using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.RebornUI;

internal sealed partial class SettingsWindow
{
    private static readonly (string, string)[] _autorotationCommands =
    [
        ( "ar clear", "清除预设，恢复已暂停的冷却计划。" ),
        ( "ar disable", "暂停冷却计划。" ),
        ( "ar set Preset", "设置预设并开启自动移动。" ),
        ( "ar toggle Preset", "启用指定预设。如果该预设已启用，则将其清除。" ),
        ( "ar ui", "打开或关闭冷却计划窗口。" ),
    ];

    private static readonly (string, string)[] _availableOtherCommands =
    [
        ( "", "打开此窗口。" ),
        ( "restorerotation", "切换使用技能后是否恢复角色朝向。" ),
        ( "resetcolors", "将所有颜色恢复为默认值。" ),
        ( "d", "打开调试菜单。" ),
        ( "r", "打开回放菜单。" ),
        ( "r on/off", "开始或停止录制回放。" ),
        ( "gc", "强制执行垃圾回收。" ),
        ( "radar", "切换雷达显示状态。" ),
        ( "radar on/off", "开启或关闭雷达显示。" ),
        ( "radar reset", "将雷达窗口移回屏幕中央。" ),
        ( "cfg", "列出所有配置；使用 /bmr cfg <config> <field> <value> 修改设置。" )
    ];

    private static void DrawCommands()
    {
        DrawCommandCard("cmd_general", "常规", FontAwesomeIcon.Terminal, "/bmr", _availableOtherCommands, 0);
        DrawCommandCard("cmd_ai", "自动移动", FontAwesomeIcon.Robot, "/bmrai", AI.AICommands.Help, 1);
        DrawCommandCard("cmd_ar", "预设与计划", FontAwesomeIcon.Bolt, "/bmr", _autorotationCommands, 2);
    }

    private static void DrawCommandCard(string id, string title, FontAwesomeIcon icon, string prefix, (string, string)[] commands, int index)
    {
        using var card = M3Card.Begin(id, title, icon, M3.AccentFor(index), subtitle: $"命令前缀：{prefix}");
        using var scope = ImRaii.PushId(id);
        var button = M3Widgets.IconButtonSize;
        foreach (var (args, description) in commands)
        {
            var command = args.Length > 0 ? $"{prefix} {args}" : prefix;
            M3RowInfo row;
            using (ImRaii.PushFont(M3.Mono))
            {
                row = M3SettingRow.Begin(command, description, new(button, button), M3.Scheme.Primary);
            }
            ImGui.SetCursorScreenPos(row.ControlPosition);
            _ = M3Widgets.CopyIconButton($"##{command}", command, snackbar: $"已复制 {command}");
            M3SettingRow.End(row);
        }
    }
}
