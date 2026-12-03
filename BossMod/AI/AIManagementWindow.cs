using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.AI;

sealed class AIManagementWindow : UIWindow
{
    private static readonly AIConfig _config = Service.Config.Get<AIConfig>();
    private const string _windowID = "###AI debug window";
    private static readonly string[] _positionals = ["任意", "侧面", "背面", "正面"];
    private static readonly M3Segment[] _positionalSegments = [new("任意"), new("侧面"), new("背面"), new("正面")];
    private static readonly M3Segment[] _modeSegments =
    [
        new("完整移动", FontAwesomeIcon.Running, "躲避机制、跟随并调整攻击身位。"),
        new("仅调整身位", FontAwesomeIcon.Crosshairs, "只在近战范围内移动到目标的侧面或背面，不躲避机制，也不会跟随。"),
    ];

    private readonly AIManager _manager;
    private readonly EventSubscriptions _subscriptions;
    private bool _distancesExpanded;

    public AIManagementWindow(AIManager manager) : base(_windowID, false, new(100f, 100f))
    {
        WindowName = $"自动移动：关闭{_windowID}";
        _manager = manager;
        _subscriptions = new
        (
            _config.Modified.ExecuteAndSubscribe(() => IsOpen = _config.DrawUI)
        );
        RespectCloseHotkey = false;
    }

    protected override void Dispose(bool disposing)
    {
        _subscriptions.Dispose();
        base.Dispose(disposing);
    }

    public void SetVisible(bool vis)
    {
        if (_config.DrawUI != vis)
        {
            _config.DrawUI = vis;
            _config.Modified.Fire();
        }
    }

    public override void Draw()
    {
        if (M3.IsInitialized)
        {
            DrawThemed();
        }
        else
        {
            DrawClassic();
        }
    }

    public override void OnClose() => SetVisible(false);

    public void UpdateTitle() => WindowName = $"自动移动：{(_manager.Beh != null ? "开启" : "关闭")}{_windowID}";

    private void DrawThemed()
    {
        var full = _config.MovementMode == AIMovementMode.Full;
        var positionalsUsed = !full || _config.FollowTarget;
        var modified = false;

        AIControls.EnabledRow(_manager, false);
        modified |= AIControls.FollowRow(AIControls.Label(nameof(AIConfig.FollowSlot)), null, _config, _manager.WorldState);

        var mode = (int)_config.MovementMode;
        if (M3Widgets.RowSegmented($"{AIControls.Label(nameof(AIConfig.MovementMode))}###ai_mode", ref mode, _modeSegments) && mode != (int)_config.MovementMode)
        {
            _config.MovementMode = (AIMovementMode)mode;
            modified = true;
        }

        AIControls.PresetRow(_manager, null);

        M3Widgets.SectionLabel("快捷开关");
        var flow = new M3Flow();
        modified |= ToggleChip(ref flow, "##ai_pause", "暂停移动", FontAwesomeIcon.Pause, ref _config.ForbidMovement, nameof(AIConfig.ForbidMovement));
        modified |= ToggleChip(ref flow, "##ai_follow_target", "跟随目标", FontAwesomeIcon.Crosshairs, ref _config.FollowTarget, nameof(AIConfig.FollowTarget), full);
        modified |= ToggleChip(ref flow, "##ai_mounted", "骑乘时静止", FontAwesomeIcon.Horse, ref _config.ForbidAIMovementMounted, nameof(AIConfig.ForbidAIMovementMounted));
        modified |= ToggleChip(ref flow, "##ai_no_actions", "禁用技能", FontAwesomeIcon.Ban, ref _config.ForbidActions, nameof(AIConfig.ForbidActions));
        modified |= ToggleChip(ref flow, "##ai_manual_target", "手动选目标", FontAwesomeIcon.MousePointer, ref _config.ManualTarget, nameof(AIConfig.ManualTarget));

        M3Widgets.SectionLabel("身位");
        var positional = (int)_config.DesiredPositional;
        if (M3Widgets.RowSegmented($"{AIControls.Label(nameof(AIConfig.DesiredPositional))}###ai_positional", ref positional, _positionalSegments, enabled: positionalsUsed) && positional != (int)_config.DesiredPositional)
        {
            _config.DesiredPositional = (Positional)positional;
            modified = true;
        }
        modified |= M3Widgets.RowSwitch($"{AIControls.Label(nameof(AIConfig.FollowRSRDesiredPositional))}###ai_rsr", ref _config.FollowRSRDesiredPositional, enabled: positionalsUsed);

        using (var card = M3ExpandableCard.Begin("ai_distances", "距离与延迟", ref _distancesExpanded, FontAwesomeIcon.RulerHorizontal))
        {
            if (card.Expanded)
            {
                var followTarget = full && _config.FollowTarget;
                modified |= Slider(nameof(AIConfig.MaxDistanceToTarget), ref _config.MaxDistanceToTarget, 30f, "%.1f y", 0.1f, followTarget);
                modified |= Slider(nameof(AIConfig.MinDistance), ref _config.MinDistance, 25f, "%.1f y", 0.1f, followTarget);
                modified |= Slider(nameof(AIConfig.MaxDistanceToSlot), ref _config.MaxDistanceToSlot, 30f, "%.1f y", 0.1f, full);
                modified |= Slider(nameof(AIConfig.PreferredDistance), ref _config.PreferredDistance, 3f, "%.1f y", 0.1f, true);
                var delay = (float)_config.MoveDelay;
                if (Slider(nameof(AIConfig.MoveDelay), ref delay, 2f, "%.2f s", 0.05f, true))
                {
                    _config.MoveDelay = delay;
                    modified = true;
                }
                modified |= M3Widgets.RowSwitch($"{AIControls.Label(nameof(AIConfig.DisableObstacleMaps))}###ai_obstacles", ref _config.DisableObstacleMaps);
            }
        }

        M3Text.Draw(NavigationText(), M3TextStyle.Faint);

        if (modified)
        {
            _config.Modified.Fire();
        }
    }

    private static bool ToggleChip(ref M3Flow flow, string id, string label, FontAwesomeIcon icon, ref bool value, string field, bool enabled = true)
    {
        flow.Next(M3Widgets.ChipWidth(label, icon));
        if (!M3Widgets.Chip(id, label, value, icon, AIControls.Tooltip(field), enabled: enabled))
        {
            return false;
        }

        value = !value;
        return true;
    }

    private static bool Slider(string field, ref float value, float max, string format, float step, bool enabled)
        => M3Widgets.RowDragFloat($"{AIControls.Label(field)}###ai_{field}", ref value, 0f, max, format, enabled: enabled, step: step);

    private void DrawClassic()
    {
        var full = _config.MovementMode == AIMovementMode.Full;
        var modified = false;

        var on = _manager.Beh != null;
        if (ImGui.Checkbox("自动移动", ref on))
        {
            AIControls.SetEnabled(_manager, on);
        }
        ImGui.SameLine();
        ImGui.TextUnformatted(AIControls.Status(_manager).Text);

        ImGui.SetNextItemWidth(250f);
        modified |= AIControls.ClassicFollowCombo(AIControls.Label(nameof(AIConfig.FollowSlot)), _config, _manager.WorldState);
        ClassicHint(nameof(AIConfig.FollowSlot));

        ImGui.TextUnformatted(AIControls.Label(nameof(AIConfig.MovementMode)));
        ClassicHint(nameof(AIConfig.MovementMode));
        ImGui.SameLine();
        if (ImGui.RadioButton("完整移动", full) && !full)
        {
            _config.MovementMode = AIMovementMode.Full;
            modified = true;
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("仅调整身位", !full) && full)
        {
            _config.MovementMode = AIMovementMode.PositionalOnly;
            modified = true;
        }

        ImGui.SetNextItemWidth(250f);
        AIControls.ClassicPresetCombo(_manager);

        ImGui.Separator();
        modified |= ClassicCheckbox("暂停移动", ref _config.ForbidMovement, nameof(AIConfig.ForbidMovement));
        ImGui.SameLine();
        using (ImRaii.Disabled(!full))
        {
            modified |= ClassicCheckbox("跟随目标", ref _config.FollowTarget, nameof(AIConfig.FollowTarget));
        }
        ImGui.SameLine();
        modified |= ClassicCheckbox("骑乘时静止", ref _config.ForbidAIMovementMounted, nameof(AIConfig.ForbidAIMovementMounted));
        modified |= ClassicCheckbox("禁用技能", ref _config.ForbidActions, nameof(AIConfig.ForbidActions));
        ImGui.SameLine();
        modified |= ClassicCheckbox("手动选目标", ref _config.ManualTarget, nameof(AIConfig.ManualTarget));
        ImGui.SameLine();
        modified |= ClassicCheckbox("不加载障碍物地图", ref _config.DisableObstacleMaps, nameof(AIConfig.DisableObstacleMaps));

        ImGui.Separator();
        using (ImRaii.Disabled(full && !_config.FollowTarget))
        {
            ImGui.SetNextItemWidth(150f);
            var positional = (int)_config.DesiredPositional;
            if (ImGui.Combo(AIControls.Label(nameof(AIConfig.DesiredPositional)), ref positional, _positionals, _positionals.Length))
            {
                _config.DesiredPositional = (Positional)positional;
                modified = true;
            }
            ClassicHint(nameof(AIConfig.DesiredPositional));
            ImGui.SameLine();
            modified |= ClassicCheckbox("使用 RSR 请求的身位", ref _config.FollowRSRDesiredPositional, nameof(AIConfig.FollowRSRDesiredPositional));
        }

        if (ImGui.CollapsingHeader("距离与延迟"))
        {
            var followTarget = full && _config.FollowTarget;
            modified |= ClassicSlider(nameof(AIConfig.MaxDistanceToTarget), ref _config.MaxDistanceToTarget, 30f, "%.1f y", followTarget);
            modified |= ClassicSlider(nameof(AIConfig.MinDistance), ref _config.MinDistance, 25f, "%.1f y", followTarget);
            modified |= ClassicSlider(nameof(AIConfig.MaxDistanceToSlot), ref _config.MaxDistanceToSlot, 30f, "%.1f y", full);
            modified |= ClassicSlider(nameof(AIConfig.PreferredDistance), ref _config.PreferredDistance, 3f, "%.1f y", true);
            var delay = (float)_config.MoveDelay;
            if (ClassicSlider(nameof(AIConfig.MoveDelay), ref delay, 2f, "%.2f s", true))
            {
                _config.MoveDelay = delay;
                modified = true;
            }
        }

        ImGui.TextUnformatted(NavigationText());

        if (modified)
        {
            _config.Modified.Fire();
        }
    }

    private static bool ClassicCheckbox(string label, ref bool value, string field)
    {
        var changed = ImGui.Checkbox(label, ref value);
        ClassicHint(field);
        return changed;
    }

    private static bool ClassicSlider(string field, ref float value, float max, string format, bool enabled)
    {
        using var disabled = ImRaii.Disabled(!enabled);
        ImGui.SetNextItemWidth(200f);
        var changed = ImGui.SliderFloat(AIControls.Label(field), ref value, 0f, max, format);
        ClassicHint(field);
        return changed;
    }

    private static void ClassicHint(string field)
    {
        var tooltip = AIControls.Tooltip(field);
        if (tooltip.Length > 0 && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(tooltip);
        }
    }

    private string NavigationText()
    {
        if (_manager.Controller.NaviTargetPos is not { } destination)
        {
            return "未移动";
        }

        var player = _manager.WorldState.Party.Player();
        return player != null
            ? $"正在前往 {destination.X:f1}, {destination.Z:f1}（剩余 {(destination - player.Position).Length():f1} 星码）"
            : $"正在前往 {destination.X:f1}, {destination.Z:f1}";
    }
}
