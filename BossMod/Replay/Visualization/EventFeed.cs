using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;
using System.Threading;

namespace BossMod.Replays.Visualization;

sealed class EventFeed(Replay replay) : IDisposable
{
    [Flags]
    public enum Kind : ushort
    {
        None = 0,
        Cast = 1 << 0,
        Action = 1 << 1,
        Spawn = 1 << 2,
        Targetable = 1 << 3,
        Death = 1 << 4,
        Status = 1 << 5,
        Tether = 1 << 6,
        Icon = 1 << 7,
        MapEffect = 1 << 8,
        Director = 1 << 9,
        Objects = 1 << 10,
        Yell = 1 << 11,
        Model = 1 << 12,
        Zone = 1 << 13
    }

    public readonly record struct Row(DateTime Time, Kind Kind, string Key, string Detail, string Tooltip, int Count);

    private sealed class Feed(DateTime start, List<Row> rows, Dictionary<Kind, int> counts)
    {
        public readonly DateTime Start = start;
        public readonly List<Row> Rows = rows;
        public readonly Dictionary<Kind, int> Counts = counts;
    }

    private static readonly (Kind Kind, string Label, FontAwesomeIcon Icon, string Tooltip)[] _kinds =
    [
        (Kind.Cast, "读条", FontAwesomeIcon.Bolt, "敌方读条：读条时间、目标或位置、朝向，标记已取消和可打断的读条"),
        (Kind.Action, "技能", FontAwesomeIcon.Crosshairs, "已结算的敌方技能及其命中的队员人数"),
        (Kind.Status, "状态", FontAwesomeIcon.Tag, "来自敌人或环境的状态"),
        (Kind.Spawn, "出现", FontAwesomeIcon.PlusCircle, "出现的敌人、辅助对象和物体"),
        (Kind.Targetable, "可选中状态", FontAwesomeIcon.Bullseye, "对象变为可选中或不可选中"),
        (Kind.Death, "死亡", FontAwesomeIcon.SkullCrossbones, "玩家和敌人死亡"),
        (Kind.Tether, "连线", FontAwesomeIcon.Link, "对象之间的连线"),
        (Kind.Icon, "图标", FontAwesomeIcon.Star, "头顶标记"),
        (Kind.MapEffect, "地图效果", FontAwesomeIcon.Map, "按索引和状态显示场地变化"),
        (Kind.Director, "副本控制器", FontAwesomeIcon.Film, "副本控制器更新，不含频繁的例行记录"),
        (Kind.Objects, "物体", FontAwesomeIcon.Cube, "事件物体的动画和事件状态"),
        (Kind.Yell, "喊话", FontAwesomeIcon.CommentDots, "NPC 喊话及内容"),
        (Kind.Model, "模型", FontAwesomeIcon.Male, "敌方模型和动画状态变化"),
        (Kind.Zone, "区域", FontAwesomeIcon.Globe, "区域变化")
    ];

    private static readonly M3Segment[] _scopeSegments =
    [
        new("本场战斗", FontAwesomeIcon.Flag, "仅显示当前播放位置所在的战斗"),
        new("整份日志", FontAwesomeIcon.File, "日志中的所有内容")
    ];

    private const double FoldWindow = 0.35;

    private readonly CancellationTokenSource _cancel = new();
    private readonly Dictionary<Replay.Encounter, Task<Feed>> _pulls = [];
    private Task<Feed>? _whole;
    private bool _wholeLog;
    private bool _follow = true;
    private string _search = "";
    private Kind _hidden;
    private readonly List<int> _filtered = [];
    private (Feed? Feed, string Search, Kind Hidden) _filterKey;
    private int _lastCurrent = -1;

    public void Dispose()
    {
        _cancel.Cancel();
        _cancel.Dispose();
    }

    public void Draw(DateTime now, Replay.Encounter? playheadPull, Action<DateTime> seek)
    {
        var scale = M3.Scale;
        var picked = M3Widgets.SegmentedButtons("##feed_scope", _scopeSegments, _wholeLog ? 1 : 0);
        if (picked >= 0)
        {
            _wholeLog = picked == 1;
            _lastCurrent = -1;
        }

        ImGui.SameLine(0f, M3.Space2);
        if (M3Widgets.Chip("##feed_follow", "跟随播放位置", _follow, FontAwesomeIcon.Crosshairs, "始终显示当前播放位置对应的行"))
        {
            _follow = !_follow;
            _lastCurrent = -1;
        }

        ImGui.SameLine(0f, M3.Space2);
        M3TextField.Draw("##feed_search", "搜索事件", ref _search, MathF.Max(120f * scale, MathF.Min(320f * scale, ImGui.GetContentRegionAvail().X)));

        var pull = _wholeLog ? null : playheadPull;
        if (!_wholeLog && pull == null)
        {
            M3Text.Draw("当前播放位置不在战斗中，正在显示整份日志。", M3TextStyle.Muted);
        }

        var task = GetFeed(pull);
        if (!task.IsCompleted)
        {
            ImGui.Dummy(new(0f, M3.Space2));
            M3Widgets.LinearProgressIndeterminate(new(MathF.Min(320f * scale, ImGui.GetContentRegionAvail().X), 4f * scale));
            M3Text.Draw("正在生成事件列表…", M3TextStyle.Muted);
            return;
        }

        if (!task.IsCompletedSuccessfully)
        {
            M3Text.Draw($"生成事件列表失败：{task.Exception?.InnerException?.Message}", M3TextStyle.Muted);
            return;
        }

        var feed = task.Result;
        DrawKindChips(feed);
        UpdateFilter(feed);

        ImGui.Dummy(new(0f, M3.Space1));
        var avail = ImGui.GetContentRegionAvail();
        if (_filtered.Count == 0)
        {
            M3Widgets.EmptyState("##feed_empty", "没有匹配的事件", feed.Rows.Count == 0 ? "此时间段内没有事件。" : "请清空搜索或重新开启事件分类。", FontAwesomeIcon.Filter);
            return;
        }

        using var style = M3Table.PushStyle();
        using var table = ImRaii.Table("##feed_table", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable, new(avail.X, MathF.Max(80f * scale, avail.Y)));
        if (!table)
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("时间", ImGuiTableColumnFlags.WidthFixed, 72f * scale);
        ImGui.TableSetupColumn("类型", ImGuiTableColumnFlags.WidthFixed, 84f * scale);
        ImGui.TableSetupColumn("事件", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();

        var current = CurrentIndex(feed, now);
        var rowHeight = ImGui.GetTextLineHeight() + ImGui.GetStyle().CellPadding.Y * 2f;
        if (_follow && current != _lastCurrent && current >= 0)
        {
            ImGui.SetScrollY(MathF.Max(0f, current * rowHeight - ImGui.GetWindowHeight() * 0.4f));
        }
        _lastCurrent = current;

        var s = M3.Scheme;
        var clipper = new ImGuiListClipper();
        clipper.Begin(_filtered.Count, rowHeight);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; ++i)
            {
                var row = feed.Rows[_filtered[i]];
                ImGui.TableNextRow(ImGuiTableRowFlags.None, rowHeight);
                if (i == current)
                {
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, M3.U32(s.SecondaryContainer, 0.85f));
                }

                var future = row.Time > now;
                using var dim = ImRaii.PushStyle(ImGuiStyleVar.Alpha, future ? 0.55f : 1f);
                ImGui.TableNextColumn();
                if (ImGui.Selectable($"{FormatTime(row.Time - feed.Start)}##feedrow{i}", false, ImGuiSelectableFlags.SpanAllColumns))
                {
                    seek(row.Time);
                }
                if (ImGui.IsItemHovered())
                {
                    M3Tooltip.Show($"{row.Tooltip}\n\n点击跳转到此处");
                }

                ImGui.TableNextColumn();
                using (ImRaii.PushColor(ImGuiCol.Text, M3.TextColor(KindColor(row.Kind))))
                {
                    ImGui.TextUnformatted(KindLabel(row.Kind));
                }

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(row.Count > 1 ? $"{row.Key}  x{row.Count}" : row.Key);
                if (row.Detail.Length > 0)
                {
                    ImGui.SameLine(0f, M3.Space2);
                    using var muted = ImRaii.PushColor(ImGuiCol.Text, M3.TextColor(s.OnSurfaceVariant));
                    ImGui.TextUnformatted(row.Detail);
                }
            }
        }
        clipper.End();
    }

    private void DrawKindChips(Feed feed)
    {
        var flow = new M3Flow(M3.Space1);
        foreach (var (kind, label, icon, tooltip) in _kinds)
        {
            var count = feed.Counts.GetValueOrDefault(kind);
            if (count == 0)
            {
                continue;
            }
            var text = $"{label} {count}";
            flow.Next(M3Widgets.ChipWidth(text, icon));
            if (M3Widgets.Chip($"##feed_kind_{kind}", text, (_hidden & kind) == 0, icon, tooltip, KindColor(kind)))
            {
                _hidden ^= kind;
            }
        }
    }

    private void UpdateFilter(Feed feed)
    {
        var search = _search.Trim();
        if (ReferenceEquals(_filterKey.Feed, feed) && _filterKey.Search == search && _filterKey.Hidden == _hidden)
        {
            return;
        }

        _filterKey = (feed, search, _hidden);
        _filtered.Clear();
        _lastCurrent = -1;
        for (var i = 0; i < feed.Rows.Count; ++i)
        {
            var row = feed.Rows[i];
            if ((row.Kind & _hidden) != 0)
            {
                continue;
            }
            if (search.Length > 0 && !row.Key.Contains(search, StringComparison.OrdinalIgnoreCase) && !row.Detail.Contains(search, StringComparison.OrdinalIgnoreCase) && !row.Tooltip.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            _filtered.Add(i);
        }
    }

    private int CurrentIndex(Feed feed, DateTime now)
    {
        var lo = 0;
        var hi = _filtered.Count - 1;
        var result = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >> 1;
            if (feed.Rows[_filtered[mid]].Time <= now)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return result;
    }

    private Task<Feed> GetFeed(Replay.Encounter? pull)
    {
        var token = _cancel.Token;
        if (pull == null)
        {
            return _whole ??= Task.Run(() => Build(null, token), token);
        }
        if (!_pulls.TryGetValue(pull, out var task))
        {
            _pulls[pull] = task = Task.Run(() => Build(pull, token), token);
        }
        return task;
    }

    private static string FormatTime(TimeSpan span)
    {
        var sign = span < TimeSpan.Zero ? "-" : "";
        span = span.Duration();
        return $"{sign}{(int)span.TotalMinutes}:{span.Seconds:D2}.{span.Milliseconds:D3}";
    }

    private static string KindLabel(Kind kind)
    {
        foreach (var k in _kinds)
        {
            if (k.Kind == kind)
            {
                return k.Label;
            }
        }
        return kind.ToString();
    }

    public static Vector4 KindColor(Kind kind)
    {
        var s = M3.Scheme;
        return kind switch
        {
            Kind.Cast => M3Chart.SeriesColor(0),
            Kind.Action => M3Chart.SeriesColor(1),
            Kind.Status => M3Chart.SeriesColor(2),
            Kind.Spawn => M3Chart.SeriesColor(3),
            Kind.Targetable => M3Chart.SeriesColor(4),
            Kind.Death => s.Error,
            Kind.Tether => M3Chart.SeriesColor(6),
            Kind.Icon => M3Chart.SeriesColor(5),
            Kind.MapEffect => s.Tertiary,
            Kind.Director => s.Secondary,
            Kind.Yell => s.Primary,
            _ => s.OnSurfaceVariant
        };
    }

    private Feed Build(Replay.Encounter? pull, CancellationToken token)
    {
        var start = pull?.Time.Start ?? replay.Ops[0].Timestamp;
        var end = pull?.Time.End ?? replay.Ops[^1].Timestamp;
        var pullInfo = pull != null ? BossModuleRegistry.FindByOID(pull.OID) : null;
        Replay.Encounter? lastEncounter = null;
        BossModuleRegistry.Info? lastInfo = null;
        BossModuleRegistry.Info? InfoAt(DateTime t)
        {
            if (pull != null)
            {
                return pullInfo;
            }
            if (lastEncounter != null && lastEncounter.Time.Start <= t && lastEncounter.Time.End >= t)
            {
                return lastInfo;
            }
            foreach (var e in replay.Encounters)
            {
                if (e.Time.Start <= t && e.Time.End >= t)
                {
                    lastEncounter = e;
                    lastInfo = BossModuleRegistry.FindByOID(e.OID);
                    return lastInfo;
                }
            }
            return null;
        }
        var raw = new List<(Row Row, int Order)>();
        bool InRange(DateTime t) => t >= start && t <= end;
        void Add(DateTime t, Kind kind, string key, string detail, string tooltip) => raw.Add((new(t, kind, key, detail, tooltip, 1), raw.Count));
        string Name(Replay.Participant? p, DateTime t) => ParticipantName(p, t, InfoAt(t)?.ObjectIDType);
        string Short(Replay.Participant p) => $"{p.InstanceID & 0xFFFF:X4}";
        string Pos(Replay.Participant p, DateTime t)
        {
            var v = p.PosRotAt(t);
            return $"({v.X:f1}, {v.Z:f1}) {v.W.Radians().Deg:f0}°";
        }
        string Aid(ActionID id, DateTime t) => InfoAt(t)?.ActionIDType?.GeneratedEnumName(id.ID) is { } n ? $"{n} ({id.ID})" : $"{ReplayGameData.ActionName(id.ID)} ({id.ID})";

        foreach (var p in replay.Participants)
        {
            token.ThrowIfCancellationRequested();
            if (IsPlayerLike(p))
            {
                if (p.Type == ActorType.Player)
                {
                    foreach (var (t, dead) in p.DeadHistory)
                    {
                        if (dead && InRange(t))
                        {
                            Add(t, Kind.Death, $"{Name(p, t)} 死亡", Pos(p, t), $"{Name(p, t)} [{Short(p)}] 死亡位置 {Pos(p, t)}");
                        }
                    }
                }
                continue;
            }

            foreach (var c in p.Casts)
            {
                if (!InRange(c.Time.Start))
                {
                    continue;
                }
                var name = Name(p, c.Time.Start);
                var target = c.Target == p ? "自身" : c.Target != null ? Name(c.Target, c.Time.Start) : $"位置 ({c.Location.X:f1}, {c.Location.Z:f1})";
                var cancelled = c.Time.Duration < c.ExpectedCastTime - 0.5f;
                Add(c.Time.Start, Kind.Cast, $"{name} 读条 {Aid(c.ID, c.Time.Start)}", $"{c.ExpectedCastTime:f1}s -> {target}，朝向 {c.Rotation.Deg:f0}°{(cancelled ? $"，在 {c.Time.Duration:f1} 秒后取消" : "")}{(c.Interruptible ? "，可打断" : "")}  [{Short(p)}] {Pos(p, c.Time.Start)}",
                    ReplayGameData.ActionInfo(c.ID.ID) + $"\n\n施法者：{name} [{Short(p)}]，位置 {Pos(p, c.Time.Start)}\n目标：{target}");
            }

            if (p.Type is ActorType.Enemy or ActorType.EventObj or ActorType.Helper or ActorType.Part or ActorType.Area or ActorType.EventNpc)
            {
                foreach (var w in p.WorldExistence)
                {
                    if (InRange(w.Start) && w.Start > replay.Ops[0].Timestamp)
                    {
                        var at = w.Start.AddSeconds(0.05);
                        Add(w.Start, Kind.Spawn, $"{Name(p, at)} 出现", $"{p.Type} [{Short(p)}]，位置 {Pos(p, at)}", $"{Name(p, at)} [{Short(p)}]，{p.Type}，OID {p.OID:X}\n出现位置 {Pos(p, at)}，持续 {w}");
                    }
                }
            }

            foreach (var (t, targetable) in p.TargetableHistory)
            {
                if (InRange(t))
                {
                    Add(t, Kind.Targetable, $"{Name(p, t)} {(targetable ? "变为可选中" : "变为不可选中")}", $"[{Short(p)}] {Pos(p, t)}", $"{Name(p, t)} [{Short(p)}] {(targetable ? "变为可选中" : "变为不可选中")}，位置 {Pos(p, t)}");
                }
            }

            foreach (var (t, dead) in p.DeadHistory)
            {
                if (dead && InRange(t) && p.Type == ActorType.Enemy)
                {
                    Add(t, Kind.Death, $"{Name(p, t)} 死亡", $"[{Short(p)}] {Pos(p, t)}", $"{Name(p, t)} [{Short(p)}] 死亡位置 {Pos(p, t)}");
                }
            }

            foreach (var (t, value) in p.EventObjectAnimation)
            {
                if (InRange(t))
                {
                    Add(t, Kind.Objects, $"{Name(p, t)} 动画 {value:X8}", $"[{Short(p)}] {Pos(p, t)}", $"事件物体动画 {value >> 16:X4} {value & 0xFFFF:X4}，对象 {Name(p, t)} [{Short(p)}]，位置 {Pos(p, t)}");
                }
            }

            foreach (var (t, value) in p.EventState)
            {
                if (InRange(t))
                {
                    Add(t, Kind.Objects, $"{Name(p, t)} 事件状态 {value}", $"[{Short(p)}] {Pos(p, t)}", $"事件状态 {value}，对象 {Name(p, t)} [{Short(p)}]，位置 {Pos(p, t)}");
                }
            }
        }

        token.ThrowIfCancellationRequested();
        foreach (var a in replay.Actions)
        {
            if (!InRange(a.Timestamp) || IsPlayerLike(a.Source))
            {
                continue;
            }
            var actionName = ReplayGameData.ActionName(a.ID.ID);
            if (a.Targets.Count <= 1 && actionName is "Attack" or "attack" || a.ID.Type != ActionType.Spell && a.Targets.Count <= 1)
            {
                continue;
            }

            var partyHits = 0;
            var hitNames = new StringBuilder();
            for (var i = 0; i < a.Targets.Count; ++i)
            {
                var target = a.Targets[i].Target;
                if (target.Type is ActorType.Player or ActorType.Buddy)
                {
                    ++partyHits;
                }
                if (i < 8)
                {
                    hitNames.Append(i == 0 ? "" : ", ").Append(Name(target, a.Timestamp));
                }
            }
            if (a.Targets.Count > 8)
            {
                hitNames.Append($" 等，另有 {a.Targets.Count - 8} 个目标");
            }

            var main = a.MainTarget == a.Source ? "自身" : a.MainTarget != null ? Name(a.MainTarget, a.Timestamp) : $"位置 ({a.TargetPos.X:f1}, {a.TargetPos.Z:f1})";
            var srcName = Name(a.Source, a.Timestamp);
            Add(a.Timestamp, Kind.Action, $"{srcName} 使用 {Aid(a.ID, a.Timestamp)}", $"-> {main}，命中 {partyHits} 名队员（共 {a.Targets.Count} 个目标）  [{Short(a.Source)}] {Pos(a.Source, a.Timestamp)}",
                ReplayGameData.ActionInfo(a.ID.ID) + $"\n\n来源：{srcName} [{Short(a.Source)}]，位置 {Pos(a.Source, a.Timestamp)}，朝向 {a.Rotation.Deg:f0}°\n主要目标：{main}\n命中：{(hitNames.Length > 0 ? hitNames.ToString() : "无人")}");
        }

        foreach (var st in replay.Statuses)
        {
            if (!InRange(st.Time.Start) || st.Source != null && IsPlayerLike(st.Source) || st.Target.Type == ActorType.Pet || OpList.BoringSIDs.Contains(st.ID))
            {
                continue;
            }
            var statusName = InfoAt(st.Time.Start)?.StatusIDType?.GeneratedEnumName(st.ID) is { } sn ? $"{sn} ({st.ID})" : $"{ReplayGameData.StatusName(st.ID)} ({st.ID})";
            var onPlayer = IsPlayerLike(st.Target);
            var targetName = Name(st.Target, st.Time.Start);
            Add(st.Time.Start, Kind.Status, $"{(onPlayer ? "玩家" : targetName)} 获得 {statusName}", $"{(onPlayer ? targetName + ", " : "")}{st.InitialDuration:f1} 秒，附加值 {st.StartingExtra:X}，来源 {Name(st.Source, st.Time.Start)}",
                ReplayGameData.StatusInfo(st.ID) + $"\n\n目标 {targetName}，来源 {Name(st.Source, st.Time.Start)}\n初始时长 {st.InitialDuration:f1} 秒，实际持续 {st.Time}，附加值 {st.StartingExtra:X}");
        }

        foreach (var t in replay.Tethers)
        {
            if (!InRange(t.Time.Start) || IsPlayerLike(t.Source) && IsPlayerLike(t.Target))
            {
                continue;
            }
            var id = InfoAt(t.Time.Start)?.TetherIDType?.GeneratedEnumName(t.ID) is { } tn ? $"{tn} ({t.ID})" : $"{t.ID}";
            var src = IsPlayerLike(t.Source) ? "玩家" : Name(t.Source, t.Time.Start);
            var dst = IsPlayerLike(t.Target) ? "玩家" : Name(t.Target, t.Time.Start);
            Add(t.Time.Start, Kind.Tether, $"连线 {id} {src} -> {dst}", $"{Name(t.Source, t.Time.Start)} -> {Name(t.Target, t.Time.Start)}，持续 {t.Time}",
                $"连线 {id}\n起点 {Name(t.Source, t.Time.Start)}，位置 {Pos(t.Source, t.Time.Start)}\n终点 {Name(t.Target, t.Time.Start)}，位置 {Pos(t.Target, t.Time.Start)}\n持续 {t.Time}");
        }

        foreach (var icon in replay.Icons)
        {
            if (!InRange(icon.Timestamp))
            {
                continue;
            }
            var id = InfoAt(icon.Timestamp)?.IconIDType?.GeneratedEnumName(icon.ID) is { } inm ? $"{inm} ({icon.ID})" : $"{icon.ID}";
            var onPlayer = IsPlayerLike(icon.Source);
            Add(icon.Timestamp, Kind.Icon, $"{(onPlayer ? "玩家" : Name(icon.Source, icon.Timestamp))} 的图标 {id}", Name(icon.Source, icon.Timestamp),
                $"图标 {id}，对象 {Name(icon.Source, icon.Timestamp)}，位置 {Pos(icon.Source, icon.Timestamp)}{(icon.Target != null && icon.Target != icon.Source ? $"\n目标：{Name(icon.Target, icon.Timestamp)}" : "")}");
        }

        foreach (var m in replay.MapEffects)
        {
            if (InRange(m.Timestamp))
            {
                Add(m.Timestamp, Kind.MapEffect, $"地图效果 {m.Index:X2} = {m.State:X8}", "", $"地图效果索引 {m.Index:X2} ({m.Index}) 设为 {m.State:X8}\n高位字 {m.State >> 16:X4}，低位字 {m.State & 0xFFFF:X4}");
            }
        }

        foreach (var d in replay.DirectorUpdates)
        {
            if (InRange(d.Timestamp) && (d.UpdateID & 0xFFFFFFF0) is not (0x80000000 or 0x40000000))
            {
                Add(d.Timestamp, Kind.Director, $"副本控制器 {d.UpdateID:X8}", $"{d.Param1:X} {d.Param2:X} {d.Param3:X} {d.Param4:X}", $"副本控制器 {d.DirectorID:X8} 更新 {d.UpdateID:X8}\n参数 {d.Param1:X}, {d.Param2:X}, {d.Param3:X}, {d.Param4:X}");
            }
        }

        token.ThrowIfCancellationRequested();
        foreach (var op in replay.Ops)
        {
            if (op.Timestamp < start)
            {
                continue;
            }
            if (op.Timestamp > end)
            {
                break;
            }
            switch (op)
            {
                case ActorState.OpEventNpcYell yell when replay.FindParticipant(yell.InstanceID, yell.Timestamp) is { } yp && !IsPlayerLike(yp):
                    var text = ReplayGameData.Yell(yell.Message);
                    Add(yell.Timestamp, Kind.Yell, $"{Name(yp, yell.Timestamp)}: \"{text}\"", $"喊话 {yell.Message}", $"{Name(yp, yell.Timestamp)} [{Short(yp)}] 喊话（NpcYell {yell.Message}）：\n{text}");
                    break;
                case ActorState.OpModelState model when replay.FindParticipant(model.InstanceID, model.Timestamp) is { } mp && mp.Type == ActorType.Enemy:
                    Add(model.Timestamp, Kind.Model, $"{Name(mp, model.Timestamp)} 模型 {model.Value.ModelState}/{model.Value.AnimState1}/{model.Value.AnimState2}", $"[{Short(mp)}]", $"{Name(mp, model.Timestamp)} [{Short(mp)}] 的模型状态 {model.Value.ModelState}，动画状态 {model.Value.AnimState1} 和 {model.Value.AnimState2}");
                    break;
                case WorldState.OpZoneChange zone:
                    Add(zone.Timestamp, Kind.Zone, $"区域 {zone.Zone}，副本 {zone.CFCID}", "", $"切换到区域 {zone.Zone}，任务搜索器条件 {zone.CFCID}");
                    break;
            }
        }

        token.ThrowIfCancellationRequested();
        raw.Sort(static (a, b) =>
        {
            var c = a.Row.Time.CompareTo(b.Row.Time);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        });

        var rows = new List<Row>(raw.Count);
        var used = new bool[raw.Count];
        var details = new List<string>();
        for (var i = 0; i < raw.Count; ++i)
        {
            if (used[i])
            {
                continue;
            }
            var first = raw[i].Row;
            details.Clear();
            var count = 0;
            for (var j = i; j < raw.Count && (raw[j].Row.Time - first.Time).TotalSeconds < FoldWindow; ++j)
            {
                if (!used[j] && raw[j].Row.Key == first.Key)
                {
                    used[j] = true;
                    ++count;
                    if (raw[j].Row.Detail.Length > 0 && details.Count < 8)
                    {
                        details.Add(raw[j].Row.Detail);
                    }
                }
            }
            var detail = count > 1 ? string.Join("  |  ", details) + (count > details.Count && details.Count > 0 ? "  | ..." : "") : first.Detail;
            rows.Add(first with { Detail = detail, Count = count });
        }

        var counts = new Dictionary<Kind, int>();
        foreach (var row in rows)
        {
            counts[row.Kind] = counts.GetValueOrDefault(row.Kind) + 1;
        }
        return new(start, rows, counts);
    }

    private static bool IsPlayerLike(Replay.Participant? p) => p != null && (p.Type is ActorType.Player or ActorType.Pet or ActorType.Chocobo or ActorType.Buddy
        || p.Type != ActorType.EventObj && p.Type != ActorType.Enemy && p.AllyHistory.Count > 0 && p.AllyHistory[0].Value);

    private static string ParticipantName(Replay.Participant? p, DateTime t, Type? oidType)
    {
        if (p == null)
        {
            return "环境";
        }
        if (p.Type == ActorType.Player)
        {
            return p.NameAt(t).name is { Length: > 0 } n ? n : $"玩家 {p.InstanceID & 0xFFFF:X4}";
        }
        if (IsPlayerLike(p))
        {
            return $"{p.Type} {p.InstanceID & 0xFFFF:X4}";
        }
        if (oidType?.GeneratedEnumName(p.OID) is { } enumName)
        {
            return enumName;
        }
        return p.NameAt(t).name is { Length: > 0 } name ? $"{name} ({p.OID:X})" : $"{p.OID:X}";
    }
}
