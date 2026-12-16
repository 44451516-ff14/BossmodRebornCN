namespace BossMod.Replays.Visualization;

static class ReplayGameData
{
    private static readonly System.Threading.Lock _lock = new();
    private static readonly Dictionary<uint, string> _actionNames = [];
    private static readonly Dictionary<uint, string> _actionInfo = [];
    private static readonly Dictionary<uint, string> _actionShapes = [];
    private static readonly Dictionary<uint, string> _statusNames = [];
    private static readonly Dictionary<uint, string> _statusInfo = [];
    private static readonly Dictionary<uint, string> _yells = [];

    public static string ActionName(uint id) => Cached(_actionNames, id, BuildActionName);

    public static string ActionInfo(uint id) => Cached(_actionInfo, id, BuildActionInfo);

    public static string ActionSummary(uint id) => Cached(_actionShapes, id, BuildActionSummary);

    public static string StatusName(uint id) => Cached(_statusNames, id, BuildStatusName);

    public static string StatusInfo(uint id) => Cached(_statusInfo, id, BuildStatusInfo);

    public static string Yell(ushort id) => Cached(_yells, id, BuildYell);

    private static string Cached(Dictionary<uint, string> cache, uint id, Func<uint, string> build)
    {
        lock (_lock)
        {
            if (cache.TryGetValue(id, out var cached))
            {
                return cached;
            }
        }

        var value = build(id);
        lock (_lock)
        {
            cache[id] = value;
        }
        return value;
    }

    private static string BuildActionName(uint id)
    {
        var name = Service.LuminaRow<Lumina.Excel.Sheets.Action>(id)?.Name.ToString() ?? "";
        return name.Length > 0 ? name : $"#{id}";
    }

    private static string BuildActionSummary(uint id)
    {
        var row = Service.LuminaRow<Lumina.Excel.Sheets.Action>(id);
        return row != null ? Analysis.AbilityInfo.DescribeShape(row.Value) : "";
    }

    private static string BuildActionInfo(uint id)
    {
        var row = Service.LuminaRow<Lumina.Excel.Sheets.Action>(id);
        if (row == null)
        {
            return $"技能 {id}：无游戏数据";
        }

        var a = row.Value;
        var sb = new StringBuilder();
        sb.Append($"{ActionName(id)} ({id})");
        sb.Append($"\n形状：{Analysis.AbilityInfo.DescribeShape(a)}（施法类型 {a.CastType}，范围 {a.EffectRange}，宽度 {a.XAxisModifier}）");
        sb.Append($"\n读条：{a.Cast100ms * 0.1f:f1}s{(a.ExtraCastTime100ms > 0 ? $" + {a.ExtraCastTime100ms * 0.1f:f1}s" : "")}，目标距离 {a.Range}");
        var category = a.ActionCategory.ValueNullable?.Name.ToString();
        if (!string.IsNullOrEmpty(category))
        {
            sb.Append($", {category}");
        }
        var omen = a.Omen.ValueNullable?.Path.ToString();
        if (!string.IsNullOrEmpty(omen))
        {
            sb.Append($"\n预警：{omen}");
        }
        return sb.ToString();
    }

    private static string BuildStatusName(uint id)
    {
        var name = Service.LuminaRow<Lumina.Excel.Sheets.Status>(id)?.Name.ToString() ?? "";
        return name.Length > 0 ? name : $"#{id}";
    }

    private static string BuildStatusInfo(uint id)
    {
        var row = Service.LuminaRow<Lumina.Excel.Sheets.Status>(id);
        if (row == null)
        {
            return $"状态 {id}：无游戏数据";
        }

        var s = row.Value;
        var category = s.StatusCategory switch
        {
            1 => "增益",
            2 => "减益",
            _ => $"分类 {s.StatusCategory}"
        };
        var description = s.Description.ToString();
        if (description.Length > 240)
        {
            description = string.Concat(description.AsSpan(0, 237), "...");
        }
        return $"{StatusName(id)} ({id})\n{category}{(s.CanDispel ? "，可驱散" : "")}{(s.MaxStacks > 0 ? $"，最多 {s.MaxStacks} 层" : "")}{(description.Length > 0 ? $"\n{description}" : "")}";
    }

    private static string BuildYell(uint id)
    {
        var text = Service.LuminaRow<Lumina.Excel.Sheets.NpcYell>(id)?.Text.ToString() ?? "";
        return text.Length > 0 ? text : $"喊话 #{id}";
    }
}
