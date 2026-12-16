using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.Replays.Visualization;

// TODO: currently it assumes that there's only one instance that can edit db, it won't refresh if plan is edited and saved in a different instance...
public sealed class ColumnPlayerDetails : Timeline.ColumnGroup
{
    private readonly StateMachineTree _tree;
    private readonly List<int> _phaseBraches;
    private readonly Replay _replay;
    private readonly Replay.Encounter _enc;
    private readonly Replay.Participant _player;
    private readonly Class _playerClass;
    private readonly PlanDatabase _planDatabase;
    private readonly BossModuleRegistry.Info? _moduleInfo;

    private readonly ColumnPlayerActions _actions;
    private readonly ColumnActorStatuses _statuses;

    private readonly ColumnActorHP _hp;
    private readonly ColumnPlayerGauge? _gauge;
    private readonly ColumnSeparator _resourceSep;

    private int _selectedPlan = -1;
    private CooldownPlannerColumns? _planner;
    private readonly List<Replay.Action> _plannerActions = [];

    public bool PlanModified => _planner?.Modified ?? false;

    public ColumnPlayerDetails(Timeline timeline, StateMachineTree tree, List<int> phaseBranches, Replay replay, Replay.Encounter enc, Replay.Participant player, Class playerClass, PlanDatabase planDB)
        : base(timeline)
    {
        _tree = tree;
        _phaseBraches = phaseBranches;
        _replay = replay;
        _enc = enc;
        _player = player;
        _playerClass = playerClass;
        _planDatabase = planDB;
        _moduleInfo = BossModuleRegistry.FindByOID(enc.OID);

        _actions = Add(new ColumnPlayerActions(timeline, tree, phaseBranches, replay, enc, player, playerClass));
        _actions.Name = player.NameHistory.Count > 0 ? player.NameHistory[0].Value.name : "";

        _statuses = Add(new ColumnActorStatuses(timeline, tree, phaseBranches, replay, enc, player));

        _hp = Add(new ColumnActorHP(timeline, tree, phaseBranches, replay, enc, player));
        _gauge = ColumnPlayerGauge.Create(timeline, tree, phaseBranches, replay, enc, player, playerClass);
        if (_gauge != null)
        {
            Add(_gauge);
        }

        _resourceSep = Add(new ColumnSeparator(timeline));

        if (_moduleInfo?.PlanLevel > 0)
        {
            var minTime = _enc.Time.Start.AddSeconds(Timeline.MinTime);
            for (var i = 0; i < _replay.Actions.Count; ++i)
            {
                var a = _replay.Actions[i];
                if (a.Timestamp < minTime)
                {
                    continue;
                }
                if (a.Timestamp > _enc.Time.End)
                {
                    break;
                }
                if (a.Source == _player)
                {
                    _plannerActions.Add(a);
                }
            }
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            UpdateSelectedPlan(plans, plans.SelectedIndex);
        }
    }

    public void DrawConfig(UITree tree)
    {
        DrawConfigPlanner(tree);
        foreach (var _1 in tree.Node("技能"))
        {
            _actions.DrawConfig(tree);
        }

        foreach (var _1 in tree.Node("状态"))
        {
            _statuses.DrawConfig(tree);
        }

        foreach (var _1 in tree.Node("资源"))
        {
            DrawResourceColumnToggle(_hp, "HP");
            if (_gauge != null)
            {
                DrawResourceColumnToggle(_gauge, "职业量谱");
            }
        }
    }

    public void SaveChanges()
    {
        if (_moduleInfo != null && _planner != null && _planner.Modified)
        {
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            _planDatabase.ModifyPlan(plans.Plans[_selectedPlan], _planner.Plan.MakeClone());
            _planner.Modified = false;
        }
    }

    private void DrawConfigPlanner(UITree tree)
    {
        if (_moduleInfo == null || _moduleInfo.PlanLevel <= 0)
        {
            tree.LeafNode("冷却规划：此战斗不支持");
            return;
        }

        foreach (var _1 in tree.Node("冷却规划"))
        {
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            UpdateSelectedPlan(plans, DrawPlanSelector(_moduleInfo.ModuleType, plans, _selectedPlan));
            if (_planner != null)
            {
                ImGui.TextUnformatted($"计划：{_planner.Plan.Name} ({_planner.Plan.Class})");
                _planner.DrawCommonControls();

                var haveDifferentPhaseTimes = false;
                for (var i = 0; i < _tree.Phases.Count; ++i)
                {
                    ref var duration = ref _planner.Plan.PhaseDurations.Ref(i);
                    _planner.Modified |= M3Widgets.Slider($"###phase-duration-{i}", ref duration, 0, _tree.Phases[i].MaxTime,
                        $"{duration:f1}（回放：{_tree.Phases[i].Duration:f1} / {_tree.Phases[i].MaxTime:f1}）", ImGui.CalcItemWidth());
                    ImGui.SameLine();
                    ImGui.TextUnformatted(_tree.Phases[i].Name);
                    haveDifferentPhaseTimes |= _planner.Plan.PhaseDurations[i] != _tree.Phases[i].Duration;
                }

                using (ImRaii.Disabled(!haveDifferentPhaseTimes))
                {
                    if (UIMisc.M3Button("将阶段时长与回放同步"))
                    {
                        for (var i = 0; i < _tree.Phases.Count; ++i)
                        {
                            _planner.Plan.PhaseDurations[i] = _tree.Phases[i].Duration;
                        }

                        _planner.Modified = true;
                    }
                }
            }
        }
    }

    private int DrawPlanSelector(Type moduleType, PlanDatabase.PlanList list, int selection)
    {
        using (ImRaii.Disabled(_planner?.Modified ?? false))
        {
            selection = UIPlanDatabaseEditor.DrawPlanCombo(list, selection, "###planner");
        }

        var isDefault = selection == list.SelectedIndex;
        ImGui.SameLine();
        if (UIMisc.Checkbox("默认", ref isDefault))
        {
            list.SelectedIndex = isDefault ? selection : -1;
            _planDatabase.ModifyManifest(moduleType, _playerClass);
        }
        ImGui.SameLine();
        if (UIMisc.Button("保存", _planner == null || !_planner.Modified, "当前计划未修改"))
        {
            SaveChanges();
        }

        ImGui.SameLine();
        if (UIMisc.Button("复制", _planner == null, "未选择计划") && _planner != null && _moduleInfo != null)
        {
            _planner.Plan.Guid = Guid.NewGuid().ToString();
            _planner.Plan.Name += "（副本）";
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            selection = _selectedPlan = plans.Plans.Count;
            _planDatabase.ModifyPlan(null, _planner.Plan.MakeClone());
            _planner.Modified = false;
        }
        ImGui.SameLine();
        if (UIMisc.Button("还原", _planner == null || !_planner.Modified, "当前计划未修改") && _planner != null && _moduleInfo != null)
        {
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            _planner.Plan = plans.Plans[_selectedPlan].MakeClone();
            _planner.SyncCreateImport();
            _planner.Modified = false;
        }
        ImGui.SameLine();
        if (UIMisc.Button("新建", _planner != null && _planner.Modified, "当前计划有修改，请保存或放弃更改") && _moduleInfo != null)
        {
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            var plan = new Plan($"新计划 {plans.Plans.Count + 1}", _moduleInfo.ModuleType) { Guid = Guid.NewGuid().ToString(), Class = _playerClass, Level = _moduleInfo.PlanLevel };
            _planDatabase.ModifyPlan(null, plan);
            selection = plans.Plans.Count - 1;
        }
        ImGui.SameLine();
        if (UIMisc.Button("删除", 0, (!ImGui.GetIO().KeyShift, "按住 Shift 删除"), (_planner == null, "未选择计划")) && _moduleInfo != null && _selectedPlan >= 0)
        {
            var plans = _planDatabase.GetPlans(_moduleInfo.ModuleType, _playerClass);
            _planDatabase.ModifyPlan(plans.Plans[_selectedPlan], null);
            selection = -1;
        }

        return selection;
    }

    private void UpdateSelectedPlan(PlanDatabase.PlanList list, int newSelection)
    {
        if (_selectedPlan == newSelection)
        {
            return;
        }

        if (_planner != null)
        {
            Columns.Remove(_planner);
            _planner = null;
        }
        _selectedPlan = newSelection;
        if (_selectedPlan >= 0)
        {
            _planner = AddBefore(new CooldownPlannerColumns(list.Plans[newSelection].MakeClone(), Timeline, _tree, _phaseBraches, false, _plannerActions, _enc.Time.Start), _actions);
        }
    }

    private void DrawResourceColumnToggle(IToggleableColumn col, string name)
    {
        var visible = col.Visible;
        if (UIMisc.Checkbox(name, ref visible))
        {
            col.Visible = visible;
            _resourceSep.Width = _hp.Visible || (_gauge?.Visible ?? false) ? 1 : 0;
        }
    }
}
