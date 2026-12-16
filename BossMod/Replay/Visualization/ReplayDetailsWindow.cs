using BossMod.Autorotation;
using BossMod.RebornUI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using RebornMaterial;
using System.Diagnostics;
using System.IO;

namespace BossMod.Replays.Visualization;

sealed class ReplayDetailsWindow : RebornPanelWindow
{
    private enum TimelineKind : byte
    {
        Pull,
        PullKill,
        State,
        StateLate,
        StateEarly,
        Cast,
        Error,
        Death,
        Marker,
        Tether,
        Icon,
        MapEffect,
        Director,
        Component
    }

    [Flags]
    private enum TimelineLanes
    {
        None = 0,
        Pulls = 1 << 0,
        States = 1 << 1,
        BossCasts = 1 << 2,
        OtherCasts = 1 << 3,
        Problems = 1 << 4,
        Markers = 1 << 5,
        Tethers = 1 << 6,
        Icons = 1 << 7,
        Environment = 1 << 8,
        Components = 1 << 9
    }

    private static readonly (TimelineLanes Lane, string Label, FontAwesomeIcon Icon)[] _laneOptions =
    [
        (TimelineLanes.Pulls, "战斗场次", FontAwesomeIcon.Flag),
        (TimelineLanes.States, "状态", FontAwesomeIcon.ProjectDiagram),
        (TimelineLanes.BossCasts, "首领读条", FontAwesomeIcon.Bolt),
        (TimelineLanes.OtherCasts, "其他读条", FontAwesomeIcon.Magic),
        (TimelineLanes.Problems, "问题", FontAwesomeIcon.ExclamationTriangle),
        (TimelineLanes.Markers, "标记", FontAwesomeIcon.MapPin),
        (TimelineLanes.Tethers, "连线", FontAwesomeIcon.Link),
        (TimelineLanes.Icons, "图标", FontAwesomeIcon.Star),
        (TimelineLanes.Environment, "地图效果与副本控制器", FontAwesomeIcon.Map),
        (TimelineLanes.Components, "组件", FontAwesomeIcon.PuzzlePiece)
    ];

    private static readonly M3Segment[] _moduleViews =
    [
        new("概览", FontAwesomeIcon.InfoCircle, "当前模块的状态、场地、错误和异常"),
        new("组件", FontAwesomeIcon.PuzzlePiece, "查看各组件的实时数据、检查字段，或在场地上隐藏组件"),
        new("历史", FontAwesomeIcon.History, "模块加载、启动、停止和卸载的时间，组件添加与移除的时间，场地变化和异常"),
        new("缺失枚举", FontAwesomeIcon.Code, "模块枚举中缺少的对象、技能、状态、图标和连线 ID")
    ];

    private const string ModuleKey = "##module";

    private static readonly M3Segment[] _eventViews =
    [
        new("时间轴", FontAwesomeIcon.Stream, "按时间顺序显示敌人和场地的所有事件，重复事件会合并"),
        new("原始数据", FontAwesomeIcon.Database, "以完整树状结构显示操作、服务器数据包、参与者和战斗详情")
    ];

    private readonly record struct TimelineEntry(double Start, double End, string Label, string Tooltip, TimelineKind Kind, DateTime Jump, Vector4 Color);

    private readonly record struct TimelinePhase(double Start, double End, string Label);

    private sealed record class EnumGaps(List<(string Enum, List<string> Lines, string Text)> Groups, int Total, string AllText);

    private const double CastFoldWindow = 0.35d;

    private const int MaxStackRows = 8;

    private const int MaxBossCastRows = 4;

    private static readonly TimeSpan MaxFrameStep = TimeSpan.FromSeconds(0.25d);

    private static readonly TimeSpan PFRebuildInterval = TimeSpan.FromSeconds(0.25d);

    private enum DeferUntil : byte
    {
        None,
        ScrubEnd,
        KeyRelease
    }

    private static readonly M3Tab[] _tabs =
    [
        new("模块", FontAwesomeIcon.Cubes, Tooltip: "当前模块的状态、场地、组件及本场战斗的错误"),
        new("小队", FontAwesomeIcon.Users, Tooltip: "各队员的位置、HP、目标、读条、状态和模块提示"),
        new("敌人", FontAwesomeIcon.Dragon, Tooltip: "模块跟踪的对象，按对象 ID 分组"),
        new("对象", FontAwesomeIcon.List, Tooltip: "此刻场景中的所有对象"),
        new("事件", FontAwesomeIcon.Stream, Tooltip: "原始操作、服务器数据包、读条、状态、连线、图标、地图效果和副本控制器更新"),
        new("自动移动", FontAwesomeIcon.Robot, Tooltip: "当前视角玩家的自动移动提示"),
        new("计划", FontAwesomeIcon.CalendarAlt, Tooltip: "选择并执行冷却计划"),
        new("分析", FontAwesomeIcon.ChartBar, Tooltip: "分析本日志中的技能、状态、图标、连线、场地边界等")
    ];

    private static readonly float[] _speeds = [0.1f, 0.25f, 0.5f, 1f, 2f, 5f, 10f];

    private static readonly M3Segment[] _speedSegments =
    [
        new("0.1x", Tooltip: "以 0.1 倍速播放"),
        new("0.25x", Tooltip: "以 0.25 倍速播放"),
        new("0.5x", Tooltip: "以 0.5 倍速播放"),
        new("1x", Tooltip: "以正常速度播放"),
        new("2x", Tooltip: "以 2 倍速播放"),
        new("5x", Tooltip: "以 5 倍速播放"),
        new("10x", Tooltip: "以 10 倍速播放")
    ];

    private static readonly M3WindowAction[] _windowActions =
    [
        new("##replay_split", FontAwesomeIcon.Cut, "以当前播放位置为界，将日志拆分为前后两份"),
        new("##replay_split_pull", FontAwesomeIcon.FileExport, "将当前播放位置所在的单场战斗另存为独立日志"),
        new("##replay_folder", FontAwesomeIcon.FolderOpen, "打开此日志所在的文件夹"),
        new("##replay_settings", FontAwesomeIcon.Cog, "打开设置")
    ];

    private const string ShortcutHelp = "空格：播放或暂停\n左 / 右方向键：上一帧或下一帧\nShift + 左 / 右：后退或前进 1 秒\nCtrl + 左 / 右：后退或前进 5 秒\nHome / End：本场战斗开始或结束\nPage Up / Page Down：上一次或下一次状态变化\nF：缩放时间轴以显示本场战斗\n长按后退键时，松开后才会跳转。\n\n时间轴：点击或拖动定位，滚轮缩放，按住 Shift 滚动或按住右键拖动平移，双击显示整份日志。按住 Ctrl 点击时间条跳至起点，点击标记跳至相应位置。向后拖动时，松开鼠标后生效。\n场地：按住 Ctrl 点击复制鼠标所在位置的世界坐标。";

    private static readonly M3Tab[] _workspaceTabs =
    [
        new("场地", FontAwesomeIcon.Map),
        new("检查器", FontAwesomeIcon.List)
    ];

    private static readonly string[] _replayActionLabels = ["在当前位置拆分日志", "保存本场战斗", "打开日志文件夹", "打开设置"];
    private static readonly WindowSizeConstraints _constraints = new() { MinimumSize = new(640f, 540f), MaximumSize = new(10000f, 10000f) };
    private static readonly ReplayManagementConfig _config = Service.Config.Get<ReplayManagementConfig>();

    private readonly ReplayPlayer _player;
    private readonly PlanDatabase _plans;
    private readonly AIHints _hints = new();
    private BossModuleManager _mgr;
    private ZoneModuleManager _zmm;
    private AIHintsBuilder _hintsBuilder;
    private PlanManager _rmm;
    private readonly DateTime _first;
    private readonly DateTime _last;
    private DateTime _curTime;
    private DateTime? _deferredSeek;
    private bool _deferScrub;
    private bool _deferKeys;
    private bool _scrubbing;
    private DateTime _prevFrame;
    private bool _playing;
    private int _speedIndex = 3;
    private float _azimuth;
    private bool _azimuthOverride = true;
    private int _povSlot = PartyState.PlayerSlot;
    private readonly PartyRolesConfig _roles = Service.Config.Get<PartyRolesConfig>();
    private bool _showMovementHints = true;
    private bool _showForcedMovement = true;
    private readonly EventList _events;
    private readonly Analysis.AnalysisManager _analysis;
    private int _tab;
    private string _actorFilter = "";
    private double _lastDrawMs;
    private int _workspaceTab;
    private bool _viewerSplitSavePending;

    private readonly M3Timeline _timeline = new() { MinSpan = 1 };
    private readonly List<TimelineEntry> _tlEntries = [];
    private readonly List<TimelinePhase> _tlPhases = [];
    private (int Start, int Count) _tlPulls;
    private (int Start, int Count) _tlStates;
    private (int Start, int Count) _tlBossCasts;
    private (int Start, int Count) _tlOtherCasts;
    private (int Start, int Count) _tlProblems;
    private (int Start, int Count) _tlMarkers;
    private (int Start, int Count) _tlTethers;
    private (int Start, int Count) _tlIcons;
    private (int Start, int Count) _tlEnvironment;
    private (double Start, double End)? _pendingFocus;
    private readonly EventFeed _feed;
    private int _eventsView;
    private int _moduleView;
    private string? _selectedComponent;
    private string? _menuComponent;
    private readonly HashSet<string> _hiddenComponents = [];
    private string? _soloComponent;
    private readonly ModulePass _pass;
    private readonly Dictionary<uint, Task<EnumGaps>> _enumGaps = [];
    private readonly System.Threading.CancellationTokenSource _cancel = new();
    private readonly List<string> _summary = [];
    private (int Start, int Count) _tlComponents;
    private string _tlBossCastsTooltip = "";
    private string _tlOtherCastsTooltip = "";
    private string _tlTethersTooltip = "";
    private string _tlComponentsTooltip = "";
    private readonly List<StateMachineWindow> _smWindows = [];
    private bool _componentsLaneBuilt;

    private readonly UITree _pfTree = new();
    private AIHintsVisualizer? _pfVisu;
    private readonly AIHints _pfHints = new();
    private bool _pfStale;
    private DateTime _pfBuiltAt;
    private float _pfCushion;
    private float _pfTargetRadius = 3;
    private Positional _pfPositional = Positional.Any;
    private volatile bool _exporting;
    private const double CheckpointInterval = 30d;
    private readonly List<ReplayPlayer.Checkpoint> _checkpoints = [];

    public DateTime CurrentTime
    {
        get => _curTime;
        set
        {
            ClearDeferredSeek();
            MoveTo(value);
        }
    }

    public ReplayDetailsWindow(Replay data, PlanDatabase plans, DateTime? initialTime) : base($"回放查看器###replay_{data.Path}", "BMR - Replay Viewer", new(1500f, 1000f), _constraints)
    {
        _player = new(data);
        _plans = plans;
        _mgr = new(_player.WorldState, quiet: true);
        _zmm = new(_player.WorldState);
        _hintsBuilder = new(_player.WorldState, _mgr, _zmm, null);
        _rmm = new(plans, _mgr, _hints);
        _first = data.Ops[0].Timestamp;
        _last = data.Ops[^1].Timestamp;
        _curTime = initialTime ?? _first;
        _prevFrame = DateTime.Now;
        _player.AdvanceTo(_curTime, OnFrameAdvanced);
        _events = new(data, Seek, plans, this);
        _feed = new(data);
        _pass = new(data);
        _analysis = new([data]);
        BuildTimeline();
        if (initialTime != null && EncounterAt(_curTime) is { } enc)
        {
            _pendingFocus = (Seconds(enc.Time.Start) - 5d, Seconds(enc.Time.End) + 5d);
        }
    }

    protected override void Dispose(bool disposing)
    {
        SaveViewerSplit();
        foreach (var w in _smWindows)
        {
            if (w.IsOpen)
            {
                w.IsOpen = false;
            }
        }
        _smWindows.Clear();
        _cancel.Cancel();
        _cancel.Dispose();
        _pass.Dispose();
        _feed.Dispose();
        _analysis.Dispose();
        _rmm.Dispose();
        _hintsBuilder.Dispose();
        _zmm.Dispose();
        _mgr.Dispose();
        base.Dispose(disposing);
    }

    public override void OnClose()
    {
        _playing = false;
        SaveViewerSplit();
        base.OnClose();
    }

    protected override string Title => Path.GetFileName(_player.Replay.Path);

    protected override M3WindowAction[] WindowActions => _windowActions;

    protected override (string Text, Vector4? Color) Status
    {
        get
        {
            var t = PlayheadTime;
            var pending = _deferredSeek != null ? " - 松开后跳转" : "";
            var enc = EncounterAt(t);
            if (enc == null)
            {
                return ($"日志进度 {FormatSpan(t - _first)} - 非战斗中 - 游戏版本 {_player.Replay.GameVersion}{pending}", null);
            }

            var errors = 0;
            for (var i = 0; i < enc.Errors.Count; ++i)
            {
                if (enc.Errors[i].Timestamp <= t)
                {
                    ++errors;
                }
            }

            var state = _deferredSeek == null ? _mgr.ActiveModule?.StateMachine.ActiveState : null;
            var text = $"{ModuleName(enc.OID)} - 第 {_player.Replay.Encounters.IndexOf(enc) + 1} 场 - {FormatSpan(t - enc.Time.Start)}{(state != null ? $" - {state.ID:X} '{state.Name}'" : "")}{(errors > 0 ? $" - {errors} 个错误" : "")}{pending}";
            return (text, errors > 0 ? M3.Scheme.Error : null);
        }
    }

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
                SplitLog();
                break;
            case 1:
                IsolateEncounter();
                break;
            case 2:
                OpenFolder();
                break;
            case 3:
                MaterialUI.OpenSettings();
                break;
        }
    }

    protected override void PreDrawFold()
    {
        base.PreDrawFold();
        if (_playing && IsMinimized)
        {
            _playing = false;
        }
        ApplyDeferredSeek();
        var now = DateTime.Now;
        if (_playing)
        {
            var elapsed = now - _prevFrame;
            if (elapsed > MaxFrameStep)
            {
                elapsed = MaxFrameStep;
            }
            var target = _curTime + elapsed * _speeds[_speedIndex];
            if (target >= _last)
            {
                target = _last;
                _playing = false;
            }
            MoveTo(target);
        }
        _prevFrame = now;
        BindStateMachineWindows();
    }

    protected override void DrawContents()
    {
        var io = ImGui.GetIO();
        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows | ImGuiFocusedFlags.NoPopupHierarchy)
            && !io.WantTextInput && !io.NavVisible && !ImGui.IsAnyItemActive())
        {
            HandleShortcuts();
        }

        if (!_azimuthOverride)
        {
            _azimuth = _mgr.WorldState.Client.CameraAzimuth.Deg;
        }

        _hintsBuilder.Update(_hints, _povSlot, false);
        _rmm.Update(0, false, false);

        using (M3Card.Begin("replay_transport"))
        {
            DrawTransport();
        }
        DrawTimeline();
        ImGui.Dummy(new(0f, M3.Space1));

        var scale = M3.Scale;
        var available = ImGui.GetContentRegionAvail();
        var workspaceHeight = MathF.Max(available.Y, 320f * scale);
        if (available.X >= 680f * scale + M3Splitter.HandleThickness)
        {
            var ratio = _config.ViewerSplit;
            using var split = M3Splitter.Begin("##replay_main", ref ratio, M3SplitLayout.Columns, 300f * scale, 380f * scale,
                size: new(0f, workspaceHeight), framed: true, resetRatio: 0.45f, scrollFirst: true, scrollSecond: false);
            if (split.Changed)
            {
                _config.ViewerSplit = ratio;
                _viewerSplitSavePending = true;
            }

            if (split)
            {
                DrawArenaPane();
            }

            if (M3Splitter.Next())
            {
                DrawSidePane();
            }
        }
        else
        {
            DrawCompactWorkspace(workspaceHeight);
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            SaveViewerSplit();
        }
    }

    private void DrawCompactWorkspace(float height)
    {
        var picked = M3Navigation.Tabs("##replay_workspace_tabs", _workspaceTabs, _workspaceTab);
        if (picked >= 0)
        {
            _workspaceTab = picked;
        }

        var flags = _workspaceTab == 0 ? ImGuiWindowFlags.None : ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        using var pane = ImRaii.Child("##replay_workspace", new(-1f, MathF.Max(240f * M3.Scale, height - ImGui.GetFrameHeightWithSpacing())), false, flags);
        if (!pane)
        {
            return;
        }

        if (_workspaceTab == 0)
        {
            DrawArenaPane();
        }
        else
        {
            DrawSidePane();
        }
    }

    private void SaveViewerSplit()
    {
        if (!_viewerSplitSavePending)
        {
            return;
        }

        _viewerSplitSavePending = false;
        _config.Modified.Fire();
    }

    private void HandleShortcuts()
    {
        var io = ImGui.GetIO();
        if (ImGui.IsKeyPressed(ImGuiKey.Space, false))
        {
            TogglePlay();
        }

        if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
        {
            if (io.KeyCtrl)
            {
                Rewind(5, DeferUntil.KeyRelease);
            }
            else if (io.KeyShift)
            {
                Rewind(1, DeferUntil.KeyRelease);
            }
            else
            {
                RewindPrevFrame(DeferUntil.KeyRelease);
            }
        }

        if (ImGui.IsKeyPressed(ImGuiKey.RightArrow))
        {
            if (io.KeyCtrl)
            {
                Forward(5, DeferUntil.KeyRelease);
            }
            else if (io.KeyShift)
            {
                Forward(1, DeferUntil.KeyRelease);
            }
            else
            {
                AdvanceNextFrame(DeferUntil.KeyRelease);
            }
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Home, false))
        {
            Seek(EncounterAt(PlayheadTime)?.Time.Start ?? _first);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.End, false))
        {
            Seek(EncounterAt(PlayheadTime)?.Time.End ?? _last);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.PageUp))
        {
            JumpState(-1, DeferUntil.KeyRelease);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.PageDown))
        {
            JumpState(1, DeferUntil.KeyRelease);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F, false))
        {
            FitToPull();
        }
    }

    private void DrawTransport()
    {
        var time = $"{FormatSpan(PlayheadTime - _first)} / {FormatSpan(_last - _first)}";
        if (_mgr.WorldState.Client.CountdownRemaining is { } countdown)
        {
            time += $"  ·  倒计时 {countdown:f1}";
        }

        M3Text.Draw(time, M3TextStyle.Muted, wrap: true);

        var flow = new M3Flow(M3.Space1);
        var size = M3Widgets.IconButtonSize;
        flow.Next(size);
        if (M3Widgets.IconButton("##rw5", FontAwesomeIcon.StepBackward, "后退 5 秒（Ctrl + 左）"))
        {
            Rewind(5);
        }
        flow.Next(size);
        if (M3Widgets.IconButton("##rw1", FontAwesomeIcon.Backward, "后退 1 秒（Shift + 左）"))
        {
            Rewind(1);
        }
        flow.Next(size);
        if (M3Widgets.IconButton("##prevframe", FontAwesomeIcon.ChevronLeft, "上一帧（左）"))
        {
            RewindPrevFrame();
        }
        if (ReplayManager.ActionButton(ref flow, "##play", _playing ? "暂停" : "播放", M3ButtonStyle.Filled,
                _playing ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play))
        {
            TogglePlay();
        }
        flow.Next(size);
        if (M3Widgets.IconButton("##nextframe", FontAwesomeIcon.ChevronRight, "下一帧（右）"))
        {
            AdvanceNextFrame();
        }
        flow.Next(size);
        if (M3Widgets.IconButton("##ff1", FontAwesomeIcon.Forward, "前进 1 秒（Shift + 右）"))
        {
            Forward(1);
        }
        flow.Next(size);
        if (M3Widgets.IconButton("##ff5", FontAwesomeIcon.StepForward, "前进 5 秒（Ctrl + 右）"))
        {
            Forward(5);
        }

        var speedWidth = MathF.Min(150f * M3.Scale, MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset));
        flow.Next(speedWidth);
        M3Widgets.Combo("##speed", ref _speedIndex, _speedSegments.Length, static i => $"速度：{_speedSegments[i].Label}",
            speedWidth, tooltip: "播放速度", itemTooltip: static i => _speedSegments[i].Tooltip);

        if (ReplayManager.ActionButton(ref flow, "##shortcuts", "快捷键", M3ButtonStyle.Text, FontAwesomeIcon.Keyboard))
        {
            M3Menu.Open("##shortcuts_menu");
        }

        using (var menu = M3Menu.Begin("##shortcuts_menu"))
        {
            if (menu.IsOpen)
            {
                using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + 360f * M3.Scale);
                M3Text.Draw(ShortcutHelp, wrap: true);
            }
        }

        if (ReplayManager.ActionButton(ref flow, "##lanes", "时间轴选项", M3ButtonStyle.Text, FontAwesomeIcon.LayerGroup))
        {
            M3Menu.Open("##lanes_menu");
        }

        using (var menu = M3Menu.Begin("##lanes_menu"))
        {
            if (menu.IsOpen)
            {
                if (M3Menu.Item("##fit_pull", "缩放到本场战斗", FontAwesomeIcon.Search))
                {
                    FitToPull();
                }

                if (M3Menu.Item("##previous_state", "上一次状态变化", FontAwesomeIcon.ChevronLeft))
                {
                    JumpState(-1, DeferUntil.None);
                }

                if (M3Menu.Item("##next_state", "下一次状态变化", FontAwesomeIcon.ChevronRight))
                {
                    JumpState(1, DeferUntil.None);
                }

                M3Menu.Divider();
                M3Menu.Heading("时间轴行");
                var lanes = (TimelineLanes)_config.ViewerLanes;
                foreach (var (lane, label, icon) in _laneOptions)
                {
                    if (M3Menu.Item($"##lane_{lane}", label, icon, selected: lanes.HasFlag(lane)))
                    {
                        _config.ViewerLanes = (int)(lanes ^ lane);
                        _config.Modified.Fire();
                    }
                }
            }
        }

        var hiddenActions = _windowActions.Length - ShownActions;
        if (hiddenActions > 0)
        {
            if (ReplayManager.ActionButton(ref flow, "##replay_actions", "回放操作", M3ButtonStyle.Text, FontAwesomeIcon.EllipsisH))
            {
                M3Menu.Open("##replay_actions_menu");
            }

            using var menu = M3Menu.Begin("##replay_actions_menu");
            if (menu.IsOpen)
            {
                for (var i = 0; i < hiddenActions; ++i)
                {
                    if (M3Menu.Item(_windowActions[i].Id, _replayActionLabels[i], _windowActions[i].Icon))
                    {
                        OnWindowAction(i);
                    }
                }
            }
        }
    }

    private void DrawTimeline()
    {
        var s = M3.Scheme;
        _timeline.Follow = _playing;
        _timeline.Begin("##replay_timeline", 0d, Seconds(_last), Seconds(PlayheadTime));
        if (_pendingFocus is { } focus)
        {
            _timeline.Show(focus.Start, focus.End);
            _pendingFocus = null;
        }

        for (var i = 0; i < _tlPhases.Count; ++i)
        {
            var p = _tlPhases[i];
            _timeline.Band(p.Start, p.End, (i & 1) == 0 ? s.Primary : s.Tertiary, p.Label);
        }

        if (!_componentsLaneBuilt && _pass.Task.IsCompletedSuccessfully)
        {
            BuildComponentLane(_pass.Task.Result);
        }

        var lanes = (TimelineLanes)_config.ViewerLanes;
        if (lanes.HasFlag(TimelineLanes.Pulls))
        {
            _timeline.Lane("战斗场次", FontAwesomeIcon.Flag, tooltip: "首领模块的每场战斗，绿色表示已击败首领");
            AddTimelineRange(_tlPulls);
        }
        if (lanes.HasFlag(TimelineLanes.States))
        {
            _timeline.Lane("状态", FontAwesomeIcon.ProjectDiagram, tooltip: "录制的状态机状态。琥珀色表示延迟超过 1 秒，蓝色表示提前超过 1 秒");
            AddTimelineRange(_tlStates);
        }
        if (lanes.HasFlag(TimelineLanes.BossCasts))
        {
            _timeline.Lane("首领读条", FontAwesomeIcon.Bolt, stack: true, tooltip: _tlBossCastsTooltip);
            AddTimelineRange(_tlBossCasts);
        }
        if (lanes.HasFlag(TimelineLanes.OtherCasts))
        {
            _timeline.Lane("其他读条", FontAwesomeIcon.Magic, stack: true, tooltip: _tlOtherCastsTooltip);
            AddTimelineRange(_tlOtherCasts);
        }
        if (lanes.HasFlag(TimelineLanes.Problems))
        {
            _timeline.Lane("问题", FontAwesomeIcon.ExclamationTriangle, s.Error, tooltip: "组件错误和玩家死亡");
            AddTimelineRange(_tlProblems);
        }
        if (lanes.HasFlag(TimelineLanes.Components) && _tlComponents.Count > 0)
        {
            _timeline.Lane("组件", FontAwesomeIcon.PuzzlePiece, stack: true, tooltip: _tlComponentsTooltip);
            AddTimelineRange(_tlComponents);
        }
        if (lanes.HasFlag(TimelineLanes.Tethers) && _tlTethers.Count > 0)
        {
            _timeline.Lane("连线", FontAwesomeIcon.Link, stack: true, tooltip: _tlTethersTooltip);
            AddTimelineRange(_tlTethers);
        }
        if (lanes.HasFlag(TimelineLanes.Icons) && _tlIcons.Count > 0)
        {
            _timeline.Lane("图标", FontAwesomeIcon.Star, tooltip: "头顶标记");
            AddTimelineRange(_tlIcons);
        }
        if (lanes.HasFlag(TimelineLanes.Environment) && _tlEnvironment.Count > 0)
        {
            _timeline.Lane("环境", FontAwesomeIcon.Map, tooltip: "地图效果（刻度）和副本控制器更新（菱形）");
            AddTimelineRange(_tlEnvironment);
        }
        if (lanes.HasFlag(TimelineLanes.Markers) && _tlMarkers.Count > 0)
        {
            _timeline.Lane("标记", FontAwesomeIcon.MapPin, tooltip: "录制期间添加的标记");
            AddTimelineRange(_tlMarkers);
        }

        var result = _timeline.End();
        _scrubbing = result.Scrubbing;
        if (result.Seek is { } seek)
        {
            RequestSeek(_first.AddSeconds(seek), result.Scrubbing ? DeferUntil.ScrubEnd : DeferUntil.None);
        }

        if (result.Clicked is { } clicked && clicked >= 0 && clicked < _tlEntries.Count)
        {
            var entry = _tlEntries[clicked];
            if (entry.End > entry.Start && !ImGui.GetIO().KeyCtrl && result.HoverTime is { } hoverTime)
            {
                Seek(_first.AddSeconds(hoverTime));
            }
            else
            {
                Seek(entry.Jump);
            }
        }
    }

    private void AddTimelineRange((int Start, int Count) range)
    {
        var s = M3.Scheme;
        for (var i = range.Start; i < range.Start + range.Count; ++i)
        {
            var e = _tlEntries[i];
            switch (e.Kind)
            {
                case TimelineKind.Error:
                    _timeline.Marker(e.Start, s.Error, M3TimelineMarker.Diamond, e.Tooltip, i);
                    break;
                case TimelineKind.Death:
                    _timeline.Marker(e.Start, s.Error, M3TimelineMarker.Icon, e.Tooltip, i, icon: FontAwesomeIcon.SkullCrossbones);
                    break;
                case TimelineKind.Marker:
                    _timeline.Marker(e.Start, s.Info, M3TimelineMarker.Tick, e.Tooltip, i);
                    break;
                case TimelineKind.Icon:
                    _timeline.Marker(e.Start, e.Color, M3TimelineMarker.Icon, e.Tooltip, i, icon: FontAwesomeIcon.Star);
                    break;
                case TimelineKind.MapEffect:
                    _timeline.Marker(e.Start, s.Tertiary, M3TimelineMarker.Tick, e.Tooltip, i);
                    break;
                case TimelineKind.Director:
                    _timeline.Marker(e.Start, s.Secondary, M3TimelineMarker.Diamond, e.Tooltip, i);
                    break;
                default:
                    _timeline.Range(e.Start, e.End, TimelineColor(e), e.Label, e.Tooltip, i);
                    break;
            }
        }
    }

    private static Vector4 TimelineColor(in TimelineEntry e)
    {
        var s = M3.Scheme;
        return e.Kind switch
        {
            TimelineKind.Pull => s.SecondaryContainer,
            TimelineKind.PullKill => s.SuccessContainer,
            TimelineKind.State => s.SurfaceContainerHighest,
            TimelineKind.StateLate => s.WarningContainer,
            TimelineKind.StateEarly => s.InfoContainer,
            _ => e.Color
        };
    }

    private void DrawArenaPane()
    {
        var scale = M3.Scale;
        var pad = M3.Space2;
        ImGui.SetCursorPos(new(pad, pad));
        using var group = ImRaii.Group();
        DrawArenaControls();

        var module = _mgr.ActiveModule;
        if (_zmm.ActiveModule is { } zone)
        {
            if (zone.WantDrawHints())
            {
                zone.DrawGlobalHints();
            }
            if (zone.WantDrawExtra())
            {
                zone.DrawExtra();
            }
        }

        if (module == null || module.Raid[_povSlot] == null)
        {
            ImGui.Dummy(new(0f, M3.Space3));
            M3Widgets.EmptyState("##replay_noarena", module == null ? "此处没有启用的首领模块" : "当前视角玩家不在场景中",
                module == null ? "在时间轴上选择一场战斗，或播放日志直到模块启动。" : "通过视角按钮选择其他玩家。", FontAwesomeIcon.Map);
            return;
        }

        var azimuth = _azimuthOverride ? _azimuth.Degrees() : _mgr.WorldState.Client.CameraAzimuth;
        module.Draw(azimuth, _povSlot, true, false);

        var avail = ImGui.GetContentRegionAvail();
        var readoutHeight = ImGui.GetTextLineHeightWithSpacing() + pad;
        var side = MathF.Max(64f * scale, MathF.Min(avail.X - pad, avail.Y - readoutHeight));
        var arena = module.Arena;
        arena.Embedded = true;
        arena.ScaleOverride = arena.ScaleToFit(side);

        var start = ImGui.GetCursorPos();
        ImGui.SetCursorPos(new(start.X + MathF.Max(0f, (avail.X - pad - side) * 0.5f), start.Y));
        var arenaMin = ImGui.GetCursorScreenPos();
        ApplyComponentVisibility(module);
        var pc = module.Raid[_povSlot]!;
        var drawTimerPre = Stopwatch.GetTimestamp();
        var haveRisks = false;
        if (BossModule.WindowConfig.ShowBorderRisk && BossModule.WindowConfig.ShowBorder)
        {
            module.GetPlayerHintsCached(_povSlot, pc, out haveRisks);
        }
        arena.Begin(azimuth, module.PrimaryActor, pc);
        module.DrawArena(_povSlot, pc, haveRisks);
        _lastDrawMs = Stopwatch.GetElapsedTime(drawTimerPre).TotalMilliseconds;
        DrawMovementOverlays(module, pc);
        arena.End();
        var arenaMax = arenaMin + new Vector2(side);

        ImGui.SetCursorPos(new(start.X, start.Y + side + M3.Space1));
        DrawCursorReadout(module, arenaMin, arenaMax);
    }

    private void DrawArenaControls()
    {
        var pov = _mgr.WorldState.Party[_povSlot];
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3.Space2);
        var flow = new M3Flow(M3.Space1, width);
        var povLabel = $"视角：{(pov != null ? $"{pov.Class} {pov.Name}" : $"位置 {_povSlot}")}";
        var labelWidth = MathF.Max(1f, width - M3Widgets.ChipWidth("", FontAwesomeIcon.Eye, FontAwesomeIcon.CaretDown));
        var trimmed = M3Navigation.Truncate(povLabel, labelWidth);
        flow.Next(M3Widgets.ChipWidth(trimmed, FontAwesomeIcon.Eye, FontAwesomeIcon.CaretDown));
        if (M3Widgets.Chip("##pov", trimmed, true, FontAwesomeIcon.Eye, povLabel, trailingIcon: FontAwesomeIcon.CaretDown))
        {
            M3Menu.Open("##pov_menu");
        }

        using (var menu = M3Menu.Begin("##pov_menu"))
        {
            if (menu.IsOpen)
            {
                foreach (var (slot, member) in _mgr.WorldState.Party.WithSlot(true))
                {
                    if (M3Menu.Item($"##pov_{slot}", $"{member.Class} {member.Name}", selected: slot == _povSlot))
                    {
                        SetPOV(slot);
                    }
                }
            }
        }

        flow.Next(M3Widgets.ChipWidth("移动提示", FontAwesomeIcon.Route));
        if (M3Widgets.Chip("##movehints", "移动提示", _showMovementHints, FontAwesomeIcon.Route, "绘制模块为当前视角玩家提供的移动提示"))
        {
            _showMovementHints = !_showMovementHints;
        }

        flow.Next(M3Widgets.ChipWidth("强制移动", FontAwesomeIcon.LongArrowAltRight));
        if (M3Widgets.Chip("##forcedmove", "强制移动", _showForcedMovement, FontAwesomeIcon.LongArrowAltRight, "绘制 AI 提示要求当前视角玩家移动到的位置"))
        {
            _showForcedMovement = !_showForcedMovement;
        }

        flow.Next(M3Widgets.ChipWidth("固定镜头", FontAwesomeIcon.Compass));
        if (M3Widgets.Chip("##camlock", "固定镜头", _azimuthOverride, FontAwesomeIcon.Compass, "关闭后跟随录制时的镜头方向"))
        {
            _azimuthOverride = !_azimuthOverride;
        }

        if (_azimuthOverride)
        {
            M3Widgets.RowDragFloat("镜头方向", ref _azimuth, -180f, 180f, "%.0f°", step: 1f);
        }
    }

    private void DrawMovementOverlays(BossModule module, Actor pc)
    {
        if (_showForcedMovement && _hints.ForcedMovement != null)
        {
            var movementDest = pc.Position + new WDir(_hints.ForcedMovement.Value.XZ());
            module.Arena.AddLine(pc.Position, movementDest, Colors.FutureVulnerable);
            module.Arena.ZoneCircleOutline(movementDest, 0.5f, Colors.FutureVulnerable);
        }

        if (_showMovementHints)
        {
            var movement = module.CalculateMovementHintsForRaidMember(_povSlot, pc);
            foreach (var (from, to, col) in movement)
            {
                module.Arena.AddLine(from, to, (col & 0xffffff) | 0x80000000);
                module.Arena.ZoneCircleOutline(to, 0.5f, (col & 0xffffff) | 0x80000000);
            }
        }
    }

    private void DrawCursorReadout(BossModule module, Vector2 arenaMin, Vector2 arenaMax)
    {
        var mouse = ImGui.GetMousePos();
        var inside = mouse.X >= arenaMin.X && mouse.Y >= arenaMin.Y && mouse.X <= arenaMax.X && mouse.Y <= arenaMax.Y && ImGui.IsWindowHovered();
        if (!inside)
        {
            var pov = module.Raid[_povSlot];
            if (pov != null)
            {
                var offset = pov.Position - module.Center;
                M3Text.Draw($"视角位置 {pov.Position} - 偏移 {offset}  R={offset.Length():f2}  {Angle.FromDirection(offset)}", M3TextStyle.Muted);
            }
            return;
        }

        var world = module.Arena.ScreenPositionToWorldPosition(mouse);
        var fromCenter = world - module.Center;
        M3Text.Draw($"光标 {world} - 偏移 {fromCenter}  R={fromCenter.Length():f2}  {Angle.FromDirection(fromCenter)} - 按住 Ctrl 点击复制", M3TextStyle.Muted);
        if (ImGui.GetIO().KeyCtrl && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            var text = $"new({world.X:f2}f, {world.Z:f2}f)";
            ImGui.SetClipboardText(text);
            ShowNotice($"已复制 {text}");
        }
    }

    private void DrawSidePane()
    {
        var pad = M3.Space2;
        ImGui.SetCursorPos(new(pad, pad));
        var clicked = M3Navigation.Tabs("##replay_tabs", _tabs, _tab, width: MathF.Max(1f, ImGui.GetContentRegionAvail().X - pad));
        if (clicked >= 0)
        {
            _tab = clicked;
        }

        ImGui.SetCursorPosX(pad);
        var avail = ImGui.GetContentRegionAvail();
        using var body = ImRaii.Child("##replay_tab_body", new(MathF.Max(1f, avail.X - pad), MathF.Max(1f, avail.Y - pad)), false, ImGuiWindowFlags.HorizontalScrollbar);
        if (!body)
        {
            return;
        }

        var resetPF = false;
        switch (_tab)
        {
            case 0:
                DrawModuleTab();
                break;
            case 1:
                resetPF |= DrawPartyTab();
                break;
            case 2:
                DrawEnemyTables();
                break;
            case 3:
                DrawAllActorsTable();
                break;
            case 4:
                DrawEventsTab();
                break;
            case 5:
                DrawAI();
                break;
            case 6:
                resetPF |= DrawPlans();
                break;
            case 7:
                _analysis.Draw();
                break;
        }

        if (resetPF)
        {
            ResetPF();
        }
    }

    private static void DrawViewSelector(string id, string label, M3Segment[] choices, ref int selection)
    {
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        if (M3Widgets.SegmentedWidth(choices) <= width)
        {
            var picked = M3Widgets.SegmentedButtons(id, choices, selection);
            if (picked >= 0)
            {
                selection = picked;
            }
        }
        else
        {
            M3Text.Draw(label, M3TextStyle.Label);
            M3Widgets.Combo(id, ref selection, choices.Length, i => choices[i].Label, width, itemTooltip: i => choices[i].Tooltip);
        }
        ImGui.Dummy(new(0f, M3.Space1));
    }

    private void DrawModuleTab()
    {
        DrawViewSelector("##module_view", "模块视图", _moduleViews, ref _moduleView);

        switch (_moduleView)
        {
            case 0:
                DrawModuleOverview();
                break;
            case 1:
                DrawComponentsView();
                break;
            case 2:
                DrawHistoryView();
                break;
            case 3:
                DrawEnumGapsView();
                break;
        }
    }

    private void DrawModuleOverview()
    {
        var activeModuleCount = 0;
        for (var mi = 0; mi < _mgr.LoadedModules.Count; ++mi)
        {
            if (_mgr.LoadedModules[mi].StateMachine.ActiveState != null)
            {
                ++activeModuleCount;
            }
        }

        var module = _mgr.ActiveModule;
        if (module == null)
        {
            InfoRow("模块", $"已加载 {_mgr.LoadedModules.Count}，运行中 {activeModuleCount}，等待中 {_mgr.PendingModules.Count}");
            InfoRow("区域模块", _zmm.ActiveModule?.GetType().Name ?? "无");
            ImGui.Dummy(new(0f, M3.Space2));
            M3Widgets.EmptyState("##replay_nomodule", "此处没有启用的首领模块", "在时间轴上选择一场战斗以查看对应模块。", FontAwesomeIcon.Cubes);
            return;
        }

        var enc = EncounterFor(module);
        if (enc != null && _pass.Task.IsCompletedSuccessfully)
        {
            var faults = 0;
            foreach (var f in _pass.Task.Result.Faults)
            {
                if (f.Time >= enc.Time.Start && f.Time <= enc.Time.End)
                {
                    ++faults;
                }
            }
            if (faults > 0 && M3Widgets.Banner("##module_faults", $"模块在本场战斗中抛出 {faults} 次异常", M3Severity.Error, FontAwesomeIcon.Bug, "查看"))
            {
                _moduleView = 2;
            }
        }

        M3Widgets.SectionLabel("模块");
        InfoRow("类型", module.GetType().FullName ?? module.GetType().Name);
        var state = module.StateMachine.ActiveState;
        InfoRow("状态", state != null ? $"{state.ID:X} '{state.Name}'{(state.Comment.Length > 0 ? $" ({state.Comment})" : "")}" : "未启用");
        InfoRow("阶段", $"{module.StateMachine.ActivePhaseIndex}");
        InfoRow("开战时长", $"{module.StateMachine.TimeSinceActivation:f3}s");
        InfoRow("场地", $"{module.Bounds.GetType().Name}  R={module.Bounds.Radius:f2}  中心 {module.Center}");
        InfoRow("绘制耗时", $"{_lastDrawMs:f3} ms");
        InfoRow("模块", $"已加载 {_mgr.LoadedModules.Count}，运行中 {activeModuleCount}，等待中 {_mgr.PendingModules.Count}");
        InfoRow("区域模块", _zmm.ActiveModule?.GetType().Name ?? "无");
        InfoRow("组件", $"{module.Components.Count}");

        ImGui.Dummy(new(0f, M3.Space1));
        if (M3Widgets.Button("##sm", "状态机", M3ButtonStyle.Tonal, FontAwesomeIcon.ProjectDiagram, tooltip: "打开模块状态机并显示预计时间"))
        {
            _smWindows.Add(new StateMachineWindow(module));
        }

        if (enc != null)
        {
            ImGui.SameLine(0f, M3.Space2);
            if (M3Widgets.Button("##enctimeline", "战斗时间轴", M3ButtonStyle.Tonal, FontAwesomeIcon.Stream, tooltip: "分列显示本场战斗的读条、状态和小队技能"))
            {
                _ = new ReplayTimelineWindow(_player.Replay, enc, new(), _plans, this);
            }

            M3Widgets.SectionLabel($"本场战斗中的错误（{enc.Errors.Count}）", enc.Errors.Count > 0 ? M3.Scheme.Error : null);
            if (enc.Errors.Count == 0)
            {
                M3Text.Draw("本场战斗中没有组件报告错误。", M3TextStyle.Muted);
            }
            for (var i = 0; i < enc.Errors.Count; ++i)
            {
                var error = enc.Errors[i];
                var past = error.Timestamp <= _curTime;
                using var node = M3Tree.Node($"##err{i}", $"{FormatSpan(error.Timestamp - enc.Time.Start)}  {error.CompType?.Name ?? "module"}: {error.Message}", leaf: true,
                    icon: FontAwesomeIcon.ExclamationCircle, color: past ? M3.Scheme.Error : M3.Alpha(M3.Scheme.Error, 0.55f), tooltip: "点击跳转到此处");
                if (node.Clicked)
                {
                    Seek(error.Timestamp);
                }
            }
        }
    }

    private void DrawComponentsView()
    {
        var module = _mgr.ActiveModule;
        if (module == null)
        {
            M3Widgets.EmptyState("##replay_nocomps", "此处没有启用的首领模块", "模块运行时会显示组件。", FontAwesomeIcon.PuzzlePiece);
            return;
        }

        var hiddenCount = _hiddenComponents.Count + (_soloComponent != null ? 1 : 0);
        if (hiddenCount > 0 && M3Widgets.Banner("##comp_hidden", _soloComponent != null ? $"场地上仅绘制 {ShortTypeName(_soloComponent)}" : $"已在场地上隐藏 {_hiddenComponents.Count} 类组件", M3Severity.Info, FontAwesomeIcon.EyeSlash, "全部显示"))
        {
            _hiddenComponents.Clear();
            _soloComponent = null;
        }

        var pov = module.Raid[_povSlot];
        var now = _mgr.WorldState.CurrentTime;
        M3Text.Draw("点击组件查看其字段；右键可在场地上隐藏该组件或仅绘制它。", M3TextStyle.Muted, true);

        using (var node = M3Tree.Node("##comp_module", $"{module.GetType().Name}（模块本身）", _selectedComponent == ModuleKey, leaf: true, icon: FontAwesomeIcon.Cubes, tooltip: module.GetType().FullName))
        {
            if (node.Clicked)
            {
                _selectedComponent = ModuleKey;
            }
        }

        var comps = module.Components;
        for (var ci = 0; ci < comps.Count; ++ci)
        {
            var comp = comps[ci];
            var full = comp.GetType().FullName ?? comp.GetType().Name;
            var hidden = IsComponentHidden(full);
            _summary.Clear();
            var active = pov != null ? ComponentInspector.Summarize(comp, _povSlot, pov, now, _summary) : -1;
            var trailing = active >= 0 ? $"{active} 个运行中" : null;
            using var node = M3Tree.Node($"##comp{ci}", comp.GetType().Name, _selectedComponent == full, leaf: _summary.Count == 0, icon: hidden ? FontAwesomeIcon.EyeSlash : FontAwesomeIcon.PuzzlePiece,
                color: hidden ? M3.Alpha(M3.Scheme.OnSurfaceVariant, 0.6f) : null, defaultOpen: true, tooltip: $"{full}{(hidden ? "\n已在场地上隐藏" : "")}", trailing: trailing);
            if (node.Clicked)
            {
                _selectedComponent = full;
            }
            if (node.RightClicked)
            {
                _menuComponent = full;
                M3Menu.Open("##comp_menu");
            }
            if (node.Open)
            {
                foreach (var line in _summary)
                {
                    M3Text.Draw(line, M3TextStyle.Muted, true);
                }
            }
        }

        using (var menu = M3Menu.Begin("##comp_menu"))
        {
            if (menu.IsOpen && _menuComponent != null)
            {
                var hidden = _hiddenComponents.Contains(_menuComponent);
                if (M3Menu.Item("##comp_hide", hidden ? "在场地上显示" : "在场地上隐藏", hidden ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash))
                {
                    if (!_hiddenComponents.Remove(_menuComponent))
                    {
                        _hiddenComponents.Add(_menuComponent);
                    }
                }
                var solo = _soloComponent == _menuComponent;
                if (M3Menu.Item("##comp_solo", solo ? "绘制所有组件" : "仅绘制此组件", FontAwesomeIcon.Highlighter))
                {
                    _soloComponent = solo ? null : _menuComponent;
                }
                if (M3Menu.Item("##comp_inspect", "检查字段", FontAwesomeIcon.Search))
                {
                    _selectedComponent = _menuComponent;
                }
            }
        }

        if (_selectedComponent == null)
        {
            return;
        }

        object? target = null;
        if (_selectedComponent == ModuleKey)
        {
            target = module;
        }
        else
        {
            for (var ci = 0; ci < comps.Count; ++ci)
            {
                if ((comps[ci].GetType().FullName ?? comps[ci].GetType().Name) == _selectedComponent)
                {
                    target = comps[ci];
                    break;
                }
            }
        }

        M3Widgets.SectionLabel($"{(_selectedComponent == ModuleKey ? module.GetType().Name : ShortTypeName(_selectedComponent))} 的字段");
        if (target == null)
        {
            M3Text.Draw("当前播放位置未启用该组件。", M3TextStyle.Muted);
            return;
        }
        M3Text.Draw("时间相对于当前播放位置。展开行可查看列表和对象的内容。", M3TextStyle.Muted, true);
        ComponentInspector.DrawFields($"##fields_{_selectedComponent}", target, now);
    }

    private void DrawHistoryView()
    {
        if (!_pass.Task.IsCompleted)
        {
            var scale = M3.Scale;
            M3Widgets.LinearProgress(new(MathF.Min(360f * scale, ImGui.GetContentRegionAvail().X), 4f * scale), _pass.Progress);
            M3Text.Draw($"正在后台对整份日志运行模块… {_pass.Progress:P0}", M3TextStyle.Muted);
            return;
        }
        if (!_pass.Task.IsCompletedSuccessfully)
        {
            M3Text.Draw($"后台运行失败：{_pass.Task.Exception?.InnerException?.Message ?? "已取消"}", M3TextStyle.Muted);
            return;
        }

        var result = _pass.Task.Result;
        var enc = EncounterAt(_curTime);
        var from = enc?.Time.Start.AddSeconds(-5) ?? _first;
        var to = enc?.Time.End.AddSeconds(5) ?? _last;
        var reference = enc?.Time.Start ?? _first;
        M3Text.Draw(enc != null ? $"第 {_player.Replay.Encounters.IndexOf(enc) + 1} 场战斗，包含战斗前后各 5 秒，时间从开战时算起。" : "整份日志，时间从日志开始时算起。", M3TextStyle.Muted, true);

        var faults = 0;
        foreach (var f in result.Faults)
        {
            if (f.Time >= from && f.Time <= to)
            {
                if (faults++ == 0)
                {
                    M3Widgets.SectionLabel("异常", M3.Scheme.Error);
                }
                using var node = M3Tree.Node($"##fault{faults}", $"{FormatSpan(f.Time - reference)}  {f.Module}: {f.Message}", leaf: true, icon: FontAwesomeIcon.Bug, color: M3.Scheme.Error, tooltip: $"{f.Message}\n点击跳转到此处");
                if (node.Clicked)
                {
                    Seek(f.Time);
                }
            }
        }

        M3Widgets.SectionLabel("模块生命周期");
        var any = false;
        for (var i = 0; i < result.Life.Count; ++i)
        {
            var e = result.Life[i];
            if (e.Time < from || e.Time > to)
            {
                continue;
            }
            any = true;
            var icon = e.Kind switch
            {
                ModulePass.LifeKind.Loaded => FontAwesomeIcon.Download,
                ModulePass.LifeKind.Activated => FontAwesomeIcon.Play,
                ModulePass.LifeKind.Deactivated => FontAwesomeIcon.Stop,
                _ => FontAwesomeIcon.Times
            };
            using var node = M3Tree.Node($"##life{i}", $"{FormatSpan(e.Time - reference)}  {e.Module} {e.Kind.ToString().ToLowerInvariant()}{(e.Detail.Length > 0 ? $", {e.Detail}" : "")}", leaf: true, icon: icon, tooltip: "点击跳转到此处");
            if (node.Clicked)
            {
                Seek(e.Time);
            }
        }
        if (!any)
        {
            M3Text.Draw("此时间段内没有模块加载、启动、停止或卸载。", M3TextStyle.Muted);
        }

        M3Widgets.SectionLabel("场地变化");
        any = false;
        for (var i = 0; i < result.Arenas.Count; ++i)
        {
            var a = result.Arenas[i];
            if (a.Time < from || a.Time > to)
            {
                continue;
            }
            any = true;
            using var node = M3Tree.Node($"##arena{i}", $"{FormatSpan(a.Time - reference)}  {a.Module}: {a.Text}", leaf: true, icon: FontAwesomeIcon.DrawPolygon, tooltip: "点击跳转到此处");
            if (node.Clicked)
            {
                Seek(a.Time);
            }
        }
        if (!any)
        {
            M3Text.Draw("此时间段内场地没有变化。", M3TextStyle.Muted);
        }

        M3Widgets.SectionLabel("组件");
        any = false;
        for (var i = 0; i < result.Components.Count; ++i)
        {
            var c = result.Components[i];
            if (c.End < from || c.Start > to)
            {
                continue;
            }
            any = true;
            var live = c.Start <= _curTime && c.End >= _curTime;
            using var node = M3Tree.Node($"##span{i}", $"{FormatSpan(c.Start - reference)} - {FormatSpan(c.End - reference)}  {c.Name}", leaf: true, icon: FontAwesomeIcon.PuzzlePiece,
                color: live ? null : M3.Alpha(M3.Scheme.OnSurfaceVariant, 0.7f), trailing: $"{(c.End - c.Start).TotalSeconds:f1}s", tooltip: $"{c.Module} 中的 {c.FullName}\n点击跳转到添加此组件的时刻");
            if (node.Clicked)
            {
                Seek(c.Start);
            }
        }
        if (!any)
        {
            M3Text.Draw("此时间段内没有组件。", M3TextStyle.Muted);
        }
    }

    private void DrawEnumGapsView()
    {
        var enc = EncounterAt(_curTime) ?? (_mgr.ActiveModule is { } m ? EncounterFor(m) : null);
        if (enc == null)
        {
            M3Widgets.EmptyState("##replay_noenumgaps", "请将播放位置移至战斗中", "将分析当前播放位置所在战斗的首领，找出缺失的枚举成员。", FontAwesomeIcon.Code);
            return;
        }

        if (BossModuleRegistry.FindByOID(enc.OID) is not { } info)
        {
            M3Text.Draw($"未为 {enc.OID:X} 注册模块。", M3TextStyle.Muted);
            return;
        }

        if (!_enumGaps.TryGetValue(enc.OID, out var task))
        {
            var replay = _player.Replay;
            var oid = enc.OID;
            _enumGaps[enc.OID] = task = Task.Run(() => BuildEnumGaps(replay, oid), _cancel.Token);
        }

        M3Text.Draw($"以下是 {info.ModuleType.Name} 在本日志所有该首领战斗中缺少的枚举成员，使用与“分析”相同的生成器生成。请将各段代码粘贴到对应枚举内。", M3TextStyle.Muted, true);
        if (!task.IsCompleted)
        {
            var scale = M3.Scale;
            M3Widgets.LinearProgressIndeterminate(new(MathF.Min(360f * scale, ImGui.GetContentRegionAvail().X), 4f * scale));
            return;
        }
        if (!task.IsCompletedSuccessfully)
        {
            M3Text.Draw($"分析缺失枚举失败：{task.Exception?.InnerException?.Message}", M3TextStyle.Muted);
            return;
        }

        var gaps = task.Result;
        if (gaps.Total == 0)
        {
            M3Widgets.EmptyState("##enumgaps_none", "没有缺失项", "此日志中的所有对象、技能、状态、图标和连线均有对应的枚举成员。", FontAwesomeIcon.CheckCircle);
            return;
        }

        M3Widgets.CopyButton("##enumgaps_all", gaps.AllText, $"复制全部 {gaps.Total} 项");

        foreach (var (name, lines, text) in gaps.Groups)
        {
            if (lines.Count == 0)
            {
                continue;
            }
            M3Widgets.SectionLabel($"{name}（缺少 {lines.Count} 项）");
            M3Widgets.CopyButton($"##enumgaps_{name}", text, "复制", style: M3ButtonStyle.Text);
            foreach (var line in lines)
            {
                ImGui.TextUnformatted(line);
            }
        }
    }

    private static EnumGaps BuildEnumGaps(Replay replay, uint oid)
    {
        List<Replay> replays = [replay];
        (string Enum, List<string> Lines)[] raw =
        [
            ("OID", new Analysis.ParticipantInfo(replays, oid).MissingEnumMembers()),
            ("AID", new Analysis.AbilityInfo(replays, oid).MissingEnumMembers()),
            ("SID", new Analysis.StatusInfo(replays, oid).MissingEnumMembers()),
            ("IconID", new Analysis.IconInfo(replays, oid).MissingEnumMembers()),
            ("TetherID", new Analysis.TetherInfo(replays, oid).MissingEnumMembers())
        ];

        var groups = new List<(string Enum, List<string> Lines, string Text)>(raw.Length);
        var all = new StringBuilder();
        var total = 0;
        foreach (var (name, lines) in raw)
        {
            var text = lines.Count > 0 ? Analysis.CommonEnumInfo.MissingLinesText(lines) : "";
            groups.Add((name, lines, text));
            if (lines.Count > 0)
            {
                total += lines.Count;
                all.AppendLine($"{name}:");
                all.AppendLine(text);
            }
        }
        return new(groups, total, all.ToString());
    }

    private bool IsComponentHidden(string fullName) => _hiddenComponents.Contains(fullName) || _soloComponent != null && _soloComponent != fullName;

    private void ApplyComponentVisibility(BossModule module)
    {
        if (_hiddenComponents.Count == 0 && _soloComponent == null)
        {
            module.HiddenComponents = null;
            return;
        }

        module.HiddenComponents ??= [];
        module.HiddenComponents.Clear();
        foreach (var comp in module.Components)
        {
            if (IsComponentHidden(comp.GetType().FullName ?? comp.GetType().Name))
            {
                module.HiddenComponents.Add(comp);
            }
        }
    }

    private static string ShortTypeName(string fullName)
    {
        var dot = fullName.LastIndexOf('.');
        var name = dot >= 0 ? fullName[(dot + 1)..] : fullName;
        var plus = name.LastIndexOf('+');
        return plus >= 0 ? name[(plus + 1)..] : name;
    }

    private void DrawEventsTab()
    {
        DrawViewSelector("##events_view", "事件视图", _eventViews, ref _eventsView);

        if (_eventsView == 0)
        {
            _feed.Draw(_curTime, EncounterAt(_curTime), Seek);
        }
        else
        {
            _events.Draw();
        }
    }

    private static void InfoRow(string label, string value)
    {
        var x = ImGui.GetCursorPosX();
        M3Text.Draw(label, M3TextStyle.Muted);
        ImGui.SameLine(x + 110f * M3.Scale);
        ImGui.TextUnformatted(value);
    }

    private bool DrawPartyTab()
    {
        if (_povSlot == PartyState.PlayerSlot && _mgr.WorldState.Party[PartyState.PlayerSlot] is { } player)
        {
            GaugeVisualizer.Instance().Draw(player, _mgr.WorldState.Client);
        }
        return DrawPartyTable();
    }

    private bool DrawPlans()
    {
        var resetPF = false;
        using var card = M3Card.Begin("replay_plan", "冷却计划", FontAwesomeIcon.CalendarAlt);
        var suspended = _rmm.PlanSuspended;
        if (_rmm.Player != null && M3Widgets.RowSwitch("暂停执行计划", ref suspended))
        {
            _rmm.PlanSuspended = suspended;
            resetPF = true;
        }
        if (_mgr.ActiveModule?.Info?.PlanLevel > 0)
        {
            var plans = _plans.GetPlans(_mgr.ActiveModule.GetType(), _mgr.WorldState.Party.Player()?.Class ?? Class.None);
            var selection = plans.SelectedIndex + 1;
            var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
            M3Text.Draw("计划", M3TextStyle.Label);
            if (M3Widgets.Combo("##replay_plan_selection", ref selection, plans.Plans.Count + 1,
                    index => index == 0 ? "无计划" : plans.Plans[index - 1].Name, width, search: true))
            {
                plans.SelectedIndex = selection - 1;
                _plans.ModifyManifest(_mgr.ActiveModule.GetType(), _mgr.WorldState.Party.Player()?.Class ?? Class.None);
                resetPF = true;
            }

            if (M3Widgets.Button("##replay_plan_edit", plans.SelectedIndex >= 0 ? "编辑计划" : "新建计划",
                    M3ButtonStyle.Tonal, plans.SelectedIndex >= 0 ? FontAwesomeIcon.Edit : FontAwesomeIcon.Plus))
            {
                if (plans.SelectedIndex < 0)
                {
                    var plan = new Plan($"新计划 {plans.Plans.Count + 1}", _mgr.ActiveModule.GetType()) { Guid = Guid.NewGuid().ToString(), Class = _mgr.WorldState.Party.Player()?.Class ?? Class.None, Level = _mgr.ActiveModule.Info.PlanLevel };
                    plans.SelectedIndex = plans.Plans.Count;
                    _plans.ModifyPlan(null, plan);
                }

                if (EncounterFor(_mgr.ActiveModule) is { } enc)
                {
                    _ = new ReplayTimelineWindow(_player.Replay, enc, new(1), _plans, this);
                }
            }
        }
        else
        {
            M3Text.Draw(_mgr.ActiveModule == null ? "仅在模块运行时可使用计划。" : "此模块不支持冷却计划。", M3TextStyle.Muted);
        }

        M3Text.Draw($"模块：{_rmm}", M3TextStyle.Muted, wrap: true);
        return resetPF;
    }

    private void DrawCommonColumns(Actor actor)
    {
        (WPos center, float radius) bounds = _mgr.ActiveModule == null ? (new(100f, 100f), 20f) : (_mgr.ActiveModule.Center, _mgr.ActiveModule.Bounds.Radius);
        var radius = bounds.radius;
        var center = bounds.center;
        var minx = center.X - radius;
        var maxx = center.X + radius;
        var minz = center.Z - radius;
        var maxz = center.Z + radius;
        var pos = actor.PosRot;
        var posX = pos.X;
        var posY = pos.Y;
        var posZ = pos.Z;
        var rot = pos.W.Radians().Deg;
        var modified = false;
        ImGui.TableNextColumn();
        modified |= ImGui.DragFloat("###X", ref posX, 0.25f, minx, maxx);
        ImGui.TableNextColumn();
        modified |= ImGui.DragFloat("###Y", ref posY, 0.25f, -1000, 1000);
        ImGui.TableNextColumn();
        modified |= ImGui.DragFloat("###Z", ref posZ, 0.25f, minz, maxz);
        ImGui.TableNextColumn();
        modified |= ImGui.DragFloat("###Rot", ref rot, 1, -180f, 180f);
        if (modified)
        {
            actor.PosRot = new(posX, posY, posZ, rot.Degrees().Rad);
        }

        ImGui.TableNextColumn();
        if (actor.HPMP.MaxHP > 0u)
        {
            var frac = Math.Min((float)(actor.HPMP.CurHP + actor.HPMP.Shield) / actor.HPMP.MaxHP, 1f);
            ImGui.ProgressBar(frac, new(ImGui.GetColumnWidth(), 0), $"{frac:#0.#%} ({actor.HPMP.CurHP} + {actor.HPMP.Shield} / {actor.HPMP.MaxHP}) [待结算 {actor.PendingHPDifference}]");
        }

        ImGui.TableNextColumn();
        var frameDuration = _player.WorldState.Frame.Duration;
        var speed = frameDuration > 0f ? (actor.Position - actor.PrevPosition).Length() / frameDuration : 0f;
        ImGui.TextUnformatted($"{(actor.IsDead ? "（已死亡）" : "")}{actor} (r={actor.HitboxRadius:f2}, s={speed:f3})");

        ImGui.TableNextColumn();
        var target = _player.WorldState.Actors.Find(actor.TargetID);
        if (target != null)
        {
            ImGui.TextUnformatted($"{target} (d={(target.Position - actor.Position).Length():f3})");
        }

        ImGui.TableNextColumn();
        if (actor.CastInfo != null)
        {
            ImGui.TextUnformatted($"{actor.CastInfo.Action}: {Utils.CastTimeString(actor.CastInfo, _player.WorldState.CurrentTime)}");
        }

        ImGui.TableNextColumn();
        var numRealStatuses = 0;
        var lenS2 = actor.Statuses.Length;
        for (var si = 0; si < lenS2; ++si)
        {
            if (actor.Statuses[si].ID != 0)
            {
                ++numRealStatuses;
            }
        }

        var numIncoming = 0;
        foreach (var i in actor.IncomingEffectSlots)
        {
            if (i.GlobalSequence != 0)
            {
                ++numIncoming;
            }
        }

        ImGui.TextUnformatted($"{(actor.PendingKnockbacks.Count > 0 ? "待结算击退，" : "")}{(actor.MountId != 0 ? $"骑乘中（{actor.MountId}），" : "")}状态 {numRealStatuses} + {actor.PendingStatuses.Count}，驱散 {actor.PendingDispels.Count}，待生效效果 {numIncoming}");
        if (ImGui.IsItemHovered() && numRealStatuses + actor.PendingStatuses.Count + actor.PendingDispels.Count + numIncoming > 0)
        {
            using var tooltip = ImRaii.Tooltip();
            if (tooltip.Alive)
            {
                string fromString(string prefix, ulong instanceId) => instanceId == 0 ? "" : $", {prefix} {_player.WorldState.Actors.Find(instanceId)?.ToString() ?? instanceId.ToString("X")}";
                var lenS = actor.Statuses.Length;
                for (var i = 0; i < lenS; ++i)
                {
                    ref var s = ref actor.Statuses[i];
                    if (s.ID != default)
                    {
                        ImGui.TextUnformatted($"[{i}] {Utils.StatusString(s.ID)} ({s.Extra}): {Utils.StatusTimeString(s.ExpireAt, _player.WorldState.CurrentTime)}{fromString("来源：", s.SourceID)}");
                    }
                }
                foreach (ref var s in actor.PendingStatuses.AsSpan())
                {
                    ImGui.TextUnformatted($"[待结算] {Utils.StatusString(s.StatusId)} ({s.ExtraLo}){fromString("来源：", s.Effect.SourceInstanceID)}");
                }
                foreach (ref var s in actor.PendingDispels.AsSpan())
                {
                    ImGui.TextUnformatted($"[驱散] {Utils.StatusString(s.StatusId)}{fromString("驱散者：", s.Effect.SourceInstanceID)}");
                }
                var lenE = actor.IncomingEffectSlots.Length;
                for (var i = 0; i < lenE; ++i)
                {
                    ref readonly var inc = ref actor.IncomingEffectSlots[i];
                    if (inc.GlobalSequence != default)
                    {
                        ImGui.TextUnformatted($"[待生效 {i}] {inc.GlobalSequence}/{inc.TargetIndex} {inc.Action}{fromString("来源：", inc.SourceInstanceID)}");
                    }
                }
            }
        }
    }

    private static void SetupActorColumns()
    {
        ImGui.TableSetupColumn("X", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("Y", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("Z", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("朝向", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("HP", ImGuiTableColumnFlags.WidthFixed, 200f);
        ImGui.TableSetupColumn("名称");
        ImGui.TableSetupColumn("目标");
        ImGui.TableSetupColumn("咏唱");
        ImGui.TableSetupColumn("状态");
    }

    private bool DrawPartyTable()
    {
        var resetPF = false;
        using var style = M3Table.PushStyle();
        using var table = ImRaii.Table("party", 13, ImGuiTableFlags.Resizable | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
        {
            return false;
        }
        ImGui.TableSetupColumn("视角", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize,
            MathF.Max(M3Widgets.RadioSize().X, ImGui.CalcTextSize("视角").X));
        ImGui.TableSetupColumn("职业", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 30f);
        ImGui.TableSetupColumn("分配", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, M3Widgets.ComboWidthFor("未分配"));
        ImGui.TableSetupColumn("X", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("Y", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("Z", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("朝向", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 90f);
        ImGui.TableSetupColumn("HP", ImGuiTableColumnFlags.WidthFixed, 200f);
        ImGui.TableSetupColumn("名称", ImGuiTableColumnFlags.WidthFixed, 100f);
        ImGui.TableSetupColumn("目标", ImGuiTableColumnFlags.WidthFixed, 100f);
        ImGui.TableSetupColumn("咏唱", ImGuiTableColumnFlags.WidthFixed, 100f);
        ImGui.TableSetupColumn("状态", ImGuiTableColumnFlags.WidthFixed, 100f);
        ImGui.TableSetupColumn("提示", ImGuiTableColumnFlags.WidthFixed, 250f);
        ImGui.TableHeadersRow();
        foreach ((var slot, var player) in _player.WorldState.Party.WithSlot(true))
        {
            ImGui.PushID((int)player.InstanceID);
            ImGui.TableNextRow();

            var isPOV = _povSlot == slot;
            ImGui.TableNextColumn();
            if (M3Widgets.RadioButton("##POV", isPOV) && !isPOV)
            {
                SetPOV(slot);
                resetPF = true;
            }

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Class.ToString());
            ImGui.TableNextColumn();
            var cid = _player.WorldState.Party.Members[slot].ContentId;
            var currentRole = _roles[cid];
            if (M3Widgets.Combo("##role", ref currentRole, ImGui.GetContentRegionAvail().X, UICombo.EnumString))
            {
                _roles.Assignments[cid] = currentRole;
                _roles.Modified.Fire();
            }

            DrawCommonColumns(player);

            ImGui.TableNextColumn();
            if (_mgr.ActiveModule != null)
            {
                var hints = _mgr.ActiveModule.CalculateHintsForRaidMember(slot, player);
                var firstHint = true;
                foreach ((var hint, var risk) in hints)
                {
                    if (!firstHint)
                    {
                        ImGui.SameLine();
                    }
                    firstHint = false;
                    ImGui.PushStyleColor(ImGuiCol.Text, risk ? M3.Scheme.Error : M3.Scheme.Success);
                    ImGui.TextUnformatted(hint);
                    ImGui.PopStyleColor();
                }
            }

            ImGui.PopID();
        }
        return resetPF;
    }

    private void DrawEnemyTables()
    {
        if (_mgr.ActiveModule == null)
        {
            M3Widgets.EmptyState("##replay_noenemies", "此处没有启用的首领模块", "敌人按当前模块的对象 ID 分组。", FontAwesomeIcon.Dragon);
            return;
        }

        DrawEnemyTable(_mgr.ActiveModule.PrimaryActor.OID, _mgr.ActiveModule.RelevantEnemies.GetValueOrDefault(_mgr.ActiveModule.PrimaryActor.OID) ?? [_mgr.ActiveModule.PrimaryActor]);
        foreach ((var oid, var list) in _mgr.ActiveModule.RelevantEnemies)
        {
            if (oid != _mgr.ActiveModule.PrimaryActor.OID)
            {
                DrawEnemyTable(oid, list);
            }
        }
    }

    private void DrawEnemyTable(uint oid, List<Actor> actors)
    {
        var moduleInfo = _mgr.ActiveModule != null ? BossModuleRegistry.FindByOID(_mgr.ActiveModule.PrimaryActor.OID) : null;
        var oidName = moduleInfo?.ObjectIDType?.GeneratedEnumName(oid);
        using var node = M3Tree.Node($"##enemy_{oid}", $"{oid:X} {oidName ?? ""}", icon: FontAwesomeIcon.Dragon, defaultOpen: true, trailing: $"{actors.Count}");
        if (!node.Open || actors.Count == 0)
        {
            return;
        }

        using var style = M3Table.PushStyle();
        using var table = ImRaii.Table($"enemy_{oid}", 9, ImGuiTableFlags.Resizable | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
        {
            return;
        }
        SetupActorColumns();
        ImGui.TableHeadersRow();
        foreach (var enemy in actors)
        {
            ImGui.PushID((int)enemy.InstanceID);
            ImGui.TableNextRow();
            DrawCommonColumns(enemy);
            ImGui.PopID();
        }
    }

    private void DrawAllActorsTable()
    {
        M3TextField.Draw("##actor_filter", "按名称或对象 ID 筛选", ref _actorFilter, MathF.Min(360f * M3.Scale, ImGui.GetContentRegionAvail().X));
        ImGui.Dummy(new(0f, M3.Space1));

        using var style = M3Table.PushStyle();
        using var table = ImRaii.Table("actors", 9, ImGuiTableFlags.Resizable | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
        {
            return;
        }
        SetupActorColumns();
        ImGui.TableHeadersRow();
        var filter = _actorFilter.Trim();
        foreach (var actor in _player.WorldState.Actors)
        {
            if (filter.Length > 0 && !actor.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) && !actor.OID.ToString("X").Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            ImGui.PushID((int)actor.InstanceID);
            ImGui.TableNextRow();
            DrawCommonColumns(actor);
            ImGui.PopID();
        }
    }

    private void DrawAI()
    {
        var player = _player.WorldState.Party[_povSlot];
        if (player == null)
        {
            M3Widgets.EmptyState("##replay_noai", "当前视角玩家不在场景中", "通过场地上方的视角按钮选择其他玩家。", FontAwesomeIcon.Robot);
            return;
        }

        using (M3Card.Begin("replay_pathfinding", "寻路", FontAwesomeIcon.Route))
        {
            var rebuild = M3Widgets.RowDragFloat("区域缓冲距离", ref _pfCushion, 0f, 5f, "%.1f y", step: 0.1f);
            rebuild |= M3Widgets.RowDragFloat("技能范围", ref _pfTargetRadius, 3f, 25f, "%.1f y", step: 0.1f);
            rebuild |= M3Widgets.RowCombo("技能身位", ref _pfPositional, itemLabel: UICombo.EnumString);
            if (rebuild)
            {
                ResetPF();
            }
        }

        if (_pfVisu != null && _pfStale && (!_playing || DateTime.Now - _pfBuiltAt >= PFRebuildInterval))
        {
            _pfVisu = null;
        }
        if (_pfVisu == null)
        {
            _hintsBuilder.Update(_pfHints, _povSlot, false);
            _pfVisu = new(_pfHints, _mgr.WorldState, player, _pfTargetRadius, _pfCushion);
            _pfStale = false;
            _pfBuiltAt = DateTime.Now;
        }
        _pfVisu.Draw(_pfTree);
    }

    private void BuildTimeline()
    {
        var r = _player.Replay;
        _tlEntries.Clear();
        _tlPhases.Clear();

        var start = _tlEntries.Count;
        foreach (var e in r.Encounters)
        {
            var killed = false;
            if (e.ParticipantsByOID.TryGetValue(e.OID, out var primaries))
            {
                foreach (var p in primaries)
                {
                    if (p.InstanceID == e.InstanceID)
                    {
                        foreach (var (time, dead) in p.DeadHistory)
                        {
                            killed |= dead && time <= e.Time.End.AddSeconds(1);
                        }
                    }
                }
            }
            var name = ModuleName(e.OID);
            var index = r.Encounters.IndexOf(e) + 1;
            _tlEntries.Add(new(Seconds(e.Time.Start), Seconds(e.Time.End), $"{index}: {name}", $"第 {index} 场：{name}\n持续 {FormatSpan(e.Time.End - e.Time.Start)}，{(killed ? "已击败首领" : "团灭或重置")}，{e.Errors.Count} 个错误\n按住 Ctrl 点击跳转到开战时刻", killed ? TimelineKind.PullKill : TimelineKind.Pull, e.Time.Start, default));

            var phaseEnter = e.Time.Start;
            foreach (var p in e.Phases)
            {
                _tlPhases.Add(new(Seconds(phaseEnter), Seconds(p.Exit), $"P{p.ID + 1}"));
                phaseEnter = p.Exit;
            }
        }
        _tlPulls = (start, _tlEntries.Count - start);

        start = _tlEntries.Count;
        foreach (var e in r.Encounters)
        {
            var enter = e.Time.Start;
            foreach (var st in e.States)
            {
                var actual = (st.Exit - enter).TotalSeconds;
                var delta = actual - st.ExpectedDuration;
                var kind = Math.Abs(delta) <= 1d ? TimelineKind.State : delta > 0d ? TimelineKind.StateLate : TimelineKind.StateEarly;
                var label = st.Name.Length > 0 ? st.Name : $"{st.ID:X}";
                _tlEntries.Add(new(Seconds(enter), Seconds(st.Exit), label, $"{st.ID:X} '{st.Name}'{(st.Comment.Length > 0 ? $" ({st.Comment})" : "")}\n预计 {st.ExpectedDuration:f1} 秒，实际 {actual:f1} 秒 ({(delta >= 0 ? "+" : "")}{delta:f1}s)\n在开战后 {FormatSpan(enter - e.Time.Start)} 进入该状态", kind, enter, default));
                enter = st.Exit;
            }
        }
        _tlStates = (start, _tlEntries.Count - start);

        start = _tlEntries.Count;
        var bossCasts = new List<TimelineEntry>();
        var otherCasts = new List<(TimelineEntry Entry, uint Aid)>();
        foreach (var e in r.Encounters)
        {
            var aidType = BossModuleRegistry.FindByOID(e.OID)?.ActionIDType;
            var oidType = BossModuleRegistry.FindByOID(e.OID)?.ObjectIDType;
            foreach (var (oid, participants) in e.ParticipantsByOID)
            {
                foreach (var p in participants)
                {
                    if (p.Type is ActorType.Player or ActorType.Pet or ActorType.Chocobo or ActorType.Buddy)
                    {
                        continue;
                    }
                    var isBoss = p.InstanceID == e.InstanceID;
                    var sourceName = oidType?.GeneratedEnumName(oid) ?? $"{oid:X}";
                    foreach (var c in p.Casts)
                    {
                        if (c.Time.Start < e.Time.Start || c.Time.Start > e.Time.End)
                        {
                            continue;
                        }
                        var aidName = aidType?.GeneratedEnumName(c.ID.ID) ?? c.ID.Name();
                        var cancelled = c.Time.Duration < c.ExpectedCastTime - 0.5f;
                        var tooltip = $"{aidName} ({c.ID.ID})\n{sourceName} [{p.InstanceID:X}], 读条 {c.ExpectedCastTime:f1} 秒{(cancelled ? $"，在 {c.Time.Duration:f1} 秒后取消" : "")}{(c.Interruptible ? "，可打断" : "")}\n开战后 {FormatSpan(c.Time.Start - e.Time.Start)}\n形状：{ReplayGameData.ActionSummary(c.ID.ID)}";
                        var entry = new TimelineEntry(Seconds(c.Time.Start), Seconds(c.Time.End), aidName, tooltip, TimelineKind.Cast, c.Time.Start, M3Chart.SeriesColor((int)(c.ID.ID % 8u)));
                        if (isBoss)
                        {
                            bossCasts.Add(entry);
                        }
                        else
                        {
                            otherCasts.Add((entry, c.ID.ID));
                        }
                    }
                }
            }
        }
        var hiddenBossCasts = AddCapped(bossCasts, MaxBossCastRows);
        _tlBossCasts = (start, _tlEntries.Count - start);
        _tlBossCastsTooltip = "本场战斗主要对象的读条" + HiddenNote(hiddenBossCasts, "“事件”标签页");
        start = _tlEntries.Count;
        otherCasts.Sort(static (a, b) => a.Entry.Start.CompareTo(b.Entry.Start));
        var folded = new List<(TimelineEntry Entry, uint Aid, int Count)>(otherCasts.Count);
        foreach (var (entry, aid) in otherCasts)
        {
            var merged = false;
            for (var k = folded.Count - 1; k >= 0 && entry.Start - folded[k].Entry.Start < CastFoldWindow; --k)
            {
                var f = folded[k];
                if (f.Aid == aid && Math.Abs(f.Entry.End - entry.End) < CastFoldWindow)
                {
                    folded[k] = (f.Entry, aid, f.Count + 1);
                    merged = true;
                    break;
                }
            }
            if (!merged)
            {
                folded.Add((entry, aid, 1));
            }
        }
        var foldedEntries = new List<TimelineEntry>(folded.Count);
        foreach (var (entry, _, count) in folded)
        {
            foldedEntries.Add(count > 1 ? entry with { Label = $"{entry.Label} x{count}", Tooltip = $"{entry.Tooltip}\n{count} 次相同读条同时开始" } : entry);
        }
        var hiddenOtherCasts = AddCapped(foldedEntries, MaxStackRows);
        _tlOtherCasts = (start, _tlEntries.Count - start);
        _tlOtherCastsTooltip = "本场战斗中其他敌人、辅助对象及物体的读条。同时开始的相同读条合并显示" + HiddenNote(hiddenOtherCasts, "“事件”标签页");

        start = _tlEntries.Count;
        foreach (var e in r.Encounters)
        {
            foreach (var error in e.Errors)
            {
                _tlEntries.Add(new(Seconds(error.Timestamp), Seconds(error.Timestamp), "", $"开战后 {FormatSpan(error.Timestamp - e.Time.Start)} 发生错误\n{error.CompType?.Name ?? "module"}: {error.Message}", TimelineKind.Error, error.Timestamp, default));
            }
        }
        foreach (var p in r.Participants)
        {
            if (p.Type != ActorType.Player)
            {
                continue;
            }
            foreach (var (time, dead) in p.DeadHistory)
            {
                if (dead)
                {
                    _tlEntries.Add(new(Seconds(time), Seconds(time), "", $"{p.NameAt(time).name ?? $"{p.InstanceID:X}"} 死亡\n点击跳转到死亡前 3 秒", TimelineKind.Death, time.AddSeconds(-3), default));
                }
            }
        }
        _tlProblems = (start, _tlEntries.Count - start);

        start = _tlEntries.Count;
        foreach (var (time, text) in r.UserMarkers)
        {
            _tlEntries.Add(new(Seconds(time), Seconds(time), "", $"标记：{text}", TimelineKind.Marker, time, default));
        }
        _tlMarkers = (start, _tlEntries.Count - start);

        start = _tlEntries.Count;
        var tethers = new List<TimelineEntry>();
        foreach (var t in r.Tethers)
        {
            if (IsPlayerSide(t.Source) && IsPlayerSide(t.Target))
            {
                continue;
            }
            var info = InfoAt(t.Time.Start);
            var id = info?.TetherIDType?.GeneratedEnumName(t.ID) is { } tn ? $"{tn} ({t.ID})" : $"{t.ID}";
            tethers.Add(new(Seconds(t.Time.Start), Seconds(t.Time.End), id, $"连线 {id}\n{TimelineName(t.Source, t.Time.Start, info)} -> {TimelineName(t.Target, t.Time.Start, info)}\n持续 {t.Time}", TimelineKind.Tether, t.Time.Start, M3Chart.SeriesColor((int)(t.ID % 8u))));
        }
        var hiddenTethers = AddCapped(tethers, MaxStackRows);
        _tlTethers = (start, _tlEntries.Count - start);
        _tlTethersTooltip = "与敌人或物体相关的连线" + HiddenNote(hiddenTethers, "“事件”标签页");

        start = _tlEntries.Count;
        foreach (var icon in r.Icons)
        {
            var info = InfoAt(icon.Timestamp);
            var id = info?.IconIDType?.GeneratedEnumName(icon.ID) is { } inm ? $"{inm} ({icon.ID})" : $"{icon.ID}";
            _tlEntries.Add(new(Seconds(icon.Timestamp), Seconds(icon.Timestamp), "", $"{TimelineName(icon.Source, icon.Timestamp, info)} 的图标 {id}", TimelineKind.Icon, icon.Timestamp, M3Chart.SeriesColor((int)(icon.ID % 8u))));
        }
        _tlIcons = (start, _tlEntries.Count - start);

        start = _tlEntries.Count;
        foreach (var m in r.MapEffects)
        {
            _tlEntries.Add(new(Seconds(m.Timestamp), Seconds(m.Timestamp), "", $"地图效果 {m.Index:X2} = {m.State:X8}", TimelineKind.MapEffect, m.Timestamp, default));
        }
        foreach (var d in r.DirectorUpdates)
        {
            if ((d.UpdateID & 0xFFFFFFF0) is not (0x80000000 or 0x40000000))
            {
                _tlEntries.Add(new(Seconds(d.Timestamp), Seconds(d.Timestamp), "", $"副本控制器 {d.UpdateID:X8}：{d.Param1:X} {d.Param2:X} {d.Param3:X} {d.Param4:X}", TimelineKind.Director, d.Timestamp, default));
            }
        }
        _tlEnvironment = (start, _tlEntries.Count - start);
    }

    private void BuildComponentLane(ModulePass.Result result)
    {
        _componentsLaneBuilt = true;
        var start = _tlEntries.Count;
        var spans = new List<TimelineEntry>(result.Components.Count);
        foreach (var c in result.Components)
        {
            var color = M3Chart.SeriesColor((int)((uint)StableHash(c.FullName) % 8u));
            spans.Add(new(Seconds(c.Start), Seconds(c.End), c.Name, $"{c.Module} 中的 {c.Name}\n{c.FullName}\n持续 {(c.End - c.Start).TotalSeconds:f1} 秒\n按住 Ctrl 点击跳转到添加时刻", TimelineKind.Component, c.Start, color));
        }
        var hidden = AddCapped(spans, MaxStackRows);
        _tlComponents = (start, _tlEntries.Count - start);
        _tlComponentsTooltip = "模块中各组件的存在时间，来自后台运行日志的结果" + HiddenNote(hidden, "模块 > 历史");
    }

    private int AddCapped(List<TimelineEntry> items, int maxRows)
    {
        items.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        var rowEnds = new List<double>(maxRows);
        var hidden = 0;
        foreach (var e in items)
        {
            var row = -1;
            for (var r = 0; r < rowEnds.Count; ++r)
            {
                if (rowEnds[r] <= e.Start)
                {
                    row = r;
                    break;
                }
            }
            if (row < 0)
            {
                if (rowEnds.Count >= maxRows)
                {
                    ++hidden;
                    continue;
                }
                rowEnds.Add(e.End);
            }
            else
            {
                rowEnds[row] = e.End;
            }
            _tlEntries.Add(e);
        }
        return hidden;
    }

    private static string HiddenNote(int hidden, string where) => hidden > 0 ? $"\n重叠超过 {MaxStackRows} 行，另有 {hidden} 项未绘制，请查看{where}" : "";

    private static int StableHash(string text)
    {
        var hash = 17;
        foreach (var ch in text)
        {
            hash = hash * 31 + ch;
        }
        return hash & 0x7FFFFFFF;
    }

    private BossModuleRegistry.Info? InfoAt(DateTime t) => EncounterAt(t) is { } enc ? BossModuleRegistry.FindByOID(enc.OID) : null;

    private static bool IsPlayerSide(Replay.Participant? p) => p != null && p.Type is ActorType.Player or ActorType.Pet or ActorType.Chocobo or ActorType.Buddy;

    private static string TimelineName(Replay.Participant? p, DateTime t, BossModuleRegistry.Info? info)
    {
        if (p == null)
        {
            return "无人";
        }
        if (p.Type == ActorType.Player)
        {
            return p.NameAt(t).name is { Length: > 0 } n ? n : $"玩家 {p.InstanceID & 0xFFFF:X4}";
        }
        return info?.ObjectIDType?.GeneratedEnumName(p.OID) ?? (p.NameAt(t).name is { Length: > 0 } name ? $"{name} ({p.OID:X})" : $"{p.OID:X}");
    }

    private double Seconds(DateTime t) => (t - _first).TotalSeconds;

    private static string ModuleName(uint oid) => BossModuleRegistry.FindByOID(oid)?.ModuleType.Name ?? $"{oid:X}";

    private Replay.Encounter? EncounterAt(DateTime t)
    {
        var encs = _player.Replay.Encounters;
        for (var i = 0; i < encs.Count; ++i)
        {
            if (encs[i].Time.Start <= t && encs[i].Time.End >= t)
            {
                return encs[i];
            }
        }
        return null;
    }

    private Replay.Encounter? EncounterFor(BossModule module)
    {
        var encs = _player.Replay.Encounters;
        Replay.Encounter? best = null;
        for (var i = 0; i < encs.Count; ++i)
        {
            if (encs[i].InstanceID == module.PrimaryActor.InstanceID)
            {
                best = encs[i];
                if (encs[i].Time.Start <= _curTime && encs[i].Time.End >= _curTime)
                {
                    break;
                }
            }
        }
        return best;
    }

    private void FitToPull()
    {
        if (EncounterAt(_curTime) is { } enc)
        {
            _timeline.Show(Seconds(enc.Time.Start) - 5d, Seconds(enc.Time.End) + 5d);
        }
        else
        {
            _timeline.Fit();
        }
    }

    private void JumpState(int direction, DeferUntil defer)
    {
        var now = PlayheadTime;
        if (EncounterAt(now) is not { } enc)
        {
            return;
        }

        var target = default(DateTime?);
        var boundary = enc.Time.Start;
        var epsilon = TimeSpan.FromMilliseconds(1);
        for (var i = -1; i < enc.States.Count; ++i)
        {
            if (i >= 0)
            {
                boundary = enc.States[i].Exit;
            }
            if (direction < 0 && boundary < now - epsilon)
            {
                target = boundary;
            }
            else if (direction > 0 && boundary > now + epsilon)
            {
                target = boundary;
                break;
            }
        }

        if (target is { } t)
        {
            RequestSeek(t, defer);
        }
    }

    private void SetPOV(int slot)
    {
        _povSlot = slot;
        _rmm.PlayerSlot = slot;
        ResetPF();
    }

    private void ShowNotice(string text, M3Severity severity = M3Severity.Neutral)
    {
        M3Snackbar.Show(text, severity: severity);
    }

    private static string FormatSpan(TimeSpan span)
    {
        var sign = span < TimeSpan.Zero ? "-" : "";
        span = span.Duration();
        return $"{sign}{(int)span.TotalMinutes}:{span.Seconds:D2}.{span.Milliseconds:D3}";
    }

    private void TogglePlay()
    {
        ApplyDeferredSeek(true);
        if (!_playing && _curTime >= _last)
        {
            MoveTo(EncounterAt(_curTime)?.Time.Start ?? _first);
        }
        _playing = !_playing;
        _prevFrame = DateTime.Now;
    }

    private DateTime PlayheadTime => _deferredSeek ?? _curTime;

    private void Seek(DateTime t) => RequestSeek(t, DeferUntil.None);

    private void RequestSeek(DateTime t, DeferUntil defer)
    {
        _playing = false;
        t = t < _first ? _first : t > _last ? _last : t;
        if (defer != DeferUntil.None && t < _curTime)
        {
            _deferredSeek = t;
            if (defer == DeferUntil.ScrubEnd)
            {
                _deferScrub = true;
            }
            else
            {
                _deferKeys = true;
            }
            return;
        }
        ClearDeferredSeek();
        MoveTo(t);
    }

    private void ApplyDeferredSeek(bool force = false)
    {
        if (_deferredSeek is not { } t)
        {
            return;
        }
        if (!force && (_deferScrub && _scrubbing || _deferKeys && (ImGui.IsKeyDown(ImGuiKey.LeftArrow) || ImGui.IsKeyDown(ImGuiKey.PageUp))))
        {
            return;
        }
        ClearDeferredSeek();
        MoveTo(t);
    }

    private void ClearDeferredSeek()
    {
        _deferredSeek = null;
        _deferScrub = false;
        _deferKeys = false;
    }

    private void BindStateMachineWindows()
    {
        for (var i = _smWindows.Count - 1; i >= 0; --i)
        {
            var w = _smWindows[i];
            if (!w.IsOpen)
            {
                _smWindows.RemoveAt(i);
                continue;
            }
            var active = _mgr.ActiveModule;
            var module = active != null && active.GetType() == w.ModuleType ? active : _mgr.LoadedModules.Find(m => m.GetType() == w.ModuleType);
            w.Bind(module?.StateMachine);
        }
    }

    private void MoveTo(DateTime t)
    {
        if (t < _player.WorldState.CurrentTime)
        {
            _rmm.Dispose();
            _hintsBuilder.Dispose();
            _zmm.Dispose();
            _mgr.Dispose();
            _player.Reset();
            ResetPF();
            _mgr = new(_player.WorldState, quiet: true);
            _zmm = new(_player.WorldState);
            _hintsBuilder = new(_player.WorldState, _mgr, _zmm, null);
            _rmm = new(_plans, _mgr, _hints) { PlayerSlot = _povSlot };
            ReplayPlayer.Checkpoint? checkpoint = null;
            for (var i = _checkpoints.Count - 1; i >= 0; --i)
            {
                if (_checkpoints[i].Timestamp <= t)
                {
                    checkpoint = _checkpoints[i];
                    break;
                }
            }
            if (checkpoint != null)
            {
                _player.ApplyCheckpoint(checkpoint);
                _mgr.Update();
            }
        }
        _player.AdvanceTo(t, OnFrameAdvanced);
        _curTime = t;
        _pfStale = true;
    }

    private void OnFrameAdvanced()
    {
        _mgr.Update();
        var now = _player.WorldState.CurrentTime;
        if ((_checkpoints.Count == 0 || now >= _checkpoints[^1].Timestamp.AddSeconds(CheckpointInterval)) && CanCheckpoint())
        {
            _checkpoints.Add(_player.CreateCheckpoint());
        }
    }

    private bool CanCheckpoint()
    {
        if (_zmm.ActiveModule != null)
        {
            return false;
        }
        for (var i = 0; i < _mgr.LoadedModules.Count; ++i)
        {
            var m = _mgr.LoadedModules[i];
            if (m.StateMachine.ActiveState != null || m.Components.Count != 0)
            {
                return false;
            }
        }
        for (var i = 0; i < _mgr.PendingModules.Count; ++i)
        {
            var m = _mgr.PendingModules[i];
            if (m.StateMachine.ActiveState != null || m.Components.Count != 0)
            {
                return false;
            }
        }
        return true;
    }

    private void Rewind(float seconds, DeferUntil defer = DeferUntil.None) => RequestSeek(PlayheadTime.AddSeconds(-seconds), defer);

    private void Forward(float seconds, DeferUntil defer = DeferUntil.None) => RequestSeek(PlayheadTime.AddSeconds(seconds), defer);

    private void AdvanceNextFrame(DeferUntil defer = DeferUntil.None)
    {
        var ops = _player.Replay.Ops;
        var i = FirstOpAfter(PlayheadTime);
        if (i < ops.Count)
        {
            RequestSeek(ops[i].Timestamp, defer);
        }
        else
        {
            _playing = false;
        }
    }

    private void RewindPrevFrame(DeferUntil defer = DeferUntil.None)
    {
        var ops = _player.Replay.Ops;
        var i = FirstOpAfter(PlayheadTime) - 1;
        if (i < 0)
        {
            _playing = false;
            return;
        }
        var current = ops[i].Timestamp;
        while (i >= 0 && ops[i].Timestamp >= current)
        {
            --i;
        }
        if (i >= 0)
        {
            RequestSeek(ops[i].Timestamp, defer);
        }
        else
        {
            _playing = false;
        }
    }

    private int FirstOpAfter(DateTime t)
    {
        var ops = _player.Replay.Ops;
        var lo = 0;
        var hi = ops.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >> 1;
            if (ops[mid].Timestamp <= t)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }
        return lo;
    }

    private void ResetPF() => _pfVisu = null;

    private void OpenFolder()
    {
        var dir = new FileInfo(_player.Replay.Path).Directory;
        if (dir == null || !dir.Exists)
        {
            ShowNotice("日志文件夹已不存在", M3Severity.Error);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(dir.FullName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Service.Log($"Error opening directory {dir}: {ex}");
            ShowNotice("无法打开文件夹", M3Severity.Error);
        }
    }

    private void SplitLog()
    {
        if (_player.Replay.Ops.Count == 0 || _exporting)
        {
            return;
        }

        var replay = _player.Replay;
        var splitTime = _curTime;
        var dir = new FileInfo(replay.Path).Directory!;
        _exporting = true;
        ShowNotice("正在拆分日志…");
        _ = Task.Run(() =>
        {
            try
            {
                var player = new ReplayPlayer(replay);
                player.WorldState.Frame.Timestamp = replay.Ops[0].Timestamp;
                using (var relogger = new ReplayRecorder(player.WorldState, ReplayLogFormat.BinaryCompressed, false, dir, "Before", false))
                {
                    player.AdvanceTo(splitTime, static () => { });
                }

                using (var relogger = new ReplayRecorder(player.WorldState, ReplayLogFormat.BinaryCompressed, true, dir, "After", false))
                {
                    player.AdvanceTo(DateTime.MaxValue, static () => { });
                }
                ShowNotice("已将前后两份日志（Before 和 After）保存至原日志所在文件夹", M3Severity.Success);
            }
            catch (Exception ex)
            {
                Service.Log($"Failed to split replay {replay.Path}: {ex}");
                ShowNotice("拆分日志失败，请查看 Dalamud 日志", M3Severity.Error);
            }
            finally
            {
                _exporting = false;
            }
        });
    }

    private void IsolateEncounter()
    {
        if (_player.Replay.Ops.Count == 0 || _exporting)
        {
            return;
        }

        var replay = _player.Replay;
        var enc = replay.Encounters.Find(e => e.Time.Start <= _curTime && e.Time.End >= _curTime);
        if (enc == null)
        {
            ShowNotice("请先将播放位置移至战斗中", M3Severity.Warning);
            return;
        }

        var primaryActorName = enc.ParticipantsByOID.TryGetValue(enc.OID, out var primary) && primary.Count > 0 ? primary[0].NameAt(enc.Time.Start).name : null;
        var dir = new FileInfo(replay.Path).Directory!;
        var prefix = $"Encounter_{Utils.StringToIdentifier(primaryActorName ?? "未知")}";
        _exporting = true;
        ShowNotice("正在保存本场战斗…");
        _ = Task.Run(() =>
        {
            try
            {
                var player = new ReplayPlayer(replay);
                player.WorldState.Frame.Timestamp = replay.Ops[0].Timestamp;
                player.AdvanceTo(enc.Time.Start, static () => { });
                using var relogger = new ReplayRecorder(player.WorldState, ReplayLogFormat.BinaryCompressed, true, dir, prefix, false);
                player.AdvanceTo(enc.Time.End, static () => { });
                ShowNotice($"已将本场战斗另存为 {prefix}", M3Severity.Success);
            }
            catch (Exception ex)
            {
                Service.Log($"Failed to isolate encounter from replay {replay.Path}: {ex}");
                ShowNotice("保存本场战斗失败，请查看 Dalamud 日志", M3Severity.Error);
            }
            finally
            {
                _exporting = false;
            }
        });
    }
}
