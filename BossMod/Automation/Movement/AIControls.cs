using BossMod.Autorotation;
using RebornMaterial;

namespace BossMod.AI;

internal static class AIControls
{
    private static readonly AIConfig _config = Service.Config.Get<AIConfig>();
    private static readonly ConfigTypeMetadata _metadata = GeneratedConfigMetadata.Get<AIConfig>();

    public static string Label(string field) => _metadata.FieldsByName[field].Display?.Label ?? field;

    public static string Tooltip(string field) => _metadata.FieldsByName[field].Display?.Tooltip ?? "";

    public static bool DistanceThresholdRows(AIConfig config, bool enabled)
    {
        const string field = nameof(AIConfig.DistanceThresholds);
        M3Widgets.SectionLabel(Label(field));
        M3Tooltip.Hovered(Tooltip(field));
        var modified = DistanceThresholdRow(config, Role.Tank, "防护", enabled);
        modified |= DistanceThresholdRow(config, Role.Healer, "治疗", enabled);
        modified |= DistanceThresholdRow(config, Role.Melee, "近战输出", enabled);
        modified |= DistanceThresholdRow(config, Role.Ranged, "远程输出", enabled);
        return modified;
    }

    private static bool DistanceThresholdRow(AIConfig config, Role role, string label, bool enabled)
    {
        var (minimum, maximum) = config.TargetDistanceFor(role);
        if (!M3Widgets.RowRange($"{label}###ai_distance_{role}", ref minimum, ref maximum, 0f, TargetDistanceRange.Limit, "%.1f y", enabled: enabled, step: 0.1f))
        {
            return false;
        }

        config.SetTargetDistance(role, new(minimum, maximum));
        return true;
    }

    public static (string Text, M3Severity? Severity) Status(AIManager ai)
    {
        if (ai.Beh == null)
        {
            return ("已关闭", null);
        }

        if (_config.ForbidMovement)
        {
            return ("已开启，移动暂停", M3Severity.Warning);
        }

        if (_config.MovementMode == AIMovementMode.PositionalOnly)
        {
            return ("已开启，仅调整身位", M3Severity.Success);
        }

        if (ai.MasterSlot == PartyState.PlayerSlot)
        {
            return ("已开启，以自己为跟随对象", M3Severity.Success);
        }

        var master = ai.WorldState.Party[ai.MasterSlot];
        return (master != null ? $"已开启，正在跟随 {master.Name}（队伍位置 {ai.MasterSlot + 1}）" : "已开启", M3Severity.Success);
    }

    public static string ShortStatus(AIManager ai)
        => ai.Beh == null ? "关闭" : _config.ForbidMovement ? "暂停" : _config.MovementMode == AIMovementMode.PositionalOnly ? "仅身位" : "开启";

    public static void SetEnabled(AIManager ai, bool enabled)
    {
        if (enabled)
        {
            ai.SwitchToFollow(_config.FollowSlot);
        }
        else
        {
            ai.SwitchToIdle();
        }
    }

    public static string SlotLabel(WorldState ws, int slot)
    {
        if (slot == PartyState.PlayerSlot)
        {
            return $"{slot + 1} 号位：自己";
        }

        var name = ws.Party[slot]?.Name;
        return name == null ? $"{slot + 1} 号位：空" : $"{slot + 1} 号位：{name}";
    }

    public static int FollowedSlot(AIConfig config)
        => AIManager.Instance is { Beh: not null } ai ? ai.MasterSlot : Math.Clamp(config.FollowSlot, 0, PartyState.MaxPartySize - 1);

    public static void SetFollowSlot(AIConfig config, int slot)
    {
        config.FollowSlot = slot;
        if (AIManager.Instance is { Beh: not null } ai)
        {
            ai.SwitchToFollow(slot);
        }
    }

    public static bool FollowRow(string label, string? supporting, AIConfig config, WorldState ws, bool enabled = true)
    {
        var slot = FollowedSlot(config);
        if (!M3Widgets.RowCombo($"{label}###ai_follow", ref slot, PartyState.MaxPartySize, i => SlotLabel(ws, i), supporting, enabled: enabled))
        {
            return false;
        }

        SetFollowSlot(config, slot);
        return true;
    }

    public static void EnabledRow(AIManager ai, bool showStatus)
    {
        var on = ai.Beh != null;
        var supporting = !showStatus ? null : on ? Status(ai).Text : "开启后跟随所选队员；也可使用 /bmrai on 或点击服务器信息栏。";
        if (M3Widgets.RowSwitch("自动移动###ai_enabled", ref on, supporting))
        {
            SetEnabled(ai, on);
        }
    }

    public static void PresetRow(AIManager ai, string? supporting)
    {
        var (names, index) = PresetChoices(ai);
        if (M3Widgets.RowCombo("预设###ai_preset", ref index, names, supporting, search: names.Count > 12))
        {
            SelectPreset(ai, names, index);
        }
    }

    private static (List<string> Names, int Index) PresetChoices(AIManager ai)
    {
        var presets = ai.Presets.VisiblePresets;
        var current = _config.PresetName;
        var count = presets.Count;
        List<string> names = [with(count + 2)];
        names.Add("无");
        var index = 0;
        for (var i = 0; i < count; ++i)
        {
            var name = presets[i].Name;
            names.Add(name);
            if (name == current)
            {
                index = i + 1;
            }
        }

        if (current != null && index == 0)
        {
            names.Add(current);
            index = names.Count - 1;
        }
        return (names, index);
    }

    private static void SelectPreset(AIManager ai, List<string> names, int index)
    {
        Preset? preset = null;
        if (index > 0)
        {
            var presets = ai.Presets.VisiblePresets;
            var count = presets.Count;
            for (var i = 0; i < count; ++i)
            {
                if (presets[i].Name == names[index])
                {
                    preset = presets[i];
                    break;
                }
            }

            if (preset == null)
            {
                return;
            }
        }

        ai.SetAIPreset(preset);
        _config.Modified.Fire();
    }
}

public sealed class AIFollowSlotRenderer : PropertyRenderer
{
    public override bool Draw(PropertyDisplayAttribute attrs, bool nested, ConfigNode node, object value, ConfigRoot root, UITree tree, WorldState ws)
    {
        var config = (AIConfig)node;
        return AIControls.FollowRow(attrs.Label, attrs.Tooltip.Length > 0 ? attrs.Tooltip : null, config, ws);
    }
}

public sealed class AIDistanceThresholdsRenderer : PropertyRenderer
{
    public override bool Draw(PropertyDisplayAttribute attrs, bool nested, ConfigNode node, object value, ConfigRoot root, UITree tree, WorldState ws)
    {
        var config = (AIConfig)node;
        return AIControls.DistanceThresholdRows(config, config.FollowTarget && config.MovementMode == AIMovementMode.Full);
    }
}
