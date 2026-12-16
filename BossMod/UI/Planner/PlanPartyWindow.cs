using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.RebornUI;

public sealed class PlanPartyWindow : RebornWindow
{
    private sealed class ColumnJobLabel(Timeline timeline, string label) : Timeline.Column(timeline)
    {
        public override void DrawHeader(Vector2 topLeft)
        {
            var cursor = ImGui.GetCursorPos();
            ImGui.SetCursorScreenPos(topLeft + new Vector2(0, -Timeline.TopMargin * 0.5f));
            M3Text.Draw(label, M3TextStyle.Label);
            ImGui.SetCursorPos(cursor);
        }

        public override void Draw()
        {
            var trackMin = Timeline.ColumnCoordsToScreenCoords(0, Timeline.MinVisibleTime);
            var trackMax = Timeline.ColumnCoordsToScreenCoords(2, Timeline.MaxVisibleTime);
            ImGui.GetWindowDrawList().AddRectFilled(trackMin, trackMax, M3.U32(M3.Scheme.OutlineVariant));
        }
    }

    private readonly Timeline _timeline = new();
    private readonly string _encounterName;
    private readonly List<string> _jobs = [];

    public PlanPartyWindow(PlanDatabase db, Plan current, StateMachine sm) : base($"小队计划：{current.Encounter.Name}###partyplans{current.Encounter.FullName}", true, new(1200, 900))
    {
        var info = BossModuleRegistry.FindByType(current.Encounter);
        _encounterName = info is { NameID: not 0 } ? ModuleViewer.BNpcName(info.NameID) : current.Encounter.Name;

        var tree = new StateMachineTree(sm);
        tree.ApplyTimings(current.PhaseDurations);
        var branches = new List<int>(new int[tree.Phases.Count]);
        _timeline.Columns.Add(new ColumnStateMachineBranch(_timeline, tree, branches) { TextDisplay = ColumnStateMachine.NodeTextDisplay.Name, DrawUnnamedNodes = false, ShowPhaseLabels = true });

        foreach (var job in PlanFactory.Jobs)
        {
            Plan? plan = null;
            if (job == current.Class)
            {
                plan = current;
            }
            else if (db.Plans.TryGetValue(current.Encounter, out var perClass) && perClass.TryGetValue(job, out var list) && list.Plans.Count > 0)
            {
                plan = list.Plans[list.SelectedIndex >= 0 ? list.SelectedIndex : 0];
            }
            if (plan == null)
            {
                continue;
            }

            _timeline.Columns.Add(new ColumnJobLabel(_timeline, $"{job}: {plan.Name}") { Width = 6 });
            var columns = _timeline.Columns.Add(new CooldownPlannerColumns(plan.MakeClone(), _timeline, tree, branches, false, [], default, readOnly: true));
            columns.HideEmptyTracks();
            _jobs.Add(job.ToString());
        }

        _timeline.MinTime = -30;
        _timeline.MaxTime = tree.TotalMaxTime;
    }

    public override void Draw()
    {
        M3Text.Draw($"{_encounterName} 的小队计划", M3TextStyle.Heading);
        M3Text.Draw("按当前编辑的计划所设的阶段时长，显示各职业已启用的计划（或第一个计划）。空轨道已隐藏，仅供查看。", M3TextStyle.Muted, true);
        ImGui.Dummy(new(0, M3.Space2));

        if (_jobs.Count <= 1)
        {
            M3Widgets.Banner("##alone", "其他职业尚无此战斗的计划，可在“冷却计划”页面创建。", M3Severity.Info, FontAwesomeIcon.InfoCircle);
            ImGui.Dummy(new(0, M3.Space1));
        }

        using var child = ImRaii.Child("##timeline", -Vector2.One, false, ImGuiWindowFlags.HorizontalScrollbar);
        if (child)
        {
            _timeline.Draw();
        }
    }
}
