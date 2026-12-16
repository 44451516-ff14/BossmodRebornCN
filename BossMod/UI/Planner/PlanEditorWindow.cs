using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using RebornMaterial;
using System.IO;
using System.Threading;

namespace BossMod.RebornUI;

public sealed class PlanEditorWindow : RebornPanelWindow
{
    private sealed class LoadProgress
    {
        public float Value;
    }

    private static readonly M3Tab[] _tabs =
    [
        new("时间轴", FontAwesomeIcon.Stream, Tooltip: "在战斗时间轴上拖动技能来调整使用时机"),
        new("机制表", FontAwesomeIcon.Table, Tooltip: "每行对应一个机制，每列对应一个技能。点击单元格即可添加或移除技能")
    ];
    private static readonly string[] _executorLabels = ["自动", "BossMod", "Rotation Solver Reborn"];
    private static readonly M3DialogAction[] _deleteActions = [new("取消"), new("删除", M3ButtonStyle.Danger, FontAwesomeIcon.Trash)];
    private static readonly M3DialogAction[] _closeActions = [new("取消"), new("放弃更改", M3ButtonStyle.Danger, FontAwesomeIcon.Trash), new("保存并关闭", M3ButtonStyle.Filled, FontAwesomeIcon.Save)];
    private static readonly WindowSizeConstraints _constraints = new() { MinimumSize = new(900, 500), MaximumSize = new(10000, 10000) };

    private readonly PlanDatabase _db;
    private Plan _original;
    private readonly StateMachine _stateMachine;
    private readonly Timeline _timeline = new();
    private readonly ColumnStateMachineBranch _colStates;
    private readonly CooldownPlannerColumns _planner;
    private readonly PlanSheetView _sheet;
    private readonly BossModuleRegistry.Info? _info;
    private readonly string _encounterName;
    private readonly LoadProgress _replayProgress = new();
    private Task<Replay>? _replayLoad;
    private CancellationTokenSource? _replayCancel;
    private string _replayFile = "";
    private Replay.Encounter? _replayEncounter;
    private List<FileInfo>? _replayFiles;
    private string _status = "";
    private M3Severity _statusSeverity;
    private int _tab;
    private bool _helpExpanded;
    private StateMachineTree.Node? _quickAddNode;
    private bool _openQuickAdd;
    private bool _openDelete;
    private bool _openClose;

    public PlanEditorWindow(PlanDatabase db, Plan plan, StateMachine sm) : base($"冷却计划###planeditor{plan.Guid}", "BMR - Cooldown Plan Editor", new(1400, 900), _constraints, true)
    {
        _db = db;
        _original = plan;
        _stateMachine = sm;
        _info = BossModuleRegistry.FindByType(plan.Encounter);
        _encounterName = _info is { NameID: not 0 } ? ModuleViewer.BNpcName(_info.NameID) : plan.Encounter.Name;

        var tree = new StateMachineTree(sm);
        var phaseBranches = new List<int>(new int[tree.Phases.Count]);
        _colStates = _timeline.Columns.Add(new ColumnStateMachineBranch(_timeline, tree, phaseBranches) { TextDisplay = ColumnStateMachine.NodeTextDisplay.Name, DrawUnnamedNodes = false, ShowPhaseLabels = true });
        _planner = _timeline.Columns.Add(new CooldownPlannerColumns(plan.MakeClone(), _timeline, tree, phaseBranches, true, [], default));
        _colStates.NodeIssue = _planner.NodeIssue;
        _colStates.NodeClicked = RequestQuickAdd;
        _sheet = new(db, _planner, RequestQuickAdd);

        _timeline.MinTime = -30;
        _timeline.MaxTime = tree.TotalMaxTime;
    }

    protected override void Dispose(bool disposing)
    {
        _replayCancel?.Cancel();
        base.Dispose(disposing);
    }

    protected override string Title => $"冷却计划：{(_planner.Plan.Name.Length > 0 ? _planner.Plan.Name : "未命名计划")}";

    protected override (string Text, Vector4? Color) Status
        => ($"{_encounterName} - {_planner.Plan.Class} - {_planner.Plan.Level} 级{(_planner.Modified ? " - 有未保存的更改" : "")}", _planner.Modified ? M3.Scheme.Warning : null);

    protected override void OnCloseRequested()
    {
        if (_planner.Modified)
        {
            _openClose = true;
            Restore();
            return;
        }
        base.OnCloseRequested();
    }

    public override void PreOpenCheck()
    {
        RespectCloseHotkey = !_planner.Modified;
        WindowName = $"冷却计划：{_planner.Plan.Name} - {_encounterName} ({_planner.Plan.Class}){(_planner.Modified ? " *" : "")}###planeditor{_original.Guid}";
    }

    protected override void DrawContents()
    {
        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            _planner.HandleShortcuts(_tab == 1 ? () => _sheet.HoveredPressTime : null);
        }
        UpdateReplayLoad();

        DrawActions();
        DrawStatus();

        var clicked = M3Navigation.Tabs("##views", _tabs, _tab);
        if (clicked >= 0)
        {
            _tab = clicked;
        }
        ImGui.Dummy(new(0, M3.Space1));

        var inspectorWidth = 400 * M3.Scale;
        var avail = ImGui.GetContentRegionAvail();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        using (var child = ImRaii.Child("##main", new(MathF.Max(100, avail.X - inspectorWidth - spacing), avail.Y), false, _tab == 1 ? ImGuiWindowFlags.None : ImGuiWindowFlags.HorizontalScrollbar))
        {
            if (child)
            {
                DrawMainView();
            }
        }
        ImGui.SameLine(0, spacing);
        using (var child = ImRaii.Child("##inspector", new(inspectorWidth, avail.Y)))
        {
            if (child)
            {
                DrawInspector();
            }
        }

        DrawQuickAddMenu();
        DrawDeleteDialog();
        DrawCloseDialog();
    }

    private void DrawCloseDialog()
    {
        if (_openClose)
        {
            M3Dialog.Open("##confirmclose");
            _openClose = false;
        }
        using var dialog = M3Dialog.Begin("##confirmclose", "不保存就关闭？", $"“{_planner.Plan.Name}”有尚未保存的更改。", FontAwesomeIcon.ExclamationTriangle, 420f);
        if (!dialog.IsOpen)
        {
            return;
        }
        switch (M3Dialog.Actions(_closeActions))
        {
            case 1:
                IsOpen = false;
                break;
            case 2:
                Save();
                IsOpen = false;
                break;
        }
    }

    private void DrawActions()
    {
        if (M3Widgets.Button("##save", "保存", M3ButtonStyle.Filled, FontAwesomeIcon.Save, enabled: _planner.Modified, tooltip: "保存计划，下次战斗开始时生效"))
        {
            Save();
        }
        ImGui.SameLine();
        if (M3Widgets.Button("##revert", "还原", M3ButtonStyle.Text, FontAwesomeIcon.UndoAlt, enabled: _planner.Modified, tooltip: "放弃自上次保存以来的所有更改"))
        {
            _planner.Reset(_original.MakeClone());
        }
        ImGui.SameLine();
        if (M3Widgets.IconButton("##undo", FontAwesomeIcon.Undo, "撤销 (Ctrl+Z)", enabled: _planner.CanUndo))
        {
            _planner.Undo();
        }
        ImGui.SameLine();
        if (M3Widgets.IconButton("##redo", FontAwesomeIcon.Redo, "重做 (Ctrl+Y)", enabled: _planner.CanRedo))
        {
            _planner.Redo();
        }

        ImGui.SameLine(0, M3.Space3);
        if (M3Widgets.Button("##starter", "自动补充减伤", M3ButtonStyle.Tonal, FontAwesomeIcon.Magic, tooltip: "为尚未覆盖的全屏攻击安排本职业的减伤技能，坦克还会为死刑安排减伤"))
        {
            var added = _planner.AddStarterEntries();
            SetStatus(added > 0 ? $"已为尚未覆盖的全屏攻击和死刑安排 {added} 次减伤" : "没有可添加的减伤：本职业能减伤的机制均已覆盖，或本职业没有减伤轨道", added > 0 ? M3Severity.Success : M3Severity.Info);
        }
        ImGui.SameLine();
        if (M3Widgets.Button("##replay", "对比回放", M3ButtonStyle.Tonal, FontAwesomeIcon.History, tooltip: "在计划旁显示你在该次战斗中实际使用的技能"))
        {
            _replayFiles = null;
            M3Menu.Open("##replays");
        }
        DrawReplayMenu();
        ImGui.SameLine();
        if (M3Widgets.Button("##replaytimings", "使用回放时间", M3ButtonStyle.Outlined, FontAwesomeIcon.Stopwatch, enabled: _replayEncounter != null, tooltip: _replayEncounter != null ? "将各阶段时长调整为与已加载的回放一致" : "请先加载回放"))
        {
            ApplyReplayTimings();
        }
        ImGui.SameLine();
        if (M3Widgets.Button("##party", "小队视图", M3ButtonStyle.Outlined, FontAwesomeIcon.Users, tooltip: "在时间轴上并排显示各职业在本场战斗中启用的计划（只读）"))
        {
            _ = new PlanPartyWindow(_db, _planner.Plan.MakeClone(), _stateMachine);
        }

        ImGui.SameLine(0, M3.Space3);
        if (M3Widgets.Button("##tracks", "轨道", M3ButtonStyle.Outlined, FontAwesomeIcon.LayerGroup, tooltip: "添加或移除在本计划中显示轨道的模块"))
        {
            M3Menu.Open("##modules");
        }
        DrawModulesMenu();
        ImGui.SameLine();
        if (M3Widgets.Button("##columns", "列", M3ButtonStyle.Outlined, FontAwesomeIcon.Columns, tooltip: "显示或隐藏时间轴上的单条轨道"))
        {
            M3Menu.Open("##columns");
        }
        DrawColumnsMenu();

        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight()));
        if (M3Widgets.IconButton("##more", FontAwesomeIcon.EllipsisV, "分享、导入或删除"))
        {
            M3Menu.Open("##more");
        }
        DrawMoreMenu();
    }

    private void DrawStatus()
    {
        ImGui.Dummy(new(0, M3.Space1));
        if (_planner.UncoveredCount == 0 && _planner.IssueCount == 0)
        {
            M3Widgets.Pill("##ok", "未发现问题", M3.Scheme.Success, FontAwesomeIcon.CheckCircle);
        }
        else
        {
            if (_planner.UncoveredCount > 0)
            {
                M3Widgets.Pill("##uncovered", $"{_planner.UncoveredCount} 个机制没有减伤", M3.Scheme.Error, FontAwesomeIcon.ExclamationCircle, "未安排减伤的全屏攻击（坦克还包括死刑），在时间轴上以红圈标记，在表格中显示为“无”");
            }
            if (_planner.IssueCount > 0)
            {
                if (_planner.UncoveredCount > 0)
                {
                    ImGui.SameLine();
                }
                M3Widgets.Pill("##issues", $"{_planner.IssueCount} 个条目有警告", M3.Scheme.Warning, FontAwesomeIcon.ExclamationTriangle, "使用时冷却尚未结束或等级要求高于计划等级的技能，以红色边框标记");
            }
        }

        if (_replayLoad != null)
        {
            ImGui.SameLine(0, M3.Space3);
            ImGui.AlignTextToFramePadding();
            M3Text.Draw($"正在加载 {_replayFile}…", M3TextStyle.Muted);
            ImGui.SameLine();
            M3Widgets.LinearProgress(new(160 * M3.Scale, 4 * M3.Scale), _replayProgress.Value);
        }
        else if (_status.Length > 0)
        {
            ImGui.SameLine(0, M3.Space3);
            ImGui.AlignTextToFramePadding();
            M3Text.Draw(_status, _statusSeverity switch
            {
                M3Severity.Error => M3TextStyle.Error,
                M3Severity.Warning => M3TextStyle.Warning,
                M3Severity.Success => M3TextStyle.Success,
                _ => M3TextStyle.Muted
            });
        }
        ImGui.Dummy(new(0, M3.Space1));
    }

    private void SetStatus(string text, M3Severity severity = M3Severity.Info)
    {
        _status = text;
        _statusSeverity = severity;
    }

    private void DrawMainView()
    {
        if (_tab == 1)
        {
            _sheet.Draw();
            return;
        }
        _timeline.MaxTime = _colStates.Tree.TotalMaxTime;
        _timeline.Draw();
    }

    private void DrawInspector()
    {
        using (var card = M3Card.Begin("selection", "所选条目", FontAwesomeIcon.MousePointer, M3.Scheme.Primary))
        {
            DrawSelection();
        }
        using (var card = M3Card.Begin("plan", "计划", FontAwesomeIcon.ClipboardList, M3.Scheme.Secondary))
        {
            DrawPlanSettings();
        }
        using (var card = M3Card.Begin("phases", "阶段", FontAwesomeIcon.ListOl, M3.Scheme.Tertiary, subtitle: "各阶段预计时长及要显示的机制顺序"))
        {
            DrawPhases();
        }
        using (var card = M3ExpandableCard.Begin("help", "编辑器使用说明", ref _helpExpanded, FontAwesomeIcon.QuestionCircle))
        {
            if (card.Expanded)
            {
                DrawHelp();
            }
        }
    }

    private void DrawSelection()
    {
        var selection = _planner.Selection;
        if (selection.Count == 0)
        {
            M3Text.Draw("点击条目进行编辑，在轨道上拖动以新建条目，或点击机制为其添加技能。", M3TextStyle.Muted, true);
            return;
        }

        if (selection.Count > 1)
        {
            M3Text.Draw($"已选择 {selection.Count} 个条目", M3TextStyle.Title);
            ImGui.Dummy(new(0, M3.Space1));
            if (M3Widgets.Button("##dupmany", "创建副本", M3ButtonStyle.Tonal, FontAwesomeIcon.Copy))
            {
                _planner.DuplicateSelection();
            }
            ImGui.SameLine();
            if (M3Widgets.Button("##disablemany", "禁用", M3ButtonStyle.Outlined, FontAwesomeIcon.EyeSlash))
            {
                _planner.SetSelectionDisabled(true);
            }
            ImGui.SameLine();
            if (M3Widgets.Button("##enablemany", "启用", M3ButtonStyle.Outlined, FontAwesomeIcon.Eye))
            {
                _planner.SetSelectionDisabled(false);
            }
            ImGui.SameLine();
            if (M3Widgets.Button("##deletemany", "删除", M3ButtonStyle.Danger, FontAwesomeIcon.Trash))
            {
                _planner.DeleteSelection();
            }
            return;
        }

        var (track, element) = selection[0];
        M3Text.Draw(track.Describe(element), M3TextStyle.Title);
        if (element.Issue != null)
        {
            M3Text.Draw(element.Issue, M3TextStyle.Warning, true);
        }
        ImGui.Dummy(new(0, M3.Space1));
        PlanEntryEditor.Draw(track, element);
        ImGui.Dummy(new(0, M3.Space1));
        if (M3Widgets.Button("##dup", "创建副本", M3ButtonStyle.Tonal, FontAwesomeIcon.Copy, tooltip: "Ctrl+D"))
        {
            _planner.DuplicateSelection();
        }
        ImGui.SameLine();
        if (M3Widgets.Button("##delete", "删除", M3ButtonStyle.Danger, FontAwesomeIcon.Trash, tooltip: "Delete 键"))
        {
            _planner.DeleteSelection();
        }
    }

    private void DrawPlanSettings()
    {
        var plan = _planner.Plan;
        var width = ImGui.GetContentRegionAvail().X;
        M3Text.Draw("名称", M3TextStyle.Label);
        if (M3TextField.Draw("##name", "计划名称", ref plan.Name, width))
        {
            _planner.NotifyPlanChanged();
        }

        ImGui.Dummy(new(0, M3.Space1));
        M3Text.Draw("由谁执行计划中的技能", M3TextStyle.Label);
        ImGui.SameLine();
        M3Widgets.HelpMarker("计划中的技能只能由一个插件执行。\n自动：Rotation Solver Reborn 开启自动循环时由它执行，否则由 BossMod 执行。\nBossMod：由 BossMod 执行，且不通知 Rotation Solver Reborn。\nRotation Solver Reborn：BossMod 仅通过 IPC 发送计划，不自行执行技能。");
        var executor = (int)plan.Executor;
        if (M3Widgets.Combo("##executor", ref executor, _executorLabels, width))
        {
            plan.Executor = (PlanExecutor)executor;
            _planner.NotifyPlanChanged();
        }
    }

    private void DrawPhases()
    {
        var tree = _planner.Tree;
        var fieldWidth = M3Widgets.NumberFieldWidth("0000.0", true, "s");
        for (var i = 0; i < tree.Phases.Count; ++i)
        {
            var phase = tree.Phases[i];
            using var id = ImRaii.PushId(i);
            ImGui.AlignTextToFramePadding();
            M3Text.Draw(phase.Name.Length > 0 ? phase.Name : $"阶段 {i + 1}");
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionAvail().X + ImGui.GetCursorPosX() - fieldWidth));
            var duration = phase.Duration;
            if (M3Widgets.NumberField("##duration", ref duration, fieldWidth, 1f, 0f, phase.MaxTime, "%.1f", "s"))
            {
                _planner.SetPhaseDuration(i, duration);
            }

            var branches = phase.StartingNode.NumBranches;
            if (branches > 1)
            {
                var segments = new M3Segment[branches];
                for (var b = 0; b < branches; ++b)
                {
                    segments[b] = new($"顺序 {(char)('A' + b)}", Tooltip: "本阶段有多种机制顺序，请选择要显示的顺序");
                }
                var picked = M3Widgets.SegmentedButtons("##branch", segments, _planner.PhaseBranches[i], ImGui.GetContentRegionAvail().X);
                if (picked >= 0 && picked != _planner.PhaseBranches[i])
                {
                    _planner.SetPhaseBranch(i, picked);
                }
            }
        }
    }

    private static void DrawHelp()
    {
        M3Text.Bullet("点击机制，在机制发生前添加技能。");
        M3Text.Bullet("时间轴：在轨道上拖动以新建条目。拖动条目可移动它，默认吸附到机制，按住 Alt 可自由放置。拖动下边缘可调整执行窗口的长度。");
        M3Text.Bullet("点击选中条目，按住 Ctrl 点击可多选。右键禁用条目，按住 Shift 右键点击可删除。");
        M3Text.Bullet("Ctrl+Z / Ctrl+Y 撤销和重做，Ctrl+C / Ctrl+V 复制并在鼠标处粘贴，Ctrl+D 创建副本，Delete 删除所选条目。");
        M3Text.Bullet("机制表：圆点表示为该机制使用技能，横线表示先前使用的技能仍在生效，灰色单元格表示技能仍在冷却。点击单元格添加或移除技能，按住 Ctrl 点击可选中，右键查看更多选项。Ctrl+V 可在鼠标指向的机制前粘贴。");
        M3Text.Bullet("橙色角标表示 Rotation Solver Reborn 无法读取的条目，仅在由 BossMod 执行计划时生效。");
    }

    private void RequestQuickAdd(StateMachineTree.Node node)
    {
        _quickAddNode = node;
        _openQuickAdd = true;
    }

    private void DrawQuickAddMenu()
    {
        if (_openQuickAdd)
        {
            M3Menu.Open("##quickadd");
            _openQuickAdd = false;
        }
        using var menu = M3Menu.Begin("##quickadd");
        if (!menu.IsOpen || _quickAddNode == null)
        {
            return;
        }

        var node = _quickAddNode;
        var hit = _planner.Tree.Phases[node.PhaseID].StartTime + node.Time;
        var name = node.State.Name.Length > 0 ? node.State.Name : $"状态 {node.State.ID:X}";
        M3Menu.Heading($"在 {hit:f1} 秒的“{name}”{ColumnStateMachine.HintTags(node.State.EndHint)} 前");

        var anySuggested = false;
        foreach (var cols in _planner.StrategyColumns)
        {
            foreach (var col in cols)
            {
                for (var oi = 1; oi < col.Config.Options.Count; ++oi)
                {
                    var opt = col.Config.Options[oi];
                    if (col.Level < opt.MinLevel || col.Level > opt.MaxLevel || !MitigationCatalog.Covers(MitigationCatalog.Classify(col.Config, oi), node.State.EndHint, _planner.Plan.Class))
                    {
                        continue;
                    }
                    anySuggested = true;
                    if (M3Menu.Item($"##s{col.GetHashCode()}_{oi}", $"{col.Config.UIName}: {opt.UIName}", FontAwesomeIcon.ShieldAlt))
                    {
                        _planner.AddForMechanic(col, oi, node);
                    }
                }
            }
        }
        if (!anySuggested)
        {
            M3Text.Draw("此机制暂无减伤建议", M3TextStyle.Faint);
        }

        M3Menu.Divider();
        var modules = _planner.StrategyColumns;
        for (var mi = 0; mi < modules.Count; ++mi)
        {
            if (modules[mi].Count == 0)
            {
                continue;
            }
            using var sub = M3Menu.BeginSub($"##m{mi}", _planner.ModuleName(mi));
            if (!sub.IsOpen)
            {
                continue;
            }
            foreach (var col in modules[mi])
            {
                for (var oi = 1; oi < col.Config.Options.Count; ++oi)
                {
                    var opt = col.Config.Options[oi];
                    if (col.Level >= opt.MinLevel && col.Level <= opt.MaxLevel && M3Menu.Item($"##a{col.GetHashCode()}_{oi}", $"{col.Config.UIName}: {opt.UIName}"))
                    {
                        _planner.AddForMechanic(col, oi, node);
                    }
                }
            }
        }
    }

    private void DrawModulesMenu()
    {
        using var menu = M3Menu.Begin("##modules");
        if (!menu.IsOpen)
        {
            return;
        }

        var plan = _planner.Plan;
        Action? post = null;
        M3Menu.Heading("本计划中的模块（按住 Shift 移除）");
        var shift = ImGui.GetIO().KeyShift;
        for (var i = 0; i < plan.Modules.Count; ++i)
        {
            var m = plan.Modules[i];
            using var id = ImRaii.PushId(i);
            var index = i;
            var canUp = i > 0 && plan.Modules[i - 1].Definition.Order == m.Definition.Order;
            var canDown = i < plan.Modules.Count - 1 && plan.Modules[i + 1].Definition.Order == m.Definition.Order;
            if (M3Widgets.IconButton("##up", FontAwesomeIcon.ArrowUp, "上移", enabled: canUp))
            {
                post += () => _planner.SwapModules(index, false);
            }
            ImGui.SameLine();
            if (M3Widgets.IconButton("##down", FontAwesomeIcon.ArrowDown, "下移", enabled: canDown))
            {
                post += () => _planner.SwapModules(index, true);
            }
            ImGui.SameLine();
            var added = true;
            if (M3Widgets.LabeledCheckbox(m.Definition.DisplayName, ref added, shift, tooltip: shift ? null : "按住 Shift 移除") && !added)
            {
                post += () => _planner.RemoveModule(index);
            }
            DescribeOnHover(m.Type, m.Definition);
        }

        M3Menu.Divider();
        M3Menu.Heading("可用模块");
        foreach (var (mt, m) in RotationModuleRegistry.Modules)
        {
            if (m.Definition.RelatedBossModule != null && m.Definition.RelatedBossModule != plan.Encounter || !m.Definition.Classes[(int)plan.Class] || plan.Modules.Exists(pm => pm.Type == mt))
            {
                continue;
            }
            var added = false;
            var type = mt;
            var entry = m;
            if (M3Widgets.LabeledCheckbox(m.Definition.DisplayName, ref added) && added)
            {
                post += () => _planner.AddModule(type, entry);
            }
            DescribeOnHover(mt, m.Definition);
        }
        post?.Invoke();
    }

    private static void DescribeOnHover(Type type, RotationModuleDefinition definition)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            return;
        }
        using var tooltip = ImRaii.Tooltip();
        if (tooltip.Alive)
        {
            UIRotationModule.DescribeModule(type, definition);
        }
    }

    private void DrawColumnsMenu()
    {
        using var menu = M3Menu.Begin("##columns");
        if (!menu.IsOpen)
        {
            return;
        }
        var modules = _planner.StrategyColumns;
        for (var mi = 0; mi < modules.Count; ++mi)
        {
            using var sub = M3Menu.BeginSub($"##c{mi}", _planner.ModuleName(mi));
            if (!sub.IsOpen)
            {
                continue;
            }
            foreach (var col in modules[mi])
            {
                var visible = CooldownPlannerColumns.IsTrackVisible(col);
                if (M3Widgets.LabeledCheckbox(col.Name, ref visible))
                {
                    _planner.SetTrackVisible(col, visible);
                }
            }
        }
    }

    private void DrawMoreMenu()
    {
        using var menu = M3Menu.Begin("##more");
        if (!menu.IsOpen)
        {
            return;
        }
        if (M3Menu.Item("##share", "复制分享码", FontAwesomeIcon.ShareAlt, tooltip: "其他玩家可以在“冷却计划”页面导入此分享码"))
        {
            ImGui.SetClipboardText(PlanShare.Encode(_planner.Plan));
            SetStatus("已将分享码复制到剪贴板", M3Severity.Success);
        }
        if (M3Menu.Item("##json", "复制 JSON", FontAwesomeIcon.Code))
        {
            ImGui.SetClipboardText(PlanShare.EncodeJson(_planner.Plan));
            SetStatus("已将计划的 JSON 复制到剪贴板", M3Severity.Success);
        }
        if (M3Menu.Item("##paste", "从剪贴板替换", FontAwesomeIcon.Paste, tooltip: "使用剪贴板中的分享码或计划 JSON 替换本计划，可撤销"))
        {
            var error = _planner.ImportFromClipboard();
            SetStatus(error ?? "已用剪贴板中的计划替换本计划", error != null ? M3Severity.Error : M3Severity.Success);
        }
        M3Menu.Divider();
        if (M3Menu.Item("##deleteplan", "删除计划…", FontAwesomeIcon.Trash))
        {
            _openDelete = true;
        }
    }

    private void DrawDeleteDialog()
    {
        if (_openDelete)
        {
            M3Dialog.Open("##confirmdelete");
            _openDelete = false;
        }
        using var dialog = M3Dialog.Begin("##confirmdelete", "删除此计划？", $"将从计划库中删除 {_original.Class} 的“{_original.Name}”。此操作无法撤销。", FontAwesomeIcon.Trash);
        if (!dialog.IsOpen)
        {
            return;
        }
        if (M3Dialog.Actions(_deleteActions) == 1)
        {
            _db.ModifyPlan(_original, null);
            IsOpen = false;
        }
    }

    private void DrawReplayMenu()
    {
        using var menu = M3Menu.Begin("##replays");
        if (!menu.IsOpen)
        {
            return;
        }
        var dir = UIPlanDatabaseEditor.ReplayDirectory;
        if (dir == null || !dir.Exists)
        {
            M3Text.Draw("回放文件夹不存在。请先录制一次该战斗。", M3TextStyle.Muted);
            return;
        }
        if (_replayFiles == null)
        {
            List<FileInfo> files = [.. dir.EnumerateFiles("*.log", new EnumerationOptions { RecurseSubdirectories = true })];
            files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            if (files.Count > 40)
            {
                files.RemoveRange(40, files.Count - 40);
            }
            _replayFiles = files;
        }
        if (_replayFiles.Count == 0)
        {
            M3Text.Draw("未找到回放。请先录制一次该战斗。", M3TextStyle.Muted);
            return;
        }
        M3Menu.Heading("最近的回放");
        for (var i = 0; i < _replayFiles.Count; ++i)
        {
            var file = _replayFiles[i];
            if (M3Menu.Item($"##r{i}", Path.GetRelativePath(dir.FullName, file.FullName), FontAwesomeIcon.FileAlt, shortcut: file.LastWriteTime.ToString("g")))
            {
                StartReplayLoad(file);
            }
        }
    }

    private void StartReplayLoad(FileInfo file)
    {
        _replayCancel?.Cancel();
        _replayCancel = new();
        var token = _replayCancel.Token;
        _replayProgress.Value = 0;
        _replayFile = file.Name;
        var progress = _replayProgress;
        _replayLoad = Task.Run(() => ReplayParserLog.Parse(file.FullName, ref progress.Value, token), token);
    }

    private void UpdateReplayLoad()
    {
        if (_replayLoad is not { IsCompleted: true } task)
        {
            return;
        }
        _replayLoad = null;
        if (!task.IsCompletedSuccessfully)
        {
            SetStatus($"无法加载 {_replayFile}", M3Severity.Error);
            return;
        }

        var replay = task.Result;
        Replay.Encounter? best = null;
        Replay.Participant? player = null;
        foreach (var enc in replay.Encounters)
        {
            if (enc.OID != _info?.PrimaryActorOID)
            {
                continue;
            }
            foreach (var (p, cls, _) in enc.PartyMembers)
            {
                if (cls == _planner.Plan.Class && (best == null || enc.Time.Duration > best.Time.Duration))
                {
                    best = enc;
                    player = p;
                }
            }
        }

        if (best == null || player == null)
        {
            SetStatus($"{_replayFile} 中没有 {_planner.Plan.Class} 参与本场战斗的记录", M3Severity.Warning);
            return;
        }

        _replayEncounter = best;
        List<Replay.Action> actions = [];
        foreach (var a in replay.EncounterActions(best))
        {
            if (a.Source == player)
            {
                actions.Add(a);
            }
        }
        _planner.SetComparison(actions, best.Time.Start);
        SetStatus($"正在显示你在 {_replayFile} 中一场持续 {best.Time.Duration:f0} 秒的战斗中使用的技能（时间轴上的白点）", M3Severity.Success);
    }

    private void ApplyReplayTimings()
    {
        if (_replayEncounter == null)
        {
            return;
        }
        var durations = new List<float>(_colStates.Tree.Phases.Count);
        foreach (var p in _colStates.Tree.Phases)
        {
            durations.Add(p.Duration);
        }
        var phaseStart = _replayEncounter.Time.Start;
        List<Replay.EncounterPhase> phases = [.. _replayEncounter.Phases];
        phases.Sort((a, b) => a.ID.CompareTo(b.ID));
        foreach (var phase in phases)
        {
            if (phase.ID >= 0 && phase.ID < durations.Count)
            {
                durations[phase.ID] = (float)(phase.Exit - phaseStart).TotalSeconds;
            }
            phaseStart = phase.Exit;
        }
        _planner.ApplyPhaseDurations(durations);
        SetStatus("已将各阶段时长与回放同步", M3Severity.Success);
    }

    private void Save()
    {
        var newPlan = _planner.Plan.MakeClone();
        var stillStored = _db.GetPlans(_original.Encounter, _original.Class).Plans.Contains(_original);
        _db.ModifyPlan(stillStored ? _original : null, newPlan);
        _original = newPlan;
        _planner.Modified = false;
        SetStatus($"已保存“{newPlan.Name}”", M3Severity.Success);
    }
}
