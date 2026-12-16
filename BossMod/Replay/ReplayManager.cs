using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;
using System.IO;
using System.Threading;

namespace BossMod;

public sealed class ReplayManager(PlanDatabase plans, string logDirectory) : IDisposable
{
    private sealed class ReplayEntry : IDisposable
    {
        public string Path;
        public float Progress;
        public CancellationTokenSource Cancel = new();
        public Task<Replay> Replay;
        public Replays.Visualization.ReplayDetailsWindow? Window;
        public bool AutoShowWindow;
        public bool Selected;
        public bool Disposed;
        public bool Disposing;
        public DateTime? InitialTime;

        public ReplayEntry(string path, bool autoShow, SemaphoreSlim parseThrottle, DateTime? initialTime = null)
        {
            Path = path;
            AutoShowWindow = autoShow;
            InitialTime = initialTime;

            var tcs = new TaskCompletionSource<Replay>(TaskCreationOptions.RunContinuationsAsynchronously);
            Replay = tcs.Task;
            _ = parseThrottle.WaitAsync(Cancel.Token).ContinueWith(t =>
            {
                if (t.IsCanceled || Cancel.IsCancellationRequested)
                {
                    tcs.TrySetResult(new());
                    return;
                }

                var result = new Replay();
                try
                {
                    result = ReplayParserLog.Parse(path, ref Progress, Cancel.Token);
                }
                catch (Exception ex)
                {
                    Service.Log($"[ReplayManager] Parse failed for {path}: {ex}");
                }
                finally
                {
                    try
                    {
                        parseThrottle.Release();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    tcs.TrySetResult(result);
                }
            }, TaskScheduler.Default);
        }

        public void Dispose()
        {
            if (Disposing)
            {
                return;
            }
            Disposing = true;
            Window?.Dispose();
            Cancel.Cancel();
            Disposed = true;
            _ = Replay.ContinueWith(static (t, s) =>
            {
                ((CancellationTokenSource)s!).Dispose();
                t.Dispose();
            }, Cancel, TaskScheduler.Default);
        }

        public void Show(PlanDatabase plans)
        {
            Window ??= new(Replay.Result, plans, InitialTime);
            Window.IsOpen = true;
            Window.Restore();
            Window.BringToFront();
        }
    }

    private sealed record class AnalysisEntry(string Identifier, List<ReplayEntry> Replays) : IDisposable
    {
        public Replays.Analysis.AnalysisManager? Analysis;
        public UISimpleWindow? Window;
        public bool Disposed;

        public void Dispose()
        {
            Window?.Dispose();
            Analysis?.Dispose();
            Disposed = true;
        }

        public void Show()
        {
            if (Analysis == null)
            {
                var loaded = new List<Replay>(Replays.Count);
                for (var i = 0; i < Replays.Count; ++i)
                {
                    var r = Replays[i];
                    if (r.Replay.IsCompletedSuccessfully && r.Replay.Result.Ops.Count > 0)
                    {
                        loaded.Add(r.Replay.Result);
                    }
                }
                Analysis = new(loaded);
            }
            Window ??= new($"多份日志：{Identifier}", Analysis.Draw, false, new(1200f, 800f));
            Window.IsOpen = true;
        }
    }

    private readonly List<ReplayEntry> _replayEntries = [];
    private readonly List<AnalysisEntry> _analysisEntries = [];
    private readonly SemaphoreSlim _parseThrottle = new(Math.Max(1, Environment.ProcessorCount / 2));
    private int _nextAnalysisId;
    private int _activeConversions;
    private string _path = "";
    private bool _convertAnonymize;
    private FileDialog? _fileDialog;
    private string _logDirectory = logDirectory;
    private readonly PlanDatabase _plans = plans;

    public void SetLogDirectory(string logDirectory) => _logDirectory = logDirectory;

    public void Dispose()
    {
        for (var i = 0; i < _analysisEntries.Count; ++i)
        {
            _analysisEntries[i].Dispose();
        }

        var pending = new List<Task>(_replayEntries.Count);
        for (var i = 0; i < _replayEntries.Count; ++i)
        {
            var e = _replayEntries[i];
            pending.Add(e.Replay);
            e.Dispose();
        }
        var allCompleted = true;
        if (pending.Count > 0)
        {
            try
            {
                allCompleted = Task.WhenAll(pending).Wait(TimeSpan.FromSeconds(5));
            }
            catch (Exception ex)
            {
                allCompleted = false;
                Service.Log($"[ReplayManager] Error waiting for replay parse shutdown: {ex}");
            }
        }
        if (allCompleted)
        {
            _parseThrottle.Dispose();
        }
    }

    public void Update()
    {
        // remove disposed entries
        _replayEntries.RemoveAll(static e => e.Disposed);
        _analysisEntries.RemoveAll(static e => e.Disposed);

        // auto-show replay windows that are now ready
        for (var i = 0; i < _replayEntries.Count; ++i)
        {
            var e = _replayEntries[i];
            if (e.AutoShowWindow && e.Window == null && e.Replay.IsCompletedSuccessfully && e.Replay.Result.Ops.Count > 0)
            {
                e.Show(_plans);
            }
        }
        // auto-show analysis windows that are now ready, auto dispose entries that had their windows closed
        for (var i = 0; i < _analysisEntries.Count; ++i)
        {
            var e = _analysisEntries[i];
            if (e.Analysis == null && AllReplaysCompleted(e.Replays))
            {
                e.Show();
            }
            if (e.Window != null && !e.Window.IsOpen)
            {
                e.Dispose();
            }
        }
    }

    public void Draw()
    {
        using (M3Card.Begin("replay_import", "打开回放", FontAwesomeIcon.FolderOpen))
        {
            DrawNewEntry();
            var active = Volatile.Read(ref _activeConversions);
            if (active > 0)
            {
                M3Text.Draw(active == 1 ? "正在转换 1 个回放…" : $"正在转换 {active} 个回放…", M3TextStyle.Muted);
                M3Widgets.LinearProgressIndeterminate(new(ContentWidth(), 4f * M3.Scale));
            }
        }

        using (M3Card.Begin("replay_entries", "已加载的回放", FontAwesomeIcon.List))
        {
            if (_replayEntries.Count == 0)
            {
                M3Widgets.EmptyState("##no_replays", "尚未加载回放", "打开一个回放文件，或从文件夹加载回放。", FontAwesomeIcon.FolderOpen);
            }
            else
            {
                DrawEntriesOperations();
                DrawEntries();
            }
        }

        if (_fileDialog?.Draw() ?? false)
        {
            if (_fileDialog.GetIsOk())
            {
                var results = _fileDialog.GetResults();
                _path = results.Count > 0 ? results[0] : "";
                _logDirectory = _fileDialog.GetCurrentPath();
            }
            _fileDialog.Hide();
            _fileDialog = null;
        }
    }

    private static float ContentWidth()
        => MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);

    internal static bool ActionButton(ref M3Flow flow, string id, string label, M3ButtonStyle style, FontAwesomeIcon icon, bool enabled = true)
    {
        flow.Next(M3Widgets.ButtonWidth(icon, label));
        return M3Widgets.Button(id, label, style, icon, enabled: enabled);
    }

    private void DrawEntries()
    {
        var disposed = false;
        foreach (var entry in _replayEntries)
        {
            if (entry.Disposed)
            {
                continue;
            }

            using var id = ImRaii.PushId(entry.Path);
            M3Widgets.Divider();
            var filename = Path.GetFileName(entry.Path);
            if (string.IsNullOrEmpty(filename))
            {
                filename = entry.Path;
            }

            var labelWidth = MathF.Max(1f, ContentWidth() - M3Widgets.CheckboxHitSize().X - 8f * M3.Scale);
            var label = M3Navigation.Truncate(filename, labelWidth);
            M3Widgets.LabeledCheckbox($"{label}###select", ref entry.Selected, tooltip: entry.Path);
            M3Text.Draw(entry.Path, M3TextStyle.Muted, wrap: true);

            var flow = new M3Flow();
            var loading = !entry.Replay.IsCompleted;
            if (loading)
            {
                var progress = Math.Clamp(Volatile.Read(ref entry.Progress), 0f, 1f);
                M3Text.Draw($"正在加载回放（{progress:P0}）", M3TextStyle.Muted);
                M3Widgets.LinearProgress(new(ContentWidth(), 4f * M3.Scale), progress);
            }
            else if (!entry.Replay.IsCompletedSuccessfully || entry.Replay.Result.Ops.Count == 0)
            {
                M3Text.Draw("无法加载此回放。", M3TextStyle.Error);
            }
            else
            {
                if (ActionButton(ref flow, "##show", "查看", M3ButtonStyle.Tonal, FontAwesomeIcon.Play))
                {
                    entry.Show(_plans);
                }

                if (ActionButton(ref flow, "##convert", "转换", M3ButtonStyle.Outlined, FontAwesomeIcon.ExchangeAlt))
                {
                    M3Menu.Open("##formats");
                }

                DrawConversionMenu(entry.Replay.Result);
            }

            if (ActionButton(ref flow, "##unload", loading ? "取消加载" : "卸载", M3ButtonStyle.Text, FontAwesomeIcon.Times))
            {
                entry.Dispose();
                foreach (var analysis in _analysisEntries)
                {
                    if (!analysis.Disposed && analysis.Replays.Contains(entry))
                    {
                        analysis.Dispose();
                    }
                }
                disposed = true;
            }
        }

        if (disposed)
        {
            Plugin.GarbageCollection();
        }
    }

    private void DrawConversionMenu(Replay replay)
    {
        using var menu = M3Menu.Begin("##formats");
        if (!menu.IsOpen)
        {
            return;
        }

        if (M3Menu.Item("##verbose", "详细文本"))
        {
            ConvertLog(replay, ReplayLogFormat.TextVerbose, _convertAnonymize);
        }

        if (M3Menu.Item("##short", "简短文本"))
        {
            ConvertLog(replay, ReplayLogFormat.TextCondensed, _convertAnonymize);
        }

        if (M3Menu.Item("##uncompressed", "未压缩二进制"))
        {
            ConvertLog(replay, ReplayLogFormat.BinaryUncompressed, _convertAnonymize);
        }

        if (M3Menu.Item("##compressed", "压缩二进制"))
        {
            ConvertLog(replay, ReplayLogFormat.BinaryCompressed, _convertAnonymize);
        }

        M3Menu.Divider();
        M3Widgets.LabeledCheckbox("转换时匿名化", ref _convertAnonymize);
    }

    private void DrawEntriesOperations()
    {
        var numSelected = 0;
        var numLoaded = 0;
        foreach (var entry in _replayEntries)
        {
            if (!entry.Disposed)
            {
                ++numLoaded;
                if (entry.Selected)
                {
                    ++numSelected;
                }
            }
        }

        M3Text.Draw($"已选择 {numSelected} / {numLoaded} 项", M3TextStyle.Muted);
        var flow = new M3Flow();
        var selectAll = numSelected < numLoaded;
        if (ActionButton(ref flow, "##select_all", selectAll ? "全选" : "取消全选", M3ButtonStyle.Text, FontAwesomeIcon.CheckSquare, numLoaded > 0))
        {
            foreach (var entry in _replayEntries)
            {
                entry.Selected = !entry.Disposed && selectAll;
            }
        }

        if (ActionButton(ref flow, "##analyze_selected", "分析所选项", M3ButtonStyle.Tonal, FontAwesomeIcon.ChartLine, numSelected > 0))
        {
            var selected = new List<ReplayEntry>(numSelected);
            foreach (var entry in _replayEntries)
            {
                if (!entry.Disposed && entry.Selected)
                {
                    selected.Add(entry);
                }
            }
            _analysisEntries.Add(new((++_nextAnalysisId).ToString(), selected));
        }

        if (ActionButton(ref flow, "##unload_selected", "卸载所选项", M3ButtonStyle.Text, FontAwesomeIcon.Times, numSelected > 0))
        {
            UnloadReplays(onlySelected: true);
        }

        if (ActionButton(ref flow, "##unload_all", "全部卸载", M3ButtonStyle.Text, FontAwesomeIcon.Times, numLoaded > 0))
        {
            UnloadReplays(onlySelected: false);
        }
    }

    private void UnloadReplays(bool onlySelected)
    {
        foreach (var analysis in _analysisEntries)
        {
            if (analysis.Disposed)
            {
                continue;
            }

            foreach (var entry in analysis.Replays)
            {
                if (!onlySelected || entry.Selected)
                {
                    analysis.Dispose();
                    break;
                }
            }
        }

        foreach (var entry in _replayEntries)
        {
            if (!entry.Disposed && (!onlySelected || entry.Selected))
            {
                entry.Dispose();
            }
        }

        Plugin.GarbageCollection();
    }

    private void DrawNewEntry()
    {
        M3Widgets.TextField("##replay_path", "文件或文件夹路径", ref _path, ContentWidth(), 500);
        var flow = new M3Flow();
        if (ActionButton(ref flow, "##browse", "浏览", M3ButtonStyle.Outlined, FontAwesomeIcon.FolderOpen))
        {
            if (_fileDialog == null)
            {
                _fileDialog = new FileDialog("select_log", "选择文件或文件夹", "日志文件{.log},所有文件{.*}", _logDirectory, "", ".log", 1, false, ImGuiFileDialogFlags.SelectOnly);
                _fileDialog.SelectionChanged += static (e, s) => { };
            }
            _fileDialog.Show();
        }

        var cleanPath = GetCleanPath();
        var hasPath = cleanPath.Length > 0;
        if (ActionButton(ref flow, "##open", "打开", M3ButtonStyle.Filled, FontAwesomeIcon.Play, hasPath && !HasReplayEntry(cleanPath)))
        {
            _path = cleanPath;
            _replayEntries.Add(new(cleanPath, true, _parseThrottle));
        }

        if (ActionButton(ref flow, "##load_all", "全部加载", M3ButtonStyle.Tonal, FontAwesomeIcon.FileImport, hasPath))
        {
            _path = cleanPath;
            LoadAll(cleanPath);
        }

        if (ActionButton(ref flow, "##analyze_all", "全部分析", M3ButtonStyle.Text, FontAwesomeIcon.ChartLine, hasPath && !HasAnalysisEntry(cleanPath)))
        {
            _path = cleanPath;
            var replays = LoadAll(cleanPath);
            if (replays.Count > 0)
            {
                _analysisEntries.Add(new(cleanPath, replays));
            }
        }
    }

    private string GetCleanPath() => _path.Length >= 2 && _path.StartsWith('"') && _path.EndsWith('"') ? _path[1..^1] : _path;

    private bool HasReplayEntry(string path)
    {
        for (var i = 0; i < _replayEntries.Count; ++i)
        {
            if (_replayEntries[i].Path == path)
            {
                return true;
            }
        }
        return false;
    }

    private bool HasAnalysisEntry(string identifier)
    {
        for (var i = 0; i < _analysisEntries.Count; ++i)
        {
            if (_analysisEntries[i].Identifier == identifier)
            {
                return true;
            }
        }
        return false;
    }

    private static bool AllReplaysCompleted(List<ReplayEntry> replays)
    {
        for (var i = 0; i < replays.Count; ++i)
        {
            if (!replays[i].Replay.IsCompleted)
            {
                return false;
            }
        }
        return true;
    }

    private List<ReplayEntry> LoadAll(string path)
    {
        try
        {
            var res = new List<ReplayEntry>();
            var di = new DirectoryInfo(path);
            var pattern = "*.log";
            if (!di.Exists && (di.Parent?.Exists ?? false))
            {
                pattern = di.Name;
                di = di.Parent;
            }
            foreach (var fi in di.EnumerateFiles(pattern, new EnumerationOptions { RecurseSubdirectories = true }))
            {
                ReplayEntry? r = null;
                for (var i = 0; i < _replayEntries.Count; ++i)
                {
                    if (_replayEntries[i].Path == fi.FullName)
                    {
                        r = _replayEntries[i];
                        break;
                    }
                }
                if (r == null)
                {
                    r = new ReplayEntry(fi.FullName, false, _parseThrottle);
                    _replayEntries.Add(r);
                }
                res.Add(r);
            }
            return res;
        }
        catch (Exception e)
        {
            Service.Log($"Failed to read {path}: {e}");
            return [];
        }
    }

    private void ConvertLog(Replay r, ReplayLogFormat format, bool anonymize)
    {
        if (r.Ops.Count == 0)
        {
            return;
        }

        var outDir = new DirectoryInfo(_logDirectory);
        Interlocked.Increment(ref _activeConversions);
        _ = Task.Run(() =>
        {
            try
            {
                var player = new ReplayPlayer(r);
                player.WorldState.Frame.Timestamp = r.Ops[0].Timestamp; // so that we get correct name etc.
                using var relogger = new ReplayRecorder(player.WorldState, format, false, outDir, format.ToString(), anonymize);
                player.AdvanceTo(DateTime.MaxValue, static () => { });
            }
            catch (Exception ex)
            {
                Service.Log($"Failed to convert replay {r.Path}: {ex}");
            }
            finally
            {
                Interlocked.Decrement(ref _activeConversions);
            }
        });
    }
}
