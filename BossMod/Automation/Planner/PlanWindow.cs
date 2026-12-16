using BossMod.AI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace BossMod.Autorotation;

public sealed class PlanWindow : UIWindow
{
    private readonly PlanManager _mgr;
    private readonly ActionManagerEx _amex;
    private readonly PlannerConfig _config = Service.Config.Get<PlannerConfig>();
    private readonly EventSubscriptions _subscriptions;

    public PlanWindow(PlanManager mgr, ActionManagerEx amex, Action openConfig) : base("冷却计划", false, new(400f, 400f), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        _mgr = mgr;
        _amex = amex;
        _subscriptions = new
        (
            _config.Modified.ExecuteAndSubscribe(() => IsOpen = _config.ShowUI)
        );
        RespectCloseHotkey = false;
        TitleBarButtons.Add(new() { Icon = FontAwesomeIcon.Cog, IconOffset = new(1), Click = _ => openConfig() });
    }

    protected override void Dispose(bool disposing)
    {
        _subscriptions.Dispose();
        base.Dispose(disposing);
    }

    public void SetVisible(bool vis)
    {
        if (_config.ShowUI != vis)
        {
            _config.ShowUI = vis;
            _config.Modified.Fire();
        }
    }

    public override void PreOpenCheck()
    {
        DrawPositional();
    }

    public override bool DrawConditions() => _mgr.WorldState.Party.Player() != null;

    public override void Draw()
    {
        var player = _mgr.Player;
        if (player == null)
        {
            return;
        }

        DrawRotationSelector(_mgr, AIManager.Instance);

        var activeModule = _mgr.Bossmods.ActiveModule;
        if (activeModule != null)
        {
            ImGui.TextUnformatted($"冷却计划：");

            if (activeModule.Info?.PlanLevel > 0)
            {
                ImGui.SameLine();
                var plans = _mgr.Plans.GetPlans(activeModule.GetType(), player.Class);
                var newSel = UIPlanDatabaseEditor.DrawPlanCombo(plans, plans.SelectedIndex, "###root");
                if (newSel != plans.SelectedIndex)
                {
                    plans.SelectedIndex = newSel;
                    _mgr.Plans.ModifyManifest(activeModule.GetType(), player.Class);
                }

                ImGui.SameLine();
                if (UIMisc.M3Button(plans.SelectedIndex >= 0 ? "编辑" : "新建"))
                {
                    if (plans.SelectedIndex < 0)
                    {
                        var plan = PlanFactory.Create(activeModule.Info, player.Class, PlanFactory.NextName(_mgr.Plans, activeModule.GetType(), player.Class));
                        _mgr.Plans.ModifyPlan(null, plan);
                        plans.SelectedIndex = plans.Plans.IndexOf(plan);
                        _mgr.Plans.ModifyManifest(activeModule.GetType(), player.Class);
                    }
                    UIPlanDatabaseEditor.StartPlanEditor(_mgr.Plans, plans.Plans[plans.SelectedIndex], activeModule.StateMachine);
                }
                ImGui.SameLine();
                if (UIMisc.M3Button("管理"))
                {
                    RebornUI.MaterialUI.OpenPlans(activeModule.GetType());
                }

                if (newSel >= 0)
                {
                    DrawPlanStatus(player);
                }
            }
        }

        // TODO: more fancy action history/queue...
        ImGui.TextUnformatted($"模块：{_mgr}");
        var activePreset = AIManager.Instance?.Preset;
        var anyTransient = false;
        if (activePreset != null)
        {
            foreach (var m in activePreset.Modules)
            {
                if (m.TransientSettings.Count > 0)
                {
                    anyTransient = true;
                    break;
                }
            }
        }
        if (anyTransient)
        {
            ImGui.SameLine();
            using (ImRaii.PushColor(ImGuiCol.Text, 0xff00ff00))
            {
                UIMisc.IconText(FontAwesomeIcon.BoltLightning);
            }

            if (ImGui.IsItemHovered())
            {
                using var tooltip = ImRaii.Tooltip();
                ImGui.TextUnformatted("临时策略：");
                foreach (var m in activePreset!.Modules)
                {
                    if (m.TransientSettings.Count == 0)
                    {
                        continue;
                    }

                    ImGui.TextUnformatted($"> {m.Type.FullName}");
                    using var indent = ImRaii.PushIndent();
                    foreach (var s in m.TransientSettings)
                    {
                        var track = m.Definition.Configs[s.Track];
                        ImGui.TextUnformatted($"{track.InternalName} = {track.ToDisplayString(s.Value)}");
                    }
                }
            }
        }

        ImGui.TextUnformatted($"GCD={_mgr.WorldState.Client.Cooldowns[ActionDefinitions.GCDGroup].Remaining:f3}，动画锁={_amex.EffectiveAnimationLock:f3}+{_amex.AnimationLockDelayEstimate:f3}，连击={_amex.ComboTimeLeft:f3}，团辅倒计时={_mgr.Bossmods.RaidCooldowns.NextDamageBuffIn():f3}");
        foreach (var a in _mgr.Hints.ActionsToExecute.Entries)
        {
            ImGui.TextUnformatted($"> {a.Action} ({a.Priority:f2}) @ ({a.Target?.Name ?? "<无>"})");
        }
    }

    public override void OnClose() => SetVisible(false);

    private void DrawPlanStatus(Actor player)
    {
        if (_mgr.PlanSuspended)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, Colors.TextColor2))
            {
                ImGui.TextUnformatted(_mgr.SuspendReason.Length > 0 ? _mgr.SuspendReason : "已暂停");
            }
            ImGui.SameLine();
            if (UIMisc.M3Button("恢复"))
            {
                _mgr.PlanSuspended = false;
            }
            return;
        }

        var execution = _mgr.Planner;
        if (execution?.Plan == null)
        {
            ImGui.TextUnformatted("倒计时或开怪时启动计划");
            return;
        }

        ImGui.TextUnformatted(_mgr.BossModPressesPlannedActions ? "由 BossMod 使用计划中的技能" : "由 Rotation Solver Reborn 使用计划中的技能");
        var upcoming = execution.GetUpcomingPlannedActions(_mgr.WorldState, _mgr.PlayerSlot, 60);
        var shown = 0;
        foreach (var a in upcoming)
        {
            if (a.WindowEndIn < 0)
            {
                continue;
            }
            ImGui.BulletText(a.ActivationIn > 0 ? $"{a.ActivationIn:f0} 秒后使用 {a.OptionName}" : $"立即使用 {a.OptionName}（剩余 {a.WindowEndIn:f0} 秒）");
            if (++shown >= 3)
            {
                break;
            }
        }
        if (shown == 0)
        {
            ImGui.TextUnformatted("未来一分钟内没有计划使用的技能");
        }
    }

    internal static bool DrawRotationSelector(PlanManager mgr, AIManager? ai = null)
    {
        var modified = false;
        if (mgr.Player == null)
        {
            return modified;
        }

        ImGui.TextUnformatted("预设：");

        ImGui.SameLine();

        using (ImRaii.PushColor(ImGuiCol.Button, Colors.ButtonPushColor1, mgr.PlanSuspended))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, Colors.ButtonPushColor3, mgr.PlanSuspended))
        using (ImRaii.PushColor(ImGuiCol.ButtonActive, Colors.ButtonPushColor4, mgr.PlanSuspended))
        {
            if (UIMisc.M3Button("禁用"))
            {
                mgr.PlanSuspended = !mgr.PlanSuspended;
                modified |= true;
            }
        }

        if (ai == null)
        {
            return modified;
        }

        foreach (var p in ai.Presets.PresetsForClass(mgr.Player.Class))
        {
            ImGui.SameLine();
            using var col = ImRaii.PushColor(ImGuiCol.Button, Colors.ButtonPushColor2, ai.Preset == p);
            using var colHovered = ImRaii.PushColor(ImGuiCol.ButtonHovered, Colors.ButtonPushColor5, ai.Preset == p);
            using var colActive = ImRaii.PushColor(ImGuiCol.ButtonActive, Colors.ButtonPushColor6, ai.Preset == p);
            if (UIMisc.M3Button(p.Name))
            {
                ai.SetPreset(ai.Preset == p ? null : p, true);
                modified |= true;
            }
        }

        return modified;
    }

    private void DrawPositional()
    {
        var pos = _mgr.Hints.RecommendedPositional;
        if (_config.ShowPositionals && pos.Target != null && !pos.Target.Omnidirectional)
        {
            var color = PositionalColor(pos.Imminent, pos.Correct);
            switch (pos.Pos)
            {
                case Positional.Flank:
                    Camera.Instance?.DrawWorldCone(pos.Target.PosRot.XYZ(), pos.Target.HitboxRadius + 3.5f, pos.Target.Rotation + 90.Degrees(), 45.Degrees(), color);
                    Camera.Instance?.DrawWorldCone(pos.Target.PosRot.XYZ(), pos.Target.HitboxRadius + 3.5f, pos.Target.Rotation - 90.Degrees(), 45.Degrees(), color);
                    break;
                case Positional.Rear:
                    Camera.Instance?.DrawWorldCone(pos.Target.PosRot.XYZ(), pos.Target.HitboxRadius + 3.5f, pos.Target.Rotation + 180.Degrees(), 45.Degrees(), color);
                    break;
            }
        }
    }

    private static uint PositionalColor(bool imminent, bool correct) => imminent
        ? (correct ? Colors.PositionalColor1 : Colors.PositionalColor2)
        : (correct ? Colors.PositionalColor3 : Colors.PositionalColor4);
}
