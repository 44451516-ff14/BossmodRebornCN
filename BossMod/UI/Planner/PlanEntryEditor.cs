using BossMod.Autorotation;
using RebornMaterial;

namespace BossMod.RebornUI;

public static class PlanEntryEditor
{
    private const string PriorityHelp = """
        优先级决定 BossMod 先使用哪个候选技能。可在基础优先级上添加小幅偏移，以调整多个技能的顺序。
        极低（1000）：仅在没有其他技能可用时执行。
        低（2000）：不会推迟任何伤害技能。
        中（3000）：在下一个空闲的能力技窗口执行，不推迟 GCD 或重要能力技。
        高（4000）：在下一个能力技窗口执行，不推迟 GCD，但使用不当可能打乱循环。
        极高（5000）：尽快执行，必要时推迟 GCD。
        """;

    public static void Draw(ColumnPlannerTrack track, ColumnPlannerTrack.Element e)
    {
        var modified = false;
        switch (track)
        {
            case ColumnPlannerTrackStrategy strategy when e.Value is StrategyValueTrack value:
                M3Widgets.SectionLabel("技能");
                modified |= DrawOption(strategy, value);
                modified |= DrawTarget(value, strategy.Config.Options[value.Option].SupportedTargets, strategy.ModuleInfo);
                modified |= M3Widgets.RowText("备注", ref value.Comment, "可选，显示在悬浮提示中", maxLength: 512);
                break;
            case ColumnPlannerTrackTarget target when e.Value is StrategyValueTrack value:
                M3Widgets.SectionLabel("目标");
                modified |= DrawTarget(value, ActionTargets.All, target.ModuleInfo);
                modified |= M3Widgets.RowText("备注", ref value.Comment, "可选，显示在悬浮提示中", maxLength: 512);
                break;
        }

        M3Widgets.SectionLabel("执行时机");
        modified |= DrawTiming(track, e);

        if (track is ColumnPlannerTrackStrategy && e.Value is StrategyValueTrack priorityValue)
        {
            M3Widgets.SectionLabel("高级");
            modified |= DrawPriority(priorityValue);
        }

        if (modified)
        {
            track.UpdateElement(e);
            track.Commit();
        }
    }

    private static bool DrawOption(ColumnPlannerTrackStrategy track, StrategyValueTrack value)
    {
        List<int> indices = [];
        List<string> labels = [];
        var current = -1;
        for (var i = 0; i < track.Config.Options.Count; ++i)
        {
            var opt = track.Config.Options[i];
            if (track.Level < opt.MinLevel || track.Level > opt.MaxLevel)
            {
                continue;
            }
            if (i == value.Option)
            {
                current = indices.Count;
            }
            indices.Add(i);
            labels.Add(opt.UIName);
        }
        if (current < 0)
        {
            current = indices.Count;
            indices.Add(value.Option);
            labels.Add($"{track.Config.Options[value.Option].UIName}（{track.Level} 级不可用）");
        }

        var selected = track.Config.Options[value.Option];
        var supporting = selected.Cooldown > 0 || selected.Effect > 0 ? $"冷却 {selected.Cooldown:f0} 秒，持续 {selected.Effect:f0} 秒" : null;
        if (!M3Widgets.RowCombo("选项", ref current, labels, supporting) || indices[current] == value.Option)
        {
            return false;
        }
        value.Option = indices[current];
        return true;
    }

    private static bool DrawTarget(StrategyValueTrack value, ActionTargets supported, BossModuleRegistry.Info? moduleInfo)
    {
        var modified = false;
        List<StrategyTarget> targets = [];
        List<string> labels = [];
        var current = -1;
        for (var t = StrategyTarget.Automatic; t < StrategyTarget.Count; ++t)
        {
            if (t != value.Target && !UIStrategyValue.AllowTarget(t, supported, moduleInfo))
            {
                continue;
            }
            if (t == value.Target)
            {
                current = targets.Count;
            }
            targets.Add(t);
            labels.Add(UIStrategyValue.TargetName(t));
        }
        if (M3Widgets.RowCombo("目标", ref current, labels) && targets[current] != value.Target)
        {
            value.Target = targets[current];
            value.TargetParam = 0;
            modified = true;
        }

        switch (value.Target)
        {
            case StrategyTarget.PartyByAssignment:
                modified |= ParamCombo<PartyRolesConfig.Assignment>("位置", ref value.TargetParam);
                break;
            case StrategyTarget.PartyWithLowestHP:
            case StrategyTarget.PartyByFilter:
                if ((supported & ActionTargets.Self) != 0)
                {
                    modified |= ParamFlag(ref value.TargetParam, StrategyPartyFiltering.IncludeSelf, "允许选择自己", false);
                }
                modified |= ParamFlag(ref value.TargetParam, StrategyPartyFiltering.ExcludeTanks, "允许选择坦克", true);
                modified |= ParamFlag(ref value.TargetParam, StrategyPartyFiltering.ExcludeHealers, "允许选择治疗", true);
                modified |= ParamFlag(ref value.TargetParam, StrategyPartyFiltering.ExcludeMelee, "允许选择近战", true);
                modified |= ParamFlag(ref value.TargetParam, StrategyPartyFiltering.ExcludeRanged, "允许选择远程", true);
                modified |= ParamFlag(ref value.TargetParam, StrategyPartyFiltering.ExcludeNoPredictedDamage, "仅选择预计会受到伤害的玩家", false);
                break;
            case StrategyTarget.EnemyWithHighestPriority:
                modified |= ParamCombo<StrategyEnemySelection>("筛选条件", ref value.TargetParam);
                break;
            case StrategyTarget.EnemyByOID when moduleInfo?.ObjectIDType != null:
                var oid = GeneratedEnumMetadata.ValueByRaw(moduleInfo.ObjectIDType, (uint)value.TargetParam);
                if (M3Widgets.RowCombo("敌人", moduleInfo.ObjectIDType, ref oid, search: true))
                {
                    value.TargetParam = (int)(uint)(object)oid;
                    modified = true;
                }
                break;
            case StrategyTarget.PointWaymark:
                modified |= ParamCombo<Waymark>("场地标点", ref value.TargetParam);
                break;
        }

        if ((supported & ActionTargets.Area) != 0)
        {
            if (value.Target == StrategyTarget.PointAbsolute)
            {
                modified |= M3Widgets.RowNumber("X", ref value.Offset1, 0.5f, format: "%.1f");
                modified |= M3Widgets.RowNumber("Z", ref value.Offset2, 0.5f, format: "%.1f");
            }
            else
            {
                modified |= M3Widgets.RowNumber("偏移量", ref value.Offset1, 0.5f, 0, 30, "%.1f", "y", "与目标点的距离");
                modified |= M3Widgets.RowNumber("方向", ref value.Offset2, 5f, -180, 180, "%.0f", "°", "0 度为南，逆时针递增：90 度为东，180 度为北，-90 度为西");
            }
        }
        return modified;
    }

    private static bool ParamCombo<E>(string label, ref int param) where E : struct, Enum
    {
        var value = (E)(object)param;
        if (!M3Widgets.RowCombo(label, ref value))
        {
            return false;
        }
        param = (int)(object)value;
        return true;
    }

    private static bool ParamFlag(ref int param, StrategyPartyFiltering flag, string label, bool inverted)
    {
        var on = ((StrategyPartyFiltering)param & flag) != 0 != inverted;
        if (!M3Widgets.RowSwitch(label, ref on))
        {
            return false;
        }
        param ^= (int)flag;
        return true;
    }

    private static bool DrawTiming(ColumnPlannerTrack track, ColumnPlannerTrack.Element e)
    {
        var modified = false;
        M3Text.Draw(track.TimingSummary(e), M3TextStyle.Muted, true);

        var start = e.Window.TimeSinceGlobalStart(track.Tree);
        if (M3Widgets.RowNumber("使用时机", ref start, 0.5f, -30, track.Tree.TotalMaxTime, "%.1f", "s", "开战后的秒数"))
        {
            (e.Window.AttachNode, e.Window.Delay) = track.Tree.AbsoluteTimeToNodeAndDelay(start, track.PhaseBranches);
            modified = true;
        }

        var phaseId = e.Window.AttachNode.PhaseID;
        var phase = track.Tree.Phases[phaseId];
        var startPhase = e.Window.TimeSincePhaseStart();
        if (M3Widgets.RowNumber("使用时机##phase", ref startPhase, 0.5f, 0, phase.MaxTime, "%.1f", "s", $"{(phase.Name.Length > 0 ? phase.Name : $"阶段 {phaseId + 1}")} 开始后的秒数"))
        {
            (e.Window.AttachNode, e.Window.Delay) = track.Tree.PhaseTimeToNodeAndDelay(startPhase, phaseId, track.PhaseBranches);
            modified = true;
        }

        if (M3Widgets.RowNumber("窗口", ref e.WindowLength, 0.5f, 0.1f, 600f, "%.1f", "s", "BossMod 持续尝试使用该技能的时间"))
        {
            e.WindowLength = Math.Max(e.WindowLength, 0.1f);
            modified = true;
        }

        if (M3Widgets.RowCombo("条件", ref e.ConditionType, "仅在满足条件时执行此条目"))
        {
            modified = true;
        }
        if (e.ConditionType == StrategyCondition.AssignedRole)
        {
            var role = (PartyRolesConfig.Assignment)e.ConditionParam;
            if (M3Widgets.RowCombo("位置##condition", ref role, "分配给你的小队位置"))
            {
                e.ConditionParam = (int)role;
                modified = true;
            }
        }

        var enabled = !e.Disabled;
        if (M3Widgets.RowSwitch("启用", ref enabled, "禁用后仍保留在计划中，但不会执行"))
        {
            e.Disabled = !enabled;
            modified = true;
        }
        return modified;
    }

    private static bool DrawPriority(StrategyValueTrack value)
    {
        var modified = false;
        var custom = !float.IsNaN(value.PriorityOverride);
        if (M3Widgets.RowSwitch("自定义优先级", ref custom, out var hovered, "调整此技能在循环中的执行顺序，悬停查看详情"))
        {
            value.PriorityOverride = custom ? ActionQueue.Priority.Low : float.NaN;
            modified = true;
        }
        if (hovered)
        {
            M3Tooltip.Show(PriorityHelp);
        }
        if (!custom)
        {
            return modified;
        }

        var baselines = UIStrategyValue.PriorityBaselines;
        var upper = Array.FindIndex(baselines, b => b.Value > value.PriorityOverride);
        var index = upper switch
        {
            -1 => baselines.Length - 1,
            0 => 0,
            _ => upper - 1
        };
        var delta = value.PriorityOverride - baselines[index].Value;
        var names = Array.ConvertAll(baselines, b => b.Name);
        if (M3Widgets.RowCombo("基础优先级", ref index, names))
        {
            value.PriorityOverride = baselines[index].Value + delta;
            modified = true;
        }
        if (M3Widgets.RowNumber("偏移量##priority", ref delta, 1f, -999f, 999f, "%.0f", supporting: "加到基础优先级上，用于排列基础优先级相同的技能"))
        {
            value.PriorityOverride = baselines[index].Value + delta;
            modified = true;
        }
        return modified;
    }
}
